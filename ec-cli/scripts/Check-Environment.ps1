# Check-Environment.ps1 - Diagnostico rapido de hardware y requisitos.
[CmdletBinding()]
param([string]$ConfigPath)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Import-Module (Join-Path $root 'src/EC.Core.psm1') -Force -Global -DisableNameChecking
if ($ConfigPath) { Set-ECRuntime @{ ConfigPath = $ConfigPath } }
$config = Get-ECConfig

Write-Host '=== EC CLI - Entorno ==='
Write-Host ("PowerShell       : {0}" -f $PSVersionTable.PSVersion)
Write-Host ("SO               : {0}" -f (Get-CimInstance Win32_OperatingSystem).Caption)
$memory = Get-CimInstance Win32_OperatingSystem
Write-Host ("RAM total        : {0:N1} GB" -f ($memory.TotalVisibleMemorySize / 1MB))
foreach ($gpu in (Get-CimInstance Win32_VideoController)) {
    Write-Host ("GPU              : {0} ({1:N1} GB)" -f $gpu.Name, ($gpu.AdapterRAM / 1GB))
}
$drive = Get-PSDrive -Name C
Write-Host ("Disco C libre    : {0:N1} GB" -f ($drive.Free / 1GB))

$exe = Resolve-ECPath $config.provider.exe
$model = Resolve-ECPath $config.provider.model
Write-Host ("llama-server     : {0}" -f $(if (Test-Path -LiteralPath $exe) { 'OK ' + $exe } else { 'FALTA - ejecuta Install-EC.ps1' }))
Write-Host ("Modelo GGUF      : {0}" -f $(if (Test-Path -LiteralPath $model) { 'OK ' + $model } else { 'FALTA - ejecuta Install-EC.ps1' }))

$tools = @('nmap', 'git', 'python', 'node', 'dotnet')
foreach ($tool in $tools) {
    $command = Get-Command $tool -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    Write-Host ("{0,-16} : {1}" -f $tool, $(if ($command) { $command.Source } else { 'no instalado' }))
}

Write-Host ''
Write-Host 'Recomendacion para 4 GB de VRAM: qwen2.5-coder-7b-instruct-q3_k_m.gguf, ctx 6144.'
Write-Host 'Si da error de memoria: baja ctx a 4096 o usa un modelo Q3/Q4 mas chico.'
