using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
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

public sealed class ModrinthService
{
    private const int MaxImageBytes = 20 * 1024 * 1024;

    private readonly MinecraftService _minecraft;
    private readonly HttpClient _http;
    private readonly HttpClient _imageHttp;
    private readonly SemaphoreSlim _imageGate = new(4, 4);
    private readonly string _imageCacheDirectory;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    private static readonly JsonSerializerOptions RegistryOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public ModrinthService(MinecraftService minecraft)
    {
        _minecraft = minecraft;
        _http = new HttpClient { Timeout = TimeSpan.FromMinutes(15) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("TorettoLauncher/1.0.1Beta (Minecraft launcher; local development)");
        _http.DefaultRequestHeaders.Accept.ParseAdd("application/json");

        _imageHttp = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        _imageHttp.DefaultRequestHeaders.UserAgent.ParseAdd("TorettoLauncher/1.0.1Beta (Minecraft launcher; local development)");
        _imageHttp.DefaultRequestHeaders.Accept.ParseAdd("image/*");
        _imageCacheDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "TorettoLauncher",
            "cache",
            "modrinth-images");
    }

    public async Task<IReadOnlyList<ContentSearchItem>> SearchAsync(
        string query,
        ContentKind kind,
        ClientTarget? target,
        CancellationToken cancellationToken = default)
    {
        var page = await SearchCorePageAsync(
            query,
            kind,
            target,
            limit: 20,
            offset: 0,
            index: "relevance",
            cancellationToken).ConfigureAwait(false);
        return page.Items;
    }

    public Task<ContentSearchPage> BrowsePageAsync(
        ContentKind kind,
        ClientTarget? target,
        int limit,
        int offset,
        string sortIndex,
        CancellationToken cancellationToken = default)
    {
        if (limit is < 1 or > 100)
        {
            throw new ArgumentOutOfRangeException(nameof(limit));
        }

        if (offset < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(offset));
        }

        var normalizedSort = sortIndex?.Trim().ToLowerInvariant() switch
        {
            "newest" => "newest",
            "updated" => "updated",
            _ => "downloads",
        };

        return SearchCorePageAsync(
            string.Empty,
            kind,
            target,
            limit,
            offset,
            normalizedSort,
            cancellationToken);
    }

    public async Task<ContentProjectInfo> GetProjectAsync(
        string projectId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(projectId))
        {
            throw new InvalidOperationException("El proyecto no tiene un identificador válido.");
        }

        using var response = await _http.GetAsync(
            $"https://api.modrinth.com/v2/project/{Uri.EscapeDataString(projectId)}",
            cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var project = JsonSerializer.Deserialize<ProjectDto>(json, JsonOptions)
                      ?? throw new InvalidOperationException("Modrinth devolvió un detalle vacío.");

        var categories = (project.Categories ?? [])
            .Concat(project.AdditionalCategories ?? [])
            .Where(category => !string.IsNullOrWhiteSpace(category))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var gallery = (project.Gallery ?? [])
            .Where(image => !string.IsNullOrWhiteSpace(image.Url))
            .Select(image => new ContentGalleryImage(
                image.Url!,
                string.IsNullOrWhiteSpace(image.RawUrl) ? image.Url : image.RawUrl,
                image.Featured,
                image.Title,
                image.Description))
            .ToList();

        return new ContentProjectInfo(
            string.IsNullOrWhiteSpace(project.Id) ? projectId : project.Id,
            project.Title ?? string.Empty,
            project.Description ?? string.Empty,
            project.Body ?? string.Empty,
            project.ProjectType ?? string.Empty,
            project.Downloads,
            project.Followers,
            categories,
            project.GameVersions ?? [],
            project.Loaders ?? [],
            gallery,
            project.IconUrl,
            project.ClientSide,
            project.ServerSide);
    }

    public async Task<byte[]?> GetImageBytesAsync(
        string? url,
        CancellationToken cancellationToken = default)
    {
        var imageUri = ParseImageUri(url);
        if (imageUri is null)
        {
            return null;
        }

        var cachePath = GetImageCachePath(imageUri);
        var cached = await TryReadImageCacheAsync(cachePath, cancellationToken).ConfigureAwait(false);
        if (cached is not null)
        {
            return cached;
        }

        await _imageGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            cached = await TryReadImageCacheAsync(cachePath, cancellationToken).ConfigureAwait(false);
            if (cached is not null)
            {
                return cached;
            }

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            try
            {
                using var response = await _imageHttp.GetAsync(
                    imageUri,
                    HttpCompletionOption.ResponseHeadersRead,
                    timeout.Token).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    return null;
                }

                if (response.Content.Headers.ContentLength is > MaxImageBytes)
                {
                    return null;
                }

                var bytes = await response.Content.ReadAsByteArrayAsync(timeout.Token).ConfigureAwait(false);
                if (bytes.Length == 0 || bytes.Length > MaxImageBytes)
                {
                    return null;
                }

                await TryWriteImageCacheAsync(cachePath, bytes).ConfigureAwait(false);
                return bytes;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                return null;
            }
        }
        finally
        {
            _imageGate.Release();
        }
    }

    private async Task<ContentSearchPage> SearchCorePageAsync(
        string? query,
        ContentKind kind,
        ClientTarget? target,
        int limit,
        int offset,
        string index,
        CancellationToken cancellationToken)
    {
        ValidateSearchContext(kind, target);
        var facets = BuildSearchFacets(kind, target);
        var facetsJson = JsonSerializer.Serialize(facets);
        var url = "https://api.modrinth.com/v2/search" +
                  $"?query={Uri.EscapeDataString(query ?? string.Empty)}" +
                  $"&facets={Uri.EscapeDataString(facetsJson)}" +
                  $"&limit={limit}&offset={offset}&index={index}";

        using var response = await _http.GetAsync(url, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var search = JsonSerializer.Deserialize<SearchResponse>(json, JsonOptions) ?? new SearchResponse();

        var items = search.Hits
            .Where(hit => !string.IsNullOrWhiteSpace(hit.ProjectId))
            .Select(hit => new ContentSearchItem(
                hit.ProjectId,
                hit.Title,
                hit.Description,
                hit.Author,
                hit.ProjectType,
                hit.Downloads,
                hit.Categories,
                hit.IconUrl))
            .ToList();

        return new ContentSearchPage(items, search.TotalHits, offset, limit);
    }

    private static void ValidateSearchContext(ContentKind kind, ClientTarget? target)
    {
        if (kind == ContentKind.ModPacks)
        {
            return;
        }

        if (target is null || !target.HasKnownMinecraftVersion)
        {
            throw new InvalidOperationException("Elegí una versión con una versión de Minecraft reconocida.");
        }

        if (kind == ContentKind.Mods && !target.SupportsMods)
        {
            throw new InvalidOperationException("Para instalar mods necesitás una versión Fabric, Quilt, Forge o NeoForge.");
        }
    }

    private static List<string[]> BuildSearchFacets(ContentKind kind, ClientTarget? target)
    {
        var facets = new List<string[]>
        {
            new[] { $"project_type:{GetProjectType(kind)}" },
        };

        if (kind == ContentKind.ModPacks)
        {
            return facets;
        }

        facets.Add(new[] { $"versions:{target!.MinecraftVersion}" });
        if (kind == ContentKind.Mods)
        {
            facets.Add(new[] { $"categories:{target.ModrinthLoader}" });
        }

        return facets;
    }

    private static Uri? ParseImageUri(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) ||
            !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) ||
            !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var host = uri.Host;
        if (!string.Equals(host, "modrinth.com", StringComparison.OrdinalIgnoreCase) &&
            !host.EndsWith(".modrinth.com", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return uri;
    }

    private string GetImageCachePath(Uri uri)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(uri.AbsoluteUri))).ToLowerInvariant();
        return Path.Combine(_imageCacheDirectory, hash + ".img");
    }

    private static async Task<byte[]?> TryReadImageCacheAsync(
        string path,
        CancellationToken cancellationToken)
    {
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            var length = new FileInfo(path).Length;
            if (length == 0 || length > MaxImageBytes)
            {
                return null;
            }

            return await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine($"No se pudo leer la caché de imágenes de Modrinth: {ex}");
            return null;
        }
    }

    private async Task TryWriteImageCacheAsync(string path, byte[] bytes)
    {
        var tempPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            await File.WriteAllBytesAsync(tempPath, bytes).ConfigureAwait(false);
            File.Move(tempPath, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine($"No se pudo guardar la caché de imágenes de Modrinth: {ex}");
        }
        finally
        {
            try
            {
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Debug.WriteLine($"No se pudo limpiar el temporal de imagen: {ex}");
            }
        }
    }

    public async Task<ContentInstallResult> InstallAsync(
        ContentSearchItem project,
        ContentKind kind,
        ClientTarget target,
        IProgress<string>? status,
        CancellationToken cancellationToken = default)
    {
        if (!target.HasKnownMinecraftVersion)
        {
            throw new InvalidOperationException("Elegí una versión con una versión de Minecraft reconocida.");
        }

        if (kind == ContentKind.Mods && !target.SupportsMods)
        {
            throw new InvalidOperationException("Para instalar mods necesitás una versión Fabric, Quilt, Forge o NeoForge.");
        }

        var folder = GetInstallFolder(kind, target);
        Directory.CreateDirectory(folder);

        var installedFiles = new List<string>();
        var installedEntries = new List<InstalledContentItem>();
        var visitedProjects = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await InstallProjectAsync(
            project.ProjectId,
            project.Title,
            kind,
            target,
            folder,
            visitedProjects,
            installedFiles,
            installedEntries,
            status,
            cancellationToken);
        MergeInstalledEntries(target, installedEntries);

        return new ContentInstallResult(installedFiles.Count, installedFiles);
    }

    public IReadOnlyList<InstalledContentItem> GetInstalledContent(ClientTarget target, ContentKind kind)
    {
        return ReadRegistry(target)
            .Where(entry => entry.Kind == kind)
            .OrderByDescending(entry => entry.InstalledAt)
            .ToList();
    }

    public void UninstallInstalledContent(InstalledContentItem item, ClientTarget target)
    {
        var entries = ReadRegistry(target);
        var index = entries.FindIndex(entry =>
            entry.Kind == item.Kind &&
            string.Equals(entry.ProjectId, item.ProjectId, StringComparison.OrdinalIgnoreCase));
        if (index < 0)
        {
            return;
        }

        var removed = entries[index];
        entries.RemoveAt(index);
        WriteRegistry(target, entries);
        DeleteFilesIfUnreferenced(target, removed.Kind, removed.Files, entries);
    }

    public async Task<ContentInstallResult> UpdateInstalledContentAsync(
        InstalledContentItem item,
        ClientTarget target,
        IProgress<string>? status,
        CancellationToken cancellationToken = default)
    {
        var current = ReadRegistry(target).FirstOrDefault(entry =>
            entry.Kind == item.Kind &&
            string.Equals(entry.ProjectId, item.ProjectId, StringComparison.OrdinalIgnoreCase));
        if (current is null)
        {
            throw new InvalidOperationException("El contenido ya no está registrado en este destino.");
        }

        var project = new ContentSearchItem(
            current.ProjectId,
            current.Title,
            string.Empty,
            string.Empty,
            GetProjectType(current.Kind),
            0,
            [],
            null);
        return await InstallAsync(project, current.Kind, target, status, cancellationToken);
    }

    private void MergeInstalledEntries(ClientTarget target, List<InstalledContentItem> newEntries)
    {
        var entries = ReadRegistry(target);
        var removed = new List<InstalledContentItem>();
        foreach (var newEntry in newEntries)
        {
            var index = entries.FindIndex(entry =>
                entry.Kind == newEntry.Kind &&
                string.Equals(entry.ProjectId, newEntry.ProjectId, StringComparison.OrdinalIgnoreCase));
            if (index >= 0)
            {
                removed.Add(entries[index]);
                entries.RemoveAt(index);
            }
        }

        entries.AddRange(newEntries);
        WriteRegistry(target, entries);
        foreach (var oldEntry in removed)
        {
            DeleteFilesIfUnreferenced(target, oldEntry.Kind, oldEntry.Files, entries);
        }
    }

    private void DeleteFilesIfUnreferenced(
        ClientTarget target,
        ContentKind kind,
        IReadOnlyList<string> fileNames,
        IReadOnlyList<InstalledContentItem> entries)
    {
        if (fileNames.Count == 0)
        {
            return;
        }

        var stillReferenced = entries
            .Where(entry => entry.Kind == kind)
            .SelectMany(entry => entry.Files)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var folder = GetInstallFolder(kind, target);
        foreach (var fileName in fileNames.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (stillReferenced.Contains(fileName))
            {
                continue;
            }

            var path = Path.Combine(folder, Path.GetFileName(fileName));
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"No se pudo eliminar {path}: {ex}");
            }
        }
    }

    private List<InstalledContentItem> ReadRegistry(ClientTarget target)
    {
        try
        {
            var path = GetRegistryPath(target);
            if (!File.Exists(path))
            {
                return [];
            }

            return JsonSerializer.Deserialize<List<InstalledContentItem>>(
                       File.ReadAllText(path),
                       RegistryOptions)
                   ?? [];
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"No se pudo leer el registro de contenido: {ex}");
            return [];
        }
    }

    private void WriteRegistry(ClientTarget target, List<InstalledContentItem> entries)
    {
        var path = GetRegistryPath(target);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(
            path,
            JsonSerializer.Serialize(entries, RegistryOptions),
            new UTF8Encoding(false));
    }

    private string GetRegistryPath(ClientTarget target)
    {
        var root = string.IsNullOrWhiteSpace(target.InstallDirectory)
            ? _minecraft.GameDirectory
            : target.InstallDirectory;
        return Path.Combine(root, ".toretto-content.json");
    }

    private async Task InstallProjectAsync(
        string projectId,
        string displayName,
        ContentKind kind,
        ClientTarget target,
        string folder,
        HashSet<string> visitedProjects,
        List<string> installedFiles,
        List<InstalledContentItem> installedEntries,
        IProgress<string>? status,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(projectId) || !visitedProjects.Add(projectId))
        {
            return;
        }

        status?.Report($"Buscando una versión compatible de {displayName}...");
        var version = await FindLatestVersionAsync(projectId, kind, target, cancellationToken);
        if (version is null)
        {
            throw new InvalidOperationException(
                $"No hay una versión compatible de {displayName} para Minecraft {target.MinecraftVersion}.");
        }

        await InstallVersionAsync(
            version,
            displayName,
            kind,
            target,
            folder,
            visitedProjects,
            installedFiles,
            installedEntries,
            status,
            cancellationToken);
    }

    private async Task InstallVersionAsync(
        VersionDto version,
        string displayName,
        ContentKind kind,
        ClientTarget target,
        string folder,
        HashSet<string> visitedProjects,
        List<string> installedFiles,
        List<InstalledContentItem> installedEntries,
        IProgress<string>? status,
        CancellationToken cancellationToken)
    {
        var file = version.Files.FirstOrDefault(f => f.Primary) ?? version.Files.FirstOrDefault();
        if (file is null)
        {
            throw new InvalidOperationException($"{displayName} no tiene archivos descargables.");
        }

        status?.Report($"Descargando {displayName}...");
        await DownloadFileAsync(file, folder, cancellationToken);
        installedFiles.Add(file.Filename);
        if (!string.IsNullOrWhiteSpace(version.ProjectId))
        {
            installedEntries.Add(new InstalledContentItem(
                version.ProjectId,
                displayName,
                kind,
                version.Id,
                version.VersionNumber,
                [file.Filename],
                DateTimeOffset.UtcNow));
        }

        foreach (var dependency in version.Dependencies.Where(d =>
                     string.Equals(d.DependencyType, "required", StringComparison.OrdinalIgnoreCase)))
        {
            if (!string.IsNullOrWhiteSpace(dependency.VersionId))
            {
                var dependencyVersion = await GetVersionByIdAsync(dependency.VersionId, cancellationToken);
                if (dependencyVersion is not null && IsCompatible(dependencyVersion, kind, target))
                {
                    if (!string.IsNullOrWhiteSpace(dependencyVersion.ProjectId) &&
                        visitedProjects.Add(dependencyVersion.ProjectId))
                    {
                        await InstallVersionAsync(
                            dependencyVersion,
                            dependency.FileName ?? dependencyVersion.Name,
                            kind,
                            target,
                            folder,
                            visitedProjects,
                            installedFiles,
                            installedEntries,
                            status,
                            cancellationToken);
                    }
                }
                else if (!string.IsNullOrWhiteSpace(dependency.ProjectId))
                {
                    await InstallProjectAsync(
                        dependency.ProjectId,
                        dependency.FileName ?? dependency.ProjectId,
                        kind,
                        target,
                        folder,
                        visitedProjects,
                        installedFiles,
                        installedEntries,
                        status,
                        cancellationToken);
                }
            }
            else if (!string.IsNullOrWhiteSpace(dependency.ProjectId))
            {
                await InstallProjectAsync(
                    dependency.ProjectId,
                    dependency.FileName ?? dependency.ProjectId,
                    kind,
                    target,
                    folder,
                    visitedProjects,
                    installedFiles,
                    installedEntries,
                    status,
                    cancellationToken);
            }
        }
    }

    private async Task<VersionDto?> FindLatestVersionAsync(
        string projectId,
        ContentKind kind,
        ClientTarget target,
        CancellationToken cancellationToken)
    {
        var parameters = new List<string>
        {
            $"game_versions={Uri.EscapeDataString(JsonSerializer.Serialize(new[] { target.MinecraftVersion }))}",
            "include_changelog=false",
        };

        if (kind == ContentKind.Mods)
        {
            parameters.Add($"loaders={Uri.EscapeDataString(JsonSerializer.Serialize(new[] { target.ModrinthLoader }))}");
        }
        else if (kind == ContentKind.ResourcePacks)
        {
            parameters.Add($"loaders={Uri.EscapeDataString(JsonSerializer.Serialize(new[] { "minecraft" }))}");
        }

        var url = $"https://api.modrinth.com/v2/project/{Uri.EscapeDataString(projectId)}/version?{string.Join("&", parameters)}";
        using var response = await _http.GetAsync(url, cancellationToken);
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        var versions = JsonSerializer.Deserialize<List<VersionDto>>(json, JsonOptions) ?? [];

        return versions
            .Where(v => v.Files.Count > 0)
            .OrderByDescending(v => string.Equals(v.VersionType, "release", StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(v => v.DatePublished)
            .FirstOrDefault();
    }

    private async Task<VersionDto?> GetVersionByIdAsync(string versionId, CancellationToken cancellationToken)
    {
        using var response = await _http.GetAsync(
            $"https://api.modrinth.com/v2/version/{Uri.EscapeDataString(versionId)}",
            cancellationToken);
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        return JsonSerializer.Deserialize<VersionDto>(json, JsonOptions);
    }

    private static bool IsCompatible(VersionDto version, ContentKind kind, ClientTarget target)
    {
        if (string.IsNullOrWhiteSpace(target.MinecraftVersion))
        {
            return false;
        }

        if (!version.GameVersions.Contains(target.MinecraftVersion, StringComparer.OrdinalIgnoreCase))
        {
            return false;
        }

        return kind != ContentKind.Mods ||
               version.Loaders.Contains(target.ModrinthLoader, StringComparer.OrdinalIgnoreCase);
    }

    private async Task DownloadFileAsync(
        VersionFileDto file,
        string folder,
        CancellationToken cancellationToken)
    {
        var safeName = Path.GetFileName(file.Filename);
        if (string.IsNullOrWhiteSpace(safeName))
        {
            throw new InvalidOperationException("El archivo no tiene un nombre válido.");
        }

        var destination = Path.Combine(folder, safeName);
        if (File.Exists(destination) && new FileInfo(destination).Length > 0)
        {
            return;
        }

        var tempPath = destination + ".download";
        try
        {
            using var response = await _http.GetAsync(file.Url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            response.EnsureSuccessStatusCode();

            {
                await using var input = await response.Content.ReadAsStreamAsync(cancellationToken);
                await using var output = File.Create(tempPath);
                await input.CopyToAsync(output, cancellationToken);
                await output.FlushAsync(cancellationToken);
            }

            if (file.Hashes is not null && file.Hashes.TryGetValue("sha1", out var expectedSha1))
            {
                await using var stream = File.OpenRead(tempPath);
                var hash = await SHA1.HashDataAsync(stream, cancellationToken);
                var actual = Convert.ToHexString(hash).ToLowerInvariant();
                if (!string.Equals(actual, expectedSha1.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    File.Delete(tempPath);
                    throw new InvalidOperationException("El archivo descargado no coincide con el hash de Modrinth.");
                }
            }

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

    private string GetInstallFolder(ContentKind kind, ClientTarget target)
    {
        var baseDirectory = string.IsNullOrWhiteSpace(target.InstallDirectory)
            ? _minecraft.GameDirectory
            : target.InstallDirectory;
        var folderName = kind switch
        {
            ContentKind.Mods => "mods",
            ContentKind.ResourcePacks => "resourcepacks",
            ContentKind.Shaders => "shaderpacks",
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };

        return Path.Combine(baseDirectory, folderName);
    }

    private static string GetProjectType(ContentKind kind)
    {
        return kind switch
        {
            ContentKind.Mods => "mod",
            ContentKind.ResourcePacks => "resourcepack",
            ContentKind.Shaders => "shader",
            ContentKind.ModPacks => "modpack",
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
    }

    private sealed class SearchResponse
    {
        [JsonPropertyName("hits")]
        public List<SearchHit> Hits { get; set; } = [];

        [JsonPropertyName("total_hits")]
        public int TotalHits { get; set; }
    }

    private sealed class SearchHit
    {
        [JsonPropertyName("project_id")]
        public string ProjectId { get; set; } = string.Empty;

        [JsonPropertyName("title")]
        public string Title { get; set; } = string.Empty;

        [JsonPropertyName("description")]
        public string Description { get; set; } = string.Empty;

        [JsonPropertyName("author")]
        public string Author { get; set; } = string.Empty;

        [JsonPropertyName("project_type")]
        public string ProjectType { get; set; } = string.Empty;

        [JsonPropertyName("downloads")]
        public long Downloads { get; set; }

        [JsonPropertyName("categories")]
        public List<string> Categories { get; set; } = [];

        [JsonPropertyName("icon_url")]
        public string? IconUrl { get; set; }
    }

    private sealed class ProjectDto
    {
        [JsonPropertyName("id")]
        public string? Id { get; set; }

        [JsonPropertyName("title")]
        public string? Title { get; set; }

        [JsonPropertyName("description")]
        public string? Description { get; set; }

        [JsonPropertyName("body")]
        public string? Body { get; set; }

        [JsonPropertyName("project_type")]
        public string? ProjectType { get; set; }

        [JsonPropertyName("downloads")]
        public long Downloads { get; set; }

        [JsonPropertyName("followers")]
        public long Followers { get; set; }

        [JsonPropertyName("icon_url")]
        public string? IconUrl { get; set; }

        [JsonPropertyName("categories")]
        public List<string>? Categories { get; set; }

        [JsonPropertyName("additional_categories")]
        public List<string>? AdditionalCategories { get; set; }

        [JsonPropertyName("game_versions")]
        public List<string>? GameVersions { get; set; }

        [JsonPropertyName("loaders")]
        public List<string>? Loaders { get; set; }

        [JsonPropertyName("gallery")]
        public List<ProjectGalleryDto>? Gallery { get; set; }

        [JsonPropertyName("client_side")]
        public string? ClientSide { get; set; }

        [JsonPropertyName("server_side")]
        public string? ServerSide { get; set; }
    }

    private sealed class ProjectGalleryDto
    {
        [JsonPropertyName("url")]
        public string? Url { get; set; }

        [JsonPropertyName("raw_url")]
        public string? RawUrl { get; set; }

        [JsonPropertyName("featured")]
        public bool Featured { get; set; }

        [JsonPropertyName("title")]
        public string? Title { get; set; }

        [JsonPropertyName("description")]
        public string? Description { get; set; }
    }

    private sealed class VersionDto
    {
        [JsonPropertyName("id")]
        public string Id { get; set; } = string.Empty;

        [JsonPropertyName("project_id")]
        public string ProjectId { get; set; } = string.Empty;

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("version_number")]
        public string VersionNumber { get; set; } = string.Empty;

        [JsonPropertyName("game_versions")]
        public List<string> GameVersions { get; set; } = [];

        [JsonPropertyName("loaders")]
        public List<string> Loaders { get; set; } = [];

        [JsonPropertyName("version_type")]
        public string VersionType { get; set; } = string.Empty;

        [JsonPropertyName("date_published")]
        public DateTimeOffset DatePublished { get; set; }

        [JsonPropertyName("files")]
        public List<VersionFileDto> Files { get; set; } = [];

        [JsonPropertyName("dependencies")]
        public List<DependencyDto> Dependencies { get; set; } = [];
    }

    private sealed class VersionFileDto
    {
        [JsonPropertyName("url")]
        public string Url { get; set; } = string.Empty;

        [JsonPropertyName("filename")]
        public string Filename { get; set; } = string.Empty;

        [JsonPropertyName("primary")]
        public bool Primary { get; set; }

        [JsonPropertyName("size")]
        public long Size { get; set; }

        [JsonPropertyName("hashes")]
        public Dictionary<string, string>? Hashes { get; set; }
    }

    private sealed class DependencyDto
    {
        [JsonPropertyName("version_id")]
        public string? VersionId { get; set; }

        [JsonPropertyName("project_id")]
        public string? ProjectId { get; set; }

        [JsonPropertyName("file_name")]
        public string? FileName { get; set; }

        [JsonPropertyName("dependency_type")]
        public string DependencyType { get; set; } = string.Empty;
    }
}
