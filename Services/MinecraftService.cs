using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using CmlLib.Core;
using CmlLib.Core.Auth;
using CmlLib.Core.Installers;
using CmlLib.Core.Installer.Forge;
using CmlLib.Core.Installer.Forge.Versions;
using CmlLib.Core.Installer.NeoForge;
using CmlLib.Core.ModLoaders.QuiltMC;
using CmlLib.Core.ProcessBuilder;
using TorettoLauncher.Models;

namespace TorettoLauncher.Services;

public sealed class MinecraftService
{
    private static readonly Regex MinecraftVersionPattern = new(
        @"^\d+(\.\d+){1,3}([+\-][A-Za-z0-9._-]+)?$",
        RegexOptions.Compiled);

    private readonly MinecraftPath _path;
    private readonly MinecraftLauncher _launcher;
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromMinutes(15) };

    public MinecraftService()
    {
        // In normal use the game files are stored in the user's .minecraft folder.
        // TORETTO_GAME_DIR is an override for portable installs and development testing.
        var gameDirectory = Environment.GetEnvironmentVariable("TORETTO_GAME_DIR");
        _path = string.IsNullOrWhiteSpace(gameDirectory)
            ? new MinecraftPath()
            : new MinecraftPath(gameDirectory);
        _launcher = new MinecraftLauncher(_path);
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("TorettoLauncher/1.0.1Beta (Minecraft launcher)");
    }

    public string GameDirectory => _path.BasePath;

    public async Task<IReadOnlyList<VersionOption>> GetVersionsAsync(
        bool includeSnapshots = false,
        CancellationToken cancellationToken = default)
    {
        var versions = await _launcher.GetAllVersionsAsync(cancellationToken);
        return versions
            .Where(v => string.Equals(v.Type, "release", StringComparison.OrdinalIgnoreCase) ||
                        (includeSnapshots &&
                         string.Equals(v.Type, "snapshot", StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(v => v.ReleaseTime)
            .Select(v => new VersionOption(v.Name, v.Type ?? string.Empty, v.ReleaseTime))
            .ToList();
    }

    public Task<IReadOnlyList<VersionOption>> GetReleaseVersionsAsync(CancellationToken cancellationToken = default)
    {
        return GetVersionsAsync(includeSnapshots: false, cancellationToken);
    }

    public IReadOnlyList<InstalledVersionInfo> GetInstalledVersions()
    {
        var result = new List<InstalledVersionInfo>();

        try
        {
            if (!Directory.Exists(_path.Versions))
            {
                return result;
            }

            foreach (var directory in Directory.EnumerateDirectories(_path.Versions))
            {
                var name = Path.GetFileName(directory);
                var jsonPath = Path.Combine(directory, name + ".json");
                if (string.IsNullOrWhiteSpace(name) || !File.Exists(jsonPath))
                {
                    continue;
                }

                var type = "local";
                try
                {
                    using var document = JsonDocument.Parse(File.ReadAllText(jsonPath));
                    if (document.RootElement.TryGetProperty("type", out var typeElement) &&
                        typeElement.ValueKind == JsonValueKind.String &&
                        !string.IsNullOrWhiteSpace(typeElement.GetString()))
                    {
                        type = typeElement.GetString()!;
                    }
                }
                catch
                {
                    // A malformed local version still shows up; launching it will report the real error.
                }

                result.Add(new InstalledVersionInfo(name, type));
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"No se pudieron leer las versiones instaladas: {ex}");
        }

        return result
            .OrderByDescending(v => v.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public IReadOnlyList<ClientTarget> GetClientTargets()
    {
        var targets = new List<ClientTarget>();

        try
        {
            if (!Directory.Exists(_path.Versions))
            {
                return targets;
            }

            foreach (var directory in Directory.EnumerateDirectories(_path.Versions))
            {
                var versionName = Path.GetFileName(directory);
                var jsonPath = Path.Combine(directory, versionName + ".json");
                if (!File.Exists(jsonPath))
                {
                    continue;
                }

                try
                {
                    using var document = JsonDocument.Parse(File.ReadAllText(jsonPath));
                    var root = document.RootElement;
                    var id = TryGetString(root, "id") ?? versionName;
                    var mainClass = TryGetString(root, "mainClass") ?? string.Empty;
                    var libraries = GetLibraryNames(root);
                    var minecraftVersion = ResolveMinecraftVersion(versionName, _path.Versions);
                    var loader = DetectLoader(id, mainClass, libraries);
                    var hasIris = libraries.Any(l => l.Contains("iris", StringComparison.OrdinalIgnoreCase)) ||
                                  id.Contains("iris", StringComparison.OrdinalIgnoreCase);
                    targets.Add(new ClientTarget(versionName, minecraftVersion, loader, hasIris));
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"No se pudo analizar el perfil {versionName}: {ex}");
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"No se pudieron analizar los perfiles de cliente: {ex}");
        }

        return targets
            .OrderByDescending(t => t.HasKnownMinecraftVersion)
            .ThenBy(t => t.Loader == "Vanilla" ? 1 : 0)
            .ThenBy(t => t.Loader, StringComparer.OrdinalIgnoreCase)
            .ThenByDescending(t => t.VersionName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task<string> InstallFabricLoaderAsync(
        string minecraftVersion,
        IProgress<InstallerProgressChangedEventArgs>? fileProgress,
        IProgress<ByteProgress>? byteProgress,
        IProgress<string>? status,
        CancellationToken cancellationToken = default,
        string? loaderVersionOverride = null)
    {
        if (string.IsNullOrWhiteSpace(minecraftVersion))
        {
            throw new ArgumentException("Elegí una versión de Minecraft.", nameof(minecraftVersion));
        }

        string loaderVersion;
        if (!string.IsNullOrWhiteSpace(loaderVersionOverride))
        {
            loaderVersion = loaderVersionOverride.Trim();
        }
        else
        {
            status?.Report("Buscando loader de Fabric...");
            using var loaderDocument = JsonDocument.Parse(await _http.GetStringAsync(
                $"https://meta.fabricmc.net/v2/versions/loader/{Uri.EscapeDataString(minecraftVersion)}",
                cancellationToken));
            var loaders = loaderDocument.RootElement.EnumerateArray().ToList();
            if (loaders.Count == 0)
            {
                throw new InvalidOperationException($"Fabric no tiene un loader disponible para Minecraft {minecraftVersion}.");
            }

            var selectedLoader = loaders.FirstOrDefault(entry =>
                entry.TryGetProperty("loader", out var loader) &&
                loader.TryGetProperty("stable", out var stable) &&
                stable.ValueKind == JsonValueKind.True);
            if (selectedLoader.ValueKind == JsonValueKind.Undefined)
            {
                selectedLoader = loaders[0];
            }

            loaderVersion = selectedLoader.GetProperty("loader").GetProperty("version").GetString()
                ?? throw new InvalidOperationException("Fabric no devolvió una versión de loader.");
        }

        status?.Report($"Descargando perfil de Fabric {loaderVersion}...");
        var profileJson = await _http.GetStringAsync(
            $"https://meta.fabricmc.net/v2/versions/loader/{Uri.EscapeDataString(minecraftVersion)}/{Uri.EscapeDataString(loaderVersion)}/profile/json",
            cancellationToken);
        using var profileDocument = JsonDocument.Parse(profileJson);
        var versionId = profileDocument.RootElement.GetProperty("id").GetString()
            ?? throw new InvalidOperationException("Fabric no devolvió un identificador de perfil.");

        var targetDirectory = Path.Combine(_path.Versions, versionId);
        var versionJsonPath = Path.Combine(targetDirectory, versionId + ".json");
        if (File.Exists(versionJsonPath))
        {
            status?.Report($"Fabric {loaderVersion} ya está instalado.");
            return versionId;
        }

        Directory.CreateDirectory(targetDirectory);
        await File.WriteAllTextAsync(versionJsonPath, profileJson, new UTF8Encoding(false), cancellationToken);

        status?.Report($"Instalando librerías de Fabric {loaderVersion}...");
        var launcher = new MinecraftLauncher(_path);
        if (fileProgress is null || byteProgress is null)
        {
            await launcher.InstallAsync(versionId, cancellationToken);
        }
        else
        {
            await launcher.InstallAsync(versionId, fileProgress, byteProgress, cancellationToken);
        }

        status?.Report($"Fabric {loaderVersion} listo para Minecraft {minecraftVersion}.");
        return versionId;
    }

    public Task<string> InstallLoaderAsync(
        string loader,
        string minecraftVersion,
        IProgress<InstallerProgressChangedEventArgs>? fileProgress,
        IProgress<ByteProgress>? byteProgress,
        IProgress<string>? status,
        CancellationToken cancellationToken = default,
        string? loaderVersionOverride = null)
    {
        return loader.Trim().ToLowerInvariant() switch
        {
            "fabric" => InstallFabricLoaderAsync(
                minecraftVersion,
                fileProgress,
                byteProgress,
                status,
                cancellationToken,
                loaderVersionOverride),
            "quilt" => InstallQuiltLoaderAsync(
                minecraftVersion,
                fileProgress,
                byteProgress,
                status,
                cancellationToken,
                loaderVersionOverride),
            "forge" => InstallForgeLoaderAsync(
                minecraftVersion,
                fileProgress,
                byteProgress,
                status,
                cancellationToken,
                loaderVersionOverride),
            "neoforge" => InstallNeoForgeLoaderAsync(
                minecraftVersion,
                fileProgress,
                byteProgress,
                status,
                cancellationToken,
                loaderVersionOverride),
            _ => throw new InvalidOperationException($"El loader '{loader}' no está soportado."),
        };
    }

    private async Task<string> InstallQuiltLoaderAsync(
        string minecraftVersion,
        IProgress<InstallerProgressChangedEventArgs>? fileProgress,
        IProgress<ByteProgress>? byteProgress,
        IProgress<string>? status,
        CancellationToken cancellationToken,
        string? loaderVersionOverride)
    {
        status?.Report("Buscando loader de Quilt...");
        var installer = new QuiltInstaller(_http);
        IReadOnlyList<QuiltLoader> loaders;
        try
        {
            loaders = (await installer.GetLoaders(minecraftVersion)).ToList();
        }
        catch (HttpRequestException ex)
        {
            throw new InvalidOperationException(
                $"Quilt no tiene un loader disponible para Minecraft {minecraftVersion}.", ex);
        }

        if (loaders.Count == 0)
        {
            throw new InvalidOperationException(
                $"Quilt no tiene un loader disponible para Minecraft {minecraftVersion}.");
        }

        string? loaderVersion;
        if (!string.IsNullOrWhiteSpace(loaderVersionOverride))
        {
            loaderVersion = loaderVersionOverride.Trim();
        }
        else
        {
            loaderVersion = loaders.FirstOrDefault(l => l.Stable)?.Version
                            ?? loaders[0].Version;
        }

        if (string.IsNullOrWhiteSpace(loaderVersion))
        {
            throw new InvalidOperationException(
                $"Quilt no devolvió una versión de loader para Minecraft {minecraftVersion}.");
        }

        var resolvedLoaderVersion = loaderVersion;
        var versionId = QuiltInstaller.GetVersionName(minecraftVersion, resolvedLoaderVersion);
        var quiltJson = Path.Combine(_path.Versions, versionId, versionId + ".json");
        if (File.Exists(quiltJson))
        {
            status?.Report($"Quilt {resolvedLoaderVersion} ya está instalado.");
            return versionId;
        }

        status?.Report($"Instalando Quilt {resolvedLoaderVersion}...");
        await installer.Install(minecraftVersion, resolvedLoaderVersion, _path, versionId);
        var launcher = new MinecraftLauncher(_path);
        if (fileProgress is null || byteProgress is null)
        {
            await launcher.InstallAsync(versionId, cancellationToken);
        }
        else
        {
            await launcher.InstallAsync(versionId, fileProgress, byteProgress, cancellationToken);
        }

        status?.Report($"Quilt {resolvedLoaderVersion} listo para Minecraft {minecraftVersion}.");
        return versionId;
    }

    private async Task<string> InstallForgeLoaderAsync(
        string minecraftVersion,
        IProgress<InstallerProgressChangedEventArgs>? fileProgress,
        IProgress<ByteProgress>? byteProgress,
        IProgress<string>? status,
        CancellationToken cancellationToken,
        string? loaderVersionOverride)
    {
        status?.Report("Buscando loader de Forge...");
        var launcher = new MinecraftLauncher(_path);
        var versionLoader = new ForgeVersionLoader(_http);
        var versions = (await versionLoader.GetForgeVersions(minecraftVersion)).ToList();
        if (versions.Count == 0)
        {
            throw new InvalidOperationException(
                $"Forge no tiene un loader disponible para Minecraft {minecraftVersion}.");
        }

        ForgeVersion forgeVersion;
        if (!string.IsNullOrWhiteSpace(loaderVersionOverride))
        {
            forgeVersion = versions.FirstOrDefault(v =>
                string.Equals(v.ForgeVersionName, loaderVersionOverride.Trim(), StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException(
                    $"Forge {loaderVersionOverride} no está disponible para Minecraft {minecraftVersion}.");
        }
        else
        {
            forgeVersion = versions.FirstOrDefault(v => v.IsRecommendedVersion)
                           ?? versions.FirstOrDefault(v => v.IsLatestVersion)
                           ?? versions[0];
        }

        var forgeInstaller = new ForgeInstallerVersionMapper().CreateInstaller(forgeVersion);
        var installedJson = Path.Combine(_path.Versions, forgeInstaller.VersionName, forgeInstaller.VersionName + ".json");
        if (File.Exists(installedJson))
        {
            status?.Report($"Forge {forgeVersion.ForgeVersionName} ya está instalado.");
            return forgeInstaller.VersionName;
        }

        status?.Report($"Preparando Minecraft {minecraftVersion} para Forge...");
        var baseVersion = await launcher.GetVersionAsync(minecraftVersion, cancellationToken);
        await launcher.InstallAsync(baseVersion, fileProgress, byteProgress, cancellationToken);

        var javaPath = await GetJavaPathAsync(minecraftVersion, cancellationToken)
                       ?? throw new InvalidOperationException(
                           $"No se encontró Java para instalar Forge en Minecraft {minecraftVersion}.");
        status?.Report($"Instalando Forge {forgeVersion.ForgeVersionName}...");
        var options = CreateForgeOptions(fileProgress, byteProgress, status, cancellationToken);
        options.JavaPath = javaPath;
        await forgeInstaller.Install(_path, launcher.GameInstaller, options);
        status?.Report($"Forge {forgeVersion.ForgeVersionName} listo para Minecraft {minecraftVersion}.");
        return forgeInstaller.VersionName;
    }

    private async Task<string> InstallNeoForgeLoaderAsync(
        string minecraftVersion,
        IProgress<InstallerProgressChangedEventArgs>? fileProgress,
        IProgress<ByteProgress>? byteProgress,
        IProgress<string>? status,
        CancellationToken cancellationToken,
        string? loaderVersionOverride)
    {
        status?.Report("Buscando loader de NeoForge...");
        var installer = new NeoForgeInstaller(new MinecraftLauncher(_path), _http);
        var versions = (await installer.GetNeoForgeVersions(minecraftVersion)).ToList();
        if (versions.Count == 0)
        {
            throw new InvalidOperationException(
                $"NeoForge no tiene un loader disponible para Minecraft {minecraftVersion}.");
        }

        CmlLib.Core.Installer.Forge.Versions.NeoForgeVersion neoForgeVersion;
        if (!string.IsNullOrWhiteSpace(loaderVersionOverride))
        {
            neoForgeVersion = versions.FirstOrDefault(v =>
                string.Equals(v.NeoForgeVersionName, loaderVersionOverride.Trim(), StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException(
                    $"NeoForge {loaderVersionOverride} no está disponible para Minecraft {minecraftVersion}.");
        }
        else
        {
            neoForgeVersion = versions[0];
        }

        var expectedVersionId = $"neoforge-{neoForgeVersion.NeoForgeVersionName}";
        var neoJson = Path.Combine(_path.Versions, expectedVersionId, expectedVersionId + ".json");
        if (File.Exists(neoJson))
        {
            status?.Report($"NeoForge {neoForgeVersion.NeoForgeVersionName} ya está instalado.");
            return expectedVersionId;
        }

        status?.Report($"Instalando NeoForge {neoForgeVersion.NeoForgeVersionName}...");
        var options = CreateForgeOptions(fileProgress, byteProgress, status, cancellationToken);
        var versionId = await installer.Install(neoForgeVersion, options);
        status?.Report($"NeoForge {neoForgeVersion.NeoForgeVersionName} listo para Minecraft {minecraftVersion}.");
        return versionId;
    }

    private static ForgeInstallOptions CreateForgeOptions(
        IProgress<InstallerProgressChangedEventArgs>? fileProgress,
        IProgress<ByteProgress>? byteProgress,
        IProgress<string>? status,
        CancellationToken cancellationToken)
    {
        return new ForgeInstallOptions
        {
            FileProgress = fileProgress,
            ByteProgress = byteProgress,
            InstallerOutput = status,
            CancellationToken = cancellationToken,
        };
    }

    public async Task InstallVersionAsync(
        string versionName,
        IProgress<InstallerProgressChangedEventArgs>? fileProgress,
        IProgress<ByteProgress>? byteProgress,
        CancellationToken cancellationToken = default)
    {
        if (fileProgress is null || byteProgress is null)
        {
            await _launcher.InstallAsync(versionName, cancellationToken);
            return;
        }

        await _launcher.InstallAsync(versionName, fileProgress, byteProgress, cancellationToken);
    }

    public async Task<string?> GetJavaPathAsync(
        string versionName,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var version = await _launcher.GetVersionAsync(versionName, cancellationToken);
            var javaPath = _launcher.GetJavaPath(version);
            if (string.IsNullOrWhiteSpace(javaPath))
            {
                javaPath = _launcher.GetDefaultJavaPath();
            }

            return string.IsNullOrWhiteSpace(javaPath) ? null : javaPath;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"No se pudo resolver Java para {versionName}: {ex}");
            return null;
        }
    }

    public async Task<Process> BuildLaunchProcessAsync(
        string versionName,
        OfflineAccount account,
        CancellationToken cancellationToken = default,
        IReadOnlyList<string>? extraJvmArgs = null)
    {
        var session = MSession.CreateOfflineSession(account.Name);
        // CmlLib generates a random UUID for its helper session; use the stable offline UUID
        // stored by TorettoLauncher so worlds and player data stay consistent.
        session.UUID = account.Uuid.Replace("-", string.Empty, StringComparison.Ordinal);

        var launchOption = new MLaunchOption
        {
            Session = session,
            MaximumRamMb = 4096,
            MinimumRamMb = 1024,
            GameLauncherName = "TorettoLauncher",
            GameLauncherVersion = "1.0.1Beta",
        };

        if (extraJvmArgs is { Count: > 0 })
        {
            launchOption.ExtraJvmArguments =
            [
                .. MLaunchOption.DefaultExtraJvmArguments,
                new MArgument { Values = extraJvmArgs.ToArray() },
            ];
        }

        return await _launcher.BuildProcessAsync(versionName, launchOption, cancellationToken);
    }

    private static string? TryGetString(JsonElement element, string propertyName)
    {
        return element.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
    }

    private static List<string> GetLibraryNames(JsonElement root)
    {
        var libraries = new List<string>();
        if (root.TryGetProperty("libraries", out var librariesElement) &&
            librariesElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var library in librariesElement.EnumerateArray())
            {
                var name = TryGetString(library, "name");
                if (!string.IsNullOrWhiteSpace(name))
                {
                    libraries.Add(name);
                }
            }
        }

        return libraries;
    }

    private static string DetectLoader(string id, string mainClass, IReadOnlyList<string> libraries)
    {
        if (libraries.Any(l => l.Contains("quilt-loader", StringComparison.OrdinalIgnoreCase)) ||
            mainClass.Contains("quiltmc", StringComparison.OrdinalIgnoreCase) ||
            id.Contains("quilt", StringComparison.OrdinalIgnoreCase))
        {
            return "Quilt";
        }

        if (libraries.Any(l => l.Contains("neoforged", StringComparison.OrdinalIgnoreCase)) ||
            id.Contains("neoforge", StringComparison.OrdinalIgnoreCase))
        {
            return "NeoForge";
        }

        if (libraries.Any(l => l.Contains("minecraftforge", StringComparison.OrdinalIgnoreCase)) ||
            id.Contains("forge", StringComparison.OrdinalIgnoreCase))
        {
            return "Forge";
        }

        if (libraries.Any(l => l.Contains("fabric-loader", StringComparison.OrdinalIgnoreCase)) ||
            mainClass.Contains("fabricmc", StringComparison.OrdinalIgnoreCase) ||
            id.Contains("fabric", StringComparison.OrdinalIgnoreCase))
        {
            return "Fabric";
        }

        return "Vanilla";
    }

    private static string? ResolveMinecraftVersion(string versionName, string versionsDirectory, int depth = 0)
    {
        if (depth > 6 || string.IsNullOrWhiteSpace(versionName))
        {
            return null;
        }

        var jsonPath = Path.Combine(versionsDirectory, versionName, versionName + ".json");
        if (!File.Exists(jsonPath))
        {
            return LooksLikeMinecraftVersion(versionName) ? versionName : null;
        }

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(jsonPath));
            var root = document.RootElement;
            var inherited = TryGetString(root, "inheritsFrom");
            if (!string.IsNullOrWhiteSpace(inherited))
            {
                return ResolveMinecraftVersion(inherited, versionsDirectory, depth + 1)
                       ?? (LooksLikeMinecraftVersion(inherited) ? inherited : null);
            }

            var id = TryGetString(root, "id");
            if (!string.IsNullOrWhiteSpace(id) && LooksLikeMinecraftVersion(id))
            {
                return id;
            }

            foreach (var library in GetLibraryNames(root))
            {
                const string intermediaryPrefix = "net.fabricmc:intermediary:";
                if (library.StartsWith(intermediaryPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    var parts = library.Split(':');
                    if (parts.Length >= 3 && LooksLikeMinecraftVersion(parts[2]))
                    {
                        return parts[2];
                    }
                }
            }

            return null;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"No se pudo resolver la versión de Minecraft para {versionName}: {ex}");
            return LooksLikeMinecraftVersion(versionName) ? versionName : null;
        }
    }

    private static bool LooksLikeMinecraftVersion(string value)
    {
        return MinecraftVersionPattern.IsMatch(value.Trim());
    }
}
