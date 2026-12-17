using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using TorettoLauncher.ViewModels;

namespace TorettoLauncher.Views;

public partial class MainWindow : Window
{
    private bool _isClosing;

    public MainWindow()
    {
        InitializeComponent();
        Opened += OnWindowOpened;
        PropertyChanged += OnWindowPropertyChanged;
        Closing += OnWindowClosing;
    }

    private async void OnWindowOpened(object? sender, EventArgs e)
    {
        Opened -= OnWindowOpened;

        // Chequeo en segundo plano: no bloquea la apertura ni la UI.
        if (DataContext is MainViewModel viewModel)
        {
            _ = viewModel.CheckForUpdatesAsync();
        }

        try
        {
            await Task.Delay(1850);
            if (_isClosing)
            {
                return;
            }

            SplashOverlay.Opacity = 0;
            await Task.Delay(400);
            if (_isClosing)
            {
                return;
            }

            SplashOverlay.IsVisible = false;
            if (SplashOverlay.Parent is Panel parent)
            {
                parent.Children.Remove(SplashOverlay);
            }
        }
        catch (Exception)
        {
            SplashOverlay.IsVisible = false;
        }
    }

    private void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        _isClosing = true;
        if (DataContext is MainViewModel viewModel)
        {
            viewModel.StopServersForShutdown();
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control) && DataContext is MainViewModel viewModel)
        {
            var section = e.Key switch
            {
                Key.D1 => "home",
                Key.D2 => "play",
                Key.D3 => "servers",
                Key.D4 => "content",
                Key.D5 => "cosmetics",
                Key.D6 => "settings",
                _ => null,
            };

            if (section is not null)
            {
                viewModel.NavigateCommand.Execute(section);
                e.Handled = true;
                return;
            }
        }

        base.OnKeyDown(e);
    }

    private void OnWindowPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == WindowStateProperty)
        {
            UpdateMaximizeGlyph();
        }
    }

    private void UpdateMaximizeGlyph()
    {
        MaximizeButton.Content = WindowState == WindowState.Maximized ? "\uE923" : "\uE922";
    }

    private void TitleBar_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        if (e.ClickCount == 2)
        {
            ToggleMaximize();
            return;
        }

        BeginMoveDrag(e);
    }

    private void ToggleMaximize()
    {
        WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;
    }

    private void MinimizeButton_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void MaximizeButton_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        ToggleMaximize();
    }

    private void CloseButton_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        Close();
    }
}
