using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace TorettoLauncher.ViewModels;

public partial class TutorialViewModel : ViewModelBase
{
    private readonly Action<string> _navigate;

    public TutorialViewModel(Action<string> navigate)
    {
        _navigate = navigate;

        Steps =
        [
            new TutorialStepViewModel(
                index: 0,
                railTitle: "Cuenta offline",
                railHint: "Empezá acá",
                eyebrow: "PASO 01 · CUENTA OFFLINE",
                title: "Creá tu cuenta offline",
                description: "Sin cuenta premium ni contraseña. Tu identidad se guarda en esta PC y es la que se usa para jugar y entrar a tu servidor.",
                bullets:
                [
                    "Abrí Ajustes y escribí un nombre de 3 a 16 caracteres (letras, números o guion bajo).",
                    "Hacé clic en Agregar; la cuenta queda activa.",
                    "Cuando quieras, creá otra y cambiala con Usar.",
                ],
                tip: "La cuenta activa aparece arriba a la derecha. Sin una cuenta seleccionada no se puede lanzar el juego.",
                actionLabel: "Ir a Ajustes",
                actionTarget: "settings",
                imageUri: "avares://TorettoLauncher/Assets/Tutorial/01-cuenta.png"),
            new TutorialStepViewModel(
                index: 1,
                railTitle: "Instalá y jugá",
                railHint: "Versiones y loaders",
                eyebrow: "PASO 02 · JUGAR",
                title: "Instalá y jugá",
                description: "Elegí una versión de Minecraft, bajala y lanzala con tu cuenta offline. CmlLib descarga y verifica los archivos por vos.",
                bullets:
                [
                    "En Jugar, elegí una versión (podés incluir snapshots) y hacé clic en Instalar versión.",
                    "Para mods, instalá Fabric, Quilt, Forge o NeoForge desde Cliente modeado.",
                    "Cuando esté en Versiones instaladas, hacé clic en Jugar.",
                ],
                tip: "Cada instancia puede tener su propio Java y RAM: usá su botón Ajustes antes de iniciar.",
                actionLabel: "Abrir Jugar",
                actionTarget: "play",
                imageUri: "avares://TorettoLauncher/Assets/Tutorial/02-jugar.png"),
            new TutorialStepViewModel(
                index: 2,
                railTitle: "Mods y modpacks",
                railHint: "Cómo instalar",
                eyebrow: "PASO 03 · MODS Y MODPACKS",
                title: "Instalá mods y modpacks",
                description: "Los mods, texturas, shaders y modpacks se instalan desde Contenido. El launcher descarga, verifica y resuelve dependencias.",
                bullets:
                [
                    "Arriba elegí la instancia o versión donde querés instalar.",
                    "Entrá a Mods, Texturas, Shaders o Modpacks y recorré el catálogo con imágenes; también podés buscar o cargar más páginas.",
                    "Abrí un proyecto para ver qué incluye y hacé clic en Instalar.",
                    "Para un .mrpack local, usá Importar .mrpack; se crea una instancia aislada.",
                ],
                tip: "El catálogo muestra contenido compatible con la versión y el loader elegidos. Después se lanza desde Jugar.",
                actionLabel: "Abrir Contenido",
                actionTarget: "content",
                imageUri: "avares://TorettoLauncher/Assets/Tutorial/03-mods.png"),
            new TutorialStepViewModel(
                index: 3,
                railTitle: "Creá un servidor",
                railHint: "Cómo crear el tuyo",
                eyebrow: "PASO 04 · CREAR UN SERVIDOR",
                title: "Creá tu servidor",
                description: "El servidor corre en tu PC mientras el launcher esté abierto. Si ya instalaste un modpack, Servidores lo detecta para usarlo como base.",
                bullets:
                [
                    "Entrá a Servidores. Los modpacks instalados en Jugar aparecen en la tarjeta Modpacks instalados.",
                    "Para un servidor manual, hacé clic en Nuevo servidor y elegí versión, tipo, puerto, RAM, jugadores y MOTD.",
                    "Para partir de un modpack, hacé clic en su botón Crear servidor: la versión y el tipo se completan solos y los mods de servidor se instalan automáticamente.",
                    "Aceptá el EULA y creálo; cuando termine, hacé clic en Iniciar.",
                ],
                tip: "Fabric, Forge y NeoForge comparten mods, configs y skins automáticamente. Vanilla y Paper quedan en modo offline.",
                actionLabel: "Abrir Servidores",
                actionTarget: "servers",
                imageUri: "avares://TorettoLauncher/Assets/Tutorial/04-servidores.png"),
            new TutorialStepViewModel(
                index: 4,
                railTitle: "Invitá amigos",
                railHint: "IP, firewall y túnel",
                eyebrow: "PASO 05 · INVITAR AMIGOS",
                title: "Invitá a tus amigos",
                description: "Iniciá el servidor y copiá su dirección local, o activá el túnel de playit.gg para jugar por Internet sin abrir puertos.",
                bullets:
                [
                    "En la ficha del servidor mirá la tarjeta Dirección para invitar amigos.",
                    "Hacé clic en Copiar y pasales IP:puerto, por ejemplo 192.168.1.10:25565.",
                    "Para amigos fuera de tu red, usá la tarjeta Internet con playit.gg: vinculá tu cuenta una vez y el launcher crea la dirección pública.",
                    "Si Windows lo pide, permití Java y TorettoLauncher en el firewall.",
                ],
                tip: "La primera vez que activás el túnel se descarga el agente oficial de playit.gg y se abre el navegador para autorizar tu cuenta. Usá una cuenta con el email verificado; la app te muestra un aviso si falta. Después, la dirección pública aparece en la ficha del servidor.",
                actionLabel: "Abrir Servidores",
                actionTarget: "servers",
                imageUri: "avares://TorettoLauncher/Assets/Tutorial/05-invitar.png"),
            new TutorialStepViewModel(
                index: 5,
                railTitle: "Unite a un servidor",
                railHint: "Entrar a jugar",
                eyebrow: "PASO 06 · UNIRSE A UN SERVIDOR",
                title: "Unite al servidor de un amigo",
                description: "Si un amigo te pasó la IP de un servidor de TorettoLauncher, el launcher descarga lo necesario y te mete directo a la partida.",
                bullets:
                [
                    "En Jugar, escribí IP:puerto en Unirse por IP.",
                    "Hacé clic en Conectar: se descargan versión, mods y configs.",
                    "El servidor debe estar encendido y usar el gateway de TorettoLauncher. En Fabric, Forge y NeoForge se comparten skins.",
                ],
                tip: "Vanilla y Paper no tienen sincronización automática. Los servidores Fabric, Forge y NeoForge de TorettoLauncher sí.",
                actionLabel: "Abrir Jugar",
                actionTarget: "play",
                imageUri: "avares://TorettoLauncher/Assets/Tutorial/06-unirse.png"),
            new TutorialStepViewModel(
                index: 6,
                railTitle: "Cosméticos",
                railHint: "Opcional",
                eyebrow: "EXTRA · COSMÉTICOS",
                title: "Personalizá tu personaje",
                description: "Elegí skin y capa del catálogo de Mosaicary o subí las tuyas. Se aplican al jugar con tu cuenta offline.",
                bullets:
                [
                    "Abrí Cosmética y elegí una skin (o subí un PNG de 64 × 64 / 64 × 32).",
                    "Sumá una capa del catálogo o dejá Sin capa; probá la vista previa 3D.",
                    "Al iniciar Minecraft, authlib-injector las aplica en Vanilla, Fabric, Forge, NeoForge y Quilt.",
                ],
                tip: "En servidores Fabric, Forge y NeoForge de TorettoLauncher, los demás jugadores también ven tu skin y capa.",
                actionLabel: "Abrir Cosmética",
                actionTarget: "cosmetics",
                imageUri: "avares://TorettoLauncher/Assets/Tutorial/07-cosmeticos.png"),
        ];

        CurrentStep = Steps[0];
    }

    public IReadOnlyList<TutorialStepViewModel> Steps { get; }

    [ObservableProperty]
    public partial TutorialStepViewModel CurrentStep { get; set; } = null!;

    public bool CanGoPrevious => CurrentStep.Index > 0;

    public string ProgressLabel => $"PASO {CurrentStep.Index + 1} DE {Steps.Count}";

    public string NextLabel => CurrentStep.Index >= Steps.Count - 1 ? "Finalizar" : "Siguiente";

    partial void OnCurrentStepChanged(TutorialStepViewModel value)
    {
        OnPropertyChanged(nameof(CanGoPrevious));
        OnPropertyChanged(nameof(ProgressLabel));
        OnPropertyChanged(nameof(NextLabel));
        PreviousCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanGoPrevious))]
    private void Previous()
    {
        if (CurrentStep.Index <= 0)
        {
            return;
        }

        CurrentStep = Steps[CurrentStep.Index - 1];
    }

    [RelayCommand]
    private void Next()
    {
        if (CurrentStep.Index >= Steps.Count - 1)
        {
            _navigate("home");
            return;
        }

        CurrentStep = Steps[CurrentStep.Index + 1];
    }

    [RelayCommand]
    private void GoToSection()
    {
        _navigate(CurrentStep.ActionTarget);
    }

    [RelayCommand]
    private void Close()
    {
        _navigate("home");
    }
}
