using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using TorettoLauncher.Models;
using TorettoLauncher.ViewModels;

namespace TorettoLauncher.Views;

public partial class ServersView : UserControl
{
    public ServersView()
    {
        InitializeComponent();
    }

    private void ConsoleBox_TextChanged(object? sender, TextChangedEventArgs e)
    {
        if (sender is TextBox textBox)
        {
            textBox.CaretIndex = textBox.Text?.Length ?? 0;
        }
    }

    private async void OnCopyInviteAddressClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not ServersViewModel { SelectedServer: { } server })
        {
            return;
        }

        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is null)
        {
            return;
        }

        try
        {
            await clipboard.SetTextAsync(server.InviteAddress);
            server.IsInviteCopied = true;
            await Task.Delay(1800);
            server.IsInviteCopied = false;
        }
        catch
        {
            // The clipboard can be unavailable while another app holds it.
        }
    }

    private void OnActivateTunnelClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ServersViewModel { CanActivateTunnels: true } viewModel)
        {
            viewModel.ActivateTunnelsCommand.Execute(null);
        }
    }

    private async void OnCopyTunnelAddressClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not ServersViewModel { SelectedServer: { TunnelAddress: not null } server })
        {
            return;
        }

        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is null)
        {
            return;
        }

        try
        {
            await clipboard.SetTextAsync(server.BuildInvitationText());
            server.IsTunnelCopied = true;
            await Task.Delay(1800);
            server.IsTunnelCopied = false;
        }
        catch
        {
            // The clipboard can be unavailable while another app holds it.
        }
    }

    private void OnCreateServerFromModpackClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ServersViewModel viewModel &&
            sender is Control { DataContext: InstalledModpackOption modpack })
        {
            viewModel.OpenCreateServerFromModpack(modpack);
        }
    }

    private async void OnImportServerModpackClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not ServersViewModel viewModel ||
            viewModel.SelectedServer is not { CanImportModpack: true } server)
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
            Title = "Importar modpack para el servidor",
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
            await server.ImportModpackFromFileAsync(path);
        }
    }
}
