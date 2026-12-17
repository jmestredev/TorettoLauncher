using System;
using System.Collections.Generic;
using System.Linq;

namespace TorettoLauncher.Models;

public sealed class ServerManifest
{
    public int SchemaVersion { get; set; } = 1;
    public string ServerId { get; set; } = string.Empty;
    public string ServerName { get; set; } = string.Empty;
    public string MinecraftVersion { get; set; } = string.Empty;
    public string Loader { get; set; } = "Fabric";
    public string LoaderVersion { get; set; } = string.Empty;
    public string Motd { get; set; } = string.Empty;
    public List<ServerManifestFile> Files { get; set; } = [];
}

public sealed class ServerManifestFile
{
    public string Path { get; set; } = string.Empty;
    public string Sha1 { get; set; } = string.Empty;
    public long Size { get; set; }
}

public sealed record ServerJoinTarget(
    ClientInstance Instance,
    ServerEndpoint Endpoint,
    ServerManifest Manifest);

public sealed record ServerEndpoint(string Host, int Port)
{
    public string DisplayAddress => Host.Contains(':') ? $"[{Host}]:{Port}" : $"{Host}:{Port}";

    public Uri BuildBaseUri() => new UriBuilder("http", Host, Port).Uri;

    public static bool TryParse(string? text, out ServerEndpoint? endpoint)
    {
        endpoint = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var value = text.Trim();
        if (value.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
        {
            value = value["http://".Length..];
        }
        else if (value.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            value = value["https://".Length..];
        }

        value = value.TrimEnd('/');
        if (value.Contains('/'))
        {
            value = value[..value.IndexOf('/')];
        }

        string host;
        var port = 25565;

        if (value.StartsWith('['))
        {
            var end = value.IndexOf(']');
            if (end < 0)
            {
                return false;
            }

            host = value[1..end];
            var remainder = value[(end + 1)..];
            if (remainder.StartsWith(':') && !int.TryParse(remainder[1..], out port))
            {
                return false;
            }
        }
        else
        {
            var colonCount = value.Count(c => c == ':');
            if (colonCount == 1)
            {
                var separator = value.LastIndexOf(':');
                host = value[..separator];
                if (!int.TryParse(value[(separator + 1)..], out port))
                {
                    return false;
                }
            }
            else
            {
                host = value;
            }
        }

        if (string.IsNullOrWhiteSpace(host) || port is < 1 or > 65535)
        {
            return false;
        }

        endpoint = new ServerEndpoint(host, port);
        return true;
    }
}
