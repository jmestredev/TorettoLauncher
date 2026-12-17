using System.Collections.Generic;

namespace TorettoLauncher.Models;

public sealed record SkinCatalogEntry(
    string Id,
    string Name,
    string? By,
    string? License,
    bool Found,
    string? PictureUrl,
    string? PngUrl,
    string? PageUrl,
    string Arms,
    int Width,
    int Height);

public sealed record SkinCatalogPage(
    IReadOnlyList<SkinCatalogEntry> Skins,
    string? NextUrl,
    string? CreditText,
    string? CreditUrl);

public sealed record CapeCatalogEntry(
    string Id,
    string Name,
    string? By,
    string? License,
    bool Hd,
    string? PictureUrl,
    string? PngUrl,
    string? PageUrl,
    int Width,
    int Height,
    int OutsideX,
    int OutsideY,
    int OutsideWidth,
    int OutsideHeight);

public sealed record CapeCatalogPage(
    IReadOnlyList<CapeCatalogEntry> Capes,
    string? NextUrl,
    string? CreditText,
    string? CreditUrl);
