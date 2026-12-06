# Start-EC.ps1 - Punto de entrada de EC CLI.
# Uso: powershell -ExecutionPolicy Bypass -File scripts/Start-EC.ps1
[CmdletBinding()]
param(
    [string]$ConfigPath,
    [string]$Agent,
    [string]$Model,
    [string]$Workspace,
    [string]$GuiPipe = '',
    [switch]$NoBanner,
    [switch]$Yes
)

$ErrorActionPreference = 'Stop'
[System.Net.ServicePointManager]::SecurityProtocol = [System.Net.SecurityProtocolType]::Tls12

# Consola en UTF-8 para que los acentos del modelo se vean bien.
try {
    [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)
    $OutputEncoding = New-Object System.Text.UTF8Encoding($false)
}
catch { }

$root = Split-Path -Parent $PSScriptRoot
foreach ($name in @('EC.Core.psm1', 'EC.Provider.psm1', 'EC.Web.psm1', 'EC.Extensions.psm1', 'EC.Tools.psm1', 'EC.Knowledge.psm1', 'EC.Agents.psm1', 'EC.UI.psm1', 'EC.Bridge.psm1', 'EC.REPL.psm1')) {
    Import-Module (Join-Path $root ('src/' + $name)) -Force -Global -DisableNameChecking
}

if ($Yes) {
    Write-Warning 'ATENCION: -Yes desactiva las confirmaciones de escritura, comandos, escaneos, solicitudes web y descarga de conocimiento.'
}

Start-ECRepl -ConfigPath $ConfigPath -Agent $Agent -Model $Model -Workspace $Workspace -GuiPipe $GuiPipe -NoBanner:$NoBanner -Yes:$Yes
