using System;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace TorettoLauncher.Services;

public static class AuthlibInjectorProvider
{
    private const string JarFileName = "authlib-injector-1.2.8.jar";
    private const string JarSha256 = "9c7f4343e6c82034958ffb48c14a2cb0c85928be7283103ce17da00c6d5a7b10";

    private static readonly string[] DownloadUrls =
    [
        "https://github.com/yushijinhun/authlib-injector/releases/download/v1.2.8/authlib-injector-1.2.8.jar",
        "https://authlib-injector.yushi.moe/artifact/56/authlib-injector-1.2.8.jar",
    ];

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(60) };
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static readonly string CacheDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "TorettoLauncher",
        "cache",
        "authlib-injector");

    static AuthlibInjectorProvider()
    {
        Http.DefaultRequestHeaders.UserAgent.ParseAdd("TorettoLauncher/1.0.2Beta (Minecraft launcher)");
    }

    public static async Task<string> EnsureAsync(CancellationToken cancellationToken = default)
    {
        var path = Path.Combine(CacheDirectory, JarFileName);
        if (File.Exists(path) && HashMatchesSha256(path, JarSha256))
        {
            return path;
        }

        await Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (File.Exists(path) && HashMatchesSha256(path, JarSha256))
            {
                return path;
            }

            Directory.CreateDirectory(CacheDirectory);
            Exception? lastError = null;
            foreach (var url in DownloadUrls)
            {
                try
                {
                    var bytes = await Http.GetByteArrayAsync(url, cancellationToken).ConfigureAwait(false);
                    var hash = Convert.ToHexString(SHA256.HashData(bytes));
                    if (!hash.Equals(JarSha256, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidOperationException(
                            "La descarga de authlib-injector no pasó la verificación de integridad.");
                    }

                    await File.WriteAllBytesAsync(path, bytes, cancellationToken).ConfigureAwait(false);
                    return path;
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
                {
                    lastError = ex;
                }
            }

            throw new InvalidOperationException(
                "No se pudo descargar authlib-injector. Revisá la conexión a internet e intentá de nuevo.",
                lastError);
        }
        finally
        {
            Gate.Release();
        }
    }

    private static bool HashMatchesSha256(string path, string expected)
    {
        try
        {
            using var stream = File.OpenRead(path);
            return Convert.ToHexString(SHA256.HashData(stream)).Equals(expected, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }
}
