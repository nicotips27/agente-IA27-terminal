# Install-EC-Shortcut.ps1 - Crea accesos directos grafico y consola de EC CLI.
# No requiere privilegios de administrador.
[CmdletBinding()]
param(
    [string]$Name = 'EC CLI',
    [string]$Location = [Environment]::GetFolderPath('Desktop'),
    [switch]$StartMenu
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

$guiExe = Join-Path $root 'EC.GUI.exe'
$consoleExe = Join-Path $root 'EC.exe'
$cmd = Join-Path $root 'EC.cmd'

function Get-ECTarget {
    param([string]$Preferred)

    if ($Preferred -and (Test-Path -LiteralPath $Preferred)) {
        return [pscustomobject]@{ Path = $Preferred; Arguments = '' }
    }
    if (Test-Path -LiteralPath $consoleExe) {
        return [pscustomobject]@{ Path = $consoleExe; Arguments = '' }
    }
    if (Test-Path -LiteralPath $cmd) {
        return [pscustomobject]@{ Path = $env:ComSpec; Arguments = ('/c "' + $cmd + '"') }
    }
    throw 'No se encontro EC.GUI.exe, EC.exe ni EC.cmd en la raiz de ec-cli.'
}

function New-ECShortcut {
    param(
        [string]$ShortcutPath,
        [string]$Target,
        [string]$Arguments,
        [string]$Description,
        [string]$Icon
    )

    $shell = New-Object -ComObject WScript.Shell
    $shortcut = $shell.CreateShortcut($ShortcutPath)
    $shortcut.TargetPath = $Target
    $shortcut.Arguments = $Arguments
    $shortcut.WorkingDirectory = $root
    $shortcut.Description = $Description
    if ($Icon -and (Test-Path -LiteralPath $Icon)) { $shortcut.IconLocation = "$Icon,0" }
    $shortcut.WindowStyle = 1
    $shortcut.Save()
}

if ($StartMenu) {
    $Location = Join-Path ([Environment]::GetFolderPath('Programs')) 'Estalingrado Corp'
}
if (-not (Test-Path -LiteralPath $Location)) {
    New-Item -ItemType Directory -Path $Location -Force | Out-Null
}

$guiTarget = Get-ECTarget -Preferred $guiExe
$consoleTarget = Get-ECTarget -Preferred $consoleExe

$guiShortcut = Join-Path $Location ($Name + '.lnk')
New-ECShortcut -ShortcutPath $guiShortcut -Target $guiTarget.Path -Arguments $guiTarget.Arguments `
    -Description 'EC CLI - interfaz grafica local de codigo y seguridad' -Icon $guiExe

$consoleName = if ($Name -eq 'EC CLI') { 'EC CLI - Consola' } else { $Name + ' - Consola' }
$consoleShortcut = Join-Path $Location ($consoleName + '.lnk')
New-ECShortcut -ShortcutPath $consoleShortcut -Target $consoleTarget.Path -Arguments $consoleTarget.Arguments `
    -Description 'EC CLI - consola local de codigo y seguridad' -Icon $consoleExe

Write-Host ("Acceso directo grafico creado: {0}" -f $guiShortcut)
Write-Host ("Acceso directo de consola creado: {0}" -f $consoleShortcut)
Write-Host 'Doble clic en EC CLI para abrir la ventana grafica.'
