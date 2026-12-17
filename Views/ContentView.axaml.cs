using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using TorettoLauncher.ViewModels;

namespace TorettoLauncher.Views;

public partial class ContentView : UserControl
{
    public ContentView()
    {
        InitializeComponent();
    }

    private async void OnImportMrpackClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not ContentViewModel viewModel)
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
            Title = "Importar modpack .mrpack",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("Modpack de Modrinth (.mrpack)")
                {
                    Patterns = ["*.mrpack"],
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
            await viewModel.ImportLocalModpackAsync(path);
        }
    }
}
