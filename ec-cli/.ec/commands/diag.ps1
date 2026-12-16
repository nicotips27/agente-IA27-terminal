# /diag - Diagnóstico de proveedores
param([string]$ProviderId = '')

$ErrorActionPreference = 'SilentlyContinue'

# Importar módulos
$scriptDir = Split-Path $MyInvocation.MyCommand.Path -Parent
$ecRoot = Split-Path (Split-Path (Split-Path $scriptDir -Parent) -Parent)
$srcPath = Join-Path $ecRoot 'src'

. (Join-Path $srcPath 'EC.Core.psm1')
. (Join-Path $srcPath 'EC.Provider.psm1')

Write-Host "=== DIAGNÓSTICO DE PROVEEDORES ===" -ForegroundColor Cyan
Write-Host ""

$config = Get-ECConfig
$providers = Get-ECApiProviders -Config $config

foreach ($provider in $providers) {
    if ($ProviderId -and ($provider.Id -ine $ProviderId)) { continue }
    
    $hasKey = Test-ECApiKeyAvailable -ApiKeyEnv $provider.ApiKeyEnv -Config $config
    $keyStatus = if ($hasKey) { 'presente' } else { 'ausente' }
    $keyColor = if ($hasKey) { 'Green' } else { 'Yellow' }
    
    Write-Host "Proveedor: $($provider.Id)" -ForegroundColor White
    Write-Host "  Nombre:    $($provider.Name)"
    Write-Host "  Base URL:  $($provider.BaseUrl)"
    Write-Host "  API Key:   $($provider.ApiKeyEnv) [$keyStatus]" -ForegroundColor $keyColor
    
    if (-not $hasKey) {
        Write-Host "  Modelos:   (clave ausente)" -ForegroundColor Yellow
        Write-Host ""
        continue
    }
    
    Write-Host "  Modelos principales:"
    
    # Modelos prioritarios basados en mi test
    $priorityModels = @(
        'minimax/minimax-m3.1-flash',
        'openai/gpt-4.1-mini',
        'google/gemini-2.5-flash-lite',
        'mistralai/mistral-small-3.1-24b-instruct',
        'anthropic/claude-sonnet-4.5'
    )
    
    foreach ($modelId in $priorityModels) {
        $model = $provider.Models | Where-Object { $_.Id -ieq $modelId }
        if (-not $model) { continue }
        
        $body = @{
            model = "$($provider.Id)/$($model.Id)"
            messages = @(@{ role = 'user'; content = 'ok' })
            max_tokens = 4
            temperature = 0
        } | ConvertTo-Json -Compress
        
        $url = "$($provider.BaseUrl)/chat/completions"
        $headers = @{ Authorization = "Bearer $(Get-ECApiKey -ApiKeyEnv $provider.ApiKeyEnv)" }
        
        if ($provider.Id -ieq 'openrouter') {
            $headers['HTTP-Referer'] = 'https://github.com/nicotips27/agente-IA27-terminal'
            $headers['X-Title'] = 'EC CLI'
        }
        
        try {
            $response = Invoke-WebRequest -Uri $url -Method Post -Headers $headers -ContentType 'application/json' -Body $body -TimeoutSec 10
            $statusColor = if ($response.StatusCode -eq 200) { 'Green' } else { 'Yellow' }
            Write-Host "    $($model.Id): $($response.StatusCode)" -ForegroundColor $statusColor
        }
        catch {
            if ($_.Exception.Response) {
                $code = [int]$_.Exception.Response.StatusCode
                Write-Host "    $($model.Id): Error $code" -ForegroundColor Red
            }
            else {
                Write-Host "    $($model.Id): Error de red" -ForegroundColor Red
            }
        }
    }
    
    Write-Host ""
}

Write-Host "=== FIN ===" -ForegroundColor Cyan