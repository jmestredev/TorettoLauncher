using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using TorettoLauncher.Models;

namespace TorettoLauncher.Services;

public sealed class PlayitTunnelService : IAsyncDisposable
{
    private const string AgentVersion = "2.1.1";
    private const string AgentDownloadUrl =
        "https://github.com/playit-cloud/playit-agent/releases/download/v2.1.1/playitd-windows-x86_64-signed.exe";
    private const string AgentSha256 =
        "7b39d362b045b929e93c52a389172bfc0f323c4e0578255854391a9478d0b636";
    private const string ClaimClientVersion = "TorettoLauncher 1.0.2Beta";
    private const string TunnelNamePrefix = "TorettoLauncher - ";

    private readonly string _playitDirectory;
    private readonly string _secretPath;
    private readonly string _logPath;
    private readonly string _stderrLogPath;
    private readonly string _binaryPath;
    private readonly PlayitApiClient _api = new();
    private readonly HttpClient _downloadHttp;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private PlayitDaemonClient? _daemon;
    private bool _disposed;

    public PlayitTunnelService(string dataDirectory)
    {
        _playitDirectory = Path.Combine(dataDirectory, "playit");
        _secretPath = Path.Combine(_playitDirectory, "playit.toml");
        _logPath = Path.Combine(_playitDirectory, "playitd.log");
        _stderrLogPath = Path.Combine(_playitDirectory, "playitd-stderr.log");

        var localData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(localData))
        {
            localData = dataDirectory;
        }

        _binaryPath = Path.Combine(localData, "TorettoLauncher", "playit", "playitd.exe");

        _downloadHttp = new HttpClient
        {
            Timeout = TimeSpan.FromMinutes(5),
        };
        _downloadHttp.DefaultRequestHeaders.UserAgent.ParseAdd(
            "TorettoLauncher/1.0.2Beta (tunnel agent download)");
    }

    public bool HasSecret => !string.IsNullOrWhiteSpace(ReadSecret());

    public async Task<PlayitActivationResult> ActivateAsync(
        IReadOnlyList<PlayitTunnelRequest> servers,
        IProgress<PlayitProgressUpdate>? progress,
        CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            if (!HasSecret)
            {
                await ClaimAsync(progress, cancellationToken).ConfigureAwait(false);
            }

            var secret = ReadSecret();
            if (string.IsNullOrWhiteSpace(secret))
            {
                throw new InvalidOperationException(
                    "No se pudo obtener la clave del agente de playit.gg. Probá vincular la cuenta otra vez.");
            }

            // playit.gg only lets an agent create tunnels after that agent is online.
            await EnsureAgentBinaryAsync(progress, cancellationToken).ConfigureAwait(false);
            await EnsureDaemonAsync(cancellationToken).ConfigureAwait(false);
            await WaitForRunningAsync(progress, cancellationToken).ConfigureAwait(false);

            var agentData = await _api.GetAgentDataAsync(secret, cancellationToken).ConfigureAwait(false);
            if (!string.Equals(agentData.AgentType, "self-managed", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    "El agente vinculado no es autogestionado y no se pueden crear túneles automáticamente desde el launcher.");
            }

            var warnings = new List<string>();
            var created = 0;
            var existingPorts = agentData.Tunnels
                .Where(tunnel => tunnel.LocalPort > 0)
                .Where(tunnel => string.IsNullOrWhiteSpace(tunnel.Proto) ||
                                 string.Equals(tunnel.Proto, "tcp", StringComparison.OrdinalIgnoreCase) ||
                                 string.Equals(tunnel.Proto, "both", StringComparison.OrdinalIgnoreCase))
                .Select(tunnel => tunnel.LocalPort)
                .ToHashSet();

            foreach (var server in servers)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (server.Port is < 1 or > 65535 || existingPorts.Contains(server.Port))
                {
                    continue;
                }

                progress?.Report(new PlayitProgressUpdate(
                    $"Creando túnel para {server.Name} (puerto {server.Port})..."));

                try
                {
                    await _api.CreateMinecraftTunnelAsync(
                        secret,
                        agentData.AgentId,
                        BuildTunnelName(server),
                        server.Port,
                        cancellationToken).ConfigureAwait(false);
                    created++;
                    existingPorts.Add(server.Port);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    warnings.Add(
                        $"No se pudo crear el túnel de {server.Name}: {ex.GetBaseException().Message}");
                }
            }

            var expectedPorts = servers
                .Select(server => server.Port)
                .Where(port => existingPorts.Contains(port))
                .Distinct()
                .ToList();
            var snapshot = await WaitForTunnelsAsync(expectedPorts, progress, cancellationToken).ConfigureAwait(false);

            agentData = await _api.GetAgentDataAsync(secret, cancellationToken).ConfigureAwait(false);
            snapshot = EnrichWithPublicPorts(snapshot, agentData);

            return new PlayitActivationResult(snapshot, created, warnings);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<PlayitActivationResult> RefreshAsync(
        IProgress<PlayitProgressUpdate>? progress,
        CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (!HasSecret)
        {
            return new PlayitActivationResult(
                PlayitAgentSnapshot.Unavailable("Todavía no vinculaste una cuenta de playit.gg."),
                0,
                []);
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var secret = ReadSecret();
            if (string.IsNullOrWhiteSpace(secret))
            {
                return new PlayitActivationResult(
                    PlayitAgentSnapshot.Unavailable("Todavía no vinculaste una cuenta de playit.gg."),
                    0,
                    []);
            }

            await EnsureAgentBinaryAsync(progress, cancellationToken).ConfigureAwait(false);
            await EnsureDaemonAsync(cancellationToken).ConfigureAwait(false);
            var snapshot = await WaitForRunningAsync(progress, cancellationToken).ConfigureAwait(false);
            var agentData = await _api.GetAgentDataAsync(secret, cancellationToken).ConfigureAwait(false);
            snapshot = EnrichWithPublicPorts(snapshot, agentData);
            return new PlayitActivationResult(snapshot, 0, []);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void StopForShutdown()
    {
        _disposed = true;
        _daemon?.StopForShutdown();
        _daemon = null;
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_daemon is not null)
        {
            await _daemon.DisposeAsync().ConfigureAwait(false);
            _daemon = null;
        }

        _api.Dispose();
        _downloadHttp.Dispose();
        _gate.Dispose();
    }

    private async Task ClaimAsync(
        IProgress<PlayitProgressUpdate>? progress,
        CancellationToken cancellationToken)
    {
        var code = Convert.ToHexString(RandomNumberGenerator.GetBytes(5)).ToLowerInvariant();
        var claimUrl = $"https://playit.gg/claim/{code}";
        progress?.Report(new PlayitProgressUpdate(
            "Abrí el enlace de playit.gg e iniciá sesión con tu cuenta. Si creás una cuenta nueva, verificá el email.",
            claimUrl));

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var check = await _api.CheckClaimAsync(
                code,
                ClaimClientVersion,
                cancellationToken).ConfigureAwait(false);

            switch (check)
            {
                case PlayitClaimCheck.WaitingForUserVisit:
                    progress?.Report(new PlayitProgressUpdate(
                        "Esperando que abras el enlace de playit.gg...",
                        claimUrl));
                    break;

                case PlayitClaimCheck.WaitingForUser:
                    progress?.Report(new PlayitProgressUpdate(
                        "Aprobá TorettoLauncher en el navegador para terminar el vínculo.",
                        claimUrl));
                    break;

                case PlayitClaimCheck.UserAccepted:
                    progress?.Report(new PlayitProgressUpdate(
                        "Autorización recibida. Obteniendo la clave del agente...",
                        claimUrl));
                    goto approved;

                case PlayitClaimCheck.UserRejected:
                    throw new InvalidOperationException(
                        "El vínculo con playit.gg fue rechazado en el navegador.");

                default:
                    throw new InvalidOperationException(
                        "playit.gg devolvió un estado de vínculo desconocido.");
            }

            await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken).ConfigureAwait(false);
        }

    approved:
        string? secret = null;
        Exception? lastError = null;
        for (var attempt = 0; attempt < 15; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                secret = await _api.ExchangeClaimAsync(code, cancellationToken).ConfigureAwait(false);
                lastError = null;
                break;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                lastError = ex;
                await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken).ConfigureAwait(false);
            }
        }

        if (string.IsNullOrWhiteSpace(secret))
        {
            throw new InvalidOperationException(
                "playit.gg aprobó el vínculo pero no entregó la clave del agente.",
                lastError);
        }

        WriteSecret(secret);
        progress?.Report(new PlayitProgressUpdate("Cuenta de playit.gg vinculada."));
    }

    private async Task EnsureAgentBinaryAsync(
        IProgress<PlayitProgressUpdate>? progress,
        CancellationToken cancellationToken)
    {
        if (File.Exists(_binaryPath) && await IsExpectedBinaryAsync(_binaryPath, cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        progress?.Report(new PlayitProgressUpdate(
            $"Descargando el agente oficial de playit.gg (v{AgentVersion}, 8 MB)..."));

        var directory = Path.GetDirectoryName(_binaryPath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var temporaryPath = _binaryPath + ".download";
        try
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }

            using var response = await _downloadHttp.GetAsync(
                AgentDownloadUrl,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();

            await using (var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
            await using (var destination = new FileStream(
                             temporaryPath,
                             FileMode.Create,
                             FileAccess.Write,
                             FileShare.None,
                             81920,
                             FileOptions.Asynchronous))
            {
                await source.CopyToAsync(destination, cancellationToken).ConfigureAwait(false);
            }

            if (!await IsExpectedBinaryAsync(temporaryPath, cancellationToken).ConfigureAwait(false))
            {
                throw new InvalidOperationException(
                    "El agente descargado de playit.gg no coincide con la firma esperada. Se canceló la instalación.");
            }

            File.Move(temporaryPath, _binaryPath, overwrite: true);
            progress?.Report(new PlayitProgressUpdate("Agente oficial de playit.gg listo."));
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException(
                "No se pudo descargar el agente oficial de playit.gg. Revisá tu conexión e intentá de nuevo.",
                ex);
        }
        finally
        {
            try
            {
                if (File.Exists(temporaryPath))
                {
                    File.Delete(temporaryPath);
                }
            }
            catch
            {
                // A leftover temporary download must not hide the real error.
            }
        }
    }

    private async Task EnsureDaemonAsync(CancellationToken cancellationToken)
    {
        if (_daemon is { IsRunning: true })
        {
            return;
        }

        if (_daemon is not null)
        {
            await _daemon.DisposeAsync().ConfigureAwait(false);
            _daemon = null;
        }

        var daemon = new PlayitDaemonClient(_binaryPath, _secretPath, _logPath, _stderrLogPath);
        try
        {
            await daemon.StartAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await daemon.DisposeAsync().ConfigureAwait(false);
            throw;
        }

        _daemon = daemon;
    }

    private async Task<PlayitAgentSnapshot> WaitForRunningAsync(
        IProgress<PlayitProgressUpdate>? progress,
        CancellationToken cancellationToken)
    {
        if (_daemon is null)
        {
            throw new InvalidOperationException("El agente de playit.gg no está iniciado.");
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));

        var lastReported = PlayitAgentLifecycleState.Unknown;
        while (true)
        {
            PlayitAgentSnapshot snapshot;
            try
            {
                snapshot = await _daemon.GetStateAsync(timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new TimeoutException(
                    "El agente de playit.gg tardó demasiado en conectarse. Revisá tu conexión y reintentá.");
            }

            switch (snapshot.State)
            {
                case PlayitAgentLifecycleState.Running:
                    progress?.Report(new PlayitProgressUpdate("Agente de playit.gg conectado."));
                    return snapshot;

                case PlayitAgentLifecycleState.InvalidSecret:
                    throw new InvalidOperationException(
                        "playit.gg rechazó la clave del agente. Volvé a vincular la cuenta.");

                case PlayitAgentLifecycleState.DisabledOverLimit:
                    throw new InvalidOperationException(
                        "El agente de playit.gg está deshabilitado porque se superó el límite de la cuenta.");

                case PlayitAgentLifecycleState.Error:
                    throw new InvalidOperationException(
                        "El agente de playit.gg informó un error" +
                        (string.IsNullOrWhiteSpace(snapshot.Message) ? "." : $": {snapshot.Message}"));

                case PlayitAgentLifecycleState.WaitingForSecret:
                    if (lastReported != snapshot.State)
                    {
                        progress?.Report(new PlayitProgressUpdate("Iniciando el agente de playit.gg..."));
                    }
                    break;

                case PlayitAgentLifecycleState.Starting:
                case PlayitAgentLifecycleState.Stopping:
                case PlayitAgentLifecycleState.Unknown:
                    if (lastReported != snapshot.State)
                    {
                        progress?.Report(new PlayitProgressUpdate("Conectando el agente con playit.gg..."));
                    }
                    break;
            }

            lastReported = snapshot.State;
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(1), timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new TimeoutException(
                    "El agente de playit.gg tardó demasiado en conectarse. Revisá tu conexión y reintentá.");
            }
        }
    }

    private async Task<PlayitAgentSnapshot> WaitForTunnelsAsync(
        IReadOnlyCollection<int> expectedPorts,
        IProgress<PlayitProgressUpdate>? progress,
        CancellationToken cancellationToken)
    {
        if (_daemon is null)
        {
            throw new InvalidOperationException("El agente de playit.gg no está iniciado.");
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));

        PlayitAgentSnapshot? lastSnapshot = null;
        var reported = false;
        while (true)
        {
            PlayitAgentSnapshot snapshot;
            try
            {
                snapshot = await _daemon.GetStateAsync(timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                if (lastSnapshot is not null)
                {
                    return lastSnapshot;
                }

                throw new TimeoutException(
                    "playit.gg tardó demasiado en publicar los túneles. Revisá tu conexión y reintentá.");
            }

            if (!snapshot.IsRunning)
            {
                throw new InvalidOperationException(
                    "El agente de playit.gg se desconectó mientras se publicaban los túneles.");
            }

            lastSnapshot = snapshot;
            if (expectedPorts.Count == 0 ||
                expectedPorts.All(port => snapshot.Tunnels.Any(tunnel => tunnel.MatchesPort(port))))
            {
                return snapshot;
            }

            if (!reported)
            {
                reported = true;
                progress?.Report(new PlayitProgressUpdate(
                    "playit.gg está publicando las direcciones públicas. Puede tardar unos minutos..."));
            }

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(1), timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return lastSnapshot;
            }
        }
    }

    private static PlayitAgentSnapshot EnrichWithPublicPorts(
        PlayitAgentSnapshot snapshot,
        PlayitAgentData agentData)
    {
        if (snapshot.Tunnels.Count == 0 || agentData.Tunnels.Count == 0)
        {
            return snapshot;
        }

        var enriched = snapshot.Tunnels
            .Select(tunnel =>
            {
                var remote = agentData.Tunnels.FirstOrDefault(item =>
                                 !string.IsNullOrWhiteSpace(item.Id) &&
                                 string.Equals(item.Id, tunnel.Id, StringComparison.OrdinalIgnoreCase))
                             ?? agentData.Tunnels.FirstOrDefault(item =>
                                 DestinationPort(tunnel.Destination) == item.LocalPort);

                return remote is { PublicPort: > 0 }
                    ? tunnel with { PublicPort = remote.PublicPort }
                    : tunnel;
            })
            .ToList();

        return snapshot with { Tunnels = enriched };
    }

    private static int DestinationPort(string destination)
    {
        var separator = destination.LastIndexOf(':');
        return separator >= 0 &&
               separator < destination.Length - 1 &&
               int.TryParse(destination[(separator + 1)..], out var port)
            ? port
            : 0;
    }

    private string? ReadSecret()
    {
        try
        {
            if (!File.Exists(_secretPath))
            {
                return null;
            }

            foreach (var line in File.ReadLines(_secretPath))
            {
                var trimmed = line.Trim();
                if (!trimmed.StartsWith("secret_key", StringComparison.Ordinal))
                {
                    continue;
                }

                var separator = trimmed.IndexOf('=');
                if (separator < 0)
                {
                    continue;
                }

                var value = trimmed[(separator + 1)..].Trim();
                if (value.Length >= 2 && value[0] == '"' && value[^1] == '"')
                {
                    value = value[1..^1]
                        .Replace("\\\"", "\"", StringComparison.Ordinal)
                        .Replace("\\\\", "\\", StringComparison.Ordinal);
                }

                if (!string.IsNullOrWhiteSpace(value))
                {
                    return value;
                }
            }
        }
        catch
        {
            // If the secret file is unreadable, treat it as not linked and allow linking again.
        }

        return null;
    }

    private void WriteSecret(string secret)
    {
        Directory.CreateDirectory(_playitDirectory);
        var escaped = secret
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal);
        var content = $"secret_key = \"{escaped}\"{Environment.NewLine}";
        var temporaryPath = _secretPath + ".tmp";
        File.WriteAllText(temporaryPath, content, new UTF8Encoding(false));
        File.Move(temporaryPath, _secretPath, overwrite: true);
    }

    private static async Task<bool> IsExpectedBinaryAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            81920,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        var hash = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
        return string.Equals(
            Convert.ToHexString(hash),
            AgentSha256,
            StringComparison.OrdinalIgnoreCase);
    }

    private static string BuildTunnelName(PlayitTunnelRequest request)
    {
        var ascii = new StringBuilder();
        foreach (var character in request.Name)
        {
            if (character is >= ' ' and <= '~')
            {
                ascii.Append(character);
            }
        }

        var name = ascii.ToString().Trim();
        if (name.Length > 38)
        {
            name = name[..38].Trim();
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            name = "Server " + request.Port;
        }

        return TunnelNamePrefix + name + " - " + request.Port;
    }
}
