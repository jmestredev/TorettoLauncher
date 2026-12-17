using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using TorettoLauncher.Models;

namespace TorettoLauncher.ViewModels;

/// <summary>
/// Elemento visual del catálogo y de los resultados de búsqueda. Mantiene el
/// proyecto original para reutilizar la instalación existente y agrega la
/// miniatura descargada de forma asíncrona.
/// </summary>
public partial class ContentCardViewModel : ViewModelBase
{
    public ContentCardViewModel(ContentSearchItem project)
    {
        Project = project;
    }

    public ContentSearchItem Project { get; }

    [ObservableProperty]
    public partial Bitmap? Icon { get; set; }

    public string? IconUrl => Project.IconUrl;

    public string Title => Project.Title;

    public string AuthorLine => Project.AuthorLine;

    public string DescriptionPreview
    {
        get
        {
            var description = (Project.Description ?? string.Empty).Trim();
            if (description.Length <= 175)
            {
                return description;
            }

            var cut = description.LastIndexOf(' ', 172);
            if (cut < 90)
            {
                cut = 172;
            }

            return description[..cut].TrimEnd() + "…";
        }
    }

    public string CategoryLine => ContentDisplayFormatter.CategoriesLine(Project.Categories, maxItems: 3);

    public bool HasCategories => !string.IsNullOrWhiteSpace(CategoryLine);

    public string DownloadsLine => $"{Project.DownloadsLabel} descargas";

    public string TypeLabel => Project.TypeLabel;

    public string Glyph => Project.Glyph;

    public string AutomationName => $"{Project.Title}, por {Project.Author}. Abrir detalle";
}
