using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MinecraftSkinRender;
using TorettoLauncher.Models;

namespace TorettoLauncher.Services;

public sealed record YggdrasilHttpResponse(
    int StatusCode,
    string Reason,
    string ContentType,
    byte[] Body,
    string CacheControl = "no-store");

/// <summary>
/// API Yggdrasil compartida que vive dentro del gateway de un servidor de
/// TorettoLauncher. Los clientes suben su skin/capa y todos consultan los
/// perfiles desde el mismo puerto del servidor.
/// </summary>
public sealed class SharedYggdrasilService
{
    public const string ApiPath = "/toretto/yggdrasil";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    private readonly RSA _rsa = RSA.Create(2048);
    private readonly string _publicKeyPem;
    private readonly object _signLock = new();
    private readonly ConcurrentDictionary<string, Character> _byUuid = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, Character> _byName = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, byte[]> _textures = new(StringComparer.OrdinalIgnoreCase);

    private sealed record Character(
        string Id,
        string Name,
        string SkinHash,
        string? CapeHash,
        string Model);

    private sealed class UploadPayload
    {
        public string? AccountUuid { get; set; }
        public string? Name { get; set; }
        public string? Model { get; set; }
        public string? Skin { get; set; }
        public string? Cape { get; set; }
    }

    public SharedYggdrasilService()
    {
        _publicKeyPem = _rsa.ExportSubjectPublicKeyInfoPem().Trim();
    }

    public YggdrasilHttpResponse? Handle(
        string method,
        Uri uri,
        byte[] requestBody,
        string hostHeader)
    {
        var path = uri.AbsolutePath.TrimEnd('/');
        if (!path.StartsWith(ApiPath, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (path.Equals(ApiPath, StringComparison.OrdinalIgnoreCase))
        {
            return method == "GET"
                ? Json(200, BuildMetadataJson(hostHeader))
                : MethodNotAllowed();
        }

        if (path.Equals(ApiPath + "/status", StringComparison.OrdinalIgnoreCase))
        {
            return method == "GET"
                ? Json(200, JsonSerializer.Serialize(new Dictionary<string, object?>
                {
                    ["profiles"] = _byUuid.Count,
                    ["textures"] = _textures.Count,
                }))
                : MethodNotAllowed();
        }

        if (path.Equals(ApiPath + "/upload", StringComparison.OrdinalIgnoreCase))
        {
            return method == "POST"
                ? HandleUpload(requestBody)
                : MethodNotAllowed();
        }

        if (path.Equals(ApiPath + "/api/profiles/minecraft", StringComparison.OrdinalIgnoreCase))
        {
            return method == "POST"
                ? Json(200, BuildProfilesResponse(requestBody))
                : MethodNotAllowed();
        }

        const string profilePrefix = ApiPath + "/sessionserver/session/minecraft/profile/";
        if (path.StartsWith(profilePrefix, StringComparison.OrdinalIgnoreCase))
        {
            if (method != "GET")
            {
                return MethodNotAllowed();
            }

            var uuid = path[profilePrefix.Length..].Trim('/').ToLowerInvariant();
            return _byUuid.TryGetValue(uuid, out var character)
                ? Json(200, BuildProfileJson(character, hostHeader))
                : Empty(204);
        }

        if (path.Equals(ApiPath + "/sessionserver/session/minecraft/hasJoined", StringComparison.OrdinalIgnoreCase))
        {
            if (method != "GET")
            {
                return MethodNotAllowed();
            }

            var username = GetQueryParameter(uri.Query, "username");
            return !string.IsNullOrWhiteSpace(username) && _byName.TryGetValue(username, out var character)
                ? Json(200, BuildProfileJson(character, hostHeader))
                : Empty(204);
        }

        if (path.Equals(ApiPath + "/sessionserver/session/minecraft/join", StringComparison.OrdinalIgnoreCase))
        {
            return method == "POST" ? Empty(204) : MethodNotAllowed();
        }

        const string texturePrefix = ApiPath + "/textures/";
        if (path.StartsWith(texturePrefix, StringComparison.OrdinalIgnoreCase))
        {
            if (method is not ("GET" or "HEAD"))
            {
                return MethodNotAllowed();
            }

            var hash = path[texturePrefix.Length..].Trim('/').ToLowerInvariant();
            return _textures.TryGetValue(hash, out var bytes)
                ? new YggdrasilHttpResponse(
                    200,
                    "OK",
                    "image/png",
                    method == "HEAD" ? [] : bytes,
                    "max-age=2592000, public")
                : Empty(404);
        }

        return Empty(404);
    }

    private YggdrasilHttpResponse HandleUpload(byte[] requestBody)
    {
        try
        {
            var payload = JsonSerializer.Deserialize<UploadPayload>(requestBody, JsonOptions);
            if (payload is null ||
                string.IsNullOrWhiteSpace(payload.Name) ||
                string.IsNullOrWhiteSpace(payload.Skin))
            {
                return Error(400, "invalid upload");
            }

            var name = payload.Name.Trim();
            if (name.Length > 16 ||
                name.Any(character => !char.IsLetterOrDigit(character) && character != '_'))
            {
                return Error(400, "invalid player name");
            }

            var skinBytes = Convert.FromBase64String(payload.Skin);
            using (var skinImage = SkinImage.Decode(skinBytes))
            {
                if (skinImage.Width != 64 ||
                    (skinImage.Height != 64 && skinImage.Height != 32))
                {
                    return Error(400, "invalid skin image");
                }

                var skinHeight = skinImage.Height;
                byte[]? capeBytes = null;
                if (!string.IsNullOrWhiteSpace(payload.Cape))
                {
                    capeBytes = Convert.FromBase64String(payload.Cape);
                    using var capeImage = SkinImage.Decode(capeBytes);
                    if (capeImage.Width != 64 || capeImage.Height != 32)
                    {
                        return Error(400, "invalid cape image");
                    }
                }

                var skinHash = Sha256Hex(skinBytes);
                _textures[skinHash] = skinBytes;

                string? capeHash = null;
                if (capeBytes is not null)
                {
                    capeHash = Sha256Hex(capeBytes);
                    _textures[capeHash] = capeBytes;
                }

                var model = skinHeight == 32
                    ? "default"
                    : string.Equals(payload.Model, "slim", StringComparison.OrdinalIgnoreCase)
                        ? "slim"
                        : "default";

                var offlineUuid = AppState.CreateOfflineUuid(name)
                    .Replace("-", string.Empty, StringComparison.Ordinal)
                    .ToLowerInvariant();
                var accountUuid = NormalizeUuid(payload.AccountUuid) ?? offlineUuid;

                AddCharacter(accountUuid, name, skinHash, capeHash, model);
                if (!string.Equals(accountUuid, offlineUuid, StringComparison.OrdinalIgnoreCase))
                {
                    AddCharacter(offlineUuid, name, skinHash, capeHash, model);
                }

                _byName[name] = _byUuid[offlineUuid];
            }

            return Json(200, JsonSerializer.Serialize(new Dictionary<string, object?>
            {
                ["ok"] = true,
                ["name"] = name,
            }));
        }
        catch (Exception ex) when (ex is JsonException or FormatException or InvalidOperationException)
        {
            return Error(400, "invalid upload");
        }
    }

    private void AddCharacter(
        string id,
        string name,
        string skinHash,
        string? capeHash,
        string model)
    {
        _byUuid[id] = new Character(id, name, skinHash, capeHash, model);
    }

    private string BuildMetadataJson(string hostHeader)
    {
        var hostName = GetHostName(hostHeader);
        var skinDomains = new List<string> { hostName };
        foreach (var local in GetLocalAddresses().Concat(["localhost", "127.0.0.1"]))
        {
            if (!skinDomains.Contains(local, StringComparer.OrdinalIgnoreCase))
            {
                skinDomains.Add(local);
            }
        }

        return JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["signaturePublickey"] = _publicKeyPem,
            ["skinDomains"] = skinDomains,
            ["meta"] = new Dictionary<string, object?>
            {
                ["serverName"] = "TorettoLauncher Server",
                ["implementationName"] = "TorettoLauncher",
                ["implementationVersion"] = "1.0.2Beta",
                ["feature.non_email_login"] = true,
            },
        });
    }

    private string BuildProfilesResponse(byte[] requestBody)
    {
        var names = new List<string>();
        try
        {
            using var document = JsonDocument.Parse(requestBody);
            if (document.RootElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in document.RootElement.EnumerateArray())
                {
                    var name = item.GetString();
                    if (!string.IsNullOrWhiteSpace(name))
                    {
                        names.Add(name);
                    }
                }
            }
        }
        catch (JsonException)
        {
            // No names means no results.
        }

        var result = new List<Dictionary<string, object?>>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in names)
        {
            if (!seen.Add(name) || !_byName.TryGetValue(name, out var character))
            {
                continue;
            }

            result.Add(new Dictionary<string, object?>
            {
                ["id"] = character.Id,
                ["name"] = character.Name,
            });
        }

        return JsonSerializer.Serialize(result);
    }

    private string BuildProfileJson(Character character, string hostHeader)
    {
        var baseUrl = GetApiBaseUrl(hostHeader);
        var textures = new Dictionary<string, object?>
        {
            ["SKIN"] = BuildSkinEntry(character, baseUrl),
        };
        if (character.CapeHash is not null)
        {
            textures["CAPE"] = new Dictionary<string, object?>
            {
                ["url"] = $"{baseUrl}/textures/{character.CapeHash}",
            };
        }

        var texturePayload = new Dictionary<string, object?>
        {
            ["timestamp"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            ["profileId"] = character.Id,
            ["profileName"] = character.Name,
            ["textures"] = textures,
        };
        var value = Convert.ToBase64String(
            Encoding.UTF8.GetBytes(JsonSerializer.Serialize(texturePayload)));
        var signature = Sign(value);

        return JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["id"] = character.Id,
            ["name"] = character.Name,
            ["properties"] = new[]
            {
                new Dictionary<string, object?>
                {
                    ["name"] = "textures",
                    ["value"] = value,
                    ["signature"] = signature,
                },
            },
        });
    }

    private static Dictionary<string, object?> BuildSkinEntry(Character character, string baseUrl)
    {
        var entry = new Dictionary<string, object?>
        {
            ["url"] = $"{baseUrl}/textures/{character.SkinHash}",
        };
        if (string.Equals(character.Model, "slim", StringComparison.OrdinalIgnoreCase))
        {
            entry["metadata"] = new Dictionary<string, object?>
            {
                ["model"] = "slim",
            };
        }

        return entry;
    }

    private string Sign(string value)
    {
        lock (_signLock)
        {
            var signature = _rsa.SignData(
                Encoding.UTF8.GetBytes(value),
                HashAlgorithmName.SHA1,
                RSASignaturePadding.Pkcs1);
            return Convert.ToBase64String(signature);
        }
    }

    private static IEnumerable<string> GetLocalAddresses()
    {
        var addresses = new List<string>();
        try
        {
            foreach (var networkInterface in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (networkInterface.OperationalStatus != OperationalStatus.Up ||
                    networkInterface.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                {
                    continue;
                }

                foreach (var unicast in networkInterface.GetIPProperties().UnicastAddresses)
                {
                    if (unicast.Address.AddressFamily == AddressFamily.InterNetwork)
                    {
                        addresses.Add(unicast.Address.ToString());
                    }
                }
            }
        }
        catch
        {
            // Listing local interfaces is best-effort.
        }

        return addresses;
    }

    private static string GetApiBaseUrl(string hostHeader)
    {
        var host = string.IsNullOrWhiteSpace(hostHeader) ? "127.0.0.1" : hostHeader.Trim();
        return $"http://{host}{ApiPath}";
    }

    private static string GetHostName(string hostHeader)
    {
        if (string.IsNullOrWhiteSpace(hostHeader))
        {
            return "127.0.0.1";
        }

        var value = hostHeader.Trim();
        if (value.StartsWith('['))
        {
            var end = value.IndexOf(']');
            if (end > 1)
            {
                return value[1..end];
            }
        }

        var colon = value.LastIndexOf(':');
        if (colon > 0 && value.Count(character => character == ':') == 1)
        {
            return value[..colon];
        }

        return value;
    }

    private static string? NormalizeUuid(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var normalized = value.Trim().Replace("-", string.Empty, StringComparison.Ordinal).ToLowerInvariant();
        return normalized.Length == 32 && normalized.All(Uri.IsHexDigit) ? normalized : null;
    }

    private static string Sha256Hex(byte[] data)
    {
        return Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
    }

    private static string? GetQueryParameter(string query, string name)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return null;
        }

        var value = query.StartsWith('?') ? query[1..] : query;
        foreach (var pair in value.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = pair.Split('=', 2);
            if (parts.Length == 2 &&
                string.Equals(Uri.UnescapeDataString(parts[0]), name, StringComparison.OrdinalIgnoreCase))
            {
                return Uri.UnescapeDataString(parts[1]);
            }
        }

        return null;
    }

    private static YggdrasilHttpResponse Json(int statusCode, string json)
    {
        return new YggdrasilHttpResponse(
            statusCode,
            GetReason(statusCode),
            "application/json; charset=utf-8",
            Encoding.UTF8.GetBytes(json));
    }

    private static YggdrasilHttpResponse Empty(int statusCode)
    {
        return new YggdrasilHttpResponse(statusCode, GetReason(statusCode), "application/json", []);
    }

    private static YggdrasilHttpResponse Error(int statusCode, string message)
    {
        return Json(statusCode, JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["error"] = message,
        }));
    }

    private static YggdrasilHttpResponse MethodNotAllowed()
    {
        return Error(405, "method not allowed");
    }

    private static string GetReason(int statusCode)
    {
        return statusCode switch
        {
            200 => "OK",
            204 => "No Content",
            400 => "Bad Request",
            404 => "Not Found",
            405 => "Method Not Allowed",
            _ => "OK",
        };
    }
}
