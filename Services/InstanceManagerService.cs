using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using CmlLib.Core;
using CmlLib.Core.Auth;
using CmlLib.Core.ProcessBuilder;
using TorettoLauncher.Models;

namespace TorettoLauncher.Services;

public sealed class InstanceManagerService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    private static readonly string[] SharedDirectories = ["libraries", "assets", "versions", "runtime"];

    private readonly MinecraftService _minecraft;
    private readonly string _instancesRoot;

    public InstanceManagerService(MinecraftService minecraft)
    {
        _minecraft = minecraft;
        _instancesRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "TorettoLauncher",
            "instances");
        Directory.CreateDirectory(_instancesRoot);
    }

    public IReadOnlyList<ClientInstance> GetInstances()
    {
        var result = new List<ClientInstance>();
        try
        {
            foreach (var directory in Directory.EnumerateDirectories(_instancesRoot))
            {
                var metadataPath = Path.Combine(directory, "instance.json");
                if (!File.Exists(metadataPath))
                {
                    continue;
                }

                try
                {
                    var instance = JsonSerializer.Deserialize<ClientInstance>(
                        File.ReadAllText(metadataPath),
                        JsonOptions);
                    if (instance is not null)
                    {
                        result.Add(instance);
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"No se pudo leer la instancia {directory}: {ex}");
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"No se pudieron leer las instancias: {ex}");
        }

        return result
            .OrderByDescending(i => i.CreatedAt)
            .ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public string GetInstanceDirectory(string instanceId)
    {
        return Path.Combine(_instancesRoot, instanceId);
    }

    public ClientInstance? FindInstance(string instanceId)
    {
        return GetInstances().FirstOrDefault(i => string.Equals(i.Id, instanceId, StringComparison.OrdinalIgnoreCase));
    }

    public async Task<ClientInstance> CreateInstanceAsync(
        string id,
        string name,
        string minecraftVersion,
        string loader,
        string loaderVersion,
        string versionId,
        string? sourceProjectId,
        string? sourceVersionId,
        string? remoteAddress,
        DateTimeOffset? createdAt = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new ArgumentException("La instancia necesita un identificador.", nameof(id));
        }

        var directory = GetInstanceDirectory(id);
        Directory.CreateDirectory(directory);
        EnsureSharedLinks(directory);

        var instance = new ClientInstance(
            id,
            string.IsNullOrWhiteSpace(name) ? "Instancia" : name,
            minecraftVersion,
            loader,
            loaderVersion,
            versionId,
            sourceProjectId,
            sourceVersionId,
            remoteAddress,
            createdAt ?? DateTimeOffset.UtcNow);

        await SaveInstanceAsync(instance, cancellationToken);
        return instance;
    }

    public async Task SaveInstanceAsync(ClientInstance instance, CancellationToken cancellationToken = default)
    {
        var directory = GetInstanceDirectory(instance.Id);
        Directory.CreateDirectory(directory);
        EnsureSharedLinks(directory);
        var metadataPath = Path.Combine(directory, "instance.json");
        await File.WriteAllTextAsync(
            metadataPath,
            JsonSerializer.Serialize(instance, JsonOptions),
            new UTF8Encoding(false),
            cancellationToken);
    }

    public async Task<Process> BuildLaunchProcessAsync(
        ClientInstance instance,
        OfflineAccount account,
        string? serverIp = null,
        int? serverPort = null,
        CancellationToken cancellationToken = default,
        IReadOnlyList<string>? extraJvmArgs = null)
    {
        var directory = GetInstanceDirectory(instance.Id);
        if (!Directory.Exists(directory))
        {
            throw new InvalidOperationException($"La instancia {instance.Name} no existe en disco.");
        }

        EnsureSharedLinks(directory);

        var path = new MinecraftPath(directory);
        var launcher = new MinecraftLauncher(path);
        var javaPath = ResolveJavaPath(instance);
        if (string.IsNullOrWhiteSpace(javaPath))
        {
            javaPath = await _minecraft.GetJavaPathAsync(instance.VersionId, cancellationToken);
        }

        if (string.IsNullOrWhiteSpace(javaPath))
        {
            throw new InvalidOperationException("No se encontró una instalación de Java para esta instancia.");
        }

        if (!File.Exists(javaPath))
        {
            throw new InvalidOperationException(
                $"El Java configurado para {instance.Name} no existe: {javaPath}");
        }

        var ramMb = instance.RamMb <= 0 ? 4096 : instance.RamMb;

        var session = MSession.CreateOfflineSession(account.Name);
        session.UUID = account.Uuid.Replace("-", string.Empty, StringComparison.Ordinal);

        var launchOption = new MLaunchOption
        {
            Session = session,
            JavaPath = javaPath,
            MaximumRamMb = ramMb,
            MinimumRamMb = Math.Min(1024, ramMb),
            GameLauncherName = "TorettoLauncher",
            GameLauncherVersion = "1.0.2Beta",
            ServerIp = serverIp,
            ServerPort = serverPort ?? 25565,
        };

        if (extraJvmArgs is { Count: > 0 })
        {
            launchOption.ExtraJvmArguments =
            [
                .. MLaunchOption.DefaultExtraJvmArguments,
                new MArgument { Values = extraJvmArgs.ToArray() },
            ];
        }

        return await launcher.BuildProcessAsync(instance.VersionId, launchOption, cancellationToken);
    }

    private static string? ResolveJavaPath(ClientInstance instance)
    {
        if (string.IsNullOrWhiteSpace(instance.JavaPath))
        {
            return null;
        }

        var configured = Environment.ExpandEnvironmentVariables(instance.JavaPath.Trim().Trim('"'));
        if (Directory.Exists(configured))
        {
            foreach (var executable in new[] { "javaw.exe", "java.exe" })
            {
                var candidate = Path.Combine(configured, executable);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        return configured;
    }

    public void EnsureSharedLinks(string directory)
    {
        Directory.CreateDirectory(directory);
        foreach (var sharedName in SharedDirectories)
        {
            var target = Path.Combine(_minecraft.GameDirectory, sharedName);
            var link = Path.Combine(directory, sharedName);
            if (!Directory.Exists(target) || Directory.Exists(link))
            {
                continue;
            }

            CreateJunction(link, target);
        }
    }

    private static void CreateJunction(string link, string target)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = $"/c mklink /J \"{link}\" \"{target}\"",
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("No se pudo iniciar el enlace de carpetas de la instancia.");
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"No se pudo enlazar {link} con {target}: {error.Trim()}");
        }
    }
}
