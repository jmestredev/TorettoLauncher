# Third-party notices

TorettoLauncher usa las siguientes dependencias de terceros:

- **Avalonia UI** — MIT — https://github.com/AvaloniaUI/Avalonia
- **CommunityToolkit.Mvvm** — MIT — https://github.com/CommunityToolkit/dotnet
- **CmlLib.Core** — MIT — https://github.com/CmlLib/CmlLib.Core
- **CmlLib.Core.Installer.Forge** — MIT — https://github.com/CmlLib/CmlLib.Core.Installer.Forge — instalación de Forge y NeoForge en cliente.
- **HtmlAgilityPack** — MIT — https://github.com/zzzprojects/html-agility-pack — dependencia transitiva de CmlLib.Core.Installer.Forge.
- **SharpZipLib** — MIT — https://github.com/icsharpcode/SharpZipLib
- **LZMA SDK** — dominio público — https://www.7-zip.org/sdk.html
- **Inter** — SIL Open Font License 1.1 — https://rsms.me/inter/
- **Segoe Fluent Icons / Segoe MDL2 Assets** — fuente del sistema Windows; no se redistribuye con la app.
- **MinecraftSkinRender** — MIT — https://github.com/Coloryr/MinecraftSkinRender — renderizador 3D nativo (OpenGL) para la vista previa de skin, capa y capas exteriores. Se usan sus paquetes `MinecraftSkinRender`, `MinecraftSkinRender.Avalonia` y `MinecraftSkinRender.OpenGL.Avalonia` 1.3.0.
- **Silk.NET.OpenGL** — MIT — https://github.com/dotnet/Silk.NET — enlaces OpenGL usados por MinecraftSkinRender.Avalonia.
- **StbImageSharp** — Unlicense OR MIT — https://github.com/StbSharp/StbImageSharp — decodificación de imágenes usada por MinecraftSkinRender.
- **StbImageWriteSharp** — MIT / dominio público — https://github.com/StbSharp/StbImageWriteSharp — codificación PNG usada por MinecraftSkinRender.
- **authlib-injector** — AGPL-3.0-or-later con excepción “AUTHLIB-INJECTOR” — https://github.com/yushijinhun/authlib-injector — agente Java que conecta Minecraft con el servidor Yggdrasil local de TorettoLauncher. **No se incluye en el repositorio ni en el ejecutable**: se descarga desde su release oficial y se carga como agente Java, uso permitido explícitamente por la excepción de la licencia.
- **CustomSkinLoader** — GPL-3.0-only — https://github.com/xfl03/MCCustomSkinLoader — mod de cliente usado únicamente como **respaldo** si authlib-injector no puede iniciarse en una versión Fabric compatible. **No se incluye en el repositorio ni en el ejecutable**: TorettoLauncher lo descarga desde su ficha oficial de Modrinth cuando hace falta.
- **Modrinth API** — servicio de catálogo y descargas usado por la app — https://docs.modrinth.com/
- **Fabric Meta API** — perfiles y versiones del loader de Fabric — https://meta.fabricmc.net/
- **Quilt Meta API** — perfiles y versiones del loader de Quilt — https://meta.quiltmc.org/
- **Mojang / PaperMC / Fabric / Forge / NeoForge** — manifiestos, loaders y servidores oficiales usados como fuentes de descarga.
- **Mosaicary** — catálogo abierto de skins y capas — https://mosaicary.com/developers — la app consulta su API pública sin clave para mostrar skins y capas y descarga el PNG solo cuando el jugador elige una. Las skins y capas siguen siendo propiedad de sus autores y están sujetas a la licencia indicada por Mosaicary; la app muestra el crédito/enlace correspondiente en la pantalla del catálogo.
- **playit.gg / playit-agent** — BSD-2-Clause — https://github.com/playit-cloud/playit-agent — agente oficial que TorettoLauncher usa para exponer servidores Java. **No se incluye en el repositorio ni en el instalador**: la app descarga el ejecutable oficial firmado desde los releases de playit-agent (versión 2.1.1) cuando el usuario activa por primera vez el túnel, verifica su SHA-256 y lo ejecuta como proceso hijo. El uso del servicio playit.gg está sujeto a sus términos: https://playit.gg/terms. Cada usuario autoriza su propia cuenta de playit.gg; el launcher no comparte cuentas, claves ni túneles.
- **Inno Setup** — licencia de Inno Setup — https://jrsoftware.org/isinfo.php — herramienta usada para compilar el instalador; el setup generado incluye el runtime de Inno Setup. El flujo portable usa únicamente Windows PowerShell y componentes del sistema.

Los mods, packs de texturas y shaders que se descargan siguen siendo propiedad de sus autores y están sujetos a sus propias licencias. TorettoLauncher solo los descarga desde Modrinth y verifica sus archivos; no redistribuye esos proyectos.

El código y los assets propios de TorettoLauncher no provienen de RealMC ni de Reality Launcher. La estética de la interfaz es una inspiración visual; no se copiaron su código, su UI ni sus recursos.

Las licencias completas de las dependencias se conservan en los paquetes originales de NuGet. Antes de una distribución pública hay que incluir sus textos completos junto al ejecutable y definir la licencia del código propio de TorettoLauncher.

## MinecraftSkinRender — MIT

```text
The MIT License (MIT)

Copyright (c) .NET Foundation and Contributors
All Rights Reserved

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## playit-agent — BSD-2-Clause

```text
Copyright 2022 Developed Methods LLC

Redistribution and use in source and binary forms, with or without modification, are permitted provided that the following conditions are met:

1. Redistributions of source code must retain the above copyright notice, this list of conditions and the following disclaimer.

2. Redistributions in binary form must reproduce the above copyright notice, this list of conditions and the following disclaimer in the documentation and/or other materials provided with the distribution.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
```
