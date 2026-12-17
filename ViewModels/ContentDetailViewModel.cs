using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using TorettoLauncher.Models;

namespace TorettoLauncher.ViewModels;

public sealed class ContentDetailBullet
{
    public ContentDetailBullet(string text)
    {
        Text = text;
    }

    public string Text { get; }
}

public partial class ContentGalleryItemViewModel : ViewModelBase
{
    public ContentGalleryItemViewModel(
        string thumbnailUrl,
        string largeUrl,
        string? title,
        bool featured)
    {
        ThumbnailUrl = thumbnailUrl;
        LargeUrl = largeUrl;
        Title = title;
        Featured = featured;
    }

    public string ThumbnailUrl { get; }

    public string LargeUrl { get; }

    public string? Title { get; }

    public bool Featured { get; }

    [ObservableProperty]
    public partial Bitmap? Thumbnail { get; set; }

    [ObservableProperty]
    public partial Bitmap? LargeImage { get; set; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    public string AutomationName => string.IsNullOrWhiteSpace(Title) ? "Ver imagen" : Title;
}

public partial class ContentDetailViewModel : ViewModelBase
{
    private const int MaxGalleryImages = 8;

    public ContentDetailViewModel(ContentSearchItem project)
    {
        Project = project;
        TargetText = string.Empty;
        VersionsText = "Consultando versiones compatibles...";
        LoadersText = "Consultando loaders compatibles...";
        CategoriesText = string.Empty;
        EnvironmentText = string.Empty;
        DescriptionText = string.Empty;
    }

    public ContentSearchItem Project { get; }

    public ObservableCollection<ContentGalleryItemViewModel> Gallery { get; } = [];

    [ObservableProperty]
    public partial bool IsLoading { get; set; } = true;

    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    [ObservableProperty]
    public partial Bitmap? HeroImage { get; set; }

    [ObservableProperty]
    public partial bool IsHeroImageLoading { get; set; }

    [ObservableProperty]
    public partial string DescriptionText { get; set; }

    [ObservableProperty]
    public partial string CategoriesText { get; set; }

    [ObservableProperty]
    public partial string VersionsText { get; set; }

    [ObservableProperty]
    public partial string LoadersText { get; set; }

    [ObservableProperty]
    public partial string EnvironmentText { get; set; }

    [ObservableProperty]
    public partial string TargetText { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<ContentDetailBullet> WhatIncludes { get; set; } = [];

    [ObservableProperty]
    public partial ContentGalleryItemViewModel? SelectedGallery { get; set; }

    public string Title => Project.Title;

    public string AuthorLine => Project.AuthorLine;

    public string TypeLabel => Project.TypeLabel;

    public string DownloadsLine => $"{Project.DownloadsLabel} descargas";

    public string ShortDescription => Project.DescriptionPreview;

    public string Glyph => Project.Glyph;

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

    public bool HasGallery => Gallery.Count > 0;

    public bool HasDescription => !string.IsNullOrWhiteSpace(DescriptionText);

    public bool HasCategories => !string.IsNullOrWhiteSpace(CategoriesText);

    public bool HasEnvironment => !string.IsNullOrWhiteSpace(EnvironmentText);

    public bool IsNotLoading => !IsLoading;

    public bool IsContentReady => !IsLoading && !HasError;

    public void ApplyProject(
        ContentProjectInfo info,
        ContentKind kind,
        ClientTarget? target)
    {
        DescriptionText = ContentDisplayFormatter.DescriptionToText(
            info.Body,
            string.IsNullOrWhiteSpace(info.Description) ? Project.Description : info.Description);
        CategoriesText = ContentDisplayFormatter.CategoriesLine(info.Categories, maxItems: 12);
        if (string.IsNullOrWhiteSpace(CategoriesText))
        {
            CategoriesText = "Sin categorías";
        }

        VersionsText = ContentDisplayFormatter.GameVersionsLine(info.GameVersions, maxItems: 8);
        LoadersText = ContentDisplayFormatter.LoadersLine(info.Loaders);
        EnvironmentText = ContentDisplayFormatter.EnvironmentLine(info);
        TargetText = BuildTargetText(kind, target);
        WhatIncludes = BuildWhatIncludes(kind, target)
            .Select(text => new ContentDetailBullet(text))
            .ToList();

        Gallery.Clear();
        var gallery = info.Gallery
            .Where(image => !string.IsNullOrWhiteSpace(image.Url))
            .OrderByDescending(image => image.Featured)
            .Take(MaxGalleryImages)
            .ToList();
        if (gallery.Count == 0)
        {
            var fallbackIcon = !string.IsNullOrWhiteSpace(info.IconUrl) ? info.IconUrl : Project.IconUrl;
            if (!string.IsNullOrWhiteSpace(fallbackIcon))
            {
                gallery.Add(new ContentGalleryImage(fallbackIcon, fallbackIcon, true, Project.Title, null));
            }
        }

        foreach (var image in gallery)
        {
            Gallery.Add(new ContentGalleryItemViewModel(
                image.Url,
                string.IsNullOrWhiteSpace(image.RawUrl) ? image.Url : image.RawUrl,
                image.Title,
                image.Featured));
        }

        SelectedGallery = Gallery.FirstOrDefault();
        if (SelectedGallery is not null)
        {
            SelectedGallery.IsSelected = true;
        }

        OnPropertyChanged(nameof(HasGallery));
        OnPropertyChanged(nameof(HasDescription));
        OnPropertyChanged(nameof(HasCategories));
        OnPropertyChanged(nameof(HasEnvironment));
        IsLoading = false;
    }

    public void SetLoadingError(string message)
    {
        ErrorMessage = message;
        IsLoading = false;
    }

    partial void OnErrorMessageChanged(string? value)
    {
        OnPropertyChanged(nameof(HasError));
        OnPropertyChanged(nameof(IsContentReady));
    }

    partial void OnDescriptionTextChanged(string value)
    {
        OnPropertyChanged(nameof(HasDescription));
    }

    partial void OnCategoriesTextChanged(string value)
    {
        OnPropertyChanged(nameof(HasCategories));
    }

    partial void OnEnvironmentTextChanged(string value)
    {
        OnPropertyChanged(nameof(HasEnvironment));
    }

    partial void OnIsLoadingChanged(bool value)
    {
        OnPropertyChanged(nameof(IsNotLoading));
        OnPropertyChanged(nameof(IsContentReady));
    }

    private static string BuildTargetText(ContentKind kind, ClientTarget? target)
    {
        if (kind == ContentKind.ModPacks)
        {
            return "Se instalará en una instancia aislada propia.";
        }

        return target is null
            ? "Elegí un destino compatible para instalar."
            : $"Se instalará en {target.Label}.";
    }

    private static IReadOnlyList<string> BuildWhatIncludes(
        ContentKind kind,
        ClientTarget? target)
    {
        var bullets = new List<string>();
        switch (kind)
        {
            case ContentKind.Mods:
                bullets.Add("Archivo .jar del mod listo para instalar.");
                bullets.Add("Se descarga la última versión compatible con tu destino.");
                bullets.Add("Las dependencias requeridas se instalan automáticamente.");
                break;
            case ContentKind.ResourcePacks:
                bullets.Add("Paquete de texturas para Minecraft.");
                bullets.Add("Se guarda en la carpeta resourcepacks del destino.");
                bullets.Add("Se activa en Opciones → Paquetes de recursos.");
                break;
            case ContentKind.Shaders:
                bullets.Add("Paquete de shaders para Minecraft.");
                bullets.Add("Se guarda en la carpeta shaderpacks del destino.");
                bullets.Add("Se activa con Iris u Oculus.");
                bullets.Add("No incluye el mod cargador de shaders.");
                break;
            case ContentKind.ModPacks:
                bullets.Add("Modpack completo en formato .mrpack.");
                bullets.Add("Crea una instancia aislada con su versión de Minecraft, loader y mods.");
                bullets.Add("Incluye configuraciones y overrides del paquete.");
                bullets.Add("No requiere elegir un destino.");
                break;
        }

        if (kind != ContentKind.ModPacks && target is null)
        {
            bullets.Add("Elegí un destino compatible para poder instalarlo.");
        }

        return bullets;
    }
}
