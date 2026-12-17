using System;
using System.Collections.Generic;
using System.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TorettoLauncher.Models;
using TorettoLauncher.Services;

namespace TorettoLauncher.ViewModels;

public partial class HomeViewModel : ViewModelBase
{
    private readonly AppState _state;

    public HomeViewModel(AppState state, Action<string> navigate)
    {
        _state = state;
        NavigateCommand = new RelayCommand<string>(target =>
        {
            if (!string.IsNullOrWhiteSpace(target))
            {
                navigate(target);
            }
        });
        _state.PropertyChanged += OnStateChanged;
    }

    public string Greeting
    {
        get
        {
            var prefix = DateTime.Now.Hour switch
            {
                < 12 => "Buenos días",
                < 19 => "Buenas tardes",
                _ => "Buenas noches",
            };

            return _state.CurrentAccount is null
                ? "Bienvenido a TorettoLauncher"
                : $"{prefix}, {_state.CurrentAccount.Name}";
        }
    }

    public string SubGreeting => _state.CurrentAccount is null
        ? "Creá tu cuenta offline y empezá a jugar sin cuenta premium."
        : "Tu cuenta offline está lista. Elegí una versión para empezar.";

    public string AccountStatus => _state.CurrentAccount is null
        ? "Sin cuenta"
        : "Modo offline";

    public IReadOnlyList<GuideCard> Guides { get; } =
    [
        new("01", "\uE77B", "Cuenta offline",
            "Jugá sin cuenta premium. Tu identidad se guarda en esta PC y se usa en tus servidores.",
            "Administrar cuenta", "settings"),
        new("02", "\uE7FC", "Instalá tu versión",
            "Vanilla, Fabric, Quilt, Forge o NeoForge. Descargá lo que necesitás y prepará tu perfil moddeado.",
            "Abrir Jugar", "play"),
        new("03", "\uE774", "Creá tu servidor",
            "Elegí versión y tipo, o partí de un modpack instalado en Jugar. Servidores detectados, RAM y consola incluidos.",
            "Ver servidores", "servers"),
        new("04", "\uE753", "Invitá a tus amigos",
            "Compartí la dirección local de tu servidor o activá el túnel de playit.gg para jugar por Internet sin abrir puertos.",
            "Ver servidores", "servers"),
        new("05", "\uE7B8", "Catálogo de contenido",
            "Recorré mods, texturas, shaders y modpacks con imágenes y detalle de qué incluye cada uno; instalá con dependencias automáticas.",
            "Explorar contenido", "content"),
        new("06", "\uE790", "Cosméticos y skins",
            "Explorá los catálogos de skins y capas, combinalos y llevalos a cualquier versión de Minecraft.",
            "Ver cosmética", "cosmetics"),
    ];

    public IRelayCommand<string> NavigateCommand { get; }

    private void OnStateChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppState.CurrentAccount))
        {
            this.OnPropertyChanged(nameof(Greeting));
            this.OnPropertyChanged(nameof(SubGreeting));
            this.OnPropertyChanged(nameof(AccountStatus));
        }
    }
}
