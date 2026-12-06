# EC.Tools.psm1 - Registro y ejecucion de herramientas con guardarrails.
# Codigo ASCII para compatibilidad con Windows PowerShell 5.1.

$script:Tools = @{}

function Register-ECTool {
    param(
        [string]$Name,
        [string]$Prompt,
        [string[]]$Required,
        [scriptblock]$Handler
    )
    $script:Tools[$Name] = [pscustomobject]@{
        Name     = $Name
        Prompt   = $Prompt
        Required = @($Required)
        Handler  = $Handler
    }
}

function Get-ECToolRegistry {
    return $script:Tools
}

function Invoke-ECProcess {
    param(
        [string]$FilePath,
        [string]$Arguments,
        [string]$WorkingDirectory,
        [int]$TimeoutSec = 60,
        [hashtable]$Environment = @{}
    )

    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $FilePath
    $psi.Arguments = $Arguments
    $psi.WorkingDirectory = $WorkingDirectory
    $psi.UseShellExecute = $false
    $psi.CreateNoWindow = $true
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.RedirectStandardInput = $true
    $psi.StandardOutputEncoding = New-Object System.Text.UTF8Encoding($false)
    $psi.StandardErrorEncoding = New-Object System.Text.UTF8Encoding($false)
    # Salida UTF-8 determinista en los hijos (Python respeta ambas variables).
    $psi.EnvironmentVariables['PYTHONUTF8'] = '1'
    $psi.EnvironmentVariables['PYTHONIOENCODING'] = 'utf-8'

    # Las claves de proveedores web y de Hugging Face no se heredan a
    # comandos/PowerShell/Python.
    $secretEnvironmentNames = New-Object System.Collections.ArrayList
    [void]$secretEnvironmentNames.Add('BRAVE_SEARCH_API_KEY')
    [void]$secretEnvironmentNames.Add('HF_TOKEN')
    [void]$secretEnvironmentNames.Add('HUGGING_FACE_HUB_TOKEN')
    try {
        $webCommand = Get-Command Get-ECWebSettings -ErrorAction SilentlyContinue
        if ($webCommand) {
            $webSettings = Get-ECWebSettings
            $configuredKeyName = [string]$webSettings.braveApiKeyEnv
            if ($configuredKeyName) { [void]$secretEnvironmentNames.Add($configuredKeyName) }
        }
    }
    catch { }
    try {
        $toolConfig = Get-ECConfig
        $configuredKnowledgeToken = [string]$toolConfig.knowledge.tokenEnv
        if ($configuredKnowledgeToken) { [void]$secretEnvironmentNames.Add($configuredKnowledgeToken) }
    }
    catch { }
    foreach ($secretName in @($secretEnvironmentNames | Select-Object -Unique)) {
        try { $psi.EnvironmentVariables.Remove([string]$secretName) } catch { }
    }

    foreach ($key in $Environment.Keys) {
        if (@($secretEnvironmentNames | Select-Object -Unique) -contains [string]$key) { continue }
        $psi.EnvironmentVariables[$key] = [string]$Environment[$key]
    }

    $process = New-Object System.Diagnostics.Process
    $process.StartInfo = $psi
    [void]$process.Start()
    try { $process.StandardInput.Close() } catch { }

    $stdoutTask = $process.StandardOutput.ReadToEndAsync()
    $stderrTask = $process.StandardError.ReadToEndAsync()

    $finished = $process.WaitForExit($TimeoutSec * 1000)
    if (-not $finished) {
        try { $process.Kill() } catch { }
        try { [void]$process.WaitForExit(3000) } catch { }
    }

    $stdout = ''
    $stderr = ''
    try { $stdout = [string]$stdoutTask.Result } catch { }
    try { $stderr = [string]$stderrTask.Result } catch { }

    $code = $null
    if ($finished -and $process.HasExited) {
        try { $code = $process.ExitCode } catch { }
    }
    $process.Dispose()

    $result = if ($finished) { "[EXIT $code]" } else { "[TIMEOUT] El comando supero $TimeoutSec segundos y fue detenido." }
    if ($stdout.Trim()) { $result += "`nSTDOUT:`n" + $stdout.TrimEnd() }
    if ($stderr.Trim()) { $result += "`nSTDERR:`n" + $stderr.TrimEnd() }
    if ($result.Length -gt 20000) { $result = $result.Substring(0, 20000) + "`n...[SALIDA TRUNCADA]" }
    return $result
}

function Confirm-ECAction {
    param([string]$Message, [object]$Config = (Get-ECConfig))

    if (Get-ECRuntime 'AutoApprove') {
        Write-ECColor "  [AUTO] $Message" 'DarkYellow'
        return $true
    }
    Write-ECColor "  [!] $Message" 'Yellow'
    $handler = Get-ECRuntime 'ConfirmationHandler'
    if ($handler) {
        $answer = [string](& $handler $Message)
    }
    else {
        $answer = Read-Host '  Confirmar? [s/N]'
    }
    return ($answer -match '^(s|si|y|yes|true|1)$')
}

function Resolve-ECCommand {
    param([string]$Name)
    try {
        $command = Get-Command $Name -CommandType Application -ErrorAction Stop | Select-Object -First 1
        return $command.Source
    }
    catch { return $null }
}

function Test-ECCommandPolicy {
    param([string]$Program, [string]$Text, [object]$Config)
    $allowed = @($Config.security.allowedCommands) | Where-Object { $_ -ieq $Program }
    if ($allowed.Count -eq 0) { throw "Comando no permitido: $Program" }
    foreach ($pattern in @($Config.security.deniedCommandPatterns)) {
        if ([regex]::IsMatch($Text, $pattern)) { throw "Bloqueado por politica: $pattern" }
    }
}

# ---------------------------------------------------------------------------
# Handlers
# ---------------------------------------------------------------------------

$handlerListDir = {
    param($Arguments, $Config)
    $check = Test-ECPathAllowed -Path ([string]$Arguments.path) -Mode read -Config $Config
    if (-not $check.Allowed) { throw $check.Reason }
    if (-not (Test-Path -LiteralPath $check.Path)) { throw "No existe: $($check.Path)" }
    $items = @(Get-ChildItem -LiteralPath $check.Path -Force -ErrorAction SilentlyContinue | Select-Object -First 200)
    if ($items.Count -eq 0) { return 'Directorio vacio.' }
    return (($items | ForEach-Object {
        $kind = if ($_.PSIsContainer) { 'DIR ' } else { 'FILE' }
        '{0} {1,10} {2}' -f $kind, $_.Length, $_.Name
    }) -join "`n")
}

$handlerReadFile = {
    param($Arguments, $Config)
    $check = Test-ECPathAllowed -Path ([string]$Arguments.path) -Mode read -Config $Config
    if (-not $check.Allowed) { throw $check.Reason }
    if (-not (Test-Path -LiteralPath $check.Path -PathType Leaf)) { throw "No existe el archivo: $($check.Path)" }
    $info = Get-Item -LiteralPath $check.Path
    $max = [int]$Config.workspace.maxReadBytes
    if ($info.Length -gt $max) {
        $content = [System.IO.File]::ReadAllText($check.Path, [System.Text.Encoding]::UTF8).Substring(0, $max)
        $content += "`n...[TRUNCADO a $max bytes de $($info.Length)]"
    }
    else {
        $content = [System.IO.File]::ReadAllText($check.Path, [System.Text.Encoding]::UTF8)
    }
    return "--- $($check.Path) ---`n$content"
}

$handlerWriteFile = {
    param($Arguments, $Config)
    $check = Test-ECPathAllowed -Path ([string]$Arguments.path) -Mode write -Config $Config
    if (-not $check.Allowed) { throw $check.Reason }
    $exists = Test-Path -LiteralPath $check.Path
    $verb = if ($exists) { 'SOBREESCRIBIR' } else { 'CREAR' }
    if ($Config.security.confirmWrites -and -not (Test-ECFinePermissionsActive -Config $Config) -and
        -not (Confirm-ECAction "$verb $($check.Path)" $Config)) {
        return 'Cancelado por el usuario.'
    }
    [void](Register-ECFileSnapshot -Path $check.Path -Config $Config)
    $parent = Split-Path -Parent $check.Path
    if ($parent -and -not (Test-Path -LiteralPath $parent)) { New-Item -ItemType Directory -Path $parent -Force | Out-Null }
    [System.IO.File]::WriteAllText($check.Path, [string]$Arguments.content, (New-Object System.Text.UTF8Encoding($false)))
    return "OK: archivo escrito $($check.Path)"
}

$handlerEditFile = {
    param($Arguments, $Config)
    $check = Test-ECPathAllowed -Path ([string]$Arguments.path) -Mode write -Config $Config
    if (-not $check.Allowed) { throw $check.Reason }
    if (-not (Test-Path -LiteralPath $check.Path -PathType Leaf)) { throw "No existe el archivo: $($check.Path)" }
    $content = [System.IO.File]::ReadAllText($check.Path, [System.Text.Encoding]::UTF8)
    $old = [string]$Arguments.oldText
    $new = [string]$Arguments.newText
    $first = $content.IndexOf($old, [StringComparison]::Ordinal)
    if ($first -lt 0) { throw 'No se encontro oldText en el archivo.' }
    if ($content.IndexOf($old, $first + $old.Length, [StringComparison]::Ordinal) -ge 0) {
        throw 'oldText aparece mas de una vez; amplia el contexto para que sea unico.'
    }
    if ($Config.security.confirmWrites -and -not (Test-ECFinePermissionsActive -Config $Config) -and
        -not (Confirm-ECAction "EDITAR $($check.Path)" $Config)) {
        return 'Cancelado por el usuario.'
    }
    [void](Register-ECFileSnapshot -Path $check.Path -Config $Config)
    $updated = $content.Substring(0, $first) + $new + $content.Substring($first + $old.Length)
    [System.IO.File]::WriteAllText($check.Path, $updated, (New-Object System.Text.UTF8Encoding($false)))
    return "OK: archivo editado $($check.Path)"
}

$handlerSearchText = {
    param($Arguments, $Config)
    $check = Test-ECPathAllowed -Path ([string]$Arguments.path) -Mode read -Config $Config
    if (-not $check.Allowed) { throw $check.Reason }
    if (-not (Test-Path -LiteralPath $check.Path)) { throw "No existe: $($check.Path)" }
    $include = if ($Arguments.include) { [string]$Arguments.include } else { '*' }
    $files = @(Get-ChildItem -LiteralPath $check.Path -File -Recurse -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -like $include -and $_.Name -notmatch '\.(png|jpg|jpeg|gif|pdf|zip|dll|exe|gguf)$' } |
        Select-Object -First 3000)
    $results = @()
    foreach ($file in $files) {
        $found = @(Select-String -LiteralPath $file.FullName -SimpleMatch -Pattern ([string]$Arguments.query) -ErrorAction SilentlyContinue |
            Select-Object -First 10)
        foreach ($match in $found) {
            $results += '{0}:{1}: {2}' -f $file.FullName, $match.LineNumber, $match.Line.Trim()
        }
        if ($results.Count -ge 80) { break }
    }
    if ($results.Count -eq 0) { return 'Sin coincidencias.' }
    return (($results | Select-Object -First 80) -join "`n")
}

$handlerRunCommand = {
    param($Arguments, $Config)
    if (-not $Config.security.allowActiveScan -and [string]$Arguments.command -match '(?i)nmap') {
        throw 'El escaneo activo esta deshabilitado en la configuracion.'
    }
    $command = [string]$Arguments.command
    $pieces = $command -split '\s+', 2
    $program = $pieces[0].Trim('"', "'")
    $rest = if ($pieces.Count -gt 1) { $pieces[1] } else { '' }

    $allowed = @($Config.security.allowedCommands) | Where-Object { $_ -ieq $program }
    if ($allowed.Count -eq 0) { throw "Comando no permitido: $program" }
    foreach ($pattern in @($Config.security.deniedCommandPatterns)) {
        if ([regex]::IsMatch($command, $pattern)) { throw "Comando bloqueado por politica: $pattern" }
    }
    if ($Config.security.confirmCommands -and -not (Test-ECFinePermissionsActive -Config $Config) -and
        -not (Confirm-ECAction "EJECUTAR: $command" $Config)) {
        return 'Cancelado por el usuario.'
    }
    $exe = Resolve-ECCommand $program
    if (-not $exe) { throw "No se encontro el ejecutable: $program" }
    return (Invoke-ECProcess -FilePath $exe -Arguments $rest -WorkingDirectory (Get-ECWorkspaceRoot) -TimeoutSec ([int]$Config.security.commandTimeoutSec))
}

$handlerRunPowerShell = {
    param($Arguments, $Config)
    $script = [string]$Arguments.script
    if ([string]::IsNullOrWhiteSpace($script)) { throw 'Falta el parametro script.' }
    Test-ECCommandPolicy -Program 'powershell' -Text $script -Config $Config
    $timeout = if ($Arguments.timeoutSec) { [int]$Arguments.timeoutSec } else { [int]$Config.security.commandTimeoutSec }

    if ($Config.security.confirmCommands -and -not (Test-ECFinePermissionsActive -Config $Config) -and
        -not (Confirm-ECAction "POWERSHELL:`n$script" $Config)) {
        return 'Cancelado por el usuario.'
    }
    $exe = Resolve-ECCommand 'powershell'
    if (-not $exe) { throw 'No se encontro powershell.exe en el sistema.' }

    $temp = Join-Path ([System.IO.Path]::GetTempPath()) ('ec-ps-' + [guid]::NewGuid().ToString('N') + '.ps1')
    $body = "[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding(`$false)`r`n" +
            $script + "`r`n"
    [System.IO.File]::WriteAllText($temp, $body, (New-Object System.Text.UTF8Encoding($true)))
    try {
        $argumentLine = '-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "' + $temp + '"'
        return (Invoke-ECProcess -FilePath $exe -Arguments $argumentLine -WorkingDirectory (Get-ECWorkspaceRoot) -TimeoutSec $timeout)
    }
    finally {
        if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp -Force -ErrorAction SilentlyContinue }
    }
}

$handlerRunPython = {
    param($Arguments, $Config)
    Test-ECCommandPolicy -Program 'python' -Text '' -Config $Config
    $code = if ($Arguments.code) { [string]$Arguments.code } else { '' }
    $file = if ($Arguments.file) { [string]$Arguments.file } else { '' }
    $extra = if ($Arguments.args) { [string]$Arguments.args } else { '' }
    $timeout = if ($Arguments.timeoutSec) { [int]$Arguments.timeoutSec } else { [int]$Config.security.commandTimeoutSec }

    $temp = $null
    if (-not [string]::IsNullOrWhiteSpace($code)) {
        Test-ECCommandPolicy -Program 'python' -Text $code -Config $Config
        $temp = Join-Path ([System.IO.Path]::GetTempPath()) ('ec-py-' + [guid]::NewGuid().ToString('N') + '.py')
        [System.IO.File]::WriteAllText($temp, $code, (New-Object System.Text.UTF8Encoding($false)))
        $target = $temp
    }
    elseif (-not [string]::IsNullOrWhiteSpace($file)) {
        $check = Test-ECPathAllowed -Path $file -Mode read -Config $Config
        if (-not $check.Allowed) { throw $check.Reason }
        if (-not (Test-Path -LiteralPath $check.Path -PathType Leaf)) { throw "No existe: $($check.Path)" }
        $target = $check.Path
    }
    else {
        throw 'Indica "code" (codigo Python inline) o "file" (ruta .py del workspace).'
    }

    $preview = if ($code) { $code } else { $target }
    if ($Config.security.confirmCommands -and -not (Test-ECFinePermissionsActive -Config $Config) -and
        -not (Confirm-ECAction "PYTHON:`n$preview" $Config)) {
        if ($temp -and (Test-Path -LiteralPath $temp)) { Remove-Item -LiteralPath $temp -Force -ErrorAction SilentlyContinue }
        return 'Cancelado por el usuario.'
    }

    $exe = Resolve-ECCommand 'python'
    if (-not $exe) {
        if ($temp -and (Test-Path -LiteralPath $temp)) { Remove-Item -LiteralPath $temp -Force -ErrorAction SilentlyContinue }
        throw 'No se encontro python en PATH.'
    }

    try {
        $argumentLine = '-X utf8 "' + $target + '"'
        if ($extra) { $argumentLine += ' ' + $extra }
        return (Invoke-ECProcess -FilePath $exe -Arguments $argumentLine -WorkingDirectory (Get-ECWorkspaceRoot) -TimeoutSec $timeout)
    }
    finally {
        if ($temp -and (Test-Path -LiteralPath $temp)) { Remove-Item -LiteralPath $temp -Force -ErrorAction SilentlyContinue }
    }
}

$handlerSecurityScan = {
    param($Arguments, $Config)
    if (-not $Config.security.allowActiveScan) { throw 'El escaneo activo esta deshabilitado.' }
    $targetCheck = Test-ECNetworkTarget -Target ([string]$Arguments.target) -Config $Config
    if (-not $targetCheck.Allowed) { throw "Objetivo rechazado: $($targetCheck.Reason)" }

    $profile = if ($Arguments.profile) { [string]$Arguments.profile } else { 'standard' }
    switch ($profile) {
        'quick'    { $flags = '-sT -T4 --top-ports 20 --open' }
        'standard' { $flags = '-sV -sT -T3 --top-ports 100 --open' }
        default    { throw "Perfil desconocido: $profile (usa quick o standard)" }
    }
    if (-not (Test-ECFinePermissionsActive -Config $Config) -and
        -not (Confirm-ECAction "ESCANEAR $($Arguments.target) con perfil $profile [$flags]" $Config)) {
        Write-ECAudit -Action 'security_scan' -Target ([string]$Arguments.target) -Decision 'cancelado'
        return 'Cancelado por el usuario.'
    }
    $nmap = Resolve-ECCommand 'nmap'
    if (-not $nmap) {
        return 'nmap no esta instalado o no esta en PATH. Instala Nmap desde https://nmap.org/download.html y vuelve a intentar. No se ejecuto ningun scan.'
    }
    $result = Invoke-ECProcess -FilePath $nmap -Arguments ("$flags $($Arguments.target)") -WorkingDirectory (Get-ECWorkspaceRoot) -TimeoutSec ([int]$Config.security.scanTimeoutSec)
    Write-ECAudit -Action 'security_scan' -Target ([string]$Arguments.target) -Decision 'ejecutado' -Details "profile=$profile flags=$flags"
    return $result
}

$handlerOsint = {
    param($Arguments, $Config)
    $value = ([string]$Arguments.indicator).Trim()
    $type = 'texto libre'
    if ($value -match '^\d{1,3}(\.\d{1,3}){3}$') { $type = 'IPv4' }
    elseif ($value -match '^[a-fA-F0-9]{64}$') { $type = 'SHA256' }
    elseif ($value -match '^[a-fA-F0-9]{32}$') { $type = 'MD5' }
    elseif ($value -match '^[^@\s]+@[^@\s]+\.[^@\s]+$') { $type = 'email' }
    elseif ($value -match '^[a-zA-Z][a-zA-Z0-9+.-]*://') { $type = 'URL' }
    elseif ($value -match '^(?!-)[a-zA-Z0-9-]{1,63}(\.[a-zA-Z0-9-]{1,63})+$') { $type = 'dominio' }

    $cache = @()
    if ($type -in @('IPv4', 'dominio')) {
        $cache = @(Get-DnsClientCache -Entry $value -ErrorAction SilentlyContinue |
            Select-Object -First 5 | ForEach-Object { "$($_.Name) -> $($_.Data)" })
    }
    $report = [pscustomobject]@{
        indicador      = $value
        tipo_detectado = $type
        cache_dns_local = $cache
        modo           = 'pasivo/local'
        nota           = 'No se consultaron fuentes externas. No se escaneo ni se probaron credenciales.'
    }
    return ($report | ConvertTo-Json -Depth 6)
}

$handlerGitStatus = {
    param($Arguments, $Config)
    $git = Resolve-ECCommand 'git'
    if (-not $git) { throw 'git no esta en PATH.' }
    return (Invoke-ECProcess -FilePath $git -Arguments 'status --short' -WorkingDirectory (Get-ECWorkspaceRoot) -TimeoutSec 30)
}

$handlerAuditTail = {
    param($Arguments, $Config)
    $log = Resolve-ECPath $Config.security.auditLog
    if (-not (Test-Path -LiteralPath $log)) { return 'Sin eventos de auditoria todavia.' }
    $count = if ($Arguments.count) { [int]$Arguments.count } else { 20 }
    return (Get-Content -LiteralPath $log -Tail $count)
}

$handlerWebSearch = {
    param($Arguments, $Config)
    if (-not (Test-ECWebEnabled -Config $Config)) {
        throw 'Las herramientas web estan deshabilitadas. Usa /network on para habilitarlas.'
    }
    $query = ([string]$Arguments.query).Trim()
    if (-not $query) { throw 'Falta la consulta de busqueda.' }
    if ($query.Length -gt 300) { throw 'La consulta de busqueda supera 300 caracteres.' }
    $settings = Get-ECWebSettings -Config $Config
    $limit = if ($Arguments.limit) { [int]$Arguments.limit } else { [int]$settings.maxResults }
    if ($limit -lt 1) { $limit = 1 }
    if ($limit -gt [int]$settings.maxResults) { $limit = [int]$settings.maxResults }

    if ([bool]$settings.confirmRequests -and -not (Test-ECFinePermissionsActive -Config $Config) -and
        -not (Confirm-ECAction "BUSQUEDA WEB: $query" $Config)) {
        return 'Cancelado por el usuario.'
    }

    $results = @(Invoke-ECWebSearch -Query $query -Limit $limit -Config $Config)
    $compact = @()
    foreach ($result in $results) {
        $snippet = [string]$result.snippet
        if ($snippet.Length -gt 1200) { $snippet = $snippet.Substring(0, 1200) + '...[TRUNCADO]' }
        $compact += [pscustomobject]@{
            title = [string]$result.title
            url = [string]$result.url
            snippet = $snippet
            provider = [string]$result.provider
        }
    }
    return ([pscustomobject]@{
        query = $query
        provider = [string]$settings.searchProvider
        results = @($compact)
    } | ConvertTo-Json -Depth 6)
}

$handlerWebFetch = {
    param($Arguments, $Config)
    if (-not (Test-ECWebEnabled -Config $Config)) {
        throw 'Las herramientas web estan deshabilitadas. Usa /network on para habilitarlas.'
    }
    $url = ([string]$Arguments.url).Trim()
    if (-not $url) { throw 'Falta la URL.' }
    $settings = Get-ECWebSettings -Config $Config

    # Valida sintaxis y destinos literales antes de pedir permiso; el DNS se resuelve despues.
    [void](Test-ECWebUrl -Url $url -Config $Config -ResolveDns $false)

    # La confirmacion ocurre antes de resolver DNS o abrir cualquier socket.
    if ([bool]$settings.confirmRequests -and -not (Test-ECFinePermissionsActive -Config $Config) -and
        -not (Confirm-ECAction "CONSULTAR URL: $url" $Config)) {
        return 'Cancelado por el usuario.'
    }

    $response = Invoke-ECWebFetch -Url $url -Config $Config
    $text = [string]$response.text
    if ($text.Length -gt [int]$settings.maxModelChars) {
        $text = $text.Substring(0, [int]$settings.maxModelChars) + "`n...[CONTENIDO TRUNCADO]"
    }
    return ([pscustomobject]@{
        url = $response.url
        statusCode = $response.statusCode
        contentType = $response.contentType
        bytes = $response.bytes
        truncated = $response.truncated
        text = $text
    } | ConvertTo-Json -Depth 5)
}

# ---------------------------------------------------------------------------
# Browser: herramienta que controla el navegador local del equipo (driver Python).
# ---------------------------------------------------------------------------

$handlerBrowser = {
    param($Arguments, $Config)
    if (-not (Test-ECWebEnabled -Config $Config)) {
        throw 'Las herramientas web estan deshabilitadas. Usa /network on para habilitarlas.'
    }
    $action = ([string]$Arguments.action).Trim().ToLowerInvariant()
    if ([string]::IsNullOrWhiteSpace($action)) { throw 'Falta el parametro action para browser.' }
    $browserActions = @('navigate', 'back', 'forward', 'reload', 'title', 'content', 'click', 'type', 'close')
    if ($browserActions -notcontains $action) { throw "Accion no permitida para browser: ${action}" }

    $url = if ($Arguments.url) { [string]$Arguments.url } else { '' }
    $selector = if ($Arguments.selector) { [string]$Arguments.selector } else { '' }
    $text = if ($Arguments.text) { [string]$Arguments.text } else { '' }
    $timeoutSec = if ($Arguments.timeoutSec) { [int]$Arguments.timeoutSec } else { [int]$Config.security.commandTimeoutSec }

    if ($action -eq 'navigate') {
        if ([string]::IsNullOrWhiteSpace($url)) { throw 'Navegar requiere la URL.' }
        $check = Test-ECWebUrl -Url $url -Config $Config -ResolveDns $false
        if (-not $check.Allowed) { throw "Destino no permitido: $($check.Reason)" }
    }
    if ($action -eq 'type') {
        if ([string]::IsNullOrWhiteSpace($selector)) { throw 'Escribir requiere el selector.' }
        if ([string]::IsNullOrWhiteSpace($text)) { throw 'Escribir requiere el texto.' }
    }
    if ($action -eq 'click') {
        if ([string]::IsNullOrWhiteSpace($selector)) { throw 'Clickear requiere el selector.' }
    }

    if ($action -in @('navigate', 'click', 'type', 'reload')) {
        $browserTarget = if ($action -eq 'navigate') { $url } else { $selector }
        if (-not (Test-ECFinePermissionsActive -Config $Config) -and
            -not (Confirm-ECAction "BROWSER ${action}: $browserTarget" $Config)) {
            return 'Cancelado por el usuario.'
        }
    }

    $browserScript = Join-Path (Get-ECRoot) 'scripts/ec_browser.py'
    if (-not (Test-Path -LiteralPath $browserScript)) { throw "No se encontro el driver de navegador: $browserScript" }

    $payload = [pscustomobject]@{
        action = $action
        url = $url
        selector = $selector
        text = $text
        timeoutSec = $timeoutSec
    }
    $jsonArgs = $payload | ConvertTo-Json -Depth 5
    $tempArgs = Join-Path ([System.IO.Path]::GetTempPath()) ('ec-browser-' + [guid]::NewGuid().ToString('N') + '.json')
    [System.IO.File]::WriteAllText($tempArgs, $jsonArgs, (New-Object System.Text.UTF8Encoding($false)))
    $browserExe = Resolve-ECCommand 'python'
    if (-not $browserExe) {
        if (Test-Path -LiteralPath $tempArgs) { Remove-Item -LiteralPath $tempArgs -Force -ErrorAction SilentlyContinue }
        throw 'No se encontro python en PATH.'
    }
    try {
        $browserArgs = '"' + $browserScript + '" --file "' + $tempArgs + '"'
        $browserResult = Invoke-ECProcess -FilePath $browserExe -Arguments $browserArgs -WorkingDirectory (Get-ECWorkspaceRoot) -TimeoutSec $timeoutSec
    }
    finally {
        if (Test-Path -LiteralPath $tempArgs) { Remove-Item -LiteralPath $tempArgs -Force -ErrorAction SilentlyContinue }
    }
    $browserJsonLine = @($browserResult -split "`n" | Where-Object { $_ -match '^\s*\{' } | Select-Object -First 1)
    if ($browserJsonLine.Count -eq 0) { throw 'El driver de navegador devolvio una salida invalida.' }
    return [string]$browserJsonLine[0]
}

# ---------------------------------------------------------------------------
# Extensiones: skills y subagentes
# ---------------------------------------------------------------------------

$handlerLoadSkill = {
    param($Arguments, $Config)
    $id = ([string]$Arguments.id).Trim()
    if (-not $id) { throw 'Falta el parametro id.' }
    $skill = Get-ECSkill -Id $id -Config $Config
    if (-not $skill) { throw "Skill no encontrado: $id" }
    $maximum = 50000
    if ($Config.skills -and [int]$Config.skills.maxChars -gt 0) { $maximum = [int]$Config.skills.maxChars }
    $body = [string]$skill.Body
    $truncated = $false
    if ($body.Length -gt $maximum) {
        $body = $body.Substring(0, $maximum)
        $truncated = $true
    }
    return ([pscustomobject]@{
        id = $skill.Id
        description = $skill.Description
        truncated = $truncated
        body = $body
    } | ConvertTo-Json -Depth 6 -Compress)
}

$handlerSubagent = {
    param($Arguments, $Config)
    $agentName = ([string]$Arguments.agent).Trim()
    $prompt = [string]$Arguments.prompt
    if (-not $agentName) { throw 'Falta el parametro agent.' }
    if ([string]::IsNullOrWhiteSpace($prompt)) { throw 'Falta el parametro prompt.' }
    return (Invoke-ECSubagent -AgentName $agentName -Prompt $prompt -Config $Config)
}

# ---------------------------------------------------------------------------
# Registro
# ---------------------------------------------------------------------------

Register-ECTool -Name 'list_dir' -Required @('path') `
    -Prompt 'list_dir(path) -> lista archivos de un directorio del workspace.' -Handler $handlerListDir

Register-ECTool -Name 'read_file' -Required @('path') `
    -Prompt 'read_file(path) -> lee un archivo de texto del workspace.' -Handler $handlerReadFile

Register-ECTool -Name 'write_file' -Required @('path', 'content') `
    -Prompt 'write_file(path, content) -> crea o sobrescribe un archivo. Requiere confirmacion.' -Handler $handlerWriteFile

Register-ECTool -Name 'edit_file' -Required @('path', 'oldText', 'newText') `
    -Prompt 'edit_file(path, oldText, newText) -> reemplaza un fragmento unico. Requiere confirmacion.' -Handler $handlerEditFile

Register-ECTool -Name 'search_text' -Required @('path', 'query') `
    -Prompt 'search_text(path, query, include?) -> busca texto literal en archivos.' -Handler $handlerSearchText

Register-ECTool -Name 'run_command' -Required @('command') `
    -Prompt 'run_command(command, reason) -> ejecuta un comando permitido. Requiere confirmacion.' -Handler $handlerRunCommand

Register-ECTool -Name 'run_powershell' -Required @('script') `
    -Prompt 'run_powershell(script, timeoutSec?) -> ejecuta un script de PowerShell 5.1 en el workspace y devuelve stdout/stderr reales. Requiere confirmacion.' -Handler $handlerRunPowerShell

Register-ECTool -Name 'run_python' -Required @() `
    -Prompt 'run_python(code? o file?, args?, timeoutSec?) -> ejecuta Python 3 con codigo inline o un archivo .py del workspace y devuelve stdout/stderr reales. Requiere confirmacion.' -Handler $handlerRunPython

Register-ECTool -Name 'security_scan' -Required @('target') `
    -Prompt 'security_scan(target, profile?) -> escaneo nmap pasivo de puertos sobre destino autorizado (quick|standard). Requiere confirmacion.' -Handler $handlerSecurityScan

Register-ECTool -Name 'osint_indicator' -Required @('indicator') `
    -Prompt 'osint_indicator(indicator) -> clasifica un indicador usando solo datos locales (sin red).' -Handler $handlerOsint

Register-ECTool -Name 'git_status' -Required @() `
    -Prompt 'git_status() -> estado del repositorio (git status --short).' -Handler $handlerGitStatus

Register-ECTool -Name 'audit_tail' -Required @() `
    -Prompt 'audit_tail(count?) -> ultimas lineas de la bitacora de auditoria.' -Handler $handlerAuditTail

Register-ECTool -Name 'web_search' -Required @('query') `
    -Prompt 'web_search(query, limit?) -> busca informacion publica en Internet. Requiere confirmacion.' -Handler $handlerWebSearch

Register-ECTool -Name 'web_fetch' -Required @('url') `
    -Prompt 'web_fetch(url) -> consulta una URL HTTPS publica y devuelve texto. Requiere confirmacion.' -Handler $handlerWebFetch

Register-ECTool -Name 'browser' -Required @('action') `
    -Prompt 'browser(action, url?, selector?, text?, timeoutSec?) -> controla el navegador local de la maquina (Chrome). Acciones: navigate, back, forward, reload, title, content, click, type, close. Requiere confirmacion.' -Handler $handlerBrowser

Register-ECTool -Name 'load_skill' -Required @('id') `
    -Prompt 'load_skill(id) -> carga el cuerpo de un skill local por ID. Usa solo los IDs listados en el system prompt.' -Handler $handlerLoadSkill

Register-ECTool -Name 'subagent' -Required @('agent', 'prompt') `
    -Prompt 'subagent(agent, prompt) -> crea una sesion hija aislada con un agente subagent y devuelve su reporte.' -Handler $handlerSubagent

function Invoke-ECTool {
    param(
        [string]$Name,
        [hashtable]$Arguments = @{},
        [object]$Config = (Get-ECConfig)
    )

    $tool = $script:Tools[$Name]
    if (-not $tool) {
        $available = ($script:Tools.Keys | Sort-Object) -join ', '
        return "ERROR: herramienta desconocida '$Name'. Disponibles: $available"
    }
    foreach ($required in $tool.Required) {
        if (-not $Arguments.ContainsKey($required) -or [string]::IsNullOrWhiteSpace([string]$Arguments[$required])) {
            return "ERROR: falta el parametro obligatorio '$required' para $Name"
        }
    }
    $finePermissions = Test-ECFinePermissionsActive -Config $Config
    $previousFineState = Get-ECRuntime 'FinePermissionsActive'
    $fineDecision = 'allow'
    if ($finePermissions) {
        $permission = Invoke-ECFinePermission -ToolName $Name -Arguments $Arguments -Config $Config
        $fineDecision = [string]$permission.Decision
        if (-not $permission.Allowed) {
            $decision = if ($permission.Decision -eq 'cancel') { 'cancelado' } else { 'denegado' }
            $auditTarget = if ($Name -in @('web_search', 'web_fetch', 'browser')) {
                Get-ECWebAuditTarget -Name $Name -Arguments $Arguments
            }
            else {
                ($Arguments | ConvertTo-Json -Compress -Depth 6)
            }
            Write-ECAudit -Action $Name -Target $auditTarget -Decision $decision -Details ([string]$permission.Message)
            if ($permission.Decision -eq 'cancel') { return 'Cancelado por el usuario.' }
            return ('DENEGADO: ' + [string]$permission.Message)
        }
        Set-ECRuntime @{ FinePermissionsActive = $true }
    }
    try {
        $result = & $tool.Handler $Arguments $Config
        $decision = if ([string]$result -like 'Cancelado por el usuario*') { 'cancelado' } elseif ($finePermissions) { $fineDecision } else { 'ok' }
        $auditTarget = if ($Name -in @('web_search', 'web_fetch', 'browser')) {
            Get-ECWebAuditTarget -Name $Name -Arguments $Arguments
        }
        elseif ($Name -eq 'subagent') {
            'agent=' + [string]$Arguments['agent']
        }
        elseif ($Name -eq 'load_skill') {
            'id=' + [string]$Arguments['id']
        }
        else {
            ($Arguments | ConvertTo-Json -Compress -Depth 6)
        }
        Write-ECAudit -Action $Name -Target $auditTarget -Decision $decision
        return [string]$result
    }
    catch {
        $auditTarget = if ($Name -in @('web_search', 'web_fetch', 'browser')) {
            Get-ECWebAuditTarget -Name $Name -Arguments $Arguments
        }
        else {
            ($Arguments | ConvertTo-Json -Compress -Depth 6)
        }
        $auditDetails = $_.Exception.Message
        if ($Name -in @('web_search', 'web_fetch')) {
            $auditDetails = Get-ECWebAuditDetails -Name $Name -Arguments $Arguments -Message $auditDetails
        }
        Write-ECAudit -Action $Name -Target $auditTarget -Decision 'error' -Details $auditDetails
        return "ERROR: $($_.Exception.Message)"
    }
    finally {
        if ($finePermissions) { Set-ECRuntime @{ FinePermissionsActive = $previousFineState } }
    }
}

Export-ModuleMember -Function @(
    'Get-ECToolRegistry', 'Invoke-ECTool', 'Confirm-ECAction', 'Invoke-ECProcess',
    'Resolve-ECCommand', 'Test-ECCommandPolicy'
)
