using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using TorettoLauncher.Models;

namespace TorettoLauncher.Services;

/// <summary>
/// Catálogo abierto de skins y capas de Mosaicary. La API no requiere clave ni cuenta.
/// Las imágenes de portada se guardan en caché; el PNG de la skin o capa solo se
/// descarga cuando el jugador elige una.
/// </summary>
public sealed class SkinCatalogService
{
    public const string CreditUrl = "https://mosaicary.com/skins";
    public const string CapeCreditUrl = "https://mosaicary.com/capes";

    private const string InitialCatalogUrl =
        "https://mosaicary.com/api/skins?per=12&size=64&sort=popular";
    private const string InitialCapeCatalogUrl =
        "https://mosaicary.com/api/capes?per=12&source=all";

    private readonly HttpClient _http = new()
    {
        Timeout = TimeSpan.FromSeconds(30),
    };
    private readonly string _cacheDirectory;

    public SkinCatalogService()
    {
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(
            "TorettoLauncher/1.0.1Beta (Minecraft launcher; local development)");
        _cacheDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "TorettoLauncher",
            "cache",
            "skins-catalog");
    }

    public async Task<SkinCatalogPage> LoadPageAsync(
        string? nextUrl = null,
        CancellationToken cancellationToken = default)
    {
        var url = string.IsNullOrWhiteSpace(nextUrl) ? InitialCatalogUrl : nextUrl;
        using var response = await _http.GetAsync(url, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);

        var root = document.RootElement;
        var entries = new List<SkinCatalogEntry>();
        if (root.TryGetProperty("skins", out var skinsElement) &&
            skinsElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var skin in skinsElement.EnumerateArray())
            {
                var id = GetString(skin, "id");
                var name = GetString(skin, "name");
                var pngUrl = GetString(skin, "png");
                if (string.IsNullOrWhiteSpace(id) ||
                    string.IsNullOrWhiteSpace(name) ||
                    string.IsNullOrWhiteSpace(pngUrl))
                {
                    continue;
                }

                entries.Add(new SkinCatalogEntry(
                    id,
                    name,
                    GetString(skin, "by"),
                    GetString(skin, "license"),
                    GetBool(skin, "found"),
                    GetString(skin, "picture") ?? GetString(skin, "render") ?? GetString(skin, "front"),
                    pngUrl,
                    GetString(skin, "page"),
                    GetString(skin, "arms") ?? "classic",
                    GetInt(skin, "width", 64),
                    GetInt(skin, "height", 64)));
            }
        }

        var creditText = "Catálogo de skins por Mosaicary";
        var creditUrl = CreditUrl;
        if (root.TryGetProperty("credit", out var creditElement) &&
            creditElement.ValueKind == JsonValueKind.Object)
        {
            creditText = GetString(creditElement, "text") ?? creditText;
            creditUrl = GetString(creditElement, "url") ?? creditUrl;
        }

        return new SkinCatalogPage(
            entries,
            GetString(root, "next"),
            creditText,
            creditUrl);
    }

    public async Task<CapeCatalogPage> LoadCapesPageAsync(
        string? nextUrl = null,
        CancellationToken cancellationToken = default)
    {
        var url = string.IsNullOrWhiteSpace(nextUrl) ? InitialCapeCatalogUrl : nextUrl;
        using var response = await _http.GetAsync(url, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);

        var root = document.RootElement;
        var entries = new List<CapeCatalogEntry>();
        if (root.TryGetProperty("capes", out var capesElement) &&
            capesElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var cape in capesElement.EnumerateArray())
            {
                if (GetBool(cape, "hd"))
                {
                    continue;
                }

                var id = GetString(cape, "id");
                var name = GetString(cape, "name");
                var pngUrl = GetString(cape, "png");
                if (string.IsNullOrWhiteSpace(id) ||
                    string.IsNullOrWhiteSpace(name) ||
                    string.IsNullOrWhiteSpace(pngUrl))
                {
                    continue;
                }

                var width = GetInt(cape, "width", 64);
                var height = GetInt(cape, "height", 32);
                var outsideX = 0;
                var outsideY = 0;
                var outsideWidth = width;
                var outsideHeight = height;
                if (cape.TryGetProperty("outside", out var outside) &&
                    outside.ValueKind == JsonValueKind.Object)
                {
                    outsideX = GetInt(outside, "x", 0);
                    outsideY = GetInt(outside, "y", 0);
                    outsideWidth = GetInt(outside, "width", width);
                    outsideHeight = GetInt(outside, "height", height);
                }

                entries.Add(new CapeCatalogEntry(
                    id,
                    name,
                    GetString(cape, "by"),
                    GetString(cape, "license"),
                    false,
                    GetString(cape, "picture") ?? pngUrl,
                    pngUrl,
                    GetString(cape, "page"),
                    width,
                    height,
                    outsideX,
                    outsideY,
                    outsideWidth,
                    outsideHeight));
            }
        }

        var creditText = "Catálogo de capas por Mosaicary";
        var creditUrl = CreditUrl;
        if (root.TryGetProperty("credit", out var creditElement) &&
            creditElement.ValueKind == JsonValueKind.Object)
        {
            creditText = GetString(creditElement, "text") ?? creditText;
            creditUrl = GetString(creditElement, "url") ?? creditUrl;
        }

        return new CapeCatalogPage(
            entries,
            GetString(root, "next"),
            creditText,
            creditUrl);
    }

    public Task<byte[]> GetPreviewAsync(
        SkinCatalogEntry entry,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(entry.PictureUrl))
        {
            throw new InvalidOperationException("La skin no tiene una imagen de vista previa.");
        }

        return DownloadCachedAsync("pictures", entry.PictureUrl, cancellationToken);
    }

    public Task<byte[]> DownloadSkinPngAsync(
        SkinCatalogEntry entry,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(entry.PngUrl))
        {
            throw new InvalidOperationException("La skin no tiene un archivo PNG disponible.");
        }

        return DownloadCachedAsync("skins", entry.PngUrl, cancellationToken);
    }

    public Task<byte[]> GetCapePictureAsync(
        CapeCatalogEntry entry,
        CancellationToken cancellationToken = default)
    {
        var url = entry.PictureUrl ?? entry.PngUrl;
        if (string.IsNullOrWhiteSpace(url))
        {
            throw new InvalidOperationException("La capa no tiene una imagen de vista previa.");
        }

        return DownloadCachedAsync("cape-pictures", url, cancellationToken);
    }

    public Task<byte[]> DownloadCapePngAsync(
        CapeCatalogEntry entry,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(entry.PngUrl))
        {
            throw new InvalidOperationException("La capa no tiene un archivo PNG disponible.");
        }

        return DownloadCachedAsync("capes", entry.PngUrl, cancellationToken);
    }

    private async Task<byte[]> DownloadCachedAsync(
        string category,
        string url,
        CancellationToken cancellationToken)
    {
        var directory = Path.Combine(_cacheDirectory, category);
        Directory.CreateDirectory(directory);
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url))).ToLowerInvariant();
        var path = Path.Combine(directory, key + ".png");

        if (File.Exists(path))
        {
            return await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
        }

        var bytes = await _http.GetByteArrayAsync(url, cancellationToken).ConfigureAwait(false);
        await File.WriteAllBytesAsync(path, bytes, cancellationToken).ConfigureAwait(false);
        return bytes;
    }

    private static string? GetString(JsonElement element, string property)
    {
        return element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
    }

    private static bool GetBool(JsonElement element, string property)
    {
        return element.TryGetProperty(property, out var value) &&
               value.ValueKind == JsonValueKind.True;
    }

    private static int GetInt(JsonElement element, string property, int fallback)
    {
        return element.TryGetProperty(property, out var value) && value.TryGetInt32(out var number)
            ? number
            : fallback;
    }
}
