[CmdletBinding()]
param(
    [switch]$Silent,
    [switch]$NoLaunch,
    [switch]$NoDesktopShortcut,
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA 'Programs\TorettoLauncher'),
    [string]$RegistryKey = 'TorettoLauncher',
    [string]$ShortcutGroup = 'TorettoLauncher'
)

$ErrorActionPreference = 'Stop'
$Version = '1.0.1Beta'
$AppName = 'TorettoLauncher'
$SourceDir = $PSScriptRoot
$UninstallSource = Join-Path $SourceDir 'uninstall.ps1'
$ExeName = 'TorettoLauncher.exe'

function Write-Step([string]$Message) {
    Write-Host "[TorettoLauncher] $Message"
}

function New-Shortcut {
    param(
        [Parameter(Mandatory = $true)][string]$Path,
        [Parameter(Mandatory = $true)][string]$TargetPath,
        [string]$Arguments = '',
        [string]$WorkingDirectory = '',
        [string]$IconLocation = ''
    )
    $folder = Split-Path -Parent $Path
    if (-not (Test-Path -LiteralPath $folder)) {
        New-Item -ItemType Directory -Path $folder -Force | Out-Null
    }
    $shell = New-Object -ComObject WScript.Shell
    $shortcut = $shell.CreateShortcut($Path)
    $shortcut.TargetPath = $TargetPath
    $shortcut.Arguments = $Arguments
    if ($WorkingDirectory) { $shortcut.WorkingDirectory = $WorkingDirectory }
    if ($IconLocation) { $shortcut.IconLocation = $IconLocation }
    $shortcut.Save()
}

try {
    $requiredFiles = @($ExeName, 'README.md', 'THIRD-PARTY-NOTICES.md', 'uninstall.ps1')
    foreach ($file in $requiredFiles) {
        if (-not (Test-Path -LiteralPath (Join-Path $SourceDir $file))) {
            throw "Falta el archivo requerido: $file"
        }
    }

    if (-not $Silent) {
        $answer = Read-Host "Instalar $AppName $Version en $InstallDir? [S/n]"
        if ($answer -and $answer.Trim() -notmatch '^(?i)(s|si|y|yes)$') {
            Write-Host 'Instalacion cancelada.'
            exit 0
        }
    }

    $running = Get-Process -Name 'TorettoLauncher' -ErrorAction SilentlyContinue
    if ($running) {
        if (-not $Silent) {
            Read-Host 'TorettoLauncher esta abierto. Presiona Enter para cerrarlo y continuar'
        }
        $running | Stop-Process -Force -ErrorAction SilentlyContinue
        Start-Sleep -Milliseconds 500
    }

    Write-Step "Instalando version $Version"
    New-Item -ItemType Directory -Path $InstallDir -Force | Out-Null

    foreach ($file in @($ExeName, 'README.md', 'THIRD-PARTY-NOTICES.md', 'uninstall.ps1')) {
        Copy-Item -LiteralPath (Join-Path $SourceDir $file) -Destination (Join-Path $InstallDir $file) -Force
    }

    $exePath = Join-Path $InstallDir $ExeName
    $uninstallPath = Join-Path $InstallDir 'uninstall.ps1'
    $powershellPath = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'

    $installInfo = [ordered]@{
        installDir = $InstallDir
        registryKey = $RegistryKey
        shortcutGroup = $ShortcutGroup
        version = $Version
        installedAt = (Get-Date).ToString('o')
        desktopShortcut = (-not $NoDesktopShortcut)
    } | ConvertTo-Json
    Set-Content -LiteralPath (Join-Path $InstallDir 'install-info.json') -Value $installInfo -Encoding UTF8

    $startMenuDir = Join-Path ([Environment]::GetFolderPath('Programs')) $ShortcutGroup
    New-Item -ItemType Directory -Path $startMenuDir -Force | Out-Null
    New-Shortcut -Path (Join-Path $startMenuDir "$AppName.lnk") -TargetPath $exePath -WorkingDirectory $InstallDir -IconLocation "$exePath,0"
    New-Shortcut -Path (Join-Path $startMenuDir 'Desinstalar TorettoLauncher.lnk') -TargetPath $powershellPath -Arguments "-NoProfile -ExecutionPolicy Bypass -File `"$uninstallPath`"" -IconLocation "$exePath,0"

    if (-not $NoDesktopShortcut) {
        $desktopDir = [Environment]::GetFolderPath('Desktop')
        New-Shortcut -Path (Join-Path $desktopDir "$AppName.lnk") -TargetPath $exePath -WorkingDirectory $InstallDir -IconLocation "$exePath,0"
    }

    $uninstallRegPath = "Software\Microsoft\Windows\CurrentVersion\Uninstall\$RegistryKey"
    $reg = [Microsoft.Win32.Registry]::CurrentUser.CreateSubKey($uninstallRegPath)
    try {
        $reg.SetValue('DisplayName', $AppName, [Microsoft.Win32.RegistryValueKind]::String)
        $reg.SetValue('DisplayVersion', $Version, [Microsoft.Win32.RegistryValueKind]::String)
        $reg.SetValue('Publisher', $AppName, [Microsoft.Win32.RegistryValueKind]::String)
        $reg.SetValue('InstallLocation', $InstallDir, [Microsoft.Win32.RegistryValueKind]::String)
        $reg.SetValue('DisplayIcon', "$exePath,0", [Microsoft.Win32.RegistryValueKind]::String)
        $uninstallArgs = "-NoProfile -ExecutionPolicy Bypass -File `"$uninstallPath`""
        $reg.SetValue('UninstallString', "$powershellPath $uninstallArgs", [Microsoft.Win32.RegistryValueKind]::String)
        $reg.SetValue('QuietUninstallString', "$powershellPath $uninstallArgs -Silent", [Microsoft.Win32.RegistryValueKind]::String)
        $reg.SetValue('NoModify', 1, [Microsoft.Win32.RegistryValueKind]::DWord)
        $reg.SetValue('NoRepair', 1, [Microsoft.Win32.RegistryValueKind]::DWord)
        $size = (Get-ChildItem -LiteralPath $InstallDir -File | Measure-Object -Property Length -Sum).Sum
        if ($size) {
            $reg.SetValue('EstimatedSize', [int]($size / 1024), [Microsoft.Win32.RegistryValueKind]::DWord)
        }
    }
    finally {
        $reg.Close()
    }

    Write-Step "Instalado en $InstallDir"
    Write-Step 'Accesos directos y entrada de desinstalacion creados.'

    if (-not $NoLaunch) {
        Write-Step 'Iniciando TorettoLauncher...'
        Start-Process -FilePath $exePath
    }

    if (-not $Silent) {
        Read-Host 'Instalacion completada. Presiona Enter para salir'
    }
    exit 0
}
catch {
    Write-Host "[TorettoLauncher] ERROR: $($_.Exception.Message)" -ForegroundColor Red
    if (-not $Silent) {
        Read-Host 'Presiona Enter para salir'
    }
    exit 1
}
