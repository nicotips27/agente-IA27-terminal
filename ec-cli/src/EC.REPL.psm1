# EC.REPL.psm1 - Bucle interactivo y comandos de barra estilo opencode.
# Codigo ASCII para compatibilidad con Windows PowerShell 5.1.

# Identidad visual IR3C5.CORE / ESTALINGRADO CORP.
# El arte es ASCII puro para no depender de la codepage de la consola.
function Get-ECIr3c5Art {
    @(
        '                 ####',
        '        ##       ####       ##',
        '         ####    #####    ####',
        '           #### ##### ####',
        '             ##########',
        '    ##        ##########        ##',
        '      ####   ###########   ####',
        '        ###################',
        '   ################################',
        '        ###################',
        '      ####   ###########   ####',
        '    ##        ##########        ##',
        '             ##########',
        '           #### ##### ####',
        '         ####    #####    ####',
        '        ##       ####       ##',
        '                 ####'
    )
}

function Get-ECStatusModelLabel {
    param([object]$Config = (Get-ECConfig))

    $modelId = [string](Get-ECRuntime 'ModelId')
    if (-not $modelId) {
        $active = Get-ECActiveModel -Config $Config
        if ($active) { $modelId = [string]$active.Id }
    }
    if (-not $modelId) { $modelId = [System.IO.Path]::GetFileName([string]$Config.provider.model) }
    return $modelId
}

# Panel de estado: modelo, origen, motor y ayuda rapida.
# Se vuelve a dibujar cuando cambia el modelo, el workspace o la red.
function Show-ECStatusPanel {
    param(
        [object]$Config = (Get-ECConfig),
        [switch]$NoHints
    )

    $sep = '  ' + ('-' * 72)
    $dot = [string][char]0x00B7
    $webEnabled = Test-ECWebEnabled -Config $Config
    $netLabel = if ($webEnabled) { 'on' } else { 'off' }
    $terminal = [string]$Config.brand.terminal
    if (-not $terminal) { $terminal = ([string]$Config.brand.name).ToUpperInvariant() + ' TERMINAL' }

    Write-ECColor ('  INTRA-NET :: {0} :: sistema local // canal seguro' -f $terminal) $Config.theme.secondary
    Write-ECColor $sep $Config.theme.muted

    Write-ECColor '  modelo  : ' $Config.theme.muted -NoNewline
    Write-ECColor (Get-ECStatusModelLabel -Config $Config) $Config.theme.primary

    Write-ECColor '  origen  : ' $Config.theme.muted -NoNewline
    Write-ECColor (Get-ECWorkspaceRoot) $Config.theme.secondary

    Write-ECColor '  motor   : ECnet local // net: ' $Config.theme.muted -NoNewline
    Write-ECColor $netLabel $(if ($webEnabled) { $Config.theme.secondary } else { $Config.theme.warning }) -NoNewline
    Write-ECColor ' // internet bajo autorizacion' $Config.theme.muted

    Write-ECColor $sep $Config.theme.muted
    if (-not $NoHints) {
        Write-ECColor ('  /help ayuda {0} /clear limpiar {0} /use <modelo> cambiar {0} /harness <mision> {0} /exit salir' -f $dot) $Config.theme.muted
    }
}

function Show-ECBanner {
    param([object]$Config)

    Write-ECColor ''
    Write-ECColor '//============================== IR3C5.CORE ==============================//' $Config.theme.muted
    foreach ($line in (Get-ECIr3c5Art)) {
        Write-ECColor ('  ' + $line) $Config.theme.primary
    }
    Write-ECColor '//============================== ESTALINGRADO CORP ======================//' $Config.theme.muted
    Show-ECStatusPanel -Config $Config
    Write-ECColor ''
}

function Get-ECActionsFromText {
    param([string]$Text)
    $actions = @()
    if ([string]::IsNullOrWhiteSpace($Text)) { return $actions }

    $pattern = [regex]'<ec-action>\s*([\s\S]*?)\s*</ec-action>'
    foreach ($match in $pattern.Matches($Text)) {
        $raw = $match.Groups[1].Value
        try {
            $parsed = $raw | ConvertFrom-Json
            $actions += [pscustomobject]@{
                name      = [string]$parsed.name
                arguments = $parsed.arguments
                raw       = $raw
                error     = ''
            }
        }
        catch {
            $actions += [pscustomobject]@{
                name      = '__invalid__'
                arguments = $null
                raw       = $raw
                error     = $_.Exception.Message
            }
        }
    }
    foreach ($action in $actions) { $action }
}

function Read-ECKnowledgeToken {
    param([string]$TokenEnv = 'HF_TOKEN')

    if ($TokenEnv -notmatch '^[A-Za-z_][A-Za-z0-9_]*$') {
        throw 'El nombre de la variable de entorno del token no es valido.'
    }
    $handler = Get-ECRuntime 'KnowledgeTokenHandler'
    $provided = $null
    if ($handler) {
        $provided = & $handler
    }
    else {
        $provided = Read-Host ("{0} (oculto)" -f $TokenEnv) -AsSecureString
    }

    $token = ''
    if ($provided -is [System.Security.SecureString]) {
        $tokenPtr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($provided)
        try { $token = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($tokenPtr) }
        finally {
            [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($tokenPtr)
            $provided.Dispose()
        }
    }
    else {
        $token = [string]$provided
    }
    if ([string]::IsNullOrWhiteSpace($token)) {
        throw 'No se ingreso un token de Hugging Face.'
    }
    return $token
}

function Invoke-ECAgentTurn {
    param(
        [System.Collections.ArrayList]$Messages,
        [string]$AgentName,
        [object]$Config,
        [string]$Query = '',
        [switch]$Quiet
    )

    $maxRounds = [int]$Config.generation.maxToolRounds
    Set-ECRuntime @{ Agent = $AgentName }
    [void](Invoke-ECAutoCompaction -Messages $Messages -Config $Config)
    $lastAnswer = ''
    $snapshotTurn = $null
    # Contador de acciones repetidas del turno: los modelos pequenos entran en
    # bucles (ej.: navegador abrir/cerrar una y otra vez) y quemarian las rondas.
    $actionLoopCounts = @{}

    $knowledgeMessageIndex = -1
    if ($Query) {
        try {
            $knowledge = Get-ECKnowledgeContext -Query $Query -Config $Config
            if ($knowledge -and $knowledge.Used) {
                $insertAt = $Messages.Count
                if ($Messages.Count -gt 0 -and $Messages[$Messages.Count - 1].role -eq 'user') {
                    $insertAt = $Messages.Count - 1
                }
                [void]$Messages.Insert($insertAt, (New-ECMessage 'user' ([string]$knowledge.Text)))
                $knowledgeMessageIndex = $insertAt

                $sources = @($knowledge.Results | ForEach-Object { [string]$_.Source } | Where-Object { $_ } | Select-Object -Unique)
                $sourceLabel = ($sources -join ', ')
                if ($sourceLabel.Length -gt 180) {
                    $sourceLabel = $sourceLabel.Substring(0, 180) + '...'
                }
                $resultCount = @($knowledge.Results).Count
                if (-not $Quiet) { Write-ECColor ("  [CONOCIMIENTO] {0} fragmento(s) local(es): {1}" -f $resultCount, $sourceLabel) $Config.theme.muted }
            }
        }
        catch {
            if (-not $Quiet) { Write-ECColor ("  [CONOCIMIENTO] No se pudo recuperar contexto local: {0}" -f $_.Exception.Message) $Config.theme.warning }
        }
    }

    try {
        for ($round = 1; $round -le $maxRounds; $round++) {
            if ((Get-ECRuntime 'CancelGeneration') -eq $true) {
                if (-not $Quiet) { Write-ECColor "`n[GENERACION CANCELADA]" $Config.theme.warning }
                return $lastAnswer
            }
            $answer = $null
            try {
                $answer = Invoke-ECChat -Messages $Messages.ToArray() -Config $Config -OnToken {
                    param($token)
                    if ((Get-ECRuntime 'CancelGeneration') -eq $true) {
                        throw 'CANCELLED'
                    }
                    if (-not $Quiet) { Write-ECColor $token 'Gray' -NoNewline }
                }
            }
            catch {
                if ($_.Exception.Message -eq 'CANCELLED') {
                    if (-not $Quiet) { Write-ECColor "`n[GENERACION CANCELADA]" $Config.theme.warning }
                    return $lastAnswer
                }
                if (-not $Quiet) { Write-ECColor "`n[ERROR] $($_.Exception.Message)" $Config.theme.error }
                return $lastAnswer
            }
            if (-not $Quiet) { Write-ECColor '' }
            $lastAnswer = [string]$answer.Text
            $assistantIndex = $Messages.Count
            [void]$Messages.Add((New-ECMessage 'assistant' $lastAnswer))
            $snapshotTurn = New-ECSnapshotTurn -MessageCountBefore $assistantIndex -AssistantText $lastAnswer -Config $Config

            $actions = @(Get-ECActionsFromText $lastAnswer)
            if ($actions.Count -eq 0) { return $lastAnswer }

            foreach ($action in $actions) {
                if ((Get-ECRuntime 'CancelGeneration') -eq $true) {
                    if (-not $Quiet) { Write-ECColor "`n[GENERACION CANCELADA]" $Config.theme.warning }
                    return $lastAnswer
                }
                if ($action.name -eq '__invalid__') {
                    if (-not $Quiet) { Write-ECColor "  [ERROR] Bloque de accion invalido: $($action.error)" $Config.theme.error }
                    [void]$Messages.Add((New-ECMessage 'user' "<ec-tool-result name=`"error`">JSON invalido: $($action.error)</ec-tool-result>"))
                    continue
                }
                # Deteccion de bucle: si la misma accion con los mismos argumentos
                # se repite dentro del mismo turno, se corta antes de gastar rondas.
                # Cuenta tambien las acciones denegadas: un modelo que insiste en una
                # herramienta bloqueada debe ser cortado igual.
                $actionSignature = $action.name + '|' + ($action.arguments | ConvertTo-Json -Compress -Depth 5)
                if (-not $actionLoopCounts.ContainsKey($actionSignature)) { $actionLoopCounts[$actionSignature] = 0 }
                $actionLoopCounts[$actionSignature]++
                if ($actionLoopCounts[$actionSignature] -ge 2) {
                    if (-not $Quiet) { Write-ECColor ("  [BUCLE] La accion '{0}' se repite en este turno: se corto la generacion." -f $action.name) $Config.theme.warning }
                    [void]$Messages.Add((New-ECMessage 'user' (
                        "<ec-tool-result name=`"{0}`">BUCLE DETECTADO: ya ejecutaste dos veces esta misma accion con los mismos argumentos en este turno. NO la repitas ni la reintentes. Responde ahora SOLO con texto en espanol: explica brevemente que hiciste y que falta.</ec-tool-result>" -f $action.name)))
                    return $lastAnswer
                }

                if (-not (Test-ECAgentPermission -AgentName $AgentName -ToolName $action.name)) {
                    if (-not $Quiet) { Write-ECColor "  [DENEGADO] El agente $AgentName no puede usar '$($action.name)'" $Config.theme.error }
                    [void]$Messages.Add((New-ECMessage 'user' "<ec-tool-result name=`"$($action.name)`">DENEGADO por permisos del agente.</ec-tool-result>"))
                    continue
                }
                $arguments = ConvertTo-ECHashtable $action.arguments

                if (-not $Quiet) { Write-ECColor ("  > herramienta: {0}" -f $action.name) $Config.theme.primary }
                $result = Invoke-ECTool -Name $action.name -Arguments $arguments -Config $Config
                $preview = [string]$result
                if ($preview.Length -gt 4000) { $preview = $preview.Substring(0, 4000) + '...[TRUNCADO]' }
                if (-not $Quiet) { Write-ECColor $preview $Config.theme.muted }

                # Una accion cancelada por el usuario NO se reintenta: se lo informamos
                # al modelo como senal de alto y cortamos el turno para evitar bucles.
                if ($preview -like 'Cancelado por el usuario*') {
                    if (-not $Quiet) { Write-ECColor "  [CANCELADO] El usuario cancelo la accion. No se reintentara." $Config.theme.warning }
                    [void]$Messages.Add((New-ECMessage 'user' (
                        "<ec-tool-result name=`"{0}`">CANCELADO POR EL USUARIO. No repitas esta accion ni la reintentes. Explica brevemente en espanol que la accion fue cancelada y espera nuevas instrucciones.</ec-tool-result>" -f $action.name)))
                    return $lastAnswer
                }

                [void]$Messages.Add((New-ECMessage 'user' ("<ec-tool-result name=`"{0}`">`n{1}`n</ec-tool-result>" -f $action.name, $preview)))
            }
            if ($snapshotTurn) {
                [void](Complete-ECSnapshotTurn -Turn $snapshotTurn -Messages $Messages.ToArray() -Config $Config)
                $snapshotTurn = $null
            }
        }
        if (-not $Quiet) { Write-ECColor "[AVISO] Se alcanzo el maximo de rondas de herramientas ($maxRounds)." $Config.theme.warning }
        return $lastAnswer
    }
    finally {
        if ($snapshotTurn) {
            [void](Complete-ECSnapshotTurn -Turn $snapshotTurn -Messages $Messages.ToArray() -Config $Config)
        }
        if ($knowledgeMessageIndex -ge 0 -and $Messages.Count -gt $knowledgeMessageIndex) {
            [void]$Messages.RemoveAt($knowledgeMessageIndex)
        }
    }
}

function Show-ECModelList {
    param([object]$Config)
    $catalog = @(Get-ECModelCatalog -Config $Config)
    if ($catalog.Count -eq 0) {
        Write-ECColor 'No hay modelos GGUF en models/ ni proveedores API en config/apiProviders.' $Config.theme.warning
        return
    }

    $active = Get-ECActiveModel -Config $Config -Catalog $catalog
    foreach ($model in @($catalog | Sort-Object Kind, ProviderName, Name, ModelId)) {
        $marker = if ($active -and $model.Id -ieq $active.Id) { '*' } else { ' ' }
        $kindLabel = if ($model.Kind -eq 'api') { 'API' } else { 'local' }
        $detail = if ($model.Kind -eq 'api') { if ($model.ApiKeyReady) { 'clave OK' } else { 'falta ' + $model.ApiKeyEnv } } else { $model.SizeLabel }
        Write-ECColor (" {0} {1,-42} [{2}]" -f $marker, $model.Id, $kindLabel) $Config.theme.secondary
        Write-ECColor ("    {0} | {1} | {2} ctx | {3}" -f $model.Name, $detail, $model.ContextLabel, $model.License) $Config.theme.muted
    }
}

function Show-ECWorkspaceList {
    param([object]$Config)
    Write-ECColor ("  Actual   : {0}" -f (Get-ECWorkspaceRoot)) $Config.theme.secondary
    $recents = @(Get-ECRecentWorkspaces)
    if ($recents.Count -eq 0) {
        Write-ECColor '  Recientes: ninguno' $Config.theme.muted
        return
    }
    foreach ($recent in $recents) {
        Write-ECColor ("  Reciente : {0}" -f $recent.path) $Config.theme.muted
    }
}

function Invoke-ECModelSelection {
    param(
        [object]$Config,
        [string]$Selection = ''
    )

    try {
        $catalog = @(Get-ECModelCatalog -Config $Config)
        $model = $null
        if ($Selection) {
            $model = Resolve-ECModelSelection -Selection $Selection -Config $Config -Catalog $catalog
            if (-not $model) { throw "Modelo no encontrado: $Selection" }
        }
        else {
            $model = Select-ECModelInteractive -Config $Config
            if (-not $model) { return $false }
        }

        $active = Get-ECActiveModel -Config $Config -Catalog $catalog
        if ($active -and $active.Id -ieq $model.Id) {
            Write-ECColor ('  [MODELO] SIN CAMBIOS: {0}' -f $model.Id) $Config.theme.muted
            return $true
        }

        Write-ECColor ('  [MODELO] CAMBIANDO: {0}' -f $model.Id) $Config.theme.muted
        $result = Set-ECActiveModel -Model $model -Config $Config
        $detail = if ($model.Kind -eq 'api') { 'API ' + $model.ProviderName } else { $model.SizeLabel }
        Write-ECColor ('  [MODELO] ACTIVO: {0} ({1})' -f $model.Id, $detail) $Config.theme.primary
        Show-ECStatusPanel -Config $config
        return $true
    }
    catch {
        Write-ECColor "[ERROR] $($_.Exception.Message)" $Config.theme.error
        return $false
    }
}

function Show-ECHelp {
    Write-ECColor 'Comandos disponibles:' 'Cyan'
    $rows = @(
        ('/help', 'Muestra esta ayuda'),
        ('/commands', 'Lista comandos integrados y personalizados'),
        ('/skills', 'Lista los skills disponibles'),
        ('/agents', 'Lista los agentes y sus modos'),
        ('/agent <nombre>', 'Cambia a un agente primary o all'),
        ('/tools', 'Lista las herramientas del agente actual'),
        ('/status', 'Estado del modelo local y del workspace'),
        ('/models', 'Abre el selector de modelos (provider/model)'),
        ('/models list', 'Lista los modelos GGUF instalados'),
        ('/model <provider/model>', 'Cambia de modelo (reinicia el proveedor)'),
        ('/use <provider/model>', 'Alias de /model: cambia el modelo activo'),
        ('/workspace', 'Abre el selector de ruta de trabajo'),
        ('/workspace <ruta>', 'Cambia el workspace permitido'),
        ('/path <ruta>', 'Alias rapido de /workspace'),
        ('/tab new|list|close|next|prev|switch', 'Gestiona pestañas de conversacion'),
        ('/network [on|off|status|test]', 'Gestiona el acceso web de la sesion'),
        ('/knowledge status|search|download|reindex', 'Gestiona la base local de seguridad'),
        ('/scan <target> [quick|standard]', 'Escaneo activo autorizado'),
        ('/router [mision]', 'Auditoria defensiva del router propio'),
        ('/session new|list|save|load', 'Gestiona sesiones'),
        ('/clear', 'Limpia la conversacion actual'),
        ('/compact', ' compacta el historial actual'),
        ('/undo', 'Revierte el ultimo turno con snapshot'),
        ('/redo', 'Reaplica el ultimo turno deshecho'),
        ('/harness <mision>', 'Envia una mision al agente activo'),
        ('/permissions', 'Muestra la politica y las reglas finas'),
        ('/audit [n]', 'Ultimos n eventos de auditoria'),
        ('/config', 'Muestra la configuracion efectiva'),
        ('/history', 'Muestra el historial de comandos'),
        ('/exit', 'Cierra la consola')
    )
    foreach ($row in $rows) {
        Write-ECColor ('  {0,-34} {1}' -f $row[0], $row[1]) 'Gray'
    }
    Write-ECColor '' 'Gray'
    Write-ECColor 'Atajos de consola: Ctrl+L limpia, Ctrl+P lista comandos, Shift+Tab cambia de agente.' 'Gray'
}

function Get-ECSelectableAgentNames {
    $names = @()
    foreach ($option in @(Get-ECAgentOptions -SelectableOnly)) {
        $names += [string]$option.Value
    }
    return @($names)
}

function Set-ECConsoleAgent {
    param([hashtable]$Context, [string]$AgentName)
    $agent = Get-ECAgent $AgentName
    if (-not $agent) { return $false }
    if (-not (Test-ECAgentSelectable -AgentName $AgentName)) { return $false }
    $Context.Agent = [string]$agent.name
    Set-ECRuntime @{ Agent = $Context.Agent }
    if ($Context.Messages -and $Context.Messages.Count -gt 0) {
        $Context.Messages[0] = New-ECMessage 'system' (Get-ECAgentSystemPrompt -Name $Context.Agent -Config $Context.Config)
    }
    Write-ECColor ("Agente activo: {0} ({1}, modo {2})" -f $agent.label, $agent.name, (Get-ECAgentMode -AgentName $AgentName)) $Context.Config.theme.secondary
    return $true
}

function Invoke-ECNextSelectableAgent {
    param([hashtable]$Context)
    $names = @(Get-ECSelectableAgentNames)
    if ($names.Count -eq 0) { return $false }
    $current = [string]$Context.Agent
    $index = -1
    for ($i = 0; $i -lt $names.Count; $i++) {
        if ($names[$i] -ieq $current) { $index = $i; break }
    }
    $next = $names[(($index + 1) % $names.Count)]
    return (Set-ECConsoleAgent -Context $Context -AgentName $next)
}

function Show-ECCommandPalette {
    param([object]$Config)
    $entries = @(Get-ECSlashCommands -Config $Config)
    Write-ECColor 'Comandos slash:' 'Cyan'
    foreach ($entry in $entries) {
        $source = if ($entry.Source -eq 'custom') { 'custom' } else { 'built-in' }
        Write-ECColor ("  {0,-30} {1,-8} {2}" -f $entry.Name, $source, $entry.Description) $Config.theme.secondary
    }
}

function Get-ECConsoleContext {
    return $script:ECConsoleContext
}

function Register-ECConsoleShortcuts {
    param([hashtable]$Context)
    $script:ECConsoleContext = $Context
    $setter = Get-Command -Name 'Set-PSReadLineKeyHandler' -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $setter) { return $false }
    try {
        Set-PSReadLineKeyHandler -Key 'Ctrl+l' -ScriptBlock {
            try { [Console]::Clear() } catch { }
        } -BriefDescription 'EC: limpiar' -Description 'Limpia la consola de EC CLI'
        Set-PSReadLineKeyHandler -Key 'Ctrl+p' -ScriptBlock {
            try {
                $ctx = Get-ECConsoleContext
                if ($ctx) { Show-ECCommandPalette -Config $ctx.Config }
            }
            catch { }
        } -BriefDescription 'EC: comandos' -Description 'Lista los comandos slash disponibles'
        Set-PSReadLineKeyHandler -Key 'Shift+Tab' -ScriptBlock {
            try {
                $ctx = Get-ECConsoleContext
                if ($ctx) { [void](Invoke-ECNextSelectableAgent -Context $ctx) }
            }
            catch { }
        } -BriefDescription 'EC: agente' -Description 'Cambia al siguiente agente primary/all'
        return $true
    }
    catch {
        return $false
    }
}

function Set-ECActiveTab {
    param(
        [string]$Id,
        [hashtable]$Context
    )

    $state = Get-ECUiState
    $currentId = [string]$state.activeTabId
    $modelId = [string](Get-ECRuntime 'ModelId')
    if (-not [string]::IsNullOrWhiteSpace($currentId)) {
        try {
            Save-ECTabSession -Id $currentId -Messages @($Context.Messages.ToArray()) -Agent ([string]$Context.Agent) -Model $modelId | Out-Null
        }
        catch { }
    }
    else {
        $previous = Get-ECWorkspaceRoot
        if (-not [string]::IsNullOrWhiteSpace($previous)) {
            try { Save-ECWorkspaceSession -Messages @($Context.Messages.ToArray()) -Agent ([string]$Context.Agent) -Model $modelId -Workspace $previous | Out-Null } catch { }
        }
    }

    $tab = @(Get-ECTabs | Where-Object { [string]$_.id -ieq $Id } | Select-Object -First 1)
    if ($tab.Count -eq 0) { throw "No existe la pestaña '$Id'" }
    $target = $tab[0]

    if (-not [string]::IsNullOrWhiteSpace([string]$target.workspace)) {
        $workspace = Set-ECWorkspace -Path ([string]$target.workspace)
        Add-ECOpenWorkspace -Path $workspace | Out-Null
        Set-ECOpenWorkspaceActive -Path $workspace | Out-Null
    }

    $loaded = Load-ECTabSession -Id ([string]$target.id) -Config $Context.Config
    $messages = New-Object System.Collections.ArrayList
    if ($loaded) {
        foreach ($item in @($loaded.messages)) { [void]$messages.Add($item) }
        if (-not [string]::IsNullOrWhiteSpace([string]$loaded.agent)) {
            $candidate = Get-ECAgent -Name ([string]$loaded.agent)
            if ($candidate -and (Test-ECAgentSelectable -AgentName ([string]$candidate.name))) {
                $Context.Agent = [string]$candidate.name
                Set-ECRuntime @{ Agent = $Context.Agent }
            }
        }
    }
    else {
        [void]$messages.Add((New-ECMessage 'system' (Get-ECAgentSystemPrompt -Name $Context.Agent -Config $Context.Config)))
    }
    if (@($messages | Where-Object { $_.role -eq 'system' }).Count -eq 0) {
        $messages.Insert(0, (New-ECMessage 'system' (Get-ECAgentSystemPrompt -Name $Context.Agent -Config $Context.Config)))
    }
    $Context.Messages = $messages
    Set-ECTabActive -Id ([string]$target.id) | Out-Null
    return $target
}

function Set-ECActiveProjectWorkspace {
    param(
        [string]$Path,
        [hashtable]$Context
    )

    $previous = Get-ECWorkspaceRoot
    if (-not [string]::IsNullOrWhiteSpace($previous)) {
        $modelId = [string](Get-ECRuntime 'ModelId')
        try {
            Save-ECWorkspaceSession -Messages @($Context.Messages.ToArray()) -Agent ([string]$Context.Agent) -Model $modelId -Workspace $previous | Out-Null
        }
        catch { }
    }

    $workspace = Set-ECWorkspace -Path $Path
    Add-ECOpenWorkspace -Path $workspace | Out-Null
    Set-ECOpenWorkspaceActive -Path $workspace | Out-Null

    $loaded = Load-ECWorkspaceSession -Workspace $workspace -Config $Context.Config
    if ($loaded) {
        $messages = New-Object System.Collections.ArrayList
        foreach ($item in @($loaded.messages)) { [void]$messages.Add($item) }
        $Context.Messages = $messages
        if (-not [string]::IsNullOrWhiteSpace([string]$loaded.agent)) {
            $candidate = Get-ECAgent -Name ([string]$loaded.agent)
            if ($candidate -and (Test-ECAgentSelectable -AgentName ([string]$candidate.name))) {
                $Context.Agent = [string]$candidate.name
                Set-ECRuntime @{ Agent = $Context.Agent }
            }
        }
        $Context.Messages[0] = New-ECMessage 'system' (Get-ECAgentSystemPrompt -Name $Context.Agent -Config $Context.Config)
    }
    else {
        $messages = New-Object System.Collections.ArrayList
        [void]$messages.Add((New-ECMessage 'system' (Get-ECAgentSystemPrompt -Name $Context.Agent -Config $Context.Config)))
        $Context.Messages = $messages
    }
    return $workspace
}

function Save-ECActiveConversation {
    <#
        Persiste la conversacion activa. Se llama despues de cada turno y al
        salir, para que el usuario no pierda el hilo si cierra la aplicacion.
        Antes solo se guardaba al cambiar de pestaña o de proyecto, como efecto
        secundario de la navegacion: una conversacion larga se perdia al salir.
    #>
    param([hashtable]$Context)

    if (-not $Context) { return $false }
    $messages = @($Context.Messages.ToArray())
    if ($messages.Count -eq 0) { return $false }

    $modelId = [string](Get-ECRuntime 'ModelId')
    if ([string]::IsNullOrWhiteSpace($modelId)) {
        $active = Get-ECActiveModel -Config $Context.Config
        if ($active) { $modelId = [string]$active.Id }
    }
    $agent = [string]$Context.Agent
    $state = Get-ECUiState
    $tabId = [string]$state.activeTabId
    $saved = $false

    if (-not [string]::IsNullOrWhiteSpace($tabId)) {
        try {
            Save-ECTabSession -Id $tabId -Messages $messages -Agent $agent -Model $modelId | Out-Null
            $saved = $true
        }
        catch { }
    }

    $workspace = Get-ECWorkspaceRoot
    if (-not [string]::IsNullOrWhiteSpace($workspace)) {
        try {
            Save-ECWorkspaceSession -Messages $messages -Agent $agent -Model $modelId -Workspace $workspace | Out-Null
            $saved = $true
        }
        catch { }
    }
    return $saved
}

function Restore-ECActiveConversation {
    <#
        Recupera la conversacion guardada de la pestaña activa al arrancar.
        No llama a Set-ECActiveTab porque ese guardado antes de cargar y
        pisaria la sesion con el historial vacio.
    #>
    param([hashtable]$Context)

    if (-not $Context) { return $false }
    $state = Get-ECUiState
    $tabId = [string]$state.activeTabId
    if ([string]::IsNullOrWhiteSpace($tabId)) { return $false }

    $loaded = Load-ECTabSession -Id $tabId -Config $Context.Config
    if (-not $loaded) { return $false }

    $messages = New-Object System.Collections.ArrayList
    foreach ($item in @($loaded.messages)) { [void]$messages.Add($item) }
    if ($messages.Count -eq 0) { return $false }

    if (-not [string]::IsNullOrWhiteSpace([string]$loaded.agent)) {
        $candidate = Get-ECAgent -Name ([string]$loaded.agent)
        if ($candidate -and (Test-ECAgentSelectable -AgentName ([string]$candidate.name))) {
            $Context.Agent = [string]$candidate.name
            Set-ECRuntime @{ Agent = $Context.Agent }
        }
    }

    # El system prompt se reconstruye: el workspace o las instrucciones pueden
    # haber cambiado desde la ultima sesion guardada.
    $system = New-ECMessage 'system' (Get-ECAgentSystemPrompt -Name $Context.Agent -Config $Context.Config)
    if (@($messages | Where-Object { $_.role -eq 'system' }).Count -gt 0) { $messages[0] = $system }
    else { $messages.Insert(0, $system) }

    $Context.Messages = $messages
    return $true
}

function Invoke-ECKnowledgeBucketDownload {
    param([object]$Config)

    $root = Get-ECRoot
    $scriptPath = Join-Path $root 'scripts/Descargar-Corpus-Bucket.ps1'
    if (-not (Test-Path -LiteralPath $scriptPath -PathType Leaf)) {
        throw 'No se encontro scripts/Descargar-Corpus-Bucket.ps1.'
    }

    $powershell = Resolve-ECCommand 'powershell'
    if (-not $powershell) { throw 'No se encontro Windows PowerShell para descargar la base.' }

    $configPath = [string](Get-ECRuntime 'ConfigPath')
    if ([string]::IsNullOrWhiteSpace($configPath)) {
        $configPath = Join-Path $root 'config/ec.config.json'
    }
    $source = [string]$Config.knowledge.source
    if ($source -notmatch '^bucket:([A-Za-z0-9._-]+/[A-Za-z0-9._-]+)$') {
        throw 'knowledge.source no declara un bucket publico valido.'
    }
    $bucket = $Matches[1]
    $arguments = '-NoProfile -ExecutionPolicy Bypass -File "{0}" -Bucket "{1}" -ConfigPath "{2}"' -f $scriptPath, $bucket, $configPath
    $result = Invoke-ECProcess -FilePath $powershell -Arguments $arguments -WorkingDirectory $root -TimeoutSec 900
    if (-not ([string]$result -match '^\[EXIT 0\]')) {
        throw ("La descarga de la base publica fallo. {0}" -f [string]$result)
    }
    return [string]$result
}

function Invoke-ECSlashCommand {
    param([string]$Line, [hashtable]$Context)

    $body = $Line.TrimStart('/').Trim()
    $parts = $body -split '\s+', 2
    $command = $parts[0].ToLowerInvariant()
    $argument = if ($parts.Count -gt 1) { $parts[1].Trim() } else { '' }
    $config = $Context.Config

    $builtinCommands = @(Get-ECBuiltinCommandNames)
    if ($builtinCommands -notcontains $command) {
        $custom = @(Get-ECCustomCommands -Config $config | Where-Object { $_.Name -ieq ('/' + $command) })
        if ($custom.Count -gt 0) {
            $definition = $custom[0]
            $commandArguments = Split-ECCommandArguments -Text $argument
            $prompt = Expand-ECCommandTemplate -Template $definition.Template -ArgumentsText $argument -Arguments $commandArguments
            if ($definition.Agent) {
                $requestedAgent = Get-ECAgent $definition.Agent
                if (-not $requestedAgent -or -not (Test-ECAgentSelectable -AgentName $definition.Agent)) {
                    Write-ECColor ("El comando declara un agente no seleccionable: {0}" -f $definition.Agent) $config.theme.error
                    return $null
                }
                $Context.Agent = [string]$requestedAgent.name
                Set-ECRuntime @{ Agent = $Context.Agent }
                $Context.Messages[0] = New-ECMessage 'system' (Get-ECAgentSystemPrompt -Name $Context.Agent -Config $config)
            }
            if ($definition.Model) {
                $model = Resolve-ECModelSelection -Selection $definition.Model -Config $config
                if (-not $model) {
                    Write-ECColor ("El comando declara un modelo no encontrado: {0}" -f $definition.Model) $config.theme.error
                    return $null
                }
                [void](Invoke-ECModelSelection -Config $config -Selection $definition.Model)
            }
            $durablePrompt = ("[COMANDO PERSONALIZADO {0}]`n{1}" -f $definition.Name, $prompt)
            [void]$Context.Messages.Add((New-ECMessage 'user' $durablePrompt))
            Invoke-ECAgentTurn -Messages $Context.Messages -AgentName $Context.Agent -Config $config -Query $prompt
            return $null
        }
    }

    switch ($command) {
        'help' {
            Show-ECHelp
        }
        'commands' {
            foreach ($entry in @(Get-ECSlashCommands -Config $config)) {
                $source = if ($entry.Source -eq 'custom') { 'custom' } else { 'built-in' }
                Write-ECColor (" {0,-30} {1,-8} {2}" -f $entry.Name, $source, $entry.Description) $config.theme.secondary
            }
        }
        'skills' {
            $skills = @(Get-ECSkills -Config $config)
            if ($skills.Count -eq 0) {
                Write-ECColor 'No hay skills disponibles en .ec/skills.' $config.theme.muted
                break
            }
            foreach ($skill in $skills) {
                Write-ECColor (" {0,-24} {1}" -f $skill.Id, $skill.Description) $config.theme.secondary
            }
        }
        'agents' {
            foreach ($agent in (Get-ECAgents)) {
                $marker = if ($agent.name -ieq $Context.Agent) { '*' } else { ' ' }
                $mode = Get-ECAgentMode -AgentName ([string]$agent.name)
                Write-ECColor (" {0} {1,-10} modo={2,-8} {3}" -f $marker, $agent.name, $mode, $agent.description) $config.theme.secondary
            }
        }
        'agent' {
            if (-not $argument) {
                $selectedAgent = Select-ECMenuItem -Items @(Get-ECAgentOptions -SelectableOnly) -Title 'Seleccionar agente primary/all' -Kind 'agent'
                if (-not $selectedAgent) { break }
                $argument = [string]$selectedAgent.Value
            }
            $agent = Get-ECAgent $argument
            if (-not $agent) {
                Write-ECColor "Agente desconocido: $argument" $config.theme.error
                break
            }
            if (-not (Test-ECAgentSelectable -AgentName $argument)) {
                Write-ECColor ("El agente {0} es solo subagent y no se puede seleccionar." -f $argument) $config.theme.warning
                break
            }
            $Context.Agent = $agent.name
            Set-ECRuntime @{ Agent = $agent.name }
            $Context.Messages[0] = New-ECMessage 'system' (Get-ECAgentSystemPrompt -Name $agent.name -Config $config)
            Write-ECColor ("Agente activo: {0} ({1}, modo {2})" -f $agent.label, $agent.name, (Get-ECAgentMode -AgentName $argument)) $config.theme.secondary
        }
        'tools' {
            foreach ($entry in ((Get-ECToolRegistry).Values | Sort-Object Name)) {
                if (Test-ECAgentPermission -AgentName $Context.Agent -ToolName $entry.Name) {
                    Write-ECColor ('  ' + $entry.Prompt) $config.theme.secondary
                }
            }
        }
        'status' {
            $status = Get-ECProviderStatus
            $active = Get-ECActiveModel -Config $config
            Write-ECColor ("  Proveedor : {0}" -f $(if ($status.Running) { 'ACTIVO' } else { 'DETENIDO' })) $config.theme.secondary
            Write-ECColor ("  Modelo    : {0}" -f $(if ($active) { $active.Id } else { [System.IO.Path]::GetFileName([string]$config.provider.model) })) $config.theme.secondary
            Write-ECColor ("  Archivo   : {0}" -f $status.Model) $config.theme.muted
            Write-ECColor ("  Contexto  : {0} tokens" -f $config.provider.ctx) $config.theme.muted
            Write-ECColor ("  URL       : {0}" -f $status.Url) $config.theme.muted
            Write-ECColor ("  Agente    : {0}" -f $Context.Agent) $config.theme.secondary
            Write-ECColor ("  Workspace : {0}" -f (Get-ECWorkspaceRoot)) $config.theme.muted
            Write-ECColor ("  Red web   : {0}" -f $(if (Test-ECWebEnabled -Config $config) { 'HABILITADA' } else { 'DESHABILITADA' })) $config.theme.secondary
            $knowledgeStatus = Get-ECKnowledgeStatus -Config $config
            Write-ECColor ("  Conocimiento: {0} ({1} fragmentos)" -f $(if ($knowledgeStatus.IndexExists) { 'INDEXADO' } else { 'SIN INDICE' }), [int]$knowledgeStatus.ChunkCount) $config.theme.muted
        }
        'models' {
            if ($argument -ieq 'list') {
                Show-ECModelList -Config $config
                break
            }
            [void](Invoke-ECModelSelection -Config $config -Selection $argument)
        }
        'model' {
            if ($argument -ieq 'list') {
                Show-ECModelList -Config $config
                break
            }
            [void](Invoke-ECModelSelection -Config $config -Selection $argument)
        }
        'use' {
            if ($argument -ieq 'list') {
                Show-ECModelList -Config $config
                break
            }
            [void](Invoke-ECModelSelection -Config $config -Selection $argument)
        }
        'harness' {
            if (-not $argument) {
                Write-ECColor 'Uso: /harness <mision>' $config.theme.warning
                break
            }
            Write-ECColor ('  [HARNESS] MISION: {0}' -f $argument) $config.theme.primary
            [void]$Context.Messages.Add((New-ECMessage 'user' ("MISION: {0}" -f $argument)))
            Invoke-ECAgentTurn -Messages $Context.Messages -AgentName $Context.Agent -Config $config -Query $argument
        }
        'tab' {
            $action = 'list'
            $target = ''
            $parts = @($argument -split '\s+', 2)
            if ($parts.Count -ge 2 -and @('new', 'close', 'switch') -contains $parts[0].ToLowerInvariant()) {
                $action = $parts[0].ToLowerInvariant()
                $target = $parts[1].Trim()
            }
            elseif (@('new', 'close', 'switch', 'next', 'prev', 'list') -contains $argument.ToLowerInvariant()) {
                $action = $argument.ToLowerInvariant()
            }
            elseif ($argument) {
                $action = 'switch'
                $target = $argument
            }

            try {
                $maximum = Get-ECMaximumTabs -Config $config
                if ($action -eq 'new') {
                    $created = Add-ECTab -Title $target -Config $config
                    [void](Set-ECActiveTab -Id ([string]$created.id) -Context $Context)
                    Write-ECColor ("Pestana nueva: {0} ({1}/{2})" -f $created.title, @(Get-ECTabs).Count, $maximum) $config.theme.secondary
                }
                elseif ($action -eq 'close') {
                    $state = Get-ECUiState
                    $id = if ($target) { $target } else { [string]$state.activeTabId }
                    if (-not $id) { Write-ECColor 'No hay pestaña activa para cerrar.' $config.theme.muted; break }
                    try { Save-ECTabSession -Id $id -Messages @($Context.Messages.ToArray()) -Agent ([string]$Context.Agent) -Model ([string](Get-ECRuntime 'ModelId')) | Out-Null } catch { }
                    $nextId = Remove-ECTab -Id $id
                    if ($nextId) { [void](Set-ECActiveTab -Id $nextId -Context $Context) }
                    else {
                        $messages = New-Object System.Collections.ArrayList
                        [void]$messages.Add((New-ECMessage 'system' (Get-ECAgentSystemPrompt -Name $Context.Agent -Config $config)))
                        $Context.Messages = $messages
                    }
                    Write-ECColor 'Pestana cerrada.' $config.theme.secondary
                }
                elseif ($action -eq 'next' -or $action -eq 'prev') {
                    $tabs = @(Get-ECTabs)
                    if ($tabs.Count -lt 2) { Write-ECColor 'Solo hay una pestaña.' $config.theme.muted; break }
                    $activeId = [string](Get-ECUiState).activeTabId
                    $index = 0
                    for ($i = 0; $i -lt $tabs.Count; $i++) {
                        if ([string]$tabs[$i].id -ieq $activeId) { $index = $i; break }
                    }
                    $index = if ($action -eq 'next') { ($index + 1) % $tabs.Count } else { ($index - 1 + $tabs.Count) % $tabs.Count }
                    [void](Set-ECActiveTab -Id ([string]$tabs[$index].id) -Context $Context)
                }
                elseif ($action -eq 'switch') {
                    if (-not $target) { Write-ECColor 'Falta el id de la pestaña.' $config.theme.warning; break }
                    [void](Set-ECActiveTab -Id $target -Context $Context)
                }
                else {
                    $tabs = @(Get-ECTabs)
                    $activeId = [string](Get-ECUiState).activeTabId
                    Write-ECColor ("Pestañas: {0}/{1} (limite local: {2})" -f $tabs.Count, $tabs.Count, $maximum) $config.theme.secondary
                    foreach ($entry in $tabs) {
                        $marker = if ([string]$entry.id -ieq $activeId) { '*' } else { ' ' }
                        Write-ECColor (" {0} {1}  {2}  [{3}]" -f $marker, $entry.id, $entry.title, $entry.workspace) $config.theme.muted
                    }
                }
                Show-ECStatusPanel -Config $config
            }
            catch {
                Write-ECColor "[ERROR] $($_.Exception.Message)" $config.theme.error
            }
        }
        { $_ -in @('workspace', 'path', 'workdir') } {
            if ($argument -ieq 'list') {
                $openList = @(Get-ECOpenWorkspaces -Config $config)
                if ($openList.Count -eq 0) {
                    Write-ECColor 'No hay proyectos abiertos. Usa /workspace open <ruta>.' $config.theme.muted
                }
                else {
                    $activePath = Get-ECWorkspaceRoot
                    foreach ($entry in $openList) {
                        $marker = if ([string]$entry.path -ieq $activePath) { '*' } else { ' ' }
                        Write-ECColor (" {0} {1}" -f $marker, $entry.path) $config.theme.secondary
                    }
                }
                Show-ECWorkspaceList -Config $config
                break
            }

            try {
                $action = ''
                $target = $argument
                $parts = @($argument -split '\s+', 2)
                if ($parts.Count -ge 2 -and @('open', 'close', 'switch') -contains $parts[0].ToLowerInvariant()) {
                    $action = $parts[0].ToLowerInvariant()
                    $target = $parts[1].Trim()
                }
                elseif (@('open', 'close', 'switch', 'next', 'prev') -contains $argument.ToLowerInvariant()) {
                    $action = $argument.ToLowerInvariant()
                    $target = ''
                }

                if ($action -eq 'close') {
                    if (-not $target) { $target = Get-ECWorkspaceRoot }
                    $nextPath = Remove-ECOpenWorkspace -Path $target
                    Write-ECColor ("Proyecto cerrado: {0}" -f $target) $config.theme.secondary
                    if ($nextPath -and $nextPath -ine $target) {
                        [void](Set-ECActiveProjectWorkspace -Path $nextPath -Context $Context)
                        Write-ECColor ("Proyecto activo: {0}" -f $nextPath) $config.theme.secondary
                    }
                    Show-ECStatusPanel -Config $config
                    break
                }

                if ($action -eq 'next' -or $action -eq 'prev') {
                    $openList = @(Get-ECOpenWorkspaces -Config $config)
                    if ($openList.Count -lt 2) { Write-ECColor 'Solo hay un proyecto abierto.' $config.theme.muted; break }
                    $activePath = Get-ECWorkspaceRoot
                    $index = 0
                    for ($i = 0; $i -lt $openList.Count; $i++) {
                        if ([string]$openList[$i].path -ieq $activePath) { $index = $i; break }
                    }
                    $index = if ($action -eq 'next') { ($index + 1) % $openList.Count } else { ($index - 1 + $openList.Count) % $openList.Count }
                    $target = [string]$openList[$index].path
                }

                if (-not $target) {
                    $target = Select-ECWorkspaceInteractive
                    if (-not $target) { break }
                }

                $workspace = Set-ECActiveProjectWorkspace -Path $target -Context $Context
                Write-ECColor ("Proyecto activo: {0}" -f $workspace) $config.theme.secondary
                if (@(Get-ECOpenWorkspaces -Config $config).Count -gt 1) {
                    Write-ECColor 'Usa /workspace next, /workspace prev o Ctrl+Tab para cambiar de proyecto.' $config.theme.muted
                }
                Show-ECStatusPanel -Config $config
            }
            catch {
                Write-ECColor "[ERROR] $($_.Exception.Message)" $config.theme.error
            }
        }
        'network' {
            $networkAction = if ($argument) { $argument.ToLowerInvariant() } else { 'status' }
            switch ($networkAction) {
                'on' {
                    [void](Set-ECWebEnabled -Enabled $true -Config $config)
                    $Context.Messages[0] = New-ECMessage 'system' (Get-ECAgentSystemPrompt -Name $Context.Agent -Config $config)
                    Write-ECColor 'Red web: HABILITADA para esta sesion.' $config.theme.secondary
                    Write-ECColor 'Cada consulta o busqueda seguira requiriendo confirmacion.' $config.theme.muted
                    Show-ECStatusPanel -Config $config
                }
                'off' {
                    [void](Set-ECWebEnabled -Enabled $false -Config $config)
                    $Context.Messages[0] = New-ECMessage 'system' (Get-ECAgentSystemPrompt -Name $Context.Agent -Config $config)
                    Write-ECColor 'Red web: DESHABILITADA para esta sesion.' $config.theme.secondary
                    Show-ECStatusPanel -Config $config
                }
                'status' {
                    Write-ECColor ("  Red web   : {0}" -f $(if (Test-ECWebEnabled -Config $config) { 'HABILITADA' } else { 'DESHABILITADA' })) $config.theme.secondary
                    Write-ECColor ("  Proveedor : {0} (loopback local)" -f $(if ((Get-ECProviderStatus).Running) { 'ACTIVO' } else { 'DETENIDO' })) $config.theme.muted
                }
                'test' {
                    $networkStatus = Get-ECNetworkStatus -Config $config -Force
                    Write-ECColor ("  Internet  : {0}" -f $(if ($networkStatus.Online) { 'ONLINE' } else { 'OFFLINE' })) $config.theme.secondary
                    if ($networkStatus.Error) { Write-ECColor ("  Detalle   : {0}" -f $networkStatus.Error) $config.theme.muted }
                }
                default {
                    Write-ECColor 'Uso: /network [on|off|status|test]' $config.theme.warning
                }
            }
        }
        'knowledge' {
            $knowledgeAction = if ($argument) { ($argument -split '\s+', 2)[0].ToLowerInvariant() } else { 'status' }
            $knowledgeQuery = if ($argument -and ($argument -split '\s+', 2).Count -gt 1) { ($argument -split '\s+', 2)[1] } else { '' }
            try {
                switch ($knowledgeAction) {
                    'search' {
                        if (-not $knowledgeQuery) {
                            Write-ECColor 'Uso: /knowledge search <consulta>' $config.theme.warning
                            break
                        }
                        $knowledgeLimit = 5
                        if ($config.knowledge -and [int]$config.knowledge.maxResults -gt 0) {
                            $knowledgeLimit = [int]$config.knowledge.maxResults
                        }
                        $matches = @(Search-ECKnowledge -Query $knowledgeQuery -Config $config -Limit $knowledgeLimit)
                        if ($matches.Count -eq 0) {
                            Write-ECColor 'No se encontraron fragmentos relevantes.' $config.theme.muted
                            break
                        }
                        foreach ($match in $matches) {
                            $title = [string]$match.Title
                            if ($title.Length -gt 90) { $title = $title.Substring(0, 90) + '...' }
                            Write-ECColor ("  [{0:N2}] {1}" -f [double]$match.Score, [string]$match.Source) $config.theme.secondary
                            Write-ECColor ("         {0} | {1}" -f [string]$match.Domain, $title) $config.theme.muted
                            $preview = ([string]$match.Text).Replace("`r", ' ').Replace("`n", ' ')
                            if ($preview.Length -gt 220) { $preview = $preview.Substring(0, 220) + '...' }
                            Write-ECColor ("         {0}" -f $preview) $config.theme.muted
                        }
                    }
                    'download' {
                        if ($knowledgeQuery -ieq 'bucket') {
                            $bucketSource = [string]$config.knowledge.source
                            if ($bucketSource -notmatch '^bucket:[A-Za-z0-9._-]+/[A-Za-z0-9._-]+$') {
                                throw 'knowledge.source no declara un bucket publico valido.'
                            }
                            if (-not (Confirm-ECAction ("DESCARGAR base publica de conocimiento: {0}. Se consultara Hugging Face y se guardaran los archivos permitidos en la cache local." -f $bucketSource) $config)) {
                                Write-ECColor 'Descarga cancelada. No se reintentara.' $config.theme.warning
                                try { Write-ECAudit -Action 'knowledge_bucket_download' -Target $bucketSource -Decision 'cancelado' } catch { }
                                break
                            }
                            try {
                                $bucketResult = Invoke-ECKnowledgeBucketDownload -Config $config
                                try { Write-ECAudit -Action 'knowledge_bucket_download' -Target $bucketSource -Decision 'ok' -Details 'corpus_publico;cache_local;index_rebuilt' } catch { }
                                Write-ECColor $bucketResult $config.theme.muted
                            }
                            catch {
                                try { Write-ECAudit -Action 'knowledge_bucket_download' -Target $bucketSource -Decision 'error' -Details 'corpus_publico' } catch { }
                                throw
                            }
                            break
                        }

                        $knowledgeStatus = Get-ECKnowledgeStatus -Config $config
                        $dataset = [string]$knowledgeStatus.Dataset
                        $revision = [string]$knowledgeStatus.Revision
                        if (-not (Confirm-ECAction ("DESCARGAR knowledge selectivo desde Hugging Face: {0}" -f $dataset) $config)) {
                            Write-ECColor 'Descarga cancelada. No se reintentara.' $config.theme.warning
                            try { Write-ECAudit -Action 'knowledge_download' -Target ("{0}@{1}" -f $dataset, $revision) -Decision 'cancelado' -Details 'seleccion_selectiva' } catch { }
                            break
                        }
                        $temporaryToken = $false
                        $enteredToken = $null
                        $tokenEnv = [string]$config.knowledge.tokenEnv
                        try {
                            if (-not $knowledgeStatus.TokenAvailable) {
                                if (Get-ECRuntime 'GuiWriter') {
                                    throw ("La GUI no puede mostrar una entrada oculta. Defina '{0}' en el entorno que inicia EC y vuelva a intentarlo." -f $tokenEnv)
                                }
                                Write-ECColor ("Token no configurado. Ingrese {0} de forma oculta; solo existira durante esta descarga." -f $tokenEnv) $config.theme.warning
                                $enteredToken = Read-ECKnowledgeToken -TokenEnv $tokenEnv
                                [Environment]::SetEnvironmentVariable($tokenEnv, $enteredToken, 'Process')
                                $temporaryToken = $true
                            }
                            $downloadResult = Invoke-ECKnowledgeDownload -Config $config
                        }
                        catch {
                            try { Write-ECAudit -Action 'knowledge_download' -Target ("{0}@{1}" -f $dataset, $revision) -Decision 'error' -Details 'seleccion_selectiva' } catch { }
                            throw
                        }
                        finally {
                            if ($temporaryToken) {
                                [Environment]::SetEnvironmentVariable($tokenEnv, $null, 'Process')
                            }
                            $enteredToken = $null
                        }
                        $auditDetails = ("descargados={0};omitidos={1};bytes={2};fragmentos={3};fuentes={4}" -f `
                            [int]$downloadResult.Downloaded, [int]$downloadResult.Skipped, [long]$downloadResult.Bytes, `
                            [int]$downloadResult.Index.ChunkCount, [int]$downloadResult.Index.SourceCount)
                        try { Write-ECAudit -Action 'knowledge_download' -Target ("{0}@{1}" -f $dataset, $revision) -Decision 'ok' -Details $auditDetails } catch { }
                        Write-ECColor ("Knowledge local descargado e indexado: {0} archivo(s), {1} fragmento(s), {2} fuente(s), {3} bytes." -f `
                            [int]$downloadResult.Downloaded, [int]$downloadResult.Index.ChunkCount, [int]$downloadResult.Index.SourceCount, [long]$downloadResult.Bytes) $config.theme.secondary
                    }
                    'reindex' {
                        $manifest = New-ECKnowledgeIndex -Config $config
                        $knowledgeStatus = Get-ECKnowledgeStatus -Config $config
                        try { Write-ECAudit -Action 'knowledge_reindex' -Target ([string]$knowledgeStatus.Dataset) -Decision 'ok' -Details ("chunks={0}" -f [int]$manifest.ChunkCount) } catch { }
                        Write-ECColor ("Indice actualizado: {0} fragmento(s), {1} fuente(s)." -f [int]$manifest.ChunkCount, [int]$manifest.SourceCount) $config.theme.secondary
                    }
                    'status' {
                        $knowledgeStatus = Get-ECKnowledgeStatus -Config $config
                        $knowledgePaths = Get-ECKnowledgePaths -Config $config
                        Write-ECColor ("  Fuente    : {0} @ {1}" -f [string]$knowledgeStatus.Dataset, [string]$knowledgeStatus.Revision) $config.theme.secondary
                        if ([string]$knowledgeStatus.Source) {
                            Write-ECColor ("  Ingesta   : {0}" -f [string]$knowledgeStatus.Source) $config.theme.muted
                        }
                        Write-ECColor ("  Licencia  : {0}" -f [string]$knowledgeStatus.License) $config.theme.muted
                        Write-ECColor ("  Estado    : {0}" -f $(if ($knowledgeStatus.IndexExists) { 'INDEXADO' } else { 'SIN INDICE' })) $config.theme.secondary
                        Write-ECColor ("  Fragmentos: {0} | Fuentes: {1}" -f [int]$knowledgeStatus.ChunkCount, [int]$knowledgeStatus.SourceCount) $config.theme.muted
                        Write-ECColor ("  Cache     : {0} ({1} bytes)" -f [string]$knowledgePaths.CacheDir, [long]$knowledgeStatus.CacheBytes) $config.theme.muted
                        Write-ECColor ("  Token HF  : {0}" -f $(if ($knowledgeStatus.TokenAvailable) { 'DISPONIBLE' } else { 'NO CONFIGURADO' })) $config.theme.muted
                    }
                    default {
                        Write-ECColor 'Uso: /knowledge status|search <consulta>|download [bucket]|reindex' $config.theme.warning
                    }
                }
            }
            catch {
                Write-ECColor ("[ERROR] {0}" -f $_.Exception.Message) $config.theme.error
            }
        }
        'scan' {
            if (-not $argument) { Write-ECColor 'Uso: /scan <target> [quick|standard]' $config.theme.warning; break }
            $pieces = $argument -split '\s+', 2
            $target = $pieces[0]
            $profile = if ($pieces.Count -gt 1) { $pieces[1] } else { 'standard' }
            $Context.Agent = 'scan'
            Set-ECRuntime @{ Agent = 'scan' }
            $Context.Messages[0] = New-ECMessage 'system' (Get-ECAgentSystemPrompt -Name 'scan' -Config $config)
            [void]$Context.Messages.Add((New-ECMessage 'user' "Analiza el objetivo $target con perfil $profile"))
            Invoke-ECAgentTurn -Messages $Context.Messages -AgentName 'scan' -Config $config -Query ("Analiza el objetivo $target con perfil $profile")
        }
        'router' {
            $Context.Agent = 'router'
            Set-ECRuntime @{ Agent = 'router' }
            $Context.Messages[0] = New-ECMessage 'system' (Get-ECAgentSystemPrompt -Name 'router' -Config $config)
            if (-not $argument) {
                Write-ECColor 'Agente ROUTER activo.' $config.theme.secondary
                Write-ECColor 'Decime la IP o marca del router y confirma que la red es tuya. El agente no crackea claves: te guia a recuperar la propia por la etiqueta, el panel o un dispositivo ya conectado.' $config.theme.muted
                break
            }
            Write-ECColor ('  [ROUTER] MISION: {0}' -f $argument) $config.theme.primary
            [void]$Context.Messages.Add((New-ECMessage 'user' ("MISION: {0}" -f $argument)))
            Invoke-ECAgentTurn -Messages $Context.Messages -AgentName 'router' -Config $config -Query $argument
        }
        'session' {
            $action = if ($argument) { ($argument -split '\s+', 2)[0].ToLowerInvariant() } else { 'list' }
            $rest = if ($argument -and ($argument -split '\s+', 2).Count -gt 1) { ($argument -split '\s+', 2)[1] } else { '' }
            switch ($action) {
                'new' {
                    $Context.Messages.Clear()
                    [void]$Context.Messages.Add((New-ECMessage 'system' (Get-ECAgentSystemPrompt -Name $Context.Agent -Config $config)))
                    Write-ECColor 'Sesion nueva iniciada.' $config.theme.secondary
                }
                'save' {
                    $name = if ($rest) { $rest } else { 'sesion-' + (Get-Date).ToString('yyyyMMdd-HHmmss') }
                    $activeModel = Get-ECActiveModel -Config $config
                    $modelId = if ($activeModel) { [string]$activeModel.Id } else { [string]$config.provider.model }
                    $path = Save-ECSession -Name $name -Messages $Context.Messages.ToArray() -Agent $Context.Agent -Workspace (Get-ECWorkspaceRoot) -Model $modelId -Compaction (Get-ECRuntime 'LastCompaction')
                    Write-ECColor ("Sesion guardada: {0}" -f $path) $config.theme.secondary
                }
                'load' {
                    if (-not $rest) { Write-ECColor 'Uso: /session load <nombre>' $config.theme.warning; break }
                    $loaded = Load-ECSession -Name $rest

                    if ($loaded.workspace -and (Test-Path -LiteralPath ([string]$loaded.workspace) -PathType Container)) {
                        [void](Set-ECWorkspace -Path ([string]$loaded.workspace))
                    }
                    if ($loaded.model) {
                        [void](Invoke-ECModelSelection -Config $config -Selection ([string]$loaded.model))
                    }

                    if ($loaded.agent -and (Get-ECAgent $loaded.agent)) { $Context.Agent = [string]$loaded.agent }
                    Set-ECRuntime @{ Agent = $Context.Agent }
                    $Context.Messages.Clear()
                    foreach ($message in $loaded.messages) {
                        if ($message.role -eq 'system') { continue }
                        [void]$Context.Messages.Add($message)
                    }
                    [void]$Context.Messages.Insert(0, (New-ECMessage 'system' (Get-ECAgentSystemPrompt -Name $Context.Agent -Config $config)))
                    Set-ECRuntime @{ LastCompaction = $loaded.compaction }
                    Write-ECColor ("Sesion cargada: {0}" -f $loaded.name) $config.theme.secondary
                    Write-ECColor ("Contexto: {0} | {1}" -f (Get-ECWorkspaceRoot), $(if (Get-ECActiveModel -Config $config) { (Get-ECActiveModel -Config $config).Id } else { [string]$config.provider.model })) $config.theme.muted
                }
                default {
                    $sessions = @(Get-ECSessions)
                    if ($sessions.Count -eq 0) { Write-ECColor 'No hay sesiones guardadas.' $config.theme.muted }
                    foreach ($session in $sessions) {
                        Write-ECColor ("  {0}  {1}" -f $session.Name, $session.Created) $config.theme.secondary
                    }
                }
            }
        }
        'clear' {
            $Context.Messages.Clear()
            [void]$Context.Messages.Add((New-ECMessage 'system' (Get-ECAgentSystemPrompt -Name $Context.Agent -Config $config)))
            if (Get-ECRuntime 'GuiWriter') {
                Write-ECGuiClear
            }
            else {
                Write-Host "`e[2J`e[H"
            }
        }
        'compact' {
            $result = Compact-ECMessages -Messages $Context.Messages.ToArray() -Config $config
            if (-not $result.Changed) {
                Write-ECColor 'El historial ya es compacto o no hay mensajes antiguos para resumir.' $config.theme.muted
                break
            }
            $Context.Messages.Clear()
            foreach ($message in $result.Messages) { [void]$Context.Messages.Add($message) }
            Set-ECRuntime @{ LastCompaction = $result.Metadata }
            Write-ECColor ("Historial compacto: {0} -> {1} caracteres." -f [int]$result.Metadata.charsBefore, [int]$result.Metadata.charsAfter) $config.theme.secondary
        }
        'undo' {
            $result = Undo-ECSnapshot -Messages $Context.Messages -Config $config
            if ($result.Success) { Write-ECColor $result.Message $config.theme.secondary }
            else { Write-ECColor $result.Message $config.theme.warning }
        }
        'redo' {
            $result = Redo-ECSnapshot -Messages $Context.Messages -Config $config
            if ($result.Success) { Write-ECColor $result.Message $config.theme.secondary }
            else { Write-ECColor $result.Message $config.theme.warning }
        }
        'permissions' {
            Write-ECColor 'Politica de seguridad vigente:' $config.theme.secondary
            Write-ECColor ("  Escaneo activo    : {0}" -f $config.security.allowActiveScan) $config.theme.secondary
            Write-ECColor ("  Destinos publicos : {0}" -f $config.security.allowPublicTargets) $config.theme.secondary
            Write-ECColor ("  Redes permitidas  : {0}" -f (@($config.security.allowedNetworks) -join ', ')) $config.theme.secondary
            Write-ECColor ("  Comandos permitidos: {0}" -f (@($config.security.allowedCommands) -join ', ')) $config.theme.secondary
            Write-ECColor ("  Red web            : {0}" -f $(if (Test-ECWebEnabled -Config $config) { 'HABILITADA' } else { 'DESHABILITADA' })) $config.theme.secondary
            Write-ECColor ("  HTTPS privado      : {0}" -f (-not [bool]$config.web.allowPrivateNetworks)) $config.theme.secondary
            Write-ECColor ("  Confirmaciones    : {0}" -f (-not [bool](Get-ECRuntime 'AutoApprove'))) $config.theme.secondary
            Write-ECColor ("  Descarga knowledge: {0}" -f $(if ([bool](Get-ECRuntime 'AutoApprove')) { 'AUTO' } else { 'CONFIRMAR' })) $config.theme.secondary
            $fineRules = @(Get-ECPermissionRules -AgentName $Context.Agent -Config $config)
            Write-ECColor ("  Reglas finas      : {0}" -f $fineRules.Count) $config.theme.secondary
            if ($fineRules.Count -eq 0) {
                Write-ECColor '    (sin reglas: comportamiento legado por confirmaciones)' $config.theme.muted
            }
            else {
                $index = 0
                foreach ($rule in $fineRules) {
                    $index++
                    Write-ECColor ("    {0}. {1} {2} -> {3}" -f $index, $rule.Action, $rule.Resource, $rule.Effect) $config.theme.muted
                }
                Write-ECColor '    La ultima regla que coincide gana; sin match se pregunta.' $config.theme.muted
            }
            Write-ECColor ("  Bitacora          : {0}" -f (Resolve-ECPath $config.security.auditLog)) $config.theme.muted
        }
        'audit' {
            $count = if ($argument) { [int]$argument } else { 20 }
            $log = Resolve-ECPath $config.security.auditLog
            if (-not (Test-Path -LiteralPath $log)) { Write-ECColor 'Sin eventos.' $config.theme.muted; break }
            Get-Content -LiteralPath $log -Tail $count | ForEach-Object { Write-ECColor $_ $config.theme.muted }
        }
        'config' {
            $safe = [pscustomobject]@{
                brand      = $config.brand
                provider   = $config.provider
                generation = $config.generation
                security   = $config.security
                workspace  = $config.workspace
                web        = $config.web
                knowledge  = $config.knowledge
                ui         = $config.ui
                permissions = $config.permissions
                instructions = $config.instructions
                commands   = $config.commands
                skills     = $config.skills
                compaction = $config.compaction
                snapshots  = $config.snapshots
                subagents  = $config.subagents
                defaultAgent = $config.defaultAgent
                effective  = [pscustomobject]@{
                    agent     = $Context.Agent
                    model     = $(if (Get-ECActiveModel -Config $config) { (Get-ECActiveModel -Config $config).Id } else { [string]$config.provider.model })
                    workspace = (Get-ECWorkspaceRoot)
                    web       = (Test-ECWebEnabled -Config $config)
                }
            }
            Write-ECColor ($safe | ConvertTo-Json -Depth 10) $config.theme.muted
        }
        'history' {
            $index = 0
            foreach ($item in $Context.History) {
                $index++
                Write-ECColor ("  {0,3}  {1}" -f $index, $item) $config.theme.muted
            }
        }
        'remember' {
            $topic = 'general'
            $summary = 'Registro manual desde /remember.'
            if (-not [string]::IsNullOrWhiteSpace($argument)) {
                $parts = @($argument -split '\s+', 2)
                if ($parts.Count -ge 2 -and $parts[0] -match '^[a-z0-9-]+$') {
                    $topic = $parts[0]
                    $summary = $parts[1].Trim()
                }
                elseif ($argument -match '^[a-z0-9-]+$') {
                    $topic = $argument
                }
                else {
                    $summary = $argument.Trim()
                }
            }
            try {
                $path = Save-ECMemory -Topic $topic -Summary $summary -Decision 'Registro desde /remember' -Next 'Retomar en la proxima sesion' -Config $config
                Write-ECColor ("OK: memoria guardada en {0}" -f (Get-ECRelativeWorkspacePath -Path $path)) $config.theme.secondary
            }
            catch {
                Write-ECColor ("ERROR: {0}" -f $_.Exception.Message) $config.theme.error
            }
        }
        'verify' {
            $quick = ($argument -ieq 'quick')
            $result = Invoke-ECVerify -Quick:$quick -Config $config
            $failures = @()
            foreach ($check in $result.JsonChecks) {
                if ($check.Ok) {
                    Write-ECColor ("  OK    {0}" -f $check.Name) $config.theme.secondary
                }
                else {
                    $failures += $check.Name
                    Write-ECColor ("  FAIL  {0}: {1}" -f $check.Name, $check.Error) $config.theme.error
                }
            }
            if (-not $quick) {
                if ($result.BuildOk) {
                    Write-ECColor '  OK    build de launchers en directorio temporal' $config.theme.secondary
                }
                else {
                    $failures += 'build'
                    Write-ECColor ("  FAIL  build (exit {0})" -f $result.BuildExit) $config.theme.error
                    if ($result.BuildOutput) { Write-ECColor ($result.BuildOutput -split "`n" | Select-Object -Last 8 | ForEach-Object { "        " + $_ }) $config.theme.muted }
                }
            }
            if (-not $quick) {
                if ($result.TestExit -eq 0) {
                    Write-ECColor ("  OK    suite: {0} PASS / {1} FAIL" -f $result.Pass, $result.Fail) $config.theme.secondary
                }
                else {
                    $failures += 'suite'
                    Write-ECColor ("  FAIL  suite: {0} PASS / {1} FAIL" -f $result.Pass, $result.Fail) $config.theme.error
                }
            }
            if ($result.Ok) {
                Write-ECColor 'Resultado: verificacion OK' $config.theme.secondary
            }
            else {
                Write-ECColor ("Resultado: {0} FAIL" -f ($failures.Count)) $config.theme.error
            }
        }
        { $_ -in @('exit', 'quit') } {
            return 'exit'
        }
        default {
            Write-ECColor "Comando desconocido: /$command (usa /help)" $config.theme.warning
        }
    }
    return $null
}

function Publish-ECGuiState {
    param([hashtable]$Context)

    if (-not (Get-ECRuntime 'GuiWriter')) { return }
    $activeModel = Get-ECActiveModel -Config $Context.Config
    $modelId = if ($activeModel) { [string]$activeModel.Id } else { [string]$Context.Config.provider.model }
    $webEnabled = Test-ECWebEnabled -Config $Context.Config
    $networkLabel = 'UNKNOWN'
    if ($webEnabled) {
        try {
            $networkStatus = Get-ECNetworkStatus -Config $Context.Config -NoRefresh
            if ($networkStatus.Checked) {
                $networkLabel = if ($networkStatus.Online) { 'ONLINE' } else { 'OFFLINE' }
            }
        }
        catch { $networkLabel = 'UNKNOWN' }
    }
    $providerStatus = Get-ECProviderStatus
    $kind = if ($Context.Config.provider.mode -and [string]$Context.Config.provider.mode -ieq 'api') { 'api' } else { 'local' }
    $apiReady = $true
    if ($kind -eq 'api') {
        $apiEntry = Get-ECApiProvider -Config $Context.Config
        if ($apiEntry) { $apiReady = (Test-ECApiKeyAvailable -ApiKeyEnv $apiEntry.ApiKeyEnv -Config $Context.Config) }
    }
    Set-ECRuntime @{ ModelId = $modelId; ProviderKind = $kind }
    Write-ECGuiState -Agent $Context.Agent -Model $modelId -Workspace (Get-ECWorkspaceRoot) `
        -Network $networkLabel -Web $(if ($webEnabled) { 'ON' } else { 'OFF' }) `
        -ProviderKind $kind -ApiKeyReady $apiReady -ProviderPid ([int]$providerStatus.ProcessId) `
        -MaxTabs (Get-ECMaximumTabs -Config $Context.Config) -ActiveTabId ([string](Get-ECUiState).activeTabId)
}

function Start-ECRepl {
    param(
        [string]$ConfigPath,
        [string]$Agent,
        [string]$Model,
        [string]$Workspace,
        [string]$GuiPipe = '',
        [switch]$NoBanner,
        [switch]$Yes
    )

    Set-ECRuntime @{
        ConfigPath  = $ConfigPath
        AutoApprove = [bool]$Yes
        Workspace   = $null
        Agent       = 'system'
        WebEnabled  = $null
        SnapshotSessionId = ('session-' + (Get-Date).ToString('yyyyMMdd-HHmmss') + '-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
        SnapshotTurns = (New-Object System.Collections.ArrayList)
        LastCompaction = $null
    }

    $guiMode = -not [string]::IsNullOrWhiteSpace($GuiPipe)
    if ($guiMode) {
        # La GUI siempre confirma: un Yes global no debe autorizar operaciones remotas.
        Set-ECRuntime @{ AutoApprove = $false }
        [void](Start-ECGuiBridge -PipeName $GuiPipe)
    }

    $config = Get-ECConfig
    Initialize-ECDirectories -Config $config
    if ($Workspace) {
        [void](Set-ECWorkspace -Path $Workspace)
    }
    else {
        [void](Add-ECRecentWorkspace -Path (Get-ECWorkspaceRoot))
    }
    $agentName = if ($Agent) { $Agent } else { $config.defaultAgent }
    if (-not (Get-ECAgent $agentName)) { throw "Agente no valido: $agentName" }

    if (-not $NoBanner) { Show-ECBanner -Config $config }

    $sessionError = ''
    try {
        $modelPath = $Model
        $requestedApi = $null
        if ($Model) {
            $selected = Resolve-ECModelSelection -Selection $Model -Config $config
            if ($selected) {
                if ($selected.Kind -eq 'api') {
                    $requestedApi = $selected
                }
                else {
                    $modelPath = [string]$selected.Path
                    $config.provider.model = $modelPath
                    if ([int]$selected.Context -gt 0) { $config.provider.ctx = [int]$selected.Context }
                }
            }
        }

        # Modo API: no hay proceso local, solo se fija el runtime.
        $useApi = $false
        if ($requestedApi) {
            $useApi = $true
        }
        elseif ($config.provider.mode -and [string]$config.provider.mode -ieq 'api' -and -not $Model) {
            $defaultApiId = [string]$config.provider.apiModel
            if (Test-ECDefaultApiModelUsable -Config $config) {
                $useApi = $true
            }
            else {
                # El modelo por defecto fue borrado desde la GUI: se cae al local.
                Write-ECColor ("[!] El modelo por defecto '{0}' ya no existe. Se usa el modelo local." -f $defaultApiId) $config.theme.warning
                $config.provider.mode = 'local'
                $config.provider.apiModel = ''
            }
        }

        if ($useApi) {
            if ($requestedApi) {
                [void](Set-ECApiModel -ModelId ([string]$requestedApi.Id) -Config $config)
            }
            else {
                $apiId = [string]$config.provider.apiModel
                $apiEntry = Get-ECApiProvider -Config $config
                $label = if ($apiEntry) { $apiEntry.Name } else { [string]$config.provider.api }
                Write-ECColor ("[*] Usando modelo por API: {0} ({1})" -f $apiId, $label) $config.theme.muted
                if (-not (Test-ECApiKeyAvailable -ApiKeyEnv $apiEntry.ApiKeyEnv -Config $config)) {
                    Write-ECColor ("[!] Falta la clave: define la variable de entorno " + $apiEntry.ApiKeyEnv) $config.theme.warning
                }
            }
            Write-ECColor ("[*] Modelo listo: {0}" -f [string]$config.provider.apiModel) $config.theme.secondary
        }
        else {
            Write-ECColor '[*] Iniciando modelo local...' $config.theme.muted
            $status = Start-ECProvider -Config $config -ModelPath $modelPath
            $active = Get-ECActiveModel -Config $config
            if ($active) {
                Set-ECRuntime @{ ModelId = [string]$active.Id; ProviderKind = 'local' }
                Add-ECRecentModel -Id ([string]$active.Id)
            }
            Write-ECColor ("[*] Modelo listo: {0}" -f $(if ($active) { $active.Id } else { $status.Model })) $config.theme.secondary
        }

        $messages = New-Object System.Collections.ArrayList
        [void]$messages.Add((New-ECMessage 'system' (Get-ECAgentSystemPrompt -Name $agentName -Config $config)))

        $context = @{
            Agent    = $agentName
            Messages = $messages
            Config   = $config
            History  = (New-Object System.Collections.ArrayList)
        }
        Set-ECRuntime @{ Agent = $agentName }

        if (@(Get-ECUiState).tabs.Count -eq 0) {
            [void](Add-ECTab -Title 'Conversacion' -Workspace (Get-ECWorkspaceRoot) -Config $config)
        }

        # Restaura el ultimo hilo de la pestaña activa al iniciar. El system
        # prompt se reconstruye con el workspace/configuracion actuales.
        [void](Restore-ECActiveConversation -Context $context)

        Publish-ECGuiState -Context $context
        if ($guiMode) { Write-ECGuiIdle }
        else { [void](Register-ECConsoleShortcuts -Context $context) }
        while ($true) {
            Show-ECContextBar -Agent $context.Agent -Config $config
            $prompt = $config.brand.prompt + '\' + $context.Agent + '> '
            if ($guiMode) {
                $line = Read-ECGuiCommand
            }
            else {
                $script:ECConsoleContext = $context
                $line = Read-Host -Prompt $prompt
            }
            if ($null -eq $line) { break }
            if ($line -eq '__EC_CANCEL__') {
                Set-ECRuntime @{ CancelGeneration = $true }
                Write-ECColor "`n[GENERACION CANCELADA]" $config.theme.warning
                if ($guiMode) { Write-ECGuiIdle }
                continue
            }
            if ([string]::IsNullOrWhiteSpace($line)) {
                if ($guiMode) { Write-ECGuiIdle }
                continue
            }
            Set-ECRuntime @{ CancelGeneration = $false }
            [void]$context.History.Add($line)

            if ($line.TrimStart().StartsWith('/')) {
                $result = Invoke-ECSlashCommand -Line $line.Trim() -Context $context
                if ($result -eq 'exit') { break }
            }
            else {
                $trimmed = $line.Trim()
                if ($trimmed.StartsWith('!')) {
                    try {
                        $shellResult = Invoke-ECLocalShellCommand -Command $trimmed.Substring(1) -Config $config
                        Write-ECColor $shellResult $config.theme.muted
                    }
                    catch {
                        Write-ECColor ("[ERROR] {0}" -f $_.Exception.Message) $config.theme.error
                    }
                }
                else {
                    $prepared = Convert-ECPromptWithAttachments -Text $line -Config $config
                    if (@($prepared.Errors).Count -gt 0) {
                        foreach ($attachmentError in @($prepared.Errors)) {
                            Write-ECColor ("[ADJUNTO] {0}" -f $attachmentError) $config.theme.warning
                        }
                    }
                    else {
                        [void]$messages.Add((New-ECMessage 'user' $prepared.Text))
                        Invoke-ECAgentTurn -Messages $messages -AgentName $context.Agent -Config $config -Query $prepared.Text
                    }
                }
            }

            # La conversacion se guarda despues de cada turno: si el usuario
            # cierra la aplicacion, el hilo no se pierde.
            try { Save-ECActiveConversation -Context $context | Out-Null } catch { }

            Publish-ECGuiState -Context $context
            if ($guiMode) { Write-ECGuiIdle }
        }
    }
    catch {
        $sessionError = $_.Exception.Message
        Write-ECColor "[ERROR] $sessionError" $config.theme.error
        if ($guiMode) {
            [void](Write-ECGuiEvent @{ type = 'error'; message = $sessionError })
        }
        throw
    }
    finally {
        # Ultimo guardado: la conversacion queda en disco aunque la app se
        # cierre con la X o el worker termine por error.
        try { Save-ECActiveConversation -Context $context | Out-Null } catch { }
        Stop-ECProvider
        Write-ECColor '[*] Proveedor local detenido.' $config.theme.muted
        if ($guiMode) {
            [void](Write-ECGuiEvent @{
                type    = 'exit'
                reason  = $(if ($sessionError) { 'error' } else { 'normal' })
                message = $sessionError
            })
            Stop-ECGuiBridge
        }
    }
}

Export-ModuleMember -Function @(
    'Show-ECBanner', 'Show-ECStatusPanel', 'Get-ECIr3c5Art', 'Get-ECStatusModelLabel',
    'Get-ECActionsFromText', 'Invoke-ECAgentTurn',
    'Show-ECModelList', 'Show-ECWorkspaceList', 'Invoke-ECModelSelection',
    'Publish-ECGuiState', 'Set-ECActiveProjectWorkspace', 'Set-ECActiveTab', 'Invoke-ECSlashCommand', 'Start-ECRepl',
    'Save-ECActiveConversation', 'Restore-ECActiveConversation',
    'Show-ECHelp', 'Show-ECCommandPalette', 'Get-ECSelectableAgentNames',
    'Set-ECConsoleAgent', 'Invoke-ECNextSelectableAgent', 'Register-ECConsoleShortcuts',
    'Get-ECConsoleContext'
)
