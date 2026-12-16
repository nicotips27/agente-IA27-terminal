# EC.Provider.psm1 - Ciclo de vida de llama-server, proveedores API y chat compatible OpenAI.
# Codigo ASCII para compatibilidad con Windows PowerShell 5.1.

$script:Provider = $null

function Start-ECProvider {
    param(
        [object]$Config = (Get-ECConfig),
        [string]$ModelPath
    )

    $model = $ModelPath
    if (-not $model) { $model = $Config.provider.model }
    $modelFull = Resolve-ECPath $model
    $exeFull = Resolve-ECPath $Config.provider.exe

    if (-not (Test-Path -LiteralPath $modelFull)) {
        throw "Modelo no encontrado: $modelFull Ejecuta scripts/Install-EC.ps1"
    }
    if (-not (Test-Path -LiteralPath $exeFull)) {
        throw "llama-server no encontrado: $exeFull Ejecuta scripts/Install-EC.ps1"
    }

    if ($script:Provider -and $script:Provider.Process -and -not $script:Provider.Process.HasExited) {
        Stop-ECProvider
    }

    # No reutilizar accidentalmente un servidor que ya ocupe el puerto configurado.
    $portProbe = New-Object System.Net.Sockets.TcpClient
    try {
        $probeTask = $portProbe.ConnectAsync($Config.provider.host, [int]$Config.provider.port)
        if ($probeTask.Wait(300) -and $portProbe.Connected) {
            throw "El puerto $($Config.provider.port) ya esta ocupado. Cierre el proceso anterior o cambie provider.port."
        }
    }
    catch [System.Net.Sockets.SocketException] { }
    finally { try { $portProbe.Close() } catch { } }

    $arguments = '-m "{0}" --host {1} --port {2} -c {3} -ngl {4} --alias "{5}"' -f @(
        $modelFull,
        $Config.provider.host,
        $Config.provider.port,
        $Config.provider.ctx,
        $Config.provider.gpuLayers,
        $Config.provider.alias
    )
    if ([int]$Config.provider.threads -gt 0) {
        $arguments += ' -t ' + $Config.provider.threads
    }
    if (@($Config.provider.extraArgs).Count -gt 0) {
        $arguments += ' ' + (@($Config.provider.extraArgs) -join ' ')
    }

    $startInfo = New-Object System.Diagnostics.ProcessStartInfo
    $startInfo.FileName = $exeFull
    $startInfo.Arguments = $arguments
    $startInfo.WorkingDirectory = Split-Path -Parent $exeFull
    $startInfo.UseShellExecute = $false
    $startInfo.CreateNoWindow = $true
    $startInfo.WindowStyle = [System.Diagnostics.ProcessWindowStyle]::Hidden

    $process = [System.Diagnostics.Process]::Start($startInfo)
    $baseUrl = 'http://{0}:{1}' -f $Config.provider.host, $Config.provider.port
    $deadline = (Get-Date).AddSeconds([int]$Config.provider.startupTimeoutSec)
    $ready = $false

    while ((Get-Date) -lt $deadline) {
        if ($process.HasExited) {
            throw "llama-server termino inesperadamente (codigo $($process.ExitCode)). Revisa el modelo y la VRAM."
        }
        try {
            $health = Invoke-RestMethod -Uri "$baseUrl/health" -TimeoutSec 2 -ErrorAction Stop
            if ($health.status -eq 'ok') { $ready = $true; break }
        }
        catch { }
        Start-Sleep -Milliseconds 700
    }

    if (-not $ready) {
        if (-not $process.HasExited) { $process.Kill() }
        throw "Timeout esperando a llama-server en $baseUrl"
    }

    $script:Provider = @{
        Process  = $process
        ProcessId = $process.Id
        Model    = $modelFull
        Host     = $Config.provider.host
        Port     = $Config.provider.port
        BaseUrl  = $baseUrl
        Alias    = $Config.provider.alias
    }
    return (Get-ECProviderStatus)
}

function Stop-ECProvider {
    if ($script:Provider -and $script:Provider.Process) {
        $process = $script:Provider.Process
        try {
            if (-not $process.HasExited) {
                $process.Kill()
                [void]$process.WaitForExit(5000)
            }
        }
        catch { }
        try { $process.Dispose() } catch { }
    }
    $script:Provider = $null
}

function Set-ECProviderModel {
    param([string]$ModelPath, [object]$Config = (Get-ECConfig))
    Stop-ECProvider
    return (Start-ECProvider -Config $Config -ModelPath $ModelPath)
}

function Get-ECApiProviders {
    param([object]$Config = (Get-ECConfig))
    $list = New-Object System.Collections.ArrayList
    foreach ($entry in @($Config.apiProviders)) {
        if (-not $entry -or [string]::IsNullOrWhiteSpace([string]$entry.id)) { continue }
        $models = New-Object System.Collections.ArrayList
        foreach ($model in @($entry.models)) {
            if (-not $model -or [string]::IsNullOrWhiteSpace([string]$model.id)) { continue }
            [void]$models.Add([pscustomobject]@{
                Id        = [string]$model.id
                Name      = if ($model.name) { [string]$model.name } else { [string]$model.id }
                Context   = if ($model.context) { [int]$model.context } else { 8192 }
                Tools     = if ($null -ne $model.tools) { [bool]$model.tools } else { $true }
                License   = if ($model.license) { [string]$model.license } else { 'revisar terminos del proveedor' }
            })
        }
        [void]$list.Add([pscustomobject]@{
            Id        = [string]$entry.id
            Name      = if ($entry.name) { [string]$entry.name } else { [string]$entry.id }
            BaseUrl   = [string]$entry.baseUrl
            ApiKeyEnv = [string]$entry.apiKeyEnv
            Models    = @($models)
        })
    }
    return @($list)
}

function Get-ECApiProvider {
    param(
        [string]$ProviderId = '',
        [object]$Config = (Get-ECConfig)
    )

    $id = $ProviderId
    if ([string]::IsNullOrWhiteSpace($id)) { $id = [string]$Config.provider.api }
    if ([string]::IsNullOrWhiteSpace($id)) { return $null }
    $match = @(Get-ECApiProviders -Config $Config | Where-Object { $_.Id -ieq $id })
    if ($match.Count -gt 0) { return $match[0] }
    return $null
}

function Resolve-ECApiModel {
    param(
        [string]$Selection,
        [object]$Config = (Get-ECConfig)
    )

    if ([string]::IsNullOrWhiteSpace($Selection)) { return $null }
    $value = $Selection.Trim()
    foreach ($provider in @(Get-ECApiProviders -Config $Config)) {
        $prefix = $provider.Id + '/'
        foreach ($model in @($provider.Models)) {
            $full = $prefix + $model.Id
            if ($full -ieq $value -or $model.Id -ieq $value) {
                return [pscustomobject]@{
                    Id         = $full
                    Provider   = $provider
                    Model      = $model
                    Name       = $model.Name
                    Context    = $model.Context
                    Tools      = $model.Tools
                    License    = $model.License
                    ApiKeyEnv  = $provider.ApiKeyEnv
                    BaseUrl    = $provider.BaseUrl
                }
            }
        }
    }
    return $null
}

function Get-ECApiKey {
    param([string]$ApiKeyEnv = '')
    if ([string]::IsNullOrWhiteSpace($ApiKeyEnv)) { return '' }

    # La GUI guarda la clave en el perfil del usuario de Windows. Se consulta el
    # usuario, luego la sesion y por ultimo el equipo, para que el worker vea la
    # clave nueva aunque ya estuviera iniciado cuando el usuario la pego.
    foreach ($scope in @('User', 'Process', 'Machine')) {
        try {
            $value = [Environment]::GetEnvironmentVariable($ApiKeyEnv, $scope)
            if (-not [string]::IsNullOrWhiteSpace($value)) { return $value.Trim() }
        }
        catch { }
    }
    return ''
}

function Test-ECApiKeyAvailable {
    param(
        [string]$ApiKeyEnv = 'OPENROUTER_API_KEY',
        [object]$Config = (Get-ECConfig)
    )
    if ([string]::IsNullOrWhiteSpace($ApiKeyEnv)) { return $false }
    return (-not [string]::IsNullOrWhiteSpace((Get-ECApiKey -ApiKeyEnv $ApiKeyEnv)))
}

function Test-ECDefaultApiModelUsable {
    <#
        Indica si el modelo remoto configurado como predeterminado sigue existiendo.
        Si el usuario borro ese modelo desde la GUI, el worker tiene que caer al
        modelo local en vez de arrancar con una referencia rota.
    #>
    param([object]$Config = (Get-ECConfig))

    if (-not $Config -or -not $Config.provider) { return $false }
    if (-not ([string]$Config.provider.mode -ieq 'api')) { return $false }
    $apiId = [string]$Config.provider.apiModel
    if ([string]::IsNullOrWhiteSpace($apiId)) { return $false }
    return ($null -ne (Resolve-ECApiModel -Selection $apiId -Config $Config))
}

function Get-ECProviderStatus {
    if ($script:Provider -and $script:Provider.Process -and -not $script:Provider.Process.HasExited) {
        return [pscustomobject]@{
            Kind      = 'local'
            Running   = $true
            ProcessId = $script:Provider.ProcessId
            Model     = $script:Provider.Model
            Url       = $script:Provider.BaseUrl
            Alias     = $script:Provider.Alias
            ApiKeyEnv = ''
        }
    }
    return [pscustomobject]@{ Running = $false; ProcessId = 0; Model = ''; Url = ''; Alias = '' }
}

function Invoke-ECChat {
    param(
        [object[]]$Messages,
        [object]$Config = (Get-ECConfig),
        [scriptblock]$OnToken
    )

    # La inferencia puede ser local (llama-server) o remota (API compatible OpenAI).
    $configProvider = $null
    if ($Config -and $Config.PSObject.Properties['provider']) { $configProvider = $Config.provider }
    $mode = 'local'
    if ($configProvider -and $configProvider.mode) { $mode = [string]$configProvider.mode }
    if ($mode -ieq 'api') { return (Invoke-ECApiChat -Messages $Messages -Config $Config -OnToken $OnToken) }

    $provider = $script:Provider
    if (-not $provider -or -not $provider.Process -or $provider.Process.HasExited) {
        throw 'El proveedor local no esta activo. Ejecuta Start-ECProvider.'
    }

    $body = [pscustomobject]@{
        model       = $provider.Alias
        messages    = @($Messages)
        temperature = [double]$Config.generation.temperature
        top_p       = [double]$Config.generation.topP
        max_tokens  = [int]$Config.generation.maxTokens
        stream      = $true
    }
    $json = $body | ConvertTo-Json -Depth 25 -Compress
    $payload = [System.Text.Encoding]::UTF8.GetBytes($json)
    $url = "$($provider.BaseUrl)/v1/chat/completions"

    $request = [System.Net.HttpWebRequest]::Create($url)
    $request.Method = 'POST'
    $request.ContentType = 'application/json'
    $request.Accept = 'text/event-stream'
    $request.Timeout = [int]$Config.generation.requestTimeoutSec * 1000
    $request.ReadWriteTimeout = [int]$Config.generation.requestTimeoutSec * 1000
    $request.ContentLength = $payload.Length

    $text = New-Object System.Text.StringBuilder
    $toolCalls = @{}
    $usage = $null
    $response = $null
    $reader = $null

    try {
        $requestStream = $request.GetRequestStream()
        $requestStream.Write($payload, 0, $payload.Length)
        $requestStream.Close()

        $response = $request.GetResponse()
        $reader = New-Object System.IO.StreamReader($response.GetResponseStream(), [System.Text.Encoding]::UTF8)

        while ($null -ne ($line = $reader.ReadLine())) {
            if ((Get-ECRuntime 'CancelGeneration') -eq $true) { break }
            if (-not $line.StartsWith('data:')) { continue }
            $data = $line.Substring(5).Trim()
            if ($data -eq '[DONE]') { break }
            if ([string]::IsNullOrWhiteSpace($data)) { continue }

            try { $chunk = $data | ConvertFrom-Json } catch { continue }
            if ($chunk.usage) { $usage = $chunk.usage }
            if (@($chunk.choices).Count -eq 0) { continue }

            $delta = $chunk.choices[0].delta
            if ($delta -and $delta.content) {
                [void]$text.Append($delta.content)
                if ($OnToken) { & $OnToken ([string]$delta.content) }
            }
            if ($delta -and $delta.tool_calls) {
                foreach ($call in $delta.tool_calls) {
                    $index = [string]$call.index
                    if (-not $toolCalls.ContainsKey($index)) {
                        $toolCalls[$index] = [pscustomobject]@{ id = ''; name = ''; arguments = '' }
                    }
                    if ($call.id) {
                        $toolCalls[$index] = [pscustomobject]@{
                            id = [string]$call.id; name = $toolCalls[$index].name; arguments = $toolCalls[$index].arguments
                        }
                    }
                    if ($call.function.name) {
                        $toolCalls[$index] = [pscustomobject]@{
                            id = $toolCalls[$index].id; name = [string]$call.function.name; arguments = $toolCalls[$index].arguments
                        }
                    }
                    if ($call.function.arguments) {
                        $toolCalls[$index] = [pscustomobject]@{
                            id = $toolCalls[$index].id; name = $toolCalls[$index].name; arguments = ($toolCalls[$index].arguments + [string]$call.function.arguments)
                        }
                    }
                }
            }
        }
    }
    catch [System.Net.WebException] {
        $detail = $_.Exception.Message
        try {
            if ($_.Exception.Response) {
                $errorReader = New-Object System.IO.StreamReader($_.Exception.Response.GetResponseStream())
                $detail = $errorReader.ReadToEnd()
                $errorReader.Close()
            }
        }
        catch { }
        throw "Error del proveedor local: $detail"
    }
    finally {
        if ($reader) { $reader.Close() }
        if ($response) { $response.Close() }
    }

    return (ConvertTo-ECChatResult -Text $text.ToString() -ToolCalls $toolCalls -Usage $usage)
}

function Invoke-ECApiChat {
    param(
        [object[]]$Messages,
        [object]$Config = (Get-ECConfig),
        [scriptblock]$OnToken
    )

    $apiModel = [string]$Config.provider.apiModel
    $provider = Get-ECApiProvider -Config $Config
    if (-not $provider) {
        throw "El proveedor API '$(  [string]$Config.provider.api)' no esta definido en config/apiProviders."
    }
    $model = Resolve-ECApiModel -Selection $apiModel -Config $Config
    if (-not $model) { throw "Modelo API no encontrado: $apiModel" }
    if (-not (Test-ECApiKeyAvailable -ApiKeyEnv $provider.ApiKeyEnv -Config $Config)) {
        throw "Falta la clave de API: define la variable de entorno $($provider.ApiKeyEnv) y reinicia la sesion."
    }

    $body = [pscustomobject]@{
        model       = $model.Model.Id
        messages    = @($Messages)
        temperature = [double]$Config.generation.temperature
        top_p       = [double]$Config.generation.topP
        max_tokens  = [int]$Config.generation.maxTokens
        stream      = $true
    }
    $json = $body | ConvertTo-Json -Depth 25 -Compress
    $payload = [System.Text.Encoding]::UTF8.GetBytes($json)

    $baseUrl = $provider.BaseUrl.TrimEnd('/')
    $url = "$baseUrl/chat/completions"

    $request = [System.Net.HttpWebRequest]::Create($url)
    $request.Method = 'POST'
    $request.ContentType = 'application/json'
    $request.Accept = 'text/event-stream'
    $request.Timeout = [int]$Config.generation.requestTimeoutSec * 1000
    $request.ReadWriteTimeout = [int]$Config.generation.requestTimeoutSec * 1000
    $request.ContentLength = $payload.Length
    $apiKey = Get-ECApiKey -ApiKeyEnv $provider.ApiKeyEnv
    [void]$request.Headers.Add('Authorization', "Bearer $apiKey")
    if ($provider.Id -ieq 'openrouter') {
        [void]$request.Headers.Add('HTTP-Referer', 'https://github.com/nicotips27/agente-IA27-terminal')
        [void]$request.Headers.Add('X-Title', 'EC CLI')
    }

    $text = New-Object System.Text.StringBuilder
    $toolCalls = @{}
    $usage = $null
    $response = $null
    $reader = $null

    try {
        $requestStream = $request.GetRequestStream()
        $requestStream.Write($payload, 0, $payload.Length)
        $requestStream.Close()

        $response = $request.GetResponse()
        $reader = New-Object System.IO.StreamReader($response.GetResponseStream(), [System.Text.Encoding]::UTF8)

        while ($null -ne ($line = $reader.ReadLine())) {
            if ((Get-ECRuntime 'CancelGeneration') -eq $true) { break }
            if (-not $line.StartsWith('data:')) { continue }
            $data = $line.Substring(5).Trim()
            if ($data -eq '[DONE]') { break }
            if ([string]::IsNullOrWhiteSpace($data)) { continue }

            try { $chunk = $data | ConvertFrom-Json } catch { continue }
            if ($chunk.usage) { $usage = $chunk.usage }
            if ($chunk.error) { throw ("El proveedor devolvio un error: " + ($chunk.error | ConvertTo-Json -Compress)) }
            if (@($chunk.choices).Count -eq 0) { continue }

            $delta = $chunk.choices[0].delta
            if ($delta -and $delta.content) {
                [void]$text.Append($delta.content)
                if ($OnToken) { & $OnToken ([string]$delta.content) }
            }
            if ($delta -and $delta.tool_calls) {
                foreach ($call in $delta.tool_calls) {
                    $index = [string]$call.index
                    if (-not $toolCalls.ContainsKey($index)) {
                        $toolCalls[$index] = [pscustomobject]@{ id = ''; name = ''; arguments = '' }
                    }
                    if ($call.id) {
                        $toolCalls[$index] = [pscustomobject]@{
                            id = [string]$call.id; name = $toolCalls[$index].name; arguments = $toolCalls[$index].arguments
                        }
                    }
                    if ($call.function.name) {
                        $toolCalls[$index] = [pscustomobject]@{
                            id = $toolCalls[$index].id; name = [string]$call.function.name; arguments = $toolCalls[$index].arguments
                        }
                    }
                    if ($call.function.arguments) {
                        $toolCalls[$index] = [pscustomobject]@{
                            id = $toolCalls[$index].id; name = $toolCalls[$index].name; arguments = ($toolCalls[$index].arguments + [string]$call.function.arguments)
                        }
                    }
                }
            }
        }
    }
    catch [System.Net.WebException] {
        $detail = $_.Exception.Message
        try {
            if ($_.Exception.Response) {
                $errorReader = New-Object System.IO.StreamReader($_.Exception.Response.GetResponseStream())
                $detail = $errorReader.ReadToEnd()
                $errorReader.Close()
            }
        }
        catch { }
        throw "Error del proveedor API ($($provider.Name)): $detail"
    }
    finally {
        if ($reader) { $reader.Close() }
        if ($response) { $response.Close() }
    }

    return (ConvertTo-ECChatResult -Text $text.ToString() -ToolCalls $toolCalls -Usage $usage)
}

function ConvertTo-ECChatResult {
    param(
        [string]$Text,
        [object]$ToolCalls,
        [object]$Usage
    )

    $calls = @()
    foreach ($key in @($ToolCalls.Keys)) {
        $item = $ToolCalls[$key]
        $arguments = @{}
        if (-not [string]::IsNullOrWhiteSpace($item.arguments)) {
            try { $arguments = ConvertTo-ECHashtable ($item.arguments | ConvertFrom-Json) } catch { $arguments = @{ raw = $item.arguments } }
        }
        $calls += [pscustomobject]@{ name = $item.name; arguments = $arguments }
    }

    return [pscustomobject]@{
        Text      = $Text
        ToolCalls = @($calls)
        Usage     = $Usage
    }
}

function Set-ECApiModel {
    param(
        [string]$ModelId,
        [object]$Config = (Get-ECConfig)
    )

    if ([string]::IsNullOrWhiteSpace($ModelId)) { throw 'Indica el modelo API (provider/model).' }
    $model = Resolve-ECApiModel -Selection $ModelId -Config $Config
    if (-not $model) { throw "Modelo API no encontrado: $ModelId" }

    Stop-ECProvider
    $Config.provider.mode = 'api'
    $Config.provider.api = $model.Provider.Id
    $Config.provider.apiModel = $model.Id
    $Config.provider.ctx = [int]$model.Model.Context

    Set-ECRuntime @{ ModelId = $model.Id; ProviderKind = 'api' }
    Add-ECRecentModel -Id $model.Id
    Write-ECAudit -Action 'model.change' -Target $model.Id -Decision 'allow' -Details ('api:' + $model.Provider.Id)
    return $model
}

function Set-ECLocalModel {
    param(
        [string]$ModelPath,
        [object]$Config = (Get-ECConfig)
    )

    if ([string]::IsNullOrWhiteSpace($ModelPath)) { throw 'Indica la ruta del modelo local.' }
    Stop-ECProvider
    $Config.provider.mode = 'local'
    $Config.provider.apiModel = ''
    $Config.provider.model = $ModelPath
    Set-ECRuntime @{ ProviderKind = 'local' }
    return (Start-ECProvider -Config $Config -ModelPath $ModelPath)
}

function Test-ECProviderConnectivity {
    param(
        [string]$ProviderId = '',
        [object]$Config = (Get-ECConfig)
    )

    $results = @()
    $testMessage = @{ role = 'user'; content = 'ok' }

    foreach ($provider in @(Get-ECApiProviders -Config $Config)) {
        if ($ProviderId -and ($provider.Id -ine $ProviderId)) { continue }

        $hasKey = Test-ECApiKeyAvailable -ApiKeyEnv $provider.ApiKeyEnv -Config $Config
        $keyStatus = if ($hasKey) { 'present' } else { 'missing' }

        $modelTests = @()
        $testModels = $provider.Models | Select-Object -First 3

        foreach ($model in $testModels) {
            $statusCode = 'N/A'
            $isAvailable = $false

            try {
                $body = [pscustomobject]@{
                    model       = "$($provider.Id)/$($model.Id)"
                    messages    = @($testMessage)
                    max_tokens  = 4
                    temperature = 0
                }
                $json = $body | ConvertTo-Json -Depth 10 -Compress
                $payload = [System.Text.Encoding]::UTF8.GetBytes($json)

                $request = [System.Net.HttpWebRequest]::Create("$($provider.BaseUrl)/chat/completions")
                $request.Method = 'POST'
                $request.ContentType = 'application/json'
                $request.ContentLength = $payload.Length
                $request.Timeout = 15000

                if ($provider.Id -ieq 'openrouter') {
                    [void]$request.Headers.Add('HTTP-Referer', 'https://github.com/nicotips27/agente-IA27-terminal')
                    [void]$request.Headers.Add('X-Title', 'EC CLI')
                }

                if ($hasKey) {
                    $key = Get-ECApiKey -ApiKeyEnv $provider.ApiKeyEnv
                    [void]$request.Headers.Add('Authorization', "Bearer $key")
                }

                $bytes = [System.Text.Encoding]::UTF8.GetBytes($json)
                $request.ContentLength = $bytes.Length
                $stream = $request.GetRequestStream()
                $stream.Write($bytes, 0, $bytes.Length)
                $stream.Close()

                try {
                    $response = $request.GetResponse()
                    $reader = New-Object System.IO.StreamReader($response.GetResponseStream())
                    $content = $reader.ReadToEnd()
                    $response.Close()

                    $statusCode = $response.StatusCode
                    if ($statusCode -eq 200) {
                        $j = $content | ConvertFrom-Json -ErrorAction SilentlyContinue
                        if ($j.choices -and $j.choices[0].message) {
                            $isAvailable = $true
                        }
                    }
                }
                catch [System.Net.WebException] {
                    if ($_.Exception.Response) {
                        $statusCode = [int]$_.Exception.Response.StatusCode
                    }
                }
            }
            catch { }

            $modelTests += [pscustomobject]@{
                Model       = $model.Id
                StatusCode  = $statusCode
                Available   = $isAvailable
            }
        }

        $results += [pscustomobject]@{
            Provider    = $provider.Id
            Name        = $provider.Name
            BaseUrl     = $provider.BaseUrl
            ApiKeyEnv   = $provider.ApiKeyEnv
            KeyStatus   = $keyStatus
            Models      = $modelTests
        }
    }

    return @($results)
}

Export-ModuleMember -Function @(
    'Start-ECProvider', 'Stop-ECProvider', 'Set-ECProviderModel', 'Set-ECLocalModel',
    'Get-ECProviderStatus', 'Invoke-ECChat',
    'Get-ECApiProviders', 'Get-ECApiProvider', 'Resolve-ECApiModel',
    'Get-ECApiKey', 'Test-ECApiKeyAvailable', 'Set-ECApiModel',
    'Test-ECDefaultApiModelUsable', 'Test-ECProviderConnectivity'
)
