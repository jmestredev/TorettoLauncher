# TorettoLauncher

Launcher de **Minecraft: Java Edition** para Windows, construido como una **app de escritorio nativa** con Avalonia UI (.NET 10) y CmlLib.Core. No usa WebView2, no abre un navegador y no necesita una página web para cargar la interfaz.

**Tutorial de uso:** [PDF](docs/TUTORIAL.pdf) · [Markdown](docs/TUTORIAL.md) · [Video de interfaz (31 s)](docs/ui-tutorial.mp4) · [Video completo de funciones (2:02, con narración)](docs/TorettoLauncher-funciones-0.17.0.mp4) · [Clip de animaciones](docs/ui-demo.mp4)

**Descargar / instalar:** [GitHub Releases](https://github.com/jmestredev/TorettoLauncher/releases/latest). Descargá `TorettoLauncher-Setup-1.0.2Beta.exe` y ejecutalo; es una instalación por usuario que no necesita permisos de administrador.

**Publicar una versión futura:** [docs/RELEASING.md](docs/RELEASING.md) explica cómo compilar, subir el Setup y hacer que las copias instaladas se actualicen solas.

**Tutorial integrado:** abrí **Tutorial** en la barra lateral o **Ver tutorial** en Inicio. Son 7 pasos prácticos para jugar, instalar mods, crear servidores e invitar amigos, con capturas, navegación Anterior/Siguiente y accesos directos a cada sección. La primera vez que se abre el launcher, el tutorial se muestra automáticamente; después queda siempre disponible en la barra lateral.

![Animación de carga al abrir](docs/screenshots/splash.png)

![Inicio](docs/screenshots/home.png)

![Biblioteca de contenido con Modrinth](docs/screenshots/content.png)

![Contenido instalado dentro de una instancia Forge, con Actualizar y Quitar](docs/screenshots/content-installed.png)

![Modpacks en Modrinth](docs/screenshots/modpacks.png)

![Minecraft con 124 mods cargados desde una instancia de modpack](docs/screenshots/modpack-game.png)

![Servidor con sincronización automática](docs/screenshots/server-sync.png)

![Unirse por IP y instancias aisladas](docs/screenshots/join-server.png)

![Jugador conectado al servidor](docs/screenshots/server-connected.png)

![Servidores Forge y NeoForge creados desde el launcher](docs/screenshots/servers-modded.png)

![Dirección para invitar amigos en la ficha del servidor](docs/screenshots/server-invite.png)

![Importar un modpack .mrpack en un servidor Forge](docs/screenshots/servers-modpack-import.png)

![Ajustes de Java y RAM por instancia](docs/screenshots/play-instance-settings.png)

![Selector de snapshots y versiones de Minecraft](docs/screenshots/play-snapshots.png)

![Instalador de Fabric, Quilt, Forge y NeoForge](docs/screenshots/play-loaders.png)

![Importación local de modpacks .mrpack](docs/screenshots/content-modpacks.png)

![Armario de cosméticos con catálogo de skins y vista previa 3D](docs/screenshots/cosmetics.png)

![Skin y capa dentro de Minecraft 26.4 Vanilla, sin mods (vista de espaldas)](docs/screenshots/cosmetics-in-game.png)

![Skin y capa dentro de Minecraft 26.4 Vanilla, sin mods (vista de frente)](docs/screenshots/cosmetics-in-game-front.png)

![Skin y capa dentro de Minecraft 26.4 Fabric (vista de espaldas)](docs/screenshots/cosmetics-in-game-fabric.png)

![Capas propias y catálogo de capas de Mosaicary](docs/screenshots/cosmetics-capes.png)

![Skins y capas compartidas entre jugadores en un servidor Fabric 26.4](docs/screenshots/multiplayer-shared-skins.png)

![Otro jugador viendo la skin del segundo jugador](docs/screenshots/multiplayer-shared-skins-other.png)

## Estado actual (v1.0.2Beta)

La app nativa ya puede lanzar Minecraft con una cuenta offline, administrar servidores locales, instalar modpacks, sincronizar automáticamente el contenido de un servidor y **llevar los cosméticos al juego en cualquier versión**: el catálogo de skins y capas de Mosaicary se previsualiza en 3D, se combina con las capas propias y se aplica en Minecraft (Vanilla, Fabric, Forge, NeoForge o Quilt) con authlib-injector y un servidor Yggdrasil local. En los servidores **Fabric, Forge y NeoForge de TorettoLauncher** la skin y la capa también se comparten entre todos los jugadores que entren con el launcher. El fork anterior basado en Tauri/SJMCL quedó archivado aparte como referencia y no forma parte de esta app.

Esta versión suma la **detección automática de modpacks instalados** para crear servidores desde la sección Servidores, además del **catálogo navegable de contenido** (mods, texturas, shaders y modpacks con imágenes, detalle y “qué incluye”), el **túnel integrado de playit.gg** para invitar amigos por Internet sin abrir puertos, y **autoactualización desde GitHub Releases**. La instalación es por usuario y conserva cuentas, servidores e instancias. Notas de esta versión: [RELEASE-1.0.2Beta.md](docs/RELEASE-1.0.2Beta.md).

> Limitación del plan gratuito: el túnel Minecraft de playit.gg deja pasar el juego, pero no HTTP. La sincronización automática de mods/configs y las skins compartidas siguen funcionando en red local; para Internet hace falta abrir el puerto (directo) o un túnel TCP/HTTPS de playit Premium. El túnel está integrado y probado para la conexión de juego.

### Implementado

- Shell nativo con tema oscuro, acento naranja, barra lateral de iconos con tooltips y título propio.
- Navegación nativa entre **Inicio**, **Jugar**, **Servidores**, **Contenido**, **Cosmética**, **Tutorial** y **Ajustes**, con atajos **Ctrl+1…6** y foco visible para teclado.
- **Cuentas offline** reales: alta, selección, eliminación y persistencia en `%APPDATA%\TorettoLauncher\accounts.json`, con UUID offline estándar.
- **Jugar con CmlLib.Core:**
  - consulta las **releases** de Mojang y permite incluir **snapshots** con un interruptor;
  - detecta las versiones ya instaladas en `%APPDATA%\.minecraft\versions`;
  - descarga/verifica archivos con progreso en la UI;
  - resuelve Java automáticamente o usa un Java elegido por el jugador;
  - lanza Minecraft con la cuenta offline seleccionada.
- **Perfiles de cliente y loaders:**
  - detecta para cada versión instalada su versión base de Minecraft y su loader;
  - instalador integrado para **Fabric, Quilt, Forge y NeoForge** desde Jugar, eligiendo el loader y la versión de Minecraft;
  - usa automáticamente la versión recomendada de Forge, la última de NeoForge y la estable/primera de Quilt; la instalación de Forge no abre páginas externas;
  - probado con Fabric **0.20.1** sobre **26.4**, Forge **67.0.6** sobre **26.4**, NeoForge **26.4.0.34-beta** sobre **26.4** y Quilt **0.20.0-beta.9** sobre **26.3** (instalación; su arranque en 26.3 depende de una actualización de Quilt porque su ASM no soporta Java 25).
- **Instancias aisladas:**
  - cada instancia tiene su propia carpeta de `mods`, `config`, `resourcepacks`, `shaderpacks` y `saves`;
  - las librerías, assets, versiones y runtime se comparten con `.minecraft` mediante enlaces de directorio, sin duplicar archivos;
  - se lanzan con su propio directorio de juego;
  - cada instancia tiene un botón **Ajustes** para configurar **RAM (MB)** y una ruta de **Java personalizado** (con búsqueda de `java.exe`/`javaw.exe` o vuelta a Java automático); se guarda en `instance.json` y se aplica al lanzar.
- **Biblioteca de contenido (Modrinth):**
  - búsqueda e instalación de **mods**, **packs de texturas**, **shaders** y **modpacks**;
  - filtros automáticos por versión de Minecraft y loader;
  - descarga directa desde el CDN de Modrinth con verificación **SHA1/SHA512**;
  - resolución e instalación automática de **dependencias requeridas** de mods;
  - **contenido suelto aislado por instancia:** el selector Instancia/Versión decide si los mods, texturas y shaders se instalan dentro de una instancia (su carpeta propia) o en `.minecraft` cuando se elige una versión global;
  - **registro de contenido instalado por destino:** lista de lo instalado por el launcher en la instancia/versión seleccionada, con botones **Actualizar** y **Quitar**; al actualizar se reemplazan los archivos de la versión anterior y al quitar se eliminan los archivos no compartidos;
  - probado con Sodium, Mod Menu (instaló también Fabric API y Placeholder API), Faithful 64x, Complementary Reimagined y Mouse Tweaks instalado dentro de una instancia Forge.
  - **catálogo navegable de todo Modrinth:** al entrar a Contenido se carga automáticamente el catálogo del tipo seleccionado, con imágenes reales, autor, descripción, categorías y descargas. Se puede seguir cargando páginas hasta agotar todos los proyectos compatibles (no solo los populares), con orden por descargas, novedades o actualizaciones. Al abrir un proyecto se ve una ficha con galería seleccionable, descripción larga, versiones/loaders, destino y una sección **“Qué incluye”** adaptada a mods, texturas, shaders o modpacks. La búsqueda manual sigue disponible y los resultados muestran miniaturas y acceso al detalle.
- **Modpacks:**
  - búsqueda de modpacks en Modrinth e **importación local de archivos `.mrpack`** desde Contenido → Modpacks;
  - detección automática del loader del modpack (**Fabric, Forge, NeoForge o Quilt**) y de su versión exacta;
  - descarga del `.mrpack`, aplicación de `overrides` y `client-overrides`, e instalación en una **instancia aislada nueva**;
  - probada la importación local de modpacks Forge 67.0.6 y NeoForge 26.4.0.34-beta en 26.4, cada uno con su instancia y overrides propios;
  - instalación verificada de **Vulkan Optimized** para Minecraft 26.4 con Fabric 0.20.1;
  - el juego abrió con **124 mods** cargados;
  - cada modpack instalado guarda una copia de su `.mrpack` en la caché local para reutilizarla al crear un servidor, incluso cuando el pack se importó desde un archivo local.
- **Sincronización automática de servidores:**
  - los servidores **Fabric, Forge y NeoForge** publican automáticamente un manifiesto con su versión, loader, mods y configs;
  - el manifiesto y los archivos se sirven en el **mismo `IP:puerto` del juego** mediante un gateway que distingue HTTP de Minecraft y reenvía las conexiones del juego al servidor interno;
  - el jugador escribe la IP:puerto en **Jugar → Unirse por IP**;
  - el launcher descarga y verifica los archivos, crea/actualiza una instancia aislada, configura Quick Play y **entra directo al servidor**;
  - probado de punta a punta con un servidor Fabric 26.4 con 6 mods y configs (el jugador `TorettoTest` se conectó automáticamente) y con un servidor **Forge 67.0.6 sobre 26.4**: el cliente instaló Forge, sincronizó y entró a la partida; el log del servidor confirmó la sesión con authlib-injector (`TorettoSync logged in`);
  - el contenido removido del servidor se limpia de la instancia del jugador al volver a sincronizar.
- **Gestor de servidores locales:**
  - creación de servidores **Vanilla**, **Paper**, **Fabric**, **Forge** y **NeoForge**;
  - selector de versión, nombre, puerto, RAM, MOTD, máximo de jugadores y aceptación obligatoria del EULA;
  - descarga automática del servidor desde Mojang, PaperMC, Fabric, Forge y NeoForge;
  - **servidores Forge y NeoForge:** descarga y ejecuta el instalador oficial en modo headless, instala el loader recomendado, crea la carpeta `mods` y arranca el servidor con los archivos de argumentos del loader;
  - **servidores desde modpacks instalados:** al entrar a Servidores se detectan las instancias de modpack de Jugar y se muestra una tarjeta con botón **Crear servidor**. El launcher crea el servidor con la versión y el loader exactos del pack, resuelve su `.mrpack` original (descarga la versión exacta de Modrinth o usa la copia guardada) e instala solo los archivos de servidor, omitiendo los marcados como cliente y aplicando `overrides` y `server-overrides`;
  - **importación de modpack `.mrpack` en servidores Fabric, Forge y NeoForge:** sigue disponible para archivos locales; detecta loaders y versiones, actualiza automáticamente la versión del loader del servidor si hace falta, descarga los mods del lado servidor (omite los marcados para cliente), y aplica `overrides` y `server-overrides`;
  - `eula.txt` y `server.properties` generados con `white-list=false`; los servidores Fabric, Forge y NeoForge usan autenticación, sincronización de contenido y skins compartidas de TorettoLauncher (`online-mode=true`), mientras Vanilla y Paper quedan en modo offline;
  - **skins y capas compartidas en servidores Fabric, Forge y NeoForge:** el gateway expone una API Yggdrasil compartida en el mismo puerto del juego; cada jugador que entra con TorettoLauncher sube su skin/capa y el resto las ve en la partida;
  - **dirección para invitar amigos:** la ficha de cada servidor muestra la IP local y el puerto, con botón **Copiar** y un aviso para iniciar el servidor antes de compartirla;
  - **túnel integrado con playit.gg:** desde la ficha del servidor se activa el túnel sin abrir puertos. El launcher descarga y verifica el agente oficial firmado, vincula la cuenta una sola vez, crea los túneles de los servidores y muestra la dirección pública para invitarlos por Internet. Incluye aviso para verificar el email de la cuenta de playit.gg; el plan gratuito sirve para la conexión de juego (no para HTTP). Se probó la vinculación del agente y un handshake real de Minecraft a través del túnel;
  - consola en vivo y envío de comandos;
  - cierre ordenado del servidor al cerrar el launcher.
- **Armario de cosméticos:**
  - skin base propia y subida de skins PNG de **64 × 64** o **64 × 32** con validación;
  - **catálogo de skins clickeable** alimentado por la API pública de **Mosaicary**: no hace falta escribir nombres de jugadores; se puede paginar con “Cargar más skins”, el PNG se descarga solo al elegir una skin, y el catálogo muestra su crédito/enlace;
  - selector de modelo de skin **clásico** o **delgado**, guardado por cuenta;
  - **catálogo de capas** con la misma galería y paginación que las skins, alimentado por la API pública de Mosaicary;
  - **subida de capas propias** PNG de 64 × 32 con validación, botón “Subir capa” y persistencia por cuenta;
  - 4 capas propias más “sin capa” y capas personalizadas;
  - **vista previa 3D** nativa con animación de caminata, rotación y zoom, usando MinecraftSkinRender (MIT);
  - selección persistente por cuenta en `%APPDATA%\TorettoLauncher\cosmetics`, incluso después de cambiar de cuenta o reiniciar la app;
  - **cosméticos dentro de Minecraft en todas las versiones:** el launcher inicia un servidor **Yggdrasil local** que firma la skin y la capa con una clave RSA, y arranca Minecraft con **authlib-injector 1.2.8** como agente Java. No requiere Fabric ni ningún mod de cliente;
  - funciona con **Vanilla, Fabric, Forge, NeoForge y Quilt** (y en versiones globales e instancias aisladas) porque solo necesita el agente Java y la sesión offline;
  - probado en **Minecraft 26.4 Vanilla**, **Minecraft 26.4 Fabric Loader 0.20.1** y **Minecraft 26.3 Vanilla** con una skin del catálogo y una capa;
  - **respaldo:** si authlib-injector no puede iniciarse en una versión Fabric compatible, se intenta CustomSkinLoader 15.1;
  - las **bandanas fueron eliminadas** a pedido; el armario queda con skins y capas;
  - en servidores Fabric de TorettoLauncher se compartieron skin y capa entre dos jugadores en Minecraft 26.4 con `online-mode=true`; Forge y NeoForge usan el mismo API Yggdrasil del gateway (la sesión y la entrada de un cliente Forge se validaron en esta entrega).
- **Interfaz animada y cómoda:** transición de páginas con fundido, deslizamiento y easing suave; botones con escala, cambio de color animado y anillo de foco; tarjetas de la guía completamente clickeables con elevación y sombra al pasar el cursor; resplandor ambiental y halo del hero con entrada suave; atajos **Ctrl+1…6**, tooltips con la sección y su atajo, y tarjeta **Atajos** en Ajustes.
- **Animación de carga al abrir:** pantalla de apertura con el logo, un halo naranja pulsante y una barra de progreso; al terminar se desvanece y deja la interfaz lista. La animación se elimina de la ventana después del fundido para no quedar en bucle en reposo.
- **Tutorial integrado:** sección **Tutorial** en la barra lateral y botón **Ver tutorial** en Inicio, con 7 pasos prácticos (cuenta y juego, mods y modpacks, crear un servidor, invitar amigos, unirse a un servidor y cosméticos), capturas embebidas, navegación **Anterior/Siguiente**, salto directo a cada sección y **Finalizar** para volver a Inicio. Se abre automáticamente en el primer inicio del launcher.
- Lanzamiento real probado con **Minecraft 26.4**.
- Publicación en un único ejecutable autocontenido para Windows (`TorettoLauncher.exe`), sin requerir .NET instalado globalmente.
- **Instalador, actualización y desinstalación:** instalador portable (`INSTALAR.cmd` + `install.ps1`/`uninstall.ps1`) que copia la app a `%LOCALAPPDATA%\Programs\TorettoLauncher`, crea accesos directos y registra la desinstalación en Aplicaciones instaladas. También se incluye el Setup de Inno Setup 6. Para usuarios nuevos, el Setup descargable está en GitHub Releases.
- **Autoactualización:** la copia instalada consulta GitHub Releases al iniciar. Si hay una versión nueva, descarga el Setup oficial y verifica su SHA-256; cuando cerrás el launcher, instala la actualización en silencio. En la ventana se muestra un banner discreto con la versión lista. La próxima vez que lo abras ya usás la versión nueva. El ejecutable y el instalador no están firmados, así que Windows puede mostrar SmartScreen.

### Siguientes etapas

- **Sincronización automática y skins por Internet en el túnel gratuito:** playit.gg permite el tráfico de Minecraft en el plan gratuito, pero no HTTP; además, el túnel TCP del mismo servicio requiere Premium. Para conservar la sincronización automática por Internet sin abrir puertos se puede sumar un segundo túnel HTTP gratuito (por ejemplo Cloudflare Quick Tunnel) o usar playit Premium.
- **Servidores híbridos** y **Quilt en servidor**. Quilt ya está instalable en cliente, pero su carga en versiones muy nuevas depende de que Quilt publique compatibilidad.
- **Skins para clientes vanilla o servidores externos:** los servidores de TorettoLauncher comparten skins entre jugadores que usan el launcher; para que las vean clientes vanilla o servidores ajenos hace falta un plugin/mod en el servidor o un backend global, que queda fuera de esta etapa.
- Más diseños de capas propias.
- **Firma de código** (certificado de confianza) para el ejecutable y el Setup de Inno Setup; por ahora son binarios sin firmar, Windows puede mostrar SmartScreen y el Setup no completa la instalación en este equipo. El instalador portable ya funciona sin firma mediante Windows PowerShell.
- Términos propios, licencia del código de la app y reemplazo de assets provisionales.

### Limitaciones actuales

- La sincronización automática de contenido y las skins compartidas funcionan en servidores **Fabric, Forge y NeoForge** creados con TorettoLauncher. **Vanilla y Paper** no publican contenido ni comparten skins; **Quilt en servidor** y los servidores híbridos todavía no están implementados. Un servidor sin gateway (por ejemplo, uno externo que no use TorettoLauncher) tampoco se puede sincronizar.
- En los servidores Forge y NeoForge, los mods del lado servidor se publican al iniciar. Los jugadores deben usar el mismo loader y recibir los mods por la sincronización del launcher; si se conectan con un cliente externo, necesitan instalar manualmente la misma versión del loader y los mismos mods.
- Quilt en cliente se instala desde Jugar; en Minecraft 26.3 el arranque falló por una limitación de Quilt (su ASM no soporta Java 25). Forge 26.4 y NeoForge 26.4 sí arrancan en cliente, y sus servidores 26.4 arrancan y crean mundo correctamente.
- El gateway no usa autenticación ni cifrado: cualquiera que conozca la IP puede descargar los mods y configs publicados. Usalo solo con personas de confianza y revisá qué hay en `config` antes de compartir (puede contener tokens o contraseñas de mods).
- El host debe permitir a **TorettoLauncher** a través del firewall de Windows para el puerto del servidor; Windows puede pedirlo la primera vez que inicia un servidor con gateway.
- Los modpacks de cliente se pueden instalar desde Modrinth o importar localmente (Fabric, Forge, NeoForge o Quilt). En servidores se puede partir de un modpack detectado en Jugar (Fabric, Forge o NeoForge) o importar un `.mrpack` local. Los modpacks detectados usan el `.mrpack` original; los Quilt todavía no se pueden usar como servidor. Un modpack local importado antes de esta versión y sin copia del `.mrpack` puede aparecer como no disponible hasta reimportarlo. Reimportar un modpack no borra automáticamente mods o configs viejos que no estén en el nuevo paquete.
- El registro de contenido instalado solo incluye lo que instaló TorettoLauncher en ese destino; los archivos preexistentes en las carpetas no aparecen en la lista, y las dependencias se registran como ítems separados (quitar una dependencia puede afectar a otros mods que la usen).
- authlib-injector se descarga la primera vez que se usan los cosméticos y el servidor Yggdrasil local tiene que seguir activo mientras el launcher está abierto. Si no hay internet y el agente no está en caché, se intenta el respaldo de CustomSkinLoader en Fabric o el juego se inicia sin cosméticos.
- El agente Java cubre versiones Vanilla y de loaders compatibles con authlib-injector 1.2.8; las versiones futuras de Minecraft pueden requerir una actualización del agente.
- El catálogo de skins depende de **Mosaicary** y necesita internet la primera vez; las imágenes de portada y los PNG elegidos se guardan en caché local. Mosaicary puede cambiar su API o sus condiciones; el crédito/enlace se muestra en la misma pantalla del catálogo.
- En servidores **Fabric, Forge y NeoForge** de TorettoLauncher, la partida usa `online-mode=true` con la autenticación de TorettoLauncher: los jugadores deben entrar con el launcher (las cuentas offline siguen funcionando). Los servidores **Vanilla y Paper** quedan en modo offline y no comparten skins; los clientes vanilla y los servidores externos no ven estas texturas.
- El túnel gratuito de Minecraft de playit.gg solo transporta protocolo Minecraft. La conexión de juego funciona, pero la sincronización HTTP de mods/configs y las skins compartidas no cruzan ese túnel; por Internet requieren abrir el puerto directamente o un túnel TCP/HTTPS de playit Premium. En la red local siguen funcionando normal.
- El túnel de playit.gg no está pensado para servidores 24/7 con la app cerrada: el agente corre mientras el launcher está abierto y los túneles se crean para los servidores guardados. Si el usuario cierra el launcher, los servidores locales también se detienen.
- Cualquiera con acceso HTTP al gateway puede subir un perfil de skin para un nombre; el servidor confía en los clientes de TorettoLauncher. Usalo solo con personas de confianza.
- La autoactualización solo se activa en copias instaladas con el Setup (no en el ZIP portable ni en ejecuciones de desarrollo). El ejecutable y el instalador no están firmados, así que Windows puede mostrar SmartScreen; en ese caso hay que elegir “Más información → Ejecutar de todas formas”.
- Los usuarios necesitan una cuenta de playit.gg con el email verificado para usar todas las funciones del túnel. La app muestra un aviso con acceso directo a playit.gg cuando la cuenta vinculada está como invitado o sin verificar.

## Stack

- **UI:** Avalonia UI 12 + XAML, tema oscuro personalizado.
- **Lógica:** C# / .NET 10, MVVM con CommunityToolkit.Mvvm.
- **Núcleo de Minecraft:** CmlLib.Core 4.1.0 (MIT) + CmlLib.Core.Installer.Forge 2.0.0 (MIT) para Forge/NeoForge + HtmlAgilityPack 1.11.48 (MIT, dependencia transitiva).
- **Cosméticos:** MinecraftSkinRender 1.3.0 (MIT, OpenGL) + SkiaSharp/Silk.NET; authlib-injector 1.2.8 (AGPL-3.0-or-later con excepción AUTHLIB-INJECTOR, descargado en tiempo de ejecución) para inyectar las texturas en Minecraft en todas las versiones; CustomSkinLoader 15.1 (GPL-3.0-only) como respaldo opcional en Fabric.
- **Catálogo de skins y capas:** API pública de Mosaicary — https://mosaicary.com/developers — sin clave ni cuenta; se muestra crédito en la pantalla del catálogo.
- **Contenido:** Modrinth API + Fabric Meta API; catálogo con búsqueda paginada, galerías y metadatos; imágenes cacheadas en `%APPDATA%\TorettoLauncher\cache\modrinth-images`.
- **Túnel:** playit.gg; agente oficial `playitd` 2.1.1 descargado bajo demanda, verificado por SHA-256 y ejecutado como proceso hijo con IPC por stdio. Cada usuario autoriza su propia cuenta; la app no comparte credenciales ni túneles.
- **Actualizaciones:** GitHub Releases + `UpdateService` propio; verificación SHA-256 y helper de PowerShell para instalar el Setup al cerrar.
- **Instancias:** directorios aislados con librerías/assets/versiones compartidas mediante junctions de Windows.
- **Servidores:** descargas oficiales de Mojang, PaperMC, Fabric, Forge y NeoForge; instaladores Forge/NeoForge en modo headless; Java resuelto con CmlLib.
- **Sincronización:** manifiesto JSON + gateway HTTP/Minecraft en el puerto del juego.
- **Persistencia actual:** JSON local para cuentas, servidores, instancias, cosméticos y preferencias (por ejemplo, si el tutorial ya fue visto).
- **Publicación:** ejecutable autocontenido `win-x64`, instalador Inno Setup y ZIP portable con `INSTALAR.cmd`.

## Cómo ejecutar

El ejecutable publicado está en:

```text
artifacts/win-x64/TorettoLauncher.exe
```

También quedó instalada una copia en:

```text
%LOCALAPPDATA%\Programs\TorettoLauncher\TorettoLauncher.exe
```

Para compilar desde el código:

```powershell
dotnet restore
dotnet run
```

Para publicar de nuevo:

```powershell
dotnet publish -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:DebugType=None -p:DebugSymbols=false -o artifacts\win-x64
```

Se necesita el SDK de .NET 10.

## Interfaz y atajos

La interfaz usa movimiento contenido para no estorbar: las páginas entran con fundido y deslizamiento, los botones reaccionan al hover y al clic, las tarjetas de la guía se elevan suavemente y los accesos activos tienen un halo naranja. El fondo y el hero tienen una entrada breve al abrir la app y después quedan quietos: todas las demás animaciones se activan con la interacción, así que en reposo no hay bucles de animación ni consumo continuo de CPU. Los paneles de la guía son botones completos, así que se puede hacer clic en cualquier parte de la tarjeta y también activarlos con teclado.

| Atajo | Sección |
| --- | --- |
| `Ctrl+1` | Inicio |
| `Ctrl+2` | Jugar |
| `Ctrl+3` | Servidores |
| `Ctrl+4` | Contenido |
| `Ctrl+5` | Cosmética |
| `Ctrl+6` | Ajustes |

Los atajos también se muestran en la tarjeta **Atajos** de Ajustes y en los tooltips de la barra lateral.

![Hover en una tarjeta de la guía, clic en toda la tarjeta y transición a Ajustes](docs/screenshots/ui-motion.gif)

![Atajos de navegación en Ajustes](docs/screenshots/settings.png)

## Tutorial integrado

El launcher incluye la guía dentro de la app, sin depender de archivos externos. Se abre desde el ícono **Tutorial** de la barra lateral o desde **Ver tutorial** en Inicio.

- Recorrido en 7 pasos: cuenta offline, instalar y jugar, mods y modpacks, crear un servidor, invitar amigos, unirse a un servidor y cosméticos.
- Cada paso combina una captura, una explicación, consejos y un botón para ir a la sección correspondiente.
- La guía es práctica: explica cómo jugar, cómo instalar mods, cómo crear un servidor y cómo invitar a tus amigos.
- La navegación es con **Anterior/Siguiente**; el último paso muestra **Finalizar** y vuelve a Inicio.
- Si salís a otra sección, el launcher recuerda el paso del tutorial en el que estabas.

![Tutorial integrado en el launcher](docs/screenshots/tutorial.png)

![Tutorial: instalá mods y modpacks](docs/screenshots/tutorial-mods.png)

![Tutorial: creá tu servidor](docs/screenshots/tutorial-servidor.png)

![Tutorial: invitá a tus amigos](docs/screenshots/tutorial-invitar.png)

El tutorial escrito y el video siguen disponibles como material de apoyo.

## Instalación, actualización y desinstalación

Artefactos de la versión **1.0.2Beta**:

- **Setup para usuarios (recomendado):** publicado en [GitHub Releases](https://github.com/jmestredev/TorettoLauncher/releases/latest) como `TorettoLauncher-Setup-1.0.2Beta.exe`.
- **Instalador portable:** `artifacts/TorettoLauncher-1.0.2Beta-portable.zip`.
- **Build local del Setup:** `artifacts/installer/TorettoLauncher-Setup-1.0.2Beta.exe` (después de ejecutar `tools\build-release.ps1`).
- Checksums: `artifacts/SHA256SUMS.txt`.

Los binarios no están firmados. Windows puede mostrar SmartScreen al ejecutar un Setup descargado; se puede continuar con “Más información → Ejecutar de todas formas”. La instalación del Setup es por usuario y no necesita administrador. La firma de código queda pendiente.

![Setup de Inno Setup de TorettoLauncher](docs/screenshots/installer.png)

*El Setup de Inno Setup instala por usuario. Si Windows muestra SmartScreen al ejecutarlo, se puede continuar con “Más información → Ejecutar de todas formas”.*

Para instalar con el instalador portable, descomprimilo y ejecutá `INSTALAR.cmd` (o `powershell -ExecutionPolicy Bypass -File install.ps1`). El instalador:

- copia `TorettoLauncher.exe`, el README y las notas de terceros a `%LOCALAPPDATA%\Programs\TorettoLauncher`;
- crea los accesos directos de Inicio y Escritorio (el de Escritorio se puede omitir con `-NoDesktopShortcut`);
- registra la app y su desinstalador en **Aplicaciones instaladas** (clave `HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\TorettoLauncher`);
- se puede ejecutar con `-Silent` para instalaciones desatendidas.

**Actualizar** en una copia instalada con el Setup es automático: la app consulta GitHub Releases, descarga el Setup nuevo, verifica su SHA-256 y lo aplica al cerrar el launcher; al abrirlo de nuevo ya está la versión nueva. También se puede ejecutar manualmente un Setup nuevo sobre la instalación existente. **Desinstalar** se hace desde Aplicaciones instaladas o con el acceso directo `Desinstalar TorettoLauncher`; por defecto se conservan los datos de `%APPDATA%\TorettoLauncher` (el script admite `-RemoveUserData` si además se quiere borrar todo).

El paquete portable se puede usar sin instalar ejecutando directamente `TorettoLauncher.exe` desde la carpeta extraída.

Para regenerar todos los artefactos:

```powershell
powershell -ExecutionPolicy Bypass -File tools\build-release.ps1 `
  -IsccPath "C:\Program Files (x86)\Inno Setup 6\ISCC.exe"
```

El script publica el ejecutable, compila el setup de Inno Setup, arma el ZIP portable y actualiza `artifacts\SHA256SUMS.txt`. El instalador Inno Setup también se puede compilar solo con:

```powershell
ISCC.exe installer\TorettoLauncher.iss /DMyAppVersion=1.0.2Beta /DMyAppVersionNumeric=1.0.2.0
```

## Estructura

```text
Models/        Cuentas, versiones, instancias, contenido, servidores, manifiestos y cosméticos
Services/      CmlLib, Modrinth, modpacks, instancias, gateway, sincronización, catálogo de skins y cosméticos para Minecraft
ViewModels/    Navegación, juego, contenido, servidores y armario de cosméticos
Views/         Shell nativa y páginas en XAML
Styles/        Colores y estilos globales
Assets/Brand/  Icono, banner y arte propio de TorettoLauncher
Assets/Cosmetics/ Skins, capas y previews propios
installer/     Script de Inno Setup, instalación portable y desinstalación
tools/         Generador de los assets de cosméticos y build-release.ps1
docs/          Capturas
```

## Datos locales

- Cuentas offline: `%APPDATA%\TorettoLauncher\accounts.json`.
- Servidores locales: `%APPDATA%\TorettoLauncher\servers\<id>`.
- Instancias aisladas: `%APPDATA%\TorettoLauncher\instances\<id>\instance.json`.
- Juego y Java: `%APPDATA%\.minecraft` (la carpeta estándar de Minecraft), salvo que se defina `TORETTO_GAME_DIR` para pruebas o modo portable.
- Contenido suelto descargado: `%APPDATA%\.minecraft\mods`, `resourcepacks` y `shaderpacks`.
- Cada instancia de modpack o de servidor guarda su propio contenido en `%APPDATA%\TorettoLauncher\instances\<id>`.
- Armario de cosméticos: `%APPDATA%\TorettoLauncher\cosmetics\profile-<uuid>.json` y, si hay skin o capa personalizada/importada, `%APPDATA%\TorettoLauncher\cosmetics\<uuid>\skin.png` y `cape.png`.
- Caché de authlib-injector: `%APPDATA%\TorettoLauncher\cache\authlib-injector\authlib-injector-1.2.8.jar` (se descarga del release oficial cuando hace falta). El servidor Yggdrasil local escucha solo en `127.0.0.1` en un puerto efímero mientras el launcher está abierto.
- Caché del catálogo de skins: `%APPDATA%\TorettoLauncher\cache\skins-catalog\pictures` (portadas de Mosaicary) y `skins` (PNG elegidos), con clave derivada de la URL de origen.
- Respaldo de cosméticos (solo si authlib-injector falla en Fabric): `%APPDATA%\TorettoLauncher\cache\cosmetics\CustomSkinLoader_Universal-15.1.jar`; en la carpeta de juego se publican `mods\CustomSkinLoader_Universal-15.1.jar`, `CustomSkinLoader\CustomSkinLoader.json` y `CustomSkinLoader\LocalSkin\{skins,capes}\<cuenta>.png`.
- Túnel: secreto del agente y logs en `%APPDATA%\TorettoLauncher\playit\playit.toml`, `playitd.log` y `playitd-stderr.log`. El binario oficial verificado está en `%LOCALAPPDATA%\TorettoLauncher\playit\playitd.exe`.
- Autoactualización: estado del último chequeo en `%APPDATA%\TorettoLauncher\update-state.json`; instaladores descargados y logs en `%LOCALAPPDATA%\TorettoLauncher\updates`.

## Seguridad del servidor

Los servidores **Fabric, Forge y NeoForge** de TorettoLauncher funcionan con `online-mode=true` y la autenticación del gateway para que las skins y capas se compartan entre jugadores; los jugadores entran con TorettoLauncher, aunque sigan usando cuentas offline sin premium. Los servidores **Vanilla** y **Paper** siguen en modo offline (`online-mode=false`), donde cualquiera puede entrar con un nombre y suplantarlo. En ambos casos compartí la dirección solo con personas de confianza.

Cuando un servidor con gateway arranca, el gateway reemplaza temporalmente el puerto público del servidor por uno interno en `127.0.0.1` y publica en el puerto original tanto el manifiesto como el tráfico de Minecraft. Al detenerlo, `server.properties` vuelve al puerto público configurado.

## Nota sobre las capturas

Las capturas de contenido, modpacks y sincronización se tomaron con datos de prueba (Vulkan Optimized, un servidor Fabric de prueba, la cuenta `TorettoTest` y un cliente sincronizado). La prueba de integración Forge 26.4 usó el servidor `Forge Sync Test`, la cuenta temporal `TorettoSync` y una versión Forge de cliente; al terminar se eliminaron también el servidor, la instancia, la cuenta y la versión Forge de prueba, y `.minecraft` volvió a sus versiones originales. Las capturas del armario se tomaron con cuentas offline temporales, las skins `Frog in suit` y `Skin base Toretto` de Mosaicary / TorettoLauncher, capas propias y una capa del catálogo de Mosaicary; las capturas dentro del juego se tomaron en Minecraft 26.4 Vanilla y 26.4 Fabric con authlib-injector 1.2.8, sin instalar mods en `.minecraft\mods`. Las capturas de multijugador se tomaron en un servidor Fabric 26.4 de TorettoLauncher con `online-mode=true`, dos clientes simultáneos (`Toretto` y `TorettoTest`) y el API Yggdrasil del gateway; se verificó que cada cliente ve la skin y la capa del otro. Las capturas de Jugar se tomaron con la cuenta offline temporal `CapeTest`, una instancia de prueba de Minecraft 26.4 y el snapshot `26.4.1-rc-4`; la capa personalizada se cargó desde un PNG local de prueba. La prueba de loaders instaló y lanzó Forge **67.0.6** y NeoForge **26.4.0.34-beta** en cliente, e instaló Quilt **0.20.0-beta.9** en 26.3 (el lanzamiento falló por una limitación de Quilt). La importación local se probó con paquetes `.mrpack` mínimos de Forge 67.0.6 y NeoForge 26.4.0.34-beta; se verificaron el loader detectado, la instancia creada y los overrides extraídos. La importación de modpacks en servidores se probó en Forge: se descargó un archivo de servidor, se omitió uno marcado como `client-only`, se aplicaron `overrides` y `server-overrides`, y el loader del servidor se actualizó automáticamente de **67.0.6 a 67.0.5**; después el servidor volvió a arrancar y creó mundo con el loader nuevo. La instalación aislada de contenido suelto se probó instalando **Mouse Tweaks** dentro de una instancia Forge, verificando su archivo en `mods`, el registro `.toretto-content.json`, la actualización y el borrado posterior tanto del archivo como del registro. Los servidores Forge y NeoForge de prueba se crearon desde el launcher, arrancaron y generaron mundo en 26.4; se detuvieron y se eliminaron junto con las demás pruebas. Los datos de prueba, los mundos temporales, los servidores, las instancias, el perfil cosmético, las versiones de loader instaladas para probar y las cachés temporales se eliminaron al terminar; authlib-injector y los respaldos de CustomSkinLoader se descargan en tiempo de ejecución.

## Inspiración y límites

La estética se inspira en launchers de escritorio modernos y oscuros, con barra lateral, tarjetas y home tipo dashboard. No se reutilizó código, UI, backend ni assets de RealMC ni de Reality Launcher. Los iconos de sistema usan la fuente de Windows; la marca, el logo y el arte de la cabecera son propios de TorettoLauncher.

## Créditos de terceros

Ver [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
