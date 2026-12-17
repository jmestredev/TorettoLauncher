using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Platform;
using MinecraftSkinRender;
using TorettoLauncher.Models;

namespace TorettoLauncher.Services;

public sealed record CosmeticsGameApplyResult(
    bool Applied,
    string Message);

public sealed record CosmeticCharacterTextures(
    string AccountUuid,
    string AccountName,
    byte[] SkinPng,
    byte[]? CapePng,
    string Model);

/// <summary>
/// Prepara skin y capa para Minecraft usando authlib-injector o, como respaldo, CustomSkinLoader.
/// CustomSkinLoader renderiza las texturas del cliente; no requiere servidor.
/// </summary>
public sealed class MinecraftCosmeticsService
{
    private const string LoaderModFileName = "CustomSkinLoader_Universal-15.1.jar";
    private const string LoaderModUrl =
        "https://cdn.modrinth.com/data/idMHQ4n2/versions/yyYvYfZI/CustomSkinLoader_Universal-15.1.jar";
    private const string LoaderModSha1 = "324e6921ecd576e44875981466e7f22170b6541a";
    private const string LoaderModVersion = "15.1";

    private static readonly HashSet<string> SupportedMinecraftVersions = new(StringComparer.OrdinalIgnoreCase)
    {
        "1.8", "1.8.8", "1.8.9", "1.9", "1.9.4", "1.10", "1.10.2", "1.11", "1.11.2",
        "1.12", "1.12.1", "1.12.2", "1.13.2", "1.14", "1.14.1", "1.14.2", "1.14.3", "1.14.4",
        "1.15", "1.15.1", "1.15.2", "1.16", "1.16.1", "1.16.2", "1.16.3", "1.16.4", "1.16.5",
        "1.17", "1.17.1", "1.18", "1.18.1", "1.18.2", "1.19", "1.19.1", "1.19.2", "1.19.3", "1.19.4",
        "1.20", "1.20.1", "1.20.2", "1.20.3", "1.20.4", "1.20.5", "1.20.6",
        "1.21", "1.21.1", "1.21.2", "1.21.3", "1.21.4", "1.21.5", "1.21.6", "1.21.7", "1.21.8",
        "1.21.9", "1.21.10", "1.21.11", "26.1", "26.1.1", "26.1.2", "26.2", "26.3",
    };

    private static readonly string LocalSkinSourceTemplate = """
        {
          "name": "LocalSkin",
          "type": "Legacy",
          "checkPNG": false,
          "skin": "LocalSkin/skins/{USERNAME}.png",
          "model": "auto",
          "cape": "LocalSkin/capes/{USERNAME}.png",
          "elytra": "LocalSkin/elytras/{USERNAME}.png"
        }
        """;

    private static readonly string DefaultConfigTemplate = """
        {
          "version": "15.1",
          "buildNumber": 41,
          "loadlist": [
            {
              "name": "LocalSkin",
              "type": "Legacy",
              "checkPNG": false,
              "skin": "LocalSkin/skins/{USERNAME}.png",
              "model": "auto",
              "cape": "LocalSkin/capes/{USERNAME}.png",
              "elytra": "LocalSkin/elytras/{USERNAME}.png"
            },
            {
              "name": "GameProfile",
              "type": "GameProfile"
            },
            {
              "name": "Mojang",
              "type": "MojangAPI",
              "apiRoot": "https://api.mojang.com/",
              "sessionRoot": "https://sessionserver.mojang.com/"
            }
          ],
          "enableTransparentSkin": true,
          "forceLoadAllTextures": true,
          "enableCape": true,
          "threadPoolSize": 8,
          "enableLogStdOut": false,
          "cacheExpiry": 30,
          "forceUpdateSkull": false,
          "enableLocalProfileCache": false,
          "enableCacheAutoClean": false,
          "forceDisableCache": false
        }
        """;

    private readonly AppState _state;
    private readonly CosmeticsService _cosmetics;
    private readonly HttpClient _http = new()
    {
        Timeout = TimeSpan.FromSeconds(60),
    };
    private readonly string _cacheDirectory;

    public MinecraftCosmeticsService(AppState state, CosmeticsService cosmetics)
    {
        _state = state;
        _cosmetics = cosmetics;
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("TorettoLauncher/1.0.1Beta (Minecraft launcher)");
        _cacheDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "TorettoLauncher",
            "cache",
            "cosmetics");
    }

    public static bool SupportsMinecraft(string? minecraftVersion)
    {
        return !string.IsNullOrWhiteSpace(minecraftVersion) &&
               SupportedMinecraftVersions.Contains(minecraftVersion);
    }

    public async Task<CosmeticsGameApplyResult> PrepareForLaunchAsync(
        string gameDirectory,
        string username,
        string? minecraftVersion,
        CancellationToken cancellationToken = default)
    {
        if (!SupportsMinecraft(minecraftVersion))
        {
            return new CosmeticsGameApplyResult(
                false,
                $"CustomSkinLoader {LoaderModVersion} (respaldo) no soporta Minecraft {minecraftVersion ?? "desconocido"}.");
        }

        if (string.IsNullOrWhiteSpace(username) ||
            string.IsNullOrWhiteSpace(gameDirectory) ||
            _state.CurrentAccount is not { } account)
        {
            return new CosmeticsGameApplyResult(false, "No hay una cuenta offline seleccionada.");
        }

        var profile = _cosmetics.LoadProfile(account.Uuid);
        var textures = BuildCharacterTextures(account, profile);
        if (textures is null)
        {
            return new CosmeticsGameApplyResult(false, "No se pudo leer la skin base.");
        }

        var composedSkin = textures.SkinPng;
        var capeBytes = textures.CapePng;
        var model = textures.Model;

        await EnsureModAsync(gameDirectory, cancellationToken);

        var localRoot = Path.Combine(gameDirectory, "CustomSkinLoader", "LocalSkin");
        var skinsDirectory = Path.Combine(localRoot, "skins");
        var capesDirectory = Path.Combine(localRoot, "capes");
        Directory.CreateDirectory(skinsDirectory);
        Directory.CreateDirectory(capesDirectory);

        var skinPath = Path.Combine(skinsDirectory, username + ".png");
        WriteIfDifferent(skinPath, composedSkin);

        var capePath = Path.Combine(capesDirectory, username + ".png");
        if (capeBytes is not null)
        {
            WriteIfDifferent(capePath, capeBytes);
        }
        else if (File.Exists(capePath))
        {
            File.Delete(capePath);
        }

        EnsureLocalSkinConfig(gameDirectory, model);

        return new CosmeticsGameApplyResult(
            true,
            $"Cosméticos aplicados con CustomSkinLoader {LoaderModVersion}.");
    }

    public CosmeticCharacterTextures? GetCharacterTextures(OfflineAccount account)
    {
        var profile = _cosmetics.LoadProfile(account.Uuid);
        return BuildCharacterTextures(account, profile);
    }

    private CosmeticCharacterTextures? BuildCharacterTextures(
        OfflineAccount account,
        CosmeticProfile profile)
    {
        var skinBytes = ResolveSkinBytes(account.Uuid, profile);
        if (skinBytes is null)
        {
            return null;
        }

        var capeBytes = ResolveCapeBytes(account.Uuid, profile);

        bool isLegacySkin;
        using (var image = SkinImage.Decode(skinBytes))
        {
            isLegacySkin = image.Height == 32;
        }

        var model = isLegacySkin
            ? "default"
            : string.Equals(profile.SkinModel, "slim", StringComparison.OrdinalIgnoreCase)
                ? "slim"
                : "default";

        return new CosmeticCharacterTextures(
            account.Uuid,
            account.Name,
            skinBytes,
            capeBytes,
            model);
    }

    private async Task EnsureModAsync(string gameDirectory, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(_cacheDirectory);
        var cachePath = Path.Combine(_cacheDirectory, LoaderModFileName);

        if (!File.Exists(cachePath) ||
            !Convert.ToHexString(SHA1.HashData(File.ReadAllBytes(cachePath))).Equals(
                LoaderModSha1,
                StringComparison.OrdinalIgnoreCase))
        {
            var bytes = await _http.GetByteArrayAsync(LoaderModUrl, cancellationToken);
            var actual = Convert.ToHexString(SHA1.HashData(bytes));
            if (!actual.Equals(LoaderModSha1, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("La descarga de CustomSkinLoader no pasó la verificación de integridad.");
            }

            await File.WriteAllBytesAsync(cachePath, bytes, cancellationToken);
        }

        var modsDirectory = Path.Combine(gameDirectory, "mods");
        Directory.CreateDirectory(modsDirectory);
        var targetPath = Path.Combine(modsDirectory, LoaderModFileName);
        if (!File.Exists(targetPath))
        {
            File.Copy(cachePath, targetPath, overwrite: true);
        }

        foreach (var file in Directory.EnumerateFiles(modsDirectory, "CustomSkinLoader*.jar"))
        {
            if (!string.Equals(Path.GetFileName(file), LoaderModFileName, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(file);
            }
        }
    }

    private void EnsureLocalSkinConfig(string gameDirectory, string model)
    {
        var directory = Path.Combine(gameDirectory, "CustomSkinLoader");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "CustomSkinLoader.json");

        JsonObject root;
        if (File.Exists(path))
        {
            try
            {
                root = JsonNode.Parse(File.ReadAllText(path)) as JsonObject ?? new JsonObject();
                var localSource = JsonNode.Parse(LocalSkinSourceTemplate) as JsonObject ?? BuildLocalSkinNode();
                var loadList = root["loadlist"] as JsonArray;
                if (loadList is null)
                {
                    loadList = [];
                    root["loadlist"] = loadList;
                }

                for (var index = loadList.Count - 1; index >= 0; index--)
                {
                    if (loadList[index] is JsonObject entry &&
                        entry["name"]?.GetValue<string>()?.Equals("LocalSkin", StringComparison.OrdinalIgnoreCase) == true)
                    {
                        loadList.RemoveAt(index);
                    }
                }

                localSource["model"] = model;
                loadList.Insert(0, localSource);
                root["enableCape"] = true;
                root["enableTransparentSkin"] = true;
            }
            catch
            {
                root = BuildDefaultConfig();
            }
        }
        else
        {
            root = BuildDefaultConfig();
        }

        if (root["loadlist"] is JsonArray list && list.Count > 0 && list[0] is JsonObject local)
        {
            local["model"] = model;
        }

        File.WriteAllText(
            path,
            root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }),
            new UTF8Encoding(false));
    }

    private static JsonObject BuildDefaultConfig()
    {
        return JsonNode.Parse(DefaultConfigTemplate) as JsonObject ?? new JsonObject();
    }

    private static JsonObject BuildLocalSkinNode()
    {
        return new JsonObject
        {
            ["name"] = "LocalSkin",
            ["type"] = "Legacy",
            ["checkPNG"] = false,
            ["skin"] = "LocalSkin/skins/{USERNAME}.png",
            ["model"] = "auto",
            ["cape"] = "LocalSkin/capes/{USERNAME}.png",
            ["elytra"] = "LocalSkin/elytras/{USERNAME}.png",
        };
    }

    private byte[]? ResolveSkinBytes(string accountUuid, CosmeticProfile profile)
    {
        if (profile.SkinSource == "custom")
        {
            var path = _cosmetics.GetCustomSkinPath(accountUuid, profile.CustomSkinFile);
            if (path is not null && File.Exists(path))
            {
                return File.ReadAllBytes(path);
            }
        }

        return LoadAssetBytes(CosmeticsService.DefaultSkinAsset);
    }

    private byte[]? ResolveCapeBytes(string accountUuid, CosmeticProfile profile)
    {
        if (profile.CapeSource == "custom")
        {
            var path = _cosmetics.GetCustomCapePath(accountUuid, profile.CustomCapeFile);
            return path is not null && File.Exists(path) ? File.ReadAllBytes(path) : null;
        }

        var cape = _cosmetics.FindCape(profile.CapeId);
        return cape is { IsNone: false } ? LoadAssetBytes(cape.TextureAsset) : null;
    }

    private static byte[]? LoadAssetBytes(string assetPath)
    {
        if (string.IsNullOrWhiteSpace(assetPath))
        {
            return null;
        }

        try
        {
            using var stream = AssetLoader.Open(new Uri(assetPath));
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            return memory.ToArray();
        }
        catch
        {
            return null;
        }
    }

    private static void WriteIfDifferent(string path, byte[] bytes)
    {
        if (File.Exists(path))
        {
            var existing = File.ReadAllBytes(path);
            if (existing.Length == bytes.Length && existing.AsSpan().SequenceEqual(bytes))
            {
                return;
            }
        }

        File.WriteAllBytes(path, bytes);
    }
}
