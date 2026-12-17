using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TorettoLauncher.Models;
using TorettoLauncher.Services;

namespace TorettoLauncher.ViewModels;

public partial class ServersViewModel : ViewModelBase
{
    private readonly MinecraftService _minecraft;
    private readonly ServerManagerService _servers;
    private readonly PlayitTunnelService _playit;
    private CancellationTokenSource? _playitOperation;
    private bool _versionsLoaded;

    public ObservableCollection<ServerItemViewModel> Servers { get; } = [];
    public ObservableCollection<VersionOption> EditorVersions { get; } = [];
    public ObservableCollection<InstalledModpackOption> InstalledModpacks { get; } = [];

    public IReadOnlyList<ServerKindOption> EditorKinds { get; } =
    [
        new(ServerKind.Vanilla, "Vanilla", "El servidor oficial de Mojang, sin mods ni plugins."),
        new(ServerKind.Paper, "Paper", "Servidor optimizado con soporte para plugins."),
        new(ServerKind.Fabric, "Fabric", "Servidor con mods, sincronización automática y skins compartidas de TorettoLauncher."),
        new(ServerKind.Forge, "Forge", "Servidor con mods de Forge, sincronización automática y skins compartidas de TorettoLauncher."),
        new(ServerKind.NeoForge, "NeoForge", "Servidor con mods de NeoForge, sincronización automática y skins compartidas de TorettoLauncher."),
    ];

    [ObservableProperty]
    public partial ServerItemViewModel? SelectedServer { get; set; }

    [ObservableProperty]
    public partial bool IsEditorOpen { get; set; }

    [ObservableProperty]
    public partial bool IsEditing { get; set; }

    [ObservableProperty]
    public partial string EditorTitle { get; set; } = "Nuevo servidor";

    [ObservableProperty]
    public partial string EditorName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EditorPort { get; set; } = "25565";

    [ObservableProperty]
    public partial string EditorRamMb { get; set; } = "2048";

    [ObservableProperty]
    public partial string EditorMaxPlayers { get; set; } = "20";

    [ObservableProperty]
    public partial string EditorMotd { get; set; } = "Servidor de TorettoLauncher";

    [ObservableProperty]
    public partial bool EditorEulaAccepted { get; set; }

    [ObservableProperty]
    public partial VersionOption? EditorSelectedVersion { get; set; }

    [ObservableProperty]
    public partial ServerKindOption? EditorSelectedKind { get; set; }

    [ObservableProperty]
    public partial InstalledModpackOption? EditorModpackSource { get; set; }

    [ObservableProperty]
    public partial bool IsEditorBusy { get; set; }

    [ObservableProperty]
    public partial bool IsLoadingVersions { get; set; }

    [ObservableProperty]
    public partial double EditorProgress { get; set; }

    [ObservableProperty]
    public partial string EditorStatus { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? EditorError { get; set; }

    [ObservableProperty]
    public partial string EditorExistingVersion { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EditorExistingKind { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsPlayitBusy { get; set; }

    [ObservableProperty]
    public partial bool IsPlayitConnected { get; set; }

    [ObservableProperty]
    public partial string PlayitStatusText { get; set; } =
        "Vinculá tu cuenta de playit.gg una vez y el launcher crea los túneles para tus servidores.";

    [ObservableProperty]
    public partial string? PlayitError { get; set; }

    [ObservableProperty]
    public partial string? PlayitClaimUrl { get; set; }

    [ObservableProperty]
    public partial string PlayitActionLabel { get; set; } = "Activar túneles";

    [ObservableProperty]
    public partial string PlayitAccountStatus { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string PlayitVerificationText { get; set; } =
        "Verificá tu email de playit.gg para usar todas las funciones del túnel.";

    public bool HasServers => Servers.Count > 0;
    public bool HasNoServers => !HasServers;
    public bool HasInstalledModpacks => InstalledModpacks.Count > 0;
    public bool HasEditorError => !string.IsNullOrEmpty(EditorError);
    public bool IsCreating => !IsEditing;
    public bool HasEditorModpackSource => EditorModpackSource is not null;
    public bool IsManualServerSetup => IsCreating && !HasEditorModpackSource;
    public bool ShowEditorEula => IsCreating;
    public bool EditorVersionPickerEnabled => !IsLoadingVersions && !IsEditorBusy;
    public bool CanSaveEditor => !IsEditorBusy && !IsLoadingVersions && (IsEditing || EditorSelectedVersion is not null);
    public bool CanCancelEditor => !IsEditorBusy;
    public bool ShowNoVersionsMessage => !IsLoadingVersions && EditorVersions.Count == 0 && IsCreating;
    public string EditorSaveLabel => IsEditing ? "Guardar cambios" : "Crear servidor";

    public string EditorModeNote => EditorSelectedKind is { } kind && ServerManagerService.SupportsAutomaticSync(kind.Kind)
        ? $"Los servidores {kind.Name} usan autenticación, sincronización de contenido y skins compartidas de TorettoLauncher (online-mode=true): los jugadores deben entrar con el launcher."
        : "Este tipo de servidor queda en modo offline (online-mode=false) y sin sincronización automática de skins. La sincronización se activa en servidores Fabric, Forge y NeoForge de TorettoLauncher.";

    public bool HasPlayitError => !string.IsNullOrWhiteSpace(PlayitError);
    public bool HasPlayitClaimUrl => !string.IsNullOrWhiteSpace(PlayitClaimUrl);
    public bool CanActivateTunnels => !IsPlayitBusy;
    public bool CanCancelPlayit => IsPlayitBusy && HasPlayitClaimUrl;
    public string PlayitBadgeText => IsPlayitConnected ? "TÚNEL · ACTIVO" : "TÚNEL · PLAYIT.GG";
    public bool ShowPlayitVerificationNotice =>
        IsPlayitConnected &&
        (string.Equals(PlayitAccountStatus, "email_not_verified", StringComparison.OrdinalIgnoreCase) ||
         string.Equals(PlayitAccountStatus, "email-not-verified", StringComparison.OrdinalIgnoreCase) ||
         string.Equals(PlayitAccountStatus, "guest", StringComparison.OrdinalIgnoreCase));

    public ServersViewModel(
        MinecraftService minecraft,
        ServerManagerService servers,
        PlayitTunnelService playit)
    {
        _minecraft = minecraft;
        _servers = servers;
        _playit = playit;
        Servers.CollectionChanged += OnServersChanged;
        InstalledModpacks.CollectionChanged += OnInstalledModpacksChanged;

        foreach (var instance in _servers.LoadServers())
        {
            Servers.Add(new ServerItemViewModel(instance, _servers));
        }

        RefreshInstalledModpacks();
        SelectedServer = Servers.FirstOrDefault();

        if (_playit.HasSecret)
        {
            _ = RestorePlayitAsync();
        }
    }

    public void StopAllForShutdown()
    {
        foreach (var server in Servers)
        {
            server.StopForShutdown();
        }

        _playitOperation?.Cancel();
        _playitOperation?.Dispose();
        _playitOperation = null;
        _playit.StopForShutdown();
    }

    private void OnServersChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        OnPropertyChanged(nameof(HasServers));
        OnPropertyChanged(nameof(HasNoServers));
    }

    private void OnInstalledModpacksChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        OnPropertyChanged(nameof(HasInstalledModpacks));
    }

    partial void OnIsEditingChanged(bool value)
    {
        OnPropertyChanged(nameof(IsCreating));
        OnPropertyChanged(nameof(IsManualServerSetup));
        OnPropertyChanged(nameof(ShowEditorEula));
        OnPropertyChanged(nameof(EditorSaveLabel));
        OnPropertyChanged(nameof(CanSaveEditor));
        OnPropertyChanged(nameof(ShowNoVersionsMessage));
    }

    partial void OnEditorModpackSourceChanged(InstalledModpackOption? value)
    {
        OnPropertyChanged(nameof(HasEditorModpackSource));
        OnPropertyChanged(nameof(IsManualServerSetup));
    }

    partial void OnPlayitErrorChanged(string? value)
    {
        OnPropertyChanged(nameof(HasPlayitError));
    }

    partial void OnPlayitClaimUrlChanged(string? value)
    {
        OnPropertyChanged(nameof(HasPlayitClaimUrl));
        OnPropertyChanged(nameof(CanCancelPlayit));
    }

    partial void OnIsPlayitBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(CanActivateTunnels));
        OnPropertyChanged(nameof(CanCancelPlayit));
    }

    partial void OnIsPlayitConnectedChanged(bool value)
    {
        OnPropertyChanged(nameof(PlayitBadgeText));
        OnPropertyChanged(nameof(ShowPlayitVerificationNotice));
    }

    partial void OnPlayitAccountStatusChanged(string value)
    {
        if (string.Equals(value, "guest", StringComparison.OrdinalIgnoreCase))
        {
            PlayitVerificationText =
                "Vinculaste playit.gg como invitado. Para usar todas las funciones del túnel, creá una cuenta gratuita, verificá tu email y después tocá Actualizar túneles.";
        }
        else
        {
            PlayitVerificationText =
                "Tu email de playit.gg no está verificado. Confirmalo desde playit.gg y después tocá Actualizar túneles para refrescar el estado.";
        }

        OnPropertyChanged(nameof(ShowPlayitVerificationNotice));
    }

    [RelayCommand]
    private void OpenPlayitVerification()
    {
        OpenExternalUrl("https://playit.gg/account");
    }

    [RelayCommand]
    private async Task ActivateTunnelsAsync()
    {
        await RunPlayitOperationAsync(activate: true);
    }

    [RelayCommand]
    private void OpenPlayitWebsite()
    {
        OpenExternalUrl("https://playit.gg/");
    }

    [RelayCommand]
    private void OpenPlayitClaimLink()
    {
        if (!string.IsNullOrWhiteSpace(PlayitClaimUrl))
        {
            OpenExternalUrl(PlayitClaimUrl);
        }
    }

    [RelayCommand]
    private void CancelPlayit()
    {
        if (!IsPlayitBusy)
        {
            return;
        }

        _playitOperation?.Cancel();
        PlayitStatusText = "Cancelando vinculación con playit.gg...";
    }

    private async Task RestorePlayitAsync()
    {
        if (!_playit.HasSecret)
        {
            return;
        }

        await RunPlayitOperationAsync(activate: false);
    }

    private async Task RunPlayitOperationAsync(bool activate)
    {
        if (IsPlayitBusy)
        {
            return;
        }

        var wasConnected = IsPlayitConnected;
        IsPlayitBusy = true;
        PlayitError = null;
        PlayitClaimUrl = null;
        PlayitActionLabel = "Conectando...";
        PlayitStatusText = activate
            ? "Preparando la conexión con playit.gg..."
            : "Reconectando con playit.gg...";

        var operation = new CancellationTokenSource();
        _playitOperation = operation;
        var openedClaim = false;

        var progress = new Progress<PlayitProgressUpdate>(update =>
        {
            PlayitStatusText = update.Message;

            if (!string.IsNullOrWhiteSpace(update.ClaimUrl))
            {
                PlayitClaimUrl = update.ClaimUrl;
                PlayitActionLabel = "Esperando autorización...";
                if (!openedClaim)
                {
                    openedClaim = true;
                    OpenExternalUrl(update.ClaimUrl);
                }
            }
        });

        try
        {
            if (activate)
            {
                var requests = Servers
                    .GroupBy(server => server.Instance.Port)
                    .Select(group => new PlayitTunnelRequest(
                        group.First().Name,
                        group.Key))
                    .ToList();

                var result = await _playit.ActivateAsync(requests, progress, operation.Token);
                ApplyPlayitResult(result, activate);
            }
            else
            {
                var result = await _playit.RefreshAsync(progress, operation.Token);
                ApplyPlayitResult(result, activate);
            }
        }
        catch (OperationCanceledException)
        {
            IsPlayitConnected = wasConnected;
            PlayitStatusText = wasConnected
                ? "Actualización de túneles cancelada."
                : "Vinculación cancelada.";
            PlayitActionLabel = wasConnected ? "Actualizar túneles" : "Activar túneles";
        }
        catch (Exception ex)
        {
            IsPlayitConnected = wasConnected;
            PlayitError = ex.GetBaseException().Message;
            PlayitStatusText = "No se pudieron activar los túneles.";
            PlayitActionLabel = wasConnected ? "Actualizar túneles" : "Reintentar";
        }
        finally
        {
            if (ReferenceEquals(_playitOperation, operation))
            {
                _playitOperation = null;
            }

            operation.Dispose();
            PlayitClaimUrl = null;
            IsPlayitBusy = false;
            if (PlayitActionLabel == "Conectando...")
            {
                PlayitActionLabel = IsPlayitConnected ? "Actualizar túneles" : "Activar túneles";
            }
        }
    }

    private void ApplyPlayitResult(PlayitActivationResult result, bool activate)
    {
        ApplyPlayitSnapshot(result.Snapshot);
        IsPlayitConnected = result.Snapshot.IsRunning;

        if (result.Warnings.Count > 0)
        {
            PlayitError = string.Join(Environment.NewLine, result.Warnings);
            PlayitStatusText = "El agente de playit.gg está conectado, pero algunos túneles no se pudieron crear.";
            PlayitActionLabel = "Actualizar túneles";
            return;
        }

        if (!result.Snapshot.IsRunning)
        {
            PlayitStatusText = "El agente de playit.gg no está conectado.";
            PlayitActionLabel = "Reintentar";
            return;
        }

        PlayitError = null;
        PlayitActionLabel = "Actualizar túneles";

        if (Servers.Count == 0)
        {
            PlayitStatusText = "Agente conectado. Creá un servidor para asignarle una dirección pública.";
            return;
        }

        var serversWithoutTunnel = Servers.Count(server => !server.HasTunnelAddress);
        if (serversWithoutTunnel == 0)
        {
            PlayitStatusText = "Túnel listo. Cada servidor muestra su dirección pública para invitar amigos.";
        }
        else if (serversWithoutTunnel == Servers.Count)
        {
            PlayitStatusText = activate
                ? "El agente está conectado. playit.gg está publicando los túneles; puede tardar unos minutos. Tocá Actualizar túneles para refrescar."
                : "Agente conectado. Tocá Actualizar túneles para publicar los que falten.";
        }
        else
        {
            PlayitStatusText = "Agente conectado. Algunos servidores todavía no tienen dirección pública; si los creaste recién, playit.gg puede tardar unos minutos. Tocá Actualizar túneles.";
        }
    }

    private void ApplyPlayitSnapshot(PlayitAgentSnapshot snapshot)
    {
        if (!string.IsNullOrWhiteSpace(snapshot.AccountStatus))
        {
            PlayitAccountStatus = snapshot.AccountStatus;
        }

        foreach (var server in Servers)
        {
            var tunnel = snapshot.Tunnels
                .Where(item => item.MatchesPort(server.Instance.Port))
                .OrderBy(item => item.IsDisabled)
                .FirstOrDefault();
            server.UpdateTunnel(tunnel);
        }
    }

    private static void OpenExternalUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true,
            });
        }
        catch
        {
            // The link is still available in the UI if the default browser cannot be opened.
        }
    }

    partial void OnEditorSelectedVersionChanged(VersionOption? value)
    {
        OnPropertyChanged(nameof(CanSaveEditor));
    }

    partial void OnEditorSelectedKindChanged(ServerKindOption? value)
    {
        OnPropertyChanged(nameof(EditorModeNote));
    }

    partial void OnEditorErrorChanged(string? value)
    {
        OnPropertyChanged(nameof(HasEditorError));
    }

    partial void OnIsLoadingVersionsChanged(bool value)
    {
        OnPropertyChanged(nameof(EditorVersionPickerEnabled));
        OnPropertyChanged(nameof(CanSaveEditor));
        OnPropertyChanged(nameof(ShowNoVersionsMessage));
    }

    partial void OnIsEditorBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(EditorVersionPickerEnabled));
        OnPropertyChanged(nameof(CanSaveEditor));
        OnPropertyChanged(nameof(CanCancelEditor));
    }

    public void RefreshInstalledModpacks()
    {
        var options = _servers.GetInstalledModpackOptions();
        InstalledModpacks.Clear();
        foreach (var option in options)
        {
            InstalledModpacks.Add(option);
        }
    }

    [RelayCommand]
    private void ReloadInstalledModpacks()
    {
        RefreshInstalledModpacks();
    }

    public void OpenCreateServerFromModpack(InstalledModpackOption modpack)
    {
        if (!modpack.CanCreateServer || modpack.TargetKind is not { } targetKind || IsEditorBusy)
        {
            return;
        }

        var kindOption = EditorKinds.FirstOrDefault(kind => kind.Kind == targetKind);
        if (kindOption is null)
        {
            return;
        }

        ClearEditor();
        IsEditing = false;
        EditorTitle = "Servidor desde modpack";
        EditorName = BuildUniqueServerName(modpack.Name);
        EditorPort = GetNextFreePort().ToString();
        EditorRamMb = "4096";
        EditorMaxPlayers = "20";
        EditorMotd = Truncate($"Servidor de {modpack.Name}", 120);
        EditorEulaAccepted = false;
        EditorExistingVersion = string.Empty;
        EditorExistingKind = string.Empty;
        EditorSelectedKind = kindOption;
        EditorSelectedVersion = new VersionOption(modpack.MinecraftVersion, "release", DateTimeOffset.UtcNow);
        EditorModpackSource = modpack;
        IsEditorOpen = true;
    }

    [RelayCommand]
    private async Task OpenCreateServerAsync()
    {
        if (IsEditorBusy)
        {
            return;
        }

        ClearEditor();
        IsEditing = false;
        EditorTitle = "Nuevo servidor";
        EditorName = $"Mi servidor {Servers.Count + 1}";
        EditorPort = GetNextFreePort().ToString();
        EditorRamMb = "2048";
        EditorMaxPlayers = "20";
        EditorMotd = "Servidor de TorettoLauncher";
        EditorEulaAccepted = false;
        EditorExistingVersion = string.Empty;
        EditorExistingKind = string.Empty;
        EditorSelectedKind = EditorKinds[0];
        IsEditorOpen = true;

        if (!_versionsLoaded || EditorVersions.Count == 0)
        {
            await LoadEditorVersionsAsync();
        }
        else if (EditorSelectedVersion is null)
        {
            EditorSelectedVersion = EditorVersions.FirstOrDefault();
        }
    }

    [RelayCommand]
    private void OpenEditServer()
    {
        if (SelectedServer is null || !SelectedServer.CanEdit)
        {
            return;
        }

        var instance = SelectedServer.Instance;
        ClearEditor();
        IsEditing = true;
        EditorTitle = "Editar servidor";
        EditorName = instance.Name;
        EditorPort = instance.Port.ToString();
        EditorRamMb = instance.RamMb.ToString();
        EditorMaxPlayers = instance.MaxPlayers.ToString();
        EditorMotd = instance.Motd;
        EditorExistingVersion = instance.MinecraftVersion;
        EditorExistingKind = instance.KindLabel;
        EditorEulaAccepted = true;
        IsEditorOpen = true;
    }

    [RelayCommand]
    private void CancelEditor()
    {
        if (IsEditorBusy)
        {
            return;
        }

        IsEditorOpen = false;
        EditorError = null;
    }

    [RelayCommand]
    private async Task RefreshEditorVersionsAsync()
    {
        _versionsLoaded = false;
        await LoadEditorVersionsAsync();
        EditorSelectedVersion ??= EditorVersions.FirstOrDefault();
    }

    [RelayCommand]
    private async Task SaveEditorAsync()
    {
        if (IsEditorBusy)
        {
            return;
        }

        var name = EditorName.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            EditorError = "Escribí un nombre para el servidor.";
            return;
        }

        if (Servers.Any(s =>
                !ReferenceEquals(s, SelectedServer) &&
                string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            EditorError = "Ya existe un servidor con ese nombre.";
            return;
        }

        if (!int.TryParse(EditorPort.Trim(), out var port) ||
            !int.TryParse(EditorRamMb.Trim(), out var ramMb) ||
            !int.TryParse(EditorMaxPlayers.Trim(), out var maxPlayers))
        {
            EditorError = "Puerto, RAM y jugadores deben ser números enteros.";
            return;
        }

        EditorError = null;
        IsEditorBusy = true;
        EditorProgress = 0;
        EditorStatus = IsEditing ? "Guardando cambios..." : "Creando servidor...";

        try
        {
            if (IsEditing)
            {
                if (SelectedServer is null)
                {
                    EditorError = "No hay un servidor seleccionado.";
                    return;
                }

                if (SelectedServer.IsRunning)
                {
                    EditorError = "Detené el servidor antes de editarlo.";
                    return;
                }

                var server = SelectedServer.Instance;
                server.Name = name;
                server.Port = port;
                server.RamMb = ramMb;
                server.MaxPlayers = maxPlayers;
                server.Motd = EditorMotd.Trim();

                await _servers.UpdateServerAsync(server, CancellationToken.None);
                SelectedServer.RefreshFromInstance();
                IsEditorOpen = false;
                return;
            }

            if (!EditorEulaAccepted)
            {
                EditorError = "Para crear el servidor tenés que aceptar el EULA de Minecraft.";
                return;
            }

            if (EditorSelectedVersion is null || EditorSelectedKind is null)
            {
                EditorError = "Elegí una versión y un tipo de servidor.";
                return;
            }

            var request = new ServerCreateRequest
            {
                Name = name,
                MinecraftVersion = EditorSelectedVersion.Name,
                Kind = EditorSelectedKind.Kind,
                Port = port,
                RamMb = ramMb,
                Motd = EditorMotd.Trim(),
                MaxPlayers = maxPlayers,
                EulaAccepted = true,
            };

            var progress = new Progress<ServerInstallProgress>(update =>
            {
                EditorProgress = update.Percent;
                EditorStatus = update.Message;
            });

            var created = EditorModpackSource is { } modpackSource
                ? await _servers.CreateServerFromModpackAsync(modpackSource, request, progress, CancellationToken.None)
                : await _servers.CreateServerAsync(request, progress, CancellationToken.None);
            var item = new ServerItemViewModel(created, _servers);
            Servers.Add(item);
            SelectedServer = item;
            EditorModpackSource = null;
            IsEditorOpen = false;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"No se pudo guardar el servidor: {ex}");
            EditorError = ex.GetBaseException().Message;
            EditorStatus = "No se pudo completar la operación.";
        }
        finally
        {
            IsEditorBusy = false;
        }
    }

    private async Task LoadEditorVersionsAsync()
    {
        if (IsLoadingVersions)
        {
            return;
        }

        IsLoadingVersions = true;
        EditorError = null;

        try
        {
            var versions = await _minecraft.GetReleaseVersionsAsync(CancellationToken.None);
            EditorVersions.Clear();
            foreach (var version in versions)
            {
                EditorVersions.Add(version);
            }

            _versionsLoaded = true;
            if (!IsEditing)
            {
                EditorSelectedVersion = EditorVersions.FirstOrDefault();
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"No se pudieron cargar versiones para servidores: {ex}");
            EditorError = "No se pudo consultar la lista de versiones de Mojang. Revisá tu conexión.";
            EditorVersions.Clear();
            EditorSelectedVersion = null;
            _versionsLoaded = false;
        }
        finally
        {
            IsLoadingVersions = false;
            OnPropertyChanged(nameof(ShowNoVersionsMessage));
        }
    }

    private void ClearEditor()
    {
        EditorError = null;
        EditorStatus = string.Empty;
        EditorProgress = 0;
        EditorSelectedVersion = null;
        EditorSelectedKind = null;
        EditorModpackSource = null;
        EditorEulaAccepted = false;
    }

    private string BuildUniqueServerName(string baseName)
    {
        var root = (baseName ?? string.Empty).Trim();
        if (root.Length < 2)
        {
            root = "Servidor de modpack";
        }

        root = Truncate(root, 32);
        var candidate = root;
        var suffixNumber = 2;
        while (Servers.Any(server => string.Equals(server.Name, candidate, StringComparison.OrdinalIgnoreCase)))
        {
            var suffix = $" {suffixNumber}";
            candidate = Truncate(root, 32 - suffix.Length) + suffix;
            suffixNumber++;
        }

        return candidate;
    }

    private static string Truncate(string value, int maxLength)
    {
        if (string.IsNullOrEmpty(value) || value.Length <= maxLength)
        {
            return value;
        }

        return value[..maxLength].TrimEnd();
    }

    private int GetNextFreePort()
    {
        var used = Servers.Select(s => s.Instance.Port).ToHashSet();
        for (var port = 25565; port <= 65535; port++)
        {
            if (!used.Contains(port))
            {
                return port;
            }
        }

        return 25565;
    }
}
