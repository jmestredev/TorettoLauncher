using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TorettoLauncher.Models;
using TorettoLauncher.Services;

namespace TorettoLauncher.ViewModels;

public partial class CosmeticItemViewModel : ObservableObject
{
    public CosmeticItemViewModel(CosmeticDefinition definition, Bitmap? preview)
        : this(definition.Id, definition.Name, definition.Description, preview, definition.IsNone)
    {
    }

    public CosmeticItemViewModel(
        string id,
        string name,
        string description,
        Bitmap? preview,
        bool isNone = false)
    {
        Id = id;
        Name = name;
        Description = description;
        IsNone = isNone;
        Preview = preview;
    }

    public string Id { get; }
    public string Name { get; }
    public string Description { get; }
    public bool IsNone { get; }
    public Bitmap? Preview { get; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    public string ActionLabel => IsSelected
        ? (IsNone ? "Sin equipar" : "Equipada")
        : (IsNone ? "Quitar" : "Equipar");

    public string AutomationName => $"{ActionLabel} {Name}";

    partial void OnIsSelectedChanged(bool value)
    {
        OnPropertyChanged(nameof(ActionLabel));
        OnPropertyChanged(nameof(AutomationName));
    }
}

public partial class CatalogSkinViewModel : ObservableObject
{
    public CatalogSkinViewModel(SkinCatalogEntry entry, Bitmap? preview)
        : this(
            entry.Id,
            entry.Name,
            entry.By,
            entry.PngUrl,
            entry.Arms,
            preview,
            isBuiltIn: false)
    {
    }

    public CatalogSkinViewModel(
        string id,
        string name,
        string? by,
        string? pngUrl,
        string arms,
        Bitmap? preview,
        bool isBuiltIn)
    {
        Id = id;
        Name = name;
        By = by;
        PngUrl = pngUrl;
        Arms = arms;
        Preview = preview;
        IsBuiltIn = isBuiltIn;
    }

    public string Id { get; }
    public string Name { get; }
    public string? By { get; }
    public string? PngUrl { get; }
    public string Arms { get; }
    public Bitmap? Preview { get; }
    public bool IsBuiltIn { get; }
    public bool HasBy => !string.IsNullOrWhiteSpace(By);

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    public string ActionLabel => IsSelected ? "En uso" : "Usar skin";
    public string AutomationName => $"{ActionLabel}: {Name}";

    partial void OnIsSelectedChanged(bool value)
    {
        OnPropertyChanged(nameof(ActionLabel));
        OnPropertyChanged(nameof(AutomationName));
    }
}

public partial class CatalogCapeViewModel : ObservableObject
{
    public CatalogCapeViewModel(CapeCatalogEntry entry, IImage? preview)
    {
        Id = entry.Id;
        Name = entry.Name;
        By = entry.By;
        PngUrl = entry.PngUrl;
        PictureUrl = entry.PictureUrl;
        OutsideX = entry.OutsideX;
        OutsideY = entry.OutsideY;
        OutsideWidth = entry.OutsideWidth;
        OutsideHeight = entry.OutsideHeight;
        Preview = preview;
    }

    public string Id { get; }
    public string Name { get; }
    public string? By { get; }
    public string? PngUrl { get; }
    public string? PictureUrl { get; }
    public int OutsideX { get; }
    public int OutsideY { get; }
    public int OutsideWidth { get; }
    public int OutsideHeight { get; }
    public IImage? Preview { get; }
    public bool HasBy => !string.IsNullOrWhiteSpace(By);

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    public string ActionLabel => IsSelected ? "En uso" : "Usar capa";
    public string AutomationName => $"{ActionLabel}: {Name}";

    partial void OnIsSelectedChanged(bool value)
    {
        OnPropertyChanged(nameof(ActionLabel));
        OnPropertyChanged(nameof(AutomationName));
    }
}

public partial class CosmeticsViewModel : ViewModelBase
{
    private const string BuiltInCatalogId = "toretto-base";

    private readonly AppState _state;
    private readonly CosmeticsService _cosmetics;
    private readonly SkinCatalogService _skinCatalog = new();
    private readonly Action<string> _navigate;
    private readonly Dictionary<string, Bitmap> _assetCache = [];
    private readonly Dictionary<string, byte[]> _assetBytesCache = [];
    private CosmeticProfile? _profile;
    private string? _nextCatalogUrl;
    private string? _nextCapeCatalogUrl;
    private bool _catalogLoaded;
    private bool _capeCatalogLoaded;

    public ObservableCollection<CosmeticItemViewModel> Capes { get; } = [];
    public ObservableCollection<CatalogSkinViewModel> CatalogSkins { get; } = [];
    public ObservableCollection<CatalogCapeViewModel> CatalogCapes { get; } = [];

    [ObservableProperty]
    public partial string SelectedTab { get; set; } = "skin";

    [ObservableProperty]
    public partial Bitmap? SkinBitmap { get; set; }

    [ObservableProperty]
    public partial byte[]? PreviewSkinPng { get; set; }

    [ObservableProperty]
    public partial byte[]? PreviewCapePng { get; set; }

    [ObservableProperty]
    public partial string PreviewSkinKind { get; set; } = "classic";

    [ObservableProperty]
    public partial bool IsLoadingCatalog { get; set; }

    [ObservableProperty]
    public partial string? CatalogErrorMessage { get; set; }

    [ObservableProperty]
    public partial bool IsLoadingCapeCatalog { get; set; }

    [ObservableProperty]
    public partial string? CapeCatalogErrorMessage { get; set; }

    [ObservableProperty]
    public partial string? StatusMessage { get; set; }

    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    public bool IsSkinTab => SelectedTab == "skin";
    public bool IsCapesTab => SelectedTab == "capes";

    public bool HasAccount => _state.CurrentAccount is not null;
    public bool HasNoAccount => !HasAccount;
    public string AccountName => _state.CurrentAccount?.Name ?? "Sin cuenta";
    public string AccountInitial => _state.CurrentAccount?.Initial ?? "+";

    public bool HasCustomSkin => _profile?.SkinSource == "custom";
    public bool HasCustomCape => _profile?.CapeSource == "custom";
    public bool IsClassicModel => _profile?.SkinModel != "slim";
    public bool IsSlimModel => _profile?.SkinModel == "slim";
    public string SkinName => HasCustomSkin
        ? (_profile?.SkinOrigin ?? "Skin personalizada")
        : "Skin base Toretto";
    public string SkinModelLabel => IsSlimModel
        ? "Modelo delgado · brazos de 3 px"
        : "Modelo clásico · brazos de 4 px";

    public string CapeName => _profile?.CapeSource == "custom"
        ? (_profile.CapeOrigin ?? "Capa personalizada")
        : _cosmetics.FindCape(_profile?.CapeId ?? "none")?.Name ?? "Sin capa";

    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);
    public bool HasStatus => !string.IsNullOrEmpty(StatusMessage);
    public bool HasCatalogError => !string.IsNullOrEmpty(CatalogErrorMessage);
    public bool HasCapeCatalogError => !string.IsNullOrEmpty(CapeCatalogErrorMessage);

    public bool IsNotLoadingCatalog => !IsLoadingCatalog;
    public bool HasMoreCatalogSkins => !string.IsNullOrWhiteSpace(_nextCatalogUrl);
    public bool IsNotLoadingCapeCatalog => !IsLoadingCapeCatalog;
    public bool HasMoreCatalogCapes => !string.IsNullOrWhiteSpace(_nextCapeCatalogUrl);

    public CosmeticsViewModel(
        AppState state,
        CosmeticsService cosmetics,
        Action<string> navigate)
    {
        _state = state;
        _cosmetics = cosmetics;
        _navigate = navigate;

        CatalogSkins.Add(new CatalogSkinViewModel(
            BuiltInCatalogId,
            "Toretto",
            "Original",
            null,
            "classic",
            LoadAssetBitmap(CosmeticsService.DefaultSkinPreviewAsset),
            isBuiltIn: true));

        LoadForCurrentAccount();
        _state.PropertyChanged += OnStateChanged;
    }

    public async Task EnsureCatalogAsync()
    {
        if (SelectedTab == "capes")
        {
            await EnsureCapesCatalogAsync();
            return;
        }

        await EnsureSkinsCatalogAsync();
    }

    private async Task EnsureSkinsCatalogAsync()
    {
        if (_catalogLoaded || IsLoadingCatalog)
        {
            return;
        }

        await LoadCatalogPageAsync(null, append: false);
    }

    private async Task EnsureCapesCatalogAsync()
    {
        if (_capeCatalogLoaded || IsLoadingCapeCatalog)
        {
            return;
        }

        await LoadCapeCatalogPageAsync(null, append: false);
    }

    partial void OnSelectedTabChanged(string value)
    {
        OnPropertyChanged(nameof(IsSkinTab));
        OnPropertyChanged(nameof(IsCapesTab));
    }

    partial void OnErrorMessageChanged(string? value)
    {
        OnPropertyChanged(nameof(HasError));
    }

    partial void OnStatusMessageChanged(string? value)
    {
        OnPropertyChanged(nameof(HasStatus));
    }

    partial void OnCatalogErrorMessageChanged(string? value)
    {
        OnPropertyChanged(nameof(HasCatalogError));
    }

    partial void OnIsLoadingCatalogChanged(bool value)
    {
        OnPropertyChanged(nameof(IsNotLoadingCatalog));
    }

    partial void OnCapeCatalogErrorMessageChanged(string? value)
    {
        OnPropertyChanged(nameof(HasCapeCatalogError));
    }

    partial void OnIsLoadingCapeCatalogChanged(bool value)
    {
        OnPropertyChanged(nameof(IsNotLoadingCapeCatalog));
    }

    [RelayCommand]
    private void SelectTab(string? tab)
    {
        var next = tab?.Trim().ToLowerInvariant();
        if (next is "skin" or "capes")
        {
            SelectedTab = next;
            _ = EnsureCatalogAsync();
        }
    }

    [RelayCommand]
    private void EquipCape(CosmeticItemViewModel? item)
    {
        if (_profile is null || item is null)
        {
            return;
        }

        if (item.IsNone)
        {
            _profile.CapeSource = "builtin";
            _profile.CapeId = "none";
        }
        else if (string.Equals(item.Id, "custom", StringComparison.OrdinalIgnoreCase))
        {
            _profile.CapeSource = "custom";
        }
        else
        {
            _profile.CapeSource = "builtin";
            _profile.CapeId = item.Id;
        }

        SaveAndApply();
    }

    [RelayCommand]
    private void SelectSkinModel(string? model)
    {
        if (_profile is null)
        {
            return;
        }

        _profile.SkinModel = string.Equals(model, "slim", StringComparison.OrdinalIgnoreCase)
            ? "slim"
            : "classic";
        SaveAndApply();
    }

    [RelayCommand]
    private void ClearCustomSkin()
    {
        if (_profile is null)
        {
            return;
        }

        _profile.SkinSource = "default";
        _profile.CustomSkinFile = null;
        _profile.SkinOrigin = null;
        _profile.CatalogSkinId = null;
        SaveAndApply("Skin base Toretto equipada.");
    }

    [RelayCommand]
    private void OpenAccountSettings()
    {
        _navigate("settings");
    }

    [RelayCommand]
    private void OpenCatalogCredit()
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = SkinCatalogService.CreditUrl,
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            CatalogErrorMessage = "No se pudo abrir el navegador: " + ex.GetBaseException().Message;
        }
    }

    [RelayCommand]
    private void OpenCapeCatalogCredit()
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = SkinCatalogService.CapeCreditUrl,
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            CapeCatalogErrorMessage = "No se pudo abrir el navegador: " + ex.GetBaseException().Message;
        }
    }

    [RelayCommand]
    private async Task ReloadCatalogAsync()
    {
        if (IsLoadingCatalog)
        {
            return;
        }

        RemoveRemoteCatalogSkins();
        _nextCatalogUrl = null;
        _catalogLoaded = false;
        OnPropertyChanged(nameof(HasMoreCatalogSkins));
        await LoadCatalogPageAsync(null, append: false);
    }

    [RelayCommand]
    private async Task LoadMoreCatalogAsync()
    {
        if (IsLoadingCatalog || string.IsNullOrWhiteSpace(_nextCatalogUrl))
        {
            return;
        }

        await LoadCatalogPageAsync(_nextCatalogUrl, append: true);
    }

    [RelayCommand]
    private async Task ReloadCapeCatalogAsync()
    {
        if (IsLoadingCapeCatalog)
        {
            return;
        }

        CatalogCapes.Clear();
        _nextCapeCatalogUrl = null;
        _capeCatalogLoaded = false;
        OnPropertyChanged(nameof(HasMoreCatalogCapes));
        await LoadCapeCatalogPageAsync(null, append: false);
    }

    [RelayCommand]
    private async Task LoadMoreCapeCatalogAsync()
    {
        if (IsLoadingCapeCatalog || string.IsNullOrWhiteSpace(_nextCapeCatalogUrl))
        {
            return;
        }

        await LoadCapeCatalogPageAsync(_nextCapeCatalogUrl, append: true);
    }

    [RelayCommand]
    private async Task ApplyCatalogSkinAsync(CatalogSkinViewModel? item)
    {
        if (item is null || _profile is null || _state.CurrentAccount is not { } account)
        {
            ErrorMessage = "Primero elegí una cuenta offline.";
            return;
        }

        ErrorMessage = null;

        try
        {
            if (item.IsBuiltIn)
            {
                _profile.SkinSource = "default";
                _profile.CustomSkinFile = null;
                _profile.SkinOrigin = null;
                _profile.CatalogSkinId = null;
                SaveAndApply("Skin base Toretto equipada.");
                return;
            }

            if (string.IsNullOrWhiteSpace(item.PngUrl))
            {
                throw new InvalidOperationException("La skin no tiene un archivo PNG disponible.");
            }

            StatusMessage = $"Descargando la skin \"{item.Name}\"...";
            var pngBytes = await _skinCatalog.DownloadSkinPngAsync(
                new SkinCatalogEntry(
                    item.Id,
                    item.Name,
                    item.By,
                    null,
                    false,
                    null,
                    item.PngUrl,
                    null,
                    item.Arms,
                    64,
                    64));

            using var image = new Bitmap(new MemoryStream(pngBytes));
            if (image.PixelSize.Width != 64 ||
                (image.PixelSize.Height != 64 && image.PixelSize.Height != 32))
            {
                throw new InvalidOperationException(
                    "La skin del catálogo no es un PNG de 64 × 64 o 64 × 32 píxeles.");
            }

            _profile.CustomSkinFile = _cosmetics.SaveCustomSkin(account.Uuid, pngBytes);
            _profile.SkinSource = "custom";
            _profile.SkinOrigin = string.IsNullOrWhiteSpace(item.By)
                ? item.Name
                : $"{item.Name} · {item.By}";
            _profile.SkinModel = string.Equals(item.Arms, "slim", StringComparison.OrdinalIgnoreCase) &&
                                 image.PixelSize.Height == 64
                ? "slim"
                : "classic";
            _profile.CatalogSkinId = item.Id;

            _cosmetics.SaveProfile(_profile);
            ApplyProfile();
            StatusMessage = $"Skin \"{item.Name}\" aplicada.";
            SelectedTab = "skin";
        }
        catch (Exception ex)
        {
            ErrorMessage = "No se pudo aplicar la skin: " + ex.GetBaseException().Message;
            StatusMessage = null;
        }
    }

    [RelayCommand]
    private async Task ApplyCatalogCapeAsync(CatalogCapeViewModel? item)
    {
        if (item is null || _profile is null || _state.CurrentAccount is not { } account)
        {
            ErrorMessage = "Primero elegí una cuenta offline.";
            return;
        }

        ErrorMessage = null;

        try
        {
            if (string.IsNullOrWhiteSpace(item.PngUrl))
            {
                throw new InvalidOperationException("La capa no tiene un archivo PNG disponible.");
            }

            StatusMessage = $"Descargando la capa \"{item.Name}\"...";
            var pngBytes = await _skinCatalog.DownloadCapePngAsync(new CapeCatalogEntry(
                item.Id,
                item.Name,
                item.By,
                null,
                false,
                item.PictureUrl,
                item.PngUrl,
                null,
                64,
                32,
                item.OutsideX,
                item.OutsideY,
                item.OutsideWidth,
                item.OutsideHeight));

            using var image = new Bitmap(new MemoryStream(pngBytes));
            if (image.PixelSize.Width != 64 || image.PixelSize.Height != 32)
            {
                throw new InvalidOperationException(
                    "La capa del catálogo no es un PNG de 64 × 32 píxeles.");
            }

            _profile.CustomCapeFile = _cosmetics.SaveCustomCape(account.Uuid, pngBytes);
            _profile.CapeSource = "custom";
            _profile.CapeOrigin = string.IsNullOrWhiteSpace(item.By)
                ? item.Name
                : $"{item.Name} · {item.By}";
            _profile.CatalogCapeId = item.Id;
            SaveAndApply($"Capa \"{item.Name}\" aplicada.");
        }
        catch (Exception ex)
        {
            ErrorMessage = "No se pudo aplicar la capa: " + ex.GetBaseException().Message;
            StatusMessage = null;
        }
    }

    public void SetCustomSkinFromFile(string path)
    {
        if (_profile is null || _state.CurrentAccount is not { } account)
        {
            ErrorMessage = "Primero elegí una cuenta offline.";
            return;
        }

        try
        {
            if (!File.Exists(path))
            {
                ErrorMessage = "No se encontró el archivo de la skin.";
                return;
            }

            using (var bitmap = new Bitmap(path))
            {
                if (bitmap.PixelSize.Width != 64 ||
                    (bitmap.PixelSize.Height != 64 && bitmap.PixelSize.Height != 32))
                {
                    ErrorMessage = "La skin tiene que ser un PNG de 64 × 64 o 64 × 32 píxeles.";
                    return;
                }
            }

            var existingPath = _cosmetics.GetCustomSkinPath(account.Uuid, _profile.CustomSkinFile);
            if (existingPath is null ||
                !Path.GetFullPath(existingPath).Equals(Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase))
            {
                _profile.CustomSkinFile = _cosmetics.ImportCustomSkin(account.Uuid, path);
            }

            _profile.SkinSource = "custom";
            _profile.CustomSkinFile ??= "skin.png";
            _profile.SkinOrigin = null;
            _profile.CatalogSkinId = null;
            ErrorMessage = null;
            SaveAndApply("Skin personalizada cargada.");

            if (!HasError)
            {
                SelectedTab = "skin";
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = "No se pudo cargar la skin: " + ex.GetBaseException().Message;
        }
    }

    public void SetCustomCapeFromFile(string path)
    {
        if (_profile is null || _state.CurrentAccount is not { } account)
        {
            ErrorMessage = "Primero elegí una cuenta offline.";
            return;
        }

        try
        {
            if (!File.Exists(path))
            {
                ErrorMessage = "No se encontró el archivo de la capa.";
                return;
            }

            using (var bitmap = new Bitmap(path))
            {
                if (bitmap.PixelSize.Width != 64 || bitmap.PixelSize.Height != 32)
                {
                    ErrorMessage = "La capa tiene que ser un PNG de 64 × 32 píxeles.";
                    return;
                }
            }

            _profile.CustomCapeFile = _cosmetics.SaveCustomCape(account.Uuid, File.ReadAllBytes(path));
            _profile.CapeSource = "custom";
            _profile.CapeOrigin = Path.GetFileNameWithoutExtension(path);
            _profile.CatalogCapeId = null;
            ErrorMessage = null;
            SaveAndApply("Capa personalizada cargada.");

            if (!HasError)
            {
                SelectedTab = "capes";
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = "No se pudo cargar la capa: " + ex.GetBaseException().Message;
        }
    }

    private async Task LoadCatalogPageAsync(string? nextUrl, bool append)
    {
        IsLoadingCatalog = true;
        CatalogErrorMessage = null;

        try
        {
            var page = await _skinCatalog.LoadPageAsync(nextUrl);
            if (!append)
            {
                RemoveRemoteCatalogSkins();
            }

            var previews = await Task.WhenAll(page.Skins.Select(LoadPreviewSafeAsync));
            for (var index = 0; index < page.Skins.Count; index++)
            {
                var entry = page.Skins[index];
                CatalogSkins.Add(new CatalogSkinViewModel(entry, previews[index]));
            }

            _nextCatalogUrl = page.NextUrl;
            _catalogLoaded = true;
            OnPropertyChanged(nameof(HasMoreCatalogSkins));
            SetCatalogSelection();

            if (page.Skins.Count == 0 && !HasMoreCatalogSkins)
            {
                CatalogErrorMessage = "El catálogo no devolvió skins en este momento.";
            }
        }
        catch (Exception ex)
        {
            CatalogErrorMessage = "No se pudo cargar el catálogo de skins: " +
                                  ex.GetBaseException().Message;
        }
        finally
        {
            IsLoadingCatalog = false;
        }
    }

    private async Task<Bitmap?> LoadPreviewSafeAsync(SkinCatalogEntry entry)
    {
        try
        {
            var bytes = await _skinCatalog.GetPreviewAsync(entry);
            return new Bitmap(new MemoryStream(bytes));
        }
        catch
        {
            return null;
        }
    }

    private void RemoveRemoteCatalogSkins()
    {
        for (var index = CatalogSkins.Count - 1; index >= 0; index--)
        {
            if (!CatalogSkins[index].IsBuiltIn)
            {
                CatalogSkins.RemoveAt(index);
            }
        }
    }

    private async Task LoadCapeCatalogPageAsync(string? nextUrl, bool append)
    {
        IsLoadingCapeCatalog = true;
        CapeCatalogErrorMessage = null;

        try
        {
            var page = await _skinCatalog.LoadCapesPageAsync(nextUrl);
            if (!append)
            {
                CatalogCapes.Clear();
            }

            var previews = await Task.WhenAll(page.Capes.Select(LoadCapePreviewSafeAsync));
            for (var index = 0; index < page.Capes.Count; index++)
            {
                CatalogCapes.Add(new CatalogCapeViewModel(page.Capes[index], previews[index]));
            }

            _nextCapeCatalogUrl = page.NextUrl;
            _capeCatalogLoaded = true;
            OnPropertyChanged(nameof(HasMoreCatalogCapes));
            SetCatalogSelection();

            if (page.Capes.Count == 0 && !HasMoreCatalogCapes)
            {
                CapeCatalogErrorMessage = "El catálogo no devolvió capas en este momento.";
            }
        }
        catch (Exception ex)
        {
            CapeCatalogErrorMessage = "No se pudo cargar el catálogo de capas: " +
                                      ex.GetBaseException().Message;
        }
        finally
        {
            IsLoadingCapeCatalog = false;
        }
    }

    private async Task<IImage?> LoadCapePreviewSafeAsync(CapeCatalogEntry entry)
    {
        try
        {
            var bytes = await _skinCatalog.GetCapePictureAsync(entry);
            var full = new Bitmap(new MemoryStream(bytes));
            var width = full.PixelSize.Width;
            var height = full.PixelSize.Height;
            var x = Math.Clamp(entry.OutsideX, 0, Math.Max(0, width - 1));
            var y = Math.Clamp(entry.OutsideY, 0, Math.Max(0, height - 1));
            var cropWidth = Math.Clamp(entry.OutsideWidth, 1, width - x);
            var cropHeight = Math.Clamp(entry.OutsideHeight, 1, height - y);
            return new CroppedBitmap(full, new PixelRect(x, y, cropWidth, cropHeight));
        }
        catch
        {
            return null;
        }
    }

    private void LoadForCurrentAccount()
    {
        StatusMessage = null;
        ErrorMessage = null;

        var account = _state.CurrentAccount;
        if (account is null)
        {
            _profile = null;
            SkinBitmap = null;
            PreviewSkinPng = null;
            PreviewCapePng = null;
            PreviewSkinKind = "classic";
            RebuildCapes();
            SetCatalogSelection();
            NotifyAccountProperties();
            NotifyWardrobeProperties();
            return;
        }

        _profile = _cosmetics.LoadProfile(account.Uuid);
        ApplyProfile();
        NotifyAccountProperties();
    }

    private void ApplyProfile()
    {
        if (_profile is null || _state.CurrentAccount is not { } account)
        {
            return;
        }

        Bitmap? customSkin = null;
        byte[]? skinBytes = null;
        if (_profile.SkinSource == "custom")
        {
            var path = _cosmetics.GetCustomSkinPath(account.Uuid, _profile.CustomSkinFile);
            if (path is not null && File.Exists(path))
            {
                try
                {
                    skinBytes = File.ReadAllBytes(path);
                    customSkin = new Bitmap(new MemoryStream(skinBytes));
                }
                catch
                {
                    skinBytes = null;
                    customSkin = null;
                }
            }
        }

        if (skinBytes is null)
        {
            skinBytes = LoadAssetBytes(CosmeticsService.DefaultSkinAsset);
            customSkin = LoadAssetBitmap(CosmeticsService.DefaultSkinAsset);
        }

        SkinBitmap = customSkin;
        PreviewSkinPng = skinBytes;

        PreviewSkinKind = customSkin?.PixelSize.Height == 32
            ? "old"
            : IsSlimModel ? "slim" : "classic";

        if (_profile.CapeSource == "custom")
        {
            var capePath = _cosmetics.GetCustomCapePath(account.Uuid, _profile.CustomCapeFile);
            PreviewCapePng = capePath is not null && File.Exists(capePath)
                ? File.ReadAllBytes(capePath)
                : null;
        }
        else
        {
            var cape = _cosmetics.FindCape(_profile.CapeId);
            PreviewCapePng = cape is { IsNone: false }
                ? LoadAssetBytes(cape.TextureAsset)
                : null;
        }

        RebuildCapes();
        SetCatalogSelection();
        NotifyWardrobeProperties();
    }

    private void RebuildCapes()
    {
        Capes.Clear();

        foreach (var cape in _cosmetics.Capes)
        {
            Capes.Add(new CosmeticItemViewModel(cape, LoadAssetBitmap(cape.PreviewAsset)));
        }

        if (_profile is not null && _state.CurrentAccount is { } account)
        {
            var path = _cosmetics.GetCustomCapePath(account.Uuid, _profile.CustomCapeFile);
            if (path is not null && File.Exists(path))
            {
                Bitmap? preview = null;
                try
                {
                    preview = new Bitmap(path);
                }
                catch
                {
                    preview = null;
                }

                Capes.Add(new CosmeticItemViewModel(
                    "custom",
                    _profile.CapeOrigin ?? "Capa personalizada",
                    "Capa personalizada.",
                    preview));
            }
        }
    }

    private void SetCatalogSelection()
    {
        var selectedCapeId = _profile?.CapeSource == "custom" ? "custom" : (_profile?.CapeId ?? "none");
        var selectedCapeCatalogId = _profile?.CapeSource == "custom"
            ? _profile.CatalogCapeId
            : null;
        var selectedCatalogId = _profile?.SkinSource == "custom"
            ? _profile.CatalogSkinId
            : BuiltInCatalogId;

        foreach (var cape in Capes)
        {
            cape.IsSelected = string.Equals(cape.Id, selectedCapeId, StringComparison.OrdinalIgnoreCase);
        }

        foreach (var cape in CatalogCapes)
        {
            cape.IsSelected = !string.IsNullOrWhiteSpace(selectedCapeCatalogId) &&
                              string.Equals(cape.Id, selectedCapeCatalogId, StringComparison.OrdinalIgnoreCase);
        }

        foreach (var skin in CatalogSkins)
        {
            skin.IsSelected = !string.IsNullOrWhiteSpace(selectedCatalogId) &&
                              string.Equals(skin.Id, selectedCatalogId, StringComparison.OrdinalIgnoreCase);
        }
    }

    private void SaveAndApply(string? statusMessage = null)
    {
        if (_profile is null)
        {
            return;
        }

        try
        {
            _cosmetics.SaveProfile(_profile);
            ErrorMessage = null;
            StatusMessage = statusMessage ?? "Cambios guardados.";
            ApplyProfile();
        }
        catch (Exception ex)
        {
            ErrorMessage = "No se pudo guardar el armario: " + ex.GetBaseException().Message;
        }
    }

    private Bitmap? LoadAssetBitmap(string assetPath)
    {
        if (string.IsNullOrWhiteSpace(assetPath))
        {
            return null;
        }

        if (_assetCache.TryGetValue(assetPath, out var cached))
        {
            return cached;
        }

        try
        {
            using var stream = AssetLoader.Open(new Uri(assetPath));
            var bitmap = new Bitmap(stream);
            _assetCache[assetPath] = bitmap;
            return bitmap;
        }
        catch
        {
            return null;
        }
    }

    private byte[]? LoadAssetBytes(string assetPath)
    {
        if (string.IsNullOrWhiteSpace(assetPath))
        {
            return null;
        }

        if (_assetBytesCache.TryGetValue(assetPath, out var cached))
        {
            return cached;
        }

        try
        {
            using var stream = AssetLoader.Open(new Uri(assetPath));
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            var bytes = memory.ToArray();
            _assetBytesCache[assetPath] = bytes;
            return bytes;
        }
        catch
        {
            return null;
        }
    }

    private void OnStateChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(AppState.CurrentAccount))
        {
            return;
        }

        LoadForCurrentAccount();
    }

    private void NotifyAccountProperties()
    {
        OnPropertyChanged(nameof(HasAccount));
        OnPropertyChanged(nameof(HasNoAccount));
        OnPropertyChanged(nameof(AccountName));
        OnPropertyChanged(nameof(AccountInitial));
    }

    private void NotifyWardrobeProperties()
    {
        OnPropertyChanged(nameof(HasCustomSkin));
        OnPropertyChanged(nameof(HasCustomCape));
        OnPropertyChanged(nameof(IsClassicModel));
        OnPropertyChanged(nameof(IsSlimModel));
        OnPropertyChanged(nameof(SkinName));
        OnPropertyChanged(nameof(SkinModelLabel));
        OnPropertyChanged(nameof(CapeName));
    }
}
