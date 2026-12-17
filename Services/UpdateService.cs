using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace TorettoLauncher.Services;

/// <summary>
/// Autoactualización por GitHub Releases. Solo se activa en builds Release ejecutados
/// desde una copia instalada (con unins000.exe junto al ejecutable).
/// </summary>
public sealed class UpdateService
{
    private const string RepositoryOwner = "jmestredev";
    private const string RepositoryName = "TorettoLauncher";
    private const string SetupAssetPrefix = "TorettoLauncher-Setup-";
    private const string SetupAssetSuffix = ".exe";
    private const string SumsAssetName = "SHA256SUMS.txt";
    private const string UninstallerMarker = "unins000.exe";

    private static readonly string ReleasesUrl =
        $"https://api.github.com/repos/{RepositoryOwner}/{RepositoryName}/releases?per_page=30";

    private static readonly TimeSpan CheckInterval = TimeSpan.FromHours(12);
    private static readonly TimeSpan ApiTimeout = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan SumsTimeout = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan InstallerWaitTimeout = TimeSpan.FromMinutes(3);

    private static readonly JsonSerializerOptions CacheJsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    private readonly string _baseDirectory;
    private readonly string _appDataDirectory;
    private readonly string _cachePath;
    private readonly string _updatesDirectory;
    private readonly HttpClient _http;
    private readonly UpdateVersion _currentVersion;
    private readonly bool _isEnabled;

    public UpdateVersion CurrentVersion => _currentVersion;

    /// <summary>
    /// True solo en builds Release sobre una copia instalada. En Debug o portable
    /// no se consulta la API, no se descarga nada y nunca se instala.
    /// </summary>
    public bool IsEnabled => _isEnabled;

    public UpdateService()
    {
        _baseDirectory = AppContext.BaseDirectory;
        _appDataDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "TorettoLauncher");
        _cachePath = Path.Combine(_appDataDirectory, "update-state.json");
        _updatesDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "TorettoLauncher",
            "updates");
        _currentVersion = ReadCurrentVersion();
        _isEnabled = IsUpdateSupported(_baseDirectory);

        _http = new HttpClient { Timeout = TimeSpan.FromMinutes(15) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(
            $"TorettoLauncher/{_currentVersion} (auto-update)");
    }

    /// <summary>
    /// Indica si la carpeta actual es una copia instalada por el instalador Inno Setup.
    /// </summary>
    public static bool IsInstalledCopy(string baseDirectory)
    {
        if (string.IsNullOrWhiteSpace(baseDirectory))
        {
            return false;
        }

        return File.Exists(Path.Combine(baseDirectory, UninstallerMarker));
    }

    private static bool IsUpdateSupported(string baseDirectory)
    {
#if DEBUG
        return false;
#else
        return IsInstalledCopy(baseDirectory);
#endif
    }

    private static UpdateVersion ReadCurrentVersion()
    {
        var assembly = typeof(UpdateService).Assembly;
        var informational = assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion;
        if (UpdateVersion.TryParse(informational, out var version))
        {
            return version;
        }

        var assemblyVersion = assembly.GetName().Version;
        if (assemblyVersion is not null)
        {
            var fallback = $"{assemblyVersion.Major}.{assemblyVersion.Minor}." +
                           $"{Math.Max(assemblyVersion.Build, 0)}.{Math.Max(assemblyVersion.Revision, 0)}";
            if (UpdateVersion.TryParse(fallback, out version))
            {
                return version;
            }
        }

        return new UpdateVersion(0, 0, 0);
    }

    /// <summary>
    /// Consulta el estado cacheado y, si corresponde, la API de GitHub. Deja el
    /// instalador descargado y verificado y devuelve la actualización lista, o null.
    /// No lanza excepciones: los errores y la cancelación se ignoran en silencio.
    /// </summary>
    public async Task<UpdateInfo?> CheckForUpdateAsync(CancellationToken cancellationToken = default)
    {
        if (!_isEnabled)
        {
            return null;
        }

        try
        {
            return await CheckCoreAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return null;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"No se pudo comprobar o descargar la actualización: {ex}");
            return null;
        }
    }

    private async Task<UpdateInfo?> CheckCoreAsync(CancellationToken cancellationToken)
    {
        var cache = LoadCache() ?? new UpdateCache();
        var now = DateTimeOffset.UtcNow;
        var shouldCheckApi = cache.LastCheckedUtc is null ||
                             now - cache.LastCheckedUtc.Value >= CheckInterval;

        if (shouldCheckApi)
        {
            // Se registra el intento aunque la API falle, para no consultarla en cada inicio.
            cache.LastCheckedUtc = now;
            try
            {
                var releases = await FetchReleasesAsync(cancellationToken).ConfigureAwait(false);
                cache.Release = SelectRelease(releases, _currentVersion);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                // Se conserva el release previamente cacheado (si había uno más nuevo).
                Debug.WriteLine($"No se pudo consultar GitHub Releases: {ex}");
            }

            SaveCache(cache);
        }

        var release = cache.Release;
        if (release is null ||
            !UpdateVersion.TryParse(release.Tag, out var releaseVersion) ||
            !releaseVersion.IsNewerThan(_currentVersion))
        {
            if (cache.Release is not null)
            {
                // La app ya se actualizó (o el tag cacheado dejó de ser válido): limpiar.
                cache.Release = null;
                SaveCache(cache);
            }

            return null;
        }

        var installerPath = await EnsureInstallerAsync(release, cache, cancellationToken)
            .ConfigureAwait(false);
        if (installerPath is null)
        {
            return null;
        }

        var versionLabel = string.IsNullOrWhiteSpace(release.VersionLabel)
            ? release.Tag
            : release.VersionLabel;
        return new UpdateInfo(versionLabel, release.Tag, installerPath);
    }

    private async Task<List<ReleaseDto>> FetchReleasesAsync(CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(ApiTimeout);

        using var request = new HttpRequestMessage(HttpMethod.Get, ReleasesUrl);
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        request.Headers.TryAddWithoutValidation("X-GitHub-Api-Version", "2022-11-28");

        using var response = await _http
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content
            .ReadAsStreamAsync(timeout.Token)
            .ConfigureAwait(false);
        var releases = await JsonSerializer
            .DeserializeAsync<List<ReleaseDto>>(stream, cancellationToken: timeout.Token)
            .ConfigureAwait(false);
        return releases ?? [];
    }

    /// <summary>
    /// Elige, entre todos los releases publicados (pre-releases incluidas, drafts no),
    /// la versión más nueva que sea mayor a la actual y tenga asset de Setup.
    /// </summary>
    private static CachedRelease? SelectRelease(
        IReadOnlyList<ReleaseDto> releases,
        UpdateVersion currentVersion)
    {
        CachedRelease? best = null;
        UpdateVersion bestVersion = default;

        foreach (var release in releases)
        {
            if (release.Draft || string.IsNullOrWhiteSpace(release.TagName))
            {
                continue;
            }

            var tag = release.TagName.Trim();
            if (!UpdateVersion.TryParse(tag, out var version) || !version.IsNewerThan(currentVersion))
            {
                continue;
            }

            if (best is not null && version.CompareTo(bestVersion) <= 0)
            {
                continue;
            }

            var setup = release.Assets?.FirstOrDefault(asset =>
                !string.IsNullOrWhiteSpace(asset.Name) &&
                IsSetupAssetName(asset.Name) &&
                !string.IsNullOrWhiteSpace(asset.BrowserDownloadUrl));
            if (setup is null)
            {
                continue;
            }

            var sums = release.Assets?.FirstOrDefault(asset =>
                string.Equals(asset.Name, SumsAssetName, StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(asset.BrowserDownloadUrl));

            var setupName = Path.GetFileName(setup.Name!);
            best = new CachedRelease
            {
                Tag = tag,
                VersionLabel = tag.TrimStart('v', 'V'),
                AssetName = setupName,
                AssetUrl = setup.BrowserDownloadUrl!.Trim(),
                Sha256 = ExtractSha256Digest(setup.Digest),
                SumsUrl = sums?.BrowserDownloadUrl?.Trim(),
            };
            bestVersion = version;
        }

        return best;
    }

    private static bool IsSetupAssetName(string? assetName)
    {
        return !string.IsNullOrWhiteSpace(assetName) &&
               assetName.StartsWith(SetupAssetPrefix, StringComparison.OrdinalIgnoreCase) &&
               assetName.EndsWith(SetupAssetSuffix, StringComparison.OrdinalIgnoreCase);
    }

    private static string? ExtractSha256Digest(string? digest)
    {
        if (string.IsNullOrWhiteSpace(digest))
        {
            return null;
        }

        const string prefix = "sha256:";
        var value = digest.Trim();
        if (!value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var hash = value[prefix.Length..].Trim();
        return IsSha256Hex(hash) ? hash.ToLowerInvariant() : null;
    }

    private static bool IsSha256Hex(string? value)
    {
        return value is not null &&
               value.Length == 64 &&
               value.All(char.IsAsciiHexDigit);
    }

    /// <summary>
    /// Busca el SHA-256 del archivo indicado dentro de un SHA256SUMS.txt.
    /// Acepta las variantes "hash  archivo" y "hash *archivo".
    /// </summary>
    public static string? FindSha256InSums(string? sumsContent, string? fileName)
    {
        if (string.IsNullOrWhiteSpace(sumsContent) || string.IsNullOrWhiteSpace(fileName))
        {
            return null;
        }

        var expectedName = Path.GetFileName(fileName.Trim());
        foreach (var rawLine in sumsContent.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            var parts = line.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2)
            {
                continue;
            }

            var hash = parts[0].Trim();
            if (!IsSha256Hex(hash))
            {
                continue;
            }

            var name = parts[1].Trim();
            if (name.StartsWith('*'))
            {
                name = name[1..].TrimStart();
            }

            name = Path.GetFileName(name);
            if (string.Equals(name, expectedName, StringComparison.OrdinalIgnoreCase))
            {
                return hash.ToLowerInvariant();
            }
        }

        return null;
    }

    private async Task<string?> FetchSumsHashAsync(
        string sumsUrl,
        string assetName,
        CancellationToken cancellationToken)
    {
        if (!TryGetHttpsUri(sumsUrl, out var uri))
        {
            return null;
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(SumsTimeout);

        using var response = await _http.GetAsync(uri, timeout.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var content = await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
        return FindSha256InSums(content, assetName);
    }

    private async Task<string?> EnsureInstallerAsync(
        CachedRelease release,
        UpdateCache cache,
        CancellationToken cancellationToken)
    {
        var fileName = Path.GetFileName(release.AssetName);
        if (string.IsNullOrWhiteSpace(fileName) ||
            !IsSetupAssetName(fileName) ||
            !TryGetHttpsUri(release.AssetUrl, out var assetUri))
        {
            return null;
        }

        Directory.CreateDirectory(_updatesDirectory);
        var installerPath = Path.Combine(_updatesDirectory, fileName);

        if (string.IsNullOrEmpty(release.Sha256))
        {
            if (string.IsNullOrWhiteSpace(release.SumsUrl))
            {
                Debug.WriteLine("El release no ofrece digest ni SHA256SUMS.txt; no se instala.");
                return null;
            }

            var hash = await FetchSumsHashAsync(release.SumsUrl, fileName, cancellationToken)
                .ConfigureAwait(false);
            if (string.IsNullOrEmpty(hash))
            {
                Debug.WriteLine("No se encontró el SHA-256 del instalador en SHA256SUMS.txt.");
                return null;
            }

            release.Sha256 = hash;
            SaveCache(cache);
        }

        if (File.Exists(installerPath) &&
            await HashMatchesAsync(installerPath, release.Sha256, cancellationToken).ConfigureAwait(false))
        {
            return installerPath;
        }

        var partialPath = installerPath + ".part";
        try
        {
            await DownloadFileAsync(assetUri, partialPath, cancellationToken).ConfigureAwait(false);
            if (!await HashMatchesAsync(partialPath, release.Sha256, cancellationToken).ConfigureAwait(false))
            {
                Debug.WriteLine("El SHA-256 del instalador descargado no coincide; se descarta.");
                TryDelete(partialPath);
                return null;
            }

            File.Move(partialPath, installerPath, overwrite: true);
            return installerPath;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Debug.WriteLine($"No se pudo descargar la actualización: {ex}");
            TryDelete(partialPath);
            return null;
        }
        catch (OperationCanceledException)
        {
            TryDelete(partialPath);
            return null;
        }
    }

    private static bool TryGetHttpsUri(string? url, out Uri uri)
    {
        if (Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var parsed) &&
            parsed.Scheme == Uri.UriSchemeHttps)
        {
            uri = parsed;
            return true;
        }

        uri = null!;
        return false;
    }

    private async Task DownloadFileAsync(Uri uri, string destinationPath, CancellationToken cancellationToken)
    {
        using var response = await _http
            .GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        await using var source = await response.Content
            .ReadAsStreamAsync(cancellationToken)
            .ConfigureAwait(false);
        await using var destination = new FileStream(
            destinationPath,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            bufferSize: 81920,
            FileOptions.Asynchronous);
        await source.CopyToAsync(destination, cancellationToken).ConfigureAwait(false);
        await destination.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task<bool> HashMatchesAsync(
        string path,
        string expectedSha256,
        CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 81920,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        var actual = Convert.ToHexString(
            await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false));
        return string.Equals(actual, expectedSha256, StringComparison.OrdinalIgnoreCase);
    }

    private UpdateCache? LoadCache()
    {
        try
        {
            if (!File.Exists(_cachePath))
            {
                return null;
            }

            var json = File.ReadAllText(_cachePath);
            return JsonSerializer.Deserialize<UpdateCache>(json, CacheJsonOptions);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"No se pudo leer el caché de actualizaciones: {ex}");
            return null;
        }
    }

    private void SaveCache(UpdateCache cache)
    {
        try
        {
            Directory.CreateDirectory(_appDataDirectory);
            File.WriteAllText(_cachePath, JsonSerializer.Serialize(cache, CacheJsonOptions));
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"No se pudo guardar el caché de actualizaciones: {ex}");
        }
    }

    /// <summary>
    /// Lanza (sin bloquear el cierre) un helper oculto de PowerShell que espera a que
    /// este proceso termine, ejecuta el Setup en modo silencioso y luego se cierra solo.
    /// </summary>
    public bool TryStartInstaller(UpdateInfo update)
    {
        if (!_isEnabled || update is null || string.IsNullOrWhiteSpace(update.InstallerPath))
        {
            return false;
        }

        try
        {
            var installerPath = Path.GetFullPath(update.InstallerPath);
            if (!File.Exists(installerPath))
            {
                return false;
            }

            var updatesRoot = Path.GetFullPath(_updatesDirectory);
            if (!installerPath.StartsWith(
                    updatesRoot + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase))
            {
                Debug.WriteLine("El instalador no está dentro de la carpeta de actualizaciones.");
                return false;
            }

            Directory.CreateDirectory(_updatesDirectory);

            var safeVersion = SanitizeFileName(update.VersionLabel);
            var logPath = Path.Combine(_updatesDirectory, $"install-{safeVersion}.log");
            var scriptPath = Path.Combine(
                _updatesDirectory,
                $"install-update-{Environment.ProcessId}.ps1");
            var script = BuildInstallerScript(
                Environment.ProcessId,
                installerPath,
                logPath,
                InstallerWaitTimeout);

            // Windows PowerShell 5.1 necesita BOM para interpretar rutas Unicode.
            File.WriteAllText(scriptPath, script, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

            var powershellPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.System),
                "WindowsPowerShell",
                "v1.0",
                "powershell.exe");
            if (!File.Exists(powershellPath))
            {
                powershellPath = "powershell.exe";
            }

            var startInfo = new ProcessStartInfo
            {
                FileName = powershellPath,
                Arguments =
                    $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{scriptPath}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                WorkingDirectory = _updatesDirectory,
            };

            using var process = Process.Start(startInfo);
            if (process is null)
            {
                TryDelete(scriptPath);
                return false;
            }

            return true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"No se pudo lanzar el instalador de la actualización: {ex}");
            return false;
        }
    }

    private static string BuildInstallerScript(
        int processId,
        string installerPath,
        string logPath,
        TimeSpan waitTimeout)
    {
        var installer = EscapePowerShellLiteral(installerPath);
        var log = EscapePowerShellLiteral(logPath);
        var waitSeconds = (int)Math.Ceiling(waitTimeout.TotalSeconds);

        return $$"""
            $ErrorActionPreference = 'SilentlyContinue'
            $launcherPid = {{processId}}
            $installer = '{{installer}}'
            $log = '{{log}}'

            # Esperar a que el launcher termine, con un tope para no quedar colgado.
            $deadline = (Get-Date).AddSeconds({{waitSeconds}})
            while ((Get-Date) -lt $deadline) {
                if (-not (Get-Process -Id $launcherPid -ErrorAction SilentlyContinue)) { break }
                Start-Sleep -Milliseconds 400
            }
            Start-Sleep -Milliseconds 500

            if (Test-Path -LiteralPath $installer) {
                $arguments = '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /LOG="' + $log + '"'
                Start-Process -FilePath $installer -ArgumentList $arguments -Wait -WindowStyle Hidden
            }

            if ($MyInvocation.MyCommand.Path) {
                Remove-Item -LiteralPath $MyInvocation.MyCommand.Path -Force
            }
            """;
    }

    private static string EscapePowerShellLiteral(string value)
    {
        return value.Replace("'", "''", StringComparison.Ordinal);
    }

    private static string SanitizeFileName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "update";
        }

        var builder = new StringBuilder(value.Length);
        foreach (var c in value.Trim())
        {
            builder.Append(char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_' ? c : '_');
        }

        return builder.Length == 0 ? "update" : builder.ToString();
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"No se pudo borrar '{path}': {ex.Message}");
        }
    }

    private sealed class UpdateCache
    {
        public DateTimeOffset? LastCheckedUtc { get; set; }
        public CachedRelease? Release { get; set; }
    }

    private sealed class CachedRelease
    {
        public string Tag { get; set; } = string.Empty;
        public string VersionLabel { get; set; } = string.Empty;
        public string AssetName { get; set; } = string.Empty;
        public string AssetUrl { get; set; } = string.Empty;
        public string? Sha256 { get; set; }
        public string? SumsUrl { get; set; }
    }

    private sealed class ReleaseDto
    {
        [JsonPropertyName("tag_name")]
        public string? TagName { get; set; }

        [JsonPropertyName("draft")]
        public bool Draft { get; set; }

        [JsonPropertyName("prerelease")]
        public bool PreRelease { get; set; }

        [JsonPropertyName("assets")]
        public List<AssetDto>? Assets { get; set; }
    }

    private sealed class AssetDto
    {
        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("browser_download_url")]
        public string? BrowserDownloadUrl { get; set; }

        [JsonPropertyName("digest")]
        public string? Digest { get; set; }
    }
}

/// <summary>
/// Actualización lista para instalar: versión visible, tag y ruta del Setup verificado.
/// </summary>
public sealed record UpdateInfo(string VersionLabel, string Tag, string InstallerPath);

/// <summary>
/// Versión semántica simple: núcleo numérico (1 a 4 partes) y pre-release opcional.
/// Acepta tags como "v1.0.1Beta" o "1.0.2"; en la comparación una versión estable
/// es mayor que sus pre-releases y se ignoran los metadatos tras '+'.
/// </summary>
public readonly struct UpdateVersion : IComparable<UpdateVersion>, IEquatable<UpdateVersion>
{
    private static readonly Regex VersionPattern = new(
        @"^(?<core>\d+(?:\.\d+){0,3})(?<rest>.*)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public int Major { get; }
    public int Minor { get; }
    public int Patch { get; }
    public int Revision { get; }
    public string? PreRelease { get; }

    public UpdateVersion(int major, int minor, int patch, int revision = 0, string? preRelease = null)
    {
        Major = major;
        Minor = minor;
        Patch = patch;
        Revision = revision;
        PreRelease = string.IsNullOrWhiteSpace(preRelease) ? null : preRelease.Trim();
    }

    public static UpdateVersion Parse(string text)
    {
        return TryParse(text, out var version)
            ? version
            : throw new FormatException($"Versión inválida: '{text}'.");
    }

    public static bool TryParse(string? text, out UpdateVersion version)
    {
        version = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var value = text.Trim();
        if (value.Length > 1 &&
            (value[0] == 'v' || value[0] == 'V') &&
            char.IsAsciiDigit(value[1]))
        {
            value = value[1..];
        }

        var metadataIndex = value.IndexOf('+');
        if (metadataIndex >= 0)
        {
            value = value[..metadataIndex];
        }

        var match = VersionPattern.Match(value);
        if (!match.Success)
        {
            return false;
        }

        var parts = match.Groups["core"].Value.Split('.');
        var numbers = new int[4];
        for (var i = 0; i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[i]))
            {
                return false;
            }
        }

        var rest = match.Groups["rest"].Value.Trim();
        if (rest.StartsWith('-') || rest.StartsWith('_'))
        {
            rest = rest[1..].Trim();
        }

        if (rest.Length > 0)
        {
            if (!rest.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_'))
            {
                return false;
            }
        }
        else
        {
            rest = null;
        }

        version = new UpdateVersion(numbers[0], numbers[1], numbers[2], numbers[3], rest);
        return true;
    }

    public bool IsNewerThan(UpdateVersion other)
    {
        return CompareTo(other) > 0;
    }

    public int CompareTo(UpdateVersion other)
    {
        var result = Major.CompareTo(other.Major);
        if (result != 0)
        {
            return result;
        }

        result = Minor.CompareTo(other.Minor);
        if (result != 0)
        {
            return result;
        }

        result = Patch.CompareTo(other.Patch);
        if (result != 0)
        {
            return result;
        }

        result = Revision.CompareTo(other.Revision);
        if (result != 0)
        {
            return result;
        }

        var hasMine = !string.IsNullOrEmpty(PreRelease);
        var hasTheirs = !string.IsNullOrEmpty(other.PreRelease);
        if (!hasMine && !hasTheirs)
        {
            return 0;
        }

        // Una versión estable es mayor que cualquier pre-release de la misma base.
        if (!hasMine)
        {
            return 1;
        }

        if (!hasTheirs)
        {
            return -1;
        }

        var mine = TokenizePreRelease(PreRelease!);
        var theirs = TokenizePreRelease(other.PreRelease!);
        for (var i = 0; i < Math.Min(mine.Count, theirs.Count); i++)
        {
            result = mine[i].CompareTo(theirs[i]);
            if (result != 0)
            {
                return result;
            }
        }

        return mine.Count.CompareTo(theirs.Count);
    }

    public bool Equals(UpdateVersion other)
    {
        return CompareTo(other) == 0;
    }

    public override bool Equals(object? obj)
    {
        return obj is UpdateVersion other && Equals(other);
    }

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Major);
        hash.Add(Minor);
        hash.Add(Patch);
        hash.Add(Revision);
        if (!string.IsNullOrEmpty(PreRelease))
        {
            foreach (var token in TokenizePreRelease(PreRelease))
            {
                if (token.IsNumber)
                {
                    hash.Add(token.Number);
                }
                else
                {
                    hash.Add(token.Text.ToUpperInvariant(), StringComparer.Ordinal);
                }
            }
        }

        return hash.ToHashCode();
    }

    public override string ToString()
    {
        var core = Revision == 0
            ? $"{Major}.{Minor}.{Patch}"
            : $"{Major}.{Minor}.{Patch}.{Revision}";
        return string.IsNullOrEmpty(PreRelease) ? core : core + PreRelease;
    }

    private static List<VersionToken> TokenizePreRelease(string preRelease)
    {
        var tokens = new List<VersionToken>();
        var index = 0;
        while (index < preRelease.Length)
        {
            var current = preRelease[index];
            if (current is '.' or '-' or '_')
            {
                index++;
                continue;
            }

            if (char.IsAsciiDigit(current))
            {
                var start = index;
                while (index < preRelease.Length && char.IsAsciiDigit(preRelease[index]))
                {
                    index++;
                }

                var text = preRelease[start..index];
                if (!long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
                {
                    number = long.MaxValue;
                }

                tokens.Add(new VersionToken(true, number, text));
            }
            else if (char.IsAsciiLetter(current))
            {
                var start = index;
                while (index < preRelease.Length && char.IsAsciiLetter(preRelease[index]))
                {
                    index++;
                }

                var text = preRelease[start..index];
                tokens.Add(new VersionToken(false, 0, text));
            }
            else
            {
                index++;
            }
        }

        return tokens;
    }

    private readonly record struct VersionToken(bool IsNumber, long Number, string Text)
        : IComparable<VersionToken>
    {
        public int CompareTo(VersionToken other)
        {
            if (IsNumber && other.IsNumber)
            {
                return Number.CompareTo(other.Number);
            }

            if (IsNumber != other.IsNumber)
            {
                // Los identificadores numéricos tienen menor precedencia que los alfanuméricos.
                return IsNumber ? -1 : 1;
            }

            return string.Compare(Text, other.Text, StringComparison.OrdinalIgnoreCase);
        }
    }
}
