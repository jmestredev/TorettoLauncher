# TorettoLauncher 1.0.2Beta — Tutorial de uso

![Inicio de TorettoLauncher](screenshots/home.png)

*Inicio de TorettoLauncher, con la guía rápida y la barra de navegación.*

TorettoLauncher es un launcher nativo de **Minecraft: Java Edition** para Windows. No necesita cuenta premium, no usa WebView y no abre un navegador para funcionar. La interfaz está pensada para tener todo a mano: cuenta, versiones, loaders, contenido, servidores, cosméticos y ajustes.

Esta guía recorre las tareas más comunes, de la primera vez que abrís el launcher hasta cómo invitás amigos a tu servidor.

> **Versión de esta guía:** 1.0.2Beta  
> **Descargar:** [GitHub Releases](https://github.com/jmestredev/TorettoLauncher/releases/latest) — Setup por usuario.  
> **Video de la interfaz:** [ui-demo.mp4](ui-demo.mp4) — muestra el hover de las tarjetas, el clic en toda la tarjeta, la transición de página y el regreso con `Ctrl+1`.  
> **Video completo de funciones:** [TorettoLauncher-funciones-0.17.0.mp4](TorettoLauncher-funciones-0.17.0.mp4) — recorrido de 2:02 con narración; corresponde a la versión 0.17.0 y las novedades de 1.0.2Beta están descritas en esta guía.

## Contenido

1. Antes de empezar
2. Abrir el launcher
3. Crear tu cuenta offline
4. Instalar y jugar Minecraft
5. Mods, texturas, shaders y modpacks
6. Crear y administrar servidores
7. Unirse a un servidor de TorettoLauncher
8. Cosméticos: skins y capas
9. Ajustes, atajos y movimiento
10. Datos, actualización y desinstalación
11. Problemas frecuentes
12. Video de la interfaz

---

## 1. Antes de empezar

- Necesitás **Windows 10/11 de 64 bits**.
- El ejecutable es autocontenido: no hace falta instalar .NET, Java ni un navegador.
- Para descargar versiones, Java, contenido, servidores y catálogos de cosméticos hace falta conexión a internet.
- Las cuentas son **offline**: no se piden email ni contraseña. Son una identidad local para jugar y se guardan en esta PC.
- Tus datos se guardan en `%APPDATA%\TorettoLauncher`. El juego usa la carpeta estándar `%APPDATA%\.minecraft`, salvo que configures otro directorio con `TORETTO_GAME_DIR`.
- El ejecutable todavía no está firmado. Windows puede mostrar un aviso de SmartScreen; verificá que el archivo sea el de esta entrega. La firma de código está en las etapas pendientes.

## 2. Abrir el launcher

Si ya ejecutaste el instalador, abrí **TorettoLauncher** desde el menú Inicio. Para instalarlo desde cero:

1. Descargá `TorettoLauncher-Setup-1.0.2Beta.exe` desde [GitHub Releases](https://github.com/jmestredev/TorettoLauncher/releases/latest).
2. Ejecutalo y seguí el asistente. La instalación es por usuario y no necesita permisos de administrador.
3. La app queda instalada en `%LOCALAPPDATA%\Programs\TorettoLauncher`; a partir de esta versión se actualiza automáticamente al cerrar el launcher cuando hay una versión nueva.

También existe la variante portable: descomprimís el ZIP, ejecutás `INSTALAR.cmd` y usás la app sin administrador. El ZIP portable no se autoactualiza.

La pantalla de Inicio muestra la guía rápida. Cada tarjeta de la guía es un botón completo: podés hacer clic en cualquier parte de la tarjeta o enfocarla con `Tab` y activarla con `Enter`.

Al abrir el launcher se muestra una animación de carga breve con el logo y una barra de progreso; al terminar se desvanece y aparece la pantalla de Inicio. La primera vez que se abre el launcher, se muestra automáticamente el **Tutorial** integrado. Después podés volver a abrirlo desde el ícono **Tutorial** de la barra lateral o desde **Ver tutorial** en Inicio.

La barra lateral de iconos muestra el nombre de cada sección al pasar el cursor. También podés navegar con el teclado.

## 3. Crear tu cuenta offline

Hacé clic en **Agregar cuenta** (arriba a la derecha) o en **Administrar cuenta** desde Inicio. Vas a llegar a Ajustes.

![Ajustes: cuenta offline y atajos](screenshots/settings.png)

*La cuenta offline se administra desde Ajustes; la tarjeta Atajos reúne las combinaciones de teclado.*

1. Escribí un nombre de jugador. Debe tener entre **3 y 16 caracteres** y usar solo letras, números o guion bajo.
2. Hacé clic en **Agregar**.
3. En la lista de cuentas, hacé clic en **Usar** para seleccionarla.

La cuenta activa aparece en la cabecera. Si después creás otra, podés cambiar entre ellas desde el mismo lugar. El nombre se usa también al entrar a los servidores, así que conviene que coincida con el que van a ver los demás jugadores.

## 4. Instalar y jugar Minecraft

Entrá a **Jugar** desde la barra lateral o tocando la tarjeta **Instalá tu versión** de Inicio.

### 4.1 Instalar una versión

En el panel **Instalar nueva versión** elegí una versión de Minecraft en la lista y, si querés, activá **Incluir snapshots**. Hacé clic en **Instalar versión** y esperá a que termine la descarga.

CmlLib descarga y verifica los archivos, y resuelve automáticamente el Java que necesita cada versión. Cuando termina, la versión aparece en **Versiones instaladas**, a la izquierda.

Para jugar, seleccioná una cuenta offline y hacé clic en **Jugar** en la fila de la versión.

### 4.2 Instalar loaders: Fabric, Quilt, Forge y NeoForge

En **Jugar**, más abajo, está el panel **Cliente modeado**. Elegí:

- la versión de Minecraft;
- el loader (**Fabric**, **Quilt**, **Forge** o **NeoForge**);
- la versión del loader, si querés cambiarla; el launcher propone automáticamente la recomendada o la más reciente.

Hacé clic en **Instalar loader** y esperá. Después la versión queda disponible en **Versiones instaladas**.

![Instalador de Fabric, Quilt, Forge y NeoForge](screenshots/play-loaders.png)

*El panel Cliente modeado permite instalar Fabric, Quilt, Forge o NeoForge.*

> **Nota sobre Quilt:** se instala correctamente, pero en versiones muy nuevas de Minecraft puede fallar al arrancar porque su ASM todavía no soporta Java 25. Forge y NeoForge 26.4 sí se probaron en cliente. Si Quilt no inicia en una versión, probá con otra versión de Minecraft o con Fabric.

### 4.3 Java y RAM por instancia

En las filas de instancias del panel **Versiones instaladas** hay un botón **Ajustes**. Abrilo para configurar:

- **RAM (MB)** para esa instancia;
- una ruta de **Java personalizado**, con el botón **Buscar**;
- la opción **Usar Java automático** para volver al comportamiento normal.

![Ajustes de Java y RAM por instancia](screenshots/play-instance-settings.png)

*Cada instancia puede tener su propia RAM y ruta de Java.*

Los cambios se aplican la próxima vez que iniciás esa instancia.

## 5. Mods, texturas, shaders y modpacks

Entrá a **Contenido**. Arriba de todo elegí el **destino**:

- una **instancia** aislada, para que el contenido quede solo en esa instancia;
- una **versión global**, para instalar en el `.minecraft` compartido.

Después elegí el tipo de contenido: **Mods**, **Texturas**, **Shaders** o **Modpacks**. Al entrar se carga un **catálogo** con proyectos del tipo elegido: se muestran imagen, autor, descripción, categorías y descargas. Podés navegar sin escribir nada, cargar más páginas hasta recorrer todo el catálogo compatible y cambiar el orden (más descargados, más recientes o actualizados). Si querés, usá el buscador para filtrar por nombre.

Hacé clic en una tarjeta para abrir el detalle: galería de imágenes, descripción completa, versiones/loaders y una sección **“Qué incluye”** según el tipo de contenido. Desde ahí, o desde la tarjeta, hacé clic en **Instalar**. El launcher descarga y verifica los archivos, y también instala las dependencias requeridas.

### 5.1 Contenido instalado

Cada destino lleva su propio registro de lo que instaló el launcher. En **Contenido instalado** podés ver qué archivos hay y administrarlos con:

- **Actualizar**: descarga la versión más reciente y reemplaza los archivos de la anterior;
- **Quitar**: elimina los archivos que pertenecen a ese ítem y que no estén compartidos.

![Contenido instalado con Actualizar y Quitar](screenshots/content-installed.png)

*El registro de contenido instalado permite actualizar o quitar lo que instaló el launcher.*

> Las dependencias se listan como ítems separados. Si quitás una dependencia que usan otros mods, esos mods pueden dejar de funcionar. El registro solo muestra lo que instaló TorettoLauncher; los archivos que agregues manualmente no aparecen.

### 5.2 Modpacks

En **Contenido → Modpacks** podés recorrer y buscar modpacks en Modrinth e instalarlos. El catálogo se puede paginar y ordenar, y cada proyecto muestra su galería y qué incluye. El launcher crea una instancia aislada con su loader, versión y overrides.

También podés importar un archivo local con el botón **Importar .mrpack**:

- detecta automáticamente si el paquete es de **Fabric, Forge, NeoForge o Quilt**;
- detecta la versión exacta del loader;
- aplica los `overrides` y `client-overrides`;
- crea una instancia nueva, sin mezclarla con tus otras instalaciones.

![Importación local de un modpack .mrpack](screenshots/content-modpacks.png)

*Importación local de un .mrpack con detección automática del loader.*

> Reimportar un modpack no borra automáticamente mods o configs viejos que no venían en el paquete nuevo.

## 6. Crear y administrar servidores

Entrá a **Servidores** y hacé clic en **Nuevo servidor**. Elegí:

- **nombre** del servidor;
- **versión de Minecraft**;
- **tipo de servidor**: Vanilla, Paper, Fabric, Forge o NeoForge;
- **puerto**, **RAM (MB)** y **jugadores máximos**;
- **MOTD** (el texto que se muestra en la lista de servidores).

Antes de crearlo tenés que aceptar el **EULA de Minecraft**. El servidor se descarga e instala por su cuenta.

![Servidores Forge y NeoForge creados desde el launcher](screenshots/servers-modded.png)

*Los servidores Forge y NeoForge se instalan y administran desde el launcher.*

Con el servidor seleccionado podés iniciarlo, detenerlo, abrir su carpeta, abrir la carpeta de contenido y usar la consola para enviar comandos en vivo. Al cerrar el launcher, los servidores se cierran de forma ordenada.

### 6.1 Crear un servidor desde un modpack detectado

Si ya instalaste un modpack en **Jugar**, al entrar a **Servidores** el launcher lo detecta automáticamente y muestra la tarjeta **Modpacks instalados**. Ahí aparecen el nombre del pack, su versión de Minecraft, el loader y la cantidad de mods. Hacé clic en **Crear servidor**:

1. Se abre el asistente con la versión de Minecraft y el tipo de servidor ya completados según el modpack.
2. Elegí nombre, puerto, RAM y jugadores. Aceptá el EULA y hacé clic en **Crear servidor**.
3. El launcher crea el servidor con el loader exacto del pack, descarga su `.mrpack` original (o usa la copia guardada) e instala solo los mods y configs del lado servidor. Puede tardar si el modpack tiene muchos mods.

Los packs de Modrinth descargan la versión exacta que tenés instalada. Los packs importados localmente guardan una copia del `.mrpack` para reutilizarla. Si un pack aparece con **No disponible**, el motivo se muestra debajo: por ejemplo, Quilt todavía no se puede usar como servidor, o un pack local viejo necesita reimportarse para guardar su `.mrpack`.

> El servidor hereda la versión y el loader del modpack; el launcher no mezcla archivos de otras instancias.

### 6.2 Importar un modpack en un servidor

En la ficha de un servidor **Fabric, Forge o NeoForge** aparece el botón **Importar modpack .mrpack**. El launcher:

- descarga los mods del lado servidor;
- omite los que estén marcados como exclusivos de cliente;
- aplica `overrides` y `server-overrides`;
- actualiza automáticamente la versión del loader del servidor si hace falta.

![Importar un modpack .mrpack en un servidor Forge](screenshots/servers-modpack-import.png)

*Importación de un modpack en un servidor Forge, con overrides aplicados.*

Los servidores **Fabric, Forge y NeoForge** usan `online-mode=true` y el gateway de TorettoLauncher para compartir contenido y skins entre jugadores que entren con el launcher. Los servidores **Vanilla y Paper** quedan en modo offline y no sincronizan contenido ni comparten skins automáticamente. Un servidor externo sin gateway tampoco se puede sincronizar.

Para invitar amigos en la misma red, iniciá el servidor y compartí la dirección que muestra su ficha: la IP local y el puerto. El botón **Copiar** la deja en el portapapeles. Si Windows pregunta, permití el paso por el firewall.

![Dirección para invitar amigos en la ficha del servidor](screenshots/server-invite.png)

### 6.3 Jugar por Internet con playit.gg

En la ficha del servidor, la tarjeta **Internet con playit.gg** permite activar un túnel sin abrir puertos:

1. Hacé clic en **Activar túnel**.
2. La primera vez se abre playit.gg en el navegador para vincular la cuenta. Iniciá sesión con una cuenta de playit.gg y verificá el email si falta; la app te avisa si la cuenta quedó sin verificar o como invitada.
3. La app descarga el agente oficial firmado, crea el túnel y muestra la **dirección pública**. Usá **Copiar invitación** para pasarle la dirección y los pasos a un amigo.
4. Iniciá el servidor y compartí la invitación. Los amigos entran con TorettoLauncher en **Jugar → Unirse por IP**.

La vinculación se hace una sola vez por PC. Si la cuenta es nueva, playit.gg puede tardar unos minutos en publicar la dirección pública; la app avisa y podés refrescar con **Actualizar túneles**.

> **Limitación del túnel gratuito:** playit.gg permite la conexión de juego Minecraft en el plan gratuito, pero no transporta HTTP. Por eso la sincronización automática de mods/configs y las skins compartidas siguen funcionando en red local, pero no cruzan este túnel. Para conservar la sincronización por Internet hay que abrir el puerto directamente o usar un túnel TCP/HTTPS de playit Premium. La app muestra esta limitación en la tarjeta del túnel.

## 7. Unirse a un servidor de TorettoLauncher

En **Jugar**, dentro de **Sincronización automática**, escribí la dirección `IP:puerto` de un servidor **Fabric, Forge o NeoForge de TorettoLauncher** y hacé clic en **Conectar**.

![Unirse por IP y sincronización automática](screenshots/join-server.png)

*Unirse por IP: el launcher sincroniza el servidor y entra con Quick Play.*

El launcher:

1. consulta el manifiesto del servidor;
2. descarga y verifica los mods, configs y recursos;
3. crea o actualiza una instancia aislada para ese servidor;
4. configura Quick Play y entra directamente a la partida.

El servidor tiene que estar creado desde TorettoLauncher y estar encendido. Este flujo no funciona con servidores externos que no tengan el gateway. Para Internet hace falta abrir el puerto directamente (el gateway se encarga del resto); el túnel gratuito de Minecraft de playit.gg sirve para entrar al juego, pero no transporta la sincronización HTTP. Si intentás sincronizar por esa dirección, la app te explica que necesitás puerto directo o playit Premium.

## 8. Cosméticos: skins y capas

Entrá a **Cosmética** y asegurate de tener una cuenta activa.

![Armario de cosméticos con catálogo de skins](screenshots/cosmetics.png)

*Armario de cosméticos con catálogo de skins y vista previa 3D.*

- En **Skin** podés elegir una skin del catálogo de Mosaicary, subir una propia en PNG de **64 × 64** o **64 × 32** y elegir el modelo **clásico** o **delgado**.
- En **Capas** podés elegir una capa del catálogo, subir una propia en PNG de **64 × 32** o dejar **Sin capa**.
- La vista previa 3D permite rotar, acercar y caminar con la skin.

La capa y la skin se guardan por cuenta. El launcher las inyecta en Minecraft con **authlib-injector 1.2.8** y un servidor Yggdrasil local, así que funcionan en **Vanilla, Fabric, Forge, NeoForge y Quilt**, sin instalar un mod de cliente.

![Capas propias y catálogo de capas](screenshots/cosmetics-capes.png)

*Capas propias y catálogo de capas, con la opción Sin capa.*

La primera vez, authlib-injector se descarga desde su release oficial y necesita internet. Si no se puede descargar y el juego es Fabric, el launcher intenta el respaldo con CustomSkinLoader; si no, inicia sin cosméticos.

![Skin y capa dentro de Minecraft](screenshots/cosmetics-in-game.png)

*Skin y capa aplicadas en Minecraft 26.4 Vanilla mediante authlib-injector.*

En servidores **Fabric, Forge y NeoForge de TorettoLauncher** con `online-mode=true`, los demás jugadores también ven tu skin y tu capa. En servidores externos o clientes vanilla no se comparten automáticamente.

## 9. Ajustes, atajos y movimiento

En **Ajustes** podés administrar las cuentas offline, ver el estado de Java y memoria, consultar la versión del launcher y usar la tarjeta **Atajos**.

- `Ctrl+1`: Inicio
- `Ctrl+2`: Jugar
- `Ctrl+3`: Servidores
- `Ctrl+4`: Contenido
- `Ctrl+5`: Cosmética
- `Ctrl+6`: Ajustes

La interfaz usa animaciones puntuales al interactuar:

- las páginas entran con un fundido y un deslizamiento con easing;
- los botones cambian de color y escalan al pasar el cursor o presionar;
- las tarjetas de la guía se elevan y proyectan sombra al pasar el cursor, y se pueden activar con un clic en cualquier parte;
- los controles enfocados con teclado muestran un anillo naranja;
- el fondo y el hero tienen una entrada suave al abrir la app y después quedan quietos.

Las animaciones no quedan en un bucle permanente: en reposo la interfaz no consume CPU de forma continua. El video de la sección 12 muestra el movimiento real.

## 10. Datos, actualización y desinstalación

- **Cuentas offline:** `%APPDATA%\TorettoLauncher\accounts.json`.
- **Servidores locales:** `%APPDATA%\TorettoLauncher\servers`.
- **Instancias aisladas:** `%APPDATA%\TorettoLauncher\instances`.
- **Cosméticos:** `%APPDATA%\TorettoLauncher\cosmetics`.
- **Preferencias:** `%APPDATA%\TorettoLauncher\preferences.json` (por ejemplo, si el tutorial ya fue visto).
- **Caché:** `%APPDATA%\TorettoLauncher\cache`.
- **Juego y Java:** `%APPDATA%\.minecraft` (o `TORETTO_GAME_DIR`).

Para **actualizar** la app, ejecutá el instalador nuevo o `INSTALAR.cmd`. Se reemplazan los archivos de la aplicación y se conservan cuentas, servidores, instancias y cosméticos. La actualización todavía es manual; no hay auto-updater.

Para **desinstalar**, usá **Aplicaciones instaladas** de Windows o el acceso directo **Desinstalar TorettoLauncher**. Por defecto se conservan los datos de `%APPDATA%\TorettoLauncher`. Si también querés borrarlos, ejecutá `uninstall.ps1` con el parámetro `-RemoveUserData` desde una terminal.

## 11. Problemas frecuentes

- **Windows muestra SmartScreen o bloquea el ejecutable:** el binario no está firmado. Verificá que sea esta entrega y que el archivo no haya sido alterado.
- **No aparece la lista de versiones de Mojang:** revisá la conexión y usá **Recargar** en Jugar.
- **No puedo iniciar el juego:** asegurate de tener una cuenta offline seleccionada y a la versión instalada.
- **Quilt no arranca en una versión nueva de Minecraft:** es una limitación actual de Quilt/ASM. Probá otra versión o Fabric.
- **Un servidor no inicia:** revisá que el puerto no esté ocupado y que Windows no esté bloqueando Java. El launcher resuelve Java automáticamente.
- **No se comparten skins o contenido en mi servidor:** solo los servidores Fabric, Forge y NeoForge de TorettoLauncher usan el gateway y `online-mode=true`. Vanilla, Paper y los servidores externos no lo hacen.
- **No puedo jugar por internet:** el túnel playit.gg está pendiente. Por ahora el servidor funciona en la red local.
- **Mods del servidor:** en servidores Fabric, Forge y NeoForge de TorettoLauncher, los jugadores que entren con el launcher reciben los mods automáticamente. Si se conectan con un cliente externo, necesitan la misma versión del loader y los mismos mods.
- **Formato de skin o capa inválido:** las skins deben ser PNG de 64 × 64 o 64 × 32; las capas, PNG de 64 × 32.

## 12. Video de la interfaz

![Animación de hover, clic y transición](screenshots/ui-motion.gif)

*Clip de la interfaz: hover, clic en la tarjeta, transición y regreso con Ctrl+1.*

En el video **ui-demo.mp4** se ve:

1. la interfaz de Inicio;
2. el hover sobre la tarjeta **Cuenta offline**;
3. un clic en toda la tarjeta, que navega a Ajustes;
4. el regreso a Inicio con `Ctrl+1`.

El video está en la misma carpeta que esta guía. Es un clip de la versión 0.17.0.

Para un recorrido completo por todas las funciones, mirá **TorettoLauncher-funciones-0.17.0.mp4** (2:02, con narración en español): incluye la animación de carga, cuenta y ajustes, versiones y loaders, contenido, servidores, invitaciones, multijugador, skins compartidas, modpacks en servidor, cosmética, cosméticos dentro del juego y tutorial integrado.

---

Más información técnica, créditos y limitaciones: [README del proyecto](../README.md) y [notas de la versión 0.17.0](RELEASE-0.17.0.md). Los créditos de terceros están en [THIRD-PARTY-NOTICES.md](../THIRD-PARTY-NOTICES.md).
