using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using TorettoLauncher.Models;

namespace TorettoLauncher.Services;

/// <summary>
/// Servidor Yggdrasil local para cuentas offline. authlib-injector redirige la
/// autenticación del cliente hacia este servidor, que entrega una skin y una capa
/// firmadas. Al ser un agente Java funciona con Vanilla y con cualquier loader.
/// </summary>
public sealed class OfflineYggdrasilService
{
    private readonly AppState _state;
    private readonly MinecraftCosmeticsService _textureProvider;
    private readonly HttpClient _http = new()
    {
        Timeout = TimeSpan.FromSeconds(60),
    };
    private readonly SemaphoreSlim _startGate = new(1, 1);
    private readonly object _signLock = new();
    private readonly ConcurrentDictionary<string, Character> _byUuid = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, Character> _byName = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, byte[]> _textures = new(StringComparer.OrdinalIgnoreCase);
    private readonly RSA _rsa = RSA.Create(2048);
    private readonly string _publicKeyPem;

    private TcpListener? _listener;
    private CancellationTokenSource? _cancellationTokenSource;
    private string? _baseUrl;
    private string? _jarPath;

    private sealed record Character(
        string Uuid,
        string Name,
        string SkinHash,
        string? CapeHash,
        string Model);

    public OfflineYggdrasilService(
        AppState state,
        MinecraftCosmeticsService textureProvider)
    {
        _state = state;
        _textureProvider = textureProvider;
        _publicKeyPem = _rsa.ExportSubjectPublicKeyInfoPem().Trim();
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("TorettoLauncher/1.0.2Beta (Minecraft launcher)");
    }

    public async Task<IReadOnlyList<string>> PrepareForLaunchAsync(
        OfflineAccount account,
        CancellationToken cancellationToken = default)
    {
        if (_state.CurrentAccount is null)
        {
            throw new InvalidOperationException("No hay una cuenta offline seleccionada.");
        }

        var textures = _textureProvider.GetCharacterTextures(account);
        if (textures is null)
        {
            throw new InvalidOperationException("No se pudo preparar la skin del jugador.");
        }

        await EnsureStartedAsync(cancellationToken).ConfigureAwait(false);
        AddCharacter(textures);

        return BuildInjectorArguments(_jarPath!, _baseUrl!);
    }

    public async Task<IReadOnlyList<string>> PrepareForRemoteApiAsync(
        string apiRoot,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(apiRoot))
        {
            throw new InvalidOperationException("La API de skins del servidor está vacía.");
        }

        _jarPath = await AuthlibInjectorProvider.EnsureAsync(cancellationToken).ConfigureAwait(false);
        return BuildInjectorArguments(_jarPath, apiRoot);
    }

    public async Task<string?> TryShareToServerAsync(
        ServerEndpoint endpoint,
        OfflineAccount account,
        CancellationToken cancellationToken = default)
    {
        var textures = _textureProvider.GetCharacterTextures(account);
        if (textures is null)
        {
            return null;
        }

        var baseUri = endpoint.BuildBaseUri();
        var uploadUri = new Uri(baseUri, "toretto/yggdrasil/upload");
        var payload = JsonSerializer.Serialize(new
        {
            accountUuid = textures.AccountUuid,
            name = textures.AccountName,
            model = textures.Model,
            skin = Convert.ToBase64String(textures.SkinPng),
            cape = textures.CapePng is null ? null : Convert.ToBase64String(textures.CapePng),
        });

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            using var content = new StringContent(payload, Encoding.UTF8, "application/json");
            using var response = await _http.PostAsync(uploadUri, content, timeout.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            return new Uri(baseUri, "toretto/yggdrasil").ToString().TrimEnd('/');
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException)
        {
            return null;
        }
    }

    private static IReadOnlyList<string> BuildInjectorArguments(string jarPath, string apiRoot)
    {
        return
        [
            $"-javaagent:{jarPath}={apiRoot}",
            "-Dauthlibinjector.side=client",
            "-Dauthlibinjector.noShowServerName",
        ];
    }

    private async Task EnsureStartedAsync(CancellationToken cancellationToken)
    {
        if (_baseUrl is not null && _jarPath is not null)
        {
            return;
        }

        await _startGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_baseUrl is not null && _jarPath is not null)
            {
                return;
            }

            _jarPath = await AuthlibInjectorProvider.EnsureAsync(cancellationToken).ConfigureAwait(false);
            StartServer();
        }
        finally
        {
            _startGate.Release();
        }
    }

    private void StartServer()
    {
        if (_listener is not null)
        {
            return;
        }

        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;

        _listener = listener;
        _baseUrl = $"http://127.0.0.1:{port}";
        _cancellationTokenSource = new CancellationTokenSource();
        _ = Task.Run(() => AcceptLoopAsync(_listener, _cancellationTokenSource.Token));
    }

    private void AddCharacter(CosmeticCharacterTextures textures)
    {
        var uuid = textures.AccountUuid.Replace("-", string.Empty, StringComparison.Ordinal).ToLowerInvariant();
        var skinHash = Sha256Hex(textures.SkinPng);
        var capeHash = textures.CapePng is null ? null : Sha256Hex(textures.CapePng);

        _textures[skinHash] = textures.SkinPng;
        if (capeHash is not null && textures.CapePng is not null)
        {
            _textures[capeHash] = textures.CapePng;
        }

        var character = new Character(
            uuid,
            textures.AccountName,
            skinHash,
            capeHash,
            textures.Model);

        if (_byUuid.TryGetValue(uuid, out var previous) &&
            !string.Equals(previous.Name, character.Name, StringComparison.OrdinalIgnoreCase))
        {
            _byName.TryRemove(previous.Name, out _);
        }

        _byUuid[uuid] = character;
        _byName[character.Name] = character;
    }

    private async Task AcceptLoopAsync(TcpListener listener, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await listener.AcceptTcpClientAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (SocketException) when (!cancellationToken.IsCancellationRequested)
            {
                continue;
            }

            _ = Task.Run(() => HandleClientAsync(client, cancellationToken), cancellationToken);
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken cancellationToken)
    {
        try
        {
            using (client)
            {
                client.NoDelay = true;
                var stream = client.GetStream();
                var headerBuffer = new byte[32768];
                var readCount = 0;

                while (!ContainsHeaderEnd(headerBuffer, readCount))
                {
                    if (readCount >= headerBuffer.Length)
                    {
                        await SendAsync(stream, 431, "Request Header Fields Too Large", "text/plain; charset=utf-8",
                            Encoding.UTF8.GetBytes("headers too large"), cancellationToken).ConfigureAwait(false);
                        return;
                    }

                    var read = await stream.ReadAsync(
                        headerBuffer.AsMemory(readCount, headerBuffer.Length - readCount),
                        cancellationToken).ConfigureAwait(false);
                    if (read == 0)
                    {
                        return;
                    }

                    readCount += read;
                }

                var headerEnd = FindHeaderEnd(headerBuffer, readCount);
                var headerText = Encoding.ASCII.GetString(headerBuffer, 0, headerEnd);
                var firstLineEnd = headerText.IndexOf("\r\n", StringComparison.Ordinal);
                var requestLine = firstLineEnd >= 0 ? headerText[..firstLineEnd] : headerText;
                var parts = requestLine.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 2)
                {
                    await SendAsync(stream, 400, "Bad Request", "text/plain; charset=utf-8",
                        Encoding.UTF8.GetBytes("bad request"), cancellationToken).ConfigureAwait(false);
                    return;
                }

                var contentLength = GetContentLength(headerText);
                if (contentLength < 0 || contentLength > 1_048_576)
                {
                    await SendAsync(stream, 413, "Payload Too Large", "text/plain; charset=utf-8",
                        Encoding.UTF8.GetBytes("payload too large"), cancellationToken).ConfigureAwait(false);
                    return;
                }

                using var body = new MemoryStream();
                var initialBodyLength = readCount - headerEnd - 4;
                if (initialBodyLength > 0)
                {
                    body.Write(headerBuffer, headerEnd + 4, initialBodyLength);
                }

                while (body.Length < contentLength)
                {
                    var remaining = (int)Math.Min(8192, contentLength - body.Length);
                    var chunk = new byte[remaining];
                    var read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false);
                    if (read == 0)
                    {
                        return;
                    }

                    body.Write(chunk, 0, read);
                }

                var method = parts[0].ToUpperInvariant();
                var uri = new Uri(new Uri("http://127.0.0.1"), parts[1]);
                await HandleRequestAsync(stream, method, uri, body.ToArray(), cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // The launcher is closing or the client went away.
        }
        catch (IOException)
        {
            // The client went away.
        }
        catch (SocketException)
        {
            // The client went away.
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Yggdrasil request failed: {ex}");
        }
    }

    private async Task HandleRequestAsync(
        NetworkStream stream,
        string method,
        Uri uri,
        byte[] requestBody,
        CancellationToken cancellationToken)
    {
        var path = uri.AbsolutePath;

        if ((method == "GET" || method == "HEAD") && path == "/")
        {
            await SendJsonAsync(stream, 200, BuildMetadataJson(), cancellationToken).ConfigureAwait(false);
            return;
        }

        if (method == "GET" && path == "/status")
        {
            await SendJsonAsync(stream, 200,
                JsonSerializer.Serialize(new Dictionary<string, object?>
                {
                    ["user.count"] = _byUuid.Count,
                    ["token.count"] = 0,
                }), cancellationToken).ConfigureAwait(false);
            return;
        }

        if (method == "POST" && path == "/api/profiles/minecraft")
        {
            var response = BuildProfilesResponse(requestBody);
            await SendJsonAsync(stream, 200, response, cancellationToken).ConfigureAwait(false);
            return;
        }

        if (method == "GET" && path.StartsWith("/sessionserver/session/minecraft/profile/", StringComparison.Ordinal))
        {
            var uuid = path["/sessionserver/session/minecraft/profile/".Length..].Trim('/').ToLowerInvariant();
            if (_byUuid.TryGetValue(uuid, out var character))
            {
                await SendJsonAsync(stream, 200, BuildProfileJson(character), cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await SendEmptyAsync(stream, 204, "No Content", cancellationToken).ConfigureAwait(false);
            }
            return;
        }

        if (method == "GET" && path == "/sessionserver/session/minecraft/hasJoined")
        {
            var username = GetQueryParameter(uri.Query, "username");
            if (!string.IsNullOrWhiteSpace(username) && _byName.TryGetValue(username, out var character))
            {
                await SendJsonAsync(stream, 200, BuildProfileJson(character), cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await SendEmptyAsync(stream, 204, "No Content", cancellationToken).ConfigureAwait(false);
            }
            return;
        }

        if (method == "POST" && path == "/sessionserver/session/minecraft/join")
        {
            await SendEmptyAsync(stream, 204, "No Content", cancellationToken).ConfigureAwait(false);
            return;
        }

        if ((method == "GET" || method == "HEAD") && path.StartsWith("/textures/", StringComparison.Ordinal))
        {
            var hash = path["/textures/".Length..].Trim('/').ToLowerInvariant();
            if (_textures.TryGetValue(hash, out var bytes))
            {
                await SendBytesAsync(
                    stream,
                    200,
                    "OK",
                    "image/png",
                    bytes,
                    cancellationToken,
                    $"\"{hash}\"").ConfigureAwait(false);
            }
            else
            {
                await SendEmptyAsync(stream, 404, "Not Found", cancellationToken).ConfigureAwait(false);
            }
            return;
        }

        await SendEmptyAsync(stream, 404, "Not Found", cancellationToken).ConfigureAwait(false);
    }

    private string BuildMetadataJson()
    {
        return JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["signaturePublickey"] = _publicKeyPem,
            ["skinDomains"] = new[] { "127.0.0.1", "localhost" },
            ["meta"] = new Dictionary<string, object?>
            {
                ["serverName"] = "TorettoLauncher",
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
        catch
        {
            // An invalid body produces an empty list, like a lookup with no matches.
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
                ["id"] = character.Uuid,
                ["name"] = character.Name,
            });
        }

        return JsonSerializer.Serialize(result);
    }

    private string BuildProfileJson(Character character)
    {
        var textureEntries = new Dictionary<string, object?>
        {
            ["SKIN"] = BuildSkinTextureEntry(character),
        };
        if (character.CapeHash is not null)
        {
            textureEntries["CAPE"] = new Dictionary<string, object?>
            {
                ["url"] = $"{_baseUrl}/textures/{character.CapeHash}",
            };
        }

        var texturePayload = new Dictionary<string, object?>
        {
            ["timestamp"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            ["profileId"] = character.Uuid,
            ["profileName"] = character.Name,
            ["textures"] = textureEntries,
        };

        var valueJson = JsonSerializer.Serialize(texturePayload);
        var value = Convert.ToBase64String(Encoding.UTF8.GetBytes(valueJson));
        var signature = Sign(value);

        return JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["id"] = character.Uuid,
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

    private Dictionary<string, object?> BuildSkinTextureEntry(Character character)
    {
        var entry = new Dictionary<string, object?>
        {
            ["url"] = $"{_baseUrl}/textures/{character.SkinHash}",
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

    private static async Task SendJsonAsync(
        NetworkStream stream,
        int statusCode,
        string json,
        CancellationToken cancellationToken)
    {
        await SendBytesAsync(
            stream,
            statusCode,
            GetReason(statusCode),
            "application/json; charset=utf-8",
            Encoding.UTF8.GetBytes(json),
            cancellationToken).ConfigureAwait(false);
    }

    private static async Task SendEmptyAsync(
        NetworkStream stream,
        int statusCode,
        string reason,
        CancellationToken cancellationToken)
    {
        var header = Encoding.ASCII.GetBytes(
            $"HTTP/1.1 {statusCode} {reason}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
        await stream.WriteAsync(header, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task SendAsync(
        NetworkStream stream,
        int statusCode,
        string reason,
        string contentType,
        byte[] body,
        CancellationToken cancellationToken)
    {
        await SendBytesAsync(stream, statusCode, reason, contentType, body, cancellationToken).ConfigureAwait(false);
    }

    private static async Task SendBytesAsync(
        NetworkStream stream,
        int statusCode,
        string reason,
        string contentType,
        byte[] body,
        CancellationToken cancellationToken,
        string? etag = null)
    {
        var cache = etag is null ? "no-store" : "max-age=2592000, public";
        var etagHeader = etag is null ? string.Empty : $"ETag: {etag}\r\n";
        var header = Encoding.ASCII.GetBytes(
            $"HTTP/1.1 {statusCode} {reason}\r\n" +
            $"Content-Type: {contentType}\r\n" +
            $"Content-Length: {body.Length}\r\n" +
            "Connection: close\r\n" +
            etagHeader +
            $"Cache-Control: {cache}\r\n\r\n");
        await stream.WriteAsync(header, cancellationToken).ConfigureAwait(false);
        await stream.WriteAsync(body, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    private static string GetReason(int statusCode)
    {
        return statusCode switch
        {
            200 => "OK",
            204 => "No Content",
            400 => "Bad Request",
            404 => "Not Found",
            413 => "Payload Too Large",
            431 => "Request Header Fields Too Large",
            _ => "OK",
        };
    }

    private static bool ContainsHeaderEnd(byte[] buffer, int count)
    {
        return FindHeaderEnd(buffer, count) >= 0;
    }

    private static int FindHeaderEnd(byte[] buffer, int count)
    {
        for (var index = 0; index <= count - 4; index++)
        {
            if (buffer[index] == 13 && buffer[index + 1] == 10 &&
                buffer[index + 2] == 13 && buffer[index + 3] == 10)
            {
                return index;
            }
        }

        return -1;
    }

    private static int GetContentLength(string headerText)
    {
        foreach (var line in headerText.Split("\r\n", StringSplitOptions.RemoveEmptyEntries))
        {
            if (!line.StartsWith("content-length:", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var value = line["content-length:".Length..].Trim();
            return int.TryParse(value, out var length) ? length : -1;
        }

        return 0;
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

    private static string Sha256Hex(byte[] data)
    {
        return Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
    }
}
