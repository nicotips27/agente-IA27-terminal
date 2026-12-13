# EC.Bridge.psm1 - Puente JSON para la interfaz grafica WinForms.
# Codigo ASCII para compatibilidad con Windows PowerShell 5.1.

$script:GuiProtocolVersion = 1
$script:GuiMaxMessageChars = 1048576

function Get-ECGuiNonce {
    return [string](Get-ECRuntime 'GuiNonce')
}

function Start-ECGuiBridge {
    param(
        [Parameter(Mandatory = $true)][string]$PipeName,
        [string]$Nonce = ''
    )

    if (-not $Nonce) { $Nonce = [string]$env:EC_GUI_NONCE }
    if ([string]::IsNullOrWhiteSpace($Nonce)) {
        throw 'Falta el nonce de la sesion grafica.'
    }

    $pipe = New-Object System.IO.Pipes.NamedPipeClientStream -ArgumentList '.', $PipeName, ([System.IO.Pipes.PipeDirection]::InOut), ([System.IO.Pipes.PipeOptions]::None)
    $pipe.Connect(15000)

    $encoding = New-Object System.Text.UTF8Encoding($false)
    $reader = New-Object System.IO.StreamReader -ArgumentList $pipe, $encoding, $false, 4096, $true
    $writer = New-Object System.IO.StreamWriter -ArgumentList $pipe, $encoding, 4096, $true
    $writer.AutoFlush = $true
    $writer.NewLine = "`n"

    Set-ECRuntime @{
        GuiPipeName         = $PipeName
        GuiNonce            = $Nonce
        GuiPipe             = $pipe
        GuiReader           = $reader
        GuiWriter           = $writer
        ConfirmationHandler = { param($Message) Invoke-ECGuiConfirmation -Message $Message }
        SelectionHandler    = { param($Title, $Items, $AllowCustom, $Kind) Invoke-ECGuiSelection -Title $Title -Items $Items -AllowCustom:([bool]$AllowCustom) -Kind ([string]$Kind) }
        PromptHandler       = { param($Message) Invoke-ECGuiPrompt -Message $Message }
        OutputHandler       = { param($Payload) Write-ECGuiOutput -Payload $Payload }
    }

    [void](Write-ECGuiEvent @{
        type = 'hello'
        pid  = $PID
    })
    return $pipe
}

function Write-ECGuiEvent {
    param([Parameter(Mandatory = $true)][hashtable]$Event)

    $writer = Get-ECRuntime 'GuiWriter'
    if (-not $writer) { return $false }
    try {
        $payload = @{}
        foreach ($key in $Event.Keys) { $payload[$key] = $Event[$key] }
        $payload['v'] = $script:GuiProtocolVersion
        $payload['nonce'] = (Get-ECGuiNonce)
        if (-not $payload.ContainsKey('timestamp')) {
            $payload['timestamp'] = (Get-Date).ToString('o')
        }
        $json = $payload | ConvertTo-Json -Compress -Depth 20
        $writer.WriteLine($json)
        $writer.Flush()
        return $true
    }
    catch {
        return $false
    }
}

function Read-ECGuiMessage {
    $reader = Get-ECRuntime 'GuiReader'
    if (-not $reader) { return $null }

    while ($true) {
        $line = $reader.ReadLine()
        if ($null -eq $line) { return $null }
        if ($line.Length -gt $script:GuiMaxMessageChars) {
            throw 'El mensaje GUI supera el limite permitido.'
        }
        if ([string]::IsNullOrWhiteSpace($line)) { continue }

        try {
            $message = $line | ConvertFrom-Json
        }
        catch {
            throw "Mensaje GUI invalido: $($_.Exception.Message)"
        }

        if ([int]$message.v -ne $script:GuiProtocolVersion) {
            throw "Version de protocolo GUI no admitida: $($message.v)"
        }
        $expectedNonce = Get-ECGuiNonce
        if ([string]$message.nonce -ne $expectedNonce) {
            throw 'Nonce de protocolo GUI invalido.'
        }
        return $message
    }
}

function Read-ECGuiCommand {
    while ($true) {
        $message = Read-ECGuiMessage
        if ($null -eq $message) { return $null }
        $type = [string]$message.type
        if ($type -eq 'command') { return [string]$message.text }
        if ($type -eq 'cancel') { return '__EC_CANCEL__' }
        if ($type -eq 'close') { return $null }
        if ($type -eq 'ping') {
            [void](Write-ECGuiEvent @{ type = 'pong' })
        }
    }
}

function Wait-ECGuiResponse {
    param([string]$Id)

    while ($true) {
        $message = Read-ECGuiMessage
        if ($null -eq $message) { return $null }
        if ([string]$message.type -ne 'answer') { continue }
        if ($Id -and [string]$message.id -ne $Id) { continue }
        return $message
    }
}

function Invoke-ECGuiConfirmation {
    param([string]$Message)

    $id = [guid]::NewGuid().ToString('N')
    [void](Write-ECGuiEvent @{
        type    = 'confirm'
        id      = $id
        kind    = 'action'
        message = $Message
        default = 'no'
    })
    $response = Wait-ECGuiResponse -Id $id
    if (-not $response) { return $false }
    return ([string]$response.value -match '^(s|si|y|yes|true|1)$')
}

function Get-ECGuiOptionValue {
    param([object]$Item, [int]$Index)

    if ($null -eq $Item) { return [string]$Index }
    if ($Item.Value -is [string]) { return [string]$Item.Value }
    if ($Item.Value) {
        foreach ($property in @('Id', 'id', 'Path', 'path', 'Name', 'name')) {
            if ($Item.Value.PSObject.Properties[$property]) {
                $value = [string]$Item.Value.PSObject.Properties[$property].Value
                if ($value) { return $value }
            }
        }
    }
    return [string]$Index
}

function Invoke-ECGuiSelection {
    param(
        [string]$Title,
        [object[]]$Items,
        [switch]$AllowCustom,
        [string]$Kind = 'generic'
    )

    $options = @()
    for ($index = 0; $index -lt $Items.Count; $index++) {
        $item = $Items[$index]
        $options += [pscustomobject]@{
            label       = [string]$item.Label
            description = [string]$item.Description
            group       = [string]$item.Group
            marker      = [string]$item.Marker
            value       = (Get-ECGuiOptionValue -Item $item -Index $index)
        }
    }

    $id = [guid]::NewGuid().ToString('N')
    [void](Write-ECGuiEvent @{ type = 'select'; id = $id; title = $Title; kind = $Kind; options = @($options) })
    $response = Wait-ECGuiResponse -Id $id
    if (-not $response) { return $null }

    $selectedValue = [string]$response.value
    $isCustom = $false
    if ($response.PSObject.Properties['custom']) { $isCustom = [bool]$response.custom }

    # La GUI puede devolver un valor libre (ruta escrita a mano o elegida con el
    # explorador de carpetas). Se acepta tal cual, sin depender de la lista.
    if ($AllowCustom -and $isCustom -and -not [string]::IsNullOrWhiteSpace($selectedValue)) {
        return [pscustomobject]@{
            Value       = $selectedValue
            Label       = $selectedValue
            Description = $selectedValue
            Group       = 'Personalizado'
            Marker      = ' '
            SearchText  = $selectedValue
        }
    }

    for ($index = 0; $index -lt $Items.Count; $index++) {
        if ((Get-ECGuiOptionValue -Item $Items[$index] -Index $index) -eq $selectedValue) {
            return $Items[$index]
        }
    }
    return $null
}

function Invoke-ECGuiPrompt {
    param([string]$Message)

    $id = [guid]::NewGuid().ToString('N')
    [void](Write-ECGuiEvent @{ type = 'prompt'; id = $id; message = $Message })
    $response = Wait-ECGuiResponse -Id $id
    if (-not $response) { return '' }
    return [string]$response.value
}

function Write-ECGuiOutput {
    param([hashtable]$Payload)

    $text = [string]$Payload.text
    $color = [string]$Payload.color
    if (-not $color) { $color = 'Gray' }
    $newline = [bool]$Payload.newline
    [void](Write-ECGuiEvent @{
        type    = 'output'
        text    = $text
        color   = $color
        newline = $newline
    })
}

function Write-ECGuiClear {
    [void](Write-ECGuiEvent @{ type = 'clear' })
}

function Write-ECGuiState {
    param(
        [string]$Agent,
        [string]$Model,
        [string]$Workspace,
        [string]$Network = 'UNKNOWN',
        [string]$Web = 'OFF',
        [string]$ProviderKind = 'local',
        [bool]$ApiKeyReady = $true,
        [int]$ProviderPid = 0,
        [int]$MaxTabs = 1,
        [string]$ActiveTabId = ''
    )

    [void](Write-ECGuiEvent @{
        type        = 'state'
        agent       = $Agent
        model       = $Model
        workspace   = $Workspace
        network     = $Network
        web         = $Web
        providerKind = $ProviderKind
        apiKeyReady = $ApiKeyReady
        providerPid = $ProviderPid
        maxTabs     = $MaxTabs
        activeTabId = $ActiveTabId
    })
}

function Write-ECGuiIdle {
    [void](Write-ECGuiEvent @{ type = 'idle' })
}

function Stop-ECGuiBridge {
    $writer = Get-ECRuntime 'GuiWriter'
    if ($writer) { try { $writer.Dispose() } catch { } }
    $reader = Get-ECRuntime 'GuiReader'
    if ($reader) { try { $reader.Dispose() } catch { } }
    $pipe = Get-ECRuntime 'GuiPipe'
    if ($pipe) { try { $pipe.Dispose() } catch { } }
    Set-ECRuntime @{
        GuiPipeName         = $null
        GuiNonce            = $null
        GuiPipe             = $null
        GuiReader           = $null
        GuiWriter           = $null
        ConfirmationHandler = $null
        SelectionHandler    = $null
        PromptHandler       = $null
        OutputHandler       = $null
    }
}

Export-ModuleMember -Function @(
    'Start-ECGuiBridge', 'Write-ECGuiEvent', 'Read-ECGuiMessage', 'Read-ECGuiCommand',
    'Wait-ECGuiResponse', 'Invoke-ECGuiConfirmation', 'Invoke-ECGuiSelection',
    'Invoke-ECGuiPrompt', 'Write-ECGuiOutput', 'Write-ECGuiClear',
    'Write-ECGuiState', 'Write-ECGuiIdle', 'Stop-ECGuiBridge'
)
