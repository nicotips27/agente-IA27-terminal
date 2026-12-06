# EC.Core.psm1 - Configuracion, rutas, permisos, sesiones y auditoria.
# Codigo ASCII para compatibilidad con Windows PowerShell 5.1.

$script:Runtime = @{
    ConfigPath         = $null
    AutoApprove        = $false
    Workspace          = $null
    Agent              = 'system'
    ModelId            = $null
    UiStatePath        = $null
    WebEnabled         = $null
    GuiPipeName        = $null
    GuiNonce           = $null
    ConfirmationHandler = $null
    SelectionHandler    = $null
    PromptHandler       = $null
    KnowledgeTokenHandler = $null
    OutputHandler       = $null
}

function Set-ECRuntime {
    param([hashtable]$Options)
    foreach ($key in $Options.Keys) { $script:Runtime[$key] = $Options[$key] }
}

function Get-ECRuntime {
    param([string]$Key)
    if ($Key) { return (,$script:Runtime[$Key]) }
    return $script:Runtime
}

function Get-ECRoot {
    return (Split-Path -Parent $PSScriptRoot)
}

function Resolve-ECPath {
    param(
        [string]$Path,
        [string]$Base = (Get-ECRoot)
    )
    if ([string]::IsNullOrWhiteSpace($Path)) { return $Base }
    if ([System.IO.Path]::IsPathRooted($Path)) { return [System.IO.Path]::GetFullPath($Path) }
    return [System.IO.Path]::GetFullPath((Join-Path $Base $Path))
}

function Get-ECConfig {
    param([string]$Path)

    $configPath = $Path
    if (-not $configPath) { $configPath = Get-ECRuntime 'ConfigPath' }
    if (-not $configPath) { $configPath = Join-Path (Get-ECRoot) 'config/ec.config.json' }
    if (-not (Test-Path -LiteralPath $configPath)) {
        throw "No se encontro la configuracion: $configPath"
    }
    return (Get-Content -LiteralPath $configPath -Raw -Encoding UTF8 | ConvertFrom-Json)
}

function Get-ECWorkspaceRoot {
    $override = Get-ECRuntime 'Workspace'
    if ($override) { return (Resolve-ECPath $override (Get-ECRoot)) }

    $config = Get-ECConfig
    $roots = @($config.workspace.roots)
    if ($roots.Count -gt 0) { return (Resolve-ECPath $roots[0] (Get-ECRoot)) }
    return (Get-ECRoot)
}

function Initialize-ECDirectories {
    param([object]$Config = (Get-ECConfig))

    $paths = @(
        (Resolve-ECPath $Config.security.auditLog),
        (Resolve-ECPath $Config.security.sessionDir),
        (Resolve-ECPath $Config.provider.model)
    )
    if ($Config.ui -and $Config.ui.stateFile) {
        $paths += (Resolve-ECPath $Config.ui.stateFile)
    }
    if ($Config.knowledge) {
        if ($Config.knowledge.cacheDir) {
            $cacheDir = Resolve-ECPath $Config.knowledge.cacheDir
            if (-not (Test-Path -LiteralPath $cacheDir)) {
                New-Item -ItemType Directory -Path $cacheDir -Force | Out-Null
            }
        }
        if ($Config.knowledge.indexPath) { $paths += (Resolve-ECPath $Config.knowledge.indexPath) }
        if ($Config.knowledge.manifestPath) { $paths += (Resolve-ECPath $Config.knowledge.manifestPath) }
    }
    foreach ($path in $paths) {
        $dir = Split-Path -Parent $path
        if ($dir -and -not (Test-Path -LiteralPath $dir)) {
            New-Item -ItemType Directory -Path $dir -Force | Out-Null
        }
    }
}

function Write-ECColor {
    param(
        [string]$Text,
        [string]$Color = 'Gray',
        [switch]$NoNewline
    )

    $handler = Get-ECRuntime 'OutputHandler'
    if ($handler) {
        $payload = @{
            text    = $Text
            color   = $Color
            newline = (-not $NoNewline)
        }
        [void](& $handler $payload)
        return
    }

    if ($NoNewline) { Write-Host $Text -ForegroundColor $Color -NoNewline }
    else { Write-Host $Text -ForegroundColor $Color }
}

function Read-ECUserInput {
    param([string]$Prompt = '')

    $handler = Get-ECRuntime 'PromptHandler'
    if ($handler) {
        return [string](& $handler $Prompt)
    }
    return (Read-Host $Prompt)
}

function Write-ECAudit {
    param(
        [string]$Action,
        [string]$Target,
        [string]$Decision,
        [string]$Details = ''
    )

    $config = Get-ECConfig
    $log = Resolve-ECPath $config.security.auditLog
    $dir = Split-Path -Parent $log
    if ($dir -and -not (Test-Path -LiteralPath $dir)) {
        New-Item -ItemType Directory -Path $dir -Force | Out-Null
    }
    $entry = [pscustomobject]@{
        ts       = (Get-Date).ToString('o')
        agent    = [string](Get-ECRuntime 'Agent')
        action   = $Action
        target   = $Target
        decision = $Decision
        details  = $Details
    }
    Add-Content -LiteralPath $log -Value ($entry | ConvertTo-Json -Compress) -Encoding UTF8
}

function Test-ECPathAllowed {
    param(
        [string]$Path,
        [ValidateSet('read', 'write')][string]$Mode = 'read',
        [object]$Config = $null
    )

    if (-not $Config) { $Config = Get-ECConfig }
    $root = Get-ECWorkspaceRoot
    $full = Resolve-ECPath $Path $root
    $prefix = $root + [System.IO.Path]::DirectorySeparatorChar

    if (-not ($full.Equals($root, [StringComparison]::OrdinalIgnoreCase) -or
              $full.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase))) {
        return [pscustomobject]@{ Allowed = $false; Path = $full; Reason = 'Fuera del workspace' }
    }

    $patterns = @()
    if ($Mode -eq 'read') {
        $patterns = @($Config.workspace.readDenyPatterns)
    }
    else {
        $patterns = @($Config.workspace.writeDenyPatterns) + @($Config.workspace.readDenyPatterns)
    }

    foreach ($pattern in $patterns) {
        if ([regex]::IsMatch($full, $pattern)) {
            return [pscustomobject]@{ Allowed = $false; Path = $full; Reason = "Bloqueado por politica: $pattern" }
        }
    }
    return [pscustomobject]@{ Allowed = $true; Path = $full; Reason = 'OK' }
}

function ConvertTo-ECIPv4UInt {
    param([string]$Ip)
    try {
        $address = [System.Net.IPAddress]::Parse($Ip)
        if ($address.AddressFamily -ne [System.Net.Sockets.AddressFamily]::InterNetwork) { return $null }
        $bytes = $address.GetAddressBytes()
        [Array]::Reverse($bytes)
        return [System.BitConverter]::ToUInt32($bytes, 0)
    }
    catch { return $null }
}

function Test-ECCidrContains {
    param([string]$Cidr, [string]$Ip)

    try {
        $parts = $Cidr.Split('/')
        if ($parts.Count -ne 2) { return $false }
        $network = ConvertTo-ECIPv4UInt $parts[0]
        $ipValue = ConvertTo-ECIPv4UInt $Ip
        $bits = [int]$parts[1]
        if ($null -eq $network -or $null -eq $ipValue -or $bits -lt 0 -or $bits -gt 32) { return $false }

        if ($bits -eq 0) { $mask = [uint32]0 }
        else {
            $mask64 = (([uint64]1 -shl $bits) - 1) -shl (32 - $bits)
            $mask = [uint32]$mask64
        }
        return (($network -band $mask) -eq ($ipValue -band $mask))
    }
    catch { return $false }
}

function Test-ECNetworkTarget {
    param(
        [string]$Target,
        [object]$Config = $null
    )

    if (-not $Config) { $Config = Get-ECConfig }
    $host = $Target.Trim()
    if ($host -match '^[a-zA-Z][a-zA-Z0-9+.-]*://') {
        try { $host = ([Uri]$host).Host } catch { }
    }
    $host = ($host -split ':')[0].Trim('[', ']')

    $addresses = @()
    $parsed = $null
    if ([System.Net.IPAddress]::TryParse($host, [ref]$parsed)) {
        $addresses = @($host)
    }
    else {
        try {
            $dns = @(Resolve-DnsName -Name $host -ErrorAction Stop | Where-Object { $_.IPAddress })
            $addresses = @($dns | ForEach-Object { $_.IPAddress })
        }
        catch {
            return [pscustomobject]@{ Allowed = $false; Reason = "No se pudo resolver '$host'"; Addresses = @() }
        }
    }

    foreach ($address in $addresses) {
        foreach ($network in @($Config.security.allowedNetworks)) {
            if (Test-ECCidrContains -Cidr $network -Ip $address) {
                return [pscustomobject]@{ Allowed = $true; Reason = "Red permitida: $network"; Addresses = $addresses }
            }
        }
    }

    if ($Config.security.allowPublicTargets) {
        return [pscustomobject]@{ Allowed = $true; Reason = 'Destino publico permitido por configuracion'; Addresses = $addresses }
    }
    return [pscustomobject]@{ Allowed = $false; Reason = 'Destino fuera de las redes permitidas'; Addresses = $addresses }
}

function New-ECMessage {
    param(
        [ValidateSet('system', 'user', 'assistant', 'tool')][string]$Role,
        [string]$Content
    )
    return [pscustomobject]@{ role = $Role; content = $Content }
}

function ConvertTo-ECHashtable {
    param([object]$Object)
    $result = @{}
    if ($null -eq $Object) { return $result }
    foreach ($property in $Object.PSObject.Properties) {
        $result[$property.Name] = $property.Value
    }
    return $result
}

function Get-ECSessionDir {
    $config = Get-ECConfig
    $dir = Resolve-ECPath $config.security.sessionDir
    if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
    return $dir
}

function Save-ECSession {
    param(
        [string]$Name,
        [object[]]$Messages,
        [string]$Agent,
        [string]$Workspace = '',
        [string]$Model = '',
        [object]$Compaction = $null
    )

    $safe = [regex]::Replace($Name, '[^a-zA-Z0-9_-]', '_')
    if ([string]::IsNullOrWhiteSpace($safe)) { $safe = 'sin-nombre' }
    $payload = [pscustomobject]@{
        name       = $safe
        createdAt  = (Get-Date).ToString('o')
        agent      = $Agent
        workspace  = $Workspace
        model      = $Model
        messages   = @($Messages)
        compaction = $Compaction
    }
    $path = Join-Path (Get-ECSessionDir) ($safe + '.json')
    $json = $payload | ConvertTo-Json -Depth 25
    [System.IO.File]::WriteAllText($path, $json, (New-Object System.Text.UTF8Encoding($false)))
    return $path
}

function Get-ECSessions {
    Get-ChildItem -LiteralPath (Get-ECSessionDir) -Filter '*.json' -File |
        Sort-Object LastWriteTime -Descending |
        ForEach-Object {
            $name = $_.BaseName
            $created = $_.LastWriteTime.ToString('yyyy-MM-dd HH:mm')
            [pscustomobject]@{ Name = $name; Created = $created; Path = $_.FullName }
        }
}

function Load-ECSession {
    param([string]$Name)
    $safe = [regex]::Replace($Name, '[^a-zA-Z0-9_-]', '_')
    $path = Join-Path (Get-ECSessionDir) ($safe + '.json')
    if (-not (Test-Path -LiteralPath $path)) { throw "No existe la sesion '$Name'" }
    return (Get-Content -LiteralPath $path -Raw -Encoding UTF8 | ConvertFrom-Json)
}

Export-ModuleMember -Function @(
    'Set-ECRuntime', 'Get-ECRuntime', 'Get-ECRoot', 'Resolve-ECPath',
    'Get-ECConfig', 'Get-ECWorkspaceRoot', 'Initialize-ECDirectories',
    'Write-ECColor', 'Read-ECUserInput', 'Write-ECAudit', 'Test-ECPathAllowed',
    'ConvertTo-ECIPv4UInt', 'Test-ECCidrContains', 'Test-ECNetworkTarget',
    'New-ECMessage', 'ConvertTo-ECHashtable',
    'Get-ECSessionDir', 'Save-ECSession', 'Get-ECSessions', 'Load-ECSession'
)
