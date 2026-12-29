# Build-Installer.ps1 - Compila el instalador EC-CLI-Setup-x.y.z.exe con Inno Setup.
# Requiere Inno Setup 6 (winget install JRSoftware.InnoSetup).
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

function Find-ISCC {
    $candidates = @(
        (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe'),
        (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'),
        (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe')
    )
    foreach ($path in $candidates) {
        if (Test-Path -LiteralPath $path) { return $path }
    }
    $cmd = Get-Command iscc -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    return $null
}

$iscc = Find-ISCC
if (-not $iscc) {
    throw 'No se encontro Inno Setup 6. Instalalo con: winget install -e --id JRSoftware.InnoSetup'
}

$iss = Join-Path $root 'installer/EC-Setup.iss'
if (-not (Test-Path -LiteralPath $iss)) { throw "Falta el script del instalador: $iss" }

Write-Host '=== EC CLI - Compilando instalador ==='
Write-Host "  Inno Setup: $iscc"
& $iscc "/Qp" $iss
if ($LASTEXITCODE -ne 0) { throw "ISCC fallo con codigo $LASTEXITCODE" }

$dist = Join-Path $root 'dist'
$setup = Get-ChildItem -LiteralPath $dist -Filter 'EC-CLI-Setup-*.exe' | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (-not $setup) { throw 'El instalador no se genero en dist\' }
Write-Host ("  Listo: {0} ({1:N1} MB)" -f $setup.FullName, ($setup.Length / 1MB))
Write-Host 'Ese archivo es el que podes enviar a la otra PC.'