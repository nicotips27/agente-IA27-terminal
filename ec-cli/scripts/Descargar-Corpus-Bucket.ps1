# Descargar-Corpus-Bucket.ps1 - Ingesta local del corpus desde un bucket publico de HF.
# Los buckets almacenan las rutas aplanadas con '__': se restaura el separador '/' para
# que los patrones de knowledge.include y las citas del indice mantengan el formato original.
[CmdletBinding()]
param(
    [string]$Bucket = 'nicotips27/cyber-security-bucket',
    [string]$ConfigPath = '',
    [switch]$ListOnly,
    [int]$PageSize = 1000,
    [int]$MaxPages = 20
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$exitCode = 1

function Get-BucketTreePage {
    param([string]$Cursor, [string]$Prefix)

    $uri = 'https://huggingface.co/api/buckets/' + $Bucket + '/tree'
    if ($Prefix) { $uri += '/' + $Prefix }
    $uri += '?recursive=false&sort=path&direction=asc&limit=' + $PageSize
    if ($Cursor) { $uri += '&cursor=' + [uri]::EscapeDataString($Cursor) }
    return (Invoke-WebRequest -Uri $uri -UseBasicParsing -TimeoutSec 60).Content | ConvertFrom-Json
}

function Get-CursorFor {
    param([string]$Path)

    $payload = '{"kind":"non-recursive","path":"' + $Path.Replace('"', '') + '","parent":""}'
    return [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($payload))
}

function Convert-BucketPath {
    param([string]$Path)

    return [regex]::Replace($Path, '^([^/]+?)__(.+)$', '$1/$2')
}

try {
    foreach ($name in @('EC.Core.psm1', 'EC.Knowledge.psm1')) {
        [void](Import-Module (Join-Path $root ('src/' + $name)) -Force -Global -DisableNameChecking)
    }
    $knowledgeModule = Import-Module (Join-Path $root 'src/EC.Knowledge.psm1') -Force -PassThru -DisableNameChecking
    $config = if ($ConfigPath) { Get-ECConfig -Path $ConfigPath } else { Get-ECConfig }
    $settings = & $knowledgeModule { param($Config) Get-ECKnowledgeSettings $Config } $config
    $paths = & $knowledgeModule { param($Config) Get-ECKnowledgePaths $Config } $config
    $isIncluded = {
        param($Path, $Config)
        $s = Get-ECKnowledgeSettings $Config
        Test-ECKnowledgeIncluded $Path $s.include $s.exclude
    }

    Write-Host ''
    Write-Host ("Bucket     : {0}" -f $Bucket)
    Write-Host ("Cache      : {0}" -f $paths.cacheDir)
    Write-Host 'Enumerando archivos...'

    $entries = New-Object System.Collections.ArrayList
     $queue = New-Object System.Collections.Queue
    $queue.Enqueue('')
    $directories = 0
    $totalEntries = 0
    while ($queue.Count -gt 0 -and $entries.Count -lt 100000) {
        $prefix = [string]$queue.Dequeue()
        $cursor = ''
        for ($step = 0; $step -lt $MaxPages; $step++) {
            $rawPage = Get-BucketTreePage $cursor $prefix
            $page = @($rawPage | ForEach-Object { $_ })
            if ($page.Count -eq 0) { break }
            foreach ($item in $page) {
                $totalEntries++
                $type = [string]$item.type
                if ([string]::IsNullOrWhiteSpace($type) -or $type -eq 'file') {
                    [void]$entries.Add($item)
                }
                elseif ($type -eq 'directory') {
                    $directories++
                    [void]$queue.Enqueue([string]$item.path)
                }
            }
            if ($page.Count -lt $PageSize) { break }
            $cursor = Get-CursorFor ([string]$page[-1].path)
        }
    }
    Write-Host ("Entradas   : {0} archivos, {1} subdirectorios" -f $entries.Count, $directories)

    $selected = New-Object System.Collections.ArrayList
    $plannedBytes = [int64]0
    $seenHashes = @{}
    $skipped = 0
    $duplicated = 0
    foreach ($entry in $entries) {
        if ([string]$entry.type -ne 'file') { continue }
        $originalName = [string]$entry.path
        $relative = Convert-BucketPath $originalName
        $extension = [System.IO.Path]::GetExtension($originalName).ToLowerInvariant()
        $isMetadataFile = ($relative -ieq 'LICENSE' -or $relative -ieq 'README.md')
        if (-not $isMetadataFile -and $extension -ne '.json' -and $extension -ne '.jsonl') { continue }
        if (-not (& $knowledgeModule $isIncluded $relative $config)) { continue }

        $size = [int64]$entry.size
        if ($size -gt [int64]$settings.maxFileBytes) { $skipped++; continue }
        if (($plannedBytes + $size) -gt [int64]$settings.maxTotalBytes) { $skipped++; continue }
        if ($selected.Count -ge [int]$settings.maxFiles) { break }

        $hash = [string]$entry.xetHash
        if ($hash) {
            $key = $hash.ToLowerInvariant()
            if ($seenHashes.ContainsKey($key)) { $duplicated++; continue }
            $seenHashes[$key] = $true
        }
        [void]$selected.Add([pscustomobject]@{
            Entry = $entry
            Original = $originalName
            Relative = $relative
            Size = $size
        })
        $plannedBytes += $size
    }

    Write-Host ''
    Write-Host ("Seleccion  : {0} archivos, {1:N2} MB" -f $selected.Count, ($plannedBytes / 1MB))
    Write-Host ("Descartados: {0} por limites, {1} duplicados por hash" -f $skipped, $duplicated)

    if ($ListOnly) {
        $selected | Sort-Object Relative | ForEach-Object {
            "  {0,-62} {1,10:N2} KB  <- {2}" -f $_.Relative, ($_.Size / 1KB), $_.Original
        }
        exit 0
    }

    if (-not (Test-Path -LiteralPath $paths.cacheDir -PathType Container)) {
        New-Item -ItemType Directory -Path $paths.cacheDir -Force | Out-Null
    }

    $downloaded = 0
    $already = 0
    $downloadedBytes = [int64]0
    foreach ($item in $selected) {
        $destination = Join-Path $paths.cacheDir ($item.Relative.Replace('/', [System.IO.Path]::DirectorySeparatorChar))
        try {
            $destination = [System.IO.Path]::GetFullPath($destination)
        }
        catch { continue }

        if (Test-Path -LiteralPath $destination -PathType Leaf) {
            try {
                $existing = [int64](New-Object System.IO.FileInfo($destination)).Length
                if ($existing -eq $item.Size) { $already++; continue }
            }
            catch { }
        }

        $destinationDirectory = Split-Path -Parent $destination
        if (-not (Test-Path -LiteralPath $destinationDirectory -PathType Container)) {
            New-Item -ItemType Directory -Path $destinationDirectory -Force | Out-Null
        }
        $temporaryPath = Join-Path $destinationDirectory ('.ec-corpus-' + [guid]::NewGuid().ToString('N') + '.tmp')

        $encodedSegments = @($item.Original.Split('/') | ForEach-Object { [uri]::EscapeDataString($_) })
        $encodedPath = $encodedSegments -join '/'
        $uri = 'https://huggingface.co/buckets/' + $Bucket + '/resolve/' + $encodedPath + '?download=true'

        $curl = Get-Command curl.exe -ErrorAction SilentlyContinue
        if (-not $curl) { throw 'No se encontro curl.exe para descargar.' }
        & $curl.Source -L --fail --retry 5 --retry-delay 3 --connect-timeout 30 -sS -o $temporaryPath $uri
        if ($LASTEXITCODE -ne 0) {
            if (Test-Path -LiteralPath $temporaryPath -PathType Leaf) {
                Remove-Item -LiteralPath $temporaryPath -Force -ErrorAction SilentlyContinue
            }
            throw "La descarga fallo para $($item.Original) (curl exit $LASTEXITCODE)."
        }

        try {
            Move-Item -LiteralPath $temporaryPath -Destination $destination -Force
        }
        catch {
            if (Test-Path -LiteralPath $temporaryPath -PathType Leaf) {
                Remove-Item -LiteralPath $temporaryPath -Force -ErrorAction SilentlyContinue
            }
            throw
        }
        $downloaded++
        $downloadedBytes += $item.Size
    }

    $indexStatus = & $knowledgeModule { param($Config) New-ECKnowledgeIndex -Config $Config } $config

    Write-Host ''
    Write-Host 'Ingesta completada.'
    Write-Host ("Descargados: {0}" -f $downloaded)
    Write-Host ("Ya estaban : {0}" -f $already)
    Write-Host ("Bytes      : {0:N0}" -f $downloadedBytes)
    Write-Host ("Fragmentos : {0}" -f $indexStatus.ChunkCount)
    Write-Host ("Fuentes    : {0}" -f $indexStatus.SourceCount)
    $exitCode = 0
}
catch {
    Write-Host ''
    Write-Host ('ERROR: ' + $_.Exception.Message) -ForegroundColor Red
    $exitCode = 1
}

exit $exitCode