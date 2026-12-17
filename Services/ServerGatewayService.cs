using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using TorettoLauncher.Models;

namespace TorettoLauncher.Services;

public sealed class ServerGatewayService : IAsyncDisposable
{
    private static readonly string[] SharedDirectories =
    [
        "mods",
        "config",
        "defaultconfigs",
        "kubejs",
        "scripts",
        "resourcepacks",
    ];

    private static readonly string[] HttpMethodPrefixes =
    [
        "GET ",
        "HEAD ",
        "POST ",
        "PUT ",
        "OPTIONS ",
        "PATCH ",
        "DELETE ",
        "TRACE ",
    ];

    private readonly ServerInstance _server;
    private readonly string _serverDirectory;
    private readonly string _loaderVersion;
    private readonly SharedYggdrasilService _sharedYggdrasil = new();

    private TcpListener? _listener;
    private CancellationTokenSource? _cts;
    private Task? _acceptTask;
    private ServerManifest _manifest = new();
    private int _internalPort;

    public ServerManifest Manifest => _manifest;

    public ServerGatewayService(ServerInstance server, string serverDirectory, string loaderVersion)
    {
        _server = server;
        _serverDirectory = serverDirectory;
        _loaderVersion = loaderVersion;
    }

    public static int FindFreeLoopbackPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    public async Task StartAsync(int publicPort, int internalPort, CancellationToken cancellationToken = default)
    {
        if (_cts is not null)
        {
            throw new InvalidOperationException("El gateway ya está iniciado.");
        }

        if (string.IsNullOrWhiteSpace(_loaderVersion))
        {
            throw new InvalidOperationException("No se pudo determinar la versión del loader del servidor.");
        }

        _internalPort = internalPort;
        _manifest = await BuildManifestAsync(cancellationToken).ConfigureAwait(false);

        var listener = new TcpListener(IPAddress.Any, publicPort);
        try
        {
            listener.Start();
        }
        catch (SocketException ex)
        {
            listener.Stop();
            throw new InvalidOperationException(
                $"No se pudo abrir el puerto {publicPort} para compartir el servidor: {ex.Message}",
                ex);
        }

        _listener = listener;
        _cts = new CancellationTokenSource();
        _acceptTask = Task.Run(() => AcceptLoopAsync(_cts.Token));
    }

    public void Stop()
    {
        try
        {
            _cts?.Cancel();
        }
        catch
        {
            // Shutdown must continue.
        }

        try
        {
            _listener?.Stop();
        }
        catch
        {
            // Shutdown must continue.
        }
    }

    public async ValueTask DisposeAsync()
    {
        Stop();
        if (_acceptTask is not null)
        {
            try
            {
                await _acceptTask.ConfigureAwait(false);
            }
            catch
            {
                // The listener was intentionally stopped.
            }
        }

        _cts?.Dispose();
        _cts = null;
        _acceptTask = null;
        _listener = null;
    }

    public static string? GetLocalAddress(int publicPort)
    {
        try
        {
            var interfaces = System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up &&
                            n.NetworkInterfaceType != System.Net.NetworkInformation.NetworkInterfaceType.Loopback);
            foreach (var networkInterface in interfaces)
            {
                foreach (var address in networkInterface.GetIPProperties().UnicastAddresses)
                {
                    if (address.Address.AddressFamily == AddressFamily.InterNetwork)
                    {
                        return $"{address.Address}:{publicPort}";
                    }
                }
            }
        }
        catch
        {
            // Showing the local address is optional.
        }

        return null;
    }

    private async Task<ServerManifest> BuildManifestAsync(CancellationToken cancellationToken)
    {
        var root = Path.GetFullPath(_serverDirectory);
        var files = new List<ServerManifestFile>();

        foreach (var directoryName in SharedDirectories)
        {
            var directory = Path.Combine(root, directoryName);
            if (!Directory.Exists(directory))
            {
                continue;
            }

            foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var relativePath = Path.GetRelativePath(root, file).Replace('\\', '/');
                await using var stream = File.OpenRead(file);
                var hash = await SHA1.HashDataAsync(stream, cancellationToken);
                files.Add(new ServerManifestFile
                {
                    Path = relativePath,
                    Sha1 = Convert.ToHexString(hash).ToLowerInvariant(),
                    Size = new FileInfo(file).Length,
                });
            }
        }

        return new ServerManifest
        {
            SchemaVersion = 1,
            ServerId = _server.Id,
            ServerName = _server.Name,
            MinecraftVersion = _server.MinecraftVersion,
            Loader = _server.KindLabel,
            LoaderVersion = _loaderVersion,
            Motd = _server.Motd,
            Files = files.OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase).ToList(),
        };
    }

    private async Task AcceptLoopAsync(CancellationToken cancellationToken)
    {
        if (_listener is null)
        {
            return;
        }

        while (!cancellationToken.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (SocketException)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    break;
                }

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
                var buffer = new byte[16384];
                var count = 0;

                using var headerTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                headerTimeout.CancelAfter(TimeSpan.FromSeconds(5));

                while (count < 4)
                {
                    var read = await stream.ReadAsync(
                        buffer.AsMemory(count, buffer.Length - count),
                        headerTimeout.Token).ConfigureAwait(false);
                    if (read == 0)
                    {
                        return;
                    }

                    count += read;
                }

                headerTimeout.CancelAfter(TimeSpan.FromSeconds(5));
                var prefix = Encoding.ASCII.GetString(buffer, 0, Math.Min(count, 8));
                var isHttp = HttpMethodPrefixes.Any(method =>
                    prefix.StartsWith(method, StringComparison.Ordinal));

                if (isHttp)
                {
                    while (!ContainsHeaderEnd(buffer, count))
                    {
                        if (count >= buffer.Length)
                        {
                            await SendTextAsync(stream, 431, "Request Header Fields Too Large", "headers too large", cancellationToken)
                                .ConfigureAwait(false);
                            return;
                        }

                        var read = await stream.ReadAsync(
                            buffer.AsMemory(count, buffer.Length - count),
                            headerTimeout.Token).ConfigureAwait(false);
                        if (read == 0)
                        {
                            return;
                        }

                        count += read;
                    }

                    await HandleHttpAsync(stream, buffer, count, cancellationToken).ConfigureAwait(false);
                    return;
                }

                await ProxyMinecraftAsync(stream, buffer, count, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // The gateway is stopping or the client went away.
        }
        catch (IOException ex)
        {
            Debug.WriteLine($"Gateway connection ended: {ex.Message}");
        }
        catch (SocketException ex)
        {
            Debug.WriteLine($"Gateway socket ended: {ex.Message}");
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Gateway request failed: {ex}");
        }
    }

    private async Task HandleHttpAsync(
        NetworkStream stream,
        byte[] buffer,
        int count,
        CancellationToken cancellationToken)
    {
        var headerEnd = FindHeaderEnd(buffer, count);
        if (headerEnd < 0)
        {
            await SendTextAsync(stream, 400, "Bad Request", "bad request", cancellationToken).ConfigureAwait(false);
            return;
        }

        var requestText = Encoding.ASCII.GetString(buffer, 0, headerEnd);
        var firstLineEnd = requestText.IndexOf("\r\n", StringComparison.Ordinal);
        if (firstLineEnd < 0)
        {
            await SendTextAsync(stream, 400, "Bad Request", "bad request", cancellationToken).ConfigureAwait(false);
            return;
        }

        var firstLine = requestText[..firstLineEnd];
        var parts = firstLine.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
        {
            await SendTextAsync(stream, 400, "Bad Request", "bad request", cancellationToken).ConfigureAwait(false);
            return;
        }

        Uri requestUri;
        try
        {
            requestUri = new Uri(new Uri("http://127.0.0.1"), parts[1]);
        }
        catch
        {
            await SendTextAsync(stream, 400, "Bad Request", "bad request", cancellationToken).ConfigureAwait(false);
            return;
        }

        var method = parts[0].ToUpperInvariant();
        var contentLength = GetContentLength(requestText);
        if (contentLength < 0 || contentLength > 1_048_576)
        {
            await SendTextAsync(stream, 413, "Payload Too Large", "payload too large", cancellationToken).ConfigureAwait(false);
            return;
        }

        byte[] requestBody = [];
        if (contentLength > 0)
        {
            var receivedBody = await ReadHttpBodyAsync(
                stream,
                buffer,
                count,
                headerEnd,
                contentLength,
                cancellationToken).ConfigureAwait(false);
            if (receivedBody is null)
            {
                await SendTextAsync(stream, 400, "Bad Request", "request body incomplete", cancellationToken).ConfigureAwait(false);
                return;
            }

            requestBody = receivedBody;
        }

        var hostHeader = GetHeaderValue(requestText, "host") ?? string.Empty;
        var yggdrasilResponse = _sharedYggdrasil.Handle(method, requestUri, requestBody, hostHeader);
        if (yggdrasilResponse is not null)
        {
            await SendBytesAsync(
                stream,
                yggdrasilResponse.StatusCode,
                yggdrasilResponse.Reason,
                yggdrasilResponse.ContentType,
                yggdrasilResponse.Body,
                cancellationToken,
                yggdrasilResponse.CacheControl).ConfigureAwait(false);
            return;
        }

        if (!string.Equals(method, "GET", StringComparison.OrdinalIgnoreCase))
        {
            await SendTextAsync(stream, 405, "Method Not Allowed", "method not allowed", cancellationToken).ConfigureAwait(false);
            return;
        }

        if (string.Equals(requestUri.AbsolutePath, "/toretto/manifest", StringComparison.OrdinalIgnoreCase))
        {
            var json = JsonSerializer.Serialize(_manifest);
            await SendBytesAsync(
                stream,
                200,
                "OK",
                "application/json; charset=utf-8",
                Encoding.UTF8.GetBytes(json),
                cancellationToken).ConfigureAwait(false);
            return;
        }

        if (string.Equals(requestUri.AbsolutePath, "/toretto/file", StringComparison.OrdinalIgnoreCase))
        {
            var requestedPath = GetQueryParameter(requestUri.Query, "path");
            if (string.IsNullOrWhiteSpace(requestedPath))
            {
                await SendTextAsync(stream, 400, "Bad Request", "missing path", cancellationToken).ConfigureAwait(false);
                return;
            }

            var entry = _manifest.Files.FirstOrDefault(f =>
                string.Equals(f.Path, requestedPath, StringComparison.OrdinalIgnoreCase));
            if (entry is null)
            {
                await SendTextAsync(stream, 404, "Not Found", "file not found", cancellationToken).ConfigureAwait(false);
                return;
            }

            var root = Path.GetFullPath(_serverDirectory);
            var filePath = Path.GetFullPath(Path.Combine(
                root,
                entry.Path.Replace('/', Path.DirectorySeparatorChar)));
            if (!filePath.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                !File.Exists(filePath))
            {
                await SendTextAsync(stream, 404, "Not Found", "file not found", cancellationToken).ConfigureAwait(false);
                return;
            }

            var fileInfo = new FileInfo(filePath);
            var header = Encoding.ASCII.GetBytes(
                "HTTP/1.1 200 OK\r\n" +
                "Content-Type: application/octet-stream\r\n" +
                $"Content-Length: {fileInfo.Length}\r\n" +
                "Connection: close\r\n" +
                "Cache-Control: no-store\r\n\r\n");
            await stream.WriteAsync(header, cancellationToken).ConfigureAwait(false);
            await using var fileStream = new FileStream(
                filePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                81920,
                useAsync: true);
            await fileStream.CopyToAsync(stream, cancellationToken).ConfigureAwait(false);
            await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
            return;
        }

        await SendTextAsync(stream, 404, "Not Found", "not found", cancellationToken).ConfigureAwait(false);
    }

    private async Task ProxyMinecraftAsync(
        NetworkStream clientStream,
        byte[] initialBuffer,
        int initialCount,
        CancellationToken cancellationToken)
    {
        using var upstream = new TcpClient { NoDelay = true };
        using (var connectTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
        {
            connectTimeout.CancelAfter(TimeSpan.FromSeconds(5));
            try
            {
                await upstream.ConnectAsync(IPAddress.Loopback, _internalPort, connectTimeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (SocketException)
            {
                return;
            }
        }

        using var connectionCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var upstreamStream = upstream.GetStream();
        await upstreamStream.WriteAsync(initialBuffer.AsMemory(0, initialCount), cancellationToken).ConfigureAwait(false);
        await upstreamStream.FlushAsync(cancellationToken).ConfigureAwait(false);

        var clientToUpstream = clientStream.CopyToAsync(upstreamStream, connectionCts.Token);
        var upstreamToClient = upstreamStream.CopyToAsync(clientStream, connectionCts.Token);
        await Task.WhenAny(clientToUpstream, upstreamToClient).ConfigureAwait(false);
        connectionCts.Cancel();

        try
        {
            await Task.WhenAll(clientToUpstream, upstreamToClient).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // The connection was closed.
        }
        catch (IOException)
        {
            // The connection was closed.
        }
    }

    private static async Task SendTextAsync(
        NetworkStream stream,
        int statusCode,
        string reason,
        string text,
        CancellationToken cancellationToken)
    {
        await SendBytesAsync(
            stream,
            statusCode,
            reason,
            "text/plain; charset=utf-8",
            Encoding.UTF8.GetBytes(text + "\n"),
            cancellationToken).ConfigureAwait(false);
    }

    private static async Task SendBytesAsync(
        NetworkStream stream,
        int statusCode,
        string reason,
        string contentType,
        byte[] body,
        CancellationToken cancellationToken,
        string cacheControl = "no-store")
    {
        var header = Encoding.ASCII.GetBytes(
            $"HTTP/1.1 {statusCode} {reason}\r\n" +
            $"Content-Type: {contentType}\r\n" +
            $"Content-Length: {body.Length}\r\n" +
            "Connection: close\r\n" +
            $"Cache-Control: {cacheControl}\r\n\r\n");
        await stream.WriteAsync(header, cancellationToken).ConfigureAwait(false);
        await stream.WriteAsync(body, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task<byte[]?> ReadHttpBodyAsync(
        NetworkStream stream,
        byte[] buffer,
        int count,
        int headerEnd,
        int contentLength,
        CancellationToken cancellationToken)
    {
        var bodyStart = headerEnd + 4;
        var initialLength = Math.Clamp(count - bodyStart, 0, contentLength);
        using var body = new MemoryStream(contentLength);
        if (initialLength > 0)
        {
            body.Write(buffer, bodyStart, initialLength);
        }

        while (body.Length < contentLength)
        {
            var chunk = new byte[(int)Math.Min(8192, contentLength - body.Length)];
            var read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                return null;
            }

            body.Write(chunk, 0, read);
        }

        return body.ToArray();
    }

    private static int GetContentLength(string headerText)
    {
        var value = GetHeaderValue(headerText, "content-length");
        return int.TryParse(value, out var length) ? length : 0;
    }

    private static string? GetHeaderValue(string headerText, string name)
    {
        foreach (var line in headerText.Split("\r\n", StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = line.IndexOf(':');
            if (separator <= 0)
            {
                continue;
            }

            if (string.Equals(line[..separator].Trim(), name, StringComparison.OrdinalIgnoreCase))
            {
                return line[(separator + 1)..].Trim();
            }
        }

        return null;
    }

    private static bool ContainsHeaderEnd(byte[] buffer, int count)
    {
        return FindHeaderEnd(buffer, count) >= 0;
    }

    private static int FindHeaderEnd(byte[] buffer, int count)
    {
        for (var i = 0; i <= count - 4; i++)
        {
            if (buffer[i] == 13 && buffer[i + 1] == 10 && buffer[i + 2] == 13 && buffer[i + 3] == 10)
            {
                return i;
            }
        }

        return -1;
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
}
