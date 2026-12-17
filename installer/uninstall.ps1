[CmdletBinding()]
param(
    [switch]$Silent,
    [switch]$RemoveUserData,
    [string]$InstallDir = ''
)

$ErrorActionPreference = 'Stop'
$AppName = 'TorettoLauncher'

if (-not $InstallDir) {
    $InstallDir = $PSScriptRoot
}

$registryKey = 'TorettoLauncher'
$shortcutGroup = 'TorettoLauncher'

$infoPath = Join-Path $InstallDir 'install-info.json'
if (Test-Path -LiteralPath $infoPath) {
    try {
        $info = Get-Content -LiteralPath $infoPath -Raw | ConvertFrom-Json
        if ($info.registryKey) { $registryKey = [string]$info.registryKey }
        if ($info.shortcutGroup) { $shortcutGroup = [string]$info.shortcutGroup }
    }
    catch {
        Write-Host "[TorettoLauncher] Aviso: no se pudo leer install-info.json; se usan valores por defecto."
    }
}

try {
    if (-not $Silent) {
        $answer = Read-Host "Desinstalar $AppName de $InstallDir? Se conservaran tus datos de usuario. [S/n]"
        if ($answer -and $answer.Trim() -notmatch '^(?i)(s|si|y|yes)$') {
            Write-Host 'Desinstalacion cancelada.'
            exit 0
        }
    }

    Write-Host "[TorettoLauncher] Desinstalando..."
    Get-Process -Name 'TorettoLauncher' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 500

    $programsDir = [Environment]::GetFolderPath('Programs')
    if ($programsDir) {
        $startMenuDir = Join-Path $programsDir $shortcutGroup
        if (Test-Path -LiteralPath $startMenuDir) {
            Remove-Item -LiteralPath $startMenuDir -Recurse -Force
        }
    }

    $desktopDir = [Environment]::GetFolderPath('Desktop')
    if ($desktopDir) {
        $desktopShortcut = Join-Path $desktopDir "$AppName.lnk"
        if (Test-Path -LiteralPath $desktopShortcut) {
            Remove-Item -LiteralPath $desktopShortcut -Force
        }
    }

    $uninstallRegPath = "Software\Microsoft\Windows\CurrentVersion\Uninstall\$registryKey"
    [Microsoft.Win32.Registry]::CurrentUser.DeleteSubKeyTree($uninstallRegPath, $false)

    foreach ($file in @('TorettoLauncher.exe', 'README.md', 'THIRD-PARTY-NOTICES.md', 'uninstall.ps1', 'install-info.json')) {
        $path = Join-Path $InstallDir $file
        if (Test-Path -LiteralPath $path) {
            Remove-Item -LiteralPath $path -Force -ErrorAction SilentlyContinue
        }
    }

    if ($RemoveUserData) {
        $userData = Join-Path $env:APPDATA 'TorettoLauncher'
        if (Test-Path -LiteralPath $userData) {
            Remove-Item -LiteralPath $userData -Recurse -Force
        }
    }

    if (Test-Path -LiteralPath $InstallDir) {
        Remove-Item -LiteralPath $InstallDir -Recurse -Force -ErrorAction SilentlyContinue
    }

    Write-Host "[TorettoLauncher] Desinstalado. Tus datos de usuario se conservan en $env:APPDATA\TorettoLauncher"
    if (-not $Silent) {
        Read-Host 'Desinstalacion completada. Presiona Enter para salir'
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
