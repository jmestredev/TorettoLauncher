using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using TorettoLauncher.ViewModels;

namespace TorettoLauncher.Views;

public partial class PlayView : UserControl
{
    public PlayView()
    {
        InitializeComponent();
    }

    private async void OnBrowseInstanceJavaClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not PlayViewModel viewModel)
        {
            return;
        }

        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null)
        {
            return;
        }

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Elegir Java para la instancia",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("Java")
                {
                    Patterns = ["java.exe", "javaw.exe"],
                },
            ],
        });

        if (files.Count == 0)
        {
            return;
        }

        var path = files[0].TryGetLocalPath();
        if (!string.IsNullOrWhiteSpace(path))
        {
            viewModel.SetInstanceJavaPath(path);
        }
    }
}
