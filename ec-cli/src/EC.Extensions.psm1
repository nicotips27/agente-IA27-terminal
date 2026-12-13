# EC.Extensions.psm1 - Instructions, commands, skills, permissions, compaction and snapshots.
# Code ASCII para compatibilidad con Windows PowerShell 5.1.

$script:ECBuiltinCommandNames = @(
    'help', 'commands', 'skills', 'agents', 'agent', 'tools', 'status', 'models', 'model',
    'use', 'workspace', 'path', 'workdir', 'network', 'knowledge', 'scan', 'router',
    'session', 'clear', 'harness', 'permissions', 'audit', 'config', 'history', 'compact',
    'undo', 'redo', 'remember', 'verify', 'tab', 'exit', 'quit'
)

function Test-ECSimpleGlob {
    param([string]$Value, [string]$Pattern)

    if ([string]::IsNullOrWhiteSpace($Pattern)) { return $false }
    if ($Pattern -eq '*') { return $true }
    if ($Pattern.IndexOfAny(@('*', '?')) -lt 0) {
        return $Value.Equals($Pattern, [StringComparison]::OrdinalIgnoreCase)
    }

    $escaped = [regex]::Escape($Pattern)
    $escaped = $escaped.Replace('\*', '.*').Replace('\?', '.')
    return [regex]::IsMatch($Value, ('^' + $escaped + '$'), [System.Text.RegularExpressions.RegexOptions]::IgnoreCase)
}

function Resolve-ECWorkspaceLocalPath {
    param(
        [string]$Path,
        [string]$Base = (Get-ECWorkspaceRoot)
    )

    if ([string]::IsNullOrWhiteSpace($Path)) { throw 'Ruta vacia.' }
    $full = if ([System.IO.Path]::IsPathRooted($Path)) {
        [System.IO.Path]::GetFullPath($Path)
    }
    else {
        [System.IO.Path]::GetFullPath((Join-Path $Base $Path))
    }
    $prefix = $Base.TrimEnd('\', '/') + [System.IO.Path]::DirectorySeparatorChar
    if (-not ($full.Equals($Base, [StringComparison]::OrdinalIgnoreCase) -or
              $full.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase))) {
        throw "La ruta esta fuera del workspace: $Path"
    }
    return $full
}

function Get-ECRelativeWorkspacePath {
    param([string]$Path)

    $root = (Get-ECWorkspaceRoot).TrimEnd('\', '/')
    $full = [System.IO.Path]::GetFullPath($Path)
    $prefix = $root + [System.IO.Path]::DirectorySeparatorChar
    if ($full.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) {
        return $full.Substring($prefix.Length).Replace('\', '/')
    }
    return $full.Replace('\', '/')
}

# ---------------------------------------------------------------------------
# Memoria entre sesiones (.opencode/context)
# ---------------------------------------------------------------------------

function Get-ECMemoryDirectory {
    param([object]$Config = (Get-ECConfig))

    try {
        return (Resolve-ECWorkspaceLocalPath -Path '.opencode/context')
    }
    catch {
        throw 'El directorio de memoria debe estar dentro del workspace.'
    }
}

function Save-ECMemory {
    param(
        [string]$Topic = 'general',
        [string]$Summary = '',
        [string]$Decision = '',
        [string]$Next = '',
        [string[]]$Files = @(),
        [object]$Config = (Get-ECConfig)
    )

    if ($Topic -notmatch '^[a-z0-9-]+$') {
        throw 'Tema invalido: usa solo minusculas, numeros y guiones.'
    }
    if ([string]::IsNullOrWhiteSpace($Summary)) { $Summary = 'Sin resumen.' }
    if ([string]::IsNullOrWhiteSpace($Decision)) { $Decision = 'Sin decision registrada.' }
    if ([string]::IsNullOrWhiteSpace($Next)) { $Next = 'Sin proximo paso registrado.' }

    $directory = Get-ECMemoryDirectory -Config $Config
    if (-not (Test-Path -LiteralPath $directory -PathType Container)) {
        New-Item -ItemType Directory -Path $directory -Force | Out-Null
    }
    $path = Join-Path $directory ($Topic + '-memory.json')
    $modelId = [string](Get-ECRuntime 'ModelId')
    if ([string]::IsNullOrWhiteSpace($modelId)) {
        $modelId = if ($Config.provider.mode -ieq 'api' -and $Config.provider.apiModel) {
            [string]$Config.provider.apiModel
        }
        else {
            [string]$Config.provider.model
        }
    }

    $item = [ordered]@{
        schema    = 1
        topic     = $Topic
        date      = (Get-Date).ToString('s')
        model     = $modelId
        summary   = $Summary
        decision  = $Decision
        next      = $Next
        files     = @($Files)
    }
    $json = ($item | ConvertTo-Json -Depth 5 -Compress) + "`n"
    $temp = $path + '.tmp'

    try {
        [System.IO.File]::WriteAllText($temp, $json, (New-Object System.Text.UTF8Encoding($false)))
        $parsed = Get-Content -LiteralPath $temp -Raw -Encoding UTF8 | ConvertFrom-Json
        if (-not $parsed) { throw 'El JSON escrito no se pudo releer.' }
        Move-Item -LiteralPath $temp -Destination $path -Force
    }
    catch {
        try { if (Test-Path -LiteralPath $temp -PathType Leaf) { Remove-Item -LiteralPath $temp -Force } } catch { }
        throw ('No se pudo guardar la memoria: ' + $_.Exception.Message)
    }

    $script:ECMemoryCacheWorkspace = $null
    $script:ECMemoryCacheText = $null
    return $path
}

function Get-ECMemoryContext {
    param(
        [int]$MaxEntries = 3,
        [int]$MaxChars = 2000,
        [object]$Config = (Get-ECConfig)
    )

    $root = Get-ECWorkspaceRoot
    if ($script:ECMemoryCacheWorkspace -eq $root -and $script:ECMemoryCacheText -ne $null) {
        return $script:ECMemoryCacheText
    }

    $result = ''
    try {
        $directory = Get-ECMemoryDirectory -Config $Config
        if (Test-Path -LiteralPath $directory -PathType Container) {
            $entries = New-Object System.Collections.ArrayList
            foreach ($file in @(Get-ChildItem -LiteralPath $directory -Filter '*-memory.json' -File -ErrorAction SilentlyContinue | Sort-Object Name)) {
                try {
                    $item = Get-Content -LiteralPath $file.FullName -Raw -Encoding UTF8 | ConvertFrom-Json
                    if (-not $item) { continue }
                    if ([int]$item.schema -ne 1) { continue }
                    $text = '[MEMORIA ' + [string]$item.date + ' | ' + [string]$item.topic + '] ' +
                        [string]$item.summary + ' Decision: ' + [string]$item.decision + ' Proximo: ' + [string]$item.next
                    [void]$entries.Add([pscustomobject]@{ Text = $text; Date = [string]$item.date })
                }
                catch { }
            }

            $selected = @($entries | Sort-Object Date -Descending | Select-Object -First $MaxEntries)
            if ($selected.Count -gt 0) {
                $candidate = (($selected | ForEach-Object { $_.Text }) -join "`n")
                if ($candidate.Length -gt $MaxChars) { $candidate = $candidate.Substring(0, $MaxChars) }
                $result = $candidate
            }
        }
    }
    catch { }

    $script:ECMemoryCacheWorkspace = $root
    $script:ECMemoryCacheText = $result
    return $result
}

# ---------------------------------------------------------------------------
# Verificacion (/verify)
# ---------------------------------------------------------------------------

function ConvertFrom-EcAnsiText {
    param([string]$Text)

    if ([string]::IsNullOrEmpty($Text)) { return '' }
    return [regex]::Replace($Text, "\x1B\[[0-?]*[ -/]*[@-~]", '')
}

function Get-ECJsonFileChecks {
    param([object]$Config = (Get-ECConfig))

    $rootPath = Get-ECRoot
    $names = @('config/ec.config.json', 'config/agents.json', 'config/models.json', 'config/model-catalog.json')
    $result = @()
    foreach ($name in $names) {
        $path = Join-Path $rootPath $name
        $ok = $false
        $error = ''
        try {
            $raw = Get-Content -LiteralPath $path -Raw -Encoding UTF8
            [void]($raw | ConvertFrom-Json)
            $ok = $true
        }
        catch {
            $error = $_.Exception.Message
        }
        $result += [pscustomobject]@{ Name = $name; Ok = $ok; Error = $error }
    }
    return @($result)
}

function Get-ECTestSummary {
    param([string]$Text)

    $clean = ConvertFrom-EcAnsiText -Text $Text
    $match = [regex]::Match($clean, 'Resultado:\s+(\d+)\s+PASS\s+/\s+(\d+)\s+FAIL')
    if (-not $match.Success) { return $null }
    return [pscustomobject]@{
        Pass = [int]$match.Groups[1].Value
        Fail = [int]$match.Groups[2].Value
    }
}

function Invoke-ECProcessCapture {
    param(
        [string]$FilePath,
        [string[]]$ArgumentList
    )

    $output = ''
    $exitCode = 0
    try {
        $quoted = New-Object System.Collections.ArrayList
        foreach ($argument in @($ArgumentList)) {
            $text = [string]$argument
            if ($text -match '\s' -or $text -match '"') {
                $text = '"' + ($text -replace '"', '\"') + '"'
            }
            [void]$quoted.Add($text)
        }

        $startInfo = New-Object System.Diagnostics.ProcessStartInfo
        $startInfo.FileName = $FilePath
        $startInfo.Arguments = ($quoted -join ' ')
        $startInfo.RedirectStandardOutput = $true
        $startInfo.RedirectStandardError = $true
        $startInfo.UseShellExecute = $false
        $startInfo.CreateNoWindow = $true
        $startInfo.StandardOutputEncoding = New-Object System.Text.UTF8Encoding($false)
        $startInfo.StandardErrorEncoding = New-Object System.Text.UTF8Encoding($false)
        $process = New-Object System.Diagnostics.Process
        $process.StartInfo = $startInfo
        [void]$process.Start()
        $output = $process.StandardOutput.ReadToEnd()
        $errorText = $process.StandardError.ReadToEnd()
        $process.WaitForExit()
        $exitCode = $process.ExitCode
        if (-not [string]::IsNullOrWhiteSpace($errorText)) { $output += "`n" + $errorText }
    }
    catch {
        return [pscustomobject]@{
            ExitCode = 1
            Output = ('ERROR: ' + $_.Exception.Message)
        }
    }
    return [pscustomobject]@{
        ExitCode = $exitCode
        Output = ConvertFrom-EcAnsiText -Text $output
    }
}

function Invoke-ECVerify {
    param(
        [switch]$Quick,
        [object]$Config = (Get-ECConfig)
    )

    $jsonChecks = @(Get-ECJsonFileChecks -Config $Config)
    $jsonFailed = @($jsonChecks | Where-Object { -not $_.Ok }).Count

    $buildOk = $true
    $buildExit = 0
    $buildOutput = ''
    if (-not $Quick) {
        $rootPath = Get-ECRoot
        $temp = Join-Path ([System.IO.Path]::GetTempPath()) ('ec-verify-' + [guid]::NewGuid().ToString('N'))
        New-Item -ItemType Directory -Path $temp -Force | Out-Null
        try {
            $arguments = @(
                '-NoProfile', '-ExecutionPolicy', 'Bypass',
                '-File', (Join-Path $rootPath 'scripts/Build-Launcher.ps1'),
                '-Output', (Join-Path $temp 'EC.exe'),
                '-GuiOutput', (Join-Path $temp 'EC.GUI.exe'),
                '-NoIcon'
            )
            $buildResult = Invoke-ECProcessCapture -FilePath 'powershell.exe' -ArgumentList $arguments
            $buildOutput = [string]$buildResult.Output
            $buildExit = [int]$buildResult.ExitCode
            $buildOk = ($buildExit -eq 0)
        }
        finally {
            try { Remove-Item -LiteralPath $temp -Recurse -Force -ErrorAction SilentlyContinue } catch { }
        }
    }

    $testExit = 0
    $testOutput = ''
    if (-not $Quick) {
        $rootPath = Get-ECRoot
        $arguments = @(
            '-NoProfile', '-ExecutionPolicy', 'Bypass',
            '-File', (Join-Path $rootPath 'tests/Run-Tests.ps1')
        )
        $testResult = Invoke-ECProcessCapture -FilePath 'powershell.exe' -ArgumentList $arguments
        $testOutput = [string]$testResult.Output
        $testExit = [int]$testResult.ExitCode
    }
    else {
        $testOutput = 'quick: suite no ejecutada'
    }

    $summary = Get-ECTestSummary -Text $testOutput
    return [pscustomobject]@{
        JsonChecks = $jsonChecks
        JsonFailed = $jsonFailed
        BuildOk = $buildOk
        BuildExit = $buildExit
        BuildOutput = $buildOutput
        TestOutput = $testOutput
        TestExit = $testExit
        Pass = if ($summary) { [int]$summary.Pass } else { 0 }
        Fail = if ($summary) { [int]$summary.Fail } else { 0 }
        Ok = ($jsonFailed -eq 0 -and $buildOk -and $testExit -eq 0)
    }
}

# ---------------------------------------------------------------------------
# Project instructions
# ---------------------------------------------------------------------------

function Read-ECMarkdownFrontmatter {
    param([string]$Content)

    $metadata = @{}
    $body = [string]$Content
    $normalized = $body.Replace("`r`n", "`n")
    if ($normalized.StartsWith("---`n")) {
        $end = $normalized.IndexOf("`n---`n", 4, [StringComparison]::Ordinal)
        if ($end -gt 0) {
            $header = $normalized.Substring(4, $end - 4)
            $body = $normalized.Substring($end + 5)
            foreach ($line in ($header -split "`n")) {
                $trimmed = $line.Trim()
                if (-not $trimmed -or $trimmed.StartsWith('#')) { continue }
                $separator = $trimmed.IndexOf(':')
                if ($separator -lt 1) { continue }
                $key = $trimmed.Substring(0, $separator).Trim().ToLowerInvariant()
                $value = $trimmed.Substring($separator + 1).Trim()
                if (($value.StartsWith('"') -and $value.EndsWith('"')) -or
                    ($value.StartsWith("'") -and $value.EndsWith("'"))) {
                    $value = $value.Substring(1, $value.Length - 2)
                }
                $metadata[$key] = $value
            }
        }
    }
    return [pscustomobject]@{ Metadata = $metadata; Body = $body.Trim() }
}

function Get-ECInstructionCandidateFiles {
    param([object]$Config = (Get-ECConfig))

    $candidates = New-Object System.Collections.ArrayList
    $root = Get-ECWorkspaceRoot

    $agents = Join-Path $root 'AGENTS.md'
    $claude = Join-Path $root 'CLAUDE.md'
    if (Test-Path -LiteralPath $agents -PathType Leaf) {
        [void]$candidates.Add($agents)
    }
    elseif (Test-Path -LiteralPath $claude -PathType Leaf) {
        [void]$candidates.Add($claude)
    }

    if ($Config.instructions) {
        foreach ($path in @($Config.instructions.files)) {
            if ([string]::IsNullOrWhiteSpace([string]$path)) { continue }
            try {
                $full = Resolve-ECWorkspaceLocalPath -Path ([string]$path) -Base $root
                if (Test-Path -LiteralPath $full -PathType Leaf) { [void]$candidates.Add($full) }
            }
            catch { }
        }

        foreach ($pattern in @($Config.instructions.globs)) {
            $glob = [string]$pattern
            if ([string]::IsNullOrWhiteSpace($glob)) { continue }
            try {
                $files = @(Get-ChildItem -LiteralPath $root -File -Recurse -ErrorAction SilentlyContinue | Where-Object {
                    Test-ECSimpleGlob -Value (Get-ECRelativeWorkspacePath -Path $_.FullName) -Pattern $glob
                } | Select-Object -First 50)
                foreach ($file in $files) { [void]$candidates.Add($file.FullName) }
            }
            catch { }
        }
    }

    $seen = @{}
    $result = @()
    foreach ($candidate in $candidates) {
        $key = ([string]$candidate).ToLowerInvariant()
        if ($seen.ContainsKey($key)) { continue }
        $seen[$key] = $true
        $result += $candidate
    }
    return @($result)
}

function Get-ECProjectInstructions {
    param([object]$Config = (Get-ECConfig))

    if ($Config.instructions -and $Config.instructions.enabled -eq $false) { return @() }
    $maximum = 20000
    if ($Config.instructions -and [int]$Config.instructions.maxChars -gt 0) {
        $maximum = [int]$Config.instructions.maxChars
    }
    $result = @()
    $used = 0
    foreach ($path in @(Get-ECInstructionCandidateFiles -Config $Config)) {
        try {
            $content = [System.IO.File]::ReadAllText($path, [System.Text.Encoding]::UTF8)
            if ($used + $content.Length -gt $maximum) {
                $remaining = $maximum - $used
                if ($remaining -gt 0) { $content = $content.Substring(0, $remaining) }
            }
            if ($content.Length -gt 0) {
                $result += [pscustomobject]@{
                    Source  = (Get-ECRelativeWorkspacePath -Path $path)
                    Content = $content
                }
                $used += $content.Length
            }
            if ($used -ge $maximum) { break }
        }
        catch { }
    }
    return @($result)
}

# ---------------------------------------------------------------------------
# Custom commands
# ---------------------------------------------------------------------------

function Get-ECCustomCommandDirectory {
    param([object]$Config = (Get-ECConfig))

    $configured = '.ec/commands'
    if ($Config.commands -and $Config.commands.directory) { $configured = [string]$Config.commands.directory }
    try { return (Resolve-ECWorkspaceLocalPath -Path $configured) }
    catch { throw 'El directorio de comandos debe estar dentro del workspace.' }
}

function Get-ECCustomCommands {
    param([object]$Config = (Get-ECConfig))

    if ($Config.commands -and $Config.commands.enabled -eq $false) { return @() }
    try { $directory = Get-ECCustomCommandDirectory -Config $Config }
    catch { return @() }
    if (-not (Test-Path -LiteralPath $directory -PathType Container)) { return @() }

    $commands = @()
    foreach ($file in @(Get-ChildItem -LiteralPath $directory -Filter '*.md' -File -Recurse -ErrorAction SilentlyContinue)) {
        $relative = $file.FullName.Substring($directory.Length).TrimStart('\', '/')
        $relative = $relative -replace '\.[^.]+$', ''
        $name = '/' + ($relative -replace '\\', '/')
        if ($script:ECBuiltinCommandNames -contains $name.TrimStart('/')) { continue }
        try {
            $parsed = Read-ECMarkdownFrontmatter -Content ([System.IO.File]::ReadAllText($file.FullName, [System.Text.Encoding]::UTF8))
            $commands += [pscustomobject]@{
                Name        = $name
                Description = [string]$parsed.Metadata['description']
                Agent       = [string]$parsed.Metadata['agent']
                Model       = [string]$parsed.Metadata['model']
                Template    = [string]$parsed.Body
                Path        = $file.FullName
            }
        }
        catch { }
    }
    return @($commands | Sort-Object Name)
}

function Split-ECCommandArguments {
    param([string]$Text)

    $result = @()
    if ([string]::IsNullOrWhiteSpace($Text)) { return $result }
    $current = New-Object System.Text.StringBuilder
    $quote = [char]0
    $escaped = $false
    foreach ($character in $Text.ToCharArray()) {
        if ($escaped) {
            [void]$current.Append($character)
            $escaped = $false
            continue
        }
        if ($character -eq '\' -and $quote -ne "'") {
            $escaped = $true
            continue
        }
        if ($quote) {
            if ($character -eq $quote) { $quote = [char]0 }
            else { [void]$current.Append($character) }
            continue
        }
        if ($character -eq '"' -or $character -eq "'") {
            $quote = $character
            continue
        }
        if ([char]::IsWhiteSpace($character)) {
            if ($current.Length -gt 0) {
                $result += $current.ToString()
                [void]$current.Clear()
            }
            continue
        }
        [void]$current.Append($character)
    }
    if ($escaped) { [void]$current.Append('\') }
    if ($current.Length -gt 0) { $result += $current.ToString() }
    return @($result)
}

function Expand-ECCommandTemplate {
    param(
        [string]$Template,
        [string]$ArgumentsText = '',
        [string[]]$Arguments = @()
    )

    $expanded = [string]$Template
    $expanded = $expanded.Replace('$ARGUMENTS', [string]$ArgumentsText)
    for ($index = 1; $index -le 9; $index++) {
        $value = if ($index -le $Arguments.Count) { [string]$Arguments[$index - 1] } else { '' }
        $expanded = [regex]::Replace($expanded, ('\$' + $index + '(?!\d)'), { param($match) $value })
    }
    return $expanded
}

# ---------------------------------------------------------------------------
# Skills
# ---------------------------------------------------------------------------

function Get-ECSkillDirectory {
    param([object]$Config = (Get-ECConfig))

    $configured = '.ec/skills'
    if ($Config.skills -and $Config.skills.directory) { $configured = [string]$Config.skills.directory }
    return (Resolve-ECWorkspaceLocalPath -Path $configured)
}

function Get-ECSkills {
    param([object]$Config = (Get-ECConfig))

    if ($Config.skills -and $Config.skills.enabled -eq $false) { return @() }
    try { $directory = Get-ECSkillDirectory -Config $Config }
    catch { return @() }
    if (-not (Test-Path -LiteralPath $directory -PathType Container)) { return @() }

    $skills = @()
    foreach ($child in @(Get-ChildItem -LiteralPath $directory -Force -ErrorAction SilentlyContinue)) {
        $path = $null
        $id = ''
        if ($child.PSIsContainer) {
            $candidate = Join-Path $child.FullName 'SKILL.md'
            if (Test-Path -LiteralPath $candidate -PathType Leaf) {
                $path = $candidate
                $id = $child.Name
            }
        }
        elseif ($child.Extension -ieq '.md' -and $child.Name -ine 'SKILL.md') {
            $path = $child.FullName
            $id = $child.BaseName
        }
        if (-not $path) { continue }
        try {
            $parsed = Read-ECMarkdownFrontmatter -Content ([System.IO.File]::ReadAllText($path, [System.Text.Encoding]::UTF8))
            $skillId = [string]$parsed.Metadata['name']
            if ([string]::IsNullOrWhiteSpace($skillId)) { $skillId = $id }
            $skills += [pscustomobject]@{
                Id          = $skillId
                Description = [string]$parsed.Metadata['description']
                Body        = [string]$parsed.Body
                Path        = $path
            }
        }
        catch { }
    }
    return @($skills | Sort-Object Id)
}

function Get-ECSkill {
    param(
        [string]$Id,
        [object]$Config = (Get-ECConfig)
    )
    $found = @(Get-ECSkills -Config $Config | Where-Object { $_.Id -ieq $Id })
    if ($found.Count -eq 0) { return $null }
    return $found[0]
}

# ---------------------------------------------------------------------------
# Fine-grained permissions
# ---------------------------------------------------------------------------

function Get-ECPermissionAction {
    param([string]$ToolName)

    switch ($ToolName.ToLowerInvariant()) {
        'list_dir' { return 'read' }
        'read_file' { return 'read' }
        'search_text' { return 'read' }
        'write_file' { return 'edit' }
        'edit_file' { return 'edit' }
        'run_command' { return 'shell' }
        'run_powershell' { return 'shell' }
        'run_python' { return 'shell' }
        'security_scan' { return 'shell' }
        'web_search' { return 'websearch' }
        'web_fetch' { return 'webfetch' }
        'browser' { return 'browser' }
        'load_skill' { return 'skill' }
        'subagent' { return 'subagent' }
        default { return $ToolName.ToLowerInvariant() }
    }
}

function ConvertTo-ECPermissionRules {
    param([object]$Rules)

    $result = @()
    foreach ($rule in @($Rules)) {
        if (-not $rule) { continue }
        $action = [string]$rule.action
        $resource = [string]$rule.resource
        $effect = ([string]$rule.effect).ToLowerInvariant()
        if (-not $action -or -not $resource -or $effect -notin @('allow', 'ask', 'deny')) { continue }
        $result += [pscustomobject]@{
            Action   = $action.ToLowerInvariant()
            Resource = $resource
            Effect   = $effect
        }
    }
    return @($result)
}

function Get-ECPermissionRules {
    param(
        [string]$AgentName = '',
        [object]$Config = (Get-ECConfig)
    )

    $globalRules = @()
    if ($Config.permissions -and $Config.permissions.rules) {
        $globalRules = @(ConvertTo-ECPermissionRules $Config.permissions.rules)
    }
    elseif ($Config.security -and $Config.security.permissions -and $Config.security.permissions.rules) {
        $globalRules = @(ConvertTo-ECPermissionRules $Config.security.permissions.rules)
    }

    $agentRules = @()
    if ($AgentName) {
        $agent = Get-ECAgent $AgentName
        if ($agent -and $agent.permissions) {
            if ($agent.permissions.rules) { $agentRules = @(ConvertTo-ECPermissionRules $agent.permissions.rules) }
            else { $agentRules = @(ConvertTo-ECPermissionRules $agent.permissions) }
        }
    }
    return @($globalRules + $agentRules)
}

function Test-ECFinePermissionsActive {
    param(
        [string]$AgentName = '',
        [object]$Config = (Get-ECConfig)
    )
    if (-not $AgentName) { $AgentName = [string](Get-ECRuntime 'Agent') }
    return (@(Get-ECPermissionRules -AgentName $AgentName -Config $Config).Count -gt 0)
}

function Get-ECPermissionTarget {
    param(
        [string]$Action,
        [hashtable]$Arguments
    )

    switch ($Action) {
        'read' { return [string]$Arguments['path'] }
        'edit' { return [string]$Arguments['path'] }
        'shell' {
            if ($Arguments.ContainsKey('command')) { return [string]$Arguments['command'] }
            if ($Arguments.ContainsKey('script')) { return [string]$Arguments['script'] }
            if ($Arguments.ContainsKey('code')) { return [string]$Arguments['code'] }
            return [string]$Arguments['file']
        }
        'websearch' { return [string]$Arguments['query'] }
        'webfetch' { return [string]$Arguments['url'] }
        'browser' {
            if ($Arguments['url']) { return [string]$Arguments['url'] }
            return [string]$Arguments['action']
        }
        'skill' { return [string]$Arguments['id'] }
        'subagent' { return [string]$Arguments['agent'] }
        default { return '' }
    }
}

function Test-ECPermissionResourceMatch {
    param(
        [string]$Target,
        [string]$Pattern,
        [string]$Action
    )

    if ($Pattern -eq '*') { return $true }
    $candidates = @($Target)
    if ($Action -in @('read', 'edit')) {
        try { $candidates += (Get-ECRelativeWorkspacePath -Path (Resolve-ECPath $Target (Get-ECWorkspaceRoot))) } catch { }
    }
    foreach ($candidate in $candidates) {
        if (Test-ECSimpleGlob -Value $candidate -Pattern $Pattern) { return $true }
    }
    return $false
}

function Get-ECPermissionDecision {
    param(
        [string]$ToolName,
        [hashtable]$Arguments = @{},
        [string]$AgentName = '',
        [object]$Config = (Get-ECConfig)
    )

    $action = Get-ECPermissionAction $ToolName
    $target = Get-ECPermissionTarget -Action $action -Arguments $Arguments
    $rules = @(Get-ECPermissionRules -AgentName $AgentName -Config $Config)
    $matched = $null
    foreach ($rule in $rules) {
        if ($rule.Action -ne '*' -and $rule.Action -ne $action) { continue }
        if (-not (Test-ECPermissionResourceMatch -Target $target -Pattern $rule.Resource -Action $action)) { continue }
        $matched = $rule
    }
    if (-not $matched) {
        return [pscustomobject]@{
            Action = $action
            Target = $target
            Effect = 'ask'
            Rule = $null
            Legacy = ($rules.Count -eq 0)
        }
    }
    return [pscustomobject]@{
        Action = $action
        Target = $target
        Effect = $matched.Effect
        Rule = $matched
        Legacy = $false
    }
}

function Test-ECHardPermission {
    param(
        [string]$ToolName,
        [hashtable]$Arguments = @{},
        [object]$Config = (Get-ECConfig)
    )

    $action = Get-ECPermissionAction $ToolName
    try {
        if ($action -in @('read', 'edit')) {
            $mode = if ($action -eq 'read') { 'read' } else { 'write' }
            $check = Test-ECPathAllowed -Path ([string]$Arguments['path']) -Mode $mode -Config $Config
            if (-not $check.Allowed) { throw $check.Reason }
        }
        elseif ($action -eq 'shell') {
            if ($ToolName -ieq 'run_command') {
                $command = [string]$Arguments['command']
                if (-not $Config.security.allowActiveScan -and $command -match '(?i)nmap') {
                    throw 'El escaneo activo esta deshabilitado en la configuracion.'
                }
                $pieces = $command -split '\s+', 2
                $program = $pieces[0].Trim('"', "'")
                $allowed = @($Config.security.allowedCommands) | Where-Object { $_ -ieq $program }
                if ($allowed.Count -eq 0) { throw "Comando no permitido: $program" }
                foreach ($pattern in @($Config.security.deniedCommandPatterns)) {
                    if ([regex]::IsMatch($command, $pattern)) { throw "Comando bloqueado por politica: $pattern" }
                }
            }
            elseif ($ToolName -ieq 'run_powershell') {
                Test-ECCommandPolicy -Program 'powershell' -Text ([string]$Arguments['script']) -Config $Config
            }
            elseif ($ToolName -ieq 'run_python') {
                $program = if ($Arguments['code']) { 'python' } else { 'python' }
                Test-ECCommandPolicy -Program $program -Text ([string]$Arguments['code']) -Config $Config
            }
            elseif ($ToolName -ieq 'security_scan') {
                if (-not $Config.security.allowActiveScan) { throw 'El escaneo activo esta deshabilitado.' }
            }
        }
        elseif ($action -in @('websearch', 'webfetch', 'browser')) {
            if (-not (Test-ECWebEnabled -Config $Config)) {
                throw 'Las herramientas web estan deshabilitadas. Usa /network on para habilitarlas.'
            }
            if ($action -eq 'webfetch') {
                [void](Test-ECWebUrl -Url ([string]$Arguments['url']) -Config $Config -ResolveDns $false)
            }
            elseif ($action -eq 'browser' -and $Arguments['url']) {
                [void](Test-ECWebUrl -Url ([string]$Arguments['url']) -Config $Config -ResolveDns $false)
            }
        }
        elseif ($action -eq 'skill') {
            if (-not (Get-ECSkill -Id ([string]$Arguments['id']) -Config $Config)) {
                throw "Skill no encontrado: $([string]$Arguments['id'])"
            }
        }
        elseif ($action -eq 'subagent') {
            $targetAgent = Get-ECAgent ([string]$Arguments['agent'])
            if (-not $targetAgent) { throw "Agente no encontrado: $([string]$Arguments['agent'])" }
            $mode = [string]$targetAgent.mode
            if (-not $mode) { $mode = 'primary' }
            if ($mode -notin @('subagent', 'all')) { throw "El agente $($targetAgent.name) no admite subagentes." }
        }
    }
    catch {
        return [pscustomobject]@{ Allowed = $false; Reason = $_.Exception.Message }
    }
    return [pscustomobject]@{ Allowed = $true; Reason = 'OK' }
}

function Invoke-ECFinePermission {
    param(
        [string]$ToolName,
        [hashtable]$Arguments = @{},
        [string]$AgentName = '',
        [object]$Config = (Get-ECConfig)
    )

    $hard = Test-ECHardPermission -ToolName $ToolName -Arguments $Arguments -Config $Config
    if (-not $hard.Allowed) {
        return [pscustomobject]@{ Allowed = $false; Decision = 'deny'; Effect = 'deny'; Message = $hard.Reason }
    }

    $decision = Get-ECPermissionDecision -ToolName $ToolName -Arguments $Arguments -AgentName $AgentName -Config $Config
    if ($decision.Legacy) {
        return [pscustomobject]@{ Allowed = $true; Decision = 'legacy'; Effect = 'legacy'; Message = '' }
    }
    if ($decision.Effect -eq 'deny') {
        return [pscustomobject]@{
            Allowed = $false
            Decision = 'deny'
            Effect = 'deny'
            Message = ("Permiso denegado para {0}: {1}" -f $decision.Action, $decision.Target)
        }
    }
    if ($decision.Effect -eq 'allow') {
        return [pscustomobject]@{ Allowed = $true; Decision = 'allow'; Effect = 'allow'; Message = '' }
    }

    $message = ("PERMISO {0}: {1}" -f $decision.Action, $decision.Target)
    if (-not (Confirm-ECAction $message $Config)) {
        return [pscustomobject]@{ Allowed = $false; Decision = 'cancel'; Effect = 'ask'; Message = 'Cancelado por el usuario.' }
    }
    return [pscustomobject]@{ Allowed = $true; Decision = 'ask-approved'; Effect = 'ask'; Message = $message }
}

# ---------------------------------------------------------------------------
# Prompt attachments and local shell mode
# ---------------------------------------------------------------------------

function Convert-ECPromptWithAttachments {
    param(
        [string]$Text,
        [object]$Config = (Get-ECConfig)
    )

    $errors = New-Object System.Collections.ArrayList
    $attachments = New-Object System.Collections.ArrayList
    $pattern = '(?i)@(?:"([^"]+)"|''([^'']+)''|([^\s]+))'
    $result = [regex]::Replace($Text, $pattern, {
        param($match)
        $path = if ($match.Groups[1].Success) { $match.Groups[1].Value } elseif ($match.Groups[2].Success) { $match.Groups[2].Value } else { $match.Groups[3].Value }
        try {
            $check = Test-ECPathAllowed -Path $path -Mode read -Config $Config
            if (-not $check.Allowed) { throw $check.Reason }
            if (-not (Test-Path -LiteralPath $check.Path -PathType Leaf)) { throw "No existe el archivo: $path" }
            $info = Get-Item -LiteralPath $check.Path
            $maximum = [int]$Config.workspace.maxReadBytes
            if ($info.Length -gt $maximum) { throw "El archivo supera el limite de $maximum bytes." }
            $bytes = [System.IO.File]::ReadAllBytes($check.Path)
            $sampleLength = [Math]::Min(4096, $bytes.Length)
            for ($index = 0; $index -lt $sampleLength; $index++) {
                if ($bytes[$index] -eq 0) { throw 'El archivo parece binario y no se adjunta como texto.' }
            }
            $content = [System.Text.Encoding]::UTF8.GetString($bytes)
            $content = $content.Replace('</ec-attachment>', '< /ec-attachment>')
            $relative = Get-ECRelativeWorkspacePath -Path $check.Path
            [void]$attachments.Add([pscustomobject]@{ Path = $relative; FullPath = $check.Path; Content = $content })
            return ('[archivo adjunto: ' + $relative + ']')
        }
        catch {
            [void]$errors.Add(("No se pudo adjuntar '{0}': {1}" -f $path, $_.Exception.Message))
            return ('[archivo adjunto rechazado: ' + $path + ']')
        }
    })

    foreach ($attachment in $attachments) {
        $result += "`n<ec-attachment path=`"" + $attachment.Path + "`">`n" + $attachment.Content + "`n</ec-attachment>"
    }
    return [pscustomobject]@{
        Text = $result
        Attachments = @($attachments)
        Errors = @($errors)
    }
}

function Invoke-ECLocalShellCommand {
    param(
        [string]$Command,
        [object]$Config = (Get-ECConfig)
    )

    $command = ([string]$Command).Trim()
    if (-not $command) { throw 'Falta el comando shell.' }
    $pieces = $command -split '\s+', 2
    $program = $pieces[0].Trim('"', "'")
    $rest = if ($pieces.Count -gt 1) { $pieces[1] } else { '' }
    $allowed = @($Config.security.allowedCommands) | Where-Object { $_ -ieq $program }
    if ($allowed.Count -eq 0) { throw "Comando no permitido: $program" }
    foreach ($pattern in @($Config.security.deniedCommandPatterns)) {
        if ([regex]::IsMatch($command, $pattern)) { throw "Comando bloqueado por politica: $pattern" }
    }

    $fine = Test-ECFinePermissionsActive -Config $Config
    if ($fine) {
        $permission = Invoke-ECFinePermission -ToolName 'run_command' -Arguments @{ command = $command } -Config $Config
        if (-not $permission.Allowed) { return [string]$permission.Message }
    }
    elseif ($Config.security.confirmCommands -and -not (Confirm-ECAction "EJECUTAR LOCAL: $command" $Config)) {
        return 'Cancelado por el usuario.'
    }

    $exe = Resolve-ECCommand $program
    if (-not $exe) { throw "No se encontro el ejecutable: $program" }
    $result = Invoke-ECProcess -FilePath $exe -Arguments $rest -WorkingDirectory (Get-ECWorkspaceRoot) -TimeoutSec ([int]$Config.security.commandTimeoutSec)
    Write-ECAudit -Action 'local_shell' -Target $command -Decision 'ok'
    return [string]$result
}

# ---------------------------------------------------------------------------
# Command completion helpers
# ---------------------------------------------------------------------------

function Get-ECBuiltinCommandNames {
    return @($script:ECBuiltinCommandNames)
}

function Get-ECSlashCommands {
    param([object]$Config = (Get-ECConfig))
    $commands = @()
    foreach ($name in $script:ECBuiltinCommandNames) {
        $commands += [pscustomobject]@{ Name = ('/' + $name); Description = 'Comando integrado'; Source = 'builtin' }
    }
    foreach ($command in @(Get-ECCustomCommands -Config $Config)) {
        $commands += [pscustomobject]@{
            Name = $command.Name
            Description = $command.Description
            Source = 'custom'
        }
    }
    return @($commands | Sort-Object Name)
}

function Get-ECSlashCommandCompletions {
    param(
        [string]$Text = '',
        [object]$Config = (Get-ECConfig)
    )
    $prefix = $Text.TrimStart()
    if (-not $prefix.StartsWith('/')) { return @() }
    $needle = $prefix.ToLowerInvariant()
    return @(Get-ECSlashCommands -Config $Config | Where-Object { $_.Name.ToLowerInvariant().StartsWith($needle) })
}

# ---------------------------------------------------------------------------
# Deterministic context compaction
# ---------------------------------------------------------------------------

function Get-ECConversationChars {
    param([object[]]$Messages)
    $total = 0
    foreach ($message in @($Messages)) {
        if ($message.role -eq 'system') { continue }
        $total += ([string]$message.content).Length
    }
    return $total
}

function New-ECExtractiveSummary {
    param(
        [object[]]$Messages,
        [int]$MaximumChars = 1800
    )

    $lines = @()
    foreach ($message in @($Messages)) {
        if ($message.role -eq 'system') { continue }
        $role = ([string]$message.role).ToUpperInvariant()
        $content = ([string]$message.content).Replace("`r", '').Trim()
        if (-not $content) { continue }
        $parts = @($content -split "`n" | ForEach-Object { $_.Trim() } | Where-Object { $_ })
        if ($parts.Count -eq 0) { continue }
        $first = $parts[0]
        $last = if ($parts.Count -gt 1) { $parts[$parts.Count - 1] } else { '' }
        $line = "[$role] $first"
        if ($last -and $last -ne $first) { $line += " | $last" }
        $lineLimit = [Math]::Max(40, [int]($MaximumChars / 2))
        if ($line.Length -gt $lineLimit) { $line = $line.Substring(0, $lineLimit) + '...' }
        if ($lines -notcontains $line) { $lines += $line }
    }

    $summary = ($lines -join "`n")
    if ($summary.Length -gt $MaximumChars) { $summary = $summary.Substring(0, $MaximumChars) }
    return $summary
}

function Compact-ECMessages {
    param(
        [object[]]$Messages,
        [object]$Config = (Get-ECConfig)
    )

    $compaction = $Config.compaction
    if (-not $compaction) { $compaction = [pscustomobject]@{ auto = $false; threshold = 0.8; keepChars = 12000 } }
    $threshold = [double]$compaction.threshold
    if ($threshold -le 0 -or $threshold -gt 1) { $threshold = 0.8 }
    $keepChars = [int]$compaction.keepChars
    if ($keepChars -lt 200) { $keepChars = 12000 }
    $contextChars = [int]$Config.provider.ctx * 4
    $thresholdChars = [int]($contextChars * $threshold)
    $before = Get-ECConversationChars -Messages $Messages
    $conversation = @($Messages | Where-Object { $_.role -ne 'system' })
    if ($conversation.Count -lt 2 -or $before -le $thresholdChars) {
        return [pscustomobject]@{ Changed = $false; Messages = @($Messages); Metadata = $null }
    }

    $kept = New-Object System.Collections.ArrayList
    $keptChars = 0
    for ($index = $conversation.Count - 1; $index -ge 0; $index--) {
        $length = ([string]$conversation[$index].content).Length
        if ($kept.Count -gt 0 -and ($keptChars + $length) -gt $keepChars) { break }
        [void]$kept.Insert(0, $conversation[$index])
        $keptChars += $length
    }
    $oldCount = $conversation.Count - $kept.Count
    if ($oldCount -le 0) {
        return [pscustomobject]@{ Changed = $false; Messages = @($Messages); Metadata = $null }
    }
    $old = @($conversation[0..($oldCount - 1)])
    $summaryLimit = [Math]::Max(100, [Math]::Min(1800, [int]($keepChars / 2)))
    $summary = New-ECExtractiveSummary -Messages $old -MaximumChars $summaryLimit
    $summaryMessage = New-ECMessage 'user' ("[CONTEXTO COMPACTADO - resumen extractivo de mensajes antiguos]`n$summary")
    $system = @($Messages | Where-Object { $_.role -eq 'system' })
    $newMessages = @($system) + @($summaryMessage) + @($kept.ToArray())
    $after = Get-ECConversationChars -Messages $newMessages
    return [pscustomobject]@{
        Changed = $true
        Messages = @($newMessages)
        Metadata = [pscustomobject]@{
            createdAt = (Get-Date).ToString('o')
            charsBefore = $before
            charsAfter = $after
            keptChars = $keptChars
            compactedMessages = $oldCount
            summary = $summary
        }
    }
}

function Invoke-ECAutoCompaction {
    param(
        [System.Collections.ArrayList]$Messages,
        [object]$Config = (Get-ECConfig)
    )

    if (-not $Config.compaction -or -not [bool]$Config.compaction.auto) { return $false }
    $result = Compact-ECMessages -Messages $Messages.ToArray() -Config $Config
    if (-not $result.Changed) { return $false }
    $Messages.Clear()
    foreach ($message in $result.Messages) { [void]$Messages.Add($message) }
    Set-ECRuntime @{ LastCompaction = $result.Metadata }
    Write-ECColor ("  [COMPACTACION] Historial reducido de {0} a {1} caracteres." -f [int]$result.Metadata.charsBefore, [int]$result.Metadata.charsAfter) $Config.theme.muted
    return $true
}

# ---------------------------------------------------------------------------
# Internal snapshots and undo/redo
# ---------------------------------------------------------------------------

function Get-ECSnapshotRoot {
    param([object]$Config = (Get-ECConfig))
    $override = Get-ECRuntime 'SnapshotDir'
    if ($override) { return (Resolve-ECPath $override) }
    $configured = 'data/snapshots'
    if ($Config.snapshots -and $Config.snapshots.directory) { $configured = [string]$Config.snapshots.directory }
    return (Resolve-ECPath $configured)
}

function Get-ECSnapshotTurnObjects {
    $raw = Get-ECRuntime 'SnapshotTurns'
    $result = New-Object System.Collections.ArrayList
    if ($null -eq $raw) { return (,$result) }
    foreach ($item in @($raw)) {
        if ($item -is [System.Collections.IList] -and -not ($item -is [string])) {
            foreach ($child in $item) { [void]$result.Add($child) }
        }
        else {
            [void]$result.Add($item)
        }
    }
    return (,$result)
}

function Get-ECFileHash {
    param([byte[]]$Bytes)
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try {
        $hash = $sha.ComputeHash($Bytes)
        return ([System.BitConverter]::ToString($hash) -replace '-', '').ToLowerInvariant()
    }
    finally { $sha.Dispose() }
}

function Test-ECBinaryBytes {
    param([byte[]]$Bytes)
    $length = [Math]::Min(4096, $Bytes.Length)
    for ($index = 0; $index -lt $length; $index++) {
        if ($Bytes[$index] -eq 0) { return $true }
    }
    return $false
}

function Test-ECPathIgnored {
    param([string]$Path)

    try {
        $git = Resolve-ECCommand 'git'
        if (-not $git) { return $false }
        $relative = Get-ECRelativeWorkspacePath -Path $Path
        $arguments = '-C "' + (Get-ECWorkspaceRoot) + '" check-ignore --no-index --quiet -- "' + $relative + '"'
        $result = Invoke-ECProcess -FilePath $git -Arguments $arguments -WorkingDirectory (Get-ECWorkspaceRoot) -TimeoutSec 10
        return ([string]$result -match '^\[EXIT 0\]')
    }
    catch { return $false }
}

function New-ECSnapshotTurn {
    param(
        [int]$MessageCountBefore,
        [string]$AssistantText = '',
        [object]$Config = (Get-ECConfig)
    )

    if ($Config.snapshots -and $Config.snapshots.enabled -eq $false) { return $null }
    $sessionId = [string](Get-ECRuntime 'SnapshotSessionId')
    if (-not $sessionId) { return $null }
    $safeSession = [regex]::Replace($sessionId, '[^a-zA-Z0-9_-]', '_')
    $turns = Get-ECSnapshotTurnObjects
    if ($turns.Count -eq 0) {
        $turns = New-Object System.Collections.ArrayList
        Set-ECRuntime @{ SnapshotTurns = $turns }
    }
    foreach ($existing in $turns) {
        if ($existing.Undone -and -not $existing.Stale) { $existing.Stale = $true }
    }
    $number = $turns.Count + 1
    $directory = Join-Path (Join-Path (Get-ECSnapshotRoot -Config $Config) $safeSession) ('turn-' + $number.ToString('000000'))
    New-Item -ItemType Directory -Path $directory -Force | Out-Null
    $assistantBytes = [System.Text.Encoding]::UTF8.GetBytes([string]$AssistantText)
    $turn = [pscustomobject]@{
        Number = $number
        SessionId = $safeSession
        Directory = $directory
        MessageCountBefore = $MessageCountBefore
        AssistantHash = (Get-ECFileHash $assistantBytes)
        Files = @{}
        Completed = $false
        Undone = $false
        Redone = $false
        Stale = $false
        ManifestPath = ''
    }
    [void]$turns.Add($turn)
    return $turn
}

function Register-ECFileSnapshot {
    param(
        [string]$Path,
        [object]$Config = (Get-ECConfig)
    )

    $turns = Get-ECSnapshotTurnObjects
    $turn = $null
    if ($turns.Count -gt 0) { $turn = @($turns | Where-Object { -not $_.Completed -and -not $_.Undone } | Select-Object -Last 1) }
    if (-not $turn) { return $false }
    $full = [System.IO.Path]::GetFullPath($Path)
    if ($turn.Files.ContainsKey($full)) { return $true }
    $maximum = 1048576
    if ($Config.snapshots -and [int]$Config.snapshots.maxFileBytes -gt 0) { $maximum = [int]$Config.snapshots.maxFileBytes }
    if (Test-ECPathIgnored -Path $full) { return $false }

    $exists = Test-Path -LiteralPath $full -PathType Leaf
    $bytes = @()
    $hash = ''
    $beforeFile = ''
    if ($exists) {
        $info = Get-Item -LiteralPath $full
        if ($info.Length -gt $maximum) { return $false }
        $bytes = [System.IO.File]::ReadAllBytes($full)
        if (Test-ECBinaryBytes $bytes) { return $false }
        $hash = Get-ECFileHash $bytes
        $beforeFile = 'before-' + $turn.Files.Count + '.bin'
        [System.IO.File]::WriteAllBytes((Join-Path $turn.Directory $beforeFile), $bytes)
    }
    $turn.Files[$full] = [pscustomobject]@{
        Path = $full
        RelativePath = (Get-ECRelativeWorkspacePath -Path $full)
        BeforeExists = $exists
        BeforeFile = $beforeFile
        BeforeHash = $hash
        AfterExists = $false
        AfterFile = ''
        AfterHash = ''
    }
    return $true
}

function Complete-ECSnapshotTurn {
    param(
        [object]$Turn,
        [object[]]$Messages = @(),
        [object]$Config = (Get-ECConfig)
    )

    if (-not $Turn -or $Turn.Completed) { return $false }
    $files = @()
    $index = 0
    foreach ($entry in @($Turn.Files.Values)) {
        $afterExists = Test-Path -LiteralPath $entry.Path -PathType Leaf
        $afterHash = ''
        $afterFile = ''
        if ($afterExists) {
            $bytes = [System.IO.File]::ReadAllBytes($entry.Path)
            if (-not (Test-ECBinaryBytes $bytes)) {
                $afterHash = Get-ECFileHash $bytes
                $afterFile = 'after-' + $index + '.bin'
                [System.IO.File]::WriteAllBytes((Join-Path $Turn.Directory $afterFile), $bytes)
            }
        }
        $entry.AfterExists = $afterExists
        $entry.AfterHash = $afterHash
        $entry.AfterFile = $afterFile
        $files += [pscustomobject]@{
            path = $entry.Path
            relativePath = $entry.RelativePath
            beforeExists = $entry.BeforeExists
            beforeFile = $entry.BeforeFile
            beforeHash = $entry.BeforeHash
            afterExists = $entry.AfterExists
            afterFile = $entry.AfterFile
            afterHash = $entry.AfterHash
        }
        $index++
    }
    $tail = @()
    if ($Messages.Count -gt $Turn.MessageCountBefore) {
        $tail = @($Messages[$Turn.MessageCountBefore..($Messages.Count - 1)])
    }
    $manifest = [pscustomobject]@{
        version = 1
        directory = $Turn.Directory
        sessionId = $Turn.SessionId
        turn = $Turn.Number
        assistantHash = $Turn.AssistantHash
        messageCountBefore = $Turn.MessageCountBefore
        messagesAfterTail = @($tail)
        files = @($files)
        createdAt = (Get-Date).ToString('o')
    }
    $manifestPath = Join-Path $Turn.Directory 'manifest.json'
    [System.IO.File]::WriteAllText($manifestPath, ($manifest | ConvertTo-Json -Depth 20), (New-Object System.Text.UTF8Encoding($false)))
    $Turn.ManifestPath = $manifestPath
    $Turn.Completed = $true
    return $true
}

function Get-ECCurrentFileHash {
    param([string]$Path)
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { return '' }
    return (Get-ECFileHash ([System.IO.File]::ReadAllBytes($Path)))
}

function Restore-ECSnapshotFiles {
    param(
        [object]$Manifest,
        [string]$Direction
    )

    foreach ($file in @($Manifest.files)) {
        $pathCheck = Test-ECPathAllowed -Path ([string]$file.path) -Mode write -Config (Get-ECConfig)
        if (-not $pathCheck.Allowed) { throw "El snapshot contiene una ruta fuera de la politica: $($file.path)" }
        $useAfter = ($Direction -eq 'redo')
        $exists = if ($useAfter) { [bool]$file.afterExists } else { [bool]$file.beforeExists }
        $sourceFile = if ($useAfter) { [string]$file.afterFile } else { [string]$file.beforeFile }
        $expected = if ($useAfter) { [string]$file.afterHash } else { [string]$file.beforeHash }
        if ($exists -and $sourceFile) {
            $directory = [string]$Manifest.directory
            if (-not $directory -and $ManifestPath) { $directory = Split-Path -Parent ([string]$ManifestPath) }
            $source = Join-Path $directory $sourceFile
            $bytes = [System.IO.File]::ReadAllBytes($source)
            $parent = Split-Path -Parent ([string]$file.path)
            if ($parent -and -not (Test-Path -LiteralPath $parent)) { New-Item -ItemType Directory -Path $parent -Force | Out-Null }
            [System.IO.File]::WriteAllBytes([string]$file.path, $bytes)
        }
        elseif (-not $exists -and (Test-Path -LiteralPath ([string]$file.path))) {
            Remove-Item -LiteralPath ([string]$file.path) -Force
        }
    }
}

function Test-ECSnapshotRestoreSafe {
    param(
        [object]$Manifest,
        [string]$Direction
    )

    foreach ($file in @($Manifest.files)) {
        $current = Get-ECCurrentFileHash -Path ([string]$file.path)
        if ($Direction -eq 'undo') {
            $expected = [string]$file.afterHash
            if ($current -ne $expected) { return $false }
        }
        else {
            $expected = if ([bool]$file.beforeExists) { [string]$file.beforeHash } else { '' }
            if ($current -ne $expected) { return $false }
        }
    }
    return $true
}

function Undo-ECSnapshot {
    param(
        [System.Collections.ArrayList]$Messages,
        [object]$Config = (Get-ECConfig)
    )

    $turns = Get-ECSnapshotTurnObjects
    $selectedTurn = $turns | Where-Object { $_.Completed -and -not $_.Undone -and -not $_.Stale } | Select-Object -Last 1
    if (-not $selectedTurn) { return [pscustomobject]@{ Success = $false; Message = 'No hay turnos para deshacer.' } }
    $manifest = Get-Content -LiteralPath $selectedTurn.ManifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
    Add-Member -InputObject $manifest -NotePropertyName ManifestPath -NotePropertyValue $selectedTurn.ManifestPath -Force
    if (-not (Test-ECSnapshotRestoreSafe -Manifest $manifest -Direction 'undo')) {
        return [pscustomobject]@{ Success = $false; Message = 'No se puede deshacer: un archivo cambio fuera de EC CLI.' }
    }
    Restore-ECSnapshotFiles -Manifest $manifest -Direction 'undo'
    if ($Messages.Count -gt $selectedTurn.MessageCountBefore) {
        $Messages.RemoveRange($selectedTurn.MessageCountBefore, ($Messages.Count - $selectedTurn.MessageCountBefore))
    }
    $selectedTurn.Undone = $true
    $selectedTurn.Redone = $false
    return [pscustomobject]@{ Success = $true; Message = ("Turno {0} deshecho. No se revirtieron procesos, red ni bases de datos." -f $selectedTurn.Number) }
}

function Redo-ECSnapshot {
    param(
        [System.Collections.ArrayList]$Messages,
        [object]$Config = (Get-ECConfig)
    )

    $turns = Get-ECSnapshotTurnObjects
    $selectedTurn = $turns | Where-Object { $_.Completed -and $_.Undone -and -not $_.Stale } | Select-Object -Last 1
    if (-not $selectedTurn) { return [pscustomobject]@{ Success = $false; Message = 'No hay turnos para rehacer.' } }
    $manifest = Get-Content -LiteralPath $selectedTurn.ManifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
    Add-Member -InputObject $manifest -NotePropertyName ManifestPath -NotePropertyValue $selectedTurn.ManifestPath -Force
    if (-not (Test-ECSnapshotRestoreSafe -Manifest $manifest -Direction 'redo')) {
        return [pscustomobject]@{ Success = $false; Message = 'No se puede rehacer: un archivo cambio fuera de EC CLI.' }
    }
    Restore-ECSnapshotFiles -Manifest $manifest -Direction 'redo'
    if ($Messages.Count -gt $selectedTurn.MessageCountBefore) {
        $Messages.RemoveRange($selectedTurn.MessageCountBefore, ($Messages.Count - $selectedTurn.MessageCountBefore))
    }
    foreach ($message in @($manifest.messagesAfterTail)) { [void]$Messages.Add($message) }
    $selectedTurn.Undone = $false
    $selectedTurn.Redone = $true
    return [pscustomobject]@{ Success = $true; Message = ("Turno {0} rehecho. No se reaplicaron procesos, red ni bases de datos." -f $selectedTurn.Number) }
}

# ---------------------------------------------------------------------------
# Child agent sessions
# ---------------------------------------------------------------------------

function Invoke-ECSubagent {
    param(
        [string]$AgentName,
        [string]$Prompt,
        [object]$Config = (Get-ECConfig)
    )

    if ($Config.subagents -and $Config.subagents.enabled -eq $false) { throw 'Los subagentes estan deshabilitados.' }
    $target = Get-ECAgent $AgentName
    if (-not $target) { throw "Agente no encontrado: $AgentName" }
    $mode = [string]$target.mode
    if (-not $mode) { $mode = 'primary' }
    if ($mode -notin @('subagent', 'all')) { throw "El agente $AgentName no es un subagente." }
    if ([string]::IsNullOrWhiteSpace($Prompt)) { throw 'Falta el prompt del subagente.' }

    $depth = [int](Get-ECRuntime 'SubagentDepth')
    $maximumDepth = 1
    if ($Config.subagents -and [int]$Config.subagents.maxDepth -gt 0) { $maximumDepth = [int]$Config.subagents.maxDepth }
    if ($depth -ge $maximumDepth) { throw 'Se alcanzo la profundidad maxima de subagentes.' }

    $parentAgent = [string](Get-ECRuntime 'Agent')
    $childMessages = New-Object System.Collections.ArrayList
    [void]$childMessages.Add((New-ECMessage 'system' (Get-ECAgentSystemPrompt -Name $AgentName -Config $Config)))
    [void]$childMessages.Add((New-ECMessage 'user' $Prompt))
    Set-ECRuntime @{ SubagentDepth = ($depth + 1); Agent = $AgentName }
    try {
        $answer = Invoke-ECAgentTurn -Messages $childMessages -AgentName $AgentName -Config $Config -Query $Prompt -Quiet
        $safe = [regex]::Replace(('subagent-' + $AgentName + '-' + [guid]::NewGuid().ToString('N').Substring(0, 8)), '[^a-zA-Z0-9_-]', '_')
        $sessionPath = Save-ECSession -Name $safe -Messages $childMessages.ToArray() -Agent $AgentName -Workspace (Get-ECWorkspaceRoot) -Model ([string](Get-ECRuntime 'ModelId'))
        return ([pscustomobject]@{
            agent = $AgentName
            report = [string]$answer
            session = $sessionPath
        } | ConvertTo-Json -Depth 8)
    }
    finally {
        Set-ECRuntime @{ SubagentDepth = $depth; Agent = $parentAgent }
    }
}

Export-ModuleMember -Function @(
    'Test-ECSimpleGlob', 'Resolve-ECWorkspaceLocalPath', 'Get-ECRelativeWorkspacePath',
    'Get-ECMemoryDirectory', 'Save-ECMemory', 'Get-ECMemoryContext',
    'ConvertFrom-EcAnsiText', 'Get-ECJsonFileChecks', 'Get-ECTestSummary', 'Invoke-ECProcessCapture', 'Invoke-ECVerify',
    'Read-ECMarkdownFrontmatter', 'Get-ECInstructionCandidateFiles', 'Get-ECProjectInstructions',
    'Get-ECCustomCommandDirectory', 'Get-ECCustomCommands', 'Split-ECCommandArguments', 'Expand-ECCommandTemplate',
    'Get-ECSkillDirectory', 'Get-ECSkills', 'Get-ECSkill',
    'Get-ECPermissionAction', 'ConvertTo-ECPermissionRules', 'Get-ECPermissionRules',
    'Test-ECFinePermissionsActive', 'Get-ECPermissionTarget', 'Test-ECPermissionResourceMatch',
    'Get-ECPermissionDecision', 'Test-ECHardPermission', 'Invoke-ECFinePermission',
    'Convert-ECPromptWithAttachments', 'Invoke-ECLocalShellCommand',
    'Get-ECBuiltinCommandNames', 'Get-ECSlashCommands', 'Get-ECSlashCommandCompletions',
    'Get-ECConversationChars', 'New-ECExtractiveSummary', 'Compact-ECMessages', 'Invoke-ECAutoCompaction',
    'Get-ECSnapshotRoot', 'Get-ECFileHash', 'Test-ECBinaryBytes', 'Test-ECPathIgnored',
    'New-ECSnapshotTurn', 'Register-ECFileSnapshot', 'Complete-ECSnapshotTurn',
    'Undo-ECSnapshot', 'Redo-ECSnapshot', 'Invoke-ECSubagent'
)
