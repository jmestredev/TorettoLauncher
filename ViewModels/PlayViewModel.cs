using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CmlLib.Core;
using CmlLib.Core.Installers;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TorettoLauncher.Models;
using TorettoLauncher.Services;

namespace TorettoLauncher.ViewModels;

public partial class PlayViewModel : ViewModelBase
{
    private readonly AppState _state;
    private readonly MinecraftService _minecraft;
    private readonly InstanceManagerService _instances;
    private readonly ServerSyncClientService _serverSync;
    private readonly MinecraftCosmeticsService _cosmeticGame;
    private readonly OfflineYggdrasilService _yggdrasil;
    private readonly Action<string> _navigate;
    private bool _remoteVersionsLoaded;
    private string? _editingInstanceId;

    public ObservableCollection<InstalledVersionInfo> InstalledVersions { get; } = [];
    public ObservableCollection<VersionOption> AvailableVersions { get; } = [];
    public ObservableCollection<VersionOption> LoaderVersions { get; } = [];
    public ObservableCollection<ClientInstance> Instances { get; } = [];
    public IReadOnlyList<string> LoaderKinds { get; } = ["Fabric", "Quilt", "Forge", "NeoForge"];

    [ObservableProperty]
    public partial string SelectedLoaderKind { get; set; } = "Fabric";

    [ObservableProperty]
    public partial VersionOption? SelectedVersion { get; set; }

    [ObservableProperty]
    public partial VersionOption? SelectedLoaderVersion { get; set; }

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial bool IsLoadingVersions { get; set; }

    [ObservableProperty]
    public partial double ProgressPercent { get; set; }

    [ObservableProperty]
    public partial string StatusMessage { get; set; } = "Elegí una versión instalada o descargá una nueva.";

    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    [ObservableProperty]
    public partial string? VersionListError { get; set; }

    [ObservableProperty]
    public partial string ServerAddress { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string JoinStatusMessage { get; set; } = "Escribí la IP:puerto de un servidor de TorettoLauncher.";

    [ObservableProperty]
    public partial string? JoinErrorMessage { get; set; }

    [ObservableProperty]
    public partial string? CosmeticNotice { get; set; }

    [ObservableProperty]
    public partial bool IncludeSnapshots { get; set; }

    [ObservableProperty]
    public partial bool IsInstanceEditorOpen { get; set; }

    [ObservableProperty]
    public partial string InstanceEditorTitle { get; set; } = "Opciones de instancia";

    [ObservableProperty]
    public partial string InstanceEditorRamMb { get; set; } = "4096";

    [ObservableProperty]
    public partial string InstanceEditorJavaPath { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? InstanceEditorError { get; set; }

    public bool HasCosmeticNotice => !string.IsNullOrEmpty(CosmeticNotice);
    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);
    public bool HasJoinError => !string.IsNullOrEmpty(JoinErrorMessage);
    public bool HasVersionListError => !string.IsNullOrEmpty(VersionListError);
    public bool HasInstanceEditorError => !string.IsNullOrEmpty(InstanceEditorError);
    public bool HasAccount => _state.CurrentAccount is not null;
    public bool HasNoAccount => !HasAccount;
    public bool CanPlay => HasAccount && !IsBusy;
    public bool CanJoinServer => HasAccount && !IsBusy && !string.IsNullOrWhiteSpace(ServerAddress);
    public bool CanInstall => !IsBusy && !IsLoadingVersions && SelectedVersion is not null;
    public bool CanInstallLoader => !IsBusy && !IsLoadingVersions && SelectedLoaderVersion is not null;
    public bool CanRefresh => !IsBusy && !IsLoadingVersions;
    public string InstallLoaderLabel => $"Instalar {SelectedLoaderKind}";
    public bool HasInstalledVersions => InstalledVersions.Count > 0;
    public bool HasNoInstalledVersions => !HasInstalledVersions;
    public bool HasInstances => Instances.Count > 0;
    public bool HasAvailableVersions => AvailableVersions.Count > 0;
    public bool HasNoAvailableVersions => !HasAvailableVersions && !IsLoadingVersions;
    public bool IsNotLoadingVersions => !IsLoadingVersions;

    public string AccountInitial => _state.CurrentAccount?.Initial ?? "+";
    public string AccountTitle => _state.CurrentAccount?.Name ?? "Sin cuenta offline";
    public string AccountSubtitle => _state.CurrentAccount is null
        ? "Creá una cuenta offline para poder lanzar Minecraft."
        : "La cuenta está lista. Se va a usar este perfil al iniciar.";

    public string GameDirectory => _minecraft.GameDirectory;

    public PlayViewModel(
        AppState state,
        MinecraftService minecraft,
        InstanceManagerService instances,
        ServerSyncClientService serverSync,
        MinecraftCosmeticsService cosmeticGame,
        OfflineYggdrasilService yggdrasil,
        Action<string> navigate)
    {
        _state = state;
        _minecraft = minecraft;
        _instances = instances;
        _serverSync = serverSync;
        _cosmeticGame = cosmeticGame;
        _yggdrasil = yggdrasil;
        _navigate = navigate;
        _state.PropertyChanged += OnStateChanged;
    }

    partial void OnSelectedVersionChanged(VersionOption? value)
    {
        OnPropertyChanged(nameof(CanInstall));
    }

    partial void OnSelectedLoaderVersionChanged(VersionOption? value)
    {
        OnPropertyChanged(nameof(CanInstallLoader));
    }

    partial void OnSelectedLoaderKindChanged(string value)
    {
        OnPropertyChanged(nameof(InstallLoaderLabel));
    }

    partial void OnServerAddressChanged(string value)
    {
        OnPropertyChanged(nameof(CanJoinServer));
    }

    partial void OnJoinErrorMessageChanged(string? value)
    {
        OnPropertyChanged(nameof(HasJoinError));
    }

    partial void OnIncludeSnapshotsChanged(bool value)
    {
        _remoteVersionsLoaded = false;
        if (!IsBusy && !IsLoadingVersions)
        {
            _ = RefreshVersionsAsync();
        }
    }

    partial void OnInstanceEditorErrorChanged(string? value)
    {
        OnPropertyChanged(nameof(HasInstanceEditorError));
    }

    partial void OnCosmeticNoticeChanged(string? value)
    {
        OnPropertyChanged(nameof(HasCosmeticNotice));
    }

    partial void OnIsBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(CanPlay));
        OnPropertyChanged(nameof(CanJoinServer));
        OnPropertyChanged(nameof(CanInstall));
        OnPropertyChanged(nameof(CanInstallLoader));
        OnPropertyChanged(nameof(CanRefresh));
    }

    partial void OnIsLoadingVersionsChanged(bool value)
    {
        OnPropertyChanged(nameof(CanInstall));
        OnPropertyChanged(nameof(CanInstallLoader));
        OnPropertyChanged(nameof(CanRefresh));
        OnPropertyChanged(nameof(HasNoAvailableVersions));
    }

    partial void OnErrorMessageChanged(string? value)
    {
        OnPropertyChanged(nameof(HasError));
    }

    partial void OnVersionListErrorChanged(string? value)
    {
        OnPropertyChanged(nameof(HasVersionListError));
    }

    private async Task<IReadOnlyList<string>?> PrepareCosmeticsAsync(
        string gameDirectory,
        OfflineAccount account,
        string loader,
        string? minecraftVersion,
        ServerEndpoint? sharedServer = null)
    {
        CosmeticNotice = null;
        StatusMessage = "Preparando skin y capa para Minecraft...";

        if (sharedServer is not null)
        {
            try
            {
                var sharedApi = await _yggdrasil.TryShareToServerAsync(
                    sharedServer,
                    account,
                    CancellationToken.None);
                if (!string.IsNullOrWhiteSpace(sharedApi))
                {
                    return await _yggdrasil.PrepareForRemoteApiAsync(
                        sharedApi,
                        CancellationToken.None);
                }
            }
            catch
            {
                // Si el servidor no acepta la subida, se usa la API local.
            }
        }

        try
        {
            return await _yggdrasil.PrepareForLaunchAsync(account, CancellationToken.None);
        }
        catch (Exception universalException)
        {
            var error = universalException.GetBaseException().Message;

            // Fallback: CustomSkinLoader solo puede cargarse en versiones Fabric compatibles.
            if (string.Equals(loader, "Fabric", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(minecraftVersion))
            {
                try
                {
                    var result = await _cosmeticGame.PrepareForLaunchAsync(
                        gameDirectory,
                        account.Name,
                        minecraftVersion,
                        CancellationToken.None);
                    if (result.Applied)
                    {
                        return null;
                    }

                    CosmeticNotice = "No se pudo iniciar el sistema universal de cosméticos: " +
                                     error + " " + result.Message;
                    return null;
                }
                catch (Exception fallbackException)
                {
                    error += ". Fallback CustomSkinLoader: " + fallbackException.GetBaseException().Message;
                }
            }

            CosmeticNotice = "No se pudieron preparar los cosméticos en Minecraft: " + error;
            return null;
        }
    }

    private void OnStateChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(AppState.CurrentAccount))
        {
            return;
        }

        OnPropertyChanged(nameof(HasAccount));
        OnPropertyChanged(nameof(HasNoAccount));
        OnPropertyChanged(nameof(CanPlay));
        OnPropertyChanged(nameof(CanJoinServer));
        OnPropertyChanged(nameof(AccountInitial));
        OnPropertyChanged(nameof(AccountTitle));
        OnPropertyChanged(nameof(AccountSubtitle));
    }

    public async Task InitializeAsync()
    {
        LoadInstalledVersions();
        LoadInstances();

        if (!_remoteVersionsLoaded)
        {
            await RefreshVersionsAsync();
        }
    }

    private void LoadInstances()
    {
        Instances.Clear();
        foreach (var instance in _instances.GetInstances())
        {
            Instances.Add(instance);
        }

        OnPropertyChanged(nameof(HasInstances));
    }

    private void LoadInstalledVersions()
    {
        var installed = _minecraft.GetInstalledVersions();
        InstalledVersions.Clear();
        foreach (var version in installed)
        {
            InstalledVersions.Add(version);
        }

        var installedNames = installed
            .Select(v => v.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        for (var i = AvailableVersions.Count - 1; i >= 0; i--)
        {
            if (installedNames.Contains(AvailableVersions[i].Name))
            {
                AvailableVersions.RemoveAt(i);
            }
        }

        if (SelectedVersion is not null && installedNames.Contains(SelectedVersion.Name))
        {
            SelectedVersion = AvailableVersions.FirstOrDefault();
        }

        OnPropertyChanged(nameof(HasInstalledVersions));
        OnPropertyChanged(nameof(HasNoInstalledVersions));
        OnPropertyChanged(nameof(HasAvailableVersions));
        OnPropertyChanged(nameof(HasNoAvailableVersions));
    }

    [RelayCommand]
    private void OpenAccountSettings()
    {
        _navigate("settings");
    }

    [RelayCommand]
    private async Task RefreshVersionsAsync()
    {
        if (IsLoadingVersions || IsBusy)
        {
            return;
        }

        IsLoadingVersions = true;
        VersionListError = null;

        try
        {
            var versions = await _minecraft.GetVersionsAsync(IncludeSnapshots, CancellationToken.None);
            var installedNames = InstalledVersions
                .Select(v => v.Name)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            AvailableVersions.Clear();
            foreach (var version in versions)
            {
                if (!installedNames.Contains(version.Name))
                {
                    AvailableVersions.Add(version);
                }
            }

            var previousLoaderName = SelectedLoaderVersion?.Name;
            LoaderVersions.Clear();
            foreach (var version in versions.Where(v =>
                         string.Equals(v.Type, "release", StringComparison.OrdinalIgnoreCase)))
            {
                LoaderVersions.Add(version);
            }

            SelectedVersion = AvailableVersions.FirstOrDefault();
            SelectedLoaderVersion = LoaderVersions.FirstOrDefault(v => v.Name == previousLoaderName)
                                    ?? LoaderVersions.FirstOrDefault();
            _remoteVersionsLoaded = true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"No se pudo consultar la lista de versiones: {ex}");
            VersionListError = "No se pudo consultar la lista de versiones de Mojang. Revisá tu conexión e intentá de nuevo.";
        }
        finally
        {
            IsLoadingVersions = false;
            OnPropertyChanged(nameof(HasAvailableVersions));
            OnPropertyChanged(nameof(HasNoAvailableVersions));
        }
    }

    [RelayCommand]
    private void OpenInstanceSettings(string? instanceId)
    {
        var instance = Instances.FirstOrDefault(i =>
            string.Equals(i.Id, instanceId, StringComparison.OrdinalIgnoreCase));
        if (instance is null)
        {
            return;
        }

        _editingInstanceId = instance.Id;
        InstanceEditorTitle = $"Opciones de {instance.Name}";
        InstanceEditorRamMb = instance.RamMb.ToString();
        InstanceEditorJavaPath = instance.JavaPath ?? string.Empty;
        InstanceEditorError = null;
        IsInstanceEditorOpen = true;
    }

    [RelayCommand]
    private void CancelInstanceSettings()
    {
        _editingInstanceId = null;
        InstanceEditorError = null;
        IsInstanceEditorOpen = false;
    }

    [RelayCommand]
    private async Task SaveInstanceSettingsAsync()
    {
        if (string.IsNullOrWhiteSpace(_editingInstanceId))
        {
            return;
        }

        var existing = Instances.FirstOrDefault(i =>
            string.Equals(i.Id, _editingInstanceId, StringComparison.OrdinalIgnoreCase));
        if (existing is null)
        {
            InstanceEditorError = "La instancia ya no existe.";
            return;
        }

        if (!int.TryParse(InstanceEditorRamMb.Trim(), out var ramMb) || ramMb < 512 || ramMb > 65536)
        {
            InstanceEditorError = "La RAM tiene que ser un número entre 512 y 65536 MB.";
            return;
        }

        var javaPath = InstanceEditorJavaPath.Trim();
        if (!string.IsNullOrWhiteSpace(javaPath))
        {
            javaPath = Environment.ExpandEnvironmentVariables(javaPath.Trim('"'));
            var isFile = File.Exists(javaPath);
            var isDirectory = Directory.Exists(javaPath);
            if (!isFile && !isDirectory)
            {
                InstanceEditorError = "La ruta de Java no existe.";
                return;
            }

            if (isDirectory &&
                !File.Exists(Path.Combine(javaPath, "java.exe")) &&
                !File.Exists(Path.Combine(javaPath, "javaw.exe")))
            {
                InstanceEditorError = "La carpeta no contiene java.exe ni javaw.exe.";
                return;
            }
        }

        try
        {
            var updated = existing with
            {
                RamMb = ramMb,
                JavaPath = string.IsNullOrWhiteSpace(javaPath) ? null : javaPath,
            };
            await _instances.SaveInstanceAsync(updated);
            LoadInstances();
            _editingInstanceId = null;
            InstanceEditorError = null;
            IsInstanceEditorOpen = false;
            StatusMessage = $"Opciones de {existing.Name} guardadas.";
        }
        catch (Exception ex)
        {
            InstanceEditorError = "No se pudieron guardar las opciones: " + ex.GetBaseException().Message;
            return;
        }
    }

    [RelayCommand]
    private void ClearInstanceJava()
    {
        InstanceEditorJavaPath = string.Empty;
        InstanceEditorError = null;
    }

    public void SetInstanceJavaPath(string path)
    {
        InstanceEditorJavaPath = path;
        InstanceEditorError = null;
    }

    [RelayCommand]
    private async Task InstallVersionAsync()
    {
        var option = SelectedVersion;
        if (option is null || IsBusy)
        {
            return;
        }

        IsBusy = true;
        ErrorMessage = null;
        ProgressPercent = 0;
        StatusMessage = $"Preparando {option.Name}...";
        var installed = false;
        string? error = null;

        try
        {
            await InstallFilesAsync(option.Name);
            installed = true;
        }
        catch (Exception ex)
        {
            error = ex.GetBaseException().Message;
        }
        finally
        {
            if (installed)
            {
                LoadInstalledVersions();
            }

            IsBusy = false;

            if (installed)
            {
                SelectedVersion = AvailableVersions.FirstOrDefault();
                ProgressPercent = 0;
                StatusMessage = $"{option.Name} está instalada y lista para jugar.";
            }
            else
            {
                ErrorMessage = $"No se pudo instalar {option.Name}: {error}";
                StatusMessage = "La instalación no se completó.";
            }
        }
    }

    [RelayCommand]
    private async Task InstallLoaderAsync()
    {
        var option = SelectedLoaderVersion;
        if (option is null || IsBusy)
        {
            return;
        }

        var loader = SelectedLoaderKind;
        IsBusy = true;
        ErrorMessage = null;
        ProgressPercent = 0;
        StatusMessage = $"Preparando {loader} para Minecraft {option.Name}...";
        var installed = false;
        string? error = null;

        try
        {
            var fileProgress = new Progress<InstallerProgressChangedEventArgs>(e =>
            {
                if (!IsBusy)
                {
                    return;
                }

                if (e.TotalTasks > 0)
                {
                    ProgressPercent = Math.Clamp(e.ProgressedTasks * 100.0 / e.TotalTasks, 0, 100);
                    if (!string.IsNullOrWhiteSpace(e.Name))
                    {
                        StatusMessage = $"Instalando {loader}: {e.Name}";
                    }
                }
            });
            var byteProgress = new Progress<ByteProgress>(e =>
            {
                if (!IsBusy)
                {
                    return;
                }

                if (e.TotalBytes > 0)
                {
                    var percent = Math.Clamp(e.ProgressedBytes * 100.0 / e.TotalBytes, 0, 100);
                    ProgressPercent = percent;
                    StatusMessage = $"Descargando {loader}... {percent:0}%";
                }
            });
            var fetchStatus = new Progress<string>(message =>
            {
                if (IsBusy)
                {
                    StatusMessage = message;
                }
            });

            await _minecraft.InstallLoaderAsync(
                loader,
                option.Name,
                fileProgress,
                byteProgress,
                fetchStatus,
                CancellationToken.None);
            LoadInstalledVersions();
            installed = true;
        }
        catch (Exception ex)
        {
            error = ex.GetBaseException().Message;
        }
        finally
        {
            IsBusy = false;
            ProgressPercent = 0;

            if (installed)
            {
                StatusMessage = $"{loader} para Minecraft {option.Name} instalado. Ya aparece en versiones instaladas.";
            }
            else
            {
                ErrorMessage = $"No se pudo instalar {loader} para {option.Name}: {error}";
                StatusMessage = $"La instalación de {loader} no se completó.";
            }
        }
    }

    [RelayCommand]
    private async Task JoinServerAsync()
    {
        if (!CanJoinServer || _state.CurrentAccount is not { } account)
        {
            return;
        }

        IsBusy = true;
        ErrorMessage = null;
        JoinErrorMessage = null;
        ProgressPercent = 0;
        JoinStatusMessage = $"Consultando {ServerAddress}...";
        StatusMessage = JoinStatusMessage;
        var launched = false;

        try
        {
            var progress = new Progress<string>(message =>
            {
                if (IsBusy)
                {
                    JoinStatusMessage = message;
                    StatusMessage = message;
                }
            });

            var target = await _serverSync.PrepareAsync(ServerAddress, progress, CancellationToken.None);
            LoadInstances();
            JoinStatusMessage = "Contenido actualizado. Iniciando Minecraft...";
            StatusMessage = JoinStatusMessage;

            var cosmeticArgs = await PrepareCosmeticsAsync(
                _instances.GetInstanceDirectory(target.Instance.Id),
                account,
                target.Instance.Loader,
                target.Instance.MinecraftVersion,
                target.Endpoint);

            var process = await _instances.BuildLaunchProcessAsync(
                target.Instance,
                account,
                target.Endpoint.Host,
                target.Endpoint.Port,
                CancellationToken.None,
                cosmeticArgs);
            process.Start();
            launched = true;
            JoinStatusMessage = $"Minecraft iniciado para conectarse a {target.Endpoint.DisplayAddress}.";
            StatusMessage = JoinStatusMessage;
        }
        catch (Exception ex)
        {
            JoinErrorMessage = ex.GetBaseException().Message;
            JoinStatusMessage = "No se pudo conectar al servidor.";
        }
        finally
        {
            IsBusy = false;
            ProgressPercent = 0;
            if (!launched && string.IsNullOrWhiteSpace(JoinErrorMessage))
            {
                JoinStatusMessage = "No se pudo iniciar la conexión.";
            }
        }
    }

    [RelayCommand]
    private async Task PlayInstanceAsync(string? instanceId)
    {
        if (string.IsNullOrWhiteSpace(instanceId) || IsBusy || _state.CurrentAccount is not { } account)
        {
            return;
        }

        var instance = Instances.FirstOrDefault(i =>
            string.Equals(i.Id, instanceId, StringComparison.OrdinalIgnoreCase));
        if (instance is null)
        {
            return;
        }

        IsBusy = true;
        ErrorMessage = null;
        ProgressPercent = 0;
        StatusMessage = $"Verificando la instancia {instance.Name}...";
        var launched = false;

        try
        {
            string? serverIp = null;
            int? serverPort = null;
            ServerEndpoint? endpoint = null;
            if (ServerEndpoint.TryParse(instance.RemoteAddress, out var parsedEndpoint) && parsedEndpoint is not null)
            {
                endpoint = parsedEndpoint;
                serverIp = endpoint.Host;
                serverPort = endpoint.Port;
            }

            var cosmeticArgs = await PrepareCosmeticsAsync(
                _instances.GetInstanceDirectory(instance.Id),
                account,
                instance.Loader,
                instance.MinecraftVersion,
                endpoint);

            var process = await _instances.BuildLaunchProcessAsync(
                instance,
                account,
                serverIp,
                serverPort,
                CancellationToken.None,
                cosmeticArgs);
            process.Start();
            launched = true;
        }
        catch (Exception ex)
        {
            ErrorMessage = $"No se pudo iniciar la instancia {instance.Name}: {ex.GetBaseException().Message}";
        }
        finally
        {
            IsBusy = false;
            ProgressPercent = 0;
            StatusMessage = launched
                ? $"Minecraft iniciado en la instancia {instance.Name}."
                : "No se pudo iniciar la instancia.";
        }
    }

    [RelayCommand]
    private async Task PlayVersionAsync(string? versionName)
    {
        if (string.IsNullOrWhiteSpace(versionName) || IsBusy || _state.CurrentAccount is not { } account)
        {
            return;
        }

        IsBusy = true;
        ErrorMessage = null;
        ProgressPercent = 0;
        StatusMessage = $"Verificando {versionName}...";
        var launched = false;

        try
        {
            await InstallFilesAsync(versionName);
            var target = _minecraft.GetClientTargets().FirstOrDefault(t =>
                string.Equals(t.VersionName, versionName, StringComparison.OrdinalIgnoreCase));
            IReadOnlyList<string>? cosmeticArgs = null;
            if (target is not null)
            {
                cosmeticArgs = await PrepareCosmeticsAsync(
                    _minecraft.GameDirectory,
                    account,
                    target.Loader,
                    target.MinecraftVersion);
            }

            StatusMessage = $"Iniciando {versionName}...";

            var process = await _minecraft.BuildLaunchProcessAsync(
                versionName,
                account,
                CancellationToken.None,
                cosmeticArgs);
            process.Start();
            launched = true;
        }
        catch (Exception ex)
        {
            ErrorMessage = $"No se pudo iniciar Minecraft: {ex.GetBaseException().Message}";
        }
        finally
        {
            LoadInstalledVersions();
            IsBusy = false;
            ProgressPercent = 0;
            StatusMessage = launched
                ? $"Minecraft {versionName} iniciado."
                : "No se pudo iniciar Minecraft.";
        }
    }

    private async Task InstallFilesAsync(string versionName)
    {
        var fileProgress = new Progress<InstallerProgressChangedEventArgs>(e =>
        {
            if (!IsBusy)
            {
                return;
            }

            if (e.TotalTasks > 0)
            {
                ProgressPercent = Math.Clamp(e.ProgressedTasks * 100.0 / e.TotalTasks, 0, 100);
                if (!string.IsNullOrWhiteSpace(e.Name))
                {
                    StatusMessage = $"Instalando {versionName}: {e.Name}";
                }
            }
        });

        var byteProgress = new Progress<ByteProgress>(e =>
        {
            if (!IsBusy)
            {
                return;
            }

            if (e.TotalBytes > 0)
            {
                var percent = Math.Clamp(e.ProgressedBytes * 100.0 / e.TotalBytes, 0, 100);
                ProgressPercent = percent;
                StatusMessage = $"Descargando {versionName}... {percent:0}%";
            }
        });

        await _minecraft.InstallVersionAsync(
            versionName,
            fileProgress,
            byteProgress,
            CancellationToken.None);
    }
}
