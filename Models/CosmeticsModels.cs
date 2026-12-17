using System;

namespace TorettoLauncher.Models;

public sealed class CosmeticProfile
{
    public string AccountUuid { get; set; } = string.Empty;
    public string SkinSource { get; set; } = "default";
    public string? CustomSkinFile { get; set; }
    public string? SkinOrigin { get; set; }
    public string SkinModel { get; set; } = "classic";
    public string CapeId { get; set; } = "none";
    public string CapeSource { get; set; } = "builtin";
    public string? CustomCapeFile { get; set; }
    public string? CapeOrigin { get; set; }
    public string? CatalogSkinId { get; set; }
    public string? CatalogCapeId { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed record CosmeticDefinition(
    string Id,
    string Name,
    string Description,
    string PreviewAsset,
    string TextureAsset,
    bool IsNone);
