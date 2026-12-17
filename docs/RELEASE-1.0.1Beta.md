# TorettoLauncher 1.0.1Beta

Fecha: 17 de diciembre de 2026

Esta es la primera versión pública de TorettoLauncher. La app pasa a distribuirse
desde GitHub Releases con un instalador por usuario y actualizaciones automáticas.

## Novedades

### Catálogo de contenido

- Catálogo navegable en **Contenido** para mods, texturas, shaders y modpacks.
- Se carga automáticamente, sin necesidad de escribir una búsqueda, respetando la
  versión y el loader del destino seleccionado.
- Tarjetas con imagen real, autor, descripción, categorías y descargas.
- Ficha de detalle con galería seleccionable, descripción larga, versiones/loaders
  compatibles y una sección **“Qué incluye”** distinta para cada tipo de contenido.
- Los resultados de la búsqueda manual también muestran miniaturas y permiten abrir
  el detalle.
- Paginación del catálogo para navegar todos los proyectos de Modrinth, con orden
  por descargas, novedades o actualizaciones.

### Túnel para servidores con playit.gg

- En la ficha de cada servidor aparece la tarjeta **Internet con playit.gg** con un
  botón para activar el túnel.
- El launcher descarga el agente oficial firmado de playit.gg, verifica su SHA-256,
  vincula la cuenta una sola vez y crea automáticamente un túnel Minecraft Java por
  servidor.
- La dirección pública se puede copiar como invitación lista para enviar.
- Los jugadores no abren puertos ni instalan nada: usan la dirección en la tarjeta
  del servidor.
- Aviso en la app para verificar el email de playit.gg y aviso específico si la
  cuenta quedó vinculada como invitada.
- Se probó la vinculación del agente y el tráfico Minecraft a través del túnel con
  un handshake real.

### Actualización automática

- La app instalada consulta GitHub Releases al iniciar.
- Si hay una versión nueva, descarga el Setup, verifica su SHA-256 y lo instala en
  silencio cuando se cierra el launcher.
- La próxima vez que se abre ya está la versión nueva.
- El ZIP portable y las ejecuciones de desarrollo no se actualizan solos.

### Instalación

- Nuevo Setup por usuario para Windows x64, sin requerir permisos de administrador.
- Instalación en `%LOCALAPPDATA%\Programs\TorettoLauncher`.
- Accesos directos, desinstalador y registro en Aplicaciones instaladas.
- El ZIP portable sigue disponible.

## Correcciones y ajustes

- La animación de carga inicial se mantiene y se retira al terminar.
- Textos del tutorial integrado actualizados para mencionar el catálogo y el túnel.
- Versión de la aplicación actualizada a **1.0.1Beta**.

## Limitaciones conocidas

- **Sincronización automática y skins por Internet:** el túnel gratuito de Minecraft
  de playit.gg solo transporta protocolo Minecraft. La conexión de juego funciona,
  pero la sincronización HTTP de mods/configs y las skins compartidas no cruza ese
  túnel. En red local funciona normal; por Internet requiere abrir el puerto
  directamente o un túnel TCP/HTTPS de playit Premium.
- **Cuenta de playit.gg:** se recomienda usar una cuenta con el email verificado y
  no continuar como invitado; la app muestra un aviso cuando falta la verificación.
- **Túnel TCP/HTTPS:** playit.gg lo exige con Premium. La verificación del email es
  necesaria para algunas funciones, pero no habilita el túnel TCP gratuito.
- El ejecutable y el Setup no están firmados. Windows puede mostrar SmartScreen; hay
  que elegir “Más información → Ejecutar de todas formas”.
- **Servidores y loaders:** Quilt en servidor, servidores híbridos y skins para
  clientes vanilla o servidores externos siguen pendientes.
- **Quilt en cliente:** en Minecraft 26.3 su arranque depende de que Quilt publique
  compatibilidad con Java 25.
- Los videos y el tutorial PDF actuales corresponden a la versión 0.17.0; los textos
  y el tutorial integrado de la app sí incluyen las novedades de esta versión.

## Cómo actualizar desde versiones anteriores

Si ya tenías instalada una versión anterior con el instalador portable, ejecutá una
vez el nuevo Setup de GitHub Releases. A partir de esta versión, las copias
instaladas con el Setup se actualizan automáticamente. Los datos de
`%APPDATA%\TorettoLauncher` se conservan.
