using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TorettoLauncher.Models;
using TorettoLauncher.Services;

namespace TorettoLauncher.ViewModels;

public partial class ServerItemViewModel : ViewModelBase
{
    private readonly ServerManagerService _servers;
    private Process? _process;
    private ServerGatewayService? _gateway;
    private bool _tunnelDisabled;
    private string? _tunnelDisabledReason;

    public ServerInstance Instance { get; }

    [ObservableProperty]
    public partial bool IsRunning { get; set; }

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial string StatusText { get; set; } = "Detenido";

    [ObservableProperty]
    public partial string ConsoleText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CommandText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    [ObservableProperty]
    public partial bool IsInviteCopied { get; set; }

    [ObservableProperty]
    public partial string? TunnelAddress { get; set; }

    [ObservableProperty]
    public partial bool IsTunnelCopied { get; set; }

    public string Name => Instance.Name;
    public string MinecraftVersion => Instance.MinecraftVersion;
    public string KindLabel => Instance.KindLabel;
    public string Summary => Instance.Summary;
    public string PortLabel => Instance.Port.ToString();
    public string RamLabel => $"{Instance.RamMb} MB";
    public string MaxPlayersLabel => $"{Instance.MaxPlayers} jugadores";
    public string Motd => Instance.Motd;
    public bool CanStart => !IsRunning && !IsBusy;
    public bool CanStop => IsRunning && !IsBusy;
    public bool CanSend => IsRunning && !IsBusy;
    public bool CanEdit => !IsRunning && !IsBusy;
    public bool SupportsModpackImport => Instance.Kind is ServerKind.Fabric or ServerKind.Forge or ServerKind.NeoForge;
    public bool CanImportModpack => SupportsModpackImport && !IsRunning && !IsBusy;
    public bool HasErrorMessage => !string.IsNullOrWhiteSpace(ErrorMessage);
    public bool HasContentFolder => Instance.Kind != ServerKind.Vanilla;
    public bool SupportsContentSync => ServerManagerService.SupportsAutomaticSync(Instance.Kind);
    public string ContentFolderLabel => Instance.Kind == ServerKind.Paper ? "Abrir plugins" : "Abrir mods";
    public string InviteAddress => ServerGatewayService.GetLocalAddress(Instance.Port) ?? $"127.0.0.1:{Instance.Port}";
    public string InviteHint => IsRunning
        ? "Compartila con amigos en la misma red."
        : "Iniciá el servidor para que se conecten.";
    public string CopyInviteLabel => IsInviteCopied ? "Copiado" : "Copiar";
    public bool HasTunnelAddress => !string.IsNullOrWhiteSpace(TunnelAddress);
    public bool HasNoTunnelAddress => !HasTunnelAddress;
    public string CopyTunnelLabel => IsTunnelCopied ? "Invitación copiada" : "Copiar invitación";
    public string TunnelHint
    {
        get
        {
            if (_tunnelDisabled)
            {
                return "Túnel deshabilitado en playit.gg" +
                       (string.IsNullOrWhiteSpace(_tunnelDisabledReason)
                           ? "."
                           : $": {_tunnelDisabledReason}");
            }

            if (string.IsNullOrWhiteSpace(TunnelAddress))
            {
                return "Sin dirección pública. Activá los túneles de playit.gg desde la tarjeta inferior.";
            }

            return IsRunning
                ? "Listo: compartí esta dirección con amigos fuera de tu red."
                : "Túnel configurado. Iniciá el servidor para que entren.";
        }
    }

    public ServerItemViewModel(ServerInstance instance, ServerManagerService servers)
    {
        Instance = instance;
        _servers = servers;
    }

    partial void OnIsRunningChanged(bool value)
    {
        OnPropertyChanged(nameof(CanStart));
        OnPropertyChanged(nameof(CanStop));
        OnPropertyChanged(nameof(CanSend));
        OnPropertyChanged(nameof(CanEdit));
        OnPropertyChanged(nameof(CanImportModpack));
        OnPropertyChanged(nameof(InviteHint));
        OnPropertyChanged(nameof(TunnelHint));
    }

    partial void OnIsInviteCopiedChanged(bool value)
    {
        OnPropertyChanged(nameof(CopyInviteLabel));
    }

    partial void OnIsTunnelCopiedChanged(bool value)
    {
        OnPropertyChanged(nameof(CopyTunnelLabel));
    }

    partial void OnTunnelAddressChanged(string? value)
    {
        OnPropertyChanged(nameof(HasTunnelAddress));
        OnPropertyChanged(nameof(HasNoTunnelAddress));
        OnPropertyChanged(nameof(TunnelHint));
    }

    partial void OnIsBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(CanStart));
        OnPropertyChanged(nameof(CanStop));
        OnPropertyChanged(nameof(CanSend));
        OnPropertyChanged(nameof(CanEdit));
        OnPropertyChanged(nameof(CanImportModpack));
    }

    partial void OnErrorMessageChanged(string? value)
    {
        OnPropertyChanged(nameof(HasErrorMessage));
    }

    public void StopForShutdown()
    {
        var process = _process;
        if (process is not null)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.StandardInput.WriteLine("stop");
                    process.StandardInput.Flush();
                    if (!process.WaitForExit(5000))
                    {
                        process.Kill(entireProcessTree: true);
                        process.WaitForExit(2000);
                    }
                }
            }
            catch
            {
                // The app is closing; a dead server must not block shutdown.
            }
        }

        _gateway?.Stop();
        _gateway = null;
        if (SupportsContentSync)
        {
            _servers.RestorePublicServerProperties(Instance);
        }
    }

    public void RefreshFromInstance()
    {
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(MinecraftVersion));
        OnPropertyChanged(nameof(KindLabel));
        OnPropertyChanged(nameof(Summary));
        OnPropertyChanged(nameof(PortLabel));
        OnPropertyChanged(nameof(RamLabel));
        OnPropertyChanged(nameof(MaxPlayersLabel));
        OnPropertyChanged(nameof(Motd));
        OnPropertyChanged(nameof(HasContentFolder));
        OnPropertyChanged(nameof(SupportsContentSync));
        OnPropertyChanged(nameof(ContentFolderLabel));
        OnPropertyChanged(nameof(InviteAddress));
        OnPropertyChanged(nameof(InviteHint));
        OnPropertyChanged(nameof(TunnelHint));
    }

    public void UpdateTunnel(PlayitTunnelInfo? tunnel)
    {
        _tunnelDisabled = tunnel?.IsDisabled ?? false;
        _tunnelDisabledReason = tunnel?.DisabledReason;
        TunnelAddress = string.IsNullOrWhiteSpace(tunnel?.JoinAddress)
            ? null
            : tunnel.JoinAddress;
        OnPropertyChanged(nameof(TunnelHint));
    }

    public string BuildInvitationText()
    {
        var address = string.IsNullOrWhiteSpace(TunnelAddress) ? InviteAddress : TunnelAddress;
        return "¡Te invito a mi servidor de Minecraft!" + Environment.NewLine +
               "Abrí TorettoLauncher, entrá a Jugar → Unirse por IP y pegá:" + Environment.NewLine +
               address;
    }

    [RelayCommand]
    private async Task StartAsync()
    {
        if (IsRunning || IsBusy)
        {
            return;
        }

        IsBusy = true;
        ErrorMessage = null;
        StatusText = "Iniciando...";
        ConsoleText = string.Empty;

        try
        {
            int? internalPort = null;
            string? authlibServerApiUrl = null;
            string? gatewayLoaderVersion = null;
            if (SupportsContentSync)
            {
                if (Instance.Kind == ServerKind.Fabric)
                {
                    gatewayLoaderVersion = await _servers.EnsureFabricLoaderVersionAsync(Instance);
                }
                else
                {
                    gatewayLoaderVersion = Instance.LoaderVersion;
                }

                if (string.IsNullOrWhiteSpace(gatewayLoaderVersion))
                {
                    throw new InvalidOperationException(
                        $"No se pudo determinar la versión de {Instance.KindLabel} del servidor.");
                }

                internalPort = ServerGatewayService.FindFreeLoopbackPort();
                var localAddress = ServerGatewayService.GetLocalAddress(Instance.Port) ??
                                   $"127.0.0.1:{Instance.Port}";
                authlibServerApiUrl = $"http://{localAddress}/toretto/yggdrasil";
            }

            var process = await _servers.CreateServerProcessAsync(
                Instance,
                CancellationToken.None,
                internalPort,
                authlibServerApiUrl);
            _process = process;

            if (SupportsContentSync)
            {
                var gateway = new ServerGatewayService(
                    Instance,
                    _servers.GetServerDirectory(Instance),
                    gatewayLoaderVersion!);
                try
                {
                    await gateway.StartAsync(Instance.Port, internalPort!.Value, CancellationToken.None);
                }
                catch
                {
                    await gateway.DisposeAsync();
                    await CleanupGatewayAsync(restoreProperties: true);
                    throw;
                }

                _gateway = gateway;
            }

            process.OutputDataReceived += OnProcessOutput;
            process.ErrorDataReceived += OnProcessOutput;
            process.Exited += OnProcessExited;
            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            IsRunning = true;
            AppendConsoleLine("Servidor iniciado. Esperando salida...");
            if (_gateway is not null)
            {
                AppendConsoleLine("Contenido del servidor listo para sincronización automática.");
                AppendConsoleLine("Skins y capas compartidas activas para jugadores que entren con TorettoLauncher.");
            }
        }
        catch (Exception ex)
        {
            _process = null;
            if (SupportsContentSync)
            {
                await CleanupGatewayAsync(restoreProperties: true);
            }

            IsRunning = false;
            StatusText = "Error al iniciar";
            ErrorMessage = ex.GetBaseException().Message;
            AppendConsoleLine("No se pudo iniciar el servidor: " + ErrorMessage);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task CleanupGatewayAsync(bool restoreProperties)
    {
        var gateway = _gateway;
        _gateway = null;
        if (gateway is not null)
        {
            await gateway.DisposeAsync();
        }

        if (restoreProperties)
        {
            _servers.RestorePublicServerProperties(Instance);
        }
    }

    [RelayCommand]
    private async Task StopAsync()
    {
        var process = _process;
        if (process is null || IsBusy)
        {
            return;
        }

        IsBusy = true;
        StatusText = "Deteniendo...";
        try
        {
            if (!process.HasExited)
            {
                await process.StandardInput.WriteLineAsync("stop");
                await process.StandardInput.FlushAsync();

                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                try
                {
                    await process.WaitForExitAsync(timeout.Token);
                }
                catch (OperationCanceledException)
                {
                    if (!process.HasExited)
                    {
                        process.Kill(entireProcessTree: true);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = "No se pudo detener el servidor: " + ex.GetBaseException().Message;
            AppendConsoleLine(ErrorMessage);
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task SendAsync()
    {
        var process = _process;
        var command = CommandText?.Trim();
        if (process is null || process.HasExited || string.IsNullOrWhiteSpace(command))
        {
            return;
        }

        try
        {
            await process.StandardInput.WriteLineAsync(command);
            await process.StandardInput.FlushAsync();
            CommandText = string.Empty;
        }
        catch (Exception ex)
        {
            ErrorMessage = "No se pudo enviar el comando: " + ex.GetBaseException().Message;
        }
    }

    public async Task ImportModpackFromFileAsync(string path)
    {
        if (!CanImportModpack || string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        IsBusy = true;
        ErrorMessage = null;
        StatusText = "Importando modpack...";

        try
        {
            await _servers.InstallModpackIntoServerAsync(Instance, path, null, CancellationToken.None);
            StatusText = "Modpack instalado";
            AppendConsoleLine("Modpack instalado. Iniciá el servidor para cargar los mods.");
        }
        catch (Exception ex)
        {
            ErrorMessage = "No se pudo importar el modpack: " + ex.GetBaseException().Message;
            AppendConsoleLine("No se pudo importar el modpack: " + ex.GetBaseException().Message);
            StatusText = "Detenido";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void OpenFolder()
    {
        OpenPath(_servers.GetServerDirectory(Instance));
    }

    [RelayCommand]
    private void OpenContentFolder()
    {
        var directory = _servers.GetServerDirectory(Instance);
        var folder = Instance.Kind == ServerKind.Paper ? "plugins" : "mods";
        OpenPath(Path.Combine(directory, folder));
    }

    private static void OpenPath(string path)
    {
        try
        {
            if (!Directory.Exists(path))
            {
                Directory.CreateDirectory(path);
            }

            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"{path}\"",
                UseShellExecute = true,
            });
        }
        catch
        {
            // Opening a folder is a convenience; don't crash the server UI if Explorer is unavailable.
        }
    }

    private void OnProcessOutput(object? sender, DataReceivedEventArgs e)
    {
        if (e.Data is null)
        {
            return;
        }

        var line = e.Data;
        Dispatcher.UIThread.Post(() =>
        {
            AppendConsoleLine(line);
            if (line.Contains("Done (", StringComparison.OrdinalIgnoreCase) && IsRunning)
            {
                StatusText = "En línea";
            }
        });
    }

    private void OnProcessExited(object? sender, EventArgs e)
    {
        var process = sender as Process;
        if (process is not null)
        {
            process.OutputDataReceived -= OnProcessOutput;
            process.ErrorDataReceived -= OnProcessOutput;
            process.Exited -= OnProcessExited;
        }

        var exitCode = -1;
        try
        {
            exitCode = process?.ExitCode ?? -1;
        }
        catch
        {
            // The process went away unexpectedly; the UI state still has to be reset.
        }

        Dispatcher.UIThread.Post(async () =>
        {
            if (ReferenceEquals(_process, process))
            {
                _process = null;
            }

            await CleanupGatewayAsync(restoreProperties: SupportsContentSync);
            IsRunning = false;
            IsBusy = false;
            StatusText = "Detenido";
            if (exitCode != 0)
            {
                ErrorMessage = $"El servidor terminó con código {exitCode}.";
            }

            AppendConsoleLine("Servidor detenido.");
        });
    }

    private void AppendConsoleLine(string line)
    {
        if (ConsoleText.Length > 40000)
        {
            ConsoleText = ConsoleText[^32000..];
        }

        ConsoleText += line + Environment.NewLine;
    }
}
