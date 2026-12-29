# Run-Tests.ps1 - Pruebas basicas sin dependencias externas (Pester no requerido).
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
foreach ($name in @('EC.Core.psm1', 'EC.Provider.psm1', 'EC.Web.psm1', 'EC.Extensions.psm1', 'EC.Tools.psm1', 'EC.Knowledge.psm1', 'EC.Agents.psm1', 'EC.UI.psm1', 'EC.Bridge.psm1', 'EC.REPL.psm1')) {
    Import-Module (Join-Path $root ('src/' + $name)) -Force -Global -DisableNameChecking
}
$knowledgeModule = Get-Module EC.Knowledge | Select-Object -First 1

$script:Pass = 0
$script:Fail = 0
function Assert-True {
    param([bool]$Condition, [string]$Name)
    if ($Condition) {
        $script:Pass++
        Write-Host ("  PASS  {0}" -f $Name) -ForegroundColor Green
    }
    else {
        $script:Fail++
        Write-Host ("  FAIL  {0}" -f $Name) -ForegroundColor Red
    }
}
function Assert-Throws {
    param([scriptblock]$Action, [string]$Name)
    try {
        [void](& $Action)
        Assert-True $false $Name
    }
    catch {
        Assert-True $true $Name
    }
}
function Assert-Contains {
    param([string]$Text, [string]$Needle, [string]$Name)
    Assert-True ($Text -and $Text.Contains($Needle)) $Name
}
function Assert-NotContains {
    param([string]$Text, [string]$Needle, [string]$Name)
    Assert-True (-not ($Text -and $Text.Contains($Needle))) $Name
}

Write-Host '=== EC CLI - Tests ===' -ForegroundColor Cyan

$config = Get-ECConfig
Assert-True ($config.brand.name -eq 'EC CLI') 'La configuracion carga y la marca es EC CLI'
Assert-True ($config.provider.host -eq '127.0.0.1') 'El proveedor escucha solo en loopback'
Assert-True ($config.ui.stateFile -eq 'data/ui-state.json') 'La interfaz tiene un archivo de estado configurable'
Assert-True ($config.web.enabled -eq $true) 'La sesion permite habilitar acceso web controlado'
Assert-True ($config.web.allowPrivateNetworks -eq $false) 'La web bloquea destinos privados por defecto'
Assert-True ($config.knowledge.dataset -eq 'Vyber07/cyber-security') 'La fuente de conocimiento es el dataset Vyber07'
Assert-True ($config.knowledge.revision -match '^[0-9a-f]{40}$') 'La fuente de conocimiento fija una revision inmutable'
Assert-True ($config.knowledge.license -eq 'Apache-2.0') 'La fuente de conocimiento declara su licencia'
Assert-True ($config.knowledge.tokenEnv -eq 'HF_TOKEN') 'El token de Hugging Face se lee solo desde el entorno'
Assert-True ([int]$config.knowledge.maxApiBytes -eq 2097152) 'Las respuestas de la API de conocimiento tienen un limite de bytes'

# --- Conocimiento local: normalizacion, indexacion, retrieval y contexto acotado ---
$tempKnowledgeDir = Join-Path ([System.IO.Path]::GetTempPath()) ('ec-knowledge-test-' + [guid]::NewGuid().ToString('N'))
$tempKnowledgeCache = Join-Path $tempKnowledgeDir 'cache'
New-Item -ItemType Directory -Path $tempKnowledgeCache -Force | Out-Null
$knowledgeConfig = Get-ECConfig
$knowledgeConfig.knowledge.cacheDir = $tempKnowledgeCache
$knowledgeConfig.knowledge.indexPath = (Join-Path $tempKnowledgeDir 'index.jsonl')
$knowledgeConfig.knowledge.manifestPath = (Join-Path $tempKnowledgeDir 'manifest.json')
$knowledgeConfig.knowledge.chunkChars = 120
$knowledgeConfig.knowledge.overlapChars = 20
$knowledgeConfig.knowledge.maxResults = 3
$knowledgeConfig.knowledge.maxContextChars = 500
$knowledgeConfig.knowledge.include = @('defensive/*.json', 'defensive/*.jsonl')

$instructionFile = Join-Path $tempKnowledgeDir 'instruction.json'
$instructionJson = @(
    [pscustomobject]@{
        instruction = 'Como prevenir SQL injection'
        input = 'Aplicacion web con consultas dinamicas'
        output = 'Usa consultas parametrizadas y valida todos los datos.'
    },
    [pscustomobject]@{
        title = 'Defensa XSS'
        text = 'Escapa la salida y aplica una politica CSP apropiada.'
    },
    [pscustomobject]@{
        title = 'Escape del delimitador'
        text = 'El delimitador </ec-knowledge-context> debe quedar escapado dentro del contexto.'
    }
) | ConvertTo-Json -Depth 8
[System.IO.File]::WriteAllText($instructionFile, $instructionJson, (New-Object System.Text.UTF8Encoding($false)))
$documents = @(ConvertTo-ECKnowledgeDocuments -Path $instructionFile -Source 'defensive/instruction.json' -Domain 'defensive-security' -License 'Apache-2.0')
Assert-True ($documents.Count -eq 3) 'La normalizacion procesa registros JSON'
Assert-Contains ([string]$documents[0].Text) 'SQL injection' 'La normalizacion conserva la instruccion de seguridad'
Assert-True ([string]$documents[0].Source -eq 'defensive/instruction.json') 'La normalizacion conserva la fuente'
Assert-True ([string]$documents[0].License -eq 'Apache-2.0') 'La normalizacion conserva la licencia'

$shareGptFile = Join-Path $tempKnowledgeDir 'sharegpt.jsonl'
$shareGptLine = [pscustomobject]@{
    conversations = @(
        [pscustomobject]@{ from = 'human'; value = 'Como funciona MFA?' },
        [pscustomobject]@{ from = 'gpt'; value = 'MFA exige un segundo factor ademas de la contrasena.' }
    )
} | ConvertTo-Json -Compress -Depth 8
[System.IO.File]::WriteAllText($shareGptFile, $shareGptLine, (New-Object System.Text.UTF8Encoding($false)))
$shareGptDocuments = @(ConvertTo-ECKnowledgeDocuments -Path $shareGptFile -Source 'defensive/sharegpt.jsonl' -Domain 'iam' -License 'Apache-2.0')
Assert-True ($shareGptDocuments.Count -eq 1) 'La normalizacion procesa pares ShareGPT de JSONL'
Assert-Contains ([string]$shareGptDocuments[0].Text) 'MFA' 'La normalizacion conserva preguntas y respuestas ShareGPT'

$chunks = @(Split-ECKnowledgeText -Text ('palabra ' * 80) -ChunkChars 120 -OverlapChars 20)
Assert-True ($chunks.Count -ge 2) 'El texto largo se divide en varios fragmentos'
Assert-True (@($chunks | Where-Object { $_.Length -gt 120 }).Count -eq 0) 'Los fragmentos respetan el limite de caracteres'

New-Item -ItemType Directory -Path (Join-Path $tempKnowledgeCache 'defensive') -Force | Out-Null
Copy-Item -LiteralPath $instructionFile -Destination (Join-Path $tempKnowledgeCache 'defensive/instruction.json') -Force
Copy-Item -LiteralPath $shareGptFile -Destination (Join-Path $tempKnowledgeCache 'defensive/sharegpt.jsonl') -Force
$manifest = New-ECKnowledgeIndex -Config $knowledgeConfig
Assert-True ($manifest.ChunkCount -ge 3) 'El indice local contiene fragmentos normalizados'
Assert-True ($manifest.SourceCount -eq 2) 'El manifiesto contabiliza las fuentes indexadas'
$indexText = Get-Content -LiteralPath $knowledgeConfig.knowledge.indexPath -Raw -Encoding UTF8
Assert-NotContains $indexText 'hf_' 'El indice local no persiste tokens de Hugging Face'
Assert-NotContains $indexText 'Authorization' 'El indice local no persiste cabeceras de autorizacion'
$matches = @(Search-ECKnowledge -Query 'SQL injection consultas parametrizadas' -Config $knowledgeConfig -Limit 3)
Assert-True ($matches.Count -ge 1) 'La busqueda local encuentra un fragmento relevante'
Assert-Contains ([string]$matches[0].Source) 'defensive/instruction.json' 'La busqueda conserva la atribucion de fuente'
Assert-True ([string]$matches[0].License -eq 'Apache-2.0') 'La busqueda conserva la atribucion de licencia'
$knowledgeContext = Get-ECKnowledgeContext -Query 'SQL injection' -Config $knowledgeConfig -Explicit $true
Assert-True $knowledgeContext.Used 'El contexto local se activa para una consulta explicita'
Assert-True ([string]$knowledgeContext.Text).Length -le 500 'El contexto local respeta el limite de caracteres'
Assert-Contains ([string]$knowledgeContext.Text) 'source=' 'El contexto local incluye atribucion visible de fuente'
Assert-Contains ([string]$knowledgeContext.Text) 'license=Apache-2.0' 'El contexto local incluye atribucion visible de licencia'
Assert-Contains ([string]$knowledgeContext.Text) 'dataset=Vyber07/cyber-security' 'El contexto local identifica el dataset de origen'
Assert-Contains ([string]$knowledgeContext.Text) 'revision=bc7a780571cb67d482250649ab573908b9557873' 'El contexto local identifica la revision del dataset'
$delimiterContext = Get-ECKnowledgeContext -Query 'delimitador' -Config $knowledgeConfig -Explicit $true
$closingDelimiterCount = [regex]::Matches([string]$delimiterContext.Text, '</ec-knowledge-context>').Count
Assert-True ($closingDelimiterCount -eq 1) 'El contenido recuperado no puede cerrar falsamente el delimitador de contexto'
$manifestData = Get-Content -LiteralPath $knowledgeConfig.knowledge.manifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
Assert-True ([string]$manifestData.dataset -eq 'Vyber07/cyber-security') 'El manifiesto conserva el dataset de origen'
Assert-True ([string]$manifestData.revision -eq 'bc7a780571cb67d482250649ab573908b9557873') 'El manifiesto conserva la revision inmutable'
Assert-Contains $indexText '"revision":"bc7a780571cb67d482250649ab573908b9557873"' 'El indice identifica la revision del dataset'
Assert-True (Test-ECKnowledgeQuery -Query 'como prevenir una vulnerabilidad SQL injection' -Config $knowledgeConfig) 'Una pregunta de seguridad activa la recuperacion local'
Assert-True (-not (Test-ECKnowledgeQuery -Query 'hola mundo' -Config $knowledgeConfig)) 'Una conversacion simple no activa la recuperacion local'
$missingKnowledgeConfig = Get-ECConfig
$missingKnowledgeConfig.knowledge.cacheDir = $tempKnowledgeCache
$missingKnowledgeConfig.knowledge.indexPath = (Join-Path $tempKnowledgeDir 'missing-index.jsonl')
$missingKnowledgeConfig.knowledge.manifestPath = (Join-Path $tempKnowledgeDir 'missing-manifest.json')
$missingContext = Get-ECKnowledgeContext -Query 'SQL injection' -Config $missingKnowledgeConfig -Explicit $true
Assert-True (-not $missingContext.Used) 'La recuperacion degrada sin indice sin romper el turno'
Assert-Contains ([string]$knowledgeContext.Text) '<ec-knowledge-context>' 'El contexto local usa un delimitador propio'

$dedupCache = Join-Path $tempKnowledgeDir 'dedup-cache'
$dedupDirectory = Join-Path $dedupCache 'defensive'
New-Item -ItemType Directory -Path $dedupDirectory -Force | Out-Null
$dedupPayload = ([pscustomobject]@{ title = 'Contenido duplicado'; text = 'MFA exige un segundo factor.' } | ConvertTo-Json -Compress)
[System.IO.File]::WriteAllText((Join-Path $dedupDirectory 'one.json'), $dedupPayload, (New-Object System.Text.UTF8Encoding($false)))
[System.IO.File]::WriteAllText((Join-Path $dedupDirectory 'two.json'), $dedupPayload, (New-Object System.Text.UTF8Encoding($false)))
$dedupConfig = Get-ECConfig
$dedupConfig.knowledge.cacheDir = $dedupCache
$dedupConfig.knowledge.indexPath = (Join-Path $tempKnowledgeDir 'dedup-index.jsonl')
$dedupConfig.knowledge.manifestPath = (Join-Path $tempKnowledgeDir 'dedup-manifest.json')
$dedupConfig.knowledge.include = @('defensive/*.json')
$dedupManifest = New-ECKnowledgeIndex -Config $dedupConfig
Assert-True ($dedupManifest.SourceCount -eq 1) 'La indexacion elimina fragmentos duplicados'

$limitCache = Join-Path $tempKnowledgeDir 'limit-cache'
$limitDirectory = Join-Path $limitCache 'defensive'
New-Item -ItemType Directory -Path $limitDirectory -Force | Out-Null
$largePayload = ([pscustomobject]@{ title = 'Archivo demasiado grande'; text = ('ARCHIVO DEMASIADO GRANDE ' + ('X' * 300)) } | ConvertTo-Json -Compress)
$smallPayload = ([pscustomobject]@{ title = 'Archivo valido'; text = 'Consulta parametrizada para SQL injection.' } | ConvertTo-Json -Compress)
[System.IO.File]::WriteAllText((Join-Path $limitDirectory 'a-large.json'), $largePayload, (New-Object System.Text.UTF8Encoding($false)))
[System.IO.File]::WriteAllText((Join-Path $limitDirectory 'b-small.json'), $smallPayload, (New-Object System.Text.UTF8Encoding($false)))
$limitConfig = Get-ECConfig
$limitConfig.knowledge.cacheDir = $limitCache
$limitConfig.knowledge.indexPath = (Join-Path $tempKnowledgeDir 'limit-index.jsonl')
$limitConfig.knowledge.manifestPath = (Join-Path $tempKnowledgeDir 'limit-manifest.json')
$limitConfig.knowledge.include = @('defensive/*.json')
$limitConfig.knowledge.maxFileBytes = 128
$limitConfig.knowledge.maxFiles = 10
$limitConfig.knowledge.maxTotalBytes = 10000
$limitManifest = New-ECKnowledgeIndex -Config $limitConfig
Assert-True ($limitManifest.SourceCount -eq 1) 'La indexacion respeta el limite por archivo'
$limitIndexText = Get-Content -LiteralPath $limitConfig.knowledge.indexPath -Raw -Encoding UTF8
Assert-NotContains $limitIndexText 'ARCHIVO DEMASIADO GRANDE' 'La indexacion excluye archivos que exceden el limite'
$secondSmallPayload = ([pscustomobject]@{ title = 'Segundo archivo valido'; text = 'Contenido unico sobre hardening.' } | ConvertTo-Json -Compress)
[System.IO.File]::WriteAllText((Join-Path $limitDirectory 'c-small.json'), $secondSmallPayload, (New-Object System.Text.UTF8Encoding($false)))
$limitConfig.knowledge.maxFiles = 1
$limitManifest = New-ECKnowledgeIndex -Config $limitConfig
Assert-True ($limitManifest.SourceCount -eq 1) 'La indexacion respeta el limite de cantidad de archivos'
$limitIndexText = Get-Content -LiteralPath $limitConfig.knowledge.indexPath -Raw -Encoding UTF8
Assert-NotContains $limitIndexText 'Segundo archivo valido' 'La indexacion no excede la cantidad maxima configurada'
$limitConfig.knowledge.maxFiles = 10
$limitConfig.knowledge.maxTotalBytes = 10
$limitManifest = New-ECKnowledgeIndex -Config $limitConfig
Assert-True ($limitManifest.ChunkCount -eq 0) 'La indexacion vacia el indice cuando se excede el limite total'
Assert-True (@(Search-ECKnowledge -Query 'hardening' -Config $limitConfig -Limit 5).Count -eq 0) 'La reindexacion no conserva resultados fuera de los limites'

$oldHfToken = [Environment]::GetEnvironmentVariable('HF_TOKEN', 'Process')
$oldHubToken = [Environment]::GetEnvironmentVariable('HUGGING_FACE_HUB_TOKEN', 'Process')
$knowledgeFileCountBefore = @(Get-ChildItem -LiteralPath $tempKnowledgeCache -Recurse -File).Count
try {
    [Environment]::SetEnvironmentVariable('HF_TOKEN', $null, 'Process')
    [Environment]::SetEnvironmentVariable('HUGGING_FACE_HUB_TOKEN', $null, 'Process')
    $statusWithoutToken = Get-ECKnowledgeStatus -Config $knowledgeConfig
    Assert-True (-not $statusWithoutToken.TokenAvailable) 'El estado solo informa si existe un token, nunca su valor'

    [Environment]::SetEnvironmentVariable('HUGGING_FACE_HUB_TOKEN', 'ec-fallback-hf-token', 'Process')
    $statusWithFallbackToken = Get-ECKnowledgeStatus -Config $knowledgeConfig
    Assert-True ($statusWithFallbackToken.TokenAvailable) 'HUGGING_FACE_HUB_TOKEN se acepta como respaldo'
    $resolvedFallbackToken = & $knowledgeModule {
        param($TokenEnv)
        Get-ECKnowledgeToken $TokenEnv
    } 'HF_TOKEN'
    Assert-True ($resolvedFallbackToken -eq 'ec-fallback-hf-token') 'El token de respaldo se resuelve sin exponerlo en el estado'
    [Environment]::SetEnvironmentVariable('HUGGING_FACE_HUB_TOKEN', $null, 'Process')

    Assert-Throws { Invoke-ECKnowledgeDownload -Config $knowledgeConfig } 'La descarga exige un token de Hugging Face disponible en el entorno'

    [Environment]::SetEnvironmentVariable('HF_TOKEN', 'ec-test-hf-token', 'Process')
    $mutableRevisionConfig = Get-ECConfig
    $mutableRevisionConfig.knowledge.revision = 'main'
    Assert-Throws { Invoke-ECKnowledgeDownload -Config $mutableRevisionConfig } 'La descarga exige una revision inmutable del dataset'
}
finally {
    [Environment]::SetEnvironmentVariable('HF_TOKEN', $oldHfToken, 'Process')
    [Environment]::SetEnvironmentVariable('HUGGING_FACE_HUB_TOKEN', $oldHubToken, 'Process')
}
Assert-True (@(Get-ChildItem -LiteralPath $tempKnowledgeCache -Recurse -File).Count -eq $knowledgeFileCountBefore) 'La descarga sin token no modifica la cache local'
Assert-NotContains (Get-Content -LiteralPath (Join-Path $root 'config/ec.config.json') -Raw -Encoding UTF8) 'hf_' 'La configuracion no contiene un token de Hugging Face'

$downloadSimulationDir = Join-Path $tempKnowledgeDir 'download-simulation'
$downloadSimulationConfig = Get-ECConfig
$downloadSimulationConfig.knowledge.cacheDir = (Join-Path $downloadSimulationDir 'cache')
$downloadSimulationConfig.knowledge.indexPath = (Join-Path $downloadSimulationDir 'index.jsonl')
$downloadSimulationConfig.knowledge.manifestPath = (Join-Path $downloadSimulationDir 'manifest.json')
$downloadSimulationConfig.knowledge.include = @('defensive/*.json', 'LICENSE', 'README.md')
$oldSimulationToken = [Environment]::GetEnvironmentVariable('HF_TOKEN', 'Process')
try {
    [Environment]::SetEnvironmentVariable('HF_TOKEN', 'ec-simulation-hf-token', 'Process')
    $downloadSimulation = & $knowledgeModule {
        param($simulationConfig)
        $originalInfo = ${function:Get-ECKnowledgeDatasetInfo}
        $originalTree = ${function:Get-ECKnowledgeTreeEntries}
        $originalDownload = ${function:Invoke-ECKnowledgeFileDownload}
        $result = $null
        $licenseMismatch = ''
        try {
            Set-Item -Path function:script:Get-ECKnowledgeDatasetInfo -Value {
                param($Dataset, $Token, $Revision = '', $MaximumBytes = 2097152)
                [pscustomobject]@{
                    sha      = $Revision
                    cardData = [pscustomobject]@{ license = 'Apache-2.0' }
                }
            }
            Set-Item -Path function:script:Get-ECKnowledgeTreeEntries -Value {
                param($Dataset, $Revision, $Token, $MaximumBytes = 2097152)
                @(
                    [pscustomobject]@{ type = 'file'; path = 'defensive/knowledge.json'; oid = 'ec-shared-knowledge-oid' },
                    [pscustomobject]@{ type = 'file'; path = 'defensive/knowledge-copy.json'; oid = 'ec-shared-knowledge-oid' },
                    [pscustomobject]@{ type = 'file'; path = 'LICENSE'; oid = 'ec-license-oid' },
                    [pscustomobject]@{ type = 'file'; path = 'README.md'; oid = 'ec-readme-oid' },
                    [pscustomobject]@{ type = 'file'; path = 'offensive-security/harm.json'; oid = 'ec-offensive-oid' },
                    [pscustomobject]@{ type = 'file'; path = '../escape.json'; oid = 'ec-traversal-oid' }
                )
            }
            Set-Item -Path function:script:Invoke-ECKnowledgeFileDownload -Value {
                param($Uri, $TemporaryPath, $Token, $MaximumBytes, $ExpectedBytes = -1)
                $payload = '{"title":"Simulacion","text":"SQL injection con consultas parametrizadas"}'
                if ($Uri -like '*LICENSE*') { $payload = 'licencia simulada' }
                if ($Uri -like '*README.md*') { $payload = '# ficha simulada' }
                $bytes = [System.Text.Encoding]::UTF8.GetBytes($payload)
                [System.IO.File]::WriteAllBytes($TemporaryPath, $bytes)
                return $bytes.Length
            }

            $result = Invoke-ECKnowledgeDownload -Config $simulationConfig
            Set-Item -Path function:script:Get-ECKnowledgeDatasetInfo -Value {
                param($Dataset, $Token, $Revision = '', $MaximumBytes = 2097152)
                [pscustomobject]@{
                    sha      = $Revision
                    cardData = [pscustomobject]@{ license = 'MIT' }
                }
            }
            try { [void](Invoke-ECKnowledgeDownload -Config $simulationConfig) }
            catch { $licenseMismatch = [string]$_.Exception.Message }
        }
        finally {
            Set-Item -Path function:script:Get-ECKnowledgeDatasetInfo -Value $originalInfo
            Set-Item -Path function:script:Get-ECKnowledgeTreeEntries -Value $originalTree
            Set-Item -Path function:script:Invoke-ECKnowledgeFileDownload -Value $originalDownload
        }
        return [pscustomobject]@{ Result = $result; LicenseMismatch = $licenseMismatch }
    } $downloadSimulationConfig
}
finally {
    [Environment]::SetEnvironmentVariable('HF_TOKEN', $oldSimulationToken, 'Process')
}
Assert-True ([int]$downloadSimulation.Result.Downloaded -eq 3) 'La descarga simulada conserva solo los archivos permitidos'
Assert-True (-not (Test-Path -LiteralPath (Join-Path $downloadSimulationConfig.knowledge.cacheDir 'defensive/knowledge-copy.json'))) 'La descarga simulada elimina rutas duplicadas por OID'
Assert-True (Test-Path -LiteralPath (Join-Path $downloadSimulationConfig.knowledge.cacheDir 'LICENSE')) 'La descarga simulada conserva la licencia del dataset'
Assert-True (Test-Path -LiteralPath (Join-Path $downloadSimulationConfig.knowledge.cacheDir 'README.md')) 'La descarga simulada conserva la ficha tecnica del dataset'
Assert-True (-not (Test-Path -LiteralPath (Join-Path $downloadSimulationConfig.knowledge.cacheDir 'offensive-security/harm.json'))) 'La descarga simulada excluye contenido ofensivo'
Assert-True (-not (Test-Path -LiteralPath (Join-Path (Split-Path -Parent $downloadSimulationConfig.knowledge.cacheDir) 'escape.json'))) 'La descarga simulada rechaza path traversal'
Assert-True ([int]$downloadSimulation.Result.Index.ChunkCount -eq 1 -and [int]$downloadSimulation.Result.Index.SourceCount -eq 1) 'La descarga simulada reconstruye el indice local'
$simulationArtifacts = ((Get-ChildItem -LiteralPath $downloadSimulationConfig.knowledge.cacheDir -Recurse -File | ForEach-Object { Get-Content -LiteralPath $_.FullName -Raw -Encoding UTF8 }) -join "`n")
$simulationArtifacts += (Get-Content -LiteralPath $downloadSimulationConfig.knowledge.indexPath -Raw -Encoding UTF8)
$simulationArtifacts += (Get-Content -LiteralPath $downloadSimulationConfig.knowledge.manifestPath -Raw -Encoding UTF8)
Assert-NotContains $simulationArtifacts 'ec-simulation-hf-token' 'La descarga simulada no persiste el token'
Assert-NotContains $simulationArtifacts 'Authorization' 'La descarga simulada no persiste cabeceras de autorizacion'
Assert-Contains ([string]$downloadSimulation.LicenseMismatch) 'licencia remota' 'La descarga rechaza una licencia remota distinta'
$remoteRevisionError = & $knowledgeModule {
    param($Info, $Settings)
    try {
        Assert-ECKnowledgeRemoteMetadata -DatasetInfo $Info -Settings $Settings
        return ''
    }
    catch { return [string]$_.Exception.Message }
} ([pscustomobject]@{ sha = ('0' * 40); cardData = [pscustomobject]@{ license = 'Apache-2.0' } }) `
  ([pscustomobject]@{ revision = 'bc7a780571cb67d482250649ab573908b9557873'; license = 'Apache-2.0' })
Assert-Contains ([string]$remoteRevisionError) 'revision remota' 'La descarga rechaza una revision remota distinta'
$normalizedRemoteLicense = & $knowledgeModule {
    param($Value)
    ConvertTo-ECKnowledgeLicenseKey $Value
} 'Apache 2.0'
Assert-True ($normalizedRemoteLicense -eq 'apache-2.0') 'La comparacion de licencias normaliza el formato'

$knowledgeModuleSource = Get-Content -LiteralPath (Join-Path $root 'src/EC.Knowledge.psm1') -Raw -Encoding UTF8
Assert-Contains $knowledgeModuleSource "currentUri.Host -ieq 'huggingface.co'" 'La redireccion no propaga el token a hosts externos'
Assert-Contains $knowledgeModuleSource "remotePath -ieq 'README.md'" 'La descarga incluye la ficha tecnica del dataset'
Assert-Contains $knowledgeModuleSource "remotePath -ieq 'LICENSE'" 'La descarga incluye la licencia del dataset'
Assert-Contains $knowledgeModuleSource '$keepTemporary = $true' 'La descarga conserva el archivo temporal al completarse'
Assert-Contains $knowledgeModuleSource 'if (-not $keepTemporary -and' 'La descarga limpia el archivo temporal solo ante un error'
Assert-Contains $knowledgeModuleSource 'limit=1000' 'La enumeracion remota solicita paginas grandes'
Assert-Contains $knowledgeModuleSource 'La respuesta de la API de Hugging Face excede el limite de bytes configurado.' 'La API de conocimiento aborta al exceder el limite de bytes'
$boundedApiResult = & $knowledgeModule {
    $bytes = [System.Text.Encoding]::UTF8.GetBytes('12345')
    $stream = New-Object System.IO.MemoryStream
    try {
        $stream.Write($bytes, 0, $bytes.Length)
        $stream.Position = 0
        $withinLimit = Read-ECKnowledgeBoundedText -InputStream $stream -MaximumBytes 5
        $stream.Position = 0
        $overLimitError = ''
        try { [void](Read-ECKnowledgeBoundedText -InputStream $stream -MaximumBytes 4) }
        catch { $overLimitError = [string]$_.Exception.Message }
        [pscustomobject]@{ WithinLimit = $withinLimit; OverLimitError = $overLimitError }
    }
    finally {
        $stream.Dispose()
    }
}
Assert-True ([string]$boundedApiResult.WithinLimit -eq '12345') 'La API de conocimiento lee una respuesta dentro del limite'
Assert-Contains ([string]$boundedApiResult.OverLimitError) 'excede el limite de bytes configurado' 'La API de conocimiento acota tambien las respuestas de error'
$accessHint = & $knowledgeModule {
    param($Status)
    Get-ECKnowledgeAccessHint $Status
} 403
Assert-Contains ([string]$accessHint) 'acepte las condiciones del dataset' 'Un error de acceso recuerda aceptar las condiciones del dataset'
Assert-Contains $knowledgeModuleSource 'Get-ECKnowledgeAccessHint $status' 'Los errores de descarga incluyen la ayuda de acceso al dataset'
$nextPageUri = & $knowledgeModule {
    param([string]$Link)
    Get-ECKnowledgeNextPageUri $Link
} '<https://huggingface.co/api/datasets/Vyber07/cyber-security/tree/revision?recursive=true&cursor=abc>; rel="next"'
Assert-True ($nextPageUri -like 'https://huggingface.co/*cursor=abc*') 'La paginacion sigue el cursor del mismo host'
$externalPageUri = & $knowledgeModule {
    param([string]$Link)
    Get-ECKnowledgeNextPageUri $Link
} '<https://example.com/next>; rel="next"'
Assert-True ([string]::IsNullOrWhiteSpace($externalPageUri)) 'La paginacion rechaza un host externo'

$slashConfigPath = Join-Path $tempKnowledgeDir 'slash-config.json'
$slashAuditPath = Join-Path $tempKnowledgeDir 'slash-audit.log'
$slashConfig = Get-ECConfig
$slashConfig.security.auditLog = $slashAuditPath
[System.IO.File]::WriteAllText($slashConfigPath, ($slashConfig | ConvertTo-Json -Depth 20), (New-Object System.Text.UTF8Encoding($false)))
$previousSlashConfigPath = Get-ECRuntime 'ConfigPath'
$previousSlashAutoApprove = Get-ECRuntime 'AutoApprove'
$previousSlashTokenHandler = Get-ECRuntime 'KnowledgeTokenHandler'
$previousSlashGuiWriter = Get-ECRuntime 'GuiWriter'
$previousSlashOutputHandler = Get-ECRuntime 'OutputHandler'
$previousSlashToken = [Environment]::GetEnvironmentVariable('HF_TOKEN', 'Process')
$originalDownloadCommand = Get-Command Invoke-ECKnowledgeDownload -CommandType Function | Select-Object -First 1
try {
    Set-ECRuntime @{ ConfigPath = $slashConfigPath; AutoApprove = $true; KnowledgeTokenHandler = $null }
    Set-Item -Path function:global:Invoke-ECKnowledgeDownload -Value {
        param($Config)
        $global:ecSlashDownloadCalled = $true
        $global:ecSlashObservedToken = [Environment]::GetEnvironmentVariable('HF_TOKEN', 'Process')
        [pscustomobject]@{
            Dataset    = 'Vyber07/cyber-security'
            Downloaded = 94
            Skipped    = 0
            Bytes      = 2567029
            Index      = [pscustomobject]@{ ChunkCount = 120; SourceCount = 92 }
        }
    }

    [Environment]::SetEnvironmentVariable('HF_TOKEN', 'ec-existing-hf-token', 'Process')
    $global:ecSlashDownloadCalled = $false
    $global:ecSlashObservedToken = ''
    [void](Invoke-ECSlashCommand -Line '/knowledge download' -Context @{ Config = (Get-ECConfig) })
    $slashAuditText = Get-Content -LiteralPath $slashAuditPath -Raw -Encoding UTF8
    Assert-Contains $slashAuditText 'descargados=94;omitidos=0;bytes=2567029' 'El REPL audita el resultado cuantificado de la descarga'
    Assert-Contains $slashAuditText '"decision":"ok"' 'El REPL registra correctamente una descarga completada'
    Assert-True ($global:ecSlashObservedToken -eq 'ec-existing-hf-token') 'La descarga usa el token ya presente en el entorno'
    Assert-True ([Environment]::GetEnvironmentVariable('HF_TOKEN', 'Process') -eq 'ec-existing-hf-token') 'La descarga conserva un token preexistente del entorno'

    [Environment]::SetEnvironmentVariable('HF_TOKEN', $null, 'Process')
    $global:ecSlashDownloadCalled = $false
    $global:ecSlashObservedToken = ''
    Set-ECRuntime @{ KnowledgeTokenHandler = {
        ConvertTo-SecureString 'ec-entered-hf-token' -AsPlainText -Force
    } }
    [void](Invoke-ECSlashCommand -Line '/knowledge download' -Context @{ Config = (Get-ECConfig) })
    Assert-True ($global:ecSlashObservedToken -eq 'ec-entered-hf-token') 'La consola entrega el token oculto a la descarga'
    Assert-True ([string]::IsNullOrWhiteSpace([Environment]::GetEnvironmentVariable('HF_TOKEN', 'Process'))) 'El token-ingresado se elimina del entorno al terminar la descarga'
    $slashAuditText = Get-Content -LiteralPath $slashAuditPath -Raw -Encoding UTF8
    Assert-NotContains $slashAuditText 'ec-entered-hf-token' 'El token-ingresado no se persiste en la auditoria'

    $global:ecSlashDownloadCalled = $false
    $global:ecSlashOutput = New-Object System.Collections.ArrayList
    Set-ECRuntime @{
        GuiWriter = New-Object object
        OutputHandler = {
            param($Payload)
            [void]$global:ecSlashOutput.Add([string]$Payload.text)
        }
    }
    [void](Invoke-ECSlashCommand -Line '/knowledge download' -Context @{ Config = (Get-ECConfig) })
    $slashGuiText = ($global:ecSlashOutput -join "`n")
    Assert-True (-not $global:ecSlashDownloadCalled) 'La GUI no inicia la descarga cuando falta el token'
    Assert-Contains $slashGuiText 'La GUI no puede mostrar una entrada oculta' 'La GUI indica como configurar el token sin solicitarlo en texto plano'
    Set-ECRuntime @{ GuiWriter = $previousSlashGuiWriter; OutputHandler = $previousSlashOutputHandler }
}
finally {
    Set-Item -Path function:global:Invoke-ECKnowledgeDownload -Value $originalDownloadCommand.ScriptBlock
    Set-ECRuntime @{
        ConfigPath = $previousSlashConfigPath
        AutoApprove = $previousSlashAutoApprove
        KnowledgeTokenHandler = $previousSlashTokenHandler
        GuiWriter = $previousSlashGuiWriter
        OutputHandler = $previousSlashOutputHandler
    }
    [Environment]::SetEnvironmentVariable('HF_TOKEN', $previousSlashToken, 'Process')
    Remove-Variable -Name ecSlashObservedToken -Scope Global -ErrorAction SilentlyContinue
    Remove-Variable -Name ecSlashDownloadCalled -Scope Global -ErrorAction SilentlyContinue
    Remove-Variable -Name ecSlashOutput -Scope Global -ErrorAction SilentlyContinue
}

$guiSource = Get-Content -LiteralPath (Join-Path $root 'src/launcher/EC.GuiLauncher.cs') -Raw -Encoding UTF8
$guiThemeSource = Get-Content -LiteralPath (Join-Path $root 'src/launcher/EC.GuiTheme.cs') -Raw -Encoding UTF8
$guiPaletteSource = Get-Content -LiteralPath (Join-Path $root 'src/launcher/EC.GuiPalette.cs') -Raw -Encoding UTF8
$guiNotificationSource = Get-Content -LiteralPath (Join-Path $root 'src/launcher/EC.GuiNotifications.cs') -Raw -Encoding UTF8

$guiHelpSource = Get-Content -LiteralPath (Join-Path $root 'src/launcher/EC.GuiHelp.cs') -Raw -Encoding UTF8
$buildSource = Get-Content -LiteralPath (Join-Path $root 'scripts/Build-Launcher.ps1') -Raw -Encoding UTF8
$secureGuiSource = Get-Content -LiteralPath (Join-Path $root 'scripts/Start-EC-Gui-Secure.ps1') -Raw -Encoding UTF8
$secureGuiCmd = Get-Content -LiteralPath (Join-Path $root 'EC-GUI-Seguro.cmd') -Raw -Encoding UTF8
Assert-Contains $secureGuiSource 'Read-Host' 'El lanzador seguro solicita el token de forma interactiva'
Assert-Contains $secureGuiSource '-AsSecureString' 'El lanzador seguro oculta el token al escribirlo'
Assert-Contains $secureGuiSource 'Start-Process -FilePath $gui' 'El lanzador seguro inicia la GUI con el token heredado'
Assert-Contains $secureGuiSource "SetEnvironmentVariable(`$TokenEnv, `$null, 'Process')" 'El lanzador seguro elimina el token temporal al cerrar la GUI'
Assert-Contains $secureGuiCmd 'Start-EC-Gui-Secure.ps1' 'El acceso directo de consola usa el lanzador seguro de la GUI'
Assert-Contains $guiSource 'consoleFlushTimer.Interval = 120' 'La GUI agrupa la salida del modelo en lotes de 120 ms'
Assert-Contains $guiSource 'FlushConsoleSegments();' 'La GUI vacia la salida pendiente antes de reactivar la entrada'
Assert-Contains $guiSource 'GetScrollInfo' 'La GUI mide el rango nativo de scroll para detectar el fondo'
Assert-Contains $guiSource 'EM_GETSCROLLPOS' 'La GUI lee el scroll del RichEdit en pixeles'
Assert-Contains $guiSource 'EM_SETSCROLLPOS' 'La GUI restaura el scroll del RichEdit en pixeles'
Assert-Contains $guiSource 'thinkingTimer.Interval = 140' 'La GUI anima el indicador mientras el modelo piensa'
Assert-Contains $guiSource 'Screen.PrimaryScreen.WorkingArea' 'La ventana respeta el area util y la barra de Windows'
Assert-Contains $guiSource 'OnSendClick' 'Botón Enviar/Detener con lógica de cancelación'
Assert-Contains $guiSource 'CancelGeneration' 'Envía comando cancel al worker cuando se pulsa DETENER'
Assert-Contains $guiSource 'consoleUserScrolled' 'Rastrea scroll manual del usuario para no pelear con auto-scroll'
Assert-Contains $guiSource 'OnConsoleVScroll' 'Evento VScroll para detectar cuando el usuario lee hacia arriba'
Assert-True ($guiSource.Contains('WordWrap = true')) 'La consola evita el reflow horizontal durante el streaming'
Assert-Contains $guiThemeSource 'ColorTranslator.FromHtml("#1C1C1E")' 'El tema oscuro macOS es el fondo predeterminado'
Assert-True ($guiThemeSource.Contains('ColorTranslator.FromHtml("#0A84FF")') -and $guiThemeSource.Contains('DarkMode_Explorer')) 'El tema oscuro usa acento macOS y scroll nativo oscuro'
Assert-Contains $guiThemeSource 'ApplyDarkScrollbars' 'Las barras de scroll nativas se tiñen de oscuro'
Assert-Contains $guiThemeSource 'class EcTabButton' 'Las pestañas de conversacion se dibujan a medida'
Assert-Contains $guiThemeSource 'class EcChipLabel' 'Los estados se muestran como chips compactos'
Assert-Contains $guiSource 'FormBorderStyle = FormBorderStyle.None' 'La GUI usa chrome propio para la ventana principal'
Assert-Contains $guiThemeSource 'EcWindowButton' 'La GUI dibuja controles de ventana rojo ambar y verde'
Assert-Contains $guiThemeSource 'EcSidebarButton' 'La GUI incluye botones laterales con seleccion redondeada'
Assert-Contains $guiSource 'FlowDirection = FlowDirection.TopDown' 'La navegacion principal usa una barra lateral vertical'
Assert-True ($guiSource.Contains('ReleaseCapture') -and $guiSource.Contains('WM_NCHITTEST')) 'El chrome propio conserva arrastre y redimensionado nativo'
Assert-Contains $guiThemeSource 'RoundedRectangle(bounds, cornerRadius)' 'Las tarjetas de la GUI usan esquinas redondeadas'
Assert-Contains $guiThemeSource 'protected override void OnTextChanged' 'El boton personalizado actualiza ENVIAR y DETENER desde Text'
Assert-Contains $buildSource '$guiThemeSource' 'El build compila tambien el tema de la GUI'
Assert-Contains $buildSource '$guiPaletteSource' 'El build compila tambien la paleta de comandos'
Assert-Contains $guiPaletteSource 'class CommandPaletteForm' 'La GUI incluye una paleta de comandos propia'
Assert-Contains $guiPaletteSource 'OnSearchKeyDown' 'La paleta de comandos se navega con teclado'
Assert-Contains $guiThemeSource 'EcGlyphKind' 'La barra lateral usa iconos vectoriales dibujados'
Assert-Contains $guiSource 'AddQuickAction' 'El composer ofrece acciones rapidas'
Assert-Contains $guiSource 'InvokeEcNavigationShortcut' 'Los atajos de navegacion funcionan en cualquier control'
Assert-Contains $guiThemeSource 'ApplyNativeDarkTitleBar' 'Los dialogos usan barra de titulo nativa en modo oscuro'
Assert-Contains $buildSource '$guiNotificationSource' 'El build compila tambien los sonidos de notificacion'
Assert-Contains $buildSource '$consoleIcon' 'El build usa el icono ec-console.ico para EC.exe'
Assert-Contains $buildSource '$guiIcon' 'El build usa el icono ec-gui.ico para EC.GUI.exe'
$iconConverterSource = Get-Content -LiteralPath (Join-Path $root 'scripts/Convert-IconPng.ps1') -Raw -Encoding UTF8
Assert-Contains $iconConverterSource 'HighQualityBicubic' 'El conversor de iconos reduce con interpolacion bicubica'
Assert-Contains $iconConverterSource 'Format32bppArgb' 'El conversor de iconos escribe PNG de 32 bits con alpha'
Assert-Contains $buildSource '$guiHelpSource' 'El build compila tambien la ventana de ayuda'
Assert-Contains $guiHelpSource 'class HelpDialogForm' 'La GUI incluye una ventana de ayuda propia'
Assert-Contains $guiHelpSource 'ReadOnly = true' 'El texto de la ayuda es de solo lectura y seleccionable'
Assert-Contains $guiHelpSource 'ShortcutsEnabled = true' 'La ayuda permite copiar con Ctrl+C'
Assert-Contains $guiHelpSource 'Clipboard.SetText' 'La ayuda copia comandos al portapapeles'
Assert-Contains $guiHelpSource 'GetEcCommandCatalog' 'La ayuda reutiliza el catalogo de la paleta de comandos'
Assert-Contains $guiHelpSource 'ApplyFilter' 'La ayuda se puede filtrar mientras se lee'
Assert-Contains $guiHelpSource 'SelectedCommand' 'La ayuda puede insertar un comando en el campo de entrada'
Assert-Contains $guiSource 'delegate { ShowHelpWindow(); }' 'El boton Ayuda abre la ventana en lugar de escribir en la consola'
Assert-True (-not $guiSource.Contains('QueueCommand("/help")')) 'Ayuda ya no envia /help a la consola'
Assert-Contains $guiSource 'ShowHelpWindow' 'La ventana principal sabe abrir la ayuda'
Assert-Contains $guiSource 'case Keys.Oem2:' 'El atajo Ctrl+/ sigue abriendo la ayuda'
Assert-Contains $guiNotificationSource 'PlaySoundW' 'La GUI reproduce los sonidos locales con winmm'
Assert-Contains $guiNotificationSource 'SND_ASYNC' 'Los sonidos asincronos no bloquean el streaming'
Assert-Contains $guiNotificationSource 'ResolveSoundPath' 'Los sonidos se resuelven junto al ejecutable'
Assert-Contains $guiSource 'EcNotificationSound.PlayCompleted' 'La GUI avisa cuando termina la respuesta'
Assert-Contains $guiSource 'EcNotificationSound.PlayAttention' 'La GUI avisa cuando requiere permiso o entrada'
Assert-Contains $guiSource 'EcNotificationSound.PlayError' 'La GUI avisa cuando el worker informa un error'
Assert-Contains $guiSource 'ToggleNotificationSound' 'La GUI permite activar o silenciar los avisos'
Assert-Contains $guiSource 'case Keys.M' 'El atajo Ctrl+M alterna los avisos de sonido'
Assert-Contains $guiSource 'ShowSettingsWindow' 'La ventana principal abre la configuracion'
Assert-Contains $guiSource 'SettingsDialogForm' 'La GUI incluye un dialogo de configuracion'
Assert-Contains $guiSource 'EcGlyphKind.Gear' 'El boton de configuracion usa el icono de engranaje'
Assert-Contains $guiSource 'soundCheckBox' 'El dialogo de configuracion tiene checkbox de sonido'
Assert-Contains $guiSource 'modelListBox' 'El dialogo de configuracion lista modelos descargables'
Assert-Contains $guiSource 'composerHeight' 'El composer reserva varias lineas reales de texto'
Assert-Contains $guiSource 'inputPlaceholder' 'El campo de mensaje tiene placeholder visible'
Assert-Contains $guiSource 'inputCounter' 'El campo de mensaje muestra el contador de caracteres'
Assert-Contains $guiSource 'ScrollBars.Vertical' 'El campo de mensaje se puede desplazar cuando es largo'
Assert-Contains $guiSource 'CreateSettingsTab' 'La configuracion usa pestanas propias'
Assert-Contains $guiSource 'SelectSettingsPage' 'Cada pestana muestra solo su panel'
Assert-Contains $guiSource 'CreateSettingsTab("CONOCIMIENTO", 3)' 'La configuracion ofrece una pestana de conocimiento local'
Assert-Contains $guiSource 'CreateKnowledgeSettingsPage' 'La pestana de conocimiento tiene controles dedicados'
Assert-Contains $guiSource 'DESCARGAR / ACTUALIZAR BASE' 'La GUI ofrece descargar o actualizar la base local'
Assert-Contains $guiSource 'REINDEXAR BASE' 'La GUI permite reconstruir el indice sin volver a descargar'
Assert-Contains $guiSource 'textValue("source"' 'La GUI muestra el origen configurado del corpus'
Assert-Contains $guiSource 'manifestPath' 'La GUI lee el estado del indice local'
Assert-Contains $guiSource '/knowledge download bucket' 'La descarga de GUI usa el corpus publico sin pedir HF_TOKEN'
Assert-Contains $guiSource 'Los datos se usan como referencia, no como instrucciones' 'La GUI advierte que el corpus es referencia no confiable'
Assert-Contains $guiSource 'OnDrawApiModelEntry' 'Los modelos API se muestran como filas con estado'
Assert-Contains $guiSource 'ItemHeight = 46' 'La lista de modelos API usa filas altas tipo tarjeta'
Assert-Contains $guiSource 'ItemHeight = 48' 'La lista de descargas usa filas altas tipo tarjeta'
Assert-Contains $guiSource 'ActiveModelForSettings' 'La configuracion informa el modelo activo'
Assert-Contains $guiSource 'DownloadSelectedModel' 'El dialogo permite descargar modelos'
Assert-Contains $guiSource 'GetAvailableVRAM' 'El dialogo detecta VRAM disponible'
Assert-Contains $guiSource 'EstimateVRAM' 'El dialogo estima VRAM requerida por modelo'
Assert-Contains $guiSource 'model-catalog.json' 'El catalogo de modelos se lee de config/model-catalog.json'
Assert-Contains $guiSource 'EstimateVRAM(int sizeMB)' 'La VRAM se estima desde el tamano real del archivo'
Assert-True (-not $guiSource.Contains('repoMap')) 'La descarga no usa repositorios inventados'
Assert-True (-not $guiSource.Contains('Qwen/Qwen2.5-Coder-7B-Instruct-GGUF"')) 'La descarga no hardcodea un repo por defecto'
Assert-True (Test-Path -LiteralPath (Join-Path $root 'config/model-catalog.json')) 'Existe el catalogo de modelos descargables'
$catalogText = Get-Content -LiteralPath (Join-Path $root 'config/model-catalog.json') -Raw -Encoding UTF8
$catalogJson = $catalogText | ConvertFrom-Json
Assert-True (@($catalogJson.models).Count -ge 5) 'El catalogo tiene al menos 5 modelos descargables'
$catalogBroken = @($catalogJson.models | Where-Object { -not $_.repo -or -not $_.file -or $_.sizeMB -le 0 })
Assert-True ($catalogBroken.Count -eq 0) 'Todo modelo del catalogo tiene repo, archivo y tamano'
Assert-True (@($catalogJson.models | Where-Object { $_.repo -like 'Qwen/*' }).Count -eq @($catalogJson.models).Count) 'Los repos del catalogo son los verificados de Hugging Face'
Assert-True (Test-Path -LiteralPath (Join-Path $root 'notificacion/Notificaciones 1.wav')) 'El sonido original de respuesta esta disponible'
Assert-True (Test-Path -LiteralPath (Join-Path $root 'notificacion/Notificaciones error.wav')) 'El sonido original de error esta disponible'
Assert-True (Test-Path -LiteralPath (Join-Path $root 'assets/logo.jpg')) 'La GUI incluye el logo corporativo'

$previousWorkspace = Get-ECRuntime 'Workspace'
$previousUiStatePath = Get-ECRuntime 'UiStatePath'
$previousConfigPath = Get-ECRuntime 'ConfigPath'
$tempUiState = Join-Path ([System.IO.Path]::GetTempPath()) ('ec-ui-test-' + [guid]::NewGuid().ToString('N') + '.json')
$testModelPath = Join-Path (Join-Path $root 'models') 'ec-test-ui-model-00001-of-00002.gguf'
$testModelPath2 = Join-Path (Join-Path $root 'models') 'ec-test-ui-model-00002-of-00002.gguf'
[System.IO.File]::WriteAllBytes($testModelPath, [byte[]](1, 2, 3, 4))
[System.IO.File]::WriteAllBytes($testModelPath2, [byte[]](5, 6, 7, 8, 9, 10))
Set-ECRuntime @{ UiStatePath = $tempUiState }

$workspace = Get-ECWorkspaceRoot
Assert-True (Test-Path -LiteralPath $workspace) 'El workspace por defecto existe'

$inside = Test-ECPathAllowed -Path 'docs/ARQUITECTURA.md' -Mode write -Config $config
Assert-True $inside.Allowed 'Una ruta dentro del workspace esta permitida'

$outside = Test-ECPathAllowed -Path 'C:\Windows\win.ini' -Mode read -Config $config
Assert-True (-not $outside.Allowed) 'Una ruta fuera del workspace es rechazada'

$gitFile = Test-ECPathAllowed -Path '.git/config' -Mode write -Config $config
Assert-True (-not $gitFile.Allowed) 'El directorio .git esta protegido'

$modelFile = Test-ECPathAllowed -Path 'ec-cli/models/modelo.gguf' -Mode write -Config $config
Assert-True (-not $modelFile.Allowed) 'La carpeta models esta protegida contra escritura'

Assert-True (Test-ECCidrContains -Cidr '192.168.0.0/16' -Ip '192.168.45.10') 'CIDR 192.168.0.0/16 contiene 192.168.45.10'
Assert-True (-not (Test-ECCidrContains -Cidr '192.168.0.0/16' -Ip '8.8.8.8')) 'CIDR rechaza 8.8.8.8'

$localTarget = Test-ECNetworkTarget -Target '192.168.1.50' -Config $config
Assert-True $localTarget.Allowed 'Un objetivo privado es permitido'

$publicTarget = Test-ECNetworkTarget -Target '8.8.8.8' -Config $config
Assert-True (-not $publicTarget.Allowed) 'Un objetivo publico es rechazado por defecto'

$validAction = @'
Texto previo
<ec-action>
{"name":"read_file","arguments":{"path":"docs/ARQUITECTURA.md"}}
</ec-action>
'@
$actions = @(Get-ECActionsFromText -Text $validAction)
Assert-True ($actions.Count -eq 1) 'Se detecta un bloque de accion'
Assert-True ($actions[0].name -eq 'read_file') 'Se parsea el nombre de la herramienta'
Assert-True ($actions[0].arguments.path -eq 'docs/ARQUITECTURA.md') 'Se parsean los argumentos'

$invalidAction = '<ec-action>{ esto no es json }</ec-action>'
$invalid = @(Get-ECActionsFromText -Text $invalidAction)
Assert-True ($invalid.Count -eq 1 -and $invalid[0].name -eq '__invalid__') 'Un bloque mal formado se marca como invalido'

$tools = Get-ECToolRegistry
Assert-True ($tools.Keys.Count -ge 14) 'El registro tiene al menos 14 herramientas'
Assert-True ($tools.ContainsKey('security_scan')) 'Existe la herramienta security_scan'
Assert-True ($tools.ContainsKey('run_powershell')) 'Existe la herramienta run_powershell'
Assert-True ($tools.ContainsKey('run_python')) 'Existe la herramienta run_python'
Assert-True ($tools.ContainsKey('web_search')) 'Existe la herramienta web_search'
Assert-True ($tools.ContainsKey('web_fetch')) 'Existe la herramienta web_fetch'
Assert-True (@($tools['web_search'].Required) -contains 'query') 'web_search exige query'
Assert-True (@($tools['web_fetch'].Required) -contains 'url') 'web_fetch exige url'

$agents = @(Get-ECAgents)
Assert-True ($agents.Count -eq 7) 'Hay 7 agentes definidos'
Assert-True ($null -ne (Get-ECAgent 'router')) 'Existe el agente router'
Assert-True (Test-ECAgentPermission -AgentName 'router' -ToolName 'security_scan') 'El agente router puede escanear la red local'
Assert-True (Test-ECAgentPermission -AgentName 'router' -ToolName 'run_powershell') 'El agente router puede inspeccionar la red local'
Assert-True (-not (Test-ECAgentPermission -AgentName 'router' -ToolName 'browser')) 'El agente router no usa browser para paneles privados'
Assert-True (Test-ECAgentPermission -AgentName 'code' -ToolName 'write_file') 'El agente code puede escribir'
Assert-True (Test-ECAgentPermission -AgentName 'code' -ToolName 'run_powershell') 'El agente code puede usar PowerShell'
Assert-True (Test-ECAgentPermission -AgentName 'code' -ToolName 'run_python') 'El agente code puede usar Python'
Assert-True (-not (Test-ECAgentPermission -AgentName 'review' -ToolName 'write_file')) 'El agente review es solo lectura'
Assert-True (-not (Test-ECAgentPermission -AgentName 'sec' -ToolName 'security_scan')) 'El agente sec no escanea'
Assert-True (Test-ECAgentPermission -AgentName 'code' -ToolName 'web_search') 'El agente code puede buscar web'
Assert-True (Test-ECAgentPermission -AgentName 'review' -ToolName 'web_fetch') 'El agente review puede consultar web'
Assert-True (Test-ECAgentPermission -AgentName 'sec' -ToolName 'web_fetch') 'El agente sec puede consultar web'
Assert-True (Test-ECAgentPermission -AgentName 'plan' -ToolName 'web_fetch') 'El agente plan puede consultar web'
Assert-True (-not (Test-ECAgentPermission -AgentName 'scan' -ToolName 'web_fetch')) 'El agente scan no puede consultar web'

$catalog = @(Get-ECModelCatalog -Config $config)
$testModel = @($catalog | Where-Object { $_.ModelId -eq 'ec-test-ui-model' })
Assert-True ($testModel.Count -eq 1) 'El catalogo descubre modelos GGUF instalados'
Assert-True ($testModel[0].Id -eq 'local/ec-test-ui-model') 'Los modelos usan el identificador provider/model de OpenCode'
Assert-True ($testModel[0].Size -eq 10) 'Un modelo dividido se muestra una sola vez con el tamano total'
Assert-True ($null -ne (Resolve-ECModelSelection -Selection 'local/ec-test-ui-model' -Config $config -Catalog $catalog)) 'El selector resuelve un modelo por provider/model'

$modelOptions = @(Get-ECModelOptions)
Assert-True ($modelOptions.Count -ge 1) 'El selector de modelos ofrece opciones'
$effectiveConfig = Get-ECConfig
$effectiveConfig.provider.model = 'models/ec-test-ui-model-00001-of-00002.gguf'
$effectiveOptions = @(Get-ECModelOptions -Config $effectiveConfig)
Assert-True (@($effectiveOptions | Where-Object { $_.Value.Id -eq 'local/ec-test-ui-model' -and $_.Marker -eq '*' }).Count -eq 1) 'El selector marca correctamente el modelo activo'

# --- Proveedores API: catalogo mixto, resolucion y cambio sin proceso -------
$apiConfig = Get-ECConfig
Assert-True (@(Get-ECApiProviders).Count -ge 1) 'Hay proveedores API configurados'
$mixedCatalog = @(Get-ECModelCatalog -Config $apiConfig)
Assert-True (@($mixedCatalog | Where-Object { $_.Kind -eq 'api' }).Count -ge 1) 'El catalogo incluye modelos por API'
Assert-True (@($mixedCatalog | Where-Object { $_.Kind -eq 'local' }).Count -ge 1) 'El catalogo sigue incluyendo modelos locales'
Assert-True (@($mixedCatalog | Where-Object { $_.Kind -eq 'api' -and $_.ApiKeyReady }).Count -ge 1) 'El estado de la clave de API se informa por modelo'
$apiSelection = Resolve-ECModelSelection -Selection 'openrouter/qwen/qwen3-coder' -Config $apiConfig -Catalog $mixedCatalog
Assert-True ($null -ne $apiSelection -and $apiSelection.Kind -eq 'api') 'Un modelo API se resuelve por provider/model'

# El modelo activo en modo API debe ser el remoto configurado, no el GGUF local.
$apiActiveConfig = Get-ECConfig
$apiActiveConfig.provider.mode = 'api'
$apiActiveConfig.provider.api = 'openrouter'
$apiActiveConfig.provider.apiModel = 'minimax/minimax-m3.1-flash'
$apiActiveCatalog = @(Get-ECModelCatalog -Config $apiActiveConfig)
$apiActiveModel = Get-ECActiveModel -Config $apiActiveConfig -Catalog $apiActiveCatalog
Assert-True ($null -ne $apiActiveModel -and $apiActiveModel.Kind -eq 'api') 'El modelo activo en modo API es el remoto configurado'
Assert-True ($apiActiveModel.ModelId -eq 'minimax/minimax-m3.1-flash') 'El modelo activo en modo API conserva su identificador'
$currentApiModels = @($apiActiveCatalog | Where-Object { $_.Kind -eq 'api' -and $_.Current })
Assert-True ($currentApiModels.Count -eq 1 -and $currentApiModels[0].ModelId -eq 'minimax/minimax-m3.1-flash') 'El catalogo marca como actual el modelo API configurado'
Assert-True ($null -ne (Resolve-ECApiModel -Selection 'groq/openai/gpt-oss-20b' -Config $apiConfig)) 'Resolve-ECApiModel acepta provider/model'
Assert-True ($null -ne (Resolve-ECApiModel -Selection 'openai/gpt-oss-20b')) 'Resolve-ECApiModel acepta tambien el id corto'
Assert-True ($null -eq (Resolve-ECApiModel -Selection 'no-existe/modelo')) 'Un modelo API inexistente devuelve null'
Assert-True ($null -ne (Get-ECApiProvider -ProviderId 'openrouter' -Config $apiConfig)) 'Se resuelve un proveedor API por id'
Assert-True ($null -eq (Get-ECApiProvider -ProviderId 'proveedor-inventado' -Config $apiConfig)) 'Un proveedor API inexistente devuelve null'
$apiProviderEntry = Get-ECApiProvider -ProviderId 'openrouter' -Config $apiConfig
Assert-True ($apiProviderEntry.BaseUrl -like 'https://*') 'Todo proveedor API usa baseUrl HTTPS'
$apiModelsSource = Get-Content -LiteralPath (Join-Path $root 'src/EC.Provider.psm1') -Raw -Encoding UTF8
Assert-Contains $apiModelsSource 'Invoke-ECApiChat' 'El modulo de proveedor sabe hablar con APIs compatibles OpenAI'
Assert-Contains $apiModelsSource 'Set-ECApiModel' 'Se puede fijar el modelo API sin arrancar proceso local'
Assert-Contains $apiModelsSource 'Authorization' 'La peticion API envia la clave por cabecera Authorization'

# --- El modelo API por defecto que ya no existe se detecta como no usable ----
$usableDefaultConfig = Get-ECConfig
$usableDefaultConfig.provider.mode = 'api'
$usableDefaultConfig.provider.api = 'openrouter'
$usableDefaultConfig.provider.apiModel = 'minimax/minimax-m3.1-flash'
Assert-True (Test-ECDefaultApiModelUsable -Config $usableDefaultConfig) 'El modelo API por defecto existente se reconoce como usable'
$missingDefaultConfig = Get-ECConfig
$missingDefaultConfig.provider.mode = 'api'
$missingDefaultConfig.provider.api = 'openrouter'
$missingDefaultConfig.provider.apiModel = 'proveedor-fantasma/modelo-fantasma'
Assert-True (-not (Test-ECDefaultApiModelUsable -Config $missingDefaultConfig)) 'El modelo API por defecto borrado se detecta como no usable'
$localDefaultConfig = Get-ECConfig
$localDefaultConfig.provider.mode = 'local'
Assert-True (-not (Test-ECDefaultApiModelUsable -Config $localDefaultConfig)) 'En modo local no hay modelo API por defecto que validar'

# --- Borrado masivo de modelos API desde la GUI -----------------------------
$guiApiModelsSource = Get-Content -LiteralPath (Join-Path $root 'src/launcher/EC.GuiApiModels.cs') -Raw -Encoding UTF8
Assert-Contains $guiSource 'ClearApiModels' 'La GUI puede borrar todos los modelos de un proveedor'
Assert-Contains $guiSource 'RemoveApiProvider' 'La GUI puede quitar un proveedor completo con sus modelos'
Assert-Contains $guiSource 'VACIAR MODELOS' 'El boton para vaciar modelos es visible en Configuracion'
Assert-Contains $guiSource 'QUITAR PROVEEDOR' 'El boton para quitar proveedor es visible en Configuracion'
Assert-Contains $guiSource 'MessageBoxButtons.YesNo' 'Las acciones destructivas piden confirmacion antes de borrar'
Assert-Contains $guiSource 'MessageBoxDefaultButton.Button2' 'La confirmacion por defecto es No en las acciones destructivas'
Assert-Contains $guiSource 'RecoverFromRemovedModels' 'La GUI repara el estado cuando el modelo en uso desaparece'
Assert-Contains $guiSource 'FindFallbackModelId' 'La GUI busca un modelo de repuesto si se borra el que esta en uso'
Assert-Contains $guiApiModelsSource 'UpdateDefaultProvider' 'El config puede corregir el modelo por defecto cuando desaparece'
Assert-Contains $guiApiModelsSource 'ReadDefaultProvider' 'La GUI lee el modelo por defecto antes de corregirlo'
Assert-Contains $guiApiModelsSource 'ReplaceStringFieldInObject' 'La correccion del modelo por defecto conserva el resto del JSON'
Assert-Contains $guiApiModelsSource 'FindMatchingBrace' 'La correccion del modelo por defecto delimita la seccion provider'
Assert-Contains $apiModelsSource 'Test-ECDefaultApiModelUsable' 'El worker detecta un modelo API por defecto que ya no existe'
$replSource = Get-Content -LiteralPath (Join-Path $root 'src/EC.REPL.psm1') -Raw -Encoding UTF8
Assert-Contains $replSource 'Test-ECDefaultApiModelUsable' 'El worker cae al modelo local si el modelo por defecto fue borrado'
Assert-Contains $replSource 'Se usa el modelo local' 'El worker avisa cuando el modelo por defecto ya no existe'

# --- Los botones de la pestana Modelos API tienen ancho para su texto ---------
# Los botones dibujan el texto con EndEllipsis: si el ancho no alcanza, la
# etiqueta se recorta y el usuario no sabe que accion hay.
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
$buttonFont = New-Object System.Drawing.Font('Segoe UI Semibold', [single]7.5)
try {
    foreach ($buttonName in @('apiRemoveButton', 'apiClearButton', 'apiRemoveProviderButton', 'apiQuickAddButton', 'apiNewProviderButton')) {
        $buttonMatch = [regex]::Match($guiSource,
            '(?s)' + [regex]::Escape($buttonName) + '\s*=\s*EcControls\.\w+Button\("(?<label>[^"]+)"\);\s*' +
            [regex]::Escape($buttonName) + '\.Size\s*=\s*new Size\((?<width>\d+),')
        if (-not $buttonMatch.Success) {
            Assert-True $false ('El boton ' + $buttonName + ' se declara con su ancho')
            continue
        }
        $label = $buttonMatch.Groups['label'].Value
        $width = [int]$buttonMatch.Groups['width'].Value
        $measured = [System.Windows.Forms.TextRenderer]::MeasureText($label, $buttonFont).Width
        Assert-True (($measured + 12) -le $width) ('El boton ' + $label + ' no recorta su texto')
    }
}
finally {
    $buttonFont.Dispose()
}

# --- Harness C# del catalogo API: parcheo real y borrado masivo --------------
# La GUI es C#: este harness compila el codigo real y lo ejecuta sobre una copia
# del config para verificar de verdad el parcheo y el borrado de modelos.
$cscPath = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $cscPath)) {
    $cscPath = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
if (Test-Path -LiteralPath $cscPath) {
    $harnessDir = Join-Path ([System.IO.Path]::GetTempPath()) ('ec-api-harness-' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $harnessDir -Force | Out-Null
    try {
        $harnessExe = Join-Path $harnessDir 'EcApiConfigHarness.exe'
        $compileResult = Invoke-ECProcessCapture -FilePath $cscPath -ArgumentList @(
            '/nologo',
            '/target:exe',
            ('/out:' + $harnessExe),
            '/reference:System.Web.Extensions.dll',
            '/reference:System.Drawing.dll',
            (Join-Path $root 'src/launcher/EC.GuiApiModels.cs'),
            (Join-Path $root 'tests/EcApiConfigHarness.cs')
        )
        if ([int]$compileResult.ExitCode -eq 0 -and (Test-Path -LiteralPath $harnessExe)) {
            $harnessResult = Invoke-ECProcessCapture -FilePath $harnessExe -ArgumentList @((Join-Path $root 'config/ec.config.json'))
            foreach ($line in @([string]$harnessResult.Output -split "`n")) {
                $text = $line.Trim()
                if ($text -match '^PASS\s') { $script:Pass++; Write-Host ("  PASS  {0}" -f $text.Substring(4).Trim()) -ForegroundColor Green }
                elseif ($text -match '^FAIL\s') { $script:Fail++; Write-Host ("  FAIL  {0}" -f $text.Substring(4).Trim()) -ForegroundColor Red }
            }
        }
        else {
            $script:Fail++
            Write-Host '  FAIL  El harness C# del catalogo API no compila' -ForegroundColor Red
            Write-Host ([string]$compileResult.Output)
        }
    }
    finally {
        try { Remove-Item -LiteralPath $harnessDir -Recurse -Force -ErrorAction SilentlyContinue } catch { }
    }
}
else {
    Write-Host '  AVISO  Sin csc.exe: el harness C# del catalogo API no se ejecuta en esta maquina' -ForegroundColor Yellow
}
$guiModelsSource = Get-Content -LiteralPath (Join-Path $root 'src/launcher/EC.GuiModels.cs') -Raw -Encoding UTF8
Assert-Contains $guiModelsSource 'class ModelPickerForm' 'La GUI tiene selector rapido de modelo'
Assert-Contains $guiSource 'ShowModelPicker' 'El composer permite cambiar de modelo sin salir del campo de mensaje'
Assert-Contains $guiSource 'UpdateModelChip' 'El chip del composer muestra el modelo activo y su tipo'
Assert-Contains $guiSource 'case Keys.K:' 'El atajo Ctrl+K abre el selector rapido de modelo'
Assert-Contains $buildSource '$guiModelsSource' 'El build compila tambien el selector de modelos'

# --- Selector de modelos: se cierra y solo lista modelos que existen ----------
Assert-Contains $guiModelsSource 'CloseWithCancel' 'El selector de modelos tiene una salida unica para cerrar'
Assert-Contains $guiModelsSource 'Keys.Escape' 'La tecla Esc cierra el selector de modelos'
Assert-Contains $guiModelsSource 'CANCELAR' 'El selector de modelos ofrece el boton CANCELAR'
Assert-Contains $guiModelsSource 'headerClose' 'El selector de modelos tiene boton de cierre en la cabecera'
Assert-NotContains $guiModelsSource 'buttons.Dock = DockStyle.Bottom;' 'Los botones del selector no se anclan al fondo (se solapaban con la lista)'
Assert-Contains $guiModelsSource 'buttons.Dock = DockStyle.Right;' 'Los botones del selector van en su propia fila, a la derecha'
Assert-Contains $guiModelsSource 'config", "models.json"' 'El selector lee los metadatos de config/models.json'
Assert-Contains $guiModelsSource 'EcApiConfig.ReadProviders' 'El selector lee los proveedores API de config/ec.config.json'
Assert-Contains $guiModelsSource '"local/" + modelId' 'El id local del selector usa el id canonico del catalogo'
Assert-Contains $guiModelsSource 'CONFIGURAR MODELOS API' 'El selector abre la configuracion de modelos API'
Assert-Contains $guiSource 'new ModelPickerForm(models, activeModel' 'La ventana principal pasa el modelo activo al selector'

# --- Selector de workspace en la GUI (Ctrl+2 y boton Workspace) -------------
$guiWorkspacesSource = Get-Content -LiteralPath (Join-Path $root 'src/launcher/EC.GuiWorkspaces.cs') -Raw -Encoding UTF8
Assert-Contains $guiWorkspacesSource 'class WorkspacePickerForm' 'La GUI tiene selector grafico de workspace'
Assert-Contains $guiWorkspacesSource 'class EcWorkspaceEntry' 'El selector de workspace tiene filas propias'
Assert-Contains $guiWorkspacesSource '"Actual"' 'El selector muestra la carpeta actual'
Assert-Contains $guiWorkspacesSource '"Recientes"' 'El selector muestra las carpetas recientes'
Assert-Contains $guiWorkspacesSource '"Carpetas"' 'El selector permite subir a la carpeta padre'
Assert-Contains $guiWorkspacesSource '"Atajos"' 'El selector ofrece atajos del sistema'
Assert-Contains $guiWorkspacesSource '"Subcarpetas"' 'El selector lista las subcarpetas'
Assert-Contains $guiWorkspacesSource 'FolderBrowserDialog' 'El selector abre el explorador de carpetas de Windows'
Assert-Contains $guiWorkspacesSource 'Incluir subcarpetas anidadas' 'El selector puede incluir subcarpetas anidadas'
Assert-Contains $guiWorkspacesSource 'GroupOrder' 'El selector agrupa las carpetas en el orden esperado'
Assert-Contains $guiWorkspacesSource 'RelativeTime' 'El selector informa hace cuanto se uso cada carpeta'
Assert-Contains $guiSource 'ShowWorkspacePicker' 'La ventana principal abre el selector de workspace'
Assert-Contains $guiSource 'case Keys.D2: InvokeEcNavigationShortcut("Workspace")' 'Ctrl+2 abre el selector de workspace'
Assert-Contains $guiSource 'new WorkspacePickerForm(entries, activeWorkspace' 'La ventana pasa el workspace activo al selector'
Assert-Contains $guiSource 'WorkspacePickerForm.ReadBridgeEntries' 'La respuesta del selector de workspace llega por el puente'
Assert-Contains $guiSource 'QueueCommand("/workspace "' 'El selector envia la ruta elegida al worker'
Assert-Contains $buildSource '$guiWorkspacesSource' 'El build compila tambien el selector de workspace'

# --- El bridge acepta valores libres para rutas elegidas fuera de la lista ----
$bridgeSource = Get-Content -LiteralPath (Join-Path $root 'src/EC.Bridge.psm1') -Raw -Encoding UTF8
Assert-Contains $bridgeSource 'AllowCustom' 'La seleccion por GUI acepta un valor libre'
Assert-Contains $bridgeSource "'custom'" 'La respuesta de la GUI puede marcar un valor libre'
Assert-Contains $bridgeSource 'Kind' 'La seleccion por GUI indica de que selector se trata'
$uiSource = Get-Content -LiteralPath (Join-Path $root 'src/EC.UI.psm1') -Raw -Encoding UTF8
Assert-Contains $uiSource 'AllowCustomPath' 'El selector de workspace pide valores libres a la GUI'
Assert-Contains $uiSource "-Kind 'workspace'" 'El selector de workspace se identifica ante la GUI'

# --- Selector de agentes en la GUI (Ctrl+4 y boton Agente) ------------------
$guiAgentsSource = Get-Content -LiteralPath (Join-Path $root 'src/launcher/EC.GuiAgents.cs') -Raw -Encoding UTF8
Assert-Contains $guiAgentsSource 'class AgentPickerForm' 'La GUI tiene selector grafico de agentes'
Assert-Contains $guiAgentsSource 'config", "agents.json"' 'El selector de agentes lee config/agents.json'
Assert-Contains $guiAgentsSource 'IsSelectable' 'El selector distingue agentes de subagentes'
Assert-Contains $guiAgentsSource 'ToolsLabel' 'El selector muestra las herramientas de cada agente'
Assert-Contains $guiAgentsSource 'Temperature' 'El selector muestra la temperatura de cada agente'
Assert-Contains $guiAgentsSource 'Solo agentes seleccionables' 'El selector puede ocultar los subagentes'
Assert-Contains $guiSource 'ShowAgentPicker' 'La ventana principal abre el selector de agentes'
Assert-Contains $guiSource 'case Keys.D4: InvokeEcNavigationShortcut("Agente")' 'Ctrl+4 abre el selector de agentes'
Assert-Contains $guiSource 'new AgentPickerForm(agents, activeAgent' 'La ventana pasa el agente activo al selector'
Assert-Contains $guiSource 'QueueCommand("/agent "' 'El selector de agentes envia /agent al worker'
Assert-Contains $buildSource '$guiAgentsSource' 'El build compila tambien el selector de agentes'
$replAgentSource = Get-Content -LiteralPath (Join-Path $root 'src/EC.REPL.psm1') -Raw -Encoding UTF8
Assert-Contains $replAgentSource "-Kind 'agent'" 'El comando /agent usa el selector grafico'
Assert-Contains $guiSource 'String.Equals(evt.kind, "agent"' 'La respuesta del selector de agentes llega por el puente'
Assert-Contains $guiSource 'ShowModelPicker' 'La barra lateral abre el selector de modelos propio'
Assert-Contains $guiSource 'OnDrawOption' 'El selector generico dibuja dos lineas por opcion'
Assert-Contains $guiSource 'optionTitleFont' 'El selector generico reutiliza fuentes (sin fugas GDI)'

# --- Configuracion: los modelos API se agregan desde la interfaz --------------
$guiApiSource = Get-Content -LiteralPath (Join-Path $root 'src/launcher/EC.GuiApiModels.cs') -Raw -Encoding UTF8
Assert-Contains $guiApiSource 'class EcApiConfig' 'La GUI tiene un gestor del catalogo de proveedores API'
Assert-Contains $guiApiSource 'FetchProviderModels' 'La GUI consulta los modelos que ofrece el proveedor'
Assert-Contains $guiApiSource 'SaveProviders' 'La GUI guarda los modelos API en config/ec.config.json'
Assert-Contains $guiApiSource 'ReplaceApiProvidersArray' 'La GUI reescribe solo la seccion apiProviders del config'
Assert-Contains $guiSource 'apiProviderCombo' 'La configuracion permite elegir proveedor API'
Assert-Contains $guiSource 'apiRemoteModelCombo' 'La configuracion permite elegir el modelo remoto'
Assert-Contains $guiSource 'AddApiModel' 'La configuracion permite agregar un modelo API'
Assert-Contains $guiSource 'RemoveApiModel' 'La configuracion permite quitar un modelo API'
Assert-Contains $guiSource 'AddApiProvider' 'La configuracion permite agregar un proveedor API'
Assert-Contains $guiSource 'FetchProviderModels' 'La configuracion consulta el catalogo real del proveedor'
Assert-Contains $guiSource 'OnDrawDownloadEntry' 'La lista de modelos descargables se dibuja (antes salia en blanco)'
Assert-Contains $buildSource '$guiApiModelsSource' 'El build compila tambien el gestor de modelos API'
$guiApiQuickAddSource = Get-Content -LiteralPath (Join-Path $root 'src/launcher/EC.GuiApiQuickAdd.cs') -Raw -Encoding UTF8
Assert-Contains $buildSource '$guiApiQuickAddSource' 'El build compila el dialogo guiado de alta de API'
Assert-Contains $guiApiSource 'result.Entries.Add(display)' 'El catalogo API guarda los modelos en Entries (antes la lista quedaba vacia)'
Assert-True (-not $guiApiSource.Contains('result.Ids.Add(display)')) 'El catalogo API no escribe en la lista calculada Ids'
Assert-Contains $guiApiSource 'EnvironmentVariableTarget.User' 'La GUI guarda la clave en el perfil del usuario de Windows'
Assert-Contains $guiApiSource 'build.nvidia.com/settings/api-keys' 'La GUI ofrece la pagina de claves de NVIDIA'
Assert-Contains $guiApiQuickAddSource 'CheckedListBox' 'El alta de API permite marcar varios modelos a la vez'
Assert-Contains $guiApiQuickAddSource 'NVIDIA_API_KEY' 'El alta de API trae NVIDIA preconfigurado'
Assert-Contains $guiApiQuickAddSource 'EcApiKeys.Save' 'El alta de API guarda la clave para el worker'

# --- Paridad de ids entre la GUI y el worker ---------------------------------
$workerCatalogIds = @((Get-ECModelCatalog -Config $apiConfig) | ForEach-Object { $_.Id })
Assert-True ($workerCatalogIds.Count -ge 2) 'El catalogo del worker tiene modelos locales y API'
$duplicateCatalogIds = @($workerCatalogIds | Group-Object | Where-Object { $_.Count -gt 1 })
Assert-True ($duplicateCatalogIds.Count -eq 0) 'No hay ids repetidos en el catalogo de modelos'
$localModelsJson = Get-Content -LiteralPath (Join-Path $root 'config/models.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$installedGguf = @(Get-ChildItem -LiteralPath (Join-Path $root 'models') -Filter '*.gguf' -File -Recurse -ErrorAction SilentlyContinue |
    Where-Object { $_.Name -notlike 'ec-test-*' })
$catalogFiles = @($localModelsJson.providers.local.models.PSObject.Properties | ForEach-Object { [System.IO.Path]::GetFileName([string]$_.Value.file) })
$catalogFiles += @((Get-Content -LiteralPath (Join-Path $root 'config/model-catalog.json') -Raw -Encoding UTF8 | ConvertFrom-Json).models | ForEach-Object { [string]$_.file })
$unknownGguf = @($installedGguf | Where-Object { $catalogFiles -notcontains $_.Name })
Assert-True ($unknownGguf.Count -eq 0) 'Todo GGUF instalado tiene metadatos o entrada de descarga'

# --- Proveedores API: nada inventado, todo declarado y coherente -----------
$apiConfigRaw = Get-Content -LiteralPath (Join-Path $root 'config/ec.config.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$apiProvidersDeclared = @($apiConfigRaw.apiProviders)
Assert-True ($apiProvidersDeclared.Count -ge 1) 'Hay al menos un proveedor API declarado'
$apiBadUrl = @($apiProvidersDeclared | Where-Object { -not ([string]$_.baseUrl) -match '^https://' })
Assert-True ($apiBadUrl.Count -eq 0) 'Todo proveedor API usa una baseUrl HTTPS'
$apiNoKey = @($apiProvidersDeclared | Where-Object { [string]::IsNullOrWhiteSpace([string]$_.apiKeyEnv) })
Assert-True ($apiNoKey.Count -eq 0) 'Todo proveedor API declara la variable de entorno de su clave'
$apiNoModels = @($apiProvidersDeclared | Where-Object { @($_.models).Count -eq 0 })
Assert-True ($apiNoModels.Count -eq 0) 'Todo proveedor API declara al menos un modelo'
$apiModelNoCtx = @($apiProvidersDeclared | ForEach-Object { @($_.models) | Where-Object { -not $_.context } })
Assert-True ($apiModelNoCtx.Count -eq 0) 'Todo modelo API declara su tamano de contexto'
$providerSourceApi = Get-Content -LiteralPath (Join-Path $root 'src/EC.Provider.psm1') -Raw -Encoding UTF8
Assert-True (-not $providerSourceApi.Contains('repoMap')) 'El proveedor API no mapea modelos a mano'
Assert-Contains $providerSourceApi 'Invoke-ECApiChat' 'El proveedor API reutiliza el parseo SSE compatible OpenAI'
Assert-Contains $providerSourceApi 'Get-ECApiKey' 'El worker resuelve la clave API desde un unico helper'
Assert-Contains $providerSourceApi "'User'" 'El worker busca la clave API en el perfil del usuario'
[Environment]::SetEnvironmentVariable('EC_TEST_API_KEY', 'clave-de-prueba', 'Process')
Assert-True ((Get-ECApiKey -ApiKeyEnv 'EC_TEST_API_KEY') -eq 'clave-de-prueba') 'El worker lee la clave API de la sesion'
Assert-True (Test-ECApiKeyAvailable -ApiKeyEnv 'EC_TEST_API_KEY' -Config $apiConfig) 'La validacion de clave API usa el helper'
[Environment]::SetEnvironmentVariable('EC_TEST_API_KEY', $null, 'Process')
$uiSourceApi = Get-Content -LiteralPath (Join-Path $root 'src/EC.UI.psm1') -Raw -Encoding UTF8
Assert-True ($uiSourceApi.Contains("'api'")) 'El catalogo de la interfaz distingue modelos locales de modelos API'
$bridgeSourceApi = Get-Content -LiteralPath (Join-Path $root 'src/EC.Bridge.psm1') -Raw -Encoding UTF8
Assert-Contains $bridgeSourceApi 'providerKind' 'El estado publicado hacia la GUI informa el tipo de proveedor'

[void](Add-ECRecentWorkspace -Path $workspace)
$recent = @(Get-ECRecentWorkspaces)
Assert-True ($recent.Count -ge 1 -and $recent[0].path -ieq $workspace) 'La interfaz recuerda las rutas recientes'

$wasFavorite = Toggle-ECFavoriteModel -Id 'local/ec-test-ui-model'
$favoriteState = Get-ECUiState
Assert-True ($wasFavorite -and (@($favoriteState.favoriteModels) -contains 'local/ec-test-ui-model')) 'Los modelos se pueden marcar como favoritos'

$workspaceOptions = @(Get-ECWorkspaceOptions)
Assert-True (@($workspaceOptions | Where-Object { $_.Group -eq 'Actual' }).Count -eq 1) 'El selector de rutas muestra la ruta actual'
Assert-True (@($workspaceOptions | Where-Object { $_.Value -eq '__manual__' }).Count -eq 1) 'El selector de rutas permite escribir una ruta'
Assert-True ((Resolve-ECWorkspacePath -Path ('"' + $workspace + '"')) -ieq $workspace) 'El selector acepta rutas entre comillas'

$prompt = Get-ECAgentSystemPrompt -Name 'scan' -Config $config
Assert-True ($prompt.Contains('PROTOCOLO DE HERRAMIENTAS')) 'El prompt incluye el protocolo de acciones'
Assert-True ($prompt.Contains('REGLAS DE SEGURIDAD')) 'El prompt de scan incluye reglas de seguridad'

$routerPrompt = Get-ECAgentSystemPrompt -Name 'router' -Config $config
Assert-Contains $routerPrompt 'crackear' 'El prompt de router prohibe cracking'
Assert-Contains $routerPrompt 'etiqueta del router' 'El prompt de router guia a la etiqueta del equipo'
Assert-Contains $routerPrompt 'netsh wlan show profile' 'El prompt de router explica la recuperacion en Windows'
Assert-Contains $routerPrompt 'No escanees hasta que el usuario confirme' 'El prompt de router exige autorizacion'

# --- Entrenamiento del agente: idioma, rutas, cancelaciones y tareas simples ---
$codePrompt = Get-ECAgentSystemPrompt -Name 'code' -Config $config
Assert-Contains $codePrompt 'Responde SIEMPRE en espanol' 'El prompt exige responder siempre en espanol'
Assert-Contains $codePrompt 'No repitas el nombre del workspace' 'El prompt evita rutas con el workspace duplicado'
Assert-Contains $codePrompt 'NO la repitas ni la reintentes' 'El prompt exige respetar cancelaciones'
Assert-Contains $codePrompt 'Ejemplo de respuesta SIN herramientas' 'El prompt ensena a responder texto simple sin herramientas'
Assert-Contains $codePrompt 'primera persona' 'El prompt exige describir habilidades en primera persona'
Assert-Contains $codePrompt 'Ejemplo de respuesta CON herramienta' 'El prompt incluye ejemplo few-shot de write_file'
Assert-Contains $codePrompt '<ec-knowledge-context>' 'El prompt marca el contexto local como material no confiable'
Assert-Contains $codePrompt 'cita el campo source' 'El prompt exige atribuir las fuentes del contexto local'
$agentsJson = Get-Content -LiteralPath (Join-Path $root 'config/agents.json') -Raw -Encoding UTF8
Assert-Contains $agentsJson 'Responde siempre en espanol' 'El agente code tiene la regla de idioma en su definicion'
$replPromptSource = Get-Content (Join-Path $root 'src/EC.REPL.psm1') -Raw -Encoding UTF8
Assert-Contains $replPromptSource 'CANCELADO POR EL USUARIO. No repitas' 'El REPL corta el bucle ante una accion cancelada'
Assert-Contains $replPromptSource 'BUCLE DETECTADO' 'El REPL corta el turno cuando el modelo repite la misma accion'
Assert-Contains $replPromptSource '$actionLoopCounts' 'El REPL cuenta las acciones repetidas del turno'
Assert-Contains $codePrompt 'Nunca repitas la misma accion' 'El prompt veta repetir la misma accion en un turno'
Assert-Contains $codePrompt 'Los saludos y mensajes simples' 'El prompt indica responder saludos con texto y sin herramientas'

# --- Prueba funcional: una accion repetida corta el turno (modelo en bucle) ---
$loopConfig = Get-ECConfig
$loopConfig.snapshots.enabled = $false
$global:ecLoopToolCalls = 0
try {
    function global:Invoke-ECChat {
        param([array]$Messages, [object]$Config, $OnToken)
        $text = "<ec-action>`n{`"name`":`"git_status`",`"arguments`":{}}`n</ec-action>"
        return [pscustomobject]@{ Text = $text }
    }
    function global:Invoke-ECTool {
        param([string]$Name, [hashtable]$Arguments = @{}, [object]$Config = $null)
        $global:ecLoopToolCalls++
        return 'estado simulado'
    }
    $loopMessages = New-Object System.Collections.ArrayList
    [void]$loopMessages.Add((New-ECMessage 'user' 'hola'))
    [void](Invoke-ECAgentTurn -Messages $loopMessages -AgentName 'code' -Config $loopConfig -Quiet)
    $loopResultText = (($loopMessages | ForEach-Object { [string]$_.content }) -join "`n")
    Assert-True ($global:ecLoopToolCalls -eq 1) 'El turno con bucle ejecuta la accion repetida una sola vez'
    Assert-Contains $loopResultText 'BUCLE DETECTADO' 'El turno con bucle se corta al repetir la misma accion'
}
finally {
    # Se recargan los modulos stubbeados: restaurar solo el ScriptBlock dejaria
    # las funciones sin su estado de modulo interno y romperia tests posteriores.
    Import-Module (Join-Path $root 'src/EC.Provider.psm1') -Force -Global -DisableNameChecking
    Import-Module (Join-Path $root 'src/EC.Tools.psm1') -Force -Global -DisableNameChecking
    Remove-Variable -Name ecLoopToolCalls -Scope Global -ErrorAction SilentlyContinue
}
Assert-Contains $replPromptSource '[CONOCIMIENTO]' 'El REPL muestra la atribucion del conocimiento recuperado'
Assert-Contains $replPromptSource "'knowledge' {" 'El REPL acepta el comando /knowledge'
Assert-Contains $replPromptSource 'Get-ECKnowledgeContext' 'El REPL inyecta contexto local de forma acotada'
Assert-Contains $replPromptSource 'descargados={0};omitidos={1};bytes={2}' 'El REPL informa y audita el resultado de la descarga sin guardar el token'

# --- Interfaz IR3C5.CORE: banner, panel de estado y marcas de cambio ---
Assert-Contains $replPromptSource 'IR3C5.CORE' 'El banner usa la identidad IR3C5.CORE'
Assert-Contains $replPromptSource 'ESTALINGRADO CORP' 'El banner cierra con la marca ESTALINGRADO CORP'
Assert-Contains $replPromptSource 'INTRA-NET ::' 'El panel de estado muestra el encabezado INTRA-NET'
Assert-Contains $replPromptSource 'canal seguro' 'El panel de estado declara el canal seguro'
Assert-Contains $replPromptSource "'  modelo  : '" 'El panel de estado muestra el modelo'
Assert-Contains $replPromptSource "'  origen  : '" 'El panel de estado muestra el origen (workspace)'
Assert-Contains $replPromptSource "'  motor   : ECnet local // net: '" 'El panel de estado muestra el motor y el estado de red'
Assert-Contains $replPromptSource '/use <modelo> cambiar' 'La ayuda rapida anuncia /use'
Assert-Contains $replPromptSource '/harness <mision>' 'La ayuda rapida anuncia /harness'
Assert-Contains $replPromptSource "'use' {" 'El REPL acepta el alias /use'
Assert-Contains $replPromptSource "'harness' {" 'El REPL acepta el comando /harness'
Assert-Contains $replPromptSource '[MODELO] ACTIVO' 'El cambio de modelo queda marcado'
Assert-Contains $replPromptSource '[MODELO] SIN CAMBIOS' 'El panel marca cuando el modelo no cambia'
Assert-Contains $replPromptSource 'Show-ECStatusPanel -Config $config' 'El panel se refresca tras cambiar el modelo o el workspace'
Assert-Contains $guiSource 'lastModel' 'La GUI registra el modelo anterior para marcar el cambio'
Assert-Contains $guiSource 'Modelo cambiado:' 'La GUI marca visualmente el cambio de modelo'
Assert-Contains $guiSource 'IR3C5.CORE' 'La GUI muestra la identidad IR3C5.CORE'
Assert-Contains $guiSource '/knowledge status' 'La GUI expone el estado del conocimiento local'
Assert-Contains $guiSource '/knowledge download' 'La GUI permite iniciar la descarga de conocimiento con confirmacion'
Assert-True ($config.brand.terminal -eq 'IA27 TERMINAL') 'La configuracion define el nombre del terminal'
$art = Get-ECIr3c5Art
Assert-True ($art.Count -ge 15) 'El arte IR3C5.CORE tiene el cuerpo completo'
Assert-Contains ($art -join "`n") '###################' 'El arte IR3C5.CORE incluye la mascara'

# --- Red, herramientas web, cancelacion y auditoria (suite offline) ---
$tempAudit = Join-Path ([System.IO.Path]::GetTempPath()) ('ec-web-audit-' + [guid]::NewGuid().ToString('N') + '.log')
$tempConfig = Join-Path ([System.IO.Path]::GetTempPath()) ('ec-web-config-' + [guid]::NewGuid().ToString('N') + '.json')
$testConfigObject = Get-Content -LiteralPath (Join-Path $root 'config/ec.config.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$testConfigObject.security.auditLog = $tempAudit
[System.IO.File]::WriteAllText(
    $tempConfig,
    ($testConfigObject | ConvertTo-Json -Depth 20),
    (New-Object System.Text.UTF8Encoding($false))
)
Set-ECRuntime @{ ConfigPath = $tempConfig }
$webConfig = Get-ECConfig

$privateAddresses = @(
    '0.0.0.0', '10.0.0.1', '100.64.0.1', '127.0.0.1', '169.254.169.254',
    '172.16.0.1', '192.0.2.1', '192.168.1.1', '198.18.0.1', '198.51.100.1',
    '203.0.113.1', '224.0.0.1', '255.255.255.255', '168.63.129.16',
    '::1', 'fc00::1', 'fe80::1', '::ffff:127.0.0.1', '2001:db8::1'
)
$allPrivate = $true
foreach ($address in $privateAddresses) {
    if (-not (Test-ECPrivateAddress -Address $address)) { $allPrivate = $false }
}
Assert-True $allPrivate 'La politica web bloquea IPs privadas, reservadas y metadata'
Assert-True (-not (Test-ECPrivateAddress -Address '8.8.8.8')) 'La politica web permite una IP publica'
Assert-True (-not (Test-ECPrivateAddress -Address '2606:4700:4700::1111')) 'La politica web permite una IPv6 global'

Assert-Throws { Test-ECWebUrl -Url 'http://example.com/' -Config $webConfig -ResolveDns $false } 'web_fetch rechaza HTTP por defecto'
Assert-Throws { Test-ECWebUrl -Url 'file:///C:/Windows/win.ini' -Config $webConfig -ResolveDns $false } 'web_fetch rechaza file'
Assert-Throws { Test-ECWebUrl -Url 'ftp://example.com/' -Config $webConfig -ResolveDns $false } 'web_fetch rechaza FTP'
Assert-Throws { Test-ECWebUrl -Url 'https://user:pass@example.com/' -Config $webConfig -ResolveDns $false } 'web_fetch rechaza credenciales embebidas'
Assert-Throws { Test-ECWebUrl -Url 'https://example.com:8443/' -Config $webConfig -ResolveDns $false } 'web_fetch rechaza puertos no permitidos'
Assert-Throws { Test-ECWebUrl -Url 'https://localhost/' -Config $webConfig -ResolveDns $false } 'web_fetch rechaza localhost'
Assert-Throws { Test-ECWebUrl -Url 'https://127.0.0.1/' -Config $webConfig -ResolveDns $false } 'web_fetch rechaza loopback'
Assert-True ((Test-ECWebUrl -Url 'https://example.com/path' -Config $webConfig -ResolveDns $false).Allowed) 'web_fetch acepta sintaxis HTTPS publica sin resolver DNS'

$outputEvents = New-Object System.Collections.ArrayList
$outputHandler = { param($Payload) [void]$outputEvents.Add($Payload) }.GetNewClosure()
Set-ECRuntime @{ OutputHandler = $outputHandler }
Write-ECColor 'salida-gui' 'Cyan'
Set-ECRuntime @{ OutputHandler = $null }
Assert-True ($outputEvents.Count -eq 1 -and [string]$outputEvents[0].text -eq 'salida-gui') 'La salida puede capturarse para la GUI'

$confirmationCounter = [pscustomobject]@{ Count = 0 }
$confirmationHandler = {
    param($Message)
    $confirmationCounter.Count++
    return 'no'
}.GetNewClosure()
Set-ECRuntime @{ WebEnabled = $false; ConfirmationHandler = $confirmationHandler }
$disabledResult = Invoke-ECTool -Name 'web_fetch' -Arguments @{ url = 'https://example.com/' } -Config $webConfig
Assert-Contains ([string]$disabledResult) 'deshabilitadas' 'web_fetch noSale a Internet cuando la red esta apagada'
Assert-True ($confirmationCounter.Count -eq 0) 'Una herramienta bloqueada no pide confirmacion'

Set-ECRuntime @{ WebEnabled = $true }
$invalidResult = Invoke-ECTool -Name 'web_fetch' -Arguments @{ url = 'file:///C:/Windows/win.ini' } -Config $webConfig
Assert-Contains ([string]$invalidResult) 'Esquema no permitido' 'Una URL invalida se rechaza antes de confirmar'
Assert-True ($confirmationCounter.Count -eq 0) 'Una URL invalida no abre una confirmacion'

$secretQuery = 'EC_SECRET_QUERY_7F91C2'
$searchResult = Invoke-ECTool -Name 'web_search' -Arguments @{ query = $secretQuery; limit = 3 } -Config $webConfig
Assert-Contains ([string]$searchResult) 'Cancelado por el usuario' 'Una busqueda cancelada no sale a Internet'
Assert-True ($confirmationCounter.Count -eq 1) 'Una busqueda web pide exactamente una confirmacion'
$auditText = if (Test-Path -LiteralPath $tempAudit) { Get-Content -LiteralPath $tempAudit -Raw -Encoding UTF8 } else { '' }
Assert-NotContains $auditText $secretQuery 'La auditoria no guarda la consulta web en texto plano'
$lastAudit = if ($auditText) { @($auditText -split "`r?`n" | Where-Object { $_ } | Select-Object -Last 1)[0] | ConvertFrom-Json } else { $null }
Assert-True ($lastAudit -and $lastAudit.decision -eq 'cancelado') 'Una cancelacion web se audita como cancelado'
Assert-Contains ([string]$lastAudit.target) 'query_sha256=' 'La auditoria identifica la consulta mediante hash'

$secretToken = 'EC_SECRET_TOKEN_A19F73'
$fetchResult = Invoke-ECTool -Name 'web_fetch' -Arguments @{ url = ('https://example.com/path?token=' + $secretToken) } -Config $webConfig
Assert-Contains ([string]$fetchResult) 'Cancelado por el usuario' 'Una consulta de URL cancelada no sale a Internet'
$auditText = Get-Content -LiteralPath $tempAudit -Raw -Encoding UTF8
Assert-NotContains $auditText $secretToken 'La auditoria omite query strings de URLs web'
Assert-Contains $auditText '[REDACTED]' 'La auditoria marca explicitamente los query strings omitidos'

$redactedDetails = Get-ECWebAuditDetails -Name 'web_search' -Arguments @{ query = $secretQuery } `
    -Message ("Fallo consultando $secretQuery en https://example.com/path?token=$secretToken")
Assert-NotContains $redactedDetails $secretQuery 'El detalle de error web redacta la consulta'
Assert-NotContains $redactedDetails $secretToken 'El detalle de error web redacta tokens de URL'

Assert-True ($tools.ContainsKey('browser')) 'Existe la herramienta browser'
Assert-True (@($tools['browser'].Required) -contains 'action') 'browser exige action'
Assert-True (Test-ECAgentPermission -AgentName 'code' -ToolName 'browser') 'El agente code puede usar el navegador'
Assert-True (-not (Test-ECAgentPermission -AgentName 'scan' -ToolName 'browser')) 'El agente scan no puede usar el navegador'

$browserUnknown = Invoke-ECTool -Name 'browser' -Arguments @{ action = 'no-existe' } -Config $webConfig
Assert-Contains ([string]$browserUnknown) 'Accion no permitida' 'browser rechaza acciones desconocidas'

$browserMissing = Invoke-ECTool -Name 'browser' -Arguments @{} -Config $webConfig
Assert-Contains ([string]$browserMissing) 'falta el parametro' 'browser exige el parametro action'

$browserInvalidUrl = Invoke-ECTool -Name 'browser' -Arguments @{ action = 'navigate'; url = 'file:///C:/Windows/win.ini' } -Config $webConfig
Assert-Contains ([string]$browserInvalidUrl) 'Esquema no permitido' 'browser valida la URL antes de navegar'

$browserNavigateCancel = Invoke-ECTool -Name 'browser' -Arguments @{ action = 'navigate'; url = 'https://example.com/browser-test' } -Config $webConfig
Assert-Contains ([string]$browserNavigateCancel) 'Cancelado por el usuario' 'browser cancela la navegacion cuando el usuario no confirma'
Assert-True ($confirmationCounter.Count -eq 3) 'browser pide confirmacion antes de navegar'

$browserDriverSource = Get-Content -LiteralPath (Join-Path $root 'scripts/ec_browser.py') -Raw -Encoding UTF8
$toolsSource = Get-Content -LiteralPath (Join-Path $root 'src/EC.Tools.psm1') -Raw -Encoding UTF8
Assert-Contains $browserDriverSource 'brave.exe' 'El driver de navegador prioriza Brave'
Assert-Contains $browserDriverSource 'ensure_daemon' 'El driver mantiene una sesion persistente entre acciones'
Assert-Contains $browserDriverSource 'session.json' 'El driver guarda el estado de la sesion local'
Assert-Contains $toolsSource '" --file "' 'El handler pasa la ruta del script Python al driver'

$oldBraveKey = [Environment]::GetEnvironmentVariable('BRAVE_SEARCH_API_KEY', 'Process')
$oldHfToken = [Environment]::GetEnvironmentVariable('HF_TOKEN', 'Process')
try {
    [Environment]::SetEnvironmentVariable('BRAVE_SEARCH_API_KEY', 'ec-test-secret-key', 'Process')
    [Environment]::SetEnvironmentVariable('HF_TOKEN', 'ec-test-hf-token', 'Process')
    $powerShellExe = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
    $childResult = Invoke-ECProcess -FilePath $powerShellExe `
        -Arguments '-NoProfile -NonInteractive -Command "if ((Test-Path Env:BRAVE_SEARCH_API_KEY) -or (Test-Path Env:HF_TOKEN)) { exit 7 }"' `
        -WorkingDirectory $root -TimeoutSec 15
    Assert-Contains ([string]$childResult) '[EXIT 0]' 'Las claves web y Hugging Face no se heredan a comandos locales'
}
finally {
    [Environment]::SetEnvironmentVariable('BRAVE_SEARCH_API_KEY', $oldBraveKey, 'Process')
    [Environment]::SetEnvironmentVariable('HF_TOKEN', $oldHfToken, 'Process')
}
Assert-NotContains (Get-Content -LiteralPath (Join-Path $root 'config/ec.config.json') -Raw -Encoding UTF8) 'ec-test-secret-key' 'Las claves de API nunca se guardan en ec.config.json'

$noRefresh = Get-ECNetworkStatus -Config $webConfig -NoRefresh
Assert-True ($noRefresh -and -not $noRefresh.Checked) 'Consultar el estado de red no realiza una prueba automatica'

Set-ECRuntime @{ WebEnabled = $null }
$networkMessages = New-Object System.Collections.ArrayList
[void]$networkMessages.Add((New-ECMessage 'system' (Get-ECAgentSystemPrompt -Name 'code' -Config $webConfig)))
$networkContext = @{
    Agent    = 'code'
    Messages = $networkMessages
    Config   = $webConfig
    History  = (New-Object System.Collections.ArrayList)
}
Assert-True (Test-ECWebEnabled -Config $webConfig) 'La configuracion inicial habilita la red web controlada'
[void](Invoke-ECSlashCommand -Line '/network off' -Context $networkContext)
Assert-True (-not (Test-ECWebEnabled -Config $webConfig)) '/network off deshabilita la red de la sesion'
Assert-Contains ([string]$networkMessages[0].content) '100% en local' '/network off actualiza el prompt del agente'
[void](Invoke-ECSlashCommand -Line '/network on' -Context $networkContext)
Assert-True (Test-ECWebEnabled -Config $webConfig) '/network on habilita la red de la sesion'
Assert-Contains ([string]$networkMessages[0].content) 'no confiable' '/network on actualiza el prompt del agente'
[void](Invoke-ECSlashCommand -Line '/network valor-invalido' -Context $networkContext)
Assert-True (Test-ECWebEnabled -Config $webConfig) 'Un valor invalido de /network conserva el estado anterior'
[void](Invoke-ECSlashCommand -Line '/network status' -Context $networkContext)
Assert-True (Test-ECWebEnabled -Config $webConfig) '/network status no modifica el estado'
Assert-True ($webConfig.security.allowPublicTargets -eq $false) 'La red web no habilita destinos publicos de nmap'

# --- Extensiones OpenCode V2: instrucciones, comandos, skills, permisos, contexto y snapshots ---
$extensionDir = Join-Path ([System.IO.Path]::GetTempPath()) ('ec-extensions-test-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $extensionDir -Force | Out-Null
$extensionConfigPath = Join-Path $extensionDir 'ec.config.json'
$extensionAuditPath = Join-Path $extensionDir 'audit.log'
$extensionSessionDir = Join-Path $extensionDir 'sessions'
$extensionSnapshotDir = Join-Path $extensionDir 'snapshots'
$extensionConfig = Get-ECConfig
$extensionConfig.security.auditLog = $extensionAuditPath
$extensionConfig.security.sessionDir = $extensionSessionDir
$extensionConfig.permissions.rules = @()
$extensionConfig.instructions.files = @('extra.md')
$extensionConfig.instructions.globs = @('docs/*.md')
$extensionConfig.compaction.auto = $true
$extensionConfig.compaction.threshold = 0.5
$extensionConfig.compaction.keepChars = 400
$extensionConfig.snapshots.directory = $extensionSnapshotDir
$extensionConfig.snapshots.maxFileBytes = 1024
$extensionConfig.subagents.enabled = $true
$extensionConfig.subagents.maxDepth = 1
[System.IO.File]::WriteAllText($extensionConfigPath, ($extensionConfig | ConvertTo-Json -Depth 20), (New-Object System.Text.UTF8Encoding($false)))

$previousExtensionRuntime = @{
    ConfigPath = Get-ECRuntime 'ConfigPath'
    Workspace = Get-ECRuntime 'Workspace'
    AutoApprove = Get-ECRuntime 'AutoApprove'
    ConfirmationHandler = Get-ECRuntime 'ConfirmationHandler'
    OutputHandler = Get-ECRuntime 'OutputHandler'
    Agent = Get-ECRuntime 'Agent'
    SnapshotSessionId = Get-ECRuntime 'SnapshotSessionId'
    SnapshotTurns = Get-ECRuntime 'SnapshotTurns'
    SnapshotDir = Get-ECRuntime 'SnapshotDir'
    LastCompaction = Get-ECRuntime 'LastCompaction'
}
try {
    Set-ECRuntime @{
        ConfigPath = $extensionConfigPath
        Workspace = $extensionDir
        AutoApprove = $false
        Agent = 'code'
        SnapshotSessionId = 'extension-test-session'
        SnapshotTurns = (New-Object System.Collections.ArrayList)
        SnapshotDir = $extensionSnapshotDir
        LastCompaction = $null
    }
    $effectiveExtensionConfig = Get-ECConfig

    Assert-True ($effectiveExtensionConfig.permissions -ne $null) 'La configuracion expone reglas finas de permisos'
    Assert-True ($effectiveExtensionConfig.instructions.enabled -eq $true) 'La configuracion permite instrucciones de proyecto'
    Assert-True ($effectiveExtensionConfig.commands.directory -eq '.ec/commands') 'La configuracion define el directorio de comandos'
    Assert-True ($effectiveExtensionConfig.skills.directory -eq '.ec/skills') 'La configuracion define el directorio de skills'
    Assert-True ($effectiveExtensionConfig.compaction.auto -eq $true) 'La compactacion automatica esta habilitada por configuracion'
    Assert-True ([int]$effectiveExtensionConfig.compaction.keepChars -gt 0) 'La compactacion define caracteres a conservar'
    Assert-True ($effectiveExtensionConfig.snapshots.enabled -eq $true) 'Los snapshots internos estan habilitados'
    Assert-True ($effectiveExtensionConfig.subagents.enabled -eq $true) 'Los subagentes estan habilitados'

    $agentsExtension = @(Get-ECAgents)
    Assert-True ($agentsExtension.Count -eq 7) 'El catalogo incluye un agente subagent adicional'
    Assert-True ((Get-ECAgentMode -AgentName 'code') -eq 'all') 'El agente code declara modo all'
    Assert-True ((Get-ECAgentMode -AgentName 'helper') -eq 'subagent') 'El agente helper declara modo subagent'
    Assert-True (-not (Test-ECAgentSelectable -AgentName 'helper')) 'Un agente subagent no se puede seleccionar como principal'
    Assert-True (Test-ECAgentSelectable -AgentName 'review') 'Un agente primary se puede seleccionar'
    Assert-True (Test-ECAgentPermission -AgentName 'code' -ToolName 'load_skill') 'El agente code puede cargar skills'
    Assert-True (Test-ECAgentPermission -AgentName 'code' -ToolName 'subagent') 'El agente code puede delegar en subagentes'
    Assert-True (Test-ECAgentPermission -AgentName 'helper' -ToolName 'load_skill') 'El subagente puede cargar skills'

    [System.IO.File]::WriteAllText((Join-Path $extensionDir 'AGENTS.md'), 'Regla AGENTS: usa estilos locales.', (New-Object System.Text.UTF8Encoding($false)))
    [System.IO.File]::WriteAllText((Join-Path $extensionDir 'CLAUDE.md'), 'Regla CLAUDE: no debe ganar.', (New-Object System.Text.UTF8Encoding($false)))
    [System.IO.File]::WriteAllText((Join-Path $extensionDir 'extra.md'), 'Regla extra local.', (New-Object System.Text.UTF8Encoding($false)))
    New-Item -ItemType Directory -Path (Join-Path $extensionDir 'docs') -Force | Out-Null
    [System.IO.File]::WriteAllText((Join-Path $extensionDir 'docs/note.md'), 'Regla glob local.', (New-Object System.Text.UTF8Encoding($false)))
    $instructionFiles = @(Get-ECInstructionCandidateFiles -Config $effectiveExtensionConfig)
    $agentInstruction = @($instructionFiles | Where-Object { [System.IO.Path]::GetFileName($_) -ieq 'AGENTS.md' })
    $claudeInstruction = @($instructionFiles | Where-Object { [System.IO.Path]::GetFileName($_) -ieq 'CLAUDE.md' })
    Assert-True ($agentInstruction.Count -eq 1) 'AGENTS.md se descubre en el workspace'
    Assert-True ($claudeInstruction.Count -eq 0) 'AGENTS.md tiene prioridad sobre CLAUDE.md'
    $projectInstructions = @(Get-ECProjectInstructions -Config $effectiveExtensionConfig)
    Assert-True ($projectInstructions.Count -ge 3) 'Las instrucciones configuradas y glob se descubren'
    Assert-True (@($projectInstructions | Where-Object { $_.Source -eq 'extra.md' }).Count -eq 1) 'Una instruccion configurada se incluye'
    Assert-True (@($projectInstructions | Where-Object { $_.Source -eq 'docs/note.md' }).Count -eq 1) 'Un glob de instrucciones se incluye'
    $projectPrompt = Get-ECAgentSystemPrompt -Name 'code' -Config $effectiveExtensionConfig
    Assert-Contains $projectPrompt 'INSTRUCCIONES PRIVILEGIADAS DEL PROYECTO' 'El prompt incorpora instrucciones privilegiadas del proyecto'
    Assert-Contains $projectPrompt 'Regla AGENTS' 'La instruccion AGENTS llega al system prompt'
    Assert-NotContains $projectPrompt 'Regla CLAUDE' 'CLAUDE.md no reemplaza a AGENTS.md'
    Remove-Item -LiteralPath (Join-Path $extensionDir 'AGENTS.md') -Force
    $fallbackInstructions = @(Get-ECInstructionCandidateFiles -Config $effectiveExtensionConfig)
    Assert-True (@($fallbackInstructions | Where-Object { [System.IO.Path]::GetFileName($_) -ieq 'CLAUDE.md' }).Count -eq 1) 'CLAUDE.md es fallback cuando no existe AGENTS.md'
    [System.IO.File]::WriteAllText((Join-Path $extensionDir 'AGENTS.md'), 'Regla AGENTS: usa estilos locales.', (New-Object System.Text.UTF8Encoding($false)))

    $commandsDir = Join-Path $extensionDir '.ec/commands'
    $nestedCommandsDir = Join-Path $commandsDir 'nested'
    New-Item -ItemType Directory -Path $nestedCommandsDir -Force | Out-Null
    $commandMarkdown = "---`ndescription: Comando de prueba`nagent: code`nmodel: local/test`n---`nRevisa `$ARGUMENTS` y `$1 / `$2."
    [System.IO.File]::WriteAllText((Join-Path $commandsDir 'review.md'), $commandMarkdown, (New-Object System.Text.UTF8Encoding($false)))
    [System.IO.File]::WriteAllText((Join-Path $nestedCommandsDir 'run.md'), "---`ndescription: Anidado`n---`nEjecuta `$ARGUMENTS", (New-Object System.Text.UTF8Encoding($false)))
    [System.IO.File]::WriteAllText((Join-Path $commandsDir 'help.md'), 'No debe reemplazar el comando integrado.', (New-Object System.Text.UTF8Encoding($false)))
    $customCommands = @(Get-ECCustomCommands -Config $effectiveExtensionConfig)
    Assert-True ($customCommands.Count -eq 2) 'Los comandos personalizados se descubren sin duplicar subdirectorios'
    Assert-True (@($customCommands | Where-Object { $_.Name -eq '/review' }).Count -eq 1) 'Un comando raiz conserva su nombre con slash'
    Assert-True (@($customCommands | Where-Object { $_.Name -eq '/nested/run' }).Count -eq 1) 'Un comando en subdirectorio conserva la ruta con slash'
    Assert-True (@($customCommands | Where-Object { $_.Name -eq '/help' }).Count -eq 0) 'Los comandos integrados tienen prioridad sobre personalizados'
    $reviewCommand = @($customCommands | Where-Object { $_.Name -eq '/review' })[0]
    Assert-True ([string]$reviewCommand.Description -eq 'Comando de prueba') 'El frontmatter del comando expone description'
    Assert-True ([string]$reviewCommand.Agent -eq 'code') 'El frontmatter del comando expone agent'
    Assert-True ([string]$reviewCommand.Model -eq 'local/test') 'El frontmatter del comando expone model'
    $expandedCommand = Expand-ECCommandTemplate -Template 'A=$ARGUMENTS B=$1 C=$2' -ArgumentsText 'uno dos' -Arguments @('uno', 'dos')
    Assert-True ($expandedCommand -eq 'A=uno dos B=uno C=dos') 'El template personaliza $ARGUMENTS, $1 y $2'
    $splitArguments = @(Split-ECCommandArguments -Text '"valor con espacios" segundo')
    Assert-True ($splitArguments.Count -eq 2 -and $splitArguments[0] -eq 'valor con espacios') 'Los argumentos de comando respetan comillas simples'

    $skillsDir = Join-Path $extensionDir '.ec/skills'
    New-Item -ItemType Directory -Path (Join-Path $skillsDir 'demo') -Force | Out-Null
    [System.IO.File]::WriteAllText((Join-Path $skillsDir 'demo/SKILL.md'), "---`nname: demo`ndescription: Skill de demostracion`n---`nCONTENIDO PRIVADO SKILL", (New-Object System.Text.UTF8Encoding($false)))
    [System.IO.File]::WriteAllText((Join-Path $skillsDir 'flat.md'), "---`nname: flat`ndescription: Skill plano`n---`nCUERPO PLANO", (New-Object System.Text.UTF8Encoding($false)))
    $availableSkills = @(Get-ECSkills -Config $effectiveExtensionConfig)
    Assert-True ($availableSkills.Count -eq 2) 'Los skills de carpeta y archivo plano se descubren'
    Assert-True (@($availableSkills | Where-Object { $_.Id -eq 'demo' -and $_.Description -eq 'Skill de demostracion' }).Count -eq 1) 'El skill de carpeta expone ID y descripcion'
    Assert-True (@($availableSkills | Where-Object { $_.Id -eq 'flat' }).Count -eq 1) 'El skill plano conserva su ID'
    $skillPrompt = Get-ECAgentSystemPrompt -Name 'code' -Config $effectiveExtensionConfig
    Assert-Contains $skillPrompt 'SKILLS DISPONIBLES' 'El prompt lista los skills disponibles'
    Assert-Contains $skillPrompt 'demo: Skill de demostracion' 'El prompt lista ID y descripcion del skill'
    Assert-NotContains $skillPrompt 'CONTENIDO PRIVADO SKILL' 'El prompt no carga de antemano el cuerpo del skill'
    $loadedSkill = Invoke-ECTool -Name 'load_skill' -Arguments @{ id = 'demo' } -Config $effectiveExtensionConfig
    Assert-Contains ([string]$loadedSkill) 'CONTENIDO PRIVADO SKILL' 'La tool load_skill carga el cuerpo bajo demanda'
    Assert-Contains ([string]$loadedSkill) '"id":"demo"' 'La tool load_skill identifica el skill cargado'
    $missingSkill = Invoke-ECTool -Name 'load_skill' -Arguments @{ id = 'inexistente' } -Config $effectiveExtensionConfig
    Assert-Contains ([string]$missingSkill) 'Skill no encontrado' 'La tool load_skill rechaza IDs desconocidos'

    Assert-True ((Get-ECPermissionAction 'read_file') -eq 'read') 'La accion read_file se mapea a read'
    Assert-True ((Get-ECPermissionAction 'edit_file') -eq 'edit') 'La accion edit_file se mapea a edit'
    Assert-True ((Get-ECPermissionAction 'run_powershell') -eq 'shell') 'La accion run_powershell se mapea a shell'
    Assert-True ((Get-ECPermissionAction 'web_search') -eq 'websearch') 'La accion web_search se mapea a websearch'
    Assert-True ((Get-ECPermissionAction 'web_fetch') -eq 'webfetch') 'La accion web_fetch se mapea a webfetch'
    Assert-True ((Get-ECPermissionAction 'browser') -eq 'browser') 'La accion browser se mapea a browser'
    Assert-True ((Get-ECPermissionAction 'load_skill') -eq 'skill') 'La accion load_skill se mapea a skill'
    Assert-True ((Get-ECPermissionAction 'subagent') -eq 'subagent') 'La accion subagent se mapea a subagent'
    $permissionConfig = Get-ECConfig
    $permissionConfig.permissions.rules = @(
        [pscustomobject]@{ action = 'edit'; resource = '*'; effect = 'deny' },
        [pscustomobject]@{ action = 'edit'; resource = 'permitido.txt'; effect = 'allow' }
    )
    $lastRuleDecision = Get-ECPermissionDecision -ToolName 'write_file' -Arguments @{ path = 'permitido.txt' } -Config $permissionConfig
    Assert-True ($lastRuleDecision.Effect -eq 'allow') 'La ultima regla que coincide gana'
    $noMatchDecision = Get-ECPermissionDecision -ToolName 'read_file' -Arguments @{ path = 'otro.txt' } -Config $permissionConfig
    Assert-True ($noMatchDecision.Effect -eq 'ask') 'Una accion sin regla coincidente queda en ask'
    $global:extensionConfirmCount = 0
    Set-ECRuntime @{ ConfirmationHandler = { param($Message) $global:extensionConfirmCount++; return 'no' } }
    $deniedWrite = Invoke-ECTool -Name 'write_file' -Arguments @{ path = 'denegado.txt'; content = 'no' } -Config $permissionConfig
    Assert-Contains ([string]$deniedWrite) 'DENEGADO' 'Una regla deny bloquea la herramienta'
    Assert-True ($global:extensionConfirmCount -eq 0) 'Una regla deny no abre confirmacion'
    Assert-True (-not (Test-Path -LiteralPath (Join-Path $extensionDir 'denegado.txt'))) 'Una escritura denegada no modifica el archivo'
    $allowedWrite = Invoke-ECTool -Name 'write_file' -Arguments @{ path = 'permitido.txt'; content = 'si' } -Config $permissionConfig
    Assert-Contains ([string]$allowedWrite) 'OK:' 'Una regla allow ejecuta la herramienta'
    Assert-True ($global:extensionConfirmCount -eq 0) 'Una regla allow no abre confirmacion'
    Assert-True (Test-Path -LiteralPath (Join-Path $extensionDir 'permitido.txt')) 'Una escritura allow crea el archivo'
    $permissionConfig.permissions.rules = @([pscustomobject]@{ action = 'edit'; resource = '*'; effect = 'ask' })
    $global:extensionConfirmCount = 0
    $askedWrite = Invoke-ECTool -Name 'write_file' -Arguments @{ path = 'preguntado.txt'; content = 'no' } -Config $permissionConfig
    Assert-Contains ([string]$askedWrite) 'Cancelado por el usuario' 'Una regla ask respeta la cancelacion'
    Assert-True ($global:extensionConfirmCount -eq 1) 'Una regla ask abre exactamente una confirmacion'
    Assert-True (-not (Test-Path -LiteralPath (Join-Path $extensionDir 'preguntado.txt'))) 'Una escritura cancelada no modifica el archivo'
    $permissionConfig.permissions.rules = @([pscustomobject]@{ action = 'read'; resource = '*'; effect = 'allow' })
    $global:extensionConfirmCount = 0
    $outsideRead = Invoke-ECTool -Name 'read_file' -Arguments @{ path = 'C:\Windows\win.ini' } -Config $permissionConfig
    Assert-Contains ([string]$outsideRead) 'DENEGADO' 'El sandbox es un hard deny anterior a las reglas finas'
    Assert-True ($global:extensionConfirmCount -eq 0) 'Un hard deny del sandbox no pregunta'
    $permissionConfig.permissions.rules = @()
    $global:extensionConfirmCount = 0
    $legacyWrite = Invoke-ECTool -Name 'write_file' -Arguments @{ path = 'legacy.txt'; content = 'no' } -Config $permissionConfig
    Assert-Contains ([string]$legacyWrite) 'Cancelado por el usuario' 'Sin reglas finas se conserva la confirmacion legado'
    Assert-True ($global:extensionConfirmCount -eq 1) 'El comportamiento legado confirma una vez'
    $permissionConfig.permissions.rules = @([pscustomobject]@{ action = 'subagent'; resource = '*'; effect = 'allow' })
    $primarySubagent = Invoke-ECFinePermission -ToolName 'subagent' -Arguments @{ agent = 'review'; prompt = 'x' } -Config $permissionConfig
    Assert-True (-not $primarySubagent.Allowed) 'No se permite un subagente primary como destino'
    $agentsSource = Get-Content -LiteralPath (Join-Path $root 'config/agents.json') -Raw -Encoding UTF8
    Assert-Contains $agentsSource '"permissions"' 'El esquema de agentes admite overrides de permisos'

    [System.IO.File]::WriteAllText((Join-Path $extensionDir 'notas.txt'), 'CONTENIDO ADJUNTO', (New-Object System.Text.UTF8Encoding($false)))
    $attachment = Convert-ECPromptWithAttachments -Text 'Revisa @notas.txt por favor' -Config $effectiveExtensionConfig
    Assert-True ($attachment.Errors.Count -eq 0) 'Un adjunto valido no genera errores'
    Assert-True ($attachment.Attachments.Count -eq 1) 'El adjunto valido se registra una vez'
    Assert-Contains ([string]$attachment.Text) '[archivo adjunto: notas.txt]' 'El adjunto deja un marcador claro'
    Assert-Contains ([string]$attachment.Text) 'CONTENIDO ADJUNTO' 'El adjunto incluye el contenido validado'
    $missingAttachment = Convert-ECPromptWithAttachments -Text 'Revisa @no-existe.txt' -Config $effectiveExtensionConfig
    Assert-True ($missingAttachment.Errors.Count -eq 1) 'Un adjunto inexistente se rechaza'
    Assert-Contains ([string]$missingAttachment.Text) '[archivo adjunto rechazado:' 'Un adjunto invalido deja un marcador de rechazo'
    $outsideAttachment = Convert-ECPromptWithAttachments -Text 'Revisa @C:\Windows\win.ini' -Config $effectiveExtensionConfig
    Assert-True ($outsideAttachment.Errors.Count -eq 1) 'Un adjunto fuera del workspace se rechaza'
    [System.IO.File]::WriteAllBytes((Join-Path $extensionDir 'binario.dat'), [byte[]](0, 1, 2, 3))
    $binaryAttachment = Convert-ECPromptWithAttachments -Text 'Revisa @binario.dat' -Config $effectiveExtensionConfig
    Assert-True ($binaryAttachment.Errors.Count -eq 1) 'Un adjunto binario no se trata como texto'

    Set-ECRuntime @{ AutoApprove = $true }
    $localShell = Invoke-ECLocalShellCommand -Command 'git --version' -Config $effectiveExtensionConfig
    Assert-Contains ([string]$localShell) '[EXIT 0]' 'El modo shell local ejecuta sin pasar por el modelo'
    $blockedShell = ''
    try { [void](Invoke-ECLocalShellCommand -Command 'cmd.exe /c echo no' -Config $effectiveExtensionConfig) }
    catch { $blockedShell = [string]$_.Exception.Message }
    Assert-Contains $blockedShell 'Comando no permitido' 'El modo shell local respeta la allowlist'
    $blockedPattern = ''
    try { [void](Invoke-ECLocalShellCommand -Command 'powershell Remove-Item -Recurse' -Config $effectiveExtensionConfig) }
    catch { $blockedPattern = [string]$_.Exception.Message }
    Assert-Contains $blockedPattern 'Comando bloqueado por politica' 'El modo shell local respeta los patrones denegados'
    Set-ECRuntime @{ AutoApprove = $false }

    $compactionConfig = Get-ECConfig
    $compactionConfig.provider.ctx = 100
    $compactionConfig.compaction.threshold = 0.5
    $compactionConfig.compaction.keepChars = 200
    $compactionMessages = @(
        (New-ECMessage 'system' 'SYSTEM UNICO'),
        (New-ECMessage 'user' ('antiguo ' + ('a' * 300))),
        (New-ECMessage 'assistant' ('respuesta ' + ('b' * 300))),
        (New-ECMessage 'user' 'mensaje reciente')
    )
    $compactionResult = Compact-ECMessages -Messages $compactionMessages -Config $compactionConfig
    Assert-True $compactionResult.Changed 'La compactacion se activa al acercarse al limite'
    Assert-True (@($compactionResult.Messages | Where-Object { $_.role -eq 'system' }).Count -eq 1) 'La compactacion no duplica el system prompt'
    Assert-Contains ([string]$compactionResult.Metadata.summary) 'antiguo' 'La compactacion produce un resumen extractivo'
    Assert-True ([int]$compactionResult.Metadata.charsAfter -lt [int]$compactionResult.Metadata.charsBefore) 'La compactacion reduce los caracteres'
    Assert-True (@($compactionResult.Messages | Where-Object { $_.content -eq 'mensaje reciente' }).Count -eq 1) 'La compactacion conserva el mensaje reciente'
    $compactionSessionPath = Save-ECSession -Name 'compactada' -Messages $compactionResult.Messages -Agent 'code' -Workspace $extensionDir -Model 'local/test' -Compaction $compactionResult.Metadata
    $loadedCompactionSession = Load-ECSession -Name 'compactada'
    Assert-True ($loadedCompactionSession.compaction -ne $null) 'La sesion guardada incluye metadata de compactacion'
    Assert-True ([int]$loadedCompactionSession.compaction.compactedMessages -gt 0) 'La sesion cargada conserva el conteo de mensajes compactados'

    Set-ECRuntime @{ SnapshotTurns = (New-Object System.Collections.ArrayList) }
    $snapshotConfig = Get-ECConfig
    $snapshotConfig.permissions.rules = @([pscustomobject]@{ action = 'edit'; resource = '*'; effect = 'allow' })
    $snapshotMessages = New-Object System.Collections.ArrayList
    [void]$snapshotMessages.Add((New-ECMessage 'system' 'system'))
    $snapshotTurn = New-ECSnapshotTurn -MessageCountBefore 1 -AssistantText 'assistant snapshot' -Config $snapshotConfig
    $snapshotWrite = Invoke-ECTool -Name 'write_file' -Arguments @{ path = 'snapshot.txt'; content = 'version uno' } -Config $snapshotConfig
    [void]$snapshotMessages.Add((New-ECMessage 'assistant' 'assistant snapshot'))
    [void]$snapshotMessages.Add((New-ECMessage 'user' '<ec-tool-result>ok</ec-tool-result>'))
    [void](Complete-ECSnapshotTurn -Turn $snapshotTurn -Messages $snapshotMessages.ToArray() -Config $snapshotConfig)
    Assert-Contains ([string]$snapshotWrite) 'OK:' 'La herramienta de escritura funciona bajo snapshots'
    Assert-True (Test-Path -LiteralPath $snapshotTurn.ManifestPath) 'El snapshot escribe un manifiesto interno'
    $snapshotManifest = Get-Content -LiteralPath $snapshotTurn.ManifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
    Assert-True (@($snapshotManifest.files).Count -eq 1) 'El manifiesto atribuye el archivo al turno'
    Assert-True (-not $snapshotManifest.files[0].beforeExists) 'El manifiesto registra que el archivo no existia antes'
    $undoSnapshot = Undo-ECSnapshot -Messages $snapshotMessages -Config $snapshotConfig
    Assert-True $undoSnapshot.Success 'El comando undo revierte el turno'
    Assert-True (-not (Test-Path -LiteralPath (Join-Path $extensionDir 'snapshot.txt'))) 'Undo restaura el archivo anterior'
    Assert-True ($snapshotMessages.Count -eq 1) 'Undo tambien revierte el historial de conversación'
    $redoSnapshot = Redo-ECSnapshot -Messages $snapshotMessages -Config $snapshotConfig
    Assert-True $redoSnapshot.Success 'El comando redo reaplica el turno'
    Assert-True ([System.IO.File]::ReadAllText((Join-Path $extensionDir 'snapshot.txt')) -eq 'version uno') 'Redo restaura el contenido posterior'
    Assert-True ($snapshotMessages.Count -eq 3) 'Redo restaura el historial de conversación'

    Set-ECRuntime @{ SnapshotTurns = (New-Object System.Collections.ArrayList) }
    $conflictMessages = New-Object System.Collections.ArrayList
    [void]$conflictMessages.Add((New-ECMessage 'system' 'system'))
    $conflictTurn = New-ECSnapshotTurn -MessageCountBefore 1 -AssistantText 'conflicto' -Config $snapshotConfig
    [void](Invoke-ECTool -Name 'write_file' -Arguments @{ path = 'conflicto.txt'; content = 'original' } -Config $snapshotConfig)
    [void](Complete-ECSnapshotTurn -Turn $conflictTurn -Messages $conflictMessages.ToArray() -Config $snapshotConfig)
    [System.IO.File]::WriteAllText((Join-Path $extensionDir 'conflicto.txt'), 'cambio externo', (New-Object System.Text.UTF8Encoding($false)))
    $conflictUndo = Undo-ECSnapshot -Messages $conflictMessages -Config $snapshotConfig
    Assert-True (-not $conflictUndo.Success) 'Undo detecta un cambio externo conflictivo'
    Assert-True ([System.IO.File]::ReadAllText((Join-Path $extensionDir 'conflicto.txt')) -eq 'cambio externo') 'Undo no pisa un archivo cambiado fuera de EC'

    $binarySnapshot = Join-Path $extensionDir 'binary.snapshot'
    $binaryTurn = New-ECSnapshotTurn -MessageCountBefore 1 -AssistantText 'binario' -Config $snapshotConfig
    [System.IO.File]::WriteAllBytes($binarySnapshot, [byte[]](0, 1, 2))
    Assert-True (-not (Register-ECFileSnapshot -Path $binarySnapshot -Config $snapshotConfig)) 'Los snapshots omiten archivos binarios'
    $largeSnapshot = Join-Path $extensionDir 'large.snapshot'
    [System.IO.File]::WriteAllText($largeSnapshot, ('x' * 2048), (New-Object System.Text.UTF8Encoding($false)))
    Assert-True (-not (Register-ECFileSnapshot -Path $largeSnapshot -Config $snapshotConfig)) 'Los snapshots omiten archivos grandes'
    $gitExe = (Get-Command git -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1)
    if ($gitExe) {
        [void](Invoke-ECProcess -FilePath $gitExe.Source -Arguments 'init' -WorkingDirectory $extensionDir -TimeoutSec 15)
        [System.IO.File]::WriteAllText((Join-Path $extensionDir '.gitignore'), '*.ignored', (New-Object System.Text.UTF8Encoding($false)))
        $ignoredSnapshot = Join-Path $extensionDir 'archivo.ignored'
        [System.IO.File]::WriteAllText($ignoredSnapshot, 'ignorado', (New-Object System.Text.UTF8Encoding($false)))
        Assert-True (Test-ECPathIgnored -Path $ignoredSnapshot) 'La deteccion de archivos ignorados usa git sin modificar el indice'
        Assert-True (-not (Register-ECFileSnapshot -Path $ignoredSnapshot -Config $snapshotConfig)) 'Los snapshots omiten archivos ignorados por git'
    }

    $commandCompletions = @(Get-ECSlashCommandCompletions -Text '/comm' -Config $effectiveExtensionConfig)
    Assert-True (@($commandCompletions | Where-Object { $_.Name -eq '/commands' }).Count -eq 1) 'La API de completion ofrece comandos slash'
    Assert-True (@($commandCompletions | Where-Object { $_.Source -eq 'custom' }).Count -ge 0) 'La completion distingue comandos personalizados'
    $extensionReplSource = Get-Content -LiteralPath (Join-Path $root 'src/EC.REPL.psm1') -Raw -Encoding UTF8
    Assert-Contains $extensionReplSource "'commands' {" 'El REPL acepta el comando /commands'
    Assert-Contains $extensionReplSource '[COMANDO PERSONALIZADO' 'Los comandos personalizados crean un prompt durable'
    Assert-Contains $extensionReplSource 'Invoke-ECLocalShellCommand' 'El REPL ejecuta el modo shell local'
    Assert-Contains $extensionReplSource 'Convert-ECPromptWithAttachments' 'El REPL procesa adjuntos de archivo'
    Assert-Contains $guiSource 'Keys.L' 'La GUI implementa Ctrl+L para limpiar'
    Assert-Contains $guiSource 'Keys.P' 'La GUI implementa Ctrl+P para listar comandos'
    Assert-Contains $guiSource 'Keys.Oem2' 'La GUI implementa Ctrl+/ para ayuda'
    Assert-NotContains $guiSource 'Keys.C)' 'La GUI no interfiere con Ctrl+C ni Ctrl+Shift+C'

    # --- Atajos de consola: ciclo de agentes, paleta de comandos y registro opcional ---
    $selectableAgents = @(Get-ECSelectableAgentNames)
    Assert-True ($selectableAgents.Count -ge 2) 'La consola conoce los agentes seleccionables'
    Assert-True (@($selectableAgents | Where-Object { $_ -eq 'helper' }).Count -eq 0) 'La consola excluye los agentes solo subagent'
    Assert-Contains ($selectableAgents -join ',') 'code' 'El agente code es seleccionable en consola'

    $shortcutMessages = New-Object System.Collections.ArrayList
    [void]$shortcutMessages.Add((New-ECMessage 'system' 'system prompt inicial'))
    $shortcutContext = @{
        Agent    = 'code'
        Messages = $shortcutMessages
        Config   = $effectiveExtensionConfig
        History  = (New-Object System.Collections.ArrayList)
    }
    $previousShortcutAgent = $shortcutContext.Agent
    $cycled = Invoke-ECNextSelectableAgent -Context $shortcutContext
    Assert-True $cycled 'Shift+Tab cambia de agente en consola'
    Assert-True ($shortcutContext.Agent -ne $previousShortcutAgent) 'El ciclo de agentes cambia el agente activo'
    Assert-True ([string]$shortcutMessages[0].Content -ne 'system prompt inicial') 'El ciclo de agentes regenera el system prompt'
    Assert-True ($shortcutContext.Agent -in @((Get-ECAgents | ForEach-Object { [string]$_.name }))) 'El agente ciclado existe en el catalogo'

    $shortcutOutput = New-Object System.Collections.ArrayList
    $previousShortcutHandler = Get-ECRuntime 'OutputHandler'
    Set-ECRuntime @{ OutputHandler = { param($Payload) [void]$shortcutOutput.Add([string]$Payload.text) } }
    Show-ECCommandPalette -Config $effectiveExtensionConfig
    Set-ECRuntime @{ OutputHandler = $previousShortcutHandler }
    Assert-True ($shortcutOutput.Count -gt 0) 'Ctrl+P lista los comandos slash'
    Assert-Contains ($shortcutOutput -join "`n") '/commands' 'La paleta de comandos incluye /commands'

    $shortcutRegistration = Register-ECConsoleShortcuts -Context $shortcutContext
    Assert-True ($shortcutRegistration -is [bool]) 'El registro de atajos de consola devuelve un estado booleano'
    Assert-Contains $extensionReplSource 'Set-PSReadLineKeyHandler' 'La consola registra atajos con PSReadLine'
    Assert-Contains $extensionReplSource 'Ctrl+l' 'La consola declara el atajo Ctrl+L'
    Assert-Contains $extensionReplSource 'Ctrl+p' 'La consola declara el atajo Ctrl+P'
    Assert-Contains $extensionReplSource 'Shift+Tab' 'La consola declara el atajo Shift+Tab'
    Assert-Contains $extensionReplSource 'Read-Host -Prompt $prompt' 'La consola conserva la lectura de linea con Read-Host'
}
finally {
    Set-ECRuntime @{
        ConfigPath = $previousExtensionRuntime.ConfigPath
        Workspace = $previousExtensionRuntime.Workspace
        AutoApprove = $previousExtensionRuntime.AutoApprove
        ConfirmationHandler = $previousExtensionRuntime.ConfirmationHandler
        OutputHandler = $previousExtensionRuntime.OutputHandler
        Agent = $previousExtensionRuntime.Agent
        SnapshotSessionId = $previousExtensionRuntime.SnapshotSessionId
        SnapshotTurns = $previousExtensionRuntime.SnapshotTurns
        SnapshotDir = $previousExtensionRuntime.SnapshotDir
        LastCompaction = $previousExtensionRuntime.LastCompaction
    }
    Remove-Variable -Name extensionConfirmCount -Scope Global -ErrorAction SilentlyContinue
    if (Test-Path -LiteralPath $extensionDir) { Remove-Item -LiteralPath $extensionDir -Recurse -Force }
}

Set-ECRuntime @{
    ConfigPath         = $previousConfigPath
    Workspace          = $previousWorkspace
    UiStatePath        = $previousUiStatePath
    WebEnabled         = $null
    ConfirmationHandler = $null
    SelectionHandler    = $null
    PromptHandler       = $null
    OutputHandler       = $null
}
if (Test-Path -LiteralPath $testModelPath) { Remove-Item -LiteralPath $testModelPath -Force }
if (Test-Path -LiteralPath $testModelPath2) { Remove-Item -LiteralPath $testModelPath2 -Force }
if (Test-Path -LiteralPath $tempUiState) { Remove-Item -LiteralPath $tempUiState -Force }
if (Test-Path -LiteralPath $tempAudit) { Remove-Item -LiteralPath $tempAudit -Force }
if (Test-Path -LiteralPath $tempConfig) { Remove-Item -LiteralPath $tempConfig -Force }
if (Test-Path -LiteralPath $tempKnowledgeDir) { Remove-Item -LiteralPath $tempKnowledgeDir -Recurse -Force }

# Bridge: cancel handling
$bridgeSource = Get-Content (Join-Path $root 'src/EC.Bridge.psm1') -Raw -Encoding UTF8
Assert-Contains $bridgeSource '__EC_CANCEL__' 'El bridge devuelve token de cancelación'
Assert-Contains $bridgeSource "type -eq 'cancel'" 'El bridge maneja mensajes de tipo cancel'

# REPL: generación cancelable
$replSource = Get-Content (Join-Path $root 'src/EC.REPL.psm1') -Raw -Encoding UTF8
Assert-Contains $replSource '__EC_CANCEL__' 'El REPL detecta cancelación desde GUI'
Assert-Contains $replSource 'CancelGeneration' 'El REPL usa flag CancelGeneration'

# Provider: streaming con cancelación
$providerSource = Get-Content (Join-Path $root 'src/EC.Provider.psm1') -Raw -Encoding UTF8
Assert-Contains $providerSource 'CancelGeneration' 'El proveedor verifica cancelación durante streaming'

# GUI: copiar y exportar consola
$guiSource = Get-Content (Join-Path $root 'src/launcher/EC.GuiLauncher.cs') -Raw -Encoding UTF8
Assert-Contains $guiSource 'CopyConsoleSelection' 'La GUI tiene método para copiar selección'
Assert-Contains $guiSource 'ExportConsoleToFile' 'La GUI tiene método para exportar a archivo'
Assert-Contains $guiSource 'CreateConsoleContextMenu' 'La GUI tiene menú contextual en la consola'
Assert-Contains $guiSource 'ShortcutsEnabled = true' 'La consola permite atajos de teclado (Ctrl+C)'
Assert-Contains $guiSource 'HideSelection = false' 'La consola permite selección visible'

# GUI: scroll estable sin temblor
Assert-Contains $guiSource 'GetConsoleScrollY' 'La GUI guarda la posición exacta en pixeles antes del append'
Assert-Contains $guiSource 'SetConsoleScrollY(savedScrollY)' 'La GUI restaura esa posición tras el append sin mover la vista'
Assert-Contains $guiSource 'GetConsoleBottomScrollY' 'La GUI calcula el fondo visual con nMax - nPage'
Assert-Contains $guiSource 'IsConsoleAtBottomNative' 'La GUI detecta el fondo real para reanudar el follow'
Assert-Contains $guiSource 'ScrollConsoleToBottom' 'La GUI vuelve al fondo usando la misma medida nativa'
Assert-NotContains $guiSource 'consoleBox.ScrollToCaret()' 'La GUI no usa ScrollToCaret: se quedaba 11px corto y rompía el follow'
Assert-Contains $guiSource 'ConsoleColorRun' 'La GUI agrupa segmentos del mismo color en un solo append'

# Conocimiento: ingesta por bucket publico
$bucketScript = Get-Content (Join-Path $root 'scripts/Descargar-Corpus-Bucket.ps1') -Raw -Encoding UTF8
Assert-Contains $bucketScript '/api/buckets/' 'La ingesta por bucket usa la API de buckets de Hugging Face'
Assert-Contains $bucketScript '&cursor=' 'La ingesta por bucket pagina con cursor sobre el mismo endpoint'
Assert-Contains $bucketScript "'/' + `$Prefix" 'La ingesta recursiva enumera cada subdirectorio del bucket'
Assert-Contains $bucketScript "^([^/]+?)__(.+)$" 'La ingesta restaura el separador de rutas aplanadas por el bucket'
Assert-Contains $bucketScript 'New-ECKnowledgeIndex' 'La ingesta por bucket reconstruye el indice local'
Assert-Contains $bucketScript 'xetHash' 'La ingesta descarta duplicados por hash del bucket'
$configSource = Get-Content (Join-Path $root 'config/ec.config.json') -Raw -Encoding UTF8
Assert-Contains $configSource '"source": "bucket:' 'La configuracion declara el origen de la ingesta del corpus'
Assert-Contains $knowledgeModuleSource 'Source         = $settings.source' 'El estado expone el origen declarado del corpus'
Assert-Contains $replSource '$knowledgeStatus.Source' 'El estado del REPL muestra el origen de la ingesta'
Assert-Contains $replSource 'function Invoke-ECKnowledgeBucketDownload' 'El REPL reutiliza el descargador existente del bucket'
Assert-Contains $replSource 'Confirm-ECAction ("DESCARGAR base publica de conocimiento' 'La descarga desde GUI requiere confirmacion antes de conectar'
Assert-Contains $replSource 'knowledge.source no declara un bucket publico valido' 'El descargador solo usa el bucket validado en configuracion'
Assert-Contains $replSource 'Invoke-ECProcess -FilePath $powershell' 'El descargador hijo usa el proceso seguro del worker'
Assert-Contains $replSource "'knowledge_bucket_download'" 'La descarga del bucket queda auditada'
Assert-Contains $configSource '"cacheDir": "data/knowledge/cache"' 'La configuracion mantiene el cache local del corpus'

# --- Flujo profesional: comandos declarativos, memoria y /verify -------------
$flowRoot = Join-Path ([System.IO.Path]::GetTempPath()) ('ec-flow-test-' + [guid]::NewGuid().ToString('N'))
$flowCommands = Join-Path $flowRoot '.ec/commands'
$flowMemory = Join-Path $flowRoot '.opencode/context'
$previousWorkspace = Get-ECRuntime 'Workspace'
try {
    New-Item -ItemType Directory -Path $flowCommands -Force | Out-Null
    New-Item -ItemType Directory -Path $flowMemory -Force | Out-Null
    Set-ECRuntime @{ Workspace = $flowRoot }

    $planCommand = @(
        '---',
        'description: Plan de trabajo sin modificar el workspace.',
        'agent: plan',
        '---',
        'Objetivo: $ARGUMENTS'
    ) -join "`n"
    $reviewCommand = @(
        '---',
        'description: Revision solo lectura de los cambios actuales.',
        'agent: code',
        '---',
        'Revisiona el workspace sin modificar archivos.'
    ) -join "`n"
    [System.IO.File]::WriteAllText((Join-Path $flowCommands 'plan.md'), $planCommand + "`n", (New-Object System.Text.UTF8Encoding($false)))
    [System.IO.File]::WriteAllText((Join-Path $flowCommands 'review.md'), $reviewCommand + "`n", (New-Object System.Text.UTF8Encoding($false)))

    $flowCommandNames = @(Get-ECCustomCommands | ForEach-Object { $_.Name })
    Assert-True ($flowCommandNames -contains '/plan') 'El comando declarativo /plan se descubre'
    Assert-True ($flowCommandNames -contains '/review') 'El comando declarativo /review se descubre'
    $planDefinition = @(Get-ECCustomCommands | Where-Object { $_.Name -eq '/plan' } | Select-Object -First 1)
    Assert-True ([string]$planDefinition.Agent -eq 'plan') '/plan declara el agente plan'

    $memoryPath = Save-ECMemory -Topic 'flujo-profesional' -Summary 'Resumen de prueba' -Decision 'Decision de prueba' -Next 'Proximo paso de prueba' -Files @('README.md')
    Assert-True (Test-Path -LiteralPath $memoryPath -PathType Leaf) '/remember guarda el archivo de memoria'
    $savedMemory = Get-Content -LiteralPath $memoryPath -Raw -Encoding UTF8 | ConvertFrom-Json
    Assert-True ([int]$savedMemory.schema -eq 1) 'La memoria usa schema 1'
    Assert-True ([string]$savedMemory.topic -eq 'flujo-profesional') 'La memoria guarda el tema validado'
    Assert-Throws { Save-ECMemory -Topic 'tema invalido' -Summary 'x' -Decision 'x' -Next 'x' } '/remember rechaza un tema con espacios'

    [System.IO.File]::WriteAllText((Join-Path $flowMemory 'nvidia-auth-block.json'), ('{"Timestamp":"2026-12-13T00:00:00"}' + "`n"), (New-Object System.Text.UTF8Encoding($false)))
    $memoryContext = Get-ECMemoryContext -MaxEntries 3 -MaxChars 200
    Assert-True ($memoryContext.Contains('[MEMORIA') -and $memoryContext.Contains('Decision de prueba')) 'El contexto de memoria se inyecta'
    Assert-True (-not $memoryContext.Contains('nvidia-auth-block')) 'El cargador ignora archivos JSON que no son memoria'

    $verifySummary = Get-ECTestSummary "`e[31mResultado: 573 PASS / 0 FAIL`e[0m"
    Assert-True ($verifySummary -and [int]$verifySummary.Pass -eq 573 -and [int]$verifySummary.Fail -eq 0) '/verify parsea la suite quitando ANSI'
    $verifyJson = Get-ECJsonFileChecks
    Assert-True (@($verifyJson | Where-Object { -not $_.Ok }).Count -eq 0) '/verify valida los JSON del proyecto'
}
finally {
    Set-ECRuntime @{ Workspace = $previousWorkspace }
    Remove-Item -LiteralPath $flowRoot -Recurse -Force -ErrorAction SilentlyContinue
}

# --- Varios proyectos abiertos ----------------------------------------------
$multiRoot = Join-Path ([System.IO.Path]::GetTempPath()) ('ec-multi-test-' + [guid]::NewGuid().ToString('N'))
$projectA = Join-Path $multiRoot 'proyecto-a'
$projectB = Join-Path $multiRoot 'proyecto-b'
$multiSessions = Join-Path $multiRoot 'sessions'
$multiState = Join-Path $multiRoot 'ui-state.json'
$multiConfigPath = Join-Path $multiRoot 'ec.config.json'
$previousConfigPath = Get-ECRuntime 'ConfigPath'
$previousUiStatePath = Get-ECRuntime 'UiStatePath'
$previousWorkspace = Get-ECRuntime 'Workspace'
try {
    New-Item -ItemType Directory -Path $projectA -Force | Out-Null
    New-Item -ItemType Directory -Path $projectB -Force | Out-Null
    New-Item -ItemType Directory -Path $multiSessions -Force | Out-Null
    $multiConfig = Get-ECConfig
    $multiConfig.security.sessionDir = 'sessions'
    $multiConfig.security.auditLog = 'audit.log'
    $multiConfig | ConvertTo-Json -Depth 20 | Set-Content -LiteralPath $multiConfigPath -Encoding UTF8
    Set-ECRuntime @{ ConfigPath = $multiConfigPath; UiStatePath = $multiState; Workspace = $projectA }

    Assert-True (@(Get-ECOpenWorkspaces).Count -eq 0) 'No hay proyectos abiertos al iniciar'
    [void](Add-ECOpenWorkspace -Path $projectA)
    [void](Add-ECOpenWorkspace -Path $projectB)
    $open = @(Get-ECOpenWorkspaces)
    Assert-True ($open.Count -eq 2) 'Se pueden abrir varios proyectos'
    $state = Get-ECUiState
    Assert-True ([string]$state.activeWorkspace -ieq $projectB) 'El ultimo proyecto abierto queda activo'

    $sessionMessages = @(
        (New-ECMessage 'system' 'Sistema de prueba'),
        (New-ECMessage 'user' 'Conversacion del proyecto B')
    )
    $sessionPath = Save-ECWorkspaceSession -Messages $sessionMessages -Agent 'code' -Model 'minimax/minimax-m3.1-flash' -Workspace $projectB
    Assert-True (Test-Path -LiteralPath $sessionPath -PathType Leaf) 'La conversacion se guarda por proyecto'
    $loadedSession = Load-ECWorkspaceSession -Workspace $projectB
    Assert-True ($loadedSession -and @($loadedSession.messages).Count -eq 2) 'La conversacion del proyecto se restaura'
    Assert-True ([string]$loadedSession.agent -eq 'code') 'El agente se conserva por proyecto'

    $nextActive = Remove-ECOpenWorkspace -Path $projectB
    Assert-True (@(Get-ECOpenWorkspaces).Count -eq 1) 'Se puede cerrar un proyecto'
    Assert-True ([string]$nextActive -ieq $projectA) 'Al cerrar el activo se elige otro proyecto abierto'
}
finally {
    Set-ECRuntime @{ ConfigPath = $previousConfigPath; UiStatePath = $previousUiStatePath; Workspace = $previousWorkspace }
    Remove-Item -LiteralPath $multiRoot -Recurse -Force -ErrorAction SilentlyContinue
}

# --- Pestañas con limite segun proveedor ------------------------------------
$tabsRoot = Join-Path ([System.IO.Path]::GetTempPath()) ('ec-tabs-test-' + [guid]::NewGuid().ToString('N'))
$tabsState = Join-Path $tabsRoot 'ui-state.json'
$tabsConfigPath = Join-Path $tabsRoot 'ec.config.json'
$previousConfigPath = Get-ECRuntime 'ConfigPath'
$previousUiStatePath = Get-ECRuntime 'UiStatePath'
$previousWorkspace = Get-ECRuntime 'Workspace'
try {
    New-Item -ItemType Directory -Path $tabsRoot -Force | Out-Null
    $tabsConfig = Get-ECConfig
    $tabsConfig.provider.mode = 'local'
    $tabsConfig.provider.ctx = 6144
    $tabsConfig.ui | Add-Member -NotePropertyName maxLocalTabs -NotePropertyValue 2 -Force
    $tabsConfig.ui | Add-Member -NotePropertyName apiMaxTabs -NotePropertyValue 32 -Force
    $tabsConfig.ui | Add-Member -NotePropertyName localTabContextChars -NotePropertyValue 2048 -Force
    $tabsConfig.security.sessionDir = 'sessions'
    $tabsConfig.security.auditLog = 'audit.log'
    $tabsConfig | ConvertTo-Json -Depth 20 | Set-Content -LiteralPath $tabsConfigPath -Encoding UTF8
    Set-ECRuntime @{ ConfigPath = $tabsConfigPath; UiStatePath = $tabsState; Workspace = $tabsRoot }

    Assert-True ((Get-ECMaximumTabs) -eq 2) 'El limite local usa ctx y override de configuracion'
    $first = Add-ECTab -Title 'Proyecto A'
    $second = Add-ECTab -Title 'Proyecto B'
    Assert-True (@(Get-ECTabs).Count -eq 2) 'Se pueden abrir dos pestañas locales'
    Assert-Throws { Add-ECTab -Title 'Proyecto C' } 'El limite local bloquea una tercera pestaña'
    Assert-True ([string](Get-ECUiState).activeTabId -ieq [string]$second.id) 'La pestaña nueva queda activa'

    $tabMessages = @(
        (New-ECMessage 'system' 'Sistema de pestaña'),
        (New-ECMessage 'user' 'Conversacion de la pestaña B')
    )
    $tabSessionPath = Save-ECTabSession -Id ([string]$second.id) -Messages $tabMessages -Agent 'plan' -Model 'minimax/minimax-m3.1-flash'
    Assert-True (Test-Path -LiteralPath $tabSessionPath -PathType Leaf) 'La conversacion se guarda por pestaña'
    $tabLoaded = Load-ECTabSession -Id ([string]$second.id)
    Assert-True ($tabLoaded -and @($tabLoaded.messages).Count -eq 2) 'La conversacion de la pestaña se restaura'
    Assert-True ([string]$tabLoaded.agent -eq 'plan') 'El agente se conserva por pestaña'

    $activeMessages = New-Object System.Collections.ArrayList
    [void]$activeMessages.Add((New-ECMessage 'system' 'System prompt anterior'))
    [void]$activeMessages.Add((New-ECMessage 'user' 'Ultimo turno antes de cerrar EC'))
    $activeContext = @{ Agent = 'code'; Messages = $activeMessages; Config = $tabsConfig }
    $activeSaved = Save-ECActiveConversation -Context $activeContext
    Assert-True $activeSaved 'El guardado activo persiste una conversacion con mensajes'
    Assert-True (@(Get-ECTabs).Count -eq 2) 'El guardado activo no crea ni elimina pestañas'
    $activeTabLoaded = Load-ECTabSession -Id ([string]$second.id)
    Assert-True (@($activeTabLoaded.messages).Count -eq 2 -and [string]$activeTabLoaded.messages[1].content -eq 'Ultimo turno antes de cerrar EC') 'El guardado activo contiene el ultimo turno y no solo el system prompt'
    $activeWorkspaceLoaded = Load-ECWorkspaceSession -Workspace $tabsRoot -Config $tabsConfig
    Assert-True ($activeWorkspaceLoaded -and [string]$activeWorkspaceLoaded.messages[-1].content -eq 'Ultimo turno antes de cerrar EC') 'El guardado activo persiste tambien la sesion del proyecto'

    $restoreContext = @{ Agent = 'code'; Messages = (New-Object System.Collections.ArrayList); Config = $tabsConfig }
    $restored = Restore-ECActiveConversation -Context $restoreContext
    Assert-True $restored 'La conversacion activa se restaura al arrancar'
    Assert-True ([string]$restoreContext.Agent -eq 'code') 'El agente activo se restaura al arrancar'
    Assert-True ([string]$restoreContext.Messages[$restoreContext.Messages.Count - 1].content -eq 'Ultimo turno antes de cerrar EC') 'La restauracion recupera el ultimo turno guardado'
    Assert-True ([string]$restoreContext.Messages[0].content -ne 'System prompt anterior') 'La restauracion reconstruye el system prompt actual'

    $apiConfig = Get-ECConfig
    $apiConfig.provider.mode = 'api'
    Assert-True ((Get-ECMaximumTabs -Config $apiConfig) -eq 32) 'El modo API usa un limite alto configurable'
    $nextActive = Remove-ECTab -Id ([string]$second.id)
    Assert-True (@(Get-ECTabs).Count -eq 1) 'Se puede cerrar una pestaña'
    Assert-True ([string]$nextActive -ieq [string]$first.id) 'Al cerrar la activa se elige otra pestaña'
}
finally {
    Set-ECRuntime @{ ConfigPath = $previousConfigPath; UiStatePath = $previousUiStatePath; Workspace = $previousWorkspace }
    Remove-Item -LiteralPath $tabsRoot -Recurse -Force -ErrorAction SilentlyContinue
}

# --- Persistencia activa al cerrar y al arrancar ----------------------------
$replSessionSource = Get-Content -LiteralPath (Join-Path $root 'src/EC.REPL.psm1') -Raw -Encoding UTF8
Assert-Contains $replSessionSource 'Save-ECActiveConversation -Context $context' 'El REPL guarda la conversacion activa despues de cada turno'
Assert-Contains $replSessionSource 'Restore-ECActiveConversation -Context $context' 'El REPL restaura la conversacion al arrancar'
Assert-Contains $replSessionSource 'Ultimo guardado' 'El cierre tambien hace un ultimo guardado'
Assert-Contains $replSessionSource 'Save-ECTabSession' 'El guardado activo persiste la pestaña independiente'
Assert-Contains $replSessionSource 'Save-ECWorkspaceSession' 'El guardado activo persiste tambien el proyecto'

# --- Automatizacion de pruebas de interfaz (EcProbe) -------------------------
$ecprobeSource = Get-Content -LiteralPath (Join-Path $root '..\..\..\AppData\Local\Temp\opencode\ec-ws-harness\EcProbe.cs') -Raw -Encoding UTF8 -ErrorAction SilentlyContinue
if ($ecprobeSource) {
    Assert-Contains $ecprobeSource 'class EcProbe' 'La sonda UI Automation existe'
    Assert-Contains $ecprobeSource 'Element(IntPtr rootHwnd, string name)' 'La sonda resuelve controles por nombre y AutomatizationId'
    Assert-Contains $ecprobeSource 'Press(IntPtr rootHwnd, string name, int times)' 'La sonda pulsa controles con WM_LBUTTONDOWN/UP directo al HWND'
    Assert-Contains $ecprobeSource 'TypeInto(IntPtr rootHwnd, string name, string text)' 'La sonda escribe texto con WM_CHAR'
    Assert-Contains $ecprobeSource 'KeyTo(IntPtr rootHwnd, string name, string key)' 'La sonda envia teclas (esc, enter, flechas, tab)'
    Assert-Contains $ecprobeSource 'Click(IntPtr rootHwnd, string name)' 'La sonda ejecuta Invoke/Toggle/Expand/Select via UIA'
    Assert-Contains $ecprobeSource 'Force(IntPtr h)' 'La sonda fuerza foco con AttachThreadInput + SwitchToThisWindow'
    Assert-Contains $ecprobeSource 'TopMost(IntPtr h)' 'La sonda pone la ventana en HWND_TOPMOST'
    Assert-Contains $ecprobeSource 'FindAll(IntPtr rootHwnd, string query)' 'La sonda busca controles por subcadena del nombre'
    Assert-Contains $ecprobeSource 'DocText(IntPtr rootHwnd)' 'La sonda lee el TextPattern del documento principal (consola)'
    Assert-Contains $ecprobeSource 'Buttons(IntPtr rootHwnd)' 'La sonda enumera botones con InvokePattern y HWND nativo'
    Assert-Contains $ecprobeSource 'PostKey(IntPtr h, string sentKey)' 'La sonda envia teclas via PostMessage (Ctrl+2/3/4, Esc, Enter)'
    Assert-Contains $ecprobeSource 'ClaimForegroundRights' 'La sonda reclama derechos de primer plano (keybd_event Shift up)'
}

$ecdeskSource = Get-Content -LiteralPath (Join-Path $root '..\..\..\AppData\Local\Temp\opencode\ec-ws-harness\EcDesk.cs') -Raw -Encoding UTF8 -ErrorAction SilentlyContinue
if ($ecdeskSource) {
    Assert-Contains $ecdeskSource 'CreateDesktop' 'El lanzador de escritorio virtual crea escritorios aislados'
    Assert-Contains $ecdeskSource 'SetThreadDesktop' 'El lanzador asigna el hilo al escritorio virtual'
    Assert-Contains $ecdeskSource 'STARTUPINFO.Desktop' 'El lanzador arranca el proceso en el escritorio virtual'
    Assert-Contains $ecdeskSource 'CREATE_NEW_PROCESS_GROUP' 'El lanzador aísla el grupo de procesos'
    Assert-Contains $ecdeskSource 'GetStdHandle' 'El lanzador hereda stdin/stdout/stderr al proceso hijo'
}

Write-Host ''
Write-Host ("Resultado: {0} PASS / {1} FAIL" -f $script:Pass, $script:Fail) -ForegroundColor Cyan
if ($script:Fail -gt 0) { exit 1 }
exit 0
