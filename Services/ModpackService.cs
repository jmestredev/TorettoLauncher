using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using TorettoLauncher.Models;

namespace TorettoLauncher.Services;

public sealed class ModpackService
{
    private readonly MinecraftService _minecraft;
    private readonly InstanceManagerService _instances;
    private readonly HttpClient _http;
    private readonly string _cacheDirectory;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public ModpackService(MinecraftService minecraft, InstanceManagerService instances)
    {
        _minecraft = minecraft;
        _instances = instances;
        _http = new HttpClient { Timeout = TimeSpan.FromMinutes(20) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("TorettoLauncher/1.0.1Beta (Minecraft launcher)");
        _cacheDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "TorettoLauncher",
            "cache",
            "modpacks");
        Directory.CreateDirectory(_cacheDirectory);
    }

    public async Task<ModpackInstallResult> InstallAsync(
        ContentSearchItem project,
        IProgress<string>? status,
        CancellationToken cancellationToken = default)
    {
        status?.Report($"Buscando una versión instalable de {project.Title}...");
        var version = await FindLatestVersionAsync(project.ProjectId, cancellationToken);
        if (version is null)
        {
            throw new InvalidOperationException($"No se encontró una versión descargable de {project.Title}.");
        }

        var file = version.Files
            .OrderByDescending(f => f.Filename.EndsWith(".mrpack", StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(f => f.Primary)
            .FirstOrDefault();
        if (file is null || string.IsNullOrWhiteSpace(file.Url))
        {
            throw new InvalidOperationException($"{project.Title} no tiene un archivo .mrpack descargable.");
        }

        var archivePath = Path.Combine(_cacheDirectory, $"{Sanitize(project.ProjectId)}-{Sanitize(version.Id)}.mrpack");
        status?.Report($"Descargando {project.Title}...");
        await DownloadFileAsync(file, archivePath, cancellationToken);

        var source = new ModpackInstallSource(
            project,
            version,
            project.Title,
            $"{project.ProjectId}:{version.Id}",
            project.ProjectId,
            version.Id);
        try
        {
            return await InstallFromArchiveAsync(archivePath, source, status, cancellationToken);
        }
        finally
        {
            try
            {
                if (File.Exists(archivePath))
                {
                    File.Delete(archivePath);
                }
            }
            catch
            {
                // The cache is disposable.
            }
        }
    }

    public async Task<ModpackInstallResult> InstallLocalAsync(
        string archivePath,
        IProgress<string>? status,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(archivePath) || !File.Exists(archivePath))
        {
            throw new FileNotFoundException("No se encontró el archivo .mrpack.", archivePath);
        }

        status?.Report("Analizando modpack local...");
        await using var stream = File.OpenRead(archivePath);
        var hashBytes = await SHA256.HashDataAsync(stream, cancellationToken);
        var hash = Convert.ToHexString(hashBytes).ToLowerInvariant();
        var fallbackName = Path.GetFileNameWithoutExtension(archivePath);
        var source = new ModpackInstallSource(
            null,
            null,
            string.IsNullOrWhiteSpace(fallbackName) ? "Modpack local" : fallbackName,
            $"local:{hash}",
            null,
            null);
        return await InstallFromArchiveAsync(archivePath, source, status, cancellationToken);
    }

    public async Task<LocalModpackInfo> ReadLocalInfoAsync(
        string archivePath,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(archivePath) || !File.Exists(archivePath))
        {
            throw new FileNotFoundException("No se encontró el archivo .mrpack.", archivePath);
        }

        using var archive = ZipFile.OpenRead(archivePath);
        var index = await ReadIndexAsync(archive, cancellationToken);
        var minecraftVersion = ValidateIndex(index);
        var (loader, loaderVersion) = DetectLoader(index);
        var fallbackName = Path.GetFileNameWithoutExtension(archivePath);
        var name = string.IsNullOrWhiteSpace(index.Name) ? fallbackName : index.Name;
        return new LocalModpackInfo(
            string.IsNullOrWhiteSpace(name) ? "Modpack local" : name,
            minecraftVersion.Trim(),
            loader,
            loaderVersion,
            index.Files.Count);
    }

    public async Task<int> InstallServerFilesAsync(
        string archivePath,
        string serverDirectory,
        IProgress<string>? status,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(archivePath) || !File.Exists(archivePath))
        {
            throw new FileNotFoundException("No se encontró el archivo .mrpack.", archivePath);
        }

        using var archive = ZipFile.OpenRead(archivePath);
        var index = await ReadIndexAsync(archive, cancellationToken);
        _ = ValidateIndex(index);
        Directory.CreateDirectory(serverDirectory);
        var filesRoot = Path.GetFullPath(serverDirectory);

        var candidates = index.Files
            .Where(f => !IsServerUnsupported(f) && !string.IsNullOrWhiteSpace(f.Path))
            .ToList();
        var installed = 0;
        for (var i = 0; i < candidates.Count; i++)
        {
            var modpackFile = candidates[i];
            status?.Report($"Descargando archivos del servidor ({i + 1}/{candidates.Count})...");
            await InstallModpackFileAsync(modpackFile, filesRoot, cancellationToken);
            installed++;
        }

        status?.Report("Aplicando configuraciones y archivos extra del servidor...");
        await ExtractOverridesAsync(archive, "overrides", filesRoot, cancellationToken);
        await ExtractOverridesAsync(archive, "server-overrides", filesRoot, cancellationToken);
        return installed;
    }

    private static async Task<ModpackIndex> ReadIndexAsync(
        ZipArchive archive,
        CancellationToken cancellationToken)
    {
        var indexEntry = archive.GetEntry("modrinth.index.json");
        if (indexEntry is null)
        {
            throw new InvalidOperationException("El archivo no tiene un modrinth.index.json válido.");
        }

        using var stream = indexEntry.Open();
        return await JsonSerializer.DeserializeAsync<ModpackIndex>(stream, JsonOptions, cancellationToken)
               ?? throw new InvalidOperationException("No se pudo leer el manifiesto del modpack.");
    }

    private static string ValidateIndex(ModpackIndex index)
    {
        if (index.FormatVersion != 1)
        {
            throw new InvalidOperationException($"Formato de modpack no soportado ({index.FormatVersion}).");
        }

        if (!string.Equals(index.Game, "minecraft", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("El archivo no es un modpack de Minecraft.");
        }

        if (!index.Dependencies.TryGetValue("minecraft", out var minecraftVersion) ||
            string.IsNullOrWhiteSpace(minecraftVersion))
        {
            throw new InvalidOperationException("El modpack no indica su versión de Minecraft.");
        }

        return minecraftVersion;
    }

    private async Task<ModpackInstallResult> InstallFromArchiveAsync(
        string archivePath,
        ModpackInstallSource source,
        IProgress<string>? status,
        CancellationToken cancellationToken)
    {
        using var archive = ZipFile.OpenRead(archivePath);
        var index = await ReadIndexAsync(archive, cancellationToken);
        var minecraftVersion = ValidateIndex(index);

        var (loader, loaderVersion) = DetectLoader(index);

        var fallbackName = source.Project?.Title ?? source.FallbackName;
        var name = string.IsNullOrWhiteSpace(index.Name) ||
                   (source.Project is not null &&
                    string.Equals(index.Name, source.Version?.VersionNumber, StringComparison.OrdinalIgnoreCase))
            ? fallbackName
            : index.Name;
        var instanceId = "mp-" + ShortHash(source.SourceKey);
        var existing = _instances.FindInstance(instanceId);
        var instanceDirectory = _instances.GetInstanceDirectory(instanceId);
        Directory.CreateDirectory(instanceDirectory);
        _instances.EnsureSharedLinks(instanceDirectory);

        status?.Report($"Instalando {loader} {loaderVersion} para Minecraft {minecraftVersion}...");
        var versionId = await _minecraft.InstallLoaderAsync(
            loader,
            minecraftVersion,
            null,
            null,
            status,
            cancellationToken,
            loaderVersion);

        var filesRoot = Path.GetFullPath(instanceDirectory);
        var installed = 0;
        var candidates = index.Files
            .Where(f => !IsClientUnsupported(f) && !string.IsNullOrWhiteSpace(f.Path))
            .ToList();

        for (var i = 0; i < candidates.Count; i++)
        {
            var modpackFile = candidates[i];
            status?.Report($"Descargando archivos del modpack ({i + 1}/{candidates.Count})...");
            await InstallModpackFileAsync(modpackFile, filesRoot, cancellationToken);
            installed++;
        }

        status?.Report("Aplicando configuraciones y archivos extra del modpack...");
        await ExtractOverridesAsync(archive, "overrides", filesRoot, cancellationToken);
        await ExtractOverridesAsync(archive, "client-overrides", filesRoot, cancellationToken);

        var instance = await _instances.CreateInstanceAsync(
            instanceId,
            name,
            minecraftVersion,
            loader,
            loaderVersion,
            versionId,
            source.SourceProjectId,
            source.SourceVersionId,
            null,
            existing?.CreatedAt ?? DateTimeOffset.UtcNow,
            cancellationToken);

        return new ModpackInstallResult(instance.Id, instance.Name, minecraftVersion, loaderVersion, installed);
    }

    private static (string Loader, string LoaderVersion) DetectLoader(ModpackIndex index)
    {
        foreach (var (dependency, loader) in new[]
                 {
                     ("fabric-loader", "Fabric"),
                     ("quilt-loader", "Quilt"),
                     ("forge", "Forge"),
                     ("neoforge", "NeoForge"),
                 })
        {
            if (index.Dependencies.TryGetValue(dependency, out var rawVersion) &&
                !string.IsNullOrWhiteSpace(rawVersion))
            {
                return (loader, rawVersion.Trim());
            }
        }

        var otherLoader = index.Dependencies.Keys.FirstOrDefault(k =>
            k.Contains("loader", StringComparison.OrdinalIgnoreCase) ||
            k.Contains("forge", StringComparison.OrdinalIgnoreCase));
        throw new InvalidOperationException(otherLoader is null
            ? "El modpack no indica un loader compatible."
            : $"No se reconoce el loader {otherLoader} del modpack.");
    }

    private async Task<ModrinthVersionDto?> FindLatestVersionAsync(
        string projectId,
        CancellationToken cancellationToken)
    {
        using var response = await _http.GetAsync(
            $"https://api.modrinth.com/v2/project/{Uri.EscapeDataString(projectId)}/version",
            cancellationToken);
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        var versions = JsonSerializer.Deserialize<List<ModrinthVersionDto>>(json, JsonOptions) ?? [];

        var fabricVersions = versions
            .Where(v => v.Files.Count > 0 &&
                        v.Loaders.Contains("fabric", StringComparer.OrdinalIgnoreCase))
            .ToList();
        var candidates = fabricVersions.Count > 0 ? fabricVersions : versions.Where(v => v.Files.Count > 0).ToList();

        return candidates
            .OrderByDescending(v => string.Equals(v.VersionType, "release", StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(v => v.DatePublished)
            .FirstOrDefault();
    }

    private async Task InstallModpackFileAsync(
        ModpackFile modpackFile,
        string instanceRoot,
        CancellationToken cancellationToken)
    {
        if (modpackFile.Downloads.Count == 0)
        {
            return;
        }

        var destination = SafeCombine(instanceRoot, modpackFile.Path);
        if (await MatchesExistingFileAsync(destination, modpackFile.Hashes, cancellationToken))
        {
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        var tempPath = destination + ".download";
        try
        {
            using var response = await _http.GetAsync(
                modpackFile.Downloads[0],
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);
            response.EnsureSuccessStatusCode();
            await using (var input = await response.Content.ReadAsStreamAsync(cancellationToken))
            await using (var output = File.Create(tempPath))
            {
                await input.CopyToAsync(output, cancellationToken);
                await output.FlushAsync(cancellationToken);
            }

            await VerifyHashesAsync(tempPath, modpackFile.Hashes, cancellationToken);
            File.Move(tempPath, destination, overwrite: true);
        }
        catch
        {
            try
            {
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }
            }
            catch
            {
                // Preserve the original failure.
            }

            throw;
        }
    }

    private async Task ExtractOverridesAsync(
        ZipArchive archive,
        string prefix,
        string instanceRoot,
        CancellationToken cancellationToken)
    {
        var normalizedPrefix = prefix.TrimEnd('/') + "/";
        foreach (var entry in archive.Entries)
        {
            var entryName = entry.FullName.Replace('\\', '/');
            if (!entryName.StartsWith(normalizedPrefix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var relative = entryName[normalizedPrefix.Length..];
            if (string.IsNullOrWhiteSpace(relative) || entryName.EndsWith('/'))
            {
                continue;
            }

            var destination = SafeCombine(instanceRoot, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            await using var input = entry.Open();
            await using var output = File.Create(destination);
            await input.CopyToAsync(output, cancellationToken);
            await output.FlushAsync(cancellationToken);
        }
    }

    private static bool IsClientUnsupported(ModpackFile file)
    {
        return file.Env is not null &&
               string.Equals(file.Env.Client, "unsupported", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsServerUnsupported(ModpackFile file)
    {
        return file.Env is not null &&
               string.Equals(file.Env.Server, "unsupported", StringComparison.OrdinalIgnoreCase);
    }

    private static string SafeCombine(string root, string relativePath)
    {
        var normalized = relativePath.Replace('/', Path.DirectorySeparatorChar).TrimStart(Path.DirectorySeparatorChar);
        var fullRoot = Path.GetFullPath(root);
        var destination = Path.GetFullPath(Path.Combine(fullRoot, normalized));
        if (!destination.StartsWith(fullRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Ruta de archivo inválida en el modpack: {relativePath}");
        }

        return destination;
    }

    private static async Task<bool> MatchesExistingFileAsync(
        string path,
        ModpackHashes? hashes,
        CancellationToken cancellationToken)
    {
        if (!File.Exists(path) || hashes is null)
        {
            return false;
        }

        try
        {
            await VerifyHashesAsync(path, hashes, cancellationToken);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static async Task VerifyHashesAsync(
        string path,
        ModpackHashes? hashes,
        CancellationToken cancellationToken)
    {
        if (hashes is null)
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(hashes.Sha512))
        {
            await using var stream = File.OpenRead(path);
            var actual = Convert.ToHexString(await SHA512.HashDataAsync(stream, cancellationToken));
            if (!string.Equals(actual, hashes.Sha512, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("El archivo descargado no coincide con el SHA512 del modpack.");
            }

            return;
        }

        if (!string.IsNullOrWhiteSpace(hashes.Sha1))
        {
            await using var stream = File.OpenRead(path);
            var actual = Convert.ToHexString(await SHA1.HashDataAsync(stream, cancellationToken));
            if (!string.Equals(actual, hashes.Sha1, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("El archivo descargado no coincide con el SHA1 del modpack.");
            }
        }
    }

    private async Task DownloadFileAsync(
        ModrinthFileDto file,
        string destination,
        CancellationToken cancellationToken)
    {
        var tempPath = destination + ".download";
        try
        {
            using var response = await _http.GetAsync(
                file.Url,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);
            response.EnsureSuccessStatusCode();
            await using (var input = await response.Content.ReadAsStreamAsync(cancellationToken))
            await using (var output = File.Create(tempPath))
            {
                await input.CopyToAsync(output, cancellationToken);
                await output.FlushAsync(cancellationToken);
            }

            await VerifyHashesAsync(tempPath, file.Hashes, cancellationToken);
            File.Move(tempPath, destination, overwrite: true);
        }
        catch
        {
            try
            {
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }
            }
            catch
            {
                // Preserve the original failure.
            }

            throw;
        }
    }

    private static string ShortHash(string value)
    {
        var bytes = SHA1.HashData(Encoding.UTF8.GetBytes(value));
        return Convert.ToHexString(bytes).ToLowerInvariant()[..12];
    }

    private static string Sanitize(string value)
    {
        foreach (var invalid in Path.GetInvalidFileNameChars())
        {
            value = value.Replace(invalid, '_');
        }

        return value;
    }

    private sealed class ModrinthVersionDto
    {
        [JsonPropertyName("id")]
        public string Id { get; set; } = string.Empty;

        [JsonPropertyName("project_id")]
        public string ProjectId { get; set; } = string.Empty;

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("version_number")]
        public string VersionNumber { get; set; } = string.Empty;

        [JsonPropertyName("version_type")]
        public string VersionType { get; set; } = string.Empty;

        [JsonPropertyName("date_published")]
        public DateTimeOffset DatePublished { get; set; }

        [JsonPropertyName("loaders")]
        public List<string> Loaders { get; set; } = [];

        [JsonPropertyName("files")]
        public List<ModrinthFileDto> Files { get; set; } = [];
    }

    private sealed class ModrinthFileDto
    {
        [JsonPropertyName("url")]
        public string Url { get; set; } = string.Empty;

        [JsonPropertyName("filename")]
        public string Filename { get; set; } = string.Empty;

        [JsonPropertyName("primary")]
        public bool Primary { get; set; }

        [JsonPropertyName("hashes")]
        public ModpackHashes? Hashes { get; set; }
    }

    private sealed record ModpackInstallSource(
        ContentSearchItem? Project,
        ModrinthVersionDto? Version,
        string FallbackName,
        string SourceKey,
        string? SourceProjectId,
        string? SourceVersionId);

    private sealed class ModpackIndex
    {
        [JsonPropertyName("formatVersion")]
        public int FormatVersion { get; set; }

        [JsonPropertyName("game")]
        public string Game { get; set; } = string.Empty;

        [JsonPropertyName("versionId")]
        public string VersionId { get; set; } = string.Empty;

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("files")]
        public List<ModpackFile> Files { get; set; } = [];

        [JsonPropertyName("dependencies")]
        public Dictionary<string, string> Dependencies { get; set; } = [];
    }

    private sealed class ModpackFile
    {
        [JsonPropertyName("path")]
        public string Path { get; set; } = string.Empty;

        [JsonPropertyName("hashes")]
        public ModpackHashes? Hashes { get; set; }

        [JsonPropertyName("downloads")]
        public List<string> Downloads { get; set; } = [];

        [JsonPropertyName("env")]
        public ModpackEnvironment? Env { get; set; }
    }

    private sealed class ModpackEnvironment
    {
        [JsonPropertyName("client")]
        public string? Client { get; set; }

        [JsonPropertyName("server")]
        public string? Server { get; set; }
    }

    private sealed class ModpackHashes
    {
        [JsonPropertyName("sha1")]
        public string? Sha1 { get; set; }

        [JsonPropertyName("sha512")]
        public string? Sha512 { get; set; }
    }
}
