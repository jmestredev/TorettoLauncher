namespace TorettoLauncher.Models;

public sealed record ClientTarget(
    string VersionName,
    string? MinecraftVersion,
    string Loader,
    bool HasIris)
{
    public string? InstanceId { get; init; }

    public string? InstanceName { get; init; }

    public string? InstallDirectory { get; init; }

    public bool IsInstance => !string.IsNullOrWhiteSpace(InstanceId);

    public string TargetKey => IsInstance ? $"instance:{InstanceId}" : $"global:{VersionName}";

    public bool HasKnownMinecraftVersion => !string.IsNullOrWhiteSpace(MinecraftVersion);

    public bool SupportsMods => Loader is "Fabric" or "Forge" or "NeoForge" or "Quilt";

    public bool IsLoaderProfile =>
        VersionName.Contains("loader", System.StringComparison.OrdinalIgnoreCase) ||
        VersionName.Contains("forge", System.StringComparison.OrdinalIgnoreCase) ||
        VersionName.Contains("quilt", System.StringComparison.OrdinalIgnoreCase) ||
        VersionName.StartsWith("iris-", System.StringComparison.OrdinalIgnoreCase);

    public string ModrinthLoader => Loader switch
    {
        "Fabric" => "fabric",
        "Forge" => "forge",
        "NeoForge" => "neoforge",
        "Quilt" => "quilt",
        _ => string.Empty,
    };

    public string Label
    {
        get
        {
            var baseLabel = !HasKnownMinecraftVersion
                ? $"{VersionName} · versión desconocida"
                : Loader == "Vanilla"
                    ? $"Minecraft {MinecraftVersion}"
                    : $"{(HasIris ? $"Iris + {Loader}" : Loader)} {MinecraftVersion} · {VersionName}";
            var scope = IsInstance
                ? string.IsNullOrWhiteSpace(InstanceName) ? "Instancia" : InstanceName
                : "Global";
            return $"{scope} · {baseLabel}";
        }
    }
}
