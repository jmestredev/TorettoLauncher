using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using CmlLib.Core.Installer.Forge.Versions;
using TorettoLauncher.Models;

namespace TorettoLauncher.Services;

public sealed class ServerManagerService
{
    private const string MojangManifestUrl = "https://piston-meta.mojang.com/mc/game/version_manifest_v2.json";
    private readonly MinecraftService _minecraft;
    private readonly ModpackService _modpacks;
    private readonly HttpClient _http;
    private readonly string _serversDirectory;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public string ServersDirectory => _serversDirectory;

    public static bool SupportsAutomaticSync(ServerKind kind)
    {
        return kind is ServerKind.Fabric or ServerKind.Forge or ServerKind.NeoForge;
    }

    public ServerManagerService(MinecraftService minecraft, ModpackService modpacks)
    {
        _minecraft = minecraft;
        _modpacks = modpacks;
        _serversDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "TorettoLauncher",
            "servers");
        Directory.CreateDirectory(_serversDirectory);
        _http = new HttpClient { Timeout = TimeSpan.FromMinutes(15) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("TorettoLauncher/1.0.2Beta");
    }

    public IReadOnlyList<ServerInstance> LoadServers()
    {
        var servers = new List<ServerInstance>();

        try
        {
            foreach (var directory in Directory.EnumerateDirectories(_serversDirectory))
            {
                var metadataPath = Path.Combine(directory, "server.json");
                if (!File.Exists(metadataPath))
                {
                    continue;
                }

                try
                {
                    var server = JsonSerializer.Deserialize<ServerInstance>(File.ReadAllText(metadataPath), JsonOptions);
                    if (server is null)
                    {
                        continue;
                    }

                    server.Id = string.IsNullOrWhiteSpace(server.Id) ? Path.GetFileName(directory) : server.Id;
                    if (string.IsNullOrWhiteSpace(server.JarFile))
                    {
                        server.JarFile = "server.jar";
                    }

                    servers.Add(server);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"No se pudo leer el servidor {directory}: {ex}");
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"No se pudieron cargar los servidores: {ex}");
        }

        return servers
            .OrderByDescending(s => s.CreatedAt)
            .ToList();
    }

    public string GetServerDirectory(ServerInstance instance)
    {
        return Path.Combine(_serversDirectory, instance.Id);
    }

    public async Task<ServerInstance> CreateServerAsync(
        ServerCreateRequest request,
        IProgress<ServerInstallProgress>? progress,
        CancellationToken cancellationToken = default)
    {
        ValidateForSave(request.Name, request.MinecraftVersion, request.Port, request.RamMb, request.MaxPlayers);
        ValidateKind(request.Kind);

        if (!request.EulaAccepted)
        {
            throw new InvalidOperationException("Tenés que aceptar el EULA de Minecraft para crear el servidor.");
        }

        var id = Guid.NewGuid().ToString("N")[..10];
        var directory = Path.Combine(_serversDirectory, id);
        Directory.CreateDirectory(directory);
        var jarFile = GetJarFileName(request.Kind);
        var fabricLoaderVersion = string.Empty;
        var loaderVersion = string.Empty;
        var loaderVersionOverride = string.IsNullOrWhiteSpace(request.LoaderVersionOverride)
            ? null
            : request.LoaderVersionOverride.Trim();

        try
        {
            progress?.Report(new ServerInstallProgress(0, "Preparando la descarga..."));

            switch (request.Kind)
            {
                case ServerKind.Vanilla:
                    await DownloadVanillaServerAsync(request.MinecraftVersion, Path.Combine(directory, jarFile), progress, cancellationToken);
                    break;
                case ServerKind.Paper:
                    await DownloadPaperServerAsync(request.MinecraftVersion, Path.Combine(directory, jarFile), progress, cancellationToken);
                    break;
                case ServerKind.Fabric:
                    fabricLoaderVersion = await DownloadFabricServerAsync(request.MinecraftVersion, Path.Combine(directory, jarFile), progress, cancellationToken, loaderVersionOverride);
                    break;
                case ServerKind.Forge:
                    loaderVersion = await InstallForgeServerAsync(request.MinecraftVersion, directory, progress, cancellationToken, loaderVersionOverride);
                    break;
                case ServerKind.NeoForge:
                    loaderVersion = await InstallNeoForgeServerAsync(request.MinecraftVersion, directory, progress, cancellationToken, loaderVersionOverride);
                    break;
            }

            if (request.Kind is ServerKind.Fabric or ServerKind.Forge or ServerKind.NeoForge)
            {
                Directory.CreateDirectory(Path.Combine(directory, "mods"));
            }
            else if (request.Kind == ServerKind.Paper)
            {
                Directory.CreateDirectory(Path.Combine(directory, "plugins"));
            }

            var instance = new ServerInstance
            {
                Id = id,
                Name = request.Name.Trim(),
                MinecraftVersion = request.MinecraftVersion,
                Kind = request.Kind,
                Port = request.Port,
                RamMb = request.RamMb,
                Motd = request.Motd.Trim(),
                MaxPlayers = request.MaxPlayers,
                OnlineMode = SupportsAutomaticSync(request.Kind),
                JarFile = jarFile,
                FabricLoaderVersion = fabricLoaderVersion,
                LoaderVersion = loaderVersion,
                CreatedAt = DateTimeOffset.UtcNow,
            };

            WriteServerProperties(
                instance,
                directory,
                onlineMode: SupportsAutomaticSync(instance.Kind));
            await File.WriteAllTextAsync(
                Path.Combine(directory, "eula.txt"),
                "#By changing the setting below to TRUE you are indicating your agreement to our EULA.\n#https://aka.ms/MinecraftEULA\neula=true\n",
                new UTF8Encoding(false),
                cancellationToken);
            await SaveMetadataAsync(instance, cancellationToken);

            progress?.Report(new ServerInstallProgress(100, $"{instance.Name} está listo."));
            return instance;
        }
        catch
        {
            try
            {
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, recursive: true);
                }
            }
            catch
            {
                // Preserve the original failure.
            }

            throw;
        }
    }

    public async Task UpdateServerAsync(ServerInstance instance, CancellationToken cancellationToken = default)
    {
        ValidateForSave(instance.Name, instance.MinecraftVersion, instance.Port, instance.RamMb, instance.MaxPlayers);
        var directory = GetServerDirectory(instance);
        if (!Directory.Exists(directory))
        {
            throw new DirectoryNotFoundException("La carpeta del servidor ya no existe.");
        }

        WriteServerProperties(
            instance,
            directory,
            onlineMode: SupportsAutomaticSync(instance.Kind));
        await SaveMetadataAsync(instance, cancellationToken);
    }

    public async Task<Process> CreateServerProcessAsync(
        ServerInstance instance,
        CancellationToken cancellationToken = default,
        int? loopbackPort = null,
        string? authlibServerApiUrl = null)
    {
        var directory = GetServerDirectory(instance);
        var isForgeLike = instance.Kind is ServerKind.Forge or ServerKind.NeoForge;
        string? launchArgumentsFile = null;
        if (isForgeLike)
        {
            launchArgumentsFile = GetLoaderArgumentsPath(instance);
            var launchArgumentsPath = Path.Combine(directory, launchArgumentsFile);
            if (!File.Exists(launchArgumentsPath))
            {
                throw new FileNotFoundException(
                    $"No se encontró el archivo de arranque de {instance.KindLabel}. Volvé a crear el servidor.",
                    launchArgumentsPath);
            }
        }
        else
        {
            var jarPath = Path.Combine(directory, instance.JarFile);
            if (!File.Exists(jarPath))
            {
                throw new FileNotFoundException($"No se encontró el archivo del servidor ({instance.JarFile}).", jarPath);
            }
        }

        var onlineMode = !string.IsNullOrWhiteSpace(authlibServerApiUrl);
        if (loopbackPort.HasValue)
        {
            WriteServerProperties(
                instance,
                directory,
                loopbackPort.Value,
                loopbackOnly: true,
                onlineMode: onlineMode);
        }

        var javaPath = await _minecraft.GetJavaPathAsync(instance.MinecraftVersion, cancellationToken);
        if (string.IsNullOrWhiteSpace(javaPath))
        {
            throw new InvalidOperationException($"No se pudo resolver Java para Minecraft {instance.MinecraftVersion}.");
        }

        javaPath = NormalizeJavaForServer(javaPath);
        if (!File.Exists(javaPath))
        {
            throw new FileNotFoundException($"No se encontró el ejecutable de Java para el servidor.", javaPath);
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = javaPath,
            WorkingDirectory = directory,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        startInfo.ArgumentList.Add($"-Xms{Math.Min(instance.RamMb, 1024)}M");
        startInfo.ArgumentList.Add($"-Xmx{instance.RamMb}M");
        if (onlineMode)
        {
            var authlibPath = await AuthlibInjectorProvider.EnsureAsync(cancellationToken).ConfigureAwait(false);
            startInfo.ArgumentList.Add($"-javaagent:{authlibPath}={authlibServerApiUrl}");
            startInfo.ArgumentList.Add("-Dauthlibinjector.side=server");
        }

        if (isForgeLike)
        {
            startInfo.ArgumentList.Add("@" + launchArgumentsFile!.Replace('\\', '/'));
        }
        else
        {
            startInfo.ArgumentList.Add("-jar");
            startInfo.ArgumentList.Add(instance.JarFile);
        }

        startInfo.ArgumentList.Add("nogui");

        return new Process
        {
            StartInfo = startInfo,
            EnableRaisingEvents = true,
        };
    }

    public async Task InstallModpackIntoServerAsync(
        ServerInstance instance,
        string archivePath,
        IProgress<ServerInstallProgress>? progress,
        CancellationToken cancellationToken = default)
    {
        if (instance.Kind is not (ServerKind.Fabric or ServerKind.Forge or ServerKind.NeoForge))
        {
            throw new InvalidOperationException(
                "Los modpacks solo se pueden instalar en servidores Fabric, Forge o NeoForge.");
        }

        var info = await _modpacks.ReadLocalInfoAsync(archivePath, cancellationToken);
        if (!string.Equals(info.MinecraftVersion, instance.MinecraftVersion, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"El modpack usa Minecraft {info.MinecraftVersion}, pero el servidor es {instance.MinecraftVersion}.");
        }

        var packKind = info.Loader switch
        {
            "Fabric" => ServerKind.Fabric,
            "Forge" => ServerKind.Forge,
            "NeoForge" => ServerKind.NeoForge,
            _ => throw new InvalidOperationException(
                $"Los modpacks {info.Loader} todavía no se pueden instalar como servidor. Usá un paquete Fabric, Forge o NeoForge."),
        };
        if (packKind != instance.Kind)
        {
            throw new InvalidOperationException(
                $"El modpack usa {info.Loader}, pero el servidor es {instance.KindLabel}. Creá o elegí un servidor {info.Loader}.");
        }

        var directory = GetServerDirectory(instance);
        if (!Directory.Exists(directory))
        {
            throw new DirectoryNotFoundException("La carpeta del servidor ya no existe.");
        }

        var loaderChanged = false;
        switch (instance.Kind)
        {
            case ServerKind.Fabric:
                if (!string.Equals(instance.FabricLoaderVersion, info.LoaderVersion, StringComparison.OrdinalIgnoreCase))
                {
                    progress?.Report(new ServerInstallProgress(
                        5,
                        $"Actualizando Fabric a {info.LoaderVersion} para el modpack..."));
                    instance.FabricLoaderVersion = await DownloadFabricServerAsync(
                        instance.MinecraftVersion,
                        Path.Combine(directory, instance.JarFile),
                        progress,
                        cancellationToken,
                        info.LoaderVersion);
                    loaderChanged = true;
                }
                break;
            case ServerKind.Forge:
                if (!string.Equals(instance.LoaderVersion, info.LoaderVersion, StringComparison.OrdinalIgnoreCase))
                {
                    progress?.Report(new ServerInstallProgress(
                        5,
                        $"Actualizando Forge a {info.LoaderVersion} para el modpack..."));
                    instance.LoaderVersion = await InstallForgeServerAsync(
                        instance.MinecraftVersion,
                        directory,
                        progress,
                        cancellationToken,
                        info.LoaderVersion);
                    loaderChanged = true;
                }
                break;
            case ServerKind.NeoForge:
                if (!string.Equals(instance.LoaderVersion, info.LoaderVersion, StringComparison.OrdinalIgnoreCase))
                {
                    progress?.Report(new ServerInstallProgress(
                        5,
                        $"Actualizando NeoForge a {info.LoaderVersion} para el modpack..."));
                    instance.LoaderVersion = await InstallNeoForgeServerAsync(
                        instance.MinecraftVersion,
                        directory,
                        progress,
                        cancellationToken,
                        info.LoaderVersion);
                    loaderChanged = true;
                }
                break;
        }

        if (loaderChanged)
        {
            await SaveMetadataAsync(instance, cancellationToken);
        }

        var contentProgress = new Progress<string>(message =>
            progress?.Report(new ServerInstallProgress(70, message)));
        var files = await _modpacks.InstallServerFilesAsync(
            archivePath,
            directory,
            contentProgress,
            cancellationToken);
        progress?.Report(new ServerInstallProgress(
            100,
            $"Modpack {info.Name} instalado en el servidor ({files} archivos)."));
    }

    public IReadOnlyList<InstalledModpackOption> GetInstalledModpackOptions()
    {
        return _modpacks.GetInstalledModpackOptions();
    }

    /// <summary>
    /// Crea un servidor a partir de una instancia de modpack instalada. Verifica el paquete,
    /// crea el servidor con el loader exacto del modpack e instala sus archivos de servidor.
    /// </summary>
    public async Task<ServerInstance> CreateServerFromModpackAsync(
        InstalledModpackOption modpack,
        ServerCreateRequest request,
        IProgress<ServerInstallProgress>? progress,
        CancellationToken cancellationToken = default)
    {
        if (modpack.TargetKind is not { } targetKind || !modpack.CanCreateServer)
        {
            throw new InvalidOperationException(
                modpack.UnavailableReason ?? "Este modpack no se puede usar para crear un servidor.");
        }

        if (request.Kind != targetKind)
        {
            throw new InvalidOperationException(
                $"El modpack {modpack.Name} usa {modpack.Loader}, pero el servidor es {request.Kind}.");
        }

        if (!string.Equals(request.MinecraftVersion, modpack.MinecraftVersion, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"El modpack {modpack.Name} usa Minecraft {modpack.MinecraftVersion}, pero el servidor es {request.MinecraftVersion}.");
        }

        progress?.Report(new ServerInstallProgress(0, $"Preparando el modpack {modpack.Name}..."));
        var archivePath = await _modpacks.EnsureServerArchiveAsync(
            modpack,
            new Progress<string>(message => progress?.Report(new ServerInstallProgress(1, message))),
            cancellationToken);
        var packInfo = await _modpacks.ReadLocalInfoAsync(archivePath, cancellationToken);
        var archiveKind = packInfo.Loader.ToLowerInvariant() switch
        {
            "fabric" => ServerKind.Fabric,
            "forge" => ServerKind.Forge,
            "neoforge" => ServerKind.NeoForge,
            _ => (ServerKind?)null,
        };
        if (archiveKind != targetKind)
        {
            throw new InvalidOperationException(
                $"El paquete del modpack usa {packInfo.Loader}, pero el servidor es {targetKind}.");
        }

        if (!string.Equals(packInfo.MinecraftVersion, modpack.MinecraftVersion, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"El paquete del modpack usa Minecraft {packInfo.MinecraftVersion}, pero la instancia es {modpack.MinecraftVersion}.");
        }

        request.LoaderVersionOverride = packInfo.LoaderVersion;
        var createProgress = new Progress<ServerInstallProgress>(update =>
        {
            var message = update.Percent >= 100 &&
                          update.Message.Contains("está listo", StringComparison.OrdinalIgnoreCase)
                ? "Servidor base listo. Instalando los archivos del modpack..."
                : update.Message;
            progress?.Report(new ServerInstallProgress(update.Percent * 0.45, message));
        });
        var server = await CreateServerAsync(request, createProgress, cancellationToken);
        try
        {
            var installProgress = new Progress<ServerInstallProgress>(update =>
                progress?.Report(new ServerInstallProgress(45 + update.Percent * 0.55, update.Message)));
            await InstallModpackIntoServerAsync(server, archivePath, installProgress, cancellationToken);
            progress?.Report(new ServerInstallProgress(100, $"Servidor de {modpack.Name} listo."));
            return server;
        }
        catch
        {
            try
            {
                var directory = GetServerDirectory(server);
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, recursive: true);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"No se pudo limpiar el servidor fallido {server.Id}: {ex}");
            }

            throw;
        }
    }

    public static string GetJarFileName(ServerKind kind)
    {
        return kind switch
        {
            ServerKind.Vanilla => "server.jar",
            ServerKind.Paper => "paper.jar",
            ServerKind.Fabric => "fabric-server.jar",
            ServerKind.Forge => "run.bat",
            ServerKind.NeoForge => "run.bat",
            _ => throw new NotSupportedException("Ese tipo de servidor todavía no está disponible."),
        };
    }

    private static string GetLoaderArgumentsPath(ServerInstance instance)
    {
        return instance.Kind switch
        {
            ServerKind.Forge =>
                Path.Combine(
                    "libraries",
                    "net",
                    "minecraftforge",
                    "forge",
                    $"{instance.MinecraftVersion}-{instance.LoaderVersion}",
                    "win_args.txt"),
            ServerKind.NeoForge =>
                Path.Combine(
                    "libraries",
                    "net",
                    "neoforged",
                    "neoforge",
                    instance.LoaderVersion,
                    "win_args.txt"),
            _ => throw new NotSupportedException("Ese tipo de servidor no usa argumentos de loader."),
        };
    }

    private static string NormalizeJavaForServer(string javaPath)
    {
        var directory = Path.GetDirectoryName(javaPath);
        if (directory is null)
        {
            return javaPath;
        }

        if (string.Equals(Path.GetFileName(javaPath), "javaw.exe", StringComparison.OrdinalIgnoreCase))
        {
            var consoleJava = Path.Combine(directory, "java.exe");
            return File.Exists(consoleJava) ? consoleJava : javaPath;
        }

        return javaPath;
    }

    private async Task SaveMetadataAsync(ServerInstance instance, CancellationToken cancellationToken)
    {
        var directory = GetServerDirectory(instance);
        var metadataPath = Path.Combine(directory, "server.json");
        await File.WriteAllTextAsync(metadataPath, JsonSerializer.Serialize(instance, JsonOptions), new UTF8Encoding(false), cancellationToken);
    }

    private static void WriteServerProperties(
        ServerInstance instance,
        string directory,
        int? portOverride = null,
        bool loopbackOnly = false,
        bool onlineMode = false)
    {
        var propertiesPath = Path.Combine(directory, "server.properties");
        var lines = File.Exists(propertiesPath)
            ? File.ReadAllLines(propertiesPath).ToList()
            : ["#Minecraft server properties", "#Generated by TorettoLauncher"];

        SetProperty(lines, "server-port", (portOverride ?? instance.Port).ToString());
        if (portOverride.HasValue)
        {
            SetProperty(lines, "server-ip", loopbackOnly ? "127.0.0.1" : string.Empty);
        }
        SetProperty(lines, "max-players", instance.MaxPlayers.ToString());
        SetProperty(lines, "motd", SanitizeProperty(instance.Motd));
        SetProperty(lines, "online-mode", onlineMode ? "true" : "false");
        SetProperty(lines, "enforce-secure-profile", "false");
        SetProperty(lines, "white-list", "false");
        SetProperty(lines, "enforce-whitelist", "false");

        File.WriteAllLines(propertiesPath, lines, new UTF8Encoding(false));
    }

    public void RestorePublicServerProperties(ServerInstance instance)
    {
        var directory = GetServerDirectory(instance);
        var propertiesPath = Path.Combine(directory, "server.properties");
        if (!Directory.Exists(directory) || !File.Exists(propertiesPath))
        {
            return;
        }

        var lines = File.ReadAllLines(propertiesPath).ToList();
        SetProperty(lines, "server-port", instance.Port.ToString());
        SetProperty(lines, "server-ip", string.Empty);
        File.WriteAllLines(propertiesPath, lines, new UTF8Encoding(false));
    }

    private static void SetProperty(List<string> lines, string key, string value)
    {
        var prefix = key + "=";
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

    private static string SanitizeProperty(string value)
    {
        return value.Replace("\r", " ", StringComparison.Ordinal)
            .Replace("\n", " ", StringComparison.Ordinal)
            .Trim();
    }

    private async Task DownloadVanillaServerAsync(
        string version,
        string destination,
        IProgress<ServerInstallProgress>? progress,
        CancellationToken cancellationToken)
    {
        progress?.Report(new ServerInstallProgress(5, "Buscando la versión en Mojang..."));
        using var manifest = JsonDocument.Parse(await _http.GetStringAsync(MojangManifestUrl, cancellationToken));

        string? versionUrl = null;
        foreach (var entry in manifest.RootElement.GetProperty("versions").EnumerateArray())
        {
            if (string.Equals(entry.GetProperty("id").GetString(), version, StringComparison.Ordinal))
            {
                versionUrl = entry.GetProperty("url").GetString();
                break;
            }
        }

        if (string.IsNullOrWhiteSpace(versionUrl))
        {
            throw new InvalidOperationException($"No se encontró la versión {version} en el manifiesto de Mojang.");
        }

        using var versionDocument = JsonDocument.Parse(await _http.GetStringAsync(versionUrl, cancellationToken));
        if (!versionDocument.RootElement.GetProperty("downloads").TryGetProperty("server", out var serverDownload))
        {
            throw new InvalidOperationException($"La versión {version} no tiene un servidor Vanilla descargable.");
        }

        var url = serverDownload.GetProperty("url").GetString()
            ?? throw new InvalidOperationException("Mojang no devolvió una URL de servidor.");
        var sha1 = serverDownload.TryGetProperty("sha1", out var sha1Element) ? sha1Element.GetString() : null;

        await DownloadFileAsync(url, destination, progress, $"Descargando servidor Vanilla {version}", cancellationToken);
        if (!string.IsNullOrWhiteSpace(sha1))
        {
            await VerifyHashAsync(destination, sha1, useSha256: false, cancellationToken);
        }
    }

    private async Task DownloadPaperServerAsync(
        string version,
        string destination,
        IProgress<ServerInstallProgress>? progress,
        CancellationToken cancellationToken)
    {
        progress?.Report(new ServerInstallProgress(5, "Consultando PaperMC..."));
        var endpoint = $"https://fill.papermc.io/v3/projects/paper/versions/{Uri.EscapeDataString(version)}/builds/latest";
        using var document = JsonDocument.Parse(await _http.GetStringAsync(endpoint, cancellationToken));

        if (!document.RootElement.GetProperty("downloads").TryGetProperty("server:default", out var download))
        {
            throw new InvalidOperationException($"Paper no tiene un build disponible para Minecraft {version}.");
        }

        var url = download.GetProperty("url").GetString()
            ?? throw new InvalidOperationException("PaperMC no devolvió una URL de descarga.");
        string? sha256 = null;
        if (download.TryGetProperty("checksums", out var checksums) &&
            checksums.TryGetProperty("sha256", out var sha256Element))
        {
            sha256 = sha256Element.GetString();
        }

        await DownloadFileAsync(url, destination, progress, $"Descargando Paper {version}", cancellationToken);
        if (!string.IsNullOrWhiteSpace(sha256))
        {
            await VerifyHashAsync(destination, sha256, useSha256: true, cancellationToken);
        }
    }

    private async Task<string> DownloadFabricServerAsync(
        string version,
        string destination,
        IProgress<ServerInstallProgress>? progress,
        CancellationToken cancellationToken,
        string? loaderVersionOverride = null)
    {
        progress?.Report(new ServerInstallProgress(5, "Consultando Fabric..."));
        using var loaderDocument = JsonDocument.Parse(await _http.GetStringAsync(
            $"https://meta.fabricmc.net/v2/versions/loader/{Uri.EscapeDataString(version)}",
            cancellationToken));
        var loaders = loaderDocument.RootElement.EnumerateArray().ToList();
        if (loaders.Count == 0)
        {
            throw new InvalidOperationException($"Fabric no tiene loader disponible para Minecraft {version}.");
        }

        string loaderVersion;
        if (!string.IsNullOrWhiteSpace(loaderVersionOverride))
        {
            var selectedOverride = loaders.FirstOrDefault(e =>
                e.TryGetProperty("loader", out var loader) &&
                string.Equals(loader.GetProperty("version").GetString(), loaderVersionOverride.Trim(),
                    StringComparison.OrdinalIgnoreCase));
            if (selectedOverride.ValueKind == JsonValueKind.Undefined)
            {
                throw new InvalidOperationException(
                    $"Fabric {loaderVersionOverride} no está disponible para Minecraft {version}.");
            }

            loaderVersion = loaderVersionOverride.Trim();
        }
        else
        {
            var selectedLoader = loaders.FirstOrDefault(e => IsStableLoader(e));
            if (selectedLoader.ValueKind == JsonValueKind.Undefined)
            {
                selectedLoader = loaders[0];
            }

            loaderVersion = selectedLoader.GetProperty("loader").GetProperty("version").GetString()
                ?? throw new InvalidOperationException("Fabric no devolvió una versión de loader.");
        }

        using var installerDocument = JsonDocument.Parse(await _http.GetStringAsync(
            "https://meta.fabricmc.net/v2/versions/installer",
            cancellationToken));
        var installers = installerDocument.RootElement.EnumerateArray().ToList();
        if (installers.Count == 0)
        {
            throw new InvalidOperationException("Fabric no devolvió versiones del instalador.");
        }

        var selectedInstaller = installers.FirstOrDefault(e =>
            e.TryGetProperty("stable", out var stable) && stable.ValueKind == JsonValueKind.True);
        if (selectedInstaller.ValueKind == JsonValueKind.Undefined)
        {
            selectedInstaller = installers[0];
        }

        var installerVersion = selectedInstaller.GetProperty("version").GetString()
            ?? throw new InvalidOperationException("Fabric no devolvió una versión de instalador.");
        var url = $"https://meta.fabricmc.net/v2/versions/loader/{Uri.EscapeDataString(version)}/{Uri.EscapeDataString(loaderVersion)}/{Uri.EscapeDataString(installerVersion)}/server/jar";

        await DownloadFileAsync(url, destination, progress, $"Descargando Fabric {version}", cancellationToken);
        return loaderVersion;
    }

    public async Task<string> EnsureFabricLoaderVersionAsync(
        ServerInstance instance,
        CancellationToken cancellationToken = default)
    {
        if (instance.Kind != ServerKind.Fabric)
        {
            return string.Empty;
        }

        if (!string.IsNullOrWhiteSpace(instance.FabricLoaderVersion))
        {
            return instance.FabricLoaderVersion;
        }

        using var loaderDocument = JsonDocument.Parse(await _http.GetStringAsync(
            $"https://meta.fabricmc.net/v2/versions/loader/{Uri.EscapeDataString(instance.MinecraftVersion)}",
            cancellationToken));
        var loaders = loaderDocument.RootElement.EnumerateArray().ToList();
        if (loaders.Count == 0)
        {
            throw new InvalidOperationException($"Fabric no tiene loader disponible para Minecraft {instance.MinecraftVersion}.");
        }

        var selectedLoader = loaders.FirstOrDefault(e => IsStableLoader(e));
        if (selectedLoader.ValueKind == JsonValueKind.Undefined)
        {
            selectedLoader = loaders[0];
        }

        instance.FabricLoaderVersion = selectedLoader.GetProperty("loader").GetProperty("version").GetString()
            ?? throw new InvalidOperationException("Fabric no devolvió una versión de loader.");
        await SaveMetadataAsync(instance, cancellationToken);
        return instance.FabricLoaderVersion;
    }

    private async Task<string> InstallForgeServerAsync(
        string minecraftVersion,
        string directory,
        IProgress<ServerInstallProgress>? progress,
        CancellationToken cancellationToken,
        string? loaderVersionOverride = null)
    {
        progress?.Report(new ServerInstallProgress(4, "Consultando versiones de Forge..."));
        var loader = new ForgeVersionLoader(_http);
        var versions = (await loader.GetForgeVersions(minecraftVersion)).ToList();
        if (versions.Count == 0)
        {
            throw new InvalidOperationException(
                $"Forge no tiene un servidor disponible para Minecraft {minecraftVersion}.");
        }

        ForgeVersion selected;
        if (!string.IsNullOrWhiteSpace(loaderVersionOverride))
        {
            selected = versions.FirstOrDefault(v =>
                string.Equals(v.ForgeVersionName, loaderVersionOverride.Trim(), StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException(
                    $"Forge {loaderVersionOverride} no está disponible para Minecraft {minecraftVersion}.");
        }
        else
        {
            selected = versions.FirstOrDefault(v => v.IsRecommendedVersion)
                       ?? versions.FirstOrDefault(v => v.IsLatestVersion)
                       ?? versions[0];
        }
        var installerUrl = selected.GetInstallerFile()?.DirectUrl;
        if (string.IsNullOrWhiteSpace(installerUrl))
        {
            throw new InvalidOperationException("Forge no devolvió una URL de instalador.");
        }

        var installerFileName = $"forge-{minecraftVersion}-{selected.ForgeVersionName}-installer.jar";
        await DownloadFileAsync(
            installerUrl,
            Path.Combine(directory, installerFileName),
            progress,
            $"Descargando Forge {selected.ForgeVersionName}",
            cancellationToken);
        await RunServerInstallerAsync(
            minecraftVersion,
            directory,
            installerFileName,
            "Forge",
            progress,
            cancellationToken);
        return selected.ForgeVersionName;
    }

    private async Task<string> InstallNeoForgeServerAsync(
        string minecraftVersion,
        string directory,
        IProgress<ServerInstallProgress>? progress,
        CancellationToken cancellationToken,
        string? loaderVersionOverride = null)
    {
        progress?.Report(new ServerInstallProgress(4, "Consultando versiones de NeoForge..."));
        var loader = new NeoForgeVersionLoader(_http);
        var versions = (await loader.GetNeoForgeVersions(minecraftVersion)).ToList();
        if (versions.Count == 0)
        {
            throw new InvalidOperationException(
                $"NeoForge no tiene un servidor disponible para Minecraft {minecraftVersion}.");
        }

        NeoForgeVersion selected;
        if (!string.IsNullOrWhiteSpace(loaderVersionOverride))
        {
            selected = versions.FirstOrDefault(v =>
                string.Equals(v.NeoForgeVersionName, loaderVersionOverride.Trim(), StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException(
                    $"NeoForge {loaderVersionOverride} no está disponible para Minecraft {minecraftVersion}.");
        }
        else
        {
            selected = versions[0];
        }
        var versionName = selected.NeoForgeVersionName;
        var installerFileName = $"neoforge-{versionName}-installer.jar";
        var installerUrl =
            $"https://maven.neoforged.net/releases/net/neoforged/neoforge/{Uri.EscapeDataString(versionName)}/neoforge-{Uri.EscapeDataString(versionName)}-installer.jar";
        await DownloadFileAsync(
            installerUrl,
            Path.Combine(directory, installerFileName),
            progress,
            $"Descargando NeoForge {versionName}",
            cancellationToken);
        await RunServerInstallerAsync(
            minecraftVersion,
            directory,
            installerFileName,
            "NeoForge",
            progress,
            cancellationToken);
        return versionName;
    }

    private async Task RunServerInstallerAsync(
        string minecraftVersion,
        string directory,
        string installerFileName,
        string label,
        IProgress<ServerInstallProgress>? progress,
        CancellationToken cancellationToken)
    {
        var javaPath = await _minecraft.GetJavaPathAsync(minecraftVersion, cancellationToken);
        if (string.IsNullOrWhiteSpace(javaPath))
        {
            progress?.Report(new ServerInstallProgress(
                4,
                $"Java no está disponible; descargando los archivos base de Minecraft {minecraftVersion}..."));
            await _minecraft.InstallVersionAsync(minecraftVersion, null, null, cancellationToken);
            javaPath = await _minecraft.GetJavaPathAsync(minecraftVersion, cancellationToken);
        }

        if (string.IsNullOrWhiteSpace(javaPath))
        {
            throw new InvalidOperationException(
                $"No se pudo resolver Java para Minecraft {minecraftVersion}. Instalá esa versión desde Jugar o configurá Java.");
        }

        javaPath = NormalizeJavaForServer(javaPath);
        if (!File.Exists(javaPath))
        {
            throw new FileNotFoundException("No se encontró el ejecutable de Java para el instalador.", javaPath);
        }

        progress?.Report(new ServerInstallProgress(94, $"Ejecutando instalador de {label}..."));
        var startInfo = new ProcessStartInfo
        {
            FileName = javaPath,
            WorkingDirectory = directory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        startInfo.ArgumentList.Add("-jar");
        startInfo.ArgumentList.Add(installerFileName);
        startInfo.ArgumentList.Add("--installServer");
        startInfo.ArgumentList.Add(directory);

        using var process = new Process
        {
            StartInfo = startInfo,
            EnableRaisingEvents = true,
        };
        if (!process.Start())
        {
            throw new InvalidOperationException($"No se pudo iniciar el instalador de {label}.");
        }

        var standardOutput = process.StandardOutput.ReadToEndAsync();
        var standardError = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync(cancellationToken);
        var output = await standardOutput;
        var error = await standardError;

        if (process.ExitCode != 0)
        {
            var details = string.Join(
                Environment.NewLine,
                new[] { output, error }
                    .Where(text => !string.IsNullOrWhiteSpace(text))
                    .Select(text => TailLines(text, 12)));
            throw new InvalidOperationException(
                $"El instalador de {label} falló (código {process.ExitCode}). {details}");
        }

        progress?.Report(new ServerInstallProgress(98, $"Loader de {label} instalado."));
    }

    private static string TailLines(string text, int maxLines)
    {
        var lines = text
            .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Trim())
            .Where(line => line.Length > 0)
            .ToList();
        return string.Join(" ", lines.TakeLast(maxLines));
    }

    private static bool IsStableLoader(JsonElement entry)
    {
        return entry.TryGetProperty("loader", out var loader) &&
               loader.TryGetProperty("stable", out var stable) &&
               stable.ValueKind == JsonValueKind.True;
    }

    private async Task DownloadFileAsync(
        string url,
        string destination,
        IProgress<ServerInstallProgress>? progress,
        string label,
        CancellationToken cancellationToken)
    {
        var tempPath = destination + ".download";
        try
        {
            using var response = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            response.EnsureSuccessStatusCode();
            var totalBytes = response.Content.Headers.ContentLength;

            {
                await using var input = await response.Content.ReadAsStreamAsync(cancellationToken);
                await using var output = File.Create(tempPath);
                var buffer = new byte[81920];
                long readTotal = 0;
                var lastPercent = -1;

                while (true)
                {
                    var read = await input.ReadAsync(buffer, cancellationToken);
                    if (read <= 0)
                    {
                        break;
                    }

                    await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                    readTotal += read;

                    if (totalBytes is > 0)
                    {
                        var percent = (int)(readTotal * 100 / totalBytes.Value);
                        if (percent != lastPercent)
                        {
                            lastPercent = percent;
                            progress?.Report(new ServerInstallProgress(10 + percent * 0.85, $"{label}... {percent}%"));
                        }
                    }
                }

                await output.FlushAsync(cancellationToken);
            }

            File.Move(tempPath, destination, overwrite: true);
            progress?.Report(new ServerInstallProgress(97, $"{label} descargado."));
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

    private static async Task VerifyHashAsync(
        string filePath,
        string expectedHash,
        bool useSha256,
        CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(filePath);
        var hash = useSha256
            ? await SHA256.HashDataAsync(stream, cancellationToken)
            : await SHA1.HashDataAsync(stream, cancellationToken);
        var actual = Convert.ToHexString(hash).ToLowerInvariant();
        if (!string.Equals(actual, expectedHash.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(filePath);
            throw new InvalidOperationException("El archivo descargado no coincide con el checksum oficial.");
        }
    }

    private static void ValidateKind(ServerKind kind)
    {
        if (kind is not (ServerKind.Vanilla or ServerKind.Paper or ServerKind.Fabric or
            ServerKind.Forge or ServerKind.NeoForge))
        {
            throw new NotSupportedException("Ese tipo de servidor todavía no está disponible.");
        }
    }

    private static void ValidateForSave(string name, string version, int port, int ramMb, int maxPlayers)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length is < 2 or > 32)
        {
            throw new ArgumentException("El nombre del servidor debe tener entre 2 y 32 caracteres.");
        }

        if (string.IsNullOrWhiteSpace(version))
        {
            throw new ArgumentException("Elegí una versión de Minecraft.");
        }

        if (port is < 1024 or > 65535)
        {
            throw new ArgumentException("El puerto debe estar entre 1024 y 65535.");
        }

        if (ramMb is < 512 or > 65536)
        {
            throw new ArgumentException("La RAM debe estar entre 512 MB y 65536 MB.");
        }

        if (maxPlayers is < 1 or > 100)
        {
            throw new ArgumentException("La cantidad de jugadores debe estar entre 1 y 100.");
        }
    }
}
