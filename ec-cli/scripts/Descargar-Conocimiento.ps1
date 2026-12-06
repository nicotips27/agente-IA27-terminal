# Descargar-Conocimiento.ps1 - Descarga el corpus y reconstruye el indice.
# Pide el token de forma oculta si no esta en el entorno.
[CmdletBinding()]
param(
    [string]$TokenEnv = 'HF_TOKEN',
    [switch]$Yes
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$exitCode = 1
$temporary = $false

try {
    if ($TokenEnv -notmatch '^[A-Za-z_][A-Za-z0-9_]*$') {
        throw 'El nombre de la variable de entorno del token no es valido.'
    }

    foreach ($name in @('EC.Core.psm1', 'EC.Knowledge.psm1')) {
        Import-Module (Join-Path $root ('src/' + $name)) -Force -Global -DisableNameChecking
    }

    $config = Get-ECConfig -Path (Join-Path $root 'config/ec.config.json')

    $token = [Environment]::GetEnvironmentVariable($TokenEnv, 'Process')
    if ([string]::IsNullOrWhiteSpace($token) -and $TokenEnv -ieq 'HF_TOKEN') {
        $token = [Environment]::GetEnvironmentVariable('HUGGING_FACE_HUB_TOKEN', 'Process')
    }

    if ([string]::IsNullOrWhiteSpace($token)) {
        Write-Host ''
        Write-Host 'No hay token de Hugging Face en el entorno.'
        Write-Host '1. Acepta las condiciones en:'
        Write-Host '   https://huggingface.co/datasets/Vyber07/cyber-security'
        Write-Host '2. Crea un token tipo Read en:'
        Write-Host '   https://huggingface.co/settings/tokens'
        Write-Host '3. Pega el token aqui; no se mostrara ni se guardara en disco.'
        Write-Host ''
        $secure = Read-Host ("{0} (oculto)" -f $TokenEnv) -AsSecureString
        $tokenPtr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
        try {
            $token = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($tokenPtr)
        }
        finally {
            [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($tokenPtr)
            $secure.Dispose()
        }
        if ([string]::IsNullOrWhiteSpace($token)) {
            throw 'No se ingreso un token de Hugging Face.'
        }
        [Environment]::SetEnvironmentVariable($TokenEnv, $token, 'Process')
        $temporary = $true
        $token = $null
    }

    $status = Get-ECKnowledgeStatus -Config $config
    Write-Host ''
    Write-Host ("Dataset : {0}" -f $status.Dataset)
    Write-Host ("Revision: {0}" -f $status.Revision)
    Write-Host ("Licencia: {0}" -f $status.License)
    Write-Host ("Destino : {0}" -f $status.CacheDir)
    Write-Host ''

    if (-not $Yes) {
        $answer = Read-Host 'Descargar ahora? [s/N]'
        if ($answer -notmatch '^(s|si|y|yes)$') {
            Write-Host 'Descarga cancelada.'
            $exitCode = 0
            return
        }
    }

    Write-Host 'Descargando y reconstruyendo el indice...'
    $result = Invoke-ECKnowledgeDownload -Config $config

    Write-Host ''
    Write-Host 'Descarga completada.'
    Write-Host ("Descargados: {0}" -f $result.Downloaded)
    Write-Host ("Omitidos   : {0}" -f $result.Skipped)
    Write-Host ("Bytes      : {0}" -f $result.Bytes)
    Write-Host ("Fragmentos : {0}" -f $result.Index.ChunkCount)
    Write-Host ("Fuentes    : {0}" -f $result.Index.SourceCount)

    $final = Get-ECKnowledgeStatus -Config $config
    Write-Host ''
    Write-Host 'Estado final:'
    Write-Host ("Indice     : {0}" -f $(if ($final.IndexExists) { 'SI' } else { 'NO' }))
    Write-Host ("Fragmentos : {0}" -f $final.ChunkCount)
    Write-Host ("Fuentes    : {0}" -f $final.SourceCount)
    Write-Host ("Cache      : {0} bytes" -f $final.CacheBytes)
    $exitCode = 0
}
catch {
    Write-Host ''
    Write-Host ('ERROR: ' + $_.Exception.Message) -ForegroundColor Red
    $exitCode = 1
}
finally {
    if ($temporary) {
        [Environment]::SetEnvironmentVariable($TokenEnv, $null, 'Process')
    }
    if (-not $Yes) {
        Write-Host ''
        [void](Read-Host 'Presiona Enter para cerrar')
    }
}

exit $exitCode
