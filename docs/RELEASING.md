# Publicar una actualización

La autoactualización de TorettoLauncher usa **GitHub Releases** del repositorio
`jmestredev/TorettoLauncher`. Las copias instaladas con el Setup consultan esa lista
al iniciar, descargan el Setup nuevo, verifican su SHA-256 y lo instalan en silencio
al cerrar el launcher.

## 1. Preparar la versión

En `TorettoLauncher.csproj` actualizá los cuatro campos juntos:

```xml
<Version>1.0.2</Version>
<AssemblyVersion>1.0.2.0</AssemblyVersion>
<FileVersion>1.0.2.0</FileVersion>
<InformationalVersion>1.0.2Beta</InformationalVersion>
<TorettoReleaseLabel>1.0.2Beta</TorettoReleaseLabel>
```

- `Version` es la versión numérica del paquete.
- `FileVersion` se usa para los datos de versión del Setup; tiene que ser numérica.
- `InformationalVersion` es la etiqueta que lee la app para comparar contra el tag de
  GitHub Releases.
- `TorettoReleaseLabel` es la etiqueta que usa `tools\build-release.ps1` para nombrar
  el Setup y el ZIP. Normalmente coincide con `InformationalVersion`.

Actualizá también las etiquetas visibles de versión de la app si corresponde
(`MainViewModel.AppVersion` y la tarjeta de versión de Ajustes) y creá una nota de
versión en `docs/RELEASE-<etiqueta>.md`.

## 2. Compilar

```powershell
powershell -ExecutionPolicy Bypass -File tools\build-release.ps1 `
  -IsccPath "C:\Program Files (x86)\Inno Setup 6\ISCC.exe"
```

El script genera:

- `artifacts\win-x64\TorettoLauncher.exe`
- `artifacts\installer\TorettoLauncher-Setup-<etiqueta>.exe`
- `artifacts\TorettoLauncher-<etiqueta>-portable.zip`
- `artifacts\SHA256SUMS.txt`

## 3. Publicar el release

El tag debe ser la etiqueta con una `v` delante. El Setup tiene que estar adjunto al
release; la app lo busca por el nombre `TorettoLauncher-Setup-*.exe`.

```powershell
$label = "1.0.2Beta"
gh release create "v$label" `
  "artifacts\installer\TorettoLauncher-Setup-$label.exe" `
  "artifacts\TorettoLauncher-$label-portable.zip" `
  "artifacts\SHA256SUMS.txt" `
  --title "TorettoLauncher $label" `
  --notes-file "docs\RELEASE-$label.md"
```

- No uses un release **draft**: la app lo ignora.
- No cambies el contenido de un tag ya publicado; publicá una versión nueva.
- GitHub calcula un digest SHA-256 del asset. La app también acepta el
  `SHA256SUMS.txt` adjunto como respaldo.
- Si el Setup se sube antes que el resto de los assets, la app simplemente espera al
  próximo chequeo.

## 4. Qué hace la app instalada

1. Al iniciar, consulta `https://api.github.com/repos/jmestredev/TorettoLauncher/releases`
   (como máximo una vez cada 12 horas).
2. Elige el release más nuevo (incluye pre-releases) que tenga un Setup adjunto y una
   versión mayor a la actual.
3. Descarga el Setup a `%LOCALAPPDATA%\TorettoLauncher\updates`, verifica el SHA-256 y
   muestra un aviso en la ventana.
4. Al cerrar el launcher, un helper de PowerShell instala el Setup con
   `/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS` y se cierra.
5. La próxima vez que se abre el launcher ya es la versión nueva.

El chequeo y la instalación automática **no se ejecutan** en el ZIP portable ni en
builds de desarrollo; solo en copias instaladas con el Setup (las que tienen
`unins000.exe` al lado del ejecutable).
