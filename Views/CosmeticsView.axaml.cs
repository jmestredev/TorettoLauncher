using System.ComponentModel;
using System.Numerics;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using MinecraftSkinRender;
using MinecraftSkinRender.OpenGL.Avalonia;
using TorettoLauncher.ViewModels;

namespace TorettoLauncher.Views;

public partial class CosmeticsView : UserControl
{
    private readonly SkinRenderOpenGLHost _previewHost;
    private CosmeticsViewModel? _viewModel;

    public CosmeticsView()
    {
        InitializeComponent();

        _previewHost = new SkinRenderOpenGLHost
        {
            EnableCape = true,
            EnableTop = true,
            BackColor = new Vector4(0.043f, 0.051f, 0.075f, 1f),
            RenderType = SkinRenderType.Normal,
        };
        PlayerRenderHost.Content = _previewHost;

        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        DataContextChanged += OnDataContextChanged;
    }

    private async void OnUploadSkinClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not CosmeticsViewModel viewModel)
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
            Title = "Elegir skin de Minecraft",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("Skin PNG")
                {
                    Patterns = ["*.png"],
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
            viewModel.SetCustomSkinFromFile(path);
        }
    }

    private async void OnUploadCapeClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not CosmeticsViewModel viewModel)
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
            Title = "Elegir capa de Minecraft",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("Capa PNG")
                {
                    Patterns = ["*.png"],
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
            viewModel.SetCustomCapeFromFile(path);
        }
    }

    private void OnLoaded(object? sender, RoutedEventArgs e)
    {
        AttachViewModel(DataContext as CosmeticsViewModel);
        ApplyPreview();
    }

    private void OnUnloaded(object? sender, RoutedEventArgs e)
    {
        AttachViewModel(null);
    }

    private void OnDataContextChanged(object? sender, System.EventArgs e)
    {
        if (IsLoaded)
        {
            AttachViewModel(DataContext as CosmeticsViewModel);
            ApplyPreview();
        }
    }

    private void AttachViewModel(CosmeticsViewModel? viewModel)
    {
        if (ReferenceEquals(_viewModel, viewModel))
        {
            return;
        }

        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        }

        _viewModel = viewModel;

        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(CosmeticsViewModel.PreviewSkinPng)
            or nameof(CosmeticsViewModel.PreviewCapePng)
            or nameof(CosmeticsViewModel.PreviewSkinKind))
        {
            Dispatcher.UIThread.Post(ApplyPreview);
        }
    }

    private void ApplyPreview()
    {
        if (_viewModel is null)
        {
            return;
        }

        if (_viewModel.PreviewSkinPng is { } skinBytes)
        {
            try
            {
                _previewHost.Skin = SkinImage.Decode(skinBytes);
            }
            catch
            {
                // La vista 2D del skin sigue disponible en la pestaña Skin.
            }
        }

        if (_viewModel.PreviewCapePng is { } capeBytes)
        {
            try
            {
                _previewHost.Cape = SkinImage.Decode(capeBytes);
            }
            catch
            {
                _previewHost.Cape = null;
                _previewHost.Render?.SetCapeTex(null);
            }
        }
        else
        {
            _previewHost.Cape = null;
            _previewHost.Render?.SetCapeTex(null);
        }

        ApplySkinKind();
        DispatcherTimer.RunOnce(ApplySkinKind, System.TimeSpan.FromMilliseconds(250));
    }

    private void ApplySkinKind()
    {
        var renderer = _previewHost.Render;
        if (renderer is null || _viewModel is null)
        {
            return;
        }

        renderer.SkinType = _viewModel.PreviewSkinKind switch
        {
            "old" => SkinType.Old,
            "slim" => SkinType.NewSlim,
            _ => SkinType.New,
        };
    }

    private void OnRotateLeftClick(object? sender, RoutedEventArgs e)
    {
        _previewHost.Render?.Rot(0f, 35f);
    }

    private void OnRotateRightClick(object? sender, RoutedEventArgs e)
    {
        _previewHost.Render?.Rot(0f, -35f);
    }

    private void OnZoomInClick(object? sender, RoutedEventArgs e)
    {
        _previewHost.Render?.AddDis(0.15f);
    }

    private void OnZoomOutClick(object? sender, RoutedEventArgs e)
    {
        _previewHost.Render?.AddDis(-0.15f);
    }

    private void OnResetPreviewClick(object? sender, RoutedEventArgs e)
    {
        _previewHost.Render?.ResetPos();
    }
}
