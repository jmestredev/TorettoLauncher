using System;
using System.Text.Json.Serialization;

namespace TorettoLauncher.Models;

public sealed record ClientInstance(
    string Id,
    string Name,
    string MinecraftVersion,
    string Loader,
    string LoaderVersion,
    string VersionId,
    string? SourceProjectId,
    string? SourceVersionId,
    string? RemoteAddress,
    DateTimeOffset CreatedAt)
{
    [JsonIgnore]
    public string Subtitle => Loader == "Vanilla"
        ? $"Minecraft {MinecraftVersion}"
        : $"{Loader} {LoaderVersion} · Minecraft {MinecraftVersion}";

    public int RamMb { get; init; } = 4096;

    public string? JavaPath { get; init; }

    [JsonIgnore]
    public string SourceLabel => !string.IsNullOrWhiteSpace(SourceProjectId)
        ? "Modpack"
        : !string.IsNullOrWhiteSpace(RemoteAddress)
            ? "Servidor"
            : "Instancia";

    [JsonIgnore]
    public string LaunchSettingsLabel => string.IsNullOrWhiteSpace(JavaPath)
        ? $"{RamMb} MB de RAM · Java automático"
        : $"{RamMb} MB de RAM · Java personalizado";
}
