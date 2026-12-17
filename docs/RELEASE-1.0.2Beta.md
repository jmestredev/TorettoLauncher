# TorettoLauncher 1.0.2Beta

Fecha: 17 de diciembre de 2026

Esta versión agrega la detección automática de modpacks instalados para preparar
servidores locales desde la sección **Servidores**.

## Novedades

### Servidores desde modpacks instalados

- Al entrar a **Servidores**, el launcher detecta las instancias de modpack que ya
  están instaladas en **Jugar** y muestra la tarjeta **Modpacks instalados**.
- Cada tarjeta muestra nombre, versión de Minecraft, loader, versión del loader y
  cantidad de mods.
- El botón **Crear servidor** abre el asistente con la versión de Minecraft y el
  tipo de servidor ya completados según el modpack. Solo quedan por revisar nombre,
  puerto, RAM, jugadores, MOTD y el EULA.
- Al crear el servidor, el launcher:
  - usa la versión exacta del loader del modpack;
  - descarga la versión exacta del `.mrpack` desde Modrinth o usa una copia local
    guardada;
  - instala solo los archivos de servidor, omitiendo los marcados como exclusivos
    de cliente;
  - aplica `overrides` y `server-overrides`;
  - descarta el servidor si la instalación del modpack no se completa.
- Cada instalación de modpack guarda una copia de su `.mrpack` en la caché local
  para poder reutilizarla en la creación de servidores, incluso si el pack se
  importó desde un archivo local.
- La tarjeta también indica por qué un pack no se puede usar todavía: los paquetes
  Quilt no se pueden iniciar como servidor y un modpack local antiguo sin copia
  del `.mrpack` tiene que reimportarse.

### Cambios internos

- `ServerCreateRequest` admite fijar una versión exacta de loader al crear el
  servidor.
- `ModpackService` detecta instancias de modpack, resuelve el paquete original y
  cachea el `.mrpack` para servidores.
- La barra y los mensajes del asistente muestran el progreso de la descarga del
  servidor, la descarga del modpack y la instalación de sus archivos.
- La versión de la aplicación se actualizó a **1.0.2Beta**.

## Instalación

- Las copias instaladas con el Setup de 1.0.1Beta o superior siguen actualizándose
  automáticamente desde GitHub Releases: el Setup nuevo se descarga, se verifica
  por SHA-256 y se instala al cerrar el launcher.
- El Setup y el ZIP portable se publican en
  [GitHub Releases](https://github.com/jmestredev/TorettoLauncher/releases).

## Limitaciones conocidas

- **Quilt como servidor:** los modpacks Quilt se detectan, pero todavía no se
  pueden usar para crear un servidor; la tarjeta muestra el motivo.
- **Modpacks locales anteriores:** si un modpack local se importó antes de esta
  versión y no tiene su `.mrpack` guardado, aparece como **No disponible** hasta
  reimportarlo desde Contenido → Modpacks.
- **Descarga del modpack:** si el `.mrpack` no está en la caché local, hace falta
  conexión a Internet para descargar la versión exacta desde Modrinth. El servidor
  no se crea hasta que el paquete esté validado.
- **Túnel gratuito de playit.gg:** la conexión de juego funciona, pero la
  sincronización HTTP de contenido y las skins compartidas por Internet siguen
  necesitando un túnel TCP/HTTPS (playit Premium) o abrir el puerto directamente.
