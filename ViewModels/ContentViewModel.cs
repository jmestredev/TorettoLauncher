using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TorettoLauncher.Models;
using TorettoLauncher.Services;

namespace TorettoLauncher.ViewModels;

public partial class ContentViewModel : ViewModelBase
{
    private const int CatalogPageSize = 48;
    private static readonly CultureInfo CatalogNumberCulture = CultureInfo.GetCultureInfo("es-AR");

    private readonly MinecraftService _minecraft;
    private readonly ModrinthService _modrinth;
    private readonly ModpackService _modpacks;
    private readonly InstanceManagerService _instances;
    private readonly HashSet<string> _catalogProjectIds = new(StringComparer.Ordinal);

    private CancellationTokenSource? _searchCts;
    private CancellationTokenSource? _catalogCts;
    private CancellationTokenSource? _catalogImageCts;
    private CancellationTokenSource? _detailCts;
    private CancellationTokenSource? _detailHeroCts;
    private string? _catalogLoadingKey;
    private string? _catalogLoadedKey;
    private int _catalogNextOffset;
    private bool _catalogHasMore;
    private ContentCardViewModel? _detailCard;

    public ObservableCollection<ClientTarget> Targets { get; } = [];
    public ObservableCollection<ContentCardViewModel> Catalog { get; } = [];
    public ObservableCollection<ContentCardViewModel> Results { get; } = [];
    public ObservableCollection<InstalledContentItem> InstalledContent { get; } = [];

    [ObservableProperty]
    public partial ClientTarget? SelectedTarget { get; set; }

    [ObservableProperty]
    public partial ContentKind SelectedKind { get; set; } = ContentKind.Mods;

    [ObservableProperty]
    public partial string SearchQuery { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial bool HasSearched { get; set; }

    [ObservableProperty]
    public partial string StatusMessage { get; set; } = "Elegí una versión y buscá contenido en Modrinth.";

    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    [ObservableProperty]
    public partial bool IsCatalogBusy { get; set; }

    [ObservableProperty]
    public partial bool IsCatalogLoadingMore { get; set; }

    [ObservableProperty]
    public partial int CatalogTotalHits { get; set; }

    [ObservableProperty]
    public partial string CatalogSort { get; set; } = "downloads";

    [ObservableProperty]
    public partial string? CatalogErrorMessage { get; set; }

    [ObservableProperty]
    public partial ContentDetailViewModel? SelectedDetail { get; set; }

    [ObservableProperty]
    public partial bool IsDetailOpen { get; set; }

    public bool IsModsActive => SelectedKind == ContentKind.Mods;
    public bool IsResourcePacksActive => SelectedKind == ContentKind.ResourcePacks;
    public bool IsShadersActive => SelectedKind == ContentKind.Shaders;
    public bool IsModPacksActive => SelectedKind == ContentKind.ModPacks;
    public bool IsTargetRelevant => SelectedKind != ContentKind.ModPacks;
    public bool CanChangeContext => !IsBusy;
    public bool CanBrowseCatalog => SelectedKind == ContentKind.ModPacks ||
                                    (SelectedTarget is { HasKnownMinecraftVersion: true } target &&
                                     (SelectedKind != ContentKind.Mods || target.SupportsMods));
    public bool CanSearch => !IsBusy && CanBrowseCatalog;
    public bool CanInstall => CanSearch;
    public bool HasResults => Results.Count > 0;
    public bool HasNoResults => HasSearched && !HasResults && !IsBusy;
    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);
    public bool HasNoTargets => Targets.Count == 0;
    public bool IsCatalogNotBusy => !IsCatalogBusy;
    public bool IsCatalogInitialLoading => IsCatalogBusy && !IsCatalogLoadingMore;
    public bool IsCatalogDownloadsSort => CatalogSort == "downloads";
    public bool IsCatalogNewestSort => CatalogSort == "newest";
    public bool IsCatalogUpdatedSort => CatalogSort == "updated";
    public bool HasCatalogError => !string.IsNullOrWhiteSpace(CatalogErrorMessage);
    public bool HasCatalogItems => Catalog.Count > 0;
    public bool HasMoreCatalog => _catalogHasMore && HasCatalogItems;
    public bool CanLoadMoreCatalog => ShowCatalogSection &&
                                      HasMoreCatalog &&
                                      !IsBusy &&
                                      !IsCatalogBusy &&
                                      !IsCatalogLoadingMore;
    public bool HasCatalogReachedEnd => ShowCatalogSection &&
                                        HasCatalogItems &&
                                        !_catalogHasMore &&
                                        !IsCatalogBusy;
    public bool ShowCatalogFooter => ShowCatalogSection && HasCatalogItems;
    public bool ShowCatalogSection => !HasSearched && CanBrowseCatalog;
    public bool ShowCatalogEmpty => ShowCatalogSection && !IsCatalogBusy && !HasCatalogItems && !HasCatalogError;
    public bool IsSearchActive => HasSearched;
    public bool IsNotBusy => !IsBusy;
    public string CatalogCountText
    {
        get
        {
            if (Catalog.Count == 0)
            {
                return string.Empty;
            }

            var total = Math.Max(CatalogTotalHits, Catalog.Count);
            return $"Mostrando {Catalog.Count.ToString("N0", CatalogNumberCulture)} de {total.ToString("N0", CatalogNumberCulture)} resultados.";
        }
    }
    public string CatalogErrorTitle => HasCatalogItems
        ? "No se pudieron cargar más resultados"
        : "No se pudo cargar el catálogo";
    public string CatalogSubtitle
    {
        get
        {
            if (SelectedKind == ContentKind.ModPacks)
            {
                return "Todos los modpacks publicados en Modrinth; cada uno crea su propia instancia.";
            }

            if (SelectedTarget is not { } target || !target.HasKnownMinecraftVersion)
            {
                return "Elegí un destino compatible para explorar todo el catálogo.";
            }

            return SelectedKind switch
            {
                ContentKind.Mods => $"Todos los mods compatibles con {target.Label}.",
                ContentKind.ResourcePacks => $"Todos los paquetes de texturas compatibles con {target.Label}.",
                ContentKind.Shaders => $"Todos los shaders compatibles con {target.Label}.",
                _ => string.Empty,
            };
        }
    }
    public bool ShowInstalledContentSection => IsTargetRelevant && SelectedTarget is not null;
    public bool HasInstalledContent => InstalledContent.Count > 0;
    public bool HasNoInstalledContent => ShowInstalledContentSection && !HasInstalledContent;
    public bool CanManageContent => !IsBusy;

    public string KindDescription => SelectedKind switch
    {
        ContentKind.Mods =>
            "Los mods se descargan en la carpeta de la instancia seleccionada. Si elegís una versión global, van a .minecraft/mods. Las dependencias requeridas se instalan solas.",
        ContentKind.ResourcePacks =>
            "Los packs de texturas se descargan en la instancia o versión seleccionada. Después se activan desde Opciones → Paquetes de recursos.",
        ContentKind.Shaders =>
            "Los shaders se descargan en la instancia o versión seleccionada y se activan con Iris u Oculus.",
        ContentKind.ModPacks =>
            "Los modpacks crean una instancia propia con su versión, loader y mods. No se mezclan con tus otras instancias.",
        _ => string.Empty,
    };

    public string RequirementMessage
    {
        get
        {
            if (SelectedKind == ContentKind.ModPacks)
            {
                return string.Empty;
            }

            if (Targets.Count == 0)
            {
                return "No hay instancias ni versiones instaladas con una versión de Minecraft reconocida. Descargá una o importá un modpack en Jugar.";
            }

            if (SelectedTarget is null)
            {
                return "Elegí una versión para buscar contenido compatible.";
            }

            if (SelectedKind == ContentKind.Mods && !SelectedTarget.SupportsMods)
            {
                return "Para mods necesitás una instancia Fabric, Quilt, Forge o NeoForge. Podés instalar Fabric en Jugar.";
            }

            if (SelectedKind == ContentKind.Shaders && !SelectedTarget.HasIris)
            {
                return "La instancia elegida no tiene Iris. Los shaders se descargan, pero para verlos necesitás Iris u Oculus.";
            }

            return string.Empty;
        }
    }

    public bool HasRequirementMessage => !string.IsNullOrEmpty(RequirementMessage);

    public ContentViewModel(
        MinecraftService minecraft,
        ModrinthService modrinth,
        ModpackService modpacks,
        InstanceManagerService instances)
    {
        _minecraft = minecraft;
        _modrinth = modrinth;
        _modpacks = modpacks;
        _instances = instances;

        Catalog.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasCatalogItems));
            NotifyCatalogPaginationChanged();
        };
        Results.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasResults));
            OnPropertyChanged(nameof(HasNoResults));
        };
    }

    public void RefreshTargets()
    {
        CloseDetailInternal();
        var globalTargets = _minecraft.GetClientTargets()
            .Where(t => t.HasKnownMinecraftVersion)
            .ToList();
        var instanceTargets = _instances.GetInstances()
            .Select(instance =>
            {
                var matchingProfile = globalTargets.FirstOrDefault(t =>
                    string.Equals(t.VersionName, instance.VersionId, StringComparison.OrdinalIgnoreCase));
                return new ClientTarget(
                    instance.VersionId,
                    instance.MinecraftVersion,
                    instance.Loader,
                    matchingProfile?.HasIris ?? false)
                {
                    InstanceId = instance.Id,
                    InstanceName = instance.Name,
                    InstallDirectory = _instances.GetInstanceDirectory(instance.Id),
                };
            })
            .ToList();
        var targets = instanceTargets
            .Concat(globalTargets)
            .OrderByDescending(t => t.IsInstance)
            .ThenByDescending(t => t.SupportsMods)
            .ThenByDescending(t => t.IsLoaderProfile)
            .ThenByDescending(t => t.MinecraftVersion, StringComparer.OrdinalIgnoreCase)
            .ThenByDescending(t => t.VersionName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var selectedKey = SelectedTarget?.TargetKey;
        Targets.Clear();
        foreach (var target in targets)
        {
            Targets.Add(target);
        }

        var next = Targets.FirstOrDefault(t => t.TargetKey == selectedKey);
        next ??= Targets.FirstOrDefault(t => IsPreferredForKind(t, SelectedKind));
        next ??= Targets.FirstOrDefault();
        if (!Equals(SelectedTarget, next))
        {
            SelectedTarget = next;
        }

        OnPropertyChanged(nameof(HasNoTargets));
        OnPropertyChanged(nameof(RequirementMessage));
        OnPropertyChanged(nameof(HasRequirementMessage));
        NotifyCatalogContextChanged();
        RefreshInstalledContent();
        _ = EnsureCatalogAsync();
    }

    [RelayCommand]
    private void ReloadTargets()
    {
        RefreshTargets();
    }

    [RelayCommand]
    private void SelectKind(string? kind)
    {
        var next = kind?.Trim().ToLowerInvariant() switch
        {
            "resourcepacks" => ContentKind.ResourcePacks,
            "shaders" => ContentKind.Shaders,
            "modpacks" => ContentKind.ModPacks,
            _ => ContentKind.Mods,
        };

        if (SelectedKind != next)
        {
            SelectedKind = next;
        }

        var needsBetterTarget = next switch
        {
            ContentKind.Mods => SelectedTarget is not { SupportsMods: true },
            ContentKind.Shaders => SelectedTarget is not { HasIris: true },
            ContentKind.ResourcePacks => SelectedTarget is null,
            _ => false,
        };

        if (needsBetterTarget)
        {
            var preferred = Targets.FirstOrDefault(t => IsPreferredForKind(t, next));
            if (preferred is not null)
            {
                SelectedTarget = preferred;
            }
        }
    }

    [RelayCommand]
    private void SelectCatalogSort(string? sort)
    {
        if (IsBusy || IsCatalogBusy)
        {
            return;
        }

        var next = sort?.Trim().ToLowerInvariant() switch
        {
            "newest" => "newest",
            "updated" => "updated",
            _ => "downloads",
        };

        if (!string.Equals(CatalogSort, next, StringComparison.Ordinal))
        {
            CatalogSort = next;
        }
    }

    [RelayCommand]
    private async Task SearchAsync()
    {
        if (!CanSearch)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(SearchQuery))
        {
            ShowCatalog();
            return;
        }

        CloseDetailInternal();
        _searchCts?.Cancel();
        var cts = new CancellationTokenSource();
        _searchCts = cts;
        var token = cts.Token;

        IsBusy = true;
        ErrorMessage = null;
        Results.Clear();
        HasSearched = true;
        StatusMessage = SelectedKind == ContentKind.ModPacks
            ? "Buscando modpacks en Modrinth..."
            : $"Buscando en Modrinth para {SelectedTarget?.Label}...";
        OnPropertyChanged(nameof(HasResults));
        OnPropertyChanged(nameof(HasNoResults));
        OnPropertyChanged(nameof(IsSearchActive));
        OnPropertyChanged(nameof(ShowCatalogSection));

        try
        {
            var items = await _modrinth.SearchAsync(SearchQuery, SelectedKind, SelectedTarget, token);
            if (token.IsCancellationRequested)
            {
                return;
            }

            var cards = items
                .Select(item => new ContentCardViewModel(item))
                .ToList();
            Results.Clear();
            foreach (var card in cards)
            {
                Results.Add(card);
            }

            _ = LoadCardImagesAsync(cards, token);

            if (items.Count == 0)
            {
                StatusMessage = "No se encontraron resultados.";
            }
            else if (SelectedKind == ContentKind.ModPacks)
            {
                StatusMessage = $"{items.Count} modpacks encontrados.";
            }
            else
            {
                StatusMessage = $"{items.Count} resultado(s) para {SelectedTarget?.Label}.";
            }
        }
        catch (OperationCanceledException)
        {
            // La búsqueda fue reemplazada o el contexto cambió.
        }
        catch (Exception ex)
        {
            if (!token.IsCancellationRequested)
            {
                ErrorMessage = $"No se pudo buscar en Modrinth: {ex.GetBaseException().Message}";
                StatusMessage = "La búsqueda no se completó.";
            }
        }
        finally
        {
            if (ReferenceEquals(_searchCts, cts))
            {
                IsBusy = false;
            }

            OnPropertyChanged(nameof(HasResults));
            OnPropertyChanged(nameof(HasNoResults));
        }
    }

    [RelayCommand]
    private void ShowCatalog()
    {
        if (IsBusy)
        {
            return;
        }

        CloseDetailInternal();
        _searchCts?.Cancel();
        Results.Clear();
        SearchQuery = string.Empty;
        HasSearched = false;
        ErrorMessage = null;
        _ = EnsureCatalogAsync();
    }

    [RelayCommand]
    private Task RefreshCatalogAsync()
    {
        if (IsBusy || IsCatalogBusy || !CanBrowseCatalog)
        {
            return Task.CompletedTask;
        }

        return LoadCatalogAsync();
    }

    [RelayCommand]
    private Task RetryCatalogAsync()
    {
        if (IsBusy || IsCatalogBusy)
        {
            return Task.CompletedTask;
        }

        return Catalog.Count > 0 && _catalogHasMore
            ? LoadMoreCatalogAsync()
            : LoadCatalogAsync();
    }

    [RelayCommand]
    private Task LoadMoreCatalogAsync()
    {
        if (IsBusy ||
            IsCatalogBusy ||
            IsCatalogLoadingMore ||
            !CanBrowseCatalog ||
            HasSearched ||
            !_catalogHasMore ||
            !HasCatalogItems)
        {
            return Task.CompletedTask;
        }

        return LoadMoreCatalogCoreAsync();
    }

    private void NotifyCatalogContextChanged()
    {
        OnPropertyChanged(nameof(CanBrowseCatalog));
        OnPropertyChanged(nameof(CanSearch));
        OnPropertyChanged(nameof(CanInstall));
        OnPropertyChanged(nameof(ShowCatalogSection));
        OnPropertyChanged(nameof(CatalogSubtitle));
        OnPropertyChanged(nameof(RequirementMessage));
        OnPropertyChanged(nameof(HasRequirementMessage));
        NotifyCatalogPaginationChanged();
    }

    private void NotifyCatalogPaginationChanged()
    {
        OnPropertyChanged(nameof(CatalogCountText));
        OnPropertyChanged(nameof(HasMoreCatalog));
        OnPropertyChanged(nameof(CanLoadMoreCatalog));
        OnPropertyChanged(nameof(HasCatalogReachedEnd));
        OnPropertyChanged(nameof(ShowCatalogFooter));
        OnPropertyChanged(nameof(ShowCatalogEmpty));
        OnPropertyChanged(nameof(IsCatalogInitialLoading));
        OnPropertyChanged(nameof(CatalogErrorTitle));
    }

    private string GetCatalogKey()
    {
        var sort = string.IsNullOrWhiteSpace(CatalogSort) ? "downloads" : CatalogSort;
        if (SelectedKind == ContentKind.ModPacks)
        {
            return $"modpacks:{sort}";
        }

        if (SelectedTarget is not { HasKnownMinecraftVersion: true } target)
        {
            return $"{SelectedKind}:invalid:{sort}";
        }

        return SelectedKind == ContentKind.Mods
            ? $"mods:{target.MinecraftVersion}:{target.ModrinthLoader}:{sort}"
            : $"{SelectedKind}:{target.MinecraftVersion}:{sort}";
    }

    private Task EnsureCatalogAsync()
    {
        if (!CanBrowseCatalog)
        {
            return Task.CompletedTask;
        }

        var key = GetCatalogKey();
        if (string.Equals(_catalogLoadedKey, key, StringComparison.Ordinal) ||
            string.Equals(_catalogLoadingKey, key, StringComparison.Ordinal))
        {
            return Task.CompletedTask;
        }

        return LoadCatalogAsync();
    }

    private void CancelCatalogLoad()
    {
        var cts = _catalogCts;
        _catalogCts = null;
        _catalogLoadingKey = null;
        cts?.Cancel();
        IsCatalogLoadingMore = false;
        IsCatalogBusy = false;
    }

    private void ResetCatalogForContextChange()
    {
        CancelCatalogLoad();
        var imageCts = _catalogImageCts;
        _catalogImageCts = null;
        imageCts?.Cancel();
        _catalogLoadedKey = null;
        _catalogProjectIds.Clear();
        _catalogNextOffset = 0;
        _catalogHasMore = false;
        CatalogTotalHits = 0;
        Catalog.Clear();
        CatalogErrorMessage = null;
        NotifyCatalogPaginationChanged();
    }

    private async Task LoadCatalogAsync()
    {
        if (!CanBrowseCatalog)
        {
            CancelCatalogLoad();
            return;
        }

        _catalogCts?.Cancel();
        var cts = new CancellationTokenSource();
        _catalogCts = cts;
        var token = cts.Token;

        var previousImageCts = _catalogImageCts;
        previousImageCts?.Cancel();
        var imageCts = new CancellationTokenSource();
        _catalogImageCts = imageCts;
        var imageToken = imageCts.Token;
        var contextKey = GetCatalogKey();

        _catalogLoadingKey = contextKey;
        _catalogLoadedKey = null;
        _catalogProjectIds.Clear();
        _catalogNextOffset = 0;
        _catalogHasMore = false;
        CatalogTotalHits = 0;
        Catalog.Clear();
        CatalogErrorMessage = null;
        IsCatalogLoadingMore = false;
        IsCatalogBusy = true;
        NotifyCatalogPaginationChanged();

        try
        {
            var page = await _modrinth.BrowsePageAsync(
                SelectedKind,
                SelectedTarget,
                CatalogPageSize,
                offset: 0,
                CatalogSort,
                token);
            if (token.IsCancellationRequested)
            {
                return;
            }

            var cards = AddCatalogItems(page.Items);
            _catalogNextOffset = page.Offset + page.Limit;
            _catalogHasMore = page.Items.Count > 0 && _catalogNextOffset < page.TotalHits;
            CatalogTotalHits = page.TotalHits;
            _catalogLoadingKey = null;
            _catalogLoadedKey = contextKey;
            _ = LoadCardImagesAsync(cards, imageToken);
            NotifyCatalogPaginationChanged();
        }
        catch (OperationCanceledException)
        {
            // El catálogo fue reemplazado por un contexto nuevo o una recarga.
        }
        catch (Exception ex)
        {
            if (!token.IsCancellationRequested)
            {
                _catalogLoadingKey = null;
                _catalogLoadedKey = null;
                _catalogHasMore = false;
                CatalogTotalHits = 0;
                _catalogProjectIds.Clear();
                Catalog.Clear();
                CatalogErrorMessage = $"No se pudo cargar el catálogo: {ex.GetBaseException().Message}";
                NotifyCatalogPaginationChanged();
            }
        }
        finally
        {
            if (ReferenceEquals(_catalogCts, cts))
            {
                IsCatalogBusy = false;
                IsCatalogLoadingMore = false;
                NotifyCatalogPaginationChanged();
            }
        }
    }

    private async Task LoadMoreCatalogCoreAsync()
    {
        if (!CanBrowseCatalog || HasSearched || !_catalogHasMore || !HasCatalogItems)
        {
            return;
        }

        _catalogCts?.Cancel();
        var cts = new CancellationTokenSource();
        _catalogCts = cts;
        var token = cts.Token;
        var contextKey = GetCatalogKey();
        var offset = _catalogNextOffset;
        var imageToken = _catalogImageCts?.Token ?? CancellationToken.None;

        CatalogErrorMessage = null;
        IsCatalogBusy = true;
        IsCatalogLoadingMore = true;
        NotifyCatalogPaginationChanged();

        try
        {
            var page = await _modrinth.BrowsePageAsync(
                SelectedKind,
                SelectedTarget,
                CatalogPageSize,
                offset,
                CatalogSort,
                token);
            if (token.IsCancellationRequested)
            {
                return;
            }

            var cards = AddCatalogItems(page.Items);
            _catalogNextOffset = page.Offset + page.Limit;
            _catalogHasMore = page.Items.Count > 0 && _catalogNextOffset < page.TotalHits;
            CatalogTotalHits = page.TotalHits;
            _catalogLoadedKey = contextKey;
            _ = LoadCardImagesAsync(cards, imageToken);
            NotifyCatalogPaginationChanged();
        }
        catch (OperationCanceledException)
        {
            // Se recargó el catálogo o cambió el contexto mientras se pedía la página.
        }
        catch (Exception ex)
        {
            if (!token.IsCancellationRequested)
            {
                CatalogErrorMessage = $"No se pudieron cargar más resultados: {ex.GetBaseException().Message}";
                NotifyCatalogPaginationChanged();
            }
        }
        finally
        {
            if (ReferenceEquals(_catalogCts, cts))
            {
                IsCatalogBusy = false;
                IsCatalogLoadingMore = false;
                NotifyCatalogPaginationChanged();
            }
        }
    }

    private List<ContentCardViewModel> AddCatalogItems(IEnumerable<ContentSearchItem> items)
    {
        var cards = new List<ContentCardViewModel>();
        foreach (var item in items)
        {
            if (!_catalogProjectIds.Add(item.ProjectId))
            {
                continue;
            }

            var card = new ContentCardViewModel(item);
            Catalog.Add(card);
            cards.Add(card);
        }

        return cards;
    }

    private async Task LoadCardImagesAsync(
        IReadOnlyList<ContentCardViewModel> cards,
        CancellationToken cancellationToken)
    {
        try
        {
            await Task.WhenAll(cards.Select(card => LoadCardImageAsync(card, cancellationToken)));
        }
        catch (OperationCanceledException)
        {
            // Las imágenes del catálogo anterior ya no son necesarias.
        }
    }

    private async Task LoadCardImageAsync(ContentCardViewModel card, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(card.IconUrl) || cancellationToken.IsCancellationRequested)
        {
            return;
        }

        try
        {
            var bytes = await _modrinth.GetImageBytesAsync(card.IconUrl, cancellationToken);
            if (bytes is null || cancellationToken.IsCancellationRequested)
            {
                return;
            }

            var bitmap = await DecodeBitmapAsync(bytes, cancellationToken);
            if (bitmap is not null && !cancellationToken.IsCancellationRequested)
            {
                card.Icon = bitmap;
            }
        }
        catch (OperationCanceledException)
        {
            // La tarjeta ya no está visible.
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"No se pudo cargar la miniatura de {card.Title}: {ex}");
        }
    }

    private static async Task<Bitmap?> DecodeBitmapAsync(
        byte[]? bytes,
        CancellationToken cancellationToken)
    {
        if (bytes is null || bytes.Length == 0)
        {
            return null;
        }

        return await Task.Run(() =>
        {
            try
            {
                using var stream = new MemoryStream(bytes);
                return new Bitmap(stream);
            }
            catch
            {
                return null;
            }
        }, cancellationToken);
    }

    [RelayCommand]
    private async Task InstallAsync(ContentSearchItem? project)
    {
        if (project is null || !CanInstall)
        {
            return;
        }

        if (SelectedKind != ContentKind.ModPacks && SelectedTarget is null)
        {
            return;
        }

        IsBusy = true;
        ErrorMessage = null;
        StatusMessage = $"Preparando {project.Title}...";

        try
        {
            var progress = new Progress<string>(message =>
            {
                if (IsBusy)
                {
                    StatusMessage = message;
                }
            });

            if (SelectedKind == ContentKind.ModPacks)
            {
                var result = await _modpacks.InstallAsync(project, progress, CancellationToken.None);
                StatusMessage = $"Modpack instalado: {result.Name}. La instancia está lista en Jugar.";
            }
            else if (SelectedTarget is { } target)
            {
                var result = await _modrinth.InstallAsync(
                    project,
                    SelectedKind,
                    target,
                    progress,
                    CancellationToken.None);
                RefreshInstalledContent();

                var installed = string.Join(", ", result.InstalledFiles);
                StatusMessage = result.Projects <= 1
                    ? $"Instalado: {installed}."
                    : $"Instalados {result.Projects} archivos: {installed}.";
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = $"No se pudo instalar {project.Title}: {ex.GetBaseException().Message}";
            StatusMessage = "La instalación no se completó.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task ImportLocalModpackAsync(string path)
    {
        if (IsBusy || string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        IsBusy = true;
        ErrorMessage = null;
        StatusMessage = "Analizando modpack local...";

        try
        {
            var progress = new Progress<string>(message =>
            {
                if (IsBusy)
                {
                    StatusMessage = message;
                }
            });
            var result = await _modpacks.InstallLocalAsync(path, progress, CancellationToken.None);
            SelectedKind = ContentKind.ModPacks;
            StatusMessage = $"Modpack importado: {result.Name}. La instancia está lista en Jugar.";
        }
        catch (Exception ex)
        {
            ErrorMessage = "No se pudo importar el modpack: " + ex.GetBaseException().Message;
            StatusMessage = "La importación no se completó.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task OpenDetailAsync(ContentCardViewModel? card)
    {
        if (card is null || IsBusy)
        {
            return;
        }

        CloseDetailInternal();
        var cts = new CancellationTokenSource();
        var token = cts.Token;
        _detailCts = cts;
        _detailCard = card;
        ErrorMessage = null;
        StatusMessage = SelectedKind == ContentKind.ModPacks
            ? "Usá Instalar para crear una instancia aislada con el modpack."
            : SelectedTarget is null
                ? "Elegí un destino compatible para instalar el proyecto."
                : "Usá Instalar para descargar la última versión compatible con el destino.";

        var detail = new ContentDetailViewModel(card.Project);
        SelectedDetail = detail;
        IsDetailOpen = true;

        try
        {
            var info = await _modrinth.GetProjectAsync(card.Project.ProjectId, token);
            if (token.IsCancellationRequested || !ReferenceEquals(SelectedDetail, detail))
            {
                return;
            }

            detail.ApplyProject(info, SelectedKind, SelectedTarget);
            _ = LoadDetailImagesAsync(detail, token);
        }
        catch (OperationCanceledException)
        {
            // Se cerró el detalle o se abrió otro proyecto.
        }
        catch (Exception ex)
        {
            if (!token.IsCancellationRequested && ReferenceEquals(SelectedDetail, detail))
            {
                detail.SetLoadingError($"No se pudo cargar el detalle: {ex.GetBaseException().Message}");
            }
        }
    }

    [RelayCommand]
    private void CloseDetail()
    {
        CloseDetailInternal();
    }

    [RelayCommand]
    private async Task RetryDetailAsync()
    {
        var card = _detailCard;
        if (card is not null)
        {
            await OpenDetailAsync(card);
        }
    }

    [RelayCommand]
    private async Task SelectGalleryImageAsync(ContentGalleryItemViewModel? item)
    {
        if (item is null || SelectedDetail is not { } detail || !detail.Gallery.Contains(item))
        {
            return;
        }

        await SelectGalleryImageCoreAsync(
            detail,
            item,
            _detailCts?.Token ?? CancellationToken.None);
    }

    private void CloseDetailInternal()
    {
        var detailCts = _detailCts;
        _detailCts = null;
        detailCts?.Cancel();

        var heroCts = _detailHeroCts;
        _detailHeroCts = null;
        heroCts?.Cancel();

        _detailCard = null;
        SelectedDetail = null;
        IsDetailOpen = false;
    }

    private async Task LoadDetailImagesAsync(
        ContentDetailViewModel detail,
        CancellationToken cancellationToken)
    {
        try
        {
            var heroTask = detail.SelectedGallery is { } first
                ? SelectGalleryImageCoreAsync(detail, first, cancellationToken)
                : Task.CompletedTask;
            var thumbnailsTask = LoadGalleryThumbnailsAsync(detail, cancellationToken);
            await Task.WhenAll(heroTask, thumbnailsTask);
        }
        catch (OperationCanceledException)
        {
            // El modal se cerró o cambió de proyecto.
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"No se pudieron cargar las imágenes del detalle: {ex}");
        }
    }

    private async Task SelectGalleryImageCoreAsync(
        ContentDetailViewModel detail,
        ContentGalleryItemViewModel item,
        CancellationToken cancellationToken)
    {
        if (!ReferenceEquals(SelectedDetail, detail))
        {
            return;
        }

        foreach (var galleryItem in detail.Gallery)
        {
            galleryItem.IsSelected = ReferenceEquals(galleryItem, item);
        }

        detail.SelectedGallery = item;
        _detailHeroCts?.Cancel();
        _detailHeroCts = null;

        if (item.LargeImage is not null)
        {
            detail.HeroImage = item.LargeImage;
            detail.IsHeroImageLoading = false;
            return;
        }

        if (item.Thumbnail is not null)
        {
            detail.HeroImage = item.Thumbnail;
        }

        if (string.IsNullOrWhiteSpace(item.LargeUrl))
        {
            detail.IsHeroImageLoading = false;
            return;
        }

        var heroCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _detailHeroCts = heroCts;
        detail.IsHeroImageLoading = true;
        try
        {
            var bytes = await _modrinth.GetImageBytesAsync(item.LargeUrl, heroCts.Token);
            if (heroCts.Token.IsCancellationRequested ||
                !ReferenceEquals(SelectedDetail, detail) ||
                !ReferenceEquals(detail.SelectedGallery, item))
            {
                return;
            }

            var bitmap = await DecodeBitmapAsync(bytes, heroCts.Token);
            if (bitmap is null || !ReferenceEquals(SelectedDetail, detail))
            {
                return;
            }

            item.LargeImage = bitmap;
            if (ReferenceEquals(detail.SelectedGallery, item))
            {
                detail.HeroImage = bitmap;
            }
        }
        catch (OperationCanceledException)
        {
            // Se seleccionó otra imagen o se cerró el modal.
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"No se pudo cargar la imagen grande de {item.Title ?? "la galería"}: {ex}");
        }
        finally
        {
            if (ReferenceEquals(_detailHeroCts, heroCts))
            {
                _detailHeroCts = null;
                detail.IsHeroImageLoading = false;
            }

            heroCts.Dispose();
        }
    }

    private async Task LoadGalleryThumbnailsAsync(
        ContentDetailViewModel detail,
        CancellationToken cancellationToken)
    {
        try
        {
            await Task.WhenAll(detail.Gallery.Select(item =>
                LoadGalleryThumbnailAsync(detail, item, cancellationToken)));
        }
        catch (OperationCanceledException)
        {
            // Las miniaturas de la galería ya no son necesarias.
        }
    }

    private async Task LoadGalleryThumbnailAsync(
        ContentDetailViewModel detail,
        ContentGalleryItemViewModel item,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(item.ThumbnailUrl) || cancellationToken.IsCancellationRequested)
        {
            return;
        }

        try
        {
            var bytes = await _modrinth.GetImageBytesAsync(item.ThumbnailUrl, cancellationToken);
            if (bytes is null || cancellationToken.IsCancellationRequested)
            {
                return;
            }

            var bitmap = await DecodeBitmapAsync(bytes, cancellationToken);
            if (bitmap is null || cancellationToken.IsCancellationRequested)
            {
                return;
            }

            if (!ReferenceEquals(SelectedDetail, detail))
            {
                return;
            }

            item.Thumbnail = bitmap;
            if (ReferenceEquals(detail.SelectedGallery, item) &&
                detail.HeroImage is null &&
                item.LargeImage is null)
            {
                detail.HeroImage = bitmap;
            }
        }
        catch (OperationCanceledException)
        {
            // Se cerró el detalle o cambió el proyecto.
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"No se pudo cargar una miniatura de la galería: {ex}");
        }
    }

    partial void OnSelectedTargetChanged(ClientTarget? value)
    {
        ClearResultsForContextChange();
        NotifyCatalogContextChanged();
        RefreshInstalledContent();
        if (!IsBusy)
        {
            StatusMessage = HasRequirementMessage
                ? RequirementMessage
                : "Listo para buscar contenido en Modrinth.";
        }

        _ = EnsureCatalogAsync();
    }

    partial void OnSelectedKindChanged(ContentKind value)
    {
        ClearResultsForContextChange();
        OnPropertyChanged(nameof(IsModsActive));
        OnPropertyChanged(nameof(IsResourcePacksActive));
        OnPropertyChanged(nameof(IsShadersActive));
        OnPropertyChanged(nameof(IsModPacksActive));
        OnPropertyChanged(nameof(IsTargetRelevant));
        OnPropertyChanged(nameof(KindDescription));
        NotifyCatalogContextChanged();
        RefreshInstalledContent();
        if (!IsBusy)
        {
            StatusMessage = HasRequirementMessage
                ? RequirementMessage
                : "Listo para buscar contenido en Modrinth.";
        }

        _ = EnsureCatalogAsync();
    }

    partial void OnIsBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(CanChangeContext));
        OnPropertyChanged(nameof(CanSearch));
        OnPropertyChanged(nameof(CanInstall));
        OnPropertyChanged(nameof(CanManageContent));
        OnPropertyChanged(nameof(HasNoResults));
        OnPropertyChanged(nameof(IsNotBusy));
        OnPropertyChanged(nameof(CanLoadMoreCatalog));
    }

    partial void OnIsCatalogBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(IsCatalogNotBusy));
        NotifyCatalogPaginationChanged();
    }

    partial void OnIsCatalogLoadingMoreChanged(bool value)
    {
        NotifyCatalogPaginationChanged();
    }

    partial void OnCatalogTotalHitsChanged(int value)
    {
        NotifyCatalogPaginationChanged();
    }

    partial void OnCatalogErrorMessageChanged(string? value)
    {
        OnPropertyChanged(nameof(HasCatalogError));
        NotifyCatalogPaginationChanged();
    }

    partial void OnCatalogSortChanged(string value)
    {
        OnPropertyChanged(nameof(IsCatalogDownloadsSort));
        OnPropertyChanged(nameof(IsCatalogNewestSort));
        OnPropertyChanged(nameof(IsCatalogUpdatedSort));
        if (!HasSearched && !IsBusy)
        {
            _ = EnsureCatalogAsync();
        }
    }

    private void RefreshInstalledContent()
    {
        InstalledContent.Clear();
        if (ShowInstalledContentSection && SelectedTarget is { } target)
        {
            foreach (var entry in _modrinth.GetInstalledContent(target, SelectedKind))
            {
                InstalledContent.Add(entry);
            }
        }

        OnPropertyChanged(nameof(HasInstalledContent));
        OnPropertyChanged(nameof(HasNoInstalledContent));
        OnPropertyChanged(nameof(ShowInstalledContentSection));
    }

    [RelayCommand]
    private void RemoveInstalledContent(InstalledContentItem? item)
    {
        if (item is null || SelectedTarget is not { } target || IsBusy)
        {
            return;
        }

        try
        {
            _modrinth.UninstallInstalledContent(item, target);
            RefreshInstalledContent();
            ErrorMessage = null;
            StatusMessage = $"Se quitó {item.Title} de este destino.";
        }
        catch (Exception ex)
        {
            ErrorMessage = "No se pudo quitar el contenido: " + ex.GetBaseException().Message;
        }
    }

    [RelayCommand]
    private async Task UpdateInstalledContentAsync(InstalledContentItem? item)
    {
        if (item is null || SelectedTarget is not { } target || IsBusy)
        {
            return;
        }

        IsBusy = true;
        ErrorMessage = null;
        StatusMessage = $"Buscando actualización de {item.Title}...";

        try
        {
            var progress = new Progress<string>(message =>
            {
                if (IsBusy)
                {
                    StatusMessage = message;
                }
            });
            await _modrinth.UpdateInstalledContentAsync(item, target, progress, CancellationToken.None);
            RefreshInstalledContent();
            StatusMessage = $"Se actualizó {item.Title}.";
        }
        catch (Exception ex)
        {
            ErrorMessage = "No se pudo actualizar: " + ex.GetBaseException().Message;
            StatusMessage = "La actualización no se completó.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    partial void OnErrorMessageChanged(string? value)
    {
        OnPropertyChanged(nameof(HasError));
    }

    partial void OnHasSearchedChanged(bool value)
    {
        OnPropertyChanged(nameof(HasNoResults));
        OnPropertyChanged(nameof(IsSearchActive));
        OnPropertyChanged(nameof(ShowCatalogSection));
        NotifyCatalogPaginationChanged();
    }

    private static bool IsPreferredForKind(ClientTarget target, ContentKind kind)
    {
        return kind switch
        {
            ContentKind.Mods => target.SupportsMods,
            ContentKind.ResourcePacks => target.HasKnownMinecraftVersion,
            ContentKind.Shaders => target.HasIris,
            ContentKind.ModPacks => false,
            _ => false,
        };
    }

    private void ClearResultsForContextChange()
    {
        CloseDetailInternal();
        _searchCts?.Cancel();
        Results.Clear();
        HasSearched = false;
        ErrorMessage = null;
        ResetCatalogForContextChange();
        OnPropertyChanged(nameof(HasResults));
        OnPropertyChanged(nameof(HasNoResults));
        OnPropertyChanged(nameof(IsSearchActive));
        OnPropertyChanged(nameof(ShowCatalogSection));
        NotifyCatalogPaginationChanged();
    }
}
