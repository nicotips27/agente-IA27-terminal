# EC.UI.psm1 - Selectores de ruta/modelo y barra de contexto.
# Codigo ASCII para compatibilidad con Windows PowerShell 5.1.

function Get-ECUiStatePath {
    $override = Get-ECRuntime 'UiStatePath'
    if ($override) { return (Resolve-ECPath $override (Get-ECRoot)) }

    $config = Get-ECConfig
    $configured = if ($config.ui -and $config.ui.stateFile) { [string]$config.ui.stateFile } else { 'data/ui-state.json' }
    return (Resolve-ECPath $configured)
}

function Get-ECUiRecentLimit {
    $config = Get-ECConfig
    if ($config.ui -and [int]$config.ui.recentLimit -gt 0) { return [int]$config.ui.recentLimit }
    return 10
}

function Get-ECUiState {
    $state = [pscustomobject]@{
        version          = 1
        recentWorkspaces = @()
        recentModels     = @()
        favoriteModels   = @()
        openWorkspaces   = @()
        activeWorkspace  = ''
        tabs             = @()
        activeTabId      = ''
    }

    $path = Get-ECUiStatePath
    if (-not (Test-Path -LiteralPath $path)) { return $state }

    try {
        $loaded = Get-Content -LiteralPath $path -Raw -Encoding UTF8 | ConvertFrom-Json
        if ($loaded.version) { $state.version = [int]$loaded.version }
        if ($loaded.recentWorkspaces) { $state.recentWorkspaces = @($loaded.recentWorkspaces) }
        if ($loaded.recentModels) { $state.recentModels = @($loaded.recentModels) }
        if ($loaded.favoriteModels) { $state.favoriteModels = @($loaded.favoriteModels) }
        if ($loaded.openWorkspaces) { $state.openWorkspaces = @($loaded.openWorkspaces) }
        if ($loaded.activeWorkspace) { $state.activeWorkspace = [string]$loaded.activeWorkspace }
        if ($loaded.tabs) { $state.tabs = @($loaded.tabs) }
        if ($loaded.activeTabId) { $state.activeTabId = [string]$loaded.activeTabId }
    }
    catch { }
    return $state
}

function Save-ECUiState {
    param(
        [object]$State,
        [string]$Path = ''
    )

    if (-not $Path) { $Path = Get-ECUiStatePath }
    $dir = Split-Path -Parent $Path
    if ($dir -and -not (Test-Path -LiteralPath $dir)) {
        New-Item -ItemType Directory -Path $dir -Force | Out-Null
    }
    $json = $State | ConvertTo-Json -Depth 10
    [System.IO.File]::WriteAllText($Path, $json, (New-Object System.Text.UTF8Encoding($false)))
    return $Path
}

function Resolve-ECWorkspacePath {
    param([string]$Path)

    if ([string]::IsNullOrWhiteSpace($Path)) { throw 'La ruta del workspace esta vacia.' }
    $value = $Path.Trim()
    if ($value.Length -ge 2) {
        $first = $value.Substring(0, 1)
        $last = $value.Substring($value.Length - 1, 1)
        if (($first -eq '"' -and $last -eq '"') -or ($first -eq "'" -and $last -eq "'")) {
            $value = $value.Substring(1, $value.Length - 2)
        }
    }
    if ($value -eq '~') { $value = $HOME }
    elseif ($value.StartsWith('~\', [StringComparison]::Ordinal)) {
        $value = Join-Path $HOME $value.Substring(2)
    }

    if ([System.IO.Path]::IsPathRooted($value)) {
        return [System.IO.Path]::GetFullPath($value)
    }
    return [System.IO.Path]::GetFullPath((Join-Path (Get-ECWorkspaceRoot) $value))
}

function Set-ECWorkspace {
    param([string]$Path)

    $full = Resolve-ECWorkspacePath $Path
    if (-not (Test-Path -LiteralPath $full -PathType Container)) {
        throw "El workspace no existe o no es un directorio: $full"
    }

    Set-ECRuntime @{ Workspace = $full }
    Add-ECRecentWorkspace -Path $full
    Write-ECAudit -Action 'workspace.change' -Target $full -Decision 'allow' -Details 'Contexto de trabajo actualizado.'
    return $full
}

function Add-ECRecentWorkspace {
    param([string]$Path)

    $full = Resolve-ECWorkspacePath $Path
    $state = Get-ECUiState
    $items = @($state.recentWorkspaces | Where-Object { [string]$_.path -ine $full })
    $new = [pscustomobject]@{
        path     = $full
        lastUsed = (Get-Date).ToString('o')
    }
    $combined = @($new) + $items
    $state.recentWorkspaces = @($combined | Select-Object -First (Get-ECUiRecentLimit))
    Save-ECUiState -State $state | Out-Null
    return $full
}

function Get-ECRecentWorkspaces {
    return @((Get-ECUiState).recentWorkspaces)
}

function Get-ECOpenWorkspaces {
    param([object]$Config = (Get-ECConfig))

    $state = Get-ECUiState
    $items = @()
    foreach ($entry in @($state.openWorkspaces)) {
        $path = [string]$entry.path
        if ([string]::IsNullOrWhiteSpace($path)) { continue }
        if (-not (Test-Path -LiteralPath $path -PathType Container)) { continue }
        $items += [pscustomobject]@{
            path     = $path
            lastUsed = [string]$entry.lastUsed
        }
    }
    $active = [string]$state.activeWorkspace
    if ($active -and -not @($items | Where-Object { $_.path -ieq $active }).Count) {
        if (Test-Path -LiteralPath $active -PathType Container) {
            $items += [pscustomobject]@{ path = $active; lastUsed = (Get-Date).ToString('o') }
        }
    }
    return @($items)
}

function Add-ECOpenWorkspace {
    param(
        [string]$Path,
        [int]$Limit = 8
    )

    $full = Resolve-ECWorkspacePath -Path $Path
    if (-not (Test-Path -LiteralPath $full -PathType Container)) {
        throw "El proyecto no existe o no es un directorio: $full"
    }
    $state = Get-ECUiState
    $existing = @($state.openWorkspaces | Where-Object { [string]$_.path -ine $full })
    $entry = [pscustomobject]@{ path = $full; lastUsed = (Get-Date).ToString('o') }
    $state.openWorkspaces = @((@($entry) + $existing) | Select-Object -First $Limit)
    $state.activeWorkspace = $full
    Save-ECUiState -State $state | Out-Null
    Add-ECRecentWorkspace -Path $full | Out-Null
    return $full
}

function Remove-ECOpenWorkspace {
    param([string]$Path)

    $full = Resolve-ECWorkspacePath -Path $Path
    $state = Get-ECUiState
    $state.openWorkspaces = @(@($state.openWorkspaces) | Where-Object { [string]$_.path -ine $full })
    if ([string]$state.activeWorkspace -ieq $full) {
        $state.activeWorkspace = ''
        if (@($state.openWorkspaces).Count -gt 0) {
            $state.activeWorkspace = [string](@($state.openWorkspaces) | Select-Object -First 1).path
        }
    }
    Save-ECUiState -State $state | Out-Null
    return $state.activeWorkspace
}

function Set-ECOpenWorkspaceActive {
    param([string]$Path)

    $full = Resolve-ECWorkspacePath -Path $Path
    $state = Get-ECUiState
    $state.activeWorkspace = $full
    $updated = @()
    foreach ($entry in @($state.openWorkspaces)) {
        if ([string]$entry.path -ieq $full) {
            $updated += [pscustomobject]@{ path = $full; lastUsed = (Get-Date).ToString('o') }
        }
        else {
            $updated += $entry
        }
    }
    $state.openWorkspaces = @($updated)
    Save-ECUiState -State $state | Out-Null
    return $full
}

function Get-ECWorkspaceSessionName {
    param([string]$Path)

    $sha = [System.Security.Cryptography.SHA256]::Create()
    try {
        $bytes = [System.Text.Encoding]::UTF8.GetBytes($Path.ToLowerInvariant())
        $hash = [System.BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-', '').Substring(0, 12).ToLowerInvariant()
    }
    finally {
        $sha.Dispose()
    }
    return ('ws-' + $hash)
}

function Save-ECWorkspaceSession {
    param(
        [object[]]$Messages,
        [string]$Agent = 'system',
        [string]$Model = '',
        [string]$Workspace = ''
    )

    if ([string]::IsNullOrWhiteSpace($Workspace)) { $Workspace = Get-ECWorkspaceRoot }
    $name = Get-ECWorkspaceSessionName -Path $Workspace
    return (Save-ECSession -Name $name -Messages $Messages -Agent $Agent -Workspace $Workspace -Model $Model)
}

function Load-ECWorkspaceSession {
    param(
        [string]$Workspace = (Get-ECWorkspaceRoot),
        [object]$Config = (Get-ECConfig)
    )

    $name = Get-ECWorkspaceSessionName -Path $Workspace
    $dir = Get-ECSessionDir
    $path = Join-Path $dir ($name + '.json')
    if (-not (Test-Path -LiteralPath $path)) { return $null }
    try {
        $loaded = Get-Content -LiteralPath $path -Raw -Encoding UTF8 | ConvertFrom-Json
        $messages = @($loaded.messages)
        if ($messages.Count -eq 0) { return $null }
        $system = @($messages | Where-Object { $_.role -eq 'system' })
        if ($system.Count -eq 0) {
            $systemMessage = New-ECMessage 'system' (Get-ECAgentSystemPrompt -Name ([string]$loaded.agent) -Config $Config)
            $messages = @(@($systemMessage) + @($messages))
        }
        return [pscustomobject]@{
            messages = @($messages)
            agent    = [string]$loaded.agent
            model    = [string]$loaded.model
            path     = $path
        }
    }
    catch {
        return $null
    }
}

function Get-ECMaximumTabs {
    param([object]$Config = (Get-ECConfig))

    $mode = 'local'
    if ($Config.provider -and $Config.provider.mode) { $mode = [string]$Config.provider.mode }
    if ($mode -ieq 'api') {
        $apiLimit = 64
        if ($Config.ui -and [int]$Config.ui.apiMaxTabs -gt 0) { $apiLimit = [int]$Config.ui.apiMaxTabs }
        return $apiLimit
    }

    $context = 6144
    if ($Config.provider -and [int]$Config.provider.ctx -gt 0) { $context = [int]$Config.provider.ctx }
    $perTab = 2048
    if ($Config.ui -and [int]$Config.ui.localTabContextChars -gt 0) {
        $perTab = [int]$Config.ui.localTabContextChars
    }
    $byContext = [Math]::Max(1, [int][Math]::Floor($context / $perTab))
    $limit = $byContext
    if ($Config.ui -and [int]$Config.ui.maxLocalTabs -gt 0) {
        $limit = [Math]::Min($limit, [int]$Config.ui.maxLocalTabs)
    }
    return [Math]::Min(6, [Math]::Max(1, $limit))
}

function Get-ECTabs {
    $state = Get-ECUiState
    $result = @()
    foreach ($entry in @($state.tabs)) {
        $id = [string]$entry.id
        if ([string]::IsNullOrWhiteSpace($id)) { continue }
        $result += [pscustomobject]@{
            id        = $id
            title     = [string]$entry.title
            workspace = [string]$entry.workspace
            lastUsed  = [string]$entry.lastUsed
        }
    }
    return @($result)
}

function Add-ECTab {
    param(
        [string]$Title = '',
        [string]$Workspace = '',
        [object]$Config = (Get-ECConfig)
    )

    $state = Get-ECUiState
    $maximum = Get-ECMaximumTabs -Config $Config
    if (@($state.tabs).Count -ge $maximum) {
        throw ('Se alcanzo el limite de ' + $maximum + ' pestañas para el modelo local. Cierra una o cambia a un modelo API.')
    }

    if ([string]::IsNullOrWhiteSpace($Workspace)) { $Workspace = Get-ECWorkspaceRoot }
    if ([string]::IsNullOrWhiteSpace($Title)) { $Title = [System.IO.Path]::GetFileName($Workspace.TrimEnd('\', '/')) }
    $id = 'tab-' + [guid]::NewGuid().ToString('N').Substring(0, 8)
    $entry = [pscustomobject]@{
        id        = $id
        title     = $Title
        workspace = $Workspace
        lastUsed  = (Get-Date).ToString('o')
    }
    $state.tabs = @(@($state.tabs) + @($entry))
    $state.activeTabId = $id
    Save-ECUiState -State $state | Out-Null
    return $entry
}

function Remove-ECTab {
    param([string]$Id)

    $state = Get-ECUiState
    $tabs = @(@($state.tabs) | Where-Object { [string]$_.id -ine $Id })
    $state.tabs = @($tabs)
    if ([string]$state.activeTabId -ieq $Id) {
        $state.activeTabId = ''
        if ($tabs.Count -gt 0) { $state.activeTabId = [string]$tabs[0].id }
    }
    Save-ECUiState -State $state | Out-Null
    return $state.activeTabId
}

function Set-ECTabActive {
    param([string]$Id)

    $state = Get-ECUiState
    $state.activeTabId = $Id
    $updated = @()
    foreach ($entry in @($state.tabs)) {
        if ([string]$entry.id -ieq $Id) {
            $updated += [pscustomobject]@{ id = $entry.id; title = $entry.title; workspace = $entry.workspace; lastUsed = (Get-Date).ToString('o') }
        }
        else {
            $updated += $entry
        }
    }
    $state.tabs = @($updated)
    Save-ECUiState -State $state | Out-Null
    return $Id
}

function Get-ECTabSessionName {
    param([string]$Id)
    return ('tab-' + [regex]::Replace($Id, '[^a-zA-Z0-9_-]', '_'))
}

function Save-ECTabSession {
    param(
        [string]$Id,
        [object[]]$Messages,
        [string]$Agent = 'system',
        [string]$Model = ''
    )

    $name = Get-ECTabSessionName -Id $Id
    return (Save-ECSession -Name $name -Messages $Messages -Agent $Agent -Model $Model -Workspace '')
}

function Load-ECTabSession {
    param(
        [string]$Id,
        [object]$Config = (Get-ECConfig)
    )

    $name = Get-ECTabSessionName -Id $Id
    $path = Join-Path (Get-ECSessionDir) ($name + '.json')
    if (-not (Test-Path -LiteralPath $path)) { return $null }
    try {
        $loaded = Get-Content -LiteralPath $path -Raw -Encoding UTF8 | ConvertFrom-Json
        $messages = @($loaded.messages)
        if ($messages.Count -eq 0) { return $null }
        return [pscustomobject]@{
            messages = @($messages)
            agent    = [string]$loaded.agent
            model    = [string]$loaded.model
            path     = $path
        }
    }
    catch {
        return $null
    }
}

function Add-ECRecentModel {
    param([string]$Id)

    if ([string]::IsNullOrWhiteSpace($Id)) { return }
    $state = Get-ECUiState
    $items = @($state.recentModels | Where-Object { [string]$_.id -ine $Id })
    $new = [pscustomobject]@{
        id       = $Id
        lastUsed = (Get-Date).ToString('o')
    }
    $combined = @($new) + $items
    $state.recentModels = @($combined | Select-Object -First (Get-ECUiRecentLimit))
    Save-ECUiState -State $state | Out-Null
}

function Toggle-ECFavoriteModel {
    param([string]$Id)

    if ([string]::IsNullOrWhiteSpace($Id)) { return $false }
    $state = Get-ECUiState
    $items = @($state.favoriteModels)
    $exists = @($items | Where-Object { [string]$_ -ieq $Id }).Count -gt 0
    if ($exists) {
        $state.favoriteModels = @($items | Where-Object { [string]$_ -ine $Id })
        Save-ECUiState -State $state | Out-Null
        return $false
    }

    $state.favoriteModels = @($items) + @($Id)
    Save-ECUiState -State $state | Out-Null
    return $true
}

function Get-ECModelCatalog {
    param([object]$Config = (Get-ECConfig))

    $catalogPath = Join-Path (Get-ECRoot) 'config/models.json'
    $catalog = $null
    if (Test-Path -LiteralPath $catalogPath) {
        try { $catalog = Get-Content -LiteralPath $catalogPath -Raw -Encoding UTF8 | ConvertFrom-Json }
        catch { throw "No se pudo leer config/models.json: $($_.Exception.Message)" }
    }

    $modelRoot = Resolve-ECPath 'models'
    $files = @()
    if (Test-Path -LiteralPath $modelRoot) {
        $files = @(Get-ChildItem -LiteralPath $modelRoot -Filter '*.gguf' -File -Recurse -ErrorAction SilentlyContinue)
    }

    $state = Get-ECUiState
    $favoriteIds = @($state.favoriteModels)
    $recentIds = @($state.recentModels | ForEach-Object { [string]$_.id })
    $currentFull = Resolve-ECPath ([string]$Config.provider.model)
    $entries = @()

    foreach ($file in $files) {
        $shardMatch = [regex]::Match($file.Name, '-(\d{5})-of-(\d{5})\.gguf$')
        if ($shardMatch.Success -and [int]$shardMatch.Groups[1].Value -gt 1) { continue }

        $sizeBytes = [int64]$file.Length
        if ($shardMatch.Success) {
            $shardPrefix = [regex]::Replace($file.Name, '-\d{5}-of-\d{5}\.gguf$', '')
            $shardGroup = @($files | Where-Object { $_.Name.StartsWith($shardPrefix + '-', [StringComparison]::OrdinalIgnoreCase) -and $_.Name -match '-\d{5}-of-\d{5}\.gguf$' })
            if ($shardGroup.Count -gt 0) {
                $sizeBytes = [int64](($shardGroup | Measure-Object -Property Length -Sum).Sum)
            }
        }

        $providerId = 'local'
        $providerName = 'EC Local (llama.cpp)'
        $modelId = [regex]::Replace($file.BaseName, '-\d{5}-of-\d{5}$', '')
        $name = $modelId
        $context = [int]$Config.provider.ctx
        $license = 'Revisar'
        $quantization = ''
        $parameters = ''
        $tools = $true
        $input = @('text')
        $output = @('text')

        if ($catalog -and $catalog.providers) {
            foreach ($providerProperty in @($catalog.providers.PSObject.Properties)) {
                $provider = $providerProperty.Value
                if (-not $provider.models) { continue }
                foreach ($modelProperty in @($provider.models.PSObject.Properties)) {
                    $meta = $modelProperty.Value
                    $metaFile = if ($meta.file) { Resolve-ECPath ([string]$meta.file) } else { '' }
                    if (-not $metaFile -or -not ([System.IO.Path]::GetFileName($metaFile) -ieq $file.Name)) { continue }

                    $providerId = $providerProperty.Name
                    $providerName = if ($provider.name) { [string]$provider.name } else { $providerId }
                    $modelId = $modelProperty.Name
                    $name = if ($meta.name) { [string]$meta.name } else { $modelId }
                    if ($meta.context) { $context = [int]$meta.context }
                    if ($meta.license) { $license = [string]$meta.license }
                    if ($meta.quantization) { $quantization = [string]$meta.quantization }
                    if ($meta.parameters) { $parameters = [string]$meta.parameters }
                    if ($null -ne $meta.tools) { $tools = [bool]$meta.tools }
                    if ($meta.input) { $input = @($meta.input) }
                    if ($meta.output) { $output = @($meta.output) }
                    break
                }
                if ($providerId -ne 'local' -or $providerName -ne 'EC Local (llama.cpp)') { break }
            }
        }

        $relative = $file.FullName
        $prefix = $modelRoot.TrimEnd('\', '/') + [System.IO.Path]::DirectorySeparatorChar
        if ($relative.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) {
            $relative = $relative.Substring($prefix.Length)
        }
        $modelPath = 'models/' + $relative.Replace('\', '/')
        $id = $providerId + '/' + $modelId
        $contextLabel = if ($context -ge 1000) { ('{0:N0}K' -f ($context / 1000)) } else { [string]$context }
        $sizeLabel = ('{0:N2} GB' -f ($sizeBytes / 1GB))

        $entries += [pscustomobject]@{
            Id          = $id
            Kind        = 'local'
            ApiKeyEnv   = ''
            BaseUrl     = ''
            ApiKeyReady = $true
            ProviderId  = $providerId
            ProviderName = $providerName
            ModelId     = $modelId
            Name        = $name
            Path        = $modelPath
            FullPath    = $file.FullName
            Size        = $sizeBytes
            SizeLabel   = $sizeLabel
            Context     = $context
            ContextLabel = $contextLabel
            License     = $license
            Quantization = $quantization
            Parameters  = $parameters
            Tools       = $tools
            Input       = @($input)
            Output      = @($output)
            Current     = ($file.FullName.Equals($currentFull, [StringComparison]::OrdinalIgnoreCase))
            Favorite    = (@($favoriteIds | Where-Object { [string]$_ -ieq $id }).Count -gt 0)
            Recent      = (@($recentIds | Where-Object { [string]$_ -ieq $id }).Count -gt 0)
        }
    }

    # Modelos por API: mismos campos, Kind = api, sin ruta local.
    foreach ($entry in @(Get-ECApiProviders -Config $Config)) {
        foreach ($model in @($entry.Models)) {
            $id = $entry.Id + '/' + $model.Id
            $currentApi = ''
            if ($Config.provider.mode -and [string]$Config.provider.mode -ieq 'api') {
                $currentApi = [string]$Config.provider.apiModel
            }
            $contextLabel = if ($model.Context -ge 1000) { ('{0:N0}K' -f ($model.Context / 1000)) } else { [string]$model.Context }
            $keyOk = Test-ECApiKeyAvailable -ApiKeyEnv $entry.ApiKeyEnv -Config $Config
            $entries += [pscustomobject]@{
                Id           = $id
                ProviderId   = $entry.Id
                ProviderName = $entry.Name
                ModelId      = $model.Id
                Name         = $model.Name
                Path         = ''
                FullPath     = ''
                Kind         = 'api'
                ApiKeyEnv    = $entry.ApiKeyEnv
                BaseUrl      = $entry.BaseUrl
                ApiKeyReady  = $keyOk
                Size         = 0
                SizeLabel    = 'API'
                Context      = $model.Context
                ContextLabel = $contextLabel
                License      = $model.License
                Quantization = ''
                Parameters   = ''
                Tools        = $model.Tools
                Input        = @('text')
                Output       = @('text')
                Current      = ($currentApi -ieq $id -or $currentApi -ieq [string]$model.Id)
                Favorite     = (@($favoriteIds | Where-Object { [string]$_ -ieq $id }).Count -gt 0)
                Recent       = (@($recentIds | Where-Object { [string]$_ -ieq $id }).Count -gt 0)
            }
        }
    }

    return @($entries | Sort-Object Kind, ProviderName, Name, ModelId)
}

function Get-ECActiveModel {
    param(
        [object]$Config = (Get-ECConfig),
        [object[]]$Catalog = $null
    )

    if ($null -eq $Catalog) { $Catalog = @(Get-ECModelCatalog -Config $Config) }

    # En modo API el activo se resuelve por provider/model, no por ruta de archivo.
    if ($Config.provider.mode -and [string]$Config.provider.mode -ieq 'api') {
        $apiId = [string]$Config.provider.apiModel
        if (-not [string]::IsNullOrWhiteSpace($apiId)) {
            # La configuracion puede guardar el id corto (modelo) o el completo (provider/model).
            $apiMatch = @($Catalog | Where-Object {
                    $_.Kind -eq 'api' -and (
                        [string]$_.Id -ieq $apiId -or
                        [string]$_.ModelId -ieq $apiId -or
                        [string]$_.Id -ieq ([string]$Config.provider.api + '/' + $apiId))
                })
            if ($apiMatch.Count -gt 0) { return $apiMatch[0] }
        }
    }

    $current = Resolve-ECPath ([string]$Config.provider.model)
    $match = @($Catalog | Where-Object { $_.FullPath.Equals($current, [StringComparison]::OrdinalIgnoreCase) })
    if ($match.Count -gt 0) { return $match[0] }

    $fileName = [System.IO.Path]::GetFileName($current)
    $match = @($Catalog | Where-Object { [System.IO.Path]::GetFileName($_.FullPath) -ieq $fileName })
    if ($match.Count -gt 0) { return $match[0] }
    return $null
}

function Resolve-ECModelSelection {
    param(
        [string]$Selection,
        [object]$Config = (Get-ECConfig),
        [object[]]$Catalog = $null
    )

    if ([string]::IsNullOrWhiteSpace($Selection)) { return $null }
    if ($null -eq $Catalog) { $Catalog = @(Get-ECModelCatalog -Config $Config) }
    $value = $Selection.Trim()

    $match = @($Catalog | Where-Object { $_.Id -ieq $value })
    if ($match.Count -gt 0) { return $match[0] }

    $match = @($Catalog | Where-Object { $_.ModelId -ieq $value })
    if ($match.Count -eq 1) { return $match[0] }

    $resolved = Resolve-ECPath $value
    $match = @($Catalog | Where-Object { $_.FullPath.Equals($resolved, [StringComparison]::OrdinalIgnoreCase) })
    if ($match.Count -gt 0) { return $match[0] }

    $fileName = [System.IO.Path]::GetFileName($resolved)
    $match = @($Catalog | Where-Object { [System.IO.Path]::GetFileName($_.FullPath) -ieq $fileName })
    if ($match.Count -eq 1) { return $match[0] }
    return $null
}

function Get-ECModelOptions {
    param([object]$Config = (Get-ECConfig))

    $catalog = @(Get-ECModelCatalog -Config $Config)
    $state = Get-ECUiState
    $favoriteIds = @($state.favoriteModels)
    $recentIds = @($state.recentModels | ForEach-Object { [string]$_.id })
    $options = New-Object System.Collections.ArrayList

    function Add-ECModelOption {
        param([object]$Model, [string]$Group)
        if (-not $Model) { return }
        $marker = if ($Model.Current) { '*' } elseif ($Model.Favorite) { '+' } else { ' ' }
        $kind = if ($Model.Kind -eq 'api') { 'API' } else { 'local' }
        $extra = if ($Model.Kind -eq 'api') {
            if ($Model.ApiKeyReady) { 'clave OK' } else { 'falta ' + [string]$Model.ApiKeyEnv }
        } else { [string]$Model.SizeLabel }
        [void]$options.Add([pscustomobject]@{
            Value      = $Model
            Label      = $Model.Name
            Description = ('{0} | {1} | {2} | {3} ctx | {4}' -f $Model.Id, $kind, $extra, $Model.ContextLabel, $Model.License)
            Group      = $Group
            Marker     = $marker
            SearchText = ($Model.Name + ' ' + $Model.Id + ' ' + $Model.ProviderName + ' ' + $Model.License)
        })
    }

    foreach ($id in $favoriteIds) {
        $model = @($catalog | Where-Object { $_.Id -ieq $id }) | Select-Object -First 1
        Add-ECModelOption -Model $model -Group 'Favoritos'
    }
    foreach ($id in $recentIds) {
        if (@($favoriteIds | Where-Object { [string]$_ -ieq $id }).Count -gt 0) { continue }
        $model = @($catalog | Where-Object { $_.Id -ieq $id }) | Select-Object -First 1
        Add-ECModelOption -Model $model -Group 'Recientes'
    }
    foreach ($model in @($catalog | Sort-Object ProviderName, Name, ModelId)) {
        if (@($favoriteIds | Where-Object { [string]$_ -ieq $model.Id }).Count -gt 0) { continue }
        if (@($recentIds | Where-Object { [string]$_ -ieq $model.Id }).Count -gt 0) { continue }
        Add-ECModelOption -Model $model -Group $model.ProviderName
    }

    return @($options)
}

function Set-ECActiveModel {
    param(
        [object]$Model,
        [object]$Config = (Get-ECConfig)
    )

    if (-not $Model) { throw 'Modelo no encontrado.' }

    # Un modelo API no arranca ningun proceso: solo cambia el runtime.
    if ($Model.Kind -eq 'api') {
        $resolved = Set-ECApiModel -ModelId ([string]$Model.Id) -Config $Config
        return [pscustomobject]@{
            Status = [pscustomobject]@{
                Kind    = 'api'
                Running = $true
                Model   = $resolved.Id
                Url     = $resolved.Provider.BaseUrl
                Alias   = $resolved.Model.Id
            }
            Model  = $Model
        }
    }

    $oldMode = 'local'
    if ($Config.provider.mode) { $oldMode = [string]$Config.provider.mode }
    $oldApi = [string]$Config.provider.apiModel
    $oldPath = [string]$Config.provider.model
    $oldContext = [int]$Config.provider.ctx

    try {
        $Config.provider.mode = 'local'
        $Config.provider.apiModel = ''
        $Config.provider.model = [string]$Model.Path
        if ([int]$Model.Context -gt 0) { $Config.provider.ctx = [int]$Model.Context }
        $status = Set-ECProviderModel -ModelPath ([string]$Model.Path) -Config $Config
    }
    catch {
        $Config.provider.model = $oldPath
        $Config.provider.ctx = $oldContext
        try {
            if ($oldMode -ieq 'api') {
                $Config.provider.mode = 'api'
                $Config.provider.apiModel = $oldApi
            }
            elseif ($oldPath) { Start-ECProvider -Config $Config -ModelPath $oldPath | Out-Null }
        }
        catch { }
        throw
    }

    Set-ECRuntime @{ ModelId = [string]$Model.Id; ProviderKind = 'local' }
    Add-ECRecentModel -Id ([string]$Model.Id)
    Write-ECAudit -Action 'model.change' -Target ([string]$Model.Id) -Decision 'allow' -Details ([string]$Model.Path)
    return [pscustomobject]@{
        Status = $status
        Model  = $Model
    }
}

function Select-ECMenuItem {
    param(
        [object[]]$Items,
        [string]$Title = 'Seleccionar',
        [scriptblock]$RefreshItems = $null,
        [scriptblock]$OnToggleFavorite = $null,
        [int]$MaxVisible = 10,
        [switch]$AllowCustomPath,
        [string]$Kind = 'generic'
    )

    if ($null -eq $Items -or $Items.Count -eq 0) { return $null }
    $handler = Get-ECRuntime 'SelectionHandler'
    if ($handler) {
        return (& $handler $Title $Items ([bool]$AllowCustomPath) $Kind)
    }
    if ([Console]::IsInputRedirected) {
        Write-ECColor $Title 'Cyan'
        $index = 1
        foreach ($item in $Items) {
            Write-ECColor ('  {0,2}. {1} {2}' -f $index, $item.Marker, $item.Label) 'Gray'
            Write-ECColor ('      {0}' -f $item.Description) 'DarkGray'
            $index++
        }
        $choice = Read-ECUserInput -Prompt 'Numero'
        $number = 0
        if ([int]::TryParse($choice, [ref]$number) -and $number -ge 1 -and $number -le $Items.Count) {
            return $Items[$number - 1]
        }
        return $null
    }

    $query = ''
    $selected = 0
    $rendered = 0
    $top = [Console]::CursorTop

    while ($true) {
        $working = if ($RefreshItems) { @(& $RefreshItems) } else { @($Items) }
        $filtered = @($working)
        if (-not [string]::IsNullOrWhiteSpace($query)) {
            $needle = $query.ToLowerInvariant()
            $filtered = @($working | Where-Object { ([string]$_.SearchText).ToLowerInvariant().Contains($needle) })
        }
        if ($filtered.Count -eq 0) {
            Write-ECColor "Sin resultados para: $query" 'Yellow'
            $key = [Console]::ReadKey($true)
            Write-Host "`e[1A`e[2K`e[1B"
            if ($key.Key -eq [ConsoleKey]::Escape) { return $null }
            if ($key.Key -eq [ConsoleKey]::Backspace -and $query.Length -gt 0) {
                $query = $query.Substring(0, $query.Length - 1)
                continue
            }
            if ($key.KeyChar -and [int]$key.KeyChar -ge 32) { $query += $key.KeyChar }
            continue
        }
        if ($selected -ge $filtered.Count) { $selected = $filtered.Count - 1 }
        if ($selected -lt 0) { $selected = 0 }

        $lines = New-Object System.Collections.ArrayList
        [void]$lines.Add($Title)
        [void]$lines.Add(('Buscar: {0}' -f $query))
        [void]$lines.Add('Flechas: mover | Enter: elegir | Esc: cancelar' + $(if ($OnToggleFavorite) { ' | Ctrl+F: favorito' } else { '' }))
        [void]$lines.Add('')

        $start = [Math]::Max(0, [Math]::Min($selected - [Math]::Floor(($MaxVisible - 1) / 2), $filtered.Count - $MaxVisible))
        if ($start -lt 0) { $start = 0 }
        $end = [Math]::Min($filtered.Count - 1, $start + $MaxVisible - 1)
        $lastGroup = ''

        for ($index = $start; $index -le $end; $index++) {
            $item = $filtered[$index]
            if ($item.Group -and $item.Group -ne $lastGroup) {
                [void]$lines.Add(('-- ' + $item.Group + ' --'))
                $lastGroup = $item.Group
            }
            $marker = if ($index -eq $selected) { '>' } else { ' ' }
            $line = ('{0} {1} {2}' -f $marker, $item.Marker, $item.Label)
            [void]$lines.Add($line)
            [void]$lines.Add(('    ' + $item.Description))
        }

        if ($rendered -gt 0) { [Console]::SetCursorPosition(0, $top) }
        else { $top = [Console]::CursorTop }
        $lineIndex = 0
        foreach ($line in $lines) {
            Write-Host "`e[2K" -NoNewline
            if ($line.StartsWith('-- ') -or $line.StartsWith('Buscar:') -or $line.StartsWith('Flechas:')) {
                Write-ECColor $line 'DarkGray'
            }
            elseif ($line.StartsWith('> ')) {
                Write-ECColor $line 'Cyan'
            }
            else {
                Write-Host $line
            }
            $lineIndex++
        }
        while ($rendered -gt $lineIndex) {
            Write-Host "`e[2K"
            $rendered--
        }
        $rendered = $lineIndex
        [Console]::SetCursorPosition(0, $top + $rendered)

        $key = [Console]::ReadKey($true)
        if ($key.Key -eq [ConsoleKey]::UpArrow) {
            $selected = [Math]::Max(0, $selected - 1)
            continue
        }
        if ($key.Key -eq [ConsoleKey]::DownArrow) {
            $selected = [Math]::Min($filtered.Count - 1, $selected + 1)
            continue
        }
        if ($key.Key -eq [ConsoleKey]::Home) {
            $selected = 0
            continue
        }
        if ($key.Key -eq [ConsoleKey]::End) {
            $selected = $filtered.Count - 1
            continue
        }
        if ($key.Key -eq [ConsoleKey]::Enter) { return $filtered[$selected] }
        if ($key.Key -eq [ConsoleKey]::Escape) { return $null }
        if ($key.Key -eq [ConsoleKey]::Backspace) {
            if ($query.Length -gt 0) { $query = $query.Substring(0, $query.Length - 1) }
            $selected = 0
            continue
        }
        if ($OnToggleFavorite -and $key.Key -eq [ConsoleKey]::F -and (($key.Modifiers -band [ConsoleModifiers]::Control) -ne 0)) {
            & $OnToggleFavorite $filtered[$selected]
            $selected = 0
            continue
        }
        if ($key.KeyChar -and [int]$key.KeyChar -ge 32) {
            $query += $key.KeyChar
            $selected = 0
        }
    }
}

function Select-ECModelInteractive {
    param([object]$Config = (Get-ECConfig))

    $build = { Get-ECModelOptions -Config $Config }
    $items = @(& $build)
    if ($items.Count -eq 0) {
        Write-ECColor 'No hay modelos GGUF instalados en models/.' 'Yellow'
        return $null
    }

    $toggle = {
        param($item)
        if (-not $item -or -not $item.Value) { return }
        [void](Toggle-ECFavoriteModel -Id ([string]$item.Value.Id))
    }

    $selected = Select-ECMenuItem -Items $items -Title 'Seleccionar modelo (* activo, + favorito)' -RefreshItems $build -OnToggleFavorite $toggle
    if (-not $selected) { return $null }
    return $selected.Value
}

function Get-ECAgentOptions {
    param([switch]$SelectableOnly)
    $options = @()
    foreach ($agent in @(Get-ECAgents)) {
        if ($SelectableOnly -and -not (Test-ECAgentSelectable -AgentName ([string]$agent.name))) { continue }
        $marker = if ($agent.name -ieq (Get-ECRuntime 'Agent')) { '*' } else { ' ' }
        $mode = Get-ECAgentMode -AgentName ([string]$agent.name)
        $options += [pscustomobject]@{
            Value       = [string]$agent.name
            Label       = ([string]$agent.label + ' (' + [string]$agent.name + ')')
            Description = ([string]$agent.description + ' | modo: ' + $mode)
            Group       = 'Agentes'
            Marker      = $marker
            SearchText = (([string]$agent.name) + ' ' + ([string]$agent.label) + ' ' + ([string]$agent.description) + ' ' + $mode)
        }
    }
    return @($options)
}

function Get-ECWorkspaceOptions {
    $current = Get-ECWorkspaceRoot
    $items = New-Object System.Collections.ArrayList
    $seen = @{}

    function Add-ECWorkspaceOption {
        param([string]$Path, [string]$Label, [string]$Group, [string]$Value = '')
        if (-not $Path -and -not $Value) { return }
        $full = if ($Value) { $Value } else { $Path }
        $key = $full.ToLowerInvariant()
        if ($seen.ContainsKey($key)) { return }
        $seen[$key] = $true
        $description = if ($Value -and $Value -eq '__manual__') { 'Ingresar o pegar una ruta' } else { $full }
        [void]$items.Add([pscustomobject]@{
            Value       = $full
            Label       = $Label
            Description = $description
            Group       = $Group
            Marker      = ' '
            SearchText = ($Label + ' ' + $full + ' ' + $Group)
        })
    }

    # Nombre legible de la carpeta: las raices (C:\) no tienen nombre de archivo.
    function Get-ECWorkspaceLeaf {
        param([string]$Path)
        if (-not $Path) { return $Path }
        $trimmed = $Path.TrimEnd('\', '/')
        if (-not $trimmed) { return $Path }
        $name = [System.IO.Path]::GetFileName($trimmed)
        if ($name) { return $name }
        return $trimmed
    }

    Add-ECWorkspaceOption -Path $current -Label (Get-ECWorkspaceLeaf $current) -Group 'Actual'

    $state = Get-ECUiState
    foreach ($recent in @($state.recentWorkspaces)) {
        $path = [string]$recent.path
        if (-not $path -or -not (Test-Path -LiteralPath $path -PathType Container)) { continue }
        if ($path -ieq $current) { continue }
        Add-ECWorkspaceOption -Path $path -Label (Get-ECWorkspaceLeaf $path) -Group 'Recientes'
    }

    $parent = Split-Path -Parent $current
    if ($parent) { Add-ECWorkspaceOption -Path $parent -Label '.. (carpeta padre)' -Group 'Carpetas' }

    $shortcuts = @($HOME, (Join-Path $HOME 'Desktop'), (Join-Path $HOME 'Documents'), (Join-Path $HOME 'Downloads'))
    foreach ($path in $shortcuts) {
        if (Test-Path -LiteralPath $path -PathType Container) {
            Add-ECWorkspaceOption -Path $path -Label (Get-ECWorkspaceLeaf $path) -Group 'Atajos'
        }
    }

    if (Test-Path -LiteralPath $current -PathType Container) {
        foreach ($dir in @(Get-ChildItem -LiteralPath $current -Directory -ErrorAction SilentlyContinue | Sort-Object Name | Select-Object -First 60)) {
            Add-ECWorkspaceOption -Path $dir.FullName -Label $dir.Name -Group 'Subcarpetas'
        }
    }

    Add-ECWorkspaceOption -Path '' -Label 'Escribir otra ruta...' -Group 'Acciones' -Value '__manual__'
    return @($items)
}

function Select-ECWorkspaceInteractive {
    $build = { Get-ECWorkspaceOptions }
    $items = @(& $build)
    $selected = Select-ECMenuItem -Items $items -Title 'Seleccionar ruta de trabajo (workspace)' -AllowCustomPath -Kind 'workspace'
    if (-not $selected) { return $null }

    $path = [string]$selected.Value
    if ($path -eq '__manual__') {
        $path = Read-ECUserInput -Prompt 'Ruta del workspace'
        if ([string]::IsNullOrWhiteSpace($path)) { return $null }
    }
    return (Set-ECWorkspace -Path $path)
}

function Show-ECContextBar {
    param(
        [string]$Agent,
        [object]$Config = (Get-ECConfig)
    )

    $modelId = [string](Get-ECRuntime 'ModelId')
    if (-not $modelId) {
        $active = Get-ECActiveModel -Config $Config
        if ($active) { $modelId = [string]$active.Id }
    }
    if (-not $modelId) { $modelId = [System.IO.Path]::GetFileName([string]$Config.provider.model) }

    $workspace = Get-ECWorkspaceRoot
    Write-ECColor '  ' $Config.theme.muted -NoNewline
    Write-ECColor $Agent $Config.theme.secondary -NoNewline
    Write-ECColor '  |  ' $Config.theme.muted -NoNewline
    Write-ECColor $modelId $Config.theme.primary -NoNewline
    Write-ECColor '  |  ' $Config.theme.muted -NoNewline
    Write-ECColor $workspace $Config.theme.muted -NoNewline
    Write-ECColor '  |  ' $Config.theme.muted -NoNewline
    $webLabel = if (Test-ECWebEnabled -Config $Config) { 'RED ON' } else { 'RED OFF' }
    Write-ECColor $webLabel $(if (Test-ECWebEnabled -Config $Config) { 'Green' } else { 'DarkGray' })

    try {
        [Console]::Title = ('{0} | {1} | {2} | {3} | {4}' -f $Config.brand.name, $Agent, $modelId, $webLabel, $workspace)
    }
    catch { }
}

Export-ModuleMember -Function @(
    'Get-ECUiStatePath', 'Get-ECUiState', 'Save-ECUiState',
    'Resolve-ECWorkspacePath', 'Set-ECWorkspace', 'Add-ECRecentWorkspace', 'Get-ECRecentWorkspaces',
    'Get-ECOpenWorkspaces', 'Add-ECOpenWorkspace', 'Remove-ECOpenWorkspace', 'Set-ECOpenWorkspaceActive',
    'Get-ECWorkspaceSessionName', 'Save-ECWorkspaceSession', 'Load-ECWorkspaceSession',
    'Get-ECMaximumTabs', 'Get-ECTabs', 'Add-ECTab', 'Remove-ECTab', 'Set-ECTabActive',
    'Get-ECTabSessionName', 'Save-ECTabSession', 'Load-ECTabSession',
    'Add-ECRecentModel', 'Toggle-ECFavoriteModel',
    'Get-ECModelCatalog', 'Get-ECActiveModel', 'Resolve-ECModelSelection',
    'Get-ECModelOptions', 'Set-ECActiveModel',
    'Select-ECMenuItem', 'Select-ECModelInteractive',
    'Get-ECAgentOptions', 'Get-ECWorkspaceOptions', 'Select-ECWorkspaceInteractive', 'Show-ECContextBar'
)
