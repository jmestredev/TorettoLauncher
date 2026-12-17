using System;

namespace TorettoLauncher.Models;

public sealed record VersionOption(string Name, string Type, DateTimeOffset ReleaseTime)
{
    public string ReleaseDateLabel => ReleaseTime.ToLocalTime().ToString("dd/MM/yyyy");
    public string TypeLabel => FormatType(Type);
    public static string FormatType(string? type) => (type ?? string.Empty).ToLowerInvariant() switch
    {
        "release" => "Release",
        "snapshot" => "Snapshot",
        "old_beta" => "Beta antigua",
        "old_alpha" => "Alpha antigua",
        _ => "Local",
    };
}

public sealed record InstalledVersionInfo(string Name, string Type)
{
    public string TypeLabel => VersionOption.FormatType(Type);
}
