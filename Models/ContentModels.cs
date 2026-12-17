using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json.Serialization;

namespace TorettoLauncher.Models;

public enum ContentKind
{
    Mods,
    ResourcePacks,
    Shaders,
    ModPacks,
}

public sealed record ContentSearchItem(
    string ProjectId,
    string Title,
    string Description,
    string Author,
    string ProjectType,
    long Downloads,
    IReadOnlyList<string> Categories,
    string? IconUrl)
{
    private static readonly CultureInfo NumberCulture = CultureInfo.GetCultureInfo("es-AR");

    public string DownloadsLabel => Downloads.ToString("N0", NumberCulture);

    public string TypeLabel => ProjectType switch
    {
        "mod" => "Mod",
        "resourcepack" => "Texturas",
        "shader" => "Shader",
        "modpack" => "Modpack",
        _ => ProjectType,
    };

    public string AuthorLine => $"por {Author}";

    public string StatsLine => $"{TypeLabel} · {DownloadsLabel} descargas";

    public string DescriptionPreview => Description.Length > 280
        ? Description[..277] + "..."
        : Description;

    public string Glyph => ProjectType switch
    {
        "mod" => "\uE7B8",
        "resourcepack" => "\uE790",
        "shader" => "\uE945",
        "modpack" => "\uE8F1",
        _ => "\uE7B8",
    };
}

public sealed record ContentGalleryImage(
    string Url,
    string? RawUrl,
    bool Featured,
    string? Title,
    string? Description);

public sealed record ContentProjectInfo(
    string ProjectId,
    string Title,
    string Description,
    string Body,
    string ProjectType,
    long Downloads,
    long Followers,
    IReadOnlyList<string> Categories,
    IReadOnlyList<string> GameVersions,
    IReadOnlyList<string> Loaders,
    IReadOnlyList<ContentGalleryImage> Gallery,
    string? IconUrl,
    string? ClientSide,
    string? ServerSide);

public sealed record ContentSearchPage(
    IReadOnlyList<ContentSearchItem> Items,
    int TotalHits,
    int Offset,
    int Limit);

public sealed record ContentInstallResult(int Projects, IReadOnlyList<string> InstalledFiles);

public sealed record InstalledContentItem(
    string ProjectId,
    string Title,
    ContentKind Kind,
    string VersionId,
    string VersionNumber,
    IReadOnlyList<string> Files,
    DateTimeOffset InstalledAt)
{
    [JsonIgnore]
    public string VersionLabel => string.IsNullOrWhiteSpace(VersionNumber) ? "Instalado" : $"v{VersionNumber}";
}

public sealed record LocalModpackInfo(
    string Name,
    string MinecraftVersion,
    string Loader,
    string LoaderVersion,
    int FilesCount);

public sealed record ModpackInstallResult(
    string InstanceId,
    string Name,
    string MinecraftVersion,
    string LoaderVersion,
    int FilesInstalled);
