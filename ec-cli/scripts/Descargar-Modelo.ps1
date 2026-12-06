# Descargar-Modelo.ps1 - Descarga un GGUF publico de Hugging Face y verifica su SHA-256.
# Uso: powershell -File scripts/Descargar-Modelo.ps1 -Repo <repo> -File <archivo.gguf>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Repo,
    [Parameter(Mandatory = $true)][string]$File,
    [string]$Revision = '',
    [string]$TargetDir = ''
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (-not $TargetDir) { $TargetDir = Join-Path $root 'models' }
if (-not (Test-Path -LiteralPath $TargetDir)) {
    New-Item -ItemType Directory -Path $TargetDir -Force | Out-Null
}

function Get-HuggingFaceJson {
    param([Parameter(Mandatory = $true)][string]$Uri)

    $response = Invoke-WebRequest -Uri $Uri -UseBasicParsing -TimeoutSec 60
    return ($response.Content | ConvertFrom-Json)
}

function Get-ExpectedHash {
    param([object]$Path)

    try {
        return [string]$Path.lfs.oid
    }
    catch {
        return ''
    }
}

Write-Host ''
Write-Host ("Repositorio: {0}" -f $Repo)
Write-Host ("Archivo    : {0}" -f $File)

$info = Get-HuggingFaceJson ("https://huggingface.co/api/models/" + $Repo)
if ($info.gated -and $info.gated -ne 'false' -and $info.gated -ne $false) {
    throw "El repositorio es gated y requiere token: $Repo"
}
if (-not $Revision) { $Revision = [string]$info.sha }
Write-Host ("Revision   : {0}" -f $Revision)

$tree = Get-HuggingFaceJson ("https://huggingface.co/api/models/" + $Repo + "/tree/" + $Revision + "?recursive=true")
$entry = @($tree | Where-Object { [string]$_.path -eq $File })
if ($entry.Count -eq 0) {
    throw "No se encontro '$File' en la revision $Revision de $Repo."
}
$entry = $entry[0]
$expectedSize = [int64]$entry.size
$expectedHash = Get-ExpectedHash $entry

$destination = Join-Path $TargetDir $File
$temporary = $destination + '.part'

if (Test-Path -LiteralPath $destination -PathType Leaf) {
    $current = (New-Object System.IO.FileInfo($destination)).Length
    $hashOk = $true
    if ($expectedHash) {
        $hashOk = ((Get-FileHash -LiteralPath $destination -Algorithm SHA256).Hash.ToLowerInvariant() -eq $expectedHash.ToLowerInvariant())
    }
    if ($current -eq $expectedSize -and $hashOk) {
        Write-Host 'El archivo ya esta descargado y verificado. No se hace nada.'
        exit 0
    }
    Write-Host 'El archivo local no coincide; se vuelve a descargar.'
}

$encodedSegments = @($File.Split('/') | ForEach-Object { [uri]::EscapeDataString($_) })
$encodedPath = $encodedSegments -join '/'
$uri = 'https://huggingface.co/' + $Repo + '/resolve/' + $Revision + '/' + $encodedPath + '?download=true'

Write-Host ("Tamano     : {0:N2} MB" -f ($expectedSize / 1MB))
Write-Host 'Descargando...'

$curl = Get-Command curl.exe -ErrorAction SilentlyContinue
if (-not $curl) { throw 'No se encontro curl.exe para descargar el modelo.' }

& $curl.Source -L --fail --retry 5 --retry-delay 3 --connect-timeout 30 -sS -C - -o $temporary $uri
if ($LASTEXITCODE -ne 0) {
    if (Test-Path -LiteralPath $temporary -PathType Leaf) {
        Remove-Item -LiteralPath $temporary -Force -ErrorAction SilentlyContinue
    }
    throw "La descarga fallo (curl exit $LASTEXITCODE)."
}

$actualSize = (New-Object System.IO.FileInfo($temporary)).Length
if ($actualSize -ne $expectedSize) {
    Remove-Item -LiteralPath $temporary -Force -ErrorAction SilentlyContinue
    throw "Tamano incorrecto: se esperaban $expectedSize bytes y se recibieron $actualSize."
}

if ($expectedHash) {
    $actualHash = (Get-FileHash -LiteralPath $temporary -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($actualHash -ne $expectedHash.ToLowerInvariant()) {
        Remove-Item -LiteralPath $temporary -Force -ErrorAction SilentlyContinue
        throw 'El hash SHA-256 no coincide con el publicado por Hugging Face.'
    }
    Write-Host 'SHA-256    : verificado'
}
else {
    Write-Host 'SHA-256    : no publicado para este archivo; solo se verifico el tamano.'
}

Move-Item -LiteralPath $temporary -Destination $destination -Force
Write-Host ("Guardado   : {0}" -f $destination)
Write-Host ("Tamano     : {0:N2} MB" -f ($expectedSize / 1MB))
exit 0
