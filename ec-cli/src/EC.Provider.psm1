# EC.Provider.psm1 - Ciclo de vida de llama-server y chat compatible OpenAI.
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

function Get-ECProviderStatus {
    if (-not $script:Provider) {
        return [pscustomobject]@{ Running = $false; ProcessId = 0; Model = ''; Url = ''; Alias = '' }
    }
    return [pscustomobject]@{
        Running = (-not $script:Provider.Process.HasExited)
        ProcessId = $script:Provider.ProcessId
        Model   = $script:Provider.Model
        Url     = $script:Provider.BaseUrl
        Alias   = $script:Provider.Alias
    }
}

function Invoke-ECChat {
    param(
        [object[]]$Messages,
        [object]$Config = (Get-ECConfig),
        [scriptblock]$OnToken
    )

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
                        $toolCalls[$index] = [pscustomobject]@{
                            id        = ''
                            name      = ''
                            arguments = ''
                        }
                    }
                    if ($call.id) { $toolCalls[$index] = [pscustomobject]@{
                        id = [string]$call.id; name = $toolCalls[$index].name; arguments = $toolCalls[$index].arguments
                    } }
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

    $calls = @()
    foreach ($key in $toolCalls.Keys) {
        $item = $toolCalls[$key]
        $arguments = @{}
        if (-not [string]::IsNullOrWhiteSpace($item.arguments)) {
            try { $arguments = ConvertTo-ECHashtable ($item.arguments | ConvertFrom-Json) } catch { $arguments = @{ raw = $item.arguments } }
        }
        $calls += [pscustomobject]@{ name = $item.name; arguments = $arguments }
    }

    return [pscustomobject]@{
        Text      = $text.ToString()
        ToolCalls = @($calls)
        Usage     = $usage
    }
}

Export-ModuleMember -Function @(
    'Start-ECProvider', 'Stop-ECProvider', 'Set-ECProviderModel',
    'Get-ECProviderStatus', 'Invoke-ECChat'
)
