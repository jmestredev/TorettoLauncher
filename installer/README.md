# Instalador de TorettoLauncher

Esta carpeta contiene el empaquetado de escritorio de TorettoLauncher.

## Archivos

- `TorettoLauncher.iss`: script de Inno Setup 6/7. Instala por usuario en `%LOCALAPPDATA%\Programs\TorettoLauncher`, crea accesos directos de Inicio (y Escritorio si se marca la tarea) y genera el desinstalador.
- `install.ps1`: instalador portable por usuario. Copia la app, crea accesos directos y registra la entrada de desinstalación en Aplicaciones instaladas. Acepta `-Silent`, `-NoLaunch`, `-NoDesktopShortcut`, `-InstallDir`, `-RegistryKey` y `-ShortcutGroup`.
- `uninstall.ps1`: desinstalador portable. Elimina archivos, accesos directos y la entrada del registro. Conserva `%APPDATA%\TorettoLauncher`; con `-RemoveUserData` elimina también los datos de usuario.
- `INSTALAR.cmd`: lanzador de doble clic para `install.ps1`. Reenvía los argumentos recibidos.

## Compilar

Desde la raíz del repo:

```powershell
powershell -ExecutionPolicy Bypass -File tools\build-release.ps1 `
  -IsccPath "C:\Program Files (x86)\Inno Setup 6\ISCC.exe"
```

Eso publica `artifacts\win-x64\TorettoLauncher.exe`, compila `artifacts\installer\TorettoLauncher-Setup-1.0.1Beta.exe`, arma `artifacts\TorettoLauncher-1.0.1Beta-portable.zip` y escribe `artifacts\SHA256SUMS.txt`.

El setup de Inno Setup se puede compilar solo, después de publicar la app:

```powershell
ISCC.exe installer\TorettoLauncher.iss /DMyAppVersion=1.0.1Beta /DMyAppVersionNumeric=1.0.1.0
```

## Flujo portable

El ZIP portable tiene los archivos de la app y los scripts de esta carpeta en la raíz. Para instalar:

```powershell
.\INSTALAR.cmd
```

o, sin interfaz, por ejemplo:

```powershell
.\INSTALAR.cmd -Silent -NoLaunch -NoDesktopShortcut
```

La ruta de instalación por defecto es `%LOCALAPPDATA%\Programs\TorettoLauncher`; una actualización ejecuta el mismo flujo y no toca `%APPDATA%\TorettoLauncher`. El ZIP también se puede descomprimir y usar directamente con `TorettoLauncher.exe` sin instalar.

## Verificación

El flujo portable se probó de extremo a extremo: instalación en una carpeta de prueba, creación de accesos directos y de la entrada de desinstalación, ejecución del desinstalador desde la carpeta instalada y conservación de `%APPDATA%\TorettoLauncher`.

El Setup de Inno Setup se compila correctamente, pero en el entorno de desarrollo este Windows bloqueó el binario sin firmar (SmartScreen y acceso denegado al registro de desinstalación), por lo que su instalación completa no se pudo validar. Queda listo para usarse cuando el ejecutable y el Setup estén firmados; mientras tanto, el instalador portable es la ruta verificada. La firma de código está listada en las etapas pendientes del README principal.
