using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using TorettoLauncher.Models;

namespace TorettoLauncher.Services;

public sealed class ServerSyncClientService
{
    private static readonly string[] ManagedDirectories =
    [
        "mods",
        "config",
        "defaultconfigs",
        "kubejs",
        "scripts",
        "resourcepacks",
    ];

    private readonly MinecraftService _minecraft;
    private readonly InstanceManagerService _instances;
    private readonly HttpClient _http;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public ServerSyncClientService(
        MinecraftService minecraft,
        InstanceManagerService instances)
    {
        _minecraft = minecraft;
        _instances = instances;
        var handler = new HttpClientHandler { UseProxy = false };
        _http = new HttpClient(handler) { Timeout = TimeSpan.FromMinutes(20) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("TorettoLauncher/1.0.2Beta (Minecraft launcher)");
    }

    private static string ConnectionErrorMessage(ServerEndpoint endpoint)
    {
        var host = endpoint.Host;
        if (host.EndsWith(".ply.gg", StringComparison.OrdinalIgnoreCase) ||
            host.EndsWith(".playit.gg", StringComparison.OrdinalIgnoreCase))
        {
            return "El túnel gratuito de playit.gg solo transporta el juego, no la sincronización de contenido. " +
                   "Para conectar con mods y skins por Internet, el host tiene que abrir el puerto o usar playit Premium.";
        }

        return "No se pudo contactar al servidor de TorettoLauncher en esa dirección.";
    }

    public async Task<ServerJoinTarget> PrepareAsync(
        string address,
        IProgress<string>? status,
        CancellationToken cancellationToken = default)
    {
        if (!ServerEndpoint.TryParse(address, out var endpoint) || endpoint is null)
        {
            throw new InvalidOperationException("Escribí una dirección válida, por ejemplo 192.168.1.10:25565.");
        }

        status?.Report($"Consultando el servidor {endpoint.DisplayAddress}...");
        var baseUri = endpoint.BuildBaseUri();
        var manifestUri = new Uri(baseUri, "toretto/manifest");
        ServerManifest manifest;

        using (var discoveryCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
        {
            discoveryCts.CancelAfter(TimeSpan.FromSeconds(5));
            try
            {
                using var response = await _http.GetAsync(manifestUri, discoveryCts.Token);
                if (!response.IsSuccessStatusCode)
                {
                    throw new InvalidOperationException(
                        "Ese servidor no tiene la sincronización de contenido de TorettoLauncher habilitada.");
                }

                var json = await response.Content.ReadAsStringAsync(discoveryCts.Token);
                manifest = JsonSerializer.Deserialize<ServerManifest>(json, JsonOptions)
                    ?? throw new InvalidOperationException("El servidor devolvió un manifiesto inválido.");
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new InvalidOperationException(ConnectionErrorMessage(endpoint));
            }
            catch (HttpRequestException)
            {
                throw new InvalidOperationException(ConnectionErrorMessage(endpoint));
            }
            catch (IOException)
            {
                throw new InvalidOperationException(ConnectionErrorMessage(endpoint));
            }
        }

        if (manifest.SchemaVersion != 1)
        {
            throw new InvalidOperationException("El servidor usa una versión de manifiesto no compatible.");
        }

        if (string.IsNullOrWhiteSpace(manifest.ServerId) ||
            string.IsNullOrWhiteSpace(manifest.MinecraftVersion) ||
            string.IsNullOrWhiteSpace(manifest.Loader) ||
            string.IsNullOrWhiteSpace(manifest.LoaderVersion))
        {
            throw new InvalidOperationException("El servidor devolvió un manifiesto incompleto.");
        }

        var loader = manifest.Loader.Trim().ToLowerInvariant() switch
        {
            "fabric" => "Fabric",
            "forge" => "Forge",
            "neoforge" => "NeoForge",
            "quilt" => "Quilt",
            _ => throw new InvalidOperationException(
                $"La sincronización automática no soporta el loader {manifest.Loader}."),
        };

        status?.Report($"Instalando {loader} {manifest.LoaderVersion} para Minecraft {manifest.MinecraftVersion}...");
        var versionId = await _minecraft.InstallLoaderAsync(
            loader,
            manifest.MinecraftVersion,
            null,
            null,
            status,
            cancellationToken,
            manifest.LoaderVersion);

        var instanceId = "srv-" + ShortHash(manifest.ServerId);
        var existing = _instances.FindInstance(instanceId);
        var instanceDirectory = _instances.GetInstanceDirectory(instanceId);
        Directory.CreateDirectory(instanceDirectory);
        _instances.EnsureSharedLinks(instanceDirectory);

        var manifestPaths = manifest.Files
            .Select(f => f.Path)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        CleanStaleFiles(instanceDirectory, manifestPaths, status);
        EnsureQuickPlayOptions(instanceDirectory);

        var filesRoot = Path.GetFullPath(instanceDirectory);
        for (var i = 0; i < manifest.Files.Count; i++)
        {
            var file = manifest.Files[i];
            status?.Report($"Descargando contenido del servidor ({i + 1}/{manifest.Files.Count})...");
            await DownloadManifestFileAsync(file, baseUri, filesRoot, cancellationToken);
        }

        var name = string.IsNullOrWhiteSpace(manifest.ServerName)
            ? $"Servidor {endpoint.DisplayAddress}"
            : manifest.ServerName;
        var instance = await _instances.CreateInstanceAsync(
            instanceId,
            name,
            manifest.MinecraftVersion,
            loader,
            manifest.LoaderVersion,
            versionId,
            null,
            null,
            endpoint.DisplayAddress,
            existing?.CreatedAt ?? DateTimeOffset.UtcNow,
            cancellationToken);

        status?.Report("Contenido del servidor listo.");
        return new ServerJoinTarget(instance, endpoint, manifest);
    }

    private void EnsureQuickPlayOptions(string instanceDirectory)
    {
        var optionsPath = Path.Combine(instanceDirectory, "options.txt");
        var lines = new List<string>();
        if (File.Exists(optionsPath))
        {
            lines.AddRange(File.ReadAllLines(optionsPath));
        }
        else
        {
            var globalOptionsPath = Path.Combine(_minecraft.GameDirectory, "options.txt");
            if (File.Exists(globalOptionsPath))
            {
                lines.AddRange(File.ReadAllLines(globalOptionsPath));
            }
        }

        SetOption(lines, "onboardAccessibility", "false");
        SetOption(lines, "skipMultiplayerWarning", "true");
        SetOption(lines, "joinedFirstServer", "true");
        SetOption(lines, "tutorialStep", "none");
        File.WriteAllLines(optionsPath, lines, new UTF8Encoding(false));
    }

    private static void SetOption(List<string> lines, string key, string value)
    {
        var prefix = key + ":";
        var index = lines.FindIndex(line => line.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
        if (index >= 0)
        {
            lines[index] = prefix + value;
        }
        else
        {
            lines.Add(prefix + value);
        }
    }

    private void CleanStaleFiles(
        string instanceDirectory,
        HashSet<string> manifestPaths,
        IProgress<string>? status)
    {
        var root = Path.GetFullPath(instanceDirectory);
        var removed = 0;

        foreach (var directoryName in ManagedDirectories)
        {
            var directory = Path.Combine(root, directoryName);
            if (!Directory.Exists(directory))
            {
                continue;
            }

            foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
                if (manifestPaths.Contains(relative))
                {
                    continue;
                }

                try
                {
                    File.Delete(file);
                    removed++;
                }
                catch
                {
                    // A locked or read-only file must not block the whole sync.
                }
            }
        }

        if (removed > 0)
        {
            status?.Report($"Se quitaron {removed} archivo(s) que ya no estaban en el servidor.");
        }
    }

    private async Task DownloadManifestFileAsync(
        ServerManifestFile file,
        Uri baseUri,
        string instanceRoot,
        CancellationToken cancellationToken)
    {
        var destination = SafeCombine(instanceRoot, file.Path);
        if (await MatchesExistingFileAsync(destination, file.Sha1, cancellationToken))
        {
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        var tempPath = destination + ".download";
        try
        {
            var fileUri = new Uri(
                baseUri,
                "toretto/file?path=" + Uri.EscapeDataString(file.Path));
            using var response = await _http.GetAsync(
                fileUri,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);
            response.EnsureSuccessStatusCode();
            await using (var input = await response.Content.ReadAsStreamAsync(cancellationToken))
            await using (var output = File.Create(tempPath))
            {
                await input.CopyToAsync(output, cancellationToken);
                await output.FlushAsync(cancellationToken);
            }

            await VerifySha1Async(tempPath, file.Sha1, cancellationToken);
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

    private static async Task<bool> MatchesExistingFileAsync(
        string path,
        string expectedSha1,
        CancellationToken cancellationToken)
    {
        if (!File.Exists(path) || string.IsNullOrWhiteSpace(expectedSha1))
        {
            return false;
        }

        try
        {
            await VerifySha1Async(path, expectedSha1, cancellationToken);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static async Task VerifySha1Async(
        string path,
        string expectedSha1,
        CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(path);
        var actual = Convert.ToHexString(await SHA1.HashDataAsync(stream, cancellationToken));
        if (!string.Equals(actual, expectedSha1, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("El archivo descargado del servidor no coincide con su hash.");
        }
    }

    private static string SafeCombine(string root, string relativePath)
    {
        var normalized = relativePath.Replace('/', Path.DirectorySeparatorChar).TrimStart(Path.DirectorySeparatorChar);
        var fullRoot = Path.GetFullPath(root);
        var destination = Path.GetFullPath(Path.Combine(fullRoot, normalized));
        if (!destination.StartsWith(fullRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Ruta de archivo inválida del servidor: {relativePath}");
        }

        return destination;
    }

    private static string ShortHash(string value)
    {
        var bytes = SHA1.HashData(Encoding.UTF8.GetBytes(value));
        return Convert.ToHexString(bytes).ToLowerInvariant()[..12];
    }
}
