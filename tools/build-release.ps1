[CmdletBinding()]
param(
    [string]$Version = '',
    [string]$VersionLabel = '',
    [string]$DotnetPath = '',
    [string]$IsccPath = '',
    [switch]$SkipInstaller,
    [switch]$SkipPortableZip
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$project = Join-Path $repo 'TorettoLauncher.csproj'
$artifacts = Join-Path $repo 'artifacts'
$publishDir = Join-Path $artifacts 'win-x64'
$publishExe = Join-Path $publishDir 'TorettoLauncher.exe'

if (-not $Version) {
    $match = Select-String -LiteralPath $project -Pattern '<Version>([^<]+)</Version>' | Select-Object -First 1
    if (-not $match) { throw 'No se encontro <Version> en TorettoLauncher.csproj' }
    $Version = $match.Matches[0].Groups[1].Value
}

if (-not $VersionLabel) {
    $match = Select-String -LiteralPath $project -Pattern '<TorettoReleaseLabel>([^<]+)</TorettoReleaseLabel>' | Select-Object -First 1
    $VersionLabel = if ($match) { $match.Matches[0].Groups[1].Value } else { $Version }
}

$numericMatch = Select-String -LiteralPath $project -Pattern '<FileVersion>([^<]+)</FileVersion>' | Select-Object -First 1
$numericVersion = if ($numericMatch) { $numericMatch.Matches[0].Groups[1].Value } else { "$Version.0" }
if ($numericVersion -notmatch '^\d+(\.\d+){3}$') {
    throw "FileVersion debe tener cuatro numeros (por ejemplo 1.0.2.0); se encontro '$numericVersion'."
}

if ($DotnetPath) {
    $dotnet = $DotnetPath
}
else {
    $dotnet = Join-Path $env:LOCALAPPDATA 'Programs\dotnet\dotnet.exe'
}
if (-not (Test-Path -LiteralPath $dotnet)) {
    $cmd = Get-Command dotnet.exe -ErrorAction SilentlyContinue
    if (-not $cmd) { throw 'No se encontro el SDK de .NET 10 (dotnet.exe).' }
    $dotnet = $cmd.Source
}

New-Item -ItemType Directory -Path $artifacts -Force | Out-Null

Write-Host "Publicando TorettoLauncher $VersionLabel (version de archivo $numericVersion)..."
$publishArgs = @(
    'publish', $project,
    '-c', 'Release',
    '-r', 'win-x64',
    '--self-contained', 'true',
    '-p:PublishSingleFile=true',
    '-p:IncludeNativeLibrariesForSelfExtract=true',
    '-p:DebugType=None',
    '-p:DebugSymbols=false',
    '-o', $publishDir
)
& $dotnet @publishArgs
if ($LASTEXITCODE -ne 0) { throw "dotnet publish fallo con codigo $LASTEXITCODE" }
if (-not (Test-Path -LiteralPath $publishExe)) { throw 'No se genero artifacts\win-x64\TorettoLauncher.exe' }

$installerFile = $null

if (-not $SkipInstaller) {
    if (-not $IsccPath) {
        $cmd = Get-Command ISCC.exe -ErrorAction SilentlyContinue
        if ($cmd) { $IsccPath = $cmd.Source }
    }
    if (-not $IsccPath) {
        $candidates = @(
            'C:\Program Files (x86)\Inno Setup 6\ISCC.exe',
            'C:\Program Files\Inno Setup 6\ISCC.exe',
            'C:\Program Files (x86)\Inno Setup 7\ISCC.exe',
            'C:\Program Files\Inno Setup 7\ISCC.exe'
        )
        $IsccPath = $candidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    }
    if (-not $IsccPath) {
        throw 'No se encontro ISCC.exe. Instala Inno Setup 6/7 o pasa -IsccPath.'
    }

    $issFile = Join-Path $repo 'installer\TorettoLauncher.iss'
    Write-Host "Compilando instalador con $IsccPath..."
    & $IsccPath $issFile "/DMyAppVersion=$VersionLabel" "/DMyAppVersionNumeric=$numericVersion"
    if ($LASTEXITCODE -ne 0) { throw "ISCC fallo con codigo $LASTEXITCODE" }

    $installerFile = Join-Path $artifacts "installer\TorettoLauncher-Setup-$VersionLabel.exe"
    if (-not (Test-Path -LiteralPath $installerFile)) { throw 'No se genero el instalador de Inno Setup' }
}
else {
    Write-Host 'Instalador Inno Setup omitido (-SkipInstaller).'
}

if (-not $SkipPortableZip) {
    $stage = Join-Path $artifacts 'portable'
    if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
    New-Item -ItemType Directory -Path $stage -Force | Out-Null

    Copy-Item -LiteralPath $publishExe -Destination $stage
    Copy-Item -LiteralPath (Join-Path $repo 'README.md') -Destination $stage
    Copy-Item -LiteralPath (Join-Path $repo 'THIRD-PARTY-NOTICES.md') -Destination $stage
    foreach ($file in @('INSTALAR.cmd', 'install.ps1', 'uninstall.ps1')) {
        Copy-Item -LiteralPath (Join-Path $repo "installer\$file") -Destination $stage
    }

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = Join-Path $artifacts "TorettoLauncher-$VersionLabel-portable.zip"
    if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force }
    [System.IO.Compression.ZipFile]::CreateFromDirectory($stage, $zip, [System.IO.Compression.CompressionLevel]::Optimal, $false)
    Write-Host "ZIP portable: $zip"
}

$checksumFiles = @()
if (Test-Path -LiteralPath $publishExe) { $checksumFiles += $publishExe }
if ($installerFile -and (Test-Path -LiteralPath $installerFile)) { $checksumFiles += $installerFile }
if (-not $SkipPortableZip) { $zip = Join-Path $artifacts "TorettoLauncher-$VersionLabel-portable.zip"; if (Test-Path -LiteralPath $zip) { $checksumFiles += $zip } }

if ($checksumFiles.Count -gt 0) {
    $checksumPath = Join-Path $artifacts 'SHA256SUMS.txt'
    $lines = foreach ($file in $checksumFiles) {
        $hash = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant()
        $relative = $file.Substring($repo.Length).TrimStart([char]'\')
        "$hash  $relative"
    }
    $lines | Set-Content -LiteralPath $checksumPath -Encoding ascii
    Write-Host "Checksums: $checksumPath"
}

Write-Host "Listo. Version $VersionLabel."
