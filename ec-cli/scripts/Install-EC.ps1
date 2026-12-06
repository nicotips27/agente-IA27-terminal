# Install-EC.ps1 - Descarga llama.cpp portable y el modelo local.
# No instala nada en el sistema: todo queda dentro de ec-cli/bin y ec-cli/models.
[CmdletBinding()]
param(
    [ValidateSet('vulkan', 'cuda', 'cpu')][string]$Backend = 'vulkan',
    [ValidateSet('q3', 'q4', 'none')][string]$Model = 'q3',
    [string]$Release,
    [switch]$Force
)

$ErrorActionPreference = 'Stop'
[System.Net.ServicePointManager]::SecurityProtocol = [System.Net.SecurityProtocolType]::Tls12

$root = Split-Path -Parent $PSScriptRoot
$binDir = Join-Path $root 'bin'
$modelDir = Join-Path $root 'models'
foreach ($dir in @($binDir, $modelDir)) {
    if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
}

$headers = @{ 'User-Agent' = 'EC-CLI-Bootstrap/0.1' }

function Save-ECAsset {
    param([object]$Asset, [string]$Destination)

    if ((Test-Path -LiteralPath $Destination) -and -not $Force) {
        Write-Host "  Ya existe: $Destination"
        return
    }
    Write-Host "  Descargando $($Asset.name) ..."
    Invoke-WebRequest -Uri $Asset.browser_download_url -OutFile $Destination -Headers $headers -UseBasicParsing

    $expected = [string]$Asset.digest -replace '^sha256:', ''
    if ($expected) {
        $actual = (Get-FileHash -Algorithm SHA256 -LiteralPath $Destination).Hash.ToLowerInvariant()
        if ($actual -ne $expected.ToLowerInvariant()) {
            Remove-Item -LiteralPath $Destination -Force
            throw "El hash SHA256 no coincide para $($Asset.name). Descarga abortada."
        }
        Write-Host '  SHA256 verificado.'
    }
}

function Expand-ECAsset {
    param([string]$Zip, [string]$DestinationDir)

    $tmp = Join-Path $DestinationDir ('_tmp-' + [guid]::NewGuid().ToString('N'))
    try {
        Expand-Archive -LiteralPath $Zip -DestinationPath $tmp -Force
        Get-ChildItem -LiteralPath $tmp -Recurse -File | ForEach-Object {
            Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $DestinationDir $_.Name) -Force
        }
    }
    finally {
        if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp -Recurse -Force }
    }
}

function Install-ECEngine {
    param([string]$BackendName, [string]$ReleaseTag)

    $exePath = Join-Path $binDir 'llama-server.exe'
    if ((Test-Path -LiteralPath $exePath) -and -not $Force) {
        Write-Host "  Motor ya instalado: $exePath (usa -Force para reinstalar)"
        return
    }

    $tag = $ReleaseTag
    $releaseInfo = $null
    if (-not $tag) {
        Write-Host 'Buscando ultima nightly de llama.cpp...'
        try {
            $releases = Invoke-RestMethod -Uri 'https://api.github.com/repos/ggml-org/llama.cpp/releases?per_page=20' -Headers $headers
            $candidate = @($releases | Where-Object { $_.tag_name -match '^b\d+$' } | Select-Object -First 1)
            if ($candidate.Count -eq 0) { throw 'No se encontro una release nightly (tag bNNNNN).' }
            $releaseInfo = $candidate[0]
            $tag = $releaseInfo.tag_name
        }
        catch {
            throw "No se pudo consultar GitHub API (puede ser rate limit). Indica -Release bNNNNN o espera unos minutos. Detalle: $($_.Exception.Message)"
        }
    }
    else {
        try {
            $releaseInfo = Invoke-RestMethod -Uri "https://api.github.com/repos/ggml-org/llama.cpp/releases/tags/$tag" -Headers $headers
        }
        catch {
            throw "No se pudo consultar el tag $tag en GitHub. Detalle: $($_.Exception.Message)"
        }
    }
    Write-Host "Release: $tag"

    $assetName = "llama-$tag-bin-win-$BackendName-x64.zip"
    $asset = @($releaseInfo.assets | Where-Object { $_.name -ieq $assetName } | Select-Object -First 1)
    if ($asset.Count -eq 0) {
        $available = @($releaseInfo.assets | Where-Object { $_.name -match 'win.*x64' } | ForEach-Object { $_.name }) -join ', '
        throw "No existe el asset '$assetName'. Disponibles: $available"
    }

    $zip = Join-Path $binDir $assetName
    Save-ECAsset -Asset $asset[0] -Destination $zip
    if (Test-Path -LiteralPath $zip) {
        Expand-ECAsset -Zip $zip -DestinationDir $binDir
        Remove-Item -LiteralPath $zip -Force -ErrorAction SilentlyContinue
    }
    Write-Host "  llama-server instalado en $binDir"

    if ($BackendName -eq 'cuda') {
        $cudaAsset = @($releaseInfo.assets | Where-Object { $_.name -ieq 'cudart-llama-bin-win-cuda-12.4-x64.zip' } | Select-Object -First 1)
        if ($cudaAsset.Count -gt 0) {
            $cudaZip = Join-Path $binDir $cudaAsset[0].name
            Save-ECAsset -Asset $cudaAsset[0] -Destination $cudaZip
            if (Test-Path -LiteralPath $cudaZip) {
                Expand-ECAsset -Zip $cudaZip -DestinationDir $binDir
                Remove-Item -LiteralPath $cudaZip -Force -ErrorAction SilentlyContinue
            }
        }
        else {
            Write-Warning 'No se encontro el paquete cudart; puede que necesites CUDA Toolkit del sistema.'
        }
    }
}

Write-Host '=== EC CLI - Instalador portable ==='
Install-ECEngine -BackendName $Backend -ReleaseTag $Release

$repo = 'Qwen/Qwen2.5-Coder-7B-Instruct-GGUF'
$files = @()
if ($Model -eq 'q3') {
    $files = @('qwen2.5-coder-7b-instruct-q3_k_m.gguf')
}
elseif ($Model -eq 'q4') {
    $files = @(
        'qwen2.5-coder-7b-instruct-q4_k_m-00001-of-00002.gguf',
        'qwen2.5-coder-7b-instruct-q4_k_m-00002-of-00002.gguf'
    )
}

if ($files.Count -gt 0) {
    Write-Host "Modelo: $repo ($Model)"
    foreach ($file in $files) {
        $destination = Join-Path $modelDir $file
        if ((Test-Path -LiteralPath $destination) -and -not $Force) {
            Write-Host "  Ya existe: $destination"
            continue
        }
        $url = "https://huggingface.co/$repo/resolve/main/$file" + '?download=true'
        Write-Host "  Descargando $file (puede tardar varios minutos) ..."
        Invoke-WebRequest -Uri $url -OutFile $destination -Headers $headers -UseBasicParsing
        $info = Get-Item -LiteralPath $destination
        if ($info.Length -lt 100MB) {
            Remove-Item -LiteralPath $destination -Force
            throw "La descarga parecio incompleta ($($info.Length) bytes)."
        }
        Write-Host ("  OK ({0:N2} GB)" -f ($info.Length / 1GB))
    }
}

Write-Host ''
Write-Host 'Listo. Siguiente paso:'
Write-Host '  powershell -ExecutionPolicy Bypass -File scripts/Start-EC.ps1'
if ($Model -eq 'q4') {
    Write-Host "  Configura el modelo Q4 con: /models (el selector muestra una sola entrada para el modelo dividido)"
}
