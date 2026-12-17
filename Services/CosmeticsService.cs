using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using TorettoLauncher.Models;

namespace TorettoLauncher.Services;

public sealed class CosmeticsService
{
    public const string DefaultSkinAsset = "avares://TorettoLauncher/Assets/Cosmetics/Skins/default.png";
    public const string DefaultSkinPreviewAsset = "avares://TorettoLauncher/Assets/Cosmetics/Previews/skin-default.png";
    public const string NonePreviewAsset = "avares://TorettoLauncher/Assets/Cosmetics/Previews/none.png";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    public IReadOnlyList<CosmeticDefinition> Capes { get; } =
    [
        new("none", "Sin capa", "Sin capa equipada.", NonePreviewAsset, string.Empty, true),
        new(
            "capa-toretto",
            "Toretto Naranja",
            "Naranja con el detalle negro de la marca.",
            "avares://TorettoLauncher/Assets/Cosmetics/Previews/cape-toretto.preview.png",
            "avares://TorettoLauncher/Assets/Cosmetics/Capes/cape-toretto.png",
            false),
        new(
            "capa-garage",
            "Garaje Nocturno",
            "Negro con líneas naranjas.",
            "avares://TorettoLauncher/Assets/Cosmetics/Previews/cape-garage.preview.png",
            "avares://TorettoLauncher/Assets/Cosmetics/Capes/cape-garage.png",
            false),
        new(
            "capa-racing",
            "Racing Check",
            "Cuadros de carrera con borde naranja.",
            "avares://TorettoLauncher/Assets/Cosmetics/Previews/cape-racing.preview.png",
            "avares://TorettoLauncher/Assets/Cosmetics/Capes/cape-racing.png",
            false),
        new(
            "capa-sunset",
            "Atardecer",
            "Degradado naranja y magenta.",
            "avares://TorettoLauncher/Assets/Cosmetics/Previews/cape-sunset.preview.png",
            "avares://TorettoLauncher/Assets/Cosmetics/Capes/cape-sunset.png",
            false),
    ];

    private readonly string _cosmeticsDirectory;

    public CosmeticsService()
    {
        _cosmeticsDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "TorettoLauncher",
            "cosmetics");
        Directory.CreateDirectory(_cosmeticsDirectory);
    }

    public CosmeticProfile LoadProfile(string accountUuid)
    {
        var path = GetProfilePath(accountUuid);
        CosmeticProfile? profile = null;
        try
        {
            if (File.Exists(path))
            {
                profile = JsonSerializer.Deserialize<CosmeticProfile>(
                    File.ReadAllText(path),
                    JsonOptions);
            }
        }
        catch
        {
            // A broken profile falls back to the default wardrobe.
        }

        profile ??= new CosmeticProfile();
        profile.AccountUuid = accountUuid;
        profile.CapeId = IsKnownCape(profile.CapeId) ? profile.CapeId : "none";
        profile.CapeSource = string.Equals(profile.CapeSource, "custom", StringComparison.OrdinalIgnoreCase)
            ? "custom"
            : "builtin";
        if (profile.CapeSource == "custom" && string.IsNullOrWhiteSpace(profile.CustomCapeFile))
        {
            profile.CapeSource = "builtin";
        }

        profile.SkinSource = string.Equals(profile.SkinSource, "custom", StringComparison.OrdinalIgnoreCase)
            ? "custom"
            : "default";
        profile.SkinModel = string.Equals(profile.SkinModel, "slim", StringComparison.OrdinalIgnoreCase)
            ? "slim"
            : "classic";
        return profile;
    }

    public void SaveProfile(CosmeticProfile profile)
    {
        Directory.CreateDirectory(_cosmeticsDirectory);
        profile.UpdatedAt = DateTimeOffset.UtcNow;
        File.WriteAllText(
            GetProfilePath(profile.AccountUuid),
            JsonSerializer.Serialize(profile, JsonOptions),
            new UTF8Encoding(false));
    }

    public string ImportCustomSkin(string accountUuid, string sourcePath)
    {
        var accountDirectory = GetAccountDirectory(accountUuid);
        Directory.CreateDirectory(accountDirectory);
        var destination = Path.Combine(accountDirectory, "skin.png");
        File.Copy(sourcePath, destination, overwrite: true);
        return "skin.png";
    }

    public string SaveCustomSkin(string accountUuid, byte[] pngBytes)
    {
        var accountDirectory = GetAccountDirectory(accountUuid);
        Directory.CreateDirectory(accountDirectory);
        File.WriteAllBytes(Path.Combine(accountDirectory, "skin.png"), pngBytes);
        return "skin.png";
    }

    public string SaveCustomCape(string accountUuid, byte[] pngBytes)
    {
        var accountDirectory = GetAccountDirectory(accountUuid);
        Directory.CreateDirectory(accountDirectory);
        File.WriteAllBytes(Path.Combine(accountDirectory, "cape.png"), pngBytes);
        return "cape.png";
    }

    public string? GetCustomSkinPath(string accountUuid, string? fileName)
    {
        return GetCustomFilePath(accountUuid, fileName);
    }

    public string? GetCustomCapePath(string accountUuid, string? fileName)
    {
        return GetCustomFilePath(accountUuid, fileName);
    }

    private string? GetCustomFilePath(string accountUuid, string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return null;
        }

        return Path.Combine(GetAccountDirectory(accountUuid), Path.GetFileName(fileName));
    }

    public CosmeticDefinition? FindCape(string id)
    {
        foreach (var cape in Capes)
        {
            if (string.Equals(cape.Id, id, StringComparison.OrdinalIgnoreCase))
            {
                return cape;
            }
        }

        return null;
    }

    private bool IsKnownCape(string id) => FindCape(id) is not null;

    private string GetProfilePath(string accountUuid)
    {
        return Path.Combine(_cosmeticsDirectory, "profile-" + Sanitize(accountUuid) + ".json");
    }

    private string GetAccountDirectory(string accountUuid)
    {
        return Path.Combine(_cosmeticsDirectory, Sanitize(accountUuid));
    }

    private static string Sanitize(string value)
    {
        foreach (var invalid in Path.GetInvalidFileNameChars())
        {
            value = value.Replace(invalid, '_');
        }

        return value;
    }
}
