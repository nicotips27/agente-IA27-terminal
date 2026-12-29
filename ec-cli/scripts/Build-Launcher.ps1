# Build-Launcher.ps1 - Compila EC.exe y EC.GUI.exe con sus iconos de marca.
# Usa csc.exe incluido en Windows: no requiere instalar nada.
[CmdletBinding()]
param(
    [string]$Output = '',
    [string]$GuiOutput = '',
    [switch]$NoIcon
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

function Find-ECCompiler {
    $candidates = @(
        (Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'),
        (Join-Path $env:SystemRoot 'Microsoft.NET\Framework\v4.0.30319\csc.exe')
    )
    foreach ($path in $candidates) {
        if (Test-Path -LiteralPath $path) { return $path }
    }
    return $null
}

$csc = Find-ECCompiler
if (-not $csc) { throw 'No se encontro csc.exe (necesitas .NET Framework 4.x, presente en Windows 10/11).' }

$consoleSource = Join-Path $root 'src/launcher/EC.Launcher.cs'
$guiSource = Join-Path $root 'src/launcher/EC.GuiLauncher.cs'
$guiThemeSource = Join-Path $root 'src/launcher/EC.GuiTheme.cs'
$guiPaletteSource = Join-Path $root 'src/launcher/EC.GuiPalette.cs'
$guiNotificationSource = Join-Path $root 'src/launcher/EC.GuiNotifications.cs'
$guiHelpSource = Join-Path $root 'src/launcher/EC.GuiHelp.cs'
$guiModelsSource = Join-Path $root 'src/launcher/EC.GuiModels.cs'
$guiWorkspacesSource = Join-Path $root 'src/launcher/EC.GuiWorkspaces.cs'
$guiAgentsSource = Join-Path $root 'src/launcher/EC.GuiAgents.cs'
$guiApiModelsSource = Join-Path $root 'src/launcher/EC.GuiApiModels.cs'
$guiApiQuickAddSource = Join-Path $root 'src/launcher/EC.GuiApiQuickAdd.cs'
if (-not (Test-Path -LiteralPath $consoleSource)) { throw "Falta el codigo fuente: $consoleSource" }
if (-not (Test-Path -LiteralPath $guiSource)) { throw "Falta el codigo fuente: $guiSource" }
if (-not (Test-Path -LiteralPath $guiThemeSource)) { throw "Falta el codigo fuente: $guiThemeSource" }
if (-not (Test-Path -LiteralPath $guiPaletteSource)) { throw "Falta el codigo fuente: $guiPaletteSource" }
if (-not (Test-Path -LiteralPath $guiNotificationSource)) { throw "Falta el codigo fuente: $guiNotificationSource" }
if (-not (Test-Path -LiteralPath $guiHelpSource)) { throw "Falta el codigo fuente: $guiHelpSource" }
if (-not (Test-Path -LiteralPath $guiModelsSource)) { throw "Falta el codigo fuente: $guiModelsSource" }
if (-not (Test-Path -LiteralPath $guiWorkspacesSource)) { throw "Falta el codigo fuente: $guiWorkspacesSource" }
if (-not (Test-Path -LiteralPath $guiAgentsSource)) { throw "Falta el codigo fuente: $guiAgentsSource" }
if (-not (Test-Path -LiteralPath $guiApiModelsSource)) { throw "Falta el codigo fuente: $guiApiModelsSource" }
if (-not (Test-Path -LiteralPath $guiApiQuickAddSource)) { throw "Falta el codigo fuente: $guiApiQuickAddSource" }

if (-not $Output) { $Output = Join-Path $root 'EC.exe' }
if (-not $GuiOutput) { $GuiOutput = Join-Path $root 'EC.GUI.exe' }

# Iconos de marca: PNG fuente en imagenes/iconos, convertidos con Convert-IconPng.ps1.
# ec-console.ico = "Ícono de terminal azul.png" (EC.exe consola)
# ec-gui.ico     = "EC-CLI-icon.png" (EC.GUI.exe grafica)
$consoleIcon = Join-Path $root 'src/launcher/ec-console.ico'
$guiIcon = Join-Path $root 'src/launcher/ec-gui.ico'
foreach ($required in @($consoleIcon, $guiIcon)) {
    if (-not (Test-Path -LiteralPath $required)) { throw "Falta el icono: $required (genera con scripts/Convert-IconPng.ps1)" }
}

function Invoke-ECCompilation {
    param(
        [string[]]$SourcePath,
        [string]$OutputPath,
        [string]$Target,
        [string[]]$References = @(),
        [string]$IconPath = '',
        [string]$Label = 'lanzador'
    )

    $arguments = @('/nologo', "/target:$Target", '/platform:anycpu', '/optimize+')
    $arguments += "/out:$OutputPath"
    foreach ($reference in $References) { $arguments += "/r:$reference" }
    if ((-not $NoIcon) -and $IconPath -and (Test-Path -LiteralPath $IconPath)) { $arguments += "/win32icon:$IconPath" }
    foreach ($source in $SourcePath) { $arguments += $source }

    Write-Host "  Compilando $Label..."
    $compilerOutput = & $csc @arguments 2>&1
    if ($LASTEXITCODE -ne 0) {
        $compilerOutput | ForEach-Object { Write-Host $_ }
        throw "La compilacion de $Label fallo (codigo $LASTEXITCODE)."
    }
    $compilerOutput | Where-Object { $_ -and ($_ -notmatch '^Microsoft') -and ($_ -notmatch 'warning CS0649') } |
        ForEach-Object { Write-Host ("  " + $_) }
}

Write-Host '=== EC CLI - Compilando lanzadores ==='
Write-Host "  Compilador: $csc"
# Primero la consola: un error de la GUI no debe inutilizar EC.exe.
Invoke-ECCompilation -SourcePath @($consoleSource) -OutputPath $Output -Target 'exe' -IconPath $consoleIcon -Label 'EC.exe (consola)'
Invoke-ECCompilation -SourcePath @($guiSource, $guiThemeSource, $guiPaletteSource, $guiNotificationSource, $guiHelpSource, $guiModelsSource, $guiWorkspacesSource, $guiAgentsSource, $guiApiModelsSource, $guiApiQuickAddSource) -OutputPath $GuiOutput -Target 'winexe' -References @('System.Windows.Forms.dll', 'System.Drawing.dll', 'System.Web.Extensions.dll') -IconPath $guiIcon -Label 'EC.GUI.exe (grafica)'

foreach ($artifact in @($Output, $GuiOutput)) {
    if (-not (Test-Path -LiteralPath $artifact)) { throw "No se genero el ejecutable: $artifact" }
    $info = Get-Item -LiteralPath $artifact
    Write-Host ("  Listo: {0} ({1:N0} KB)" -f $info.FullName, ($info.Length / 1KB))
}
Write-Host ''
Write-Host 'Doble clic en EC.GUI.exe para abrir la interfaz grafica.'
Write-Host 'EC.exe y EC.cmd siguen disponibles como consola.'
Write-Host 'Crea o actualiza los accesos directos con:'
Write-Host '  powershell -ExecutionPolicy Bypass -File scripts/Install-EC-Shortcut.ps1'
