using System;
using System.Text.Json.Serialization;

namespace TorettoLauncher.Models;

public enum ServerKind
{
    Vanilla,
    Paper,
    Fabric,
    Forge,
    NeoForge,
}

public sealed class ServerInstance
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string MinecraftVersion { get; set; } = string.Empty;
    public ServerKind Kind { get; set; }
    public int Port { get; set; } = 25565;
    public int RamMb { get; set; } = 2048;
    public string Motd { get; set; } = "Servidor de TorettoLauncher";
    public int MaxPlayers { get; set; } = 20;
    public bool OnlineMode { get; set; }
    public string JarFile { get; set; } = "server.jar";
    public string FabricLoaderVersion { get; set; } = string.Empty;
    public string LoaderVersion { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    [JsonIgnore]
    public string KindLabel => Kind switch
    {
        ServerKind.Vanilla => "Vanilla",
        ServerKind.Paper => "Paper",
        ServerKind.Fabric => "Fabric",
        ServerKind.Forge => "Forge",
        ServerKind.NeoForge => "NeoForge",
        _ => Kind.ToString(),
    };

    [JsonIgnore]
    public string Summary => $"Minecraft {MinecraftVersion} · {KindLabel}";
}

public sealed class ServerCreateRequest
{
    public string Name { get; set; } = string.Empty;
    public string MinecraftVersion { get; set; } = string.Empty;
    public ServerKind Kind { get; set; } = ServerKind.Vanilla;
    public int Port { get; set; } = 25565;
    public int RamMb { get; set; } = 2048;
    public string Motd { get; set; } = "Servidor de TorettoLauncher";
    public int MaxPlayers { get; set; } = 20;
    public bool EulaAccepted { get; set; }
}

public sealed record ServerInstallProgress(double Percent, string Message);

public sealed record ServerKindOption(ServerKind Kind, string Name, string Description);
