# TorettoLauncher 0.16.0 — cierre de esta etapa

Fecha: 17 de diciembre de 2026.

Esta etapa cierra el contenido aislado por instancia, la actualización/desinstalación de contenido, los loaders de cliente (Fabric, Quilt, Forge y NeoForge), la importación y actualización de modpacks en cliente y servidor, y el empaquetado de escritorio.

## Artefactos

- **Instalador portable (verificado):** `artifacts/TorettoLauncher-0.16.0-portable.zip`.
  - Contiene `TorettoLauncher.exe`, `README.md`, `THIRD-PARTY-NOTICES.md`, `INSTALAR.cmd`, `install.ps1` y `uninstall.ps1`.
  - Instala por usuario en `%LOCALAPPDATA%\Programs\TorettoLauncher`, crea accesos directos y registra la desinstalación en Aplicaciones instaladas.
- **Setup alternativo de Inno Setup:** `artifacts/installer/TorettoLauncher-Setup-0.16.0.exe`.
  - Compilado con Inno Setup 6.7.3.
  - En este equipo Windows bloqueó el binario sin firmar (SmartScreen y acceso denegado al registro de desinstalación); no se pudo completar su instalación. Queda listo para reevaluarse con firma de código.
- **Ejecutable publicado:** `artifacts/win-x64/TorettoLauncher.exe`.
- **Checksums:** `artifacts/SHA256SUMS.txt`.

## Verificación de esta entrega

- La publicación Release `win-x64` autocontenida terminó correctamente.
- El ZIP portable se extrajo y se instaló con `INSTALAR.cmd` en una carpeta de prueba, con claves de registro y accesos directos de prueba.
- Se verificaron los archivos instalados, los accesos directos de Inicio, la entrada de desinstalación y la ejecución del desinstalador.
- El desinstalador eliminó archivos, accesos directos y la clave de registro, y conservó `%APPDATA%\TorettoLauncher`.
- El Setup de Inno Setup se compiló, pero su ejecución completa no se pudo validar por las restricciones de Windows indicadas.
- La captura del Setup está en `docs/screenshots/installer.png`.

## Pendiente para las próximas etapas

- Firma de código del ejecutable y del Setup de Inno Setup para poder usar el instalador estándar en equipos con SmartScreen/Smart App Control.
- Túnel playit.gg y dirección pública para texturas/juego por internet.
- Sincronización automática y skins compartidas en servidores Forge y NeoForge, servidores híbridos y Quilt en servidor.
- Términos, licencia del código propio, reemplazo de assets provisionales y más diseños de capas.
