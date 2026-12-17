using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using TorettoLauncher.Models;

namespace TorettoLauncher.Services;

internal sealed class PlayitDaemonClient : IAsyncDisposable
{
    private const int IpcVersion = 3;

    private readonly string _binaryPath;
    private readonly string _secretPath;
    private readonly string _logPath;
    private readonly string _stderrLogPath;
    private readonly SemaphoreSlim _requestGate = new(1, 1);

    private Process? _process;
    private StreamWriter? _stdin;
    private StreamReader? _stdout;
    private Task? _stderrTask;
    private long _requestId;
    private bool _disposed;

    public PlayitDaemonClient(string binaryPath, string secretPath, string logPath, string stderrLogPath)
    {
        _binaryPath = binaryPath;
        _secretPath = secretPath;
        _logPath = logPath;
        _stderrLogPath = stderrLogPath;
    }

    public bool IsRunning =>
        _process is { HasExited: false };

    public Task StartAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();

        if (IsRunning)
        {
            return Task.CompletedTask;
        }

        if (!File.Exists(_binaryPath))
        {
            throw new FileNotFoundException(
                "No se encontró el ejecutable del agente de playit.gg.",
                _binaryPath);
        }

        if (!File.Exists(_secretPath))
        {
            throw new FileNotFoundException(
                "No se encontró la clave del agente de playit.gg.",
                _secretPath);
        }

        StopProcess();

        var logDirectory = Path.GetDirectoryName(_logPath);
        if (!string.IsNullOrWhiteSpace(logDirectory))
        {
            Directory.CreateDirectory(logDirectory);
        }

        var stderrDirectory = Path.GetDirectoryName(_stderrLogPath);
        if (!string.IsNullOrWhiteSpace(stderrDirectory))
        {
            Directory.CreateDirectory(stderrDirectory);
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = _binaryPath,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = new UTF8Encoding(false),
            StandardErrorEncoding = new UTF8Encoding(false),
            WorkingDirectory = Path.GetDirectoryName(_secretPath) ?? Environment.CurrentDirectory,
        };
        startInfo.ArgumentList.Add("--ipc");
        startInfo.ArgumentList.Add("stdio");
        startInfo.ArgumentList.Add("--secret-path");
        startInfo.ArgumentList.Add(_secretPath);
        startInfo.ArgumentList.Add("--log-path");
        startInfo.ArgumentList.Add(_logPath);

        var process = new Process { StartInfo = startInfo };
        try
        {
            if (!process.Start())
            {
                throw new InvalidOperationException("No se pudo iniciar el agente de playit.gg.");
            }
        }
        catch
        {
            process.Dispose();
            throw;
        }

        _process = process;
        _stdin = process.StandardInput;
        _stdin.AutoFlush = true;
        _stdin.NewLine = "\n";
        _stdout = process.StandardOutput;
        _stderrTask = DrainStandardErrorAsync(process);

        return Task.CompletedTask;
    }

    public async Task<PlayitAgentSnapshot> GetStateAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (!IsRunning || _stdin is null || _stdout is null)
        {
            throw new InvalidOperationException("El agente de playit.gg no está en ejecución.");
        }

        await _requestGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var requestId = ++_requestId;
            var request = JsonSerializer.Serialize(new
            {
                ipc_version = IpcVersion,
                request_id = requestId,
                request = new
                {
                    type = "get_state",
                },
            });

            await _stdin.WriteLineAsync(request.AsMemory(), cancellationToken).ConfigureAwait(false);

            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var line = await _stdout.ReadLineAsync(cancellationToken).ConfigureAwait(false);
                if (line is null)
                {
                    throw new InvalidOperationException(
                        "El agente de playit.gg se desconectó antes de responder.");
                }

                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                JsonDocument document;
                try
                {
                    document = JsonDocument.Parse(line);
                }
                catch (JsonException)
                {
                    // Logs or diagnostics accidentally emitted over stdout are not protocol messages.
                    continue;
                }

                using (document)
                {
                    var root = document.RootElement;
                    if (!root.TryGetProperty("message_kind", out var messageKind) ||
                        messageKind.ValueKind != JsonValueKind.String ||
                        messageKind.GetString() != "response")
                    {
                        continue;
                    }

                    if (!root.TryGetProperty("data", out var data) ||
                        !data.TryGetProperty("request_id", out var responseId) ||
                        !responseId.TryGetInt64(out var parsedId) ||
                        parsedId != requestId)
                    {
                        continue;
                    }

                    if (!data.TryGetProperty("response", out var response))
                    {
                        throw new InvalidOperationException("playit.gg devolvió una respuesta IPC vacía.");
                    }

                    return ParseResponse(response);
                }
            }
        }
        finally
        {
            _requestGate.Release();
        }
    }

    public void StopForShutdown()
    {
        _disposed = true;
        StopProcess();
    }

    public async ValueTask DisposeAsync()
    {
        _disposed = true;
        StopProcess();

        var stderrTask = _stderrTask;
        if (stderrTask is not null)
        {
            await Task.WhenAny(stderrTask, Task.Delay(500)).ConfigureAwait(false);
        }

        _requestGate.Dispose();
    }

    private static PlayitAgentSnapshot ParseResponse(JsonElement response)
    {
        if (!response.TryGetProperty("type", out var typeElement) ||
            typeElement.ValueKind != JsonValueKind.String)
        {
            throw new InvalidOperationException("playit.gg devolvió una respuesta IPC inválida.");
        }

        var responseType = typeElement.GetString();
        if (responseType == "error")
        {
            throw new InvalidOperationException(
                "El agente de playit.gg devolvió un error: " + ReadError(response));
        }

        if (responseType != "state")
        {
            throw new InvalidOperationException(
                "El agente de playit.gg devolvió una respuesta IPC inesperada: " + responseType);
        }

        if (!response.TryGetProperty("data", out var lifecycle) ||
            !lifecycle.TryGetProperty("state", out var stateElement) ||
            stateElement.ValueKind != JsonValueKind.String)
        {
            throw new InvalidOperationException("El agente de playit.gg no informó su estado.");
        }

        var stateText = stateElement.GetString() ?? string.Empty;
        switch (stateText)
        {
            case "waiting_for_secret":
                return new PlayitAgentSnapshot(PlayitAgentLifecycleState.WaitingForSecret, []);

            case "has_invalid_secret":
                return new PlayitAgentSnapshot(
                    PlayitAgentLifecycleState.InvalidSecret,
                    [],
                    ReadLifecycleMessage(lifecycle));

            case "disabled_over_limit":
                return new PlayitAgentSnapshot(
                    PlayitAgentLifecycleState.DisabledOverLimit,
                    [],
                    ReadLifecycleMessage(lifecycle));

            case "starting":
                return new PlayitAgentSnapshot(PlayitAgentLifecycleState.Starting, []);

            case "stopping":
                return new PlayitAgentSnapshot(PlayitAgentLifecycleState.Stopping, []);

            case "error":
                return new PlayitAgentSnapshot(
                    PlayitAgentLifecycleState.Error,
                    [],
                    ReadLifecycleMessage(lifecycle));

            case "running":
                return ParseRunningState(lifecycle);

            default:
                return new PlayitAgentSnapshot(
                    PlayitAgentLifecycleState.Unknown,
                    [],
                    "Estado desconocido del agente: " + stateText);
        }
    }

    private static PlayitAgentSnapshot ParseRunningState(JsonElement lifecycle)
    {
        if (!lifecycle.TryGetProperty("data", out var agentState) ||
            agentState.ValueKind != JsonValueKind.Object)
        {
            return new PlayitAgentSnapshot(PlayitAgentLifecycleState.Running, []);
        }

        var tunnels = new List<PlayitTunnelInfo>();
        if (agentState.TryGetProperty("tunnels", out var tunnelsElement) &&
            tunnelsElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var tunnel in tunnelsElement.EnumerateArray())
            {
                if (tunnel.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                tunnels.Add(new PlayitTunnelInfo(
                    ReadString(tunnel, "id"),
                    ReadString(tunnel, "display_address"),
                    ReadString(tunnel, "destination"),
                    ReadBool(tunnel, "is_disabled"),
                    ReadOptionalString(tunnel, "disabled_reason")));
            }
        }

        return new PlayitAgentSnapshot(
            PlayitAgentLifecycleState.Running,
            tunnels,
            AccountStatus: ReadOptionalString(agentState, "account_status"),
            LoginUrl: ReadOptionalString(agentState, "login_link"));
    }

    private static string? ReadLifecycleMessage(JsonElement lifecycle)
    {
        if (!lifecycle.TryGetProperty("data", out var data) ||
            data.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        return ReadOptionalString(data, "message");
    }

    private static string ReadError(JsonElement response)
    {
        if (response.TryGetProperty("data", out var data) &&
            data.ValueKind == JsonValueKind.Object)
        {
            return ReadOptionalString(data, "message") ?? "error desconocido";
        }

        return "error desconocido";
    }

    private static string ReadString(JsonElement element, string property) =>
        ReadOptionalString(element, property) ?? string.Empty;

    private static string? ReadOptionalString(JsonElement element, string property)
    {
        if (!element.TryGetProperty(property, out var value) ||
            value.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        return value.GetString();
    }

    private static bool ReadBool(JsonElement element, string property)
    {
        return element.TryGetProperty(property, out var value) &&
               value.ValueKind == JsonValueKind.True;
    }

    private Task DrainStandardErrorAsync(Process process)
    {
        return Task.Run(async () =>
        {
            try
            {
                await using var writer = new StreamWriter(
                    _stderrLogPath,
                    append: true,
                    new UTF8Encoding(false))
                {
                    AutoFlush = true,
                };

                while (true)
                {
                    var line = await process.StandardError.ReadLineAsync().ConfigureAwait(false);
                    if (line is null)
                    {
                        break;
                    }

                    await writer.WriteLineAsync(line).ConfigureAwait(false);
                }
            }
            catch
            {
                // Stderr is diagnostic only; a logging failure must not break the tunnel.
            }
        });
    }

    private void StopProcess()
    {
        var stdin = _stdin;
        _stdin = null;
        if (stdin is not null)
        {
            try
            {
                stdin.Close();
            }
            catch
            {
                // The daemon may already have closed its input.
            }
        }

        var process = _process;
        _process = null;
        _stdout = null;
        if (process is null)
        {
            return;
        }

        try
        {
            if (!process.HasExited && !process.WaitForExit(2000))
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit(1000);
            }
        }
        catch
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch
            {
                // There is nothing else we can do while the app is shutting down.
            }
        }
        finally
        {
            process.Dispose();
        }
    }
}
