# TorettoLauncher 0.17.0 — interfaz, tutorial y servidores compartidos

Fecha: 17 de diciembre de 2026.

Esta versión está centrada en la sensación de uso: movimiento con sentido, mejor respuesta al hover y al clic, navegación con teclado, tarjetas completas y una guía de uso para acompañar el launcher. Además, la sincronización automática y las skins compartidas se extendieron a servidores **Forge** y **NeoForge**, y la ficha del servidor muestra la dirección local lista para copiar.

## Cambios de interfaz

- **Transiciones de página** con fundido, deslizamiento vertical y easing cúbico.
- **Botones animados**: cambio de color suavizado, escala al pasar el cursor o presionar, y anillo de foco visible para navegación por teclado.
- **Guía rápida clickeable**: cada tarjeta es un botón completo; se eleva, cambia el borde y proyecta sombra al pasar el cursor.
- **Navegación con teclado**: `Ctrl+1` a `Ctrl+6` cambian de sección; los tooltips de la barra lateral indican el atajo.
- **Tarjeta Atajos en Ajustes**, con la lista de combinaciones.
- **Halo naranja en la sección activa**.
- **Animación de carga al abrir:** pantalla de apertura con el logo, un halo naranja pulsante y una barra de progreso; al terminar se desvanece y deja la interfaz lista. El overlay se retira de la ventana después del fundido para que no quede ninguna animación en bucle.
- **Entrada suave del fondo y del hero** al abrir la app. Después no hay animaciones en bucle: el uso de CPU en reposo medido en esta entrega fue de aproximadamente 0,02 s de CPU por cada 5 s, para no gastar recursos mientras el launcher está quieto.
- **Nombres accesibles** en la navegación y en los botones de ventana.
- Copias corregidas: la tarjeta de Inicio del túnel ahora aclara que playit.gg queda para una próxima etapa, y Ajustes ya no dice que la RAM por instancia esté pendiente.
- Se mantienen todas las funciones existentes y se agregan las mejoras de servidores y tutorial descritas en las secciones siguientes.

## Servidores e invitaciones

- **Sincronización automática y skins compartidas en servidores Fabric, Forge y NeoForge** creados con TorettoLauncher. El gateway publica el manifiesto con el loader y su versión, y los clientes se unen por IP desde **Jugar → Unirse por IP**.
- **Ficha del servidor con dirección para amigos**: muestra la IP local y el puerto, un botón **Copiar** que la manda al portapapeles y un aviso para iniciar el servidor antes de compartirla.
- **Tutorial integrado**: se abre automáticamente en el primer inicio y el paso de invitación usa la nueva tarjeta de dirección. La preferencia se guarda en `%APPDATA%\TorettoLauncher\preferences.json`.
- **Siguen en modo offline y sin sincronización:** Vanilla y Paper (y sus clientes). Quilt como servidor y los servidores híbridos continúan pendientes.
- **Probado en el gateway:** se levantó el servicio para Fabric, Forge y NeoForge y se consultó `/toretto/manifest`, verificando el loader, la versión y los archivos publicados.

## Tutorial, video y guía integrada

- **Tutorial integrado en el launcher** (barra lateral → **Tutorial** o **Inicio → Ver tutorial**): 7 pasos prácticos con capturas embebidas, navegación Anterior/Siguiente, selección directa de pasos, accesos directos a cada sección y cierre con Finalizar. El recorrido enseña a jugar, instalar mods y modpacks, crear un servidor, invitar amigos, unirse a un servidor y personalizar el personaje.
- `docs/TUTORIAL.md`: tutorial de uso paso a paso, actualizado con la sincronización en Fabric/Forge/NeoForge, la dirección local para invitar y la apertura automática del primer inicio.
- `docs/TUTORIAL.pdf`: versión PDF del tutorial con capturas (18 páginas).
- `docs/ui-demo.mp4`: video corto con el hover de una tarjeta, el clic completo, la transición a Ajustes y el regreso con `Ctrl+1`.
- `docs/ui-tutorial.mp4`: video recorrido de la interfaz de 30,9 s, con texto en pantalla y sin audio. Recorre la animación de la interfaz, la cuenta offline, versiones y loaders, contenido, servidores, multijugador, cosméticos, atajos y el cierre.
- `docs/TorettoLauncher-funciones-0.17.0.mp4`: **video completo de funciones** de 2:02, 1920×1080, 30 fps, H.264/AAC. Incluye la animación de carga, 12 capítulos y narración en español rioplatense (voz sintética `es-AR-TomasNeural`): inicio, cuenta y ajustes, jugar, contenido, servidores, invitaciones, multijugador, skins compartidas, modpacks en servidor, cosmética, cosméticos en el juego y tutorial.
- `docs/screenshots/ui-tutorial-poster.png` y `docs/screenshots/ui-tutorial-atajos.png`: portada y diapositiva de atajos del video de interfaz.
- `docs/screenshots/ui-motion.gif`: la misma interacción en GIF.
- `docs/screenshots/home.png`, `docs/screenshots/settings.png` y `docs/screenshots/splash.png`: capturas de la v0.17.0, incluida la pantalla de carga.
- `docs/screenshots/tutorial.png`, `tutorial-mods.png`, `tutorial-servidor.png` y `tutorial-invitar.png`: capturas de los pasos prácticos de la guía integrada.
- `docs/screenshots/server-invite.png`: la ficha de un servidor Forge real con la dirección para invitar, el gateway activo y la sesión del cliente en la consola.

## Verificación

- Compilación Debug y Release sin errores.
- La aplicación instalada informa versión `0.17.0.0` en el ejecutable y `0.17.0` en Ajustes.
- Se probaron los seis atajos `Ctrl+1…6` y cada uno abrió su sección correspondiente.
- Se probó el clic en una tarjeta completa de la guía y la transición de página; el video/GIF documenta el recorrido.
- Video de interfaz: 1920×1080, 30 fps, H.264, sin audio, 30,9 s; se muestrearon cuadros de todas las secciones.
- Video completo de funciones: 1920×1080, 30 fps, H.264/AAC, 2:02, 12 capítulos y narración en español; se comprobó la duración, la pista de audio y cuadros de todos los capítulos.
- Animación de carga: se comprobó en la app instalada que aparece al abrir, se desvanece y deja la pantalla de Inicio; el overlay se retira de la ventana al terminar.
- Tutorial integrado: se probó la apertura desde la barra lateral y desde Inicio, la selección directa de pasos, Anterior/Siguiente/Finalizar y el salto a una sección desde la guía. Con la preferencia vacía, el tutorial se abrió automáticamente al iniciar.
- Se probó la tarjeta de invitación con un servidor de prueba: mostró la IP local y el puerto, y el botón Copiar dejó esa dirección en el portapapeles.
- **Forge 67.0.6 / Minecraft 26.4 de punta a punta:** se creó el servidor desde el launcher, se inició con gateway y `online-mode=true`, se conectó un cliente con la sincronización automática y el log del servidor confirmó la sesión con authlib-injector (`TorettoSync logged in`). También se verificó el manifiesto del gateway para NeoForge.
- La app instalada mostró el tutorial en el primer inicio y volvió a Inicio en el segundo, con `preferences.json` marcado como visto.
- Se midió el uso de CPU en reposo después de la entrada inicial: 0,02 s en 5 s.
- El paquete portable `TorettoLauncher-0.17.0-portable.zip` se probó con instalación y desinstalación en una carpeta y claves de prueba; se conservaron los datos de usuario.
- El ejecutable y el ZIP finales se publicaron en `artifacts`.
- El setup alternativo de Inno Setup se compiló y se actualizó la captura de su interfaz, pero la instalación completa sigue bloqueada en este equipo por los permisos de Windows para binarios sin firmar. La firma de código sigue pendiente.

## Pendiente

- Firma de código del ejecutable y del Setup de Inno Setup.
- Túnel playit.gg y dirección pública para juego/texturas por internet.
- Servidores híbridos y Quilt en servidor.
- Términos, licencia del código propio, reemplazo de assets provisionales y más diseños de capas.
