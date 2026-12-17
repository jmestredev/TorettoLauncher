using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TorettoLauncher.Services;

namespace TorettoLauncher.ViewModels;

public partial class MainViewModel : ViewModelBase
{
    private readonly AppState _state;
    private readonly AppPreferences _preferences = new();
    private readonly MinecraftService _minecraft = new();
    private readonly InstanceManagerService _instances;
    private readonly ServerManagerService _serverManager;
    private readonly ModrinthService _modrinth;
    private readonly ModpackService _modpacks;
    private readonly ServerSyncClientService _serverSync;
    private readonly CosmeticsService _cosmetics;
    private readonly UpdateService _updateService = new();
    private readonly CancellationTokenSource _updateCancellation = new();
    private UpdateInfo? _pendingUpdate;
    private bool _updateCheckStarted;
    private bool _isShuttingDown;

    public string AppVersion { get; } = "v1.0.2Beta";

    public HomeViewModel Home { get; }
    public PlayViewModel Play { get; }
    public ServersViewModel Servers { get; }
    public ContentViewModel Content { get; }
    public CosmeticsViewModel Cosmetics { get; }
    public TutorialViewModel Tutorial { get; }
    public SettingsViewModel Settings { get; }

    [ObservableProperty]
    public partial ViewModelBase CurrentPage { get; set; } = null!;

    [ObservableProperty]
    public partial string ActiveSection { get; set; } = "home";

    [ObservableProperty]
    public partial bool IsUpdateBannerVisible { get; set; }

    [ObservableProperty]
    public partial string UpdateBannerText { get; set; } = string.Empty;

    public string AccountDisplayName => _state.CurrentAccount?.Name ?? "Agregar cuenta";

    public string AccountInitial => _state.CurrentAccount?.Initial ?? "+";

    public string AccountTypeName => _state.CurrentAccount is null ? "Cuenta offline" : "Sin conexión";

    public bool IsHome => ActiveSection == "home";
    public bool IsPlay => ActiveSection == "play";
    public bool IsServers => ActiveSection == "servers";
    public bool IsContent => ActiveSection == "content";
    public bool IsCosmetics => ActiveSection == "cosmetics";
    public bool IsTutorial => ActiveSection == "tutorial";
    public bool IsSettings => ActiveSection == "settings";

    public MainViewModel() : this(new AppState())
    {
    }

    public MainViewModel(AppState state)
    {
        _state = state;
        _instances = new InstanceManagerService(_minecraft);
        _modrinth = new ModrinthService(_minecraft);
        _modpacks = new ModpackService(_minecraft, _instances);
        _serverManager = new ServerManagerService(_minecraft, _modpacks);
        _serverSync = new ServerSyncClientService(_minecraft, _instances);
        _cosmetics = new CosmeticsService();
        var cosmeticGame = new MinecraftCosmeticsService(state, _cosmetics);
        var yggdrasil = new OfflineYggdrasilService(state, cosmeticGame);
        Home = new HomeViewModel(state, Navigate);
        Play = new PlayViewModel(state, _minecraft, _instances, _serverSync, cosmeticGame, yggdrasil, Navigate);
        var playitTunnels = new PlayitTunnelService(state.DataDirectory);
        Servers = new ServersViewModel(_minecraft, _serverManager, playitTunnels);
        Content = new ContentViewModel(_minecraft, _modrinth, _modpacks, _instances);
        Cosmetics = new CosmeticsViewModel(state, _cosmetics, Navigate);
        Tutorial = new TutorialViewModel(Navigate);
        Settings = new SettingsViewModel(state);

        if (!_preferences.TutorialSeen)
        {
            CurrentPage = Tutorial;
            ActiveSection = "tutorial";
            _preferences.MarkTutorialSeen();
        }
        else
        {
            CurrentPage = Home;
        }

        _state.PropertyChanged += OnStateChanged;
    }

    /// <summary>
    /// Chequea GitHub Releases en segundo plano. Si hay una actualización descargada
    /// y verificada, muestra el banner de la ventana principal.
    /// </summary>
    public async Task CheckForUpdatesAsync()
    {
        if (_updateCheckStarted || _isShuttingDown || !_updateService.IsEnabled)
        {
            return;
        }

        _updateCheckStarted = true;
        try
        {
            var update = await _updateService.CheckForUpdateAsync(_updateCancellation.Token);
            if (update is null || _isShuttingDown)
            {
                return;
            }

            _pendingUpdate = update;
            UpdateBannerText =
                $"Actualización {update.VersionLabel} lista. Se instalará automáticamente al cerrar el launcher.";
            IsUpdateBannerVisible = true;
        }
        catch (OperationCanceledException)
        {
            // El launcher se está cerrando.
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"No se pudo comprobar si hay actualizaciones: {ex}");
        }
    }

    public void StopServersForShutdown()
    {
        Servers.StopAllForShutdown();
        _updateCancellation.Cancel();

        if (_isShuttingDown)
        {
            return;
        }

        _isShuttingDown = true;
        var pendingUpdate = _pendingUpdate;
        _pendingUpdate = null;
        if (pendingUpdate is null)
        {
            return;
        }

        try
        {
            if (!_updateService.TryStartInstaller(pendingUpdate))
            {
                Debug.WriteLine("No se pudo lanzar el instalador de la actualización.");
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"No se pudo lanzar el instalador de la actualización: {ex}");
        }
    }

    private void OnStateChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppState.CurrentAccount))
        {
            OnPropertyChanged(nameof(AccountDisplayName));
            OnPropertyChanged(nameof(AccountInitial));
            OnPropertyChanged(nameof(AccountTypeName));
        }
    }

    partial void OnActiveSectionChanged(string value)
    {
        OnPropertyChanged(nameof(IsHome));
        OnPropertyChanged(nameof(IsPlay));
        OnPropertyChanged(nameof(IsServers));
        OnPropertyChanged(nameof(IsContent));
        OnPropertyChanged(nameof(IsCosmetics));
        OnPropertyChanged(nameof(IsTutorial));
        OnPropertyChanged(nameof(IsSettings));
    }

    [RelayCommand]
    private void Navigate(string? section)
    {
        if (string.IsNullOrWhiteSpace(section))
        {
            return;
        }

        switch (section.Trim().ToLowerInvariant())
        {
            case "home":
                CurrentPage = Home;
                ActiveSection = "home";
                break;
            case "play":
                CurrentPage = Play;
                ActiveSection = "play";
                _ = Play.InitializeAsync();
                break;
            case "servers":
                CurrentPage = Servers;
                ActiveSection = "servers";
                Servers.RefreshInstalledModpacks();
                break;
            case "content":
                CurrentPage = Content;
                ActiveSection = "content";
                Content.RefreshTargets();
                break;
            case "cosmetics":
                CurrentPage = Cosmetics;
                ActiveSection = "cosmetics";
                _ = Cosmetics.EnsureCatalogAsync();
                break;
            case "tutorial":
                CurrentPage = Tutorial;
                ActiveSection = "tutorial";
                break;
            case "settings":
                CurrentPage = Settings;
                ActiveSection = "settings";
                break;
        }
    }
}
