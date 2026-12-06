# EC.Knowledge.psm1 - Indice RAG local para un dataset configurable de Hugging Face.
# Compatible con PowerShell 5.1. El contenido del dataset se trata como dato no confiable.

$script:ECCoreModule = Join-Path $PSScriptRoot 'EC.Core.psm1'
if (-not (Get-Command -Name 'Resolve-ECPath' -CommandType Function -ErrorAction SilentlyContinue)) {
    if (Test-Path -LiteralPath $script:ECCoreModule) {
        Import-Module $script:ECCoreModule -Force -DisableNameChecking -ErrorAction Stop
    }
}

$script:ECKnowledgeDefaults = @{
    enabled         = $false
    dataset         = 'Vyber07/cyber-security'
    revision        = 'bc7a780571cb67d482250649ab573908b9557873'
    license         = 'Apache-2.0'
    source          = ''
    cacheDir        = 'data/knowledge/cache'
    indexPath       = 'data/knowledge/index.jsonl'
    manifestPath    = 'data/knowledge/manifest.json'
    tokenEnv        = 'HF_TOKEN'
    domain          = 'cybersecurity'
    include         = @()
    exclude         = @()
    maxFileBytes    = 8388608
    maxFiles        = 120
    maxTotalBytes   = 67108864
    maxApiBytes     = 2097152
    chunkChars      = 1800
    overlapChars    = 180
    maxResults      = 4
    maxContextChars = 4500
    queryPatterns   = @()
}

function Get-ECKnowledgeProperty {
    [CmdletBinding()]
    param(
        [object]$Object,
        [string[]]$Names
    )

    if ($null -eq $Object) { return $null }

    foreach ($name in $Names) {
        if ($Object -is [System.Collections.IDictionary]) {
            foreach ($key in $Object.Keys) {
                if ([string]::Equals([string]$key, $name, [System.StringComparison]::OrdinalIgnoreCase)) {
                    return $Object[$key]
                }
            }
            continue
        }

        foreach ($property in $Object.PSObject.Properties) {
            if ([string]::Equals($property.Name, $name, [System.StringComparison]::OrdinalIgnoreCase)) {
                return $property.Value
            }
        }
    }
    return $null
}

function Get-ECKnowledgePositiveInt {
    param(
        [object]$Value,
        [int]$Default
    )

    if ($null -eq $Value) { return $Default }
    try {
        $number = [int]$Value
        if ($number -gt 0) { return $number }
    }
    catch { }
    return $Default
}

function Get-ECKnowledgeNonNegativeInt {
    param(
        [object]$Value,
        [int]$Default = 0
    )

    if ($null -eq $Value) { return $Default }
    try {
        $number = [int]$Value
        if ($number -ge 0) { return $number }
    }
    catch { }
    return $Default
}

function Get-ECKnowledgeEnabled {
    param([object]$Value)

    if ($null -eq $Value) { return $false }
    if ($Value -is [bool]) { return [bool]$Value }
    $text = ([string]$Value).Trim().ToLowerInvariant()
    return (-not ($text -eq '' -or $text -eq 'false' -or $text -eq '0' -or $text -eq 'no' -or $text -eq 'off'))
}

function Get-ECKnowledgeSettings {
    param([object]$Config)

    $knowledge = Get-ECKnowledgeProperty $Config @('knowledge')
    $settings = @{}
    foreach ($key in $script:ECKnowledgeDefaults.Keys) {
        $settings[$key] = $script:ECKnowledgeDefaults[$key]
    }

    if ($null -ne $knowledge) {
        foreach ($key in $script:ECKnowledgeDefaults.Keys) {
            $value = Get-ECKnowledgeProperty $knowledge @($key)
            if ($null -ne $value) { $settings[$key] = $value }
        }
    }

    $settings.enabled = Get-ECKnowledgeEnabled $settings.enabled
    $settings.dataset = ([string]$settings.dataset).Trim()
    if (-not $settings.dataset) { $settings.dataset = $script:ECKnowledgeDefaults.dataset }
    $settings.revision = ([string]$settings.revision).Trim()
    if (-not $settings.revision) { $settings.revision = $script:ECKnowledgeDefaults.revision }
    $settings.license = [string]$settings.license
    $settings.source = ([string]$settings.source).Trim()
    $settings.cacheDir = ([string]$settings.cacheDir).Trim()
    if (-not $settings.cacheDir) { $settings.cacheDir = $script:ECKnowledgeDefaults.cacheDir }
    $settings.indexPath = ([string]$settings.indexPath).Trim()
    if (-not $settings.indexPath) { $settings.indexPath = $script:ECKnowledgeDefaults.indexPath }
    $settings.manifestPath = ([string]$settings.manifestPath).Trim()
    if (-not $settings.manifestPath) { $settings.manifestPath = $script:ECKnowledgeDefaults.manifestPath }
    $settings.tokenEnv = ([string]$settings.tokenEnv).Trim()
    if (-not $settings.tokenEnv) { $settings.tokenEnv = $script:ECKnowledgeDefaults.tokenEnv }
    $settings.domain = ([string]$settings.domain).Trim()
    if (-not $settings.domain) { $settings.domain = $script:ECKnowledgeDefaults.domain }
    $settings.include = @($settings.include)
    $settings.exclude = @($settings.exclude)
    $settings.queryPatterns = @($settings.queryPatterns)
    $settings.maxFileBytes = Get-ECKnowledgePositiveInt $settings.maxFileBytes $script:ECKnowledgeDefaults.maxFileBytes
    $settings.maxFiles = Get-ECKnowledgePositiveInt $settings.maxFiles $script:ECKnowledgeDefaults.maxFiles
    $settings.maxTotalBytes = Get-ECKnowledgePositiveInt $settings.maxTotalBytes $script:ECKnowledgeDefaults.maxTotalBytes
    $settings.maxApiBytes = Get-ECKnowledgePositiveInt $settings.maxApiBytes $script:ECKnowledgeDefaults.maxApiBytes
    $settings.chunkChars = Get-ECKnowledgePositiveInt $settings.chunkChars $script:ECKnowledgeDefaults.chunkChars
    $settings.overlapChars = Get-ECKnowledgeNonNegativeInt $settings.overlapChars $script:ECKnowledgeDefaults.overlapChars
    if ($settings.overlapChars -ge $settings.chunkChars) { $settings.overlapChars = $settings.chunkChars - 1 }
    $settings.maxResults = Get-ECKnowledgeNonNegativeInt $settings.maxResults $script:ECKnowledgeDefaults.maxResults
    $settings.maxContextChars = Get-ECKnowledgeNonNegativeInt $settings.maxContextChars $script:ECKnowledgeDefaults.maxContextChars

    return [pscustomobject]$settings
}

function Get-ECKnowledgePaths {
    [CmdletBinding()]
    param([object]$Config)

    $settings = Get-ECKnowledgeSettings $Config
    return [pscustomobject]@{
        cacheDir     = (Resolve-ECPath $settings.cacheDir)
        indexPath    = (Resolve-ECPath $settings.indexPath)
        manifestPath = (Resolve-ECPath $settings.manifestPath)
    }
}

function Get-ECKnowledgeTokenNames {
    param([string]$TokenEnv)

    $names = New-Object System.Collections.ArrayList
    if (-not [string]::IsNullOrWhiteSpace($TokenEnv) -and $TokenEnv -match '^[A-Za-z_][A-Za-z0-9_]*$') {
        [void]$names.Add($TokenEnv)
    }
    if ($TokenEnv -ieq 'HF_TOKEN') {
        [void]$names.Add('HUGGING_FACE_HUB_TOKEN')
    }
    return @($names.ToArray() | Select-Object -Unique)
}

function Get-ECKnowledgeToken {
    param([string]$TokenEnv)

    foreach ($name in @(Get-ECKnowledgeTokenNames $TokenEnv)) {
        $token = [System.Environment]::GetEnvironmentVariable($name, 'Process')
        if (-not [string]::IsNullOrWhiteSpace($token)) { return $token }
    }
    return ''
}

function Get-ECKnowledgeAccessHint {
    param([int]$Status)

    if ($Status -eq 401 -or $Status -eq 403) {
        return ' Verifique el token y acepte las condiciones del dataset en Hugging Face.'
    }
    return ''
}

function Get-ECKnowledgeFiles {
    param([string]$Root)

    $files = New-Object System.Collections.ArrayList
    if (-not (Test-Path -LiteralPath $Root -PathType Container)) { return $files.ToArray() }

    $pending = New-Object System.Collections.Stack
    $pending.Push($Root)
    while ($pending.Count -gt 0) {
        $directory = [string]$pending.Pop()
        try {
            $children = @(Get-ChildItem -LiteralPath $directory -Force -ErrorAction Stop)
        }
        catch { continue }

        foreach ($child in $children) {
            if (($child.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0) { continue }
            if ($child.PSIsContainer) {
                $pending.Push($child.FullName)
            }
            else {
                [void]$files.Add($child.FullName)
            }
        }
    }

    return @($files.ToArray() | Sort-Object)
}

function Get-ECKnowledgeManifest {
    param([string]$Path)

    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { return $null }
    try {
        return (Get-Content -LiteralPath $Path -Raw -Encoding UTF8 | ConvertFrom-Json)
    }
    catch { return $null }
}

function Get-ECKnowledgeStatus {
    [CmdletBinding()]
    param([object]$Config)

    $settings = Get-ECKnowledgeSettings $Config
    $paths = Get-ECKnowledgePaths $Config
    $manifest = Get-ECKnowledgeManifest $paths.manifestPath

    $chunkCount = 0
    $sourceCount = 0
    $builtAt = ''
    if ($null -ne $manifest) {
        $chunkCount = Get-ECKnowledgeNonNegativeInt (Get-ECKnowledgeProperty $manifest @('chunkCount')) 0
        $sourceCount = Get-ECKnowledgeNonNegativeInt (Get-ECKnowledgeProperty $manifest @('sourceCount')) 0
        $builtAt = [string](Get-ECKnowledgeProperty $manifest @('builtAt'))
    }
    elseif (Test-Path -LiteralPath $paths.indexPath -PathType Leaf) {
        $sources = @{}
        foreach ($line in [System.IO.File]::ReadLines($paths.indexPath)) {
            if ([string]::IsNullOrWhiteSpace($line)) { continue }
            try { $entry = $line | ConvertFrom-Json } catch { continue }
            $chunkCount++
            $source = [string](Get-ECKnowledgeProperty $entry @('source'))
            if ($source) { $sources[$source] = $true }
        }
        $sourceCount = $sources.Count
    }

    $cacheBytes = [int64]0
    if (Test-Path -LiteralPath $paths.cacheDir -PathType Container) {
        foreach ($file in (Get-ECKnowledgeFiles $paths.cacheDir)) {
            try { $cacheBytes += [int64](New-Object System.IO.FileInfo($file)).Length } catch { }
        }
    }

    return [pscustomobject]@{
        Dataset        = $settings.dataset
        Revision       = $settings.revision
        License        = $settings.license
        Source         = $settings.source
        Enabled        = [bool]$settings.enabled
        TokenAvailable = (-not [string]::IsNullOrWhiteSpace((Get-ECKnowledgeToken $settings.tokenEnv)))
        CacheDir       = $paths.cacheDir
        CacheExists    = (Test-Path -LiteralPath $paths.cacheDir -PathType Container)
        IndexExists    = (Test-Path -LiteralPath $paths.indexPath -PathType Leaf)
        ManifestExists = (Test-Path -LiteralPath $paths.manifestPath -PathType Leaf)
        ChunkCount     = $chunkCount
        SourceCount    = $sourceCount
        CacheBytes     = $cacheBytes
        BuiltAt        = $builtAt
    }
}

function Test-ECKnowledgeQuery {
    [CmdletBinding()]
    param(
        [string]$Query,
        [object]$Config
    )

    $settings = Get-ECKnowledgeSettings $Config
    if (-not $settings.enabled) { return $false }
    if ([string]::IsNullOrWhiteSpace($Query)) { return $false }

    foreach ($patternValue in $settings.queryPatterns) {
        $pattern = [string]$patternValue
        if ([string]::IsNullOrWhiteSpace($pattern)) { continue }
        try {
            if ([regex]::IsMatch($Query, $pattern, [System.Text.RegularExpressions.RegexOptions]::IgnoreCase)) {
                return $true
            }
        }
        catch { }
    }
    return $false
}

function ConvertTo-ECKnowledgeTextValue {
    param([object]$Value)

    if ($null -eq $Value) { return '' }
    if ($Value -is [string]) { return [string]$Value }
    if ($Value -is [System.Collections.IDictionary]) {
        foreach ($name in @('text', 'content', 'value')) {
            $candidate = Get-ECKnowledgeProperty $Value @($name)
            if ($null -ne $candidate) { return (ConvertTo-ECKnowledgeTextValue $candidate) }
        }
        return ''
    }
    if ($Value -is [System.Collections.IEnumerable]) {
        $parts = New-Object System.Collections.ArrayList
        foreach ($item in $Value) {
            $text = ConvertTo-ECKnowledgeTextValue $item
            if (-not [string]::IsNullOrWhiteSpace($text)) { [void]$parts.Add($text) }
        }
        return ($parts -join "`n")
    }
    if ($Value -is [System.ValueType]) { return [string]$Value }

    foreach ($name in @('text', 'content', 'value')) {
        $candidate = Get-ECKnowledgeProperty $Value @($name)
        if ($null -ne $candidate) { return (ConvertTo-ECKnowledgeTextValue $candidate) }
    }
    return ''
}

function Add-ECKnowledgeRootRecords {
    param(
        [object]$Root,
        [System.Collections.ArrayList]$Records
    )

    if ($null -eq $Root) { return }
    if ($Root -is [string] -or $Root -is [System.ValueType]) {
        [void]$Records.Add($Root)
        return
    }
    if (($Root -is [System.Collections.IEnumerable]) -and -not ($Root -is [System.Collections.IDictionary])) {
        foreach ($item in $Root) { Add-ECKnowledgeRootRecords $item $Records }
        return
    }

    foreach ($containerName in @('data', 'records', 'examples', 'items')) {
        $container = Get-ECKnowledgeProperty $Root @($containerName)
        if (($null -ne $container) -and
            ($container -is [System.Collections.IEnumerable]) -and
            -not ($container -is [string]) -and
            -not ($container -is [System.Collections.IDictionary])) {
            foreach ($item in $container) { Add-ECKnowledgeRootRecords $item $Records }
            return
        }
    }

    $known = $false
    foreach ($name in @('conversations', 'messages', 'instruction', 'input', 'output', 'question', 'answer', 'prompt', 'completion', 'text', 'content')) {
        if ($null -ne (Get-ECKnowledgeProperty $Root @($name))) {
            $known = $true
            break
        }
    }
    if ($known) {
        [void]$Records.Add($Root)
        return
    }

    $objectValues = New-Object System.Collections.ArrayList
    foreach ($property in $Root.PSObject.Properties) {
        if (($property.Value -is [System.Collections.IEnumerable]) -and
            -not ($property.Value -is [string]) -and
            -not ($property.Value -is [System.Collections.IDictionary])) {
            [void]$objectValues.Add($property.Value)
        }
    }
    if ($objectValues.Count -gt 1) {
        foreach ($value in $objectValues) { Add-ECKnowledgeRootRecords $value $Records }
        return
    }

    [void]$Records.Add($Root)
}

function ConvertTo-ECKnowledgeRecordDocument {
    param(
        [object]$Record,
        [string]$Source,
        [string]$Domain,
        [string]$License
    )

    if ($null -eq $Record) { return $null }
    if ($Record -is [string] -or $Record -is [System.ValueType]) {
        $text = ([string]$Record).Trim()
        if (-not $text) { return $null }
        return [pscustomobject][ordered]@{
            Text   = $text
            Title  = $Source
            Source = $Source
            Domain = $Domain
            License = $License
        }
    }

    $title = [string](Get-ECKnowledgeProperty $Record @('title', 'name', 'subject', 'topic'))
    $citationValue = Get-ECKnowledgeProperty $Record @('citation', 'reference', 'url', 'source_url', 'sourceUrl', 'doc_id', 'document_id')
    if ($null -eq $citationValue) {
        $metadata = Get-ECKnowledgeProperty $Record @('metadata', 'meta')
        if ($null -ne $metadata) {
            $titleCandidate = Get-ECKnowledgeProperty $metadata @('title', 'name', 'subject', 'topic')
            if (-not $title -and $null -ne $titleCandidate) { $title = [string]$titleCandidate }
            $citationValue = Get-ECKnowledgeProperty $metadata @('citation', 'reference', 'url', 'source_url', 'sourceUrl', 'doc_id', 'document_id')
        }
    }
    if ($null -eq $citationValue) {
        $citationValue = Get-ECKnowledgeProperty $Record @('id')
    }

    $parts = New-Object System.Collections.ArrayList
    $conversations = Get-ECKnowledgeProperty $Record @('conversations')
    if ($null -ne $conversations) {
        $firstHuman = ''
        foreach ($turn in @($conversations)) {
            $role = [string](Get-ECKnowledgeProperty $turn @('from', 'role', 'speaker'))
            $value = (ConvertTo-ECKnowledgeTextValue (Get-ECKnowledgeProperty $turn @('value', 'content', 'text'))).Trim()
            if (-not $value) { continue }
            $label = $role
            if ($role -match '^(?i:human|user)$') { $label = 'Human' }
            elseif ($role -match '^(?i:gpt|assistant|bot)$') { $label = 'Assistant' }
            if (-not $label) { $label = 'Message' }
            [void]$parts.Add(($label + ': ' + $value))
            if (-not $firstHuman -and $label -eq 'Human') { $firstHuman = $value }
        }
        if (-not $title) { $title = $firstHuman }
    }

    $messages = Get-ECKnowledgeProperty $Record @('messages')
    if ($null -ne $messages) {
        $firstUser = ''
        foreach ($message in @($messages)) {
            $role = [string](Get-ECKnowledgeProperty $message @('role', 'from', 'speaker'))
            $value = (ConvertTo-ECKnowledgeTextValue (Get-ECKnowledgeProperty $message @('content', 'value', 'text'))).Trim()
            if (-not $value) { continue }
            $label = $role
            if ($role -match '^(?i:human|user)$') { $label = 'User' }
            elseif ($role -match '^(?i:gpt|assistant|bot)$') { $label = 'Assistant' }
            if (-not $label) { $label = 'Message' }
            [void]$parts.Add(($label + ': ' + $value))
            if (-not $firstUser -and $label -eq 'User') { $firstUser = $value }
        }
        if (-not $title) { $title = $firstUser }
    }

    if ($parts.Count -eq 0) {
        $instruction = [string](Get-ECKnowledgeProperty $Record @('instruction'))
        $input = [string](Get-ECKnowledgeProperty $Record @('input'))
        $output = [string](Get-ECKnowledgeProperty $Record @('output'))
        if ($instruction -or $input -or $output) {
            if ($instruction) { [void]$parts.Add(('Instruction: ' + $instruction)) }
            if ($input) { [void]$parts.Add(('Input: ' + $input)) }
            if ($output) { [void]$parts.Add(('Output: ' + $output)) }
            if (-not $title) { $title = $instruction }
        }
    }

    if ($parts.Count -eq 0) {
        $question = [string](Get-ECKnowledgeProperty $Record @('question'))
        $answer = [string](Get-ECKnowledgeProperty $Record @('answer'))
        if ($question -or $answer) {
            if ($question) { [void]$parts.Add(('Question: ' + $question)) }
            if ($answer) { [void]$parts.Add(('Answer: ' + $answer)) }
            if (-not $title) { $title = $question }
        }
    }

    if ($parts.Count -eq 0) {
        $prompt = [string](Get-ECKnowledgeProperty $Record @('prompt'))
        $completion = [string](Get-ECKnowledgeProperty $Record @('completion'))
        if ($prompt -or $completion) {
            if ($prompt) { [void]$parts.Add(('Prompt: ' + $prompt)) }
            if ($completion) { [void]$parts.Add(('Completion: ' + $completion)) }
            if (-not $title) { $title = $prompt }
        }
    }

    if ($parts.Count -eq 0) {
        $textValue = Get-ECKnowledgeProperty $Record @('text')
        if ($null -eq $textValue) { $textValue = Get-ECKnowledgeProperty $Record @('content') }
        $text = (ConvertTo-ECKnowledgeTextValue $textValue).Trim()
        if ($text) { [void]$parts.Add($text) }
    }

    $text = (($parts -join "`n") -replace "`r`n", "`n" -replace "`r", "`n").Trim()
    if (-not $text) { return $null }
    if (-not $title) { $title = $Source }

    $document = [ordered]@{
        Text    = $text
        Title   = $title
        Source  = $Source
        Domain  = $Domain
        License = $License
    }

    if ($null -ne $citationValue) {
        if ($citationValue -is [string] -or $citationValue -is [System.ValueType]) {
            $citation = [string]$citationValue
        }
        else {
            try { $citation = $citationValue | ConvertTo-Json -Depth 8 -Compress } catch { $citation = [string]$citationValue }
        }
        if (-not [string]::IsNullOrWhiteSpace($citation)) { $document['Citation'] = $citation }
    }

    return [pscustomobject]$document
}

function ConvertTo-ECKnowledgeDocuments {
    [CmdletBinding()]
    param(
        [string]$Path,
        [string]$Source = '',
        [string]$Domain = '',
        [string]$License = ''
    )

    if ([string]::IsNullOrWhiteSpace($Path)) { throw 'Se requiere la ruta de una fuente de conocimiento.' }
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { throw "No se encontro la fuente de conocimiento: $Path" }

    $sourceValue = $Source
    if ([string]::IsNullOrWhiteSpace($sourceValue)) {
        $sourceValue = [System.IO.Path]::GetFileName($Path)
    }

    $records = New-Object System.Collections.ArrayList
    $extension = [System.IO.Path]::GetExtension($Path).ToLowerInvariant()
    $lines = @([System.IO.File]::ReadLines($Path))

    if ($extension -eq '.jsonl') {
        $parsedWhole = $false
        $wholeText = ($lines -join "`n")
        if (-not [string]::IsNullOrWhiteSpace($wholeText)) {
            try {
                $root = $wholeText | ConvertFrom-Json
                Add-ECKnowledgeRootRecords $root $records
                $parsedWhole = $true
            }
            catch { }
        }
        if (-not $parsedWhole) {
            foreach ($line in $lines) {
                if ([string]::IsNullOrWhiteSpace($line)) { continue }
                try {
                    $record = $line | ConvertFrom-Json
                    Add-ECKnowledgeRootRecords $record $records
                }
                catch { }
            }
        }
    }
    else {
        $wholeText = ($lines -join "`n")
        if ([string]::IsNullOrWhiteSpace($wholeText)) { return @() }
        try {
            $root = $wholeText | ConvertFrom-Json
        }
        catch {
            throw "Fuente de conocimiento JSON invalida: $Path"
        }
        Add-ECKnowledgeRootRecords $root $records
    }

    $documents = New-Object System.Collections.ArrayList
    foreach ($record in $records) {
        $document = ConvertTo-ECKnowledgeRecordDocument $record $sourceValue $Domain $License
        if ($null -ne $document) { [void]$documents.Add($document) }
    }
    return $documents.ToArray()
}

function Split-ECKnowledgeText {
    [CmdletBinding()]
    param(
        [string]$Text,
        [int]$ChunkChars = 1800,
        [int]$OverlapChars = 180
    )

    if ($null -eq $Text) { return @() }
    if ($ChunkChars -le 0) { $ChunkChars = 1800 }
    if ($OverlapChars -lt 0) { $OverlapChars = 0 }
    if ($OverlapChars -ge $ChunkChars) { $OverlapChars = $ChunkChars - 1 }
    if ([string]::IsNullOrEmpty($Text)) { return @() }

    $chunks = New-Object System.Collections.ArrayList
    $length = $Text.Length
    $start = 0
    $step = $ChunkChars - $OverlapChars
    while ($start -lt $length) {
        $take = [Math]::Min($ChunkChars, $length - $start)
        [void]$chunks.Add($Text.Substring($start, $take))
        if ($start + $take -ge $length) { break }
        $start += $step
    }
    return $chunks.ToArray()
}

function Get-ECKnowledgeSha256 {
    param([string]$Path)

    $sha = [System.Security.Cryptography.SHA256]::Create()
    $stream = $null
    try {
        $stream = [System.IO.File]::OpenRead($Path)
        $bytes = $sha.ComputeHash($stream)
        return ([System.BitConverter]::ToString($bytes)).Replace('-', '').ToLowerInvariant()
    }
    finally {
        if ($null -ne $stream) { $stream.Dispose() }
        $sha.Dispose()
    }
}

function Get-ECKnowledgeHashText {
    param([string]$Text)

    $sha = [System.Security.Cryptography.SHA256]::Create()
    try {
        $bytes = $sha.ComputeHash([System.Text.Encoding]::UTF8.GetBytes($Text))
        return ([System.BitConverter]::ToString($bytes)).Replace('-', '').ToLowerInvariant()
    }
    finally {
        $sha.Dispose()
    }
}

function Get-ECKnowledgeRelativePath {
    param(
        [string]$Root,
        [string]$Path
    )

    $rootFull = [System.IO.Path]::GetFullPath($Root).TrimEnd([System.IO.Path]::DirectorySeparatorChar, [System.IO.Path]::AltDirectorySeparatorChar)
    $pathFull = [System.IO.Path]::GetFullPath($Path)
    $prefix = $rootFull + [System.IO.Path]::DirectorySeparatorChar
    if (-not $pathFull.StartsWith($prefix, [System.StringComparison]::OrdinalIgnoreCase)) {
        throw "La ruta de conocimiento esta fuera de la cache: $Path"
    }
    return $pathFull.Substring($prefix.Length).Replace('\', '/')
}

function Move-ECKnowledgeFileAtomic {
    param(
        [string]$TemporaryPath,
        [string]$DestinationPath
    )

    if (-not (Test-Path -LiteralPath $TemporaryPath -PathType Leaf)) {
        throw "Falta el archivo temporal de conocimiento: $TemporaryPath"
    }
    $destinationDirectory = Split-Path -Parent $DestinationPath
    if ($destinationDirectory -and -not (Test-Path -LiteralPath $destinationDirectory -PathType Container)) {
        New-Item -ItemType Directory -Path $destinationDirectory -Force | Out-Null
    }

    if (Test-Path -LiteralPath $DestinationPath -PathType Leaf) {
        try {
            [System.IO.File]::Replace($TemporaryPath, $DestinationPath, $null)
            return
        }
        catch { }
        Remove-Item -LiteralPath $DestinationPath -Force
    }
    [System.IO.File]::Move($TemporaryPath, $DestinationPath)
}

function New-ECKnowledgeIndex {
    [CmdletBinding()]
    param([object]$Config)

    $settings = Get-ECKnowledgeSettings $Config
    $paths = Get-ECKnowledgePaths $Config

    $allFiles = @(Get-ECKnowledgeFiles $paths.cacheDir)
    $files = New-Object System.Collections.ArrayList
    $selectedBytes = [int64]0
    foreach ($file in $allFiles) {
        $extension = [System.IO.Path]::GetExtension($file).ToLowerInvariant()
        if ($extension -ne '.json' -and $extension -ne '.jsonl') { continue }
        try {
            $full = [System.IO.Path]::GetFullPath($file)
            if ($full.Equals([System.IO.Path]::GetFullPath($paths.indexPath), [System.StringComparison]::OrdinalIgnoreCase)) { continue }
            if ($full.Equals([System.IO.Path]::GetFullPath($paths.manifestPath), [System.StringComparison]::OrdinalIgnoreCase)) { continue }
            $relative = Get-ECKnowledgeRelativePath $paths.cacheDir $full
            if (-not (Test-ECKnowledgeIncluded $relative $settings.include $settings.exclude)) { continue }
            $size = [int64](New-Object System.IO.FileInfo($full)).Length
            if ($size -gt $settings.maxFileBytes) { continue }
            if (($selectedBytes + $size) -gt $settings.maxTotalBytes) { continue }
            if ($files.Count -ge $settings.maxFiles) { break }
            [void]$files.Add([pscustomobject]@{ Path = $full; Relative = $relative; Size = $size })
            $selectedBytes += $size
        }
        catch { }
    }

    $indexDirectory = Split-Path -Parent $paths.indexPath
    $manifestDirectory = Split-Path -Parent $paths.manifestPath
    if ($indexDirectory -and -not (Test-Path -LiteralPath $indexDirectory -PathType Container)) {
        New-Item -ItemType Directory -Path $indexDirectory -Force | Out-Null
    }
    if ($manifestDirectory -and -not (Test-Path -LiteralPath $manifestDirectory -PathType Container)) {
        New-Item -ItemType Directory -Path $manifestDirectory -Force | Out-Null
    }

    $temporaryIndex = Join-Path $indexDirectory ('.ec-knowledge-index-' + [guid]::NewGuid().ToString('N') + '.tmp')
    $temporaryManifest = Join-Path $manifestDirectory ('.ec-knowledge-manifest-' + [guid]::NewGuid().ToString('N') + '.tmp')
    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    $writer = $null
    $chunkCount = 0
    $manifestFiles = New-Object System.Collections.ArrayList
    $fileHashes = [ordered]@{}
    $seenChunkHashes = @{}

    try {
        $writer = New-Object System.IO.StreamWriter($temporaryIndex, $false, $utf8NoBom)
        $writer.NewLine = "`n"

        foreach ($file in $files) {
            $relative = [string]$file.Relative
            $documents = @()
            try {
                $documents = @(ConvertTo-ECKnowledgeDocuments -Path ([string]$file.Path) -Source $relative -Domain $settings.domain -License $settings.license)
            }
            catch { continue }

            $fileChunkCount = 0
            $recordIndex = 0
            foreach ($document in $documents) {
                $chunks = @(Split-ECKnowledgeText -Text ([string]$document.Text) -ChunkChars $settings.chunkChars -OverlapChars $settings.overlapChars)
                $chunkIndex = 0
                foreach ($chunk in $chunks) {
                    $normalizedChunk = (([string]$chunk -replace '\s+', ' ').Trim()).ToLowerInvariant()
                    $contentHash = Get-ECKnowledgeHashText $normalizedChunk
                    if ($seenChunkHashes.ContainsKey($contentHash)) { continue }
                    $seenChunkHashes[$contentHash] = $true

                    $identityText = $relative + "`n" + $recordIndex + "`n" + $chunkIndex + "`n" + $chunk
                    $chunkMetadata = [ordered]@{
                        id          = ('chunk-' + (Get-ECKnowledgeHashText $identityText).Substring(0, 24))
                        source      = $relative
                        domain      = [string]$document.Domain
                        license     = [string]$document.License
                        dataset     = $settings.dataset
                        revision    = $settings.revision
                        title       = [string]$document.Title
                        text        = [string]$chunk
                        chunkIndex  = $chunkIndex
                        recordIndex = $recordIndex
                    }
                    if ($null -ne (Get-ECKnowledgeProperty $document @('citation'))) {
                        $chunkMetadata['citation'] = [string](Get-ECKnowledgeProperty $document @('citation'))
                    }
                    $json = $chunkMetadata | ConvertTo-Json -Depth 10 -Compress
                    $writer.WriteLine($json)
                    $chunkCount++
                    $fileChunkCount++
                    $chunkIndex++
                }
                $recordIndex++
            }

            if ($fileChunkCount -gt 0) {
                [void]$manifestFiles.Add($relative)
                $fileHashes[$relative] = Get-ECKnowledgeSha256 ([string]$file.Path)
            }
        }

        $writer.Flush()
        $writer.Dispose()
        $writer = $null

        $manifest = [ordered]@{
            dataset     = $settings.dataset
            revision    = $settings.revision
            license     = $settings.license
            builtAt     = ([DateTime]::UtcNow.ToString('o'))
            chunkCount  = $chunkCount
            sourceCount = $manifestFiles.Count
            files       = @($manifestFiles.ToArray())
            sha256      = $fileHashes
        }
        $manifestJson = $manifest | ConvertTo-Json -Depth 12
        [System.IO.File]::WriteAllText($temporaryManifest, $manifestJson + "`n", $utf8NoBom)

        Move-ECKnowledgeFileAtomic $temporaryIndex $paths.indexPath
        Move-ECKnowledgeFileAtomic $temporaryManifest $paths.manifestPath
    }
    finally {
        if ($null -ne $writer) { try { $writer.Dispose() } catch { } }
        if (Test-Path -LiteralPath $temporaryIndex -PathType Leaf) { Remove-Item -LiteralPath $temporaryIndex -Force -ErrorAction SilentlyContinue }
        if (Test-Path -LiteralPath $temporaryManifest -PathType Leaf) { Remove-Item -LiteralPath $temporaryManifest -Force -ErrorAction SilentlyContinue }
    }

    return (Get-ECKnowledgeStatus $Config)
}

function Get-ECKnowledgeTerms {
    param([string]$Query)

    $terms = New-Object System.Collections.ArrayList
    $seen = @{}
    foreach ($match in [regex]::Matches($Query.ToLowerInvariant(), '[\p{L}\p{N}]+')) {
        $term = $match.Value
        if ($term.Length -lt 2) { continue }
        if ($seen.ContainsKey($term)) { continue }
        $seen[$term] = $true
        [void]$terms.Add($term)
    }
    return $terms.ToArray()
}

function Get-ECKnowledgeOccurrenceCount {
    param(
        [string]$Text,
        [string]$Term
    )

    if ([string]::IsNullOrEmpty($Text) -or [string]::IsNullOrEmpty($Term)) { return 0 }
    try {
        return [regex]::Matches($Text, [regex]::Escape($Term), [System.Text.RegularExpressions.RegexOptions]::IgnoreCase).Count
    }
    catch { return 0 }
}

function Search-ECKnowledge {
    [CmdletBinding()]
    param(
        [string]$Query,
        [object]$Config,
        [int]$Limit = -1
    )

    $settings = Get-ECKnowledgeSettings $Config
    $paths = Get-ECKnowledgePaths $Config
    if ($Limit -lt 0) { $Limit = $settings.maxResults }
    if ($Limit -le 0) { return @() }
    if ([string]::IsNullOrWhiteSpace($Query)) { return @() }
    if (-not (Test-Path -LiteralPath $paths.indexPath -PathType Leaf)) { return @() }

    $terms = @(Get-ECKnowledgeTerms $Query)
    if ($terms.Count -eq 0) { return @() }
    $normalizedPhrase = ([regex]::Replace($Query.ToLowerInvariant(), '\s+', ' ')).Trim()

    $scored = New-Object System.Collections.ArrayList
    foreach ($line in [System.IO.File]::ReadLines($paths.indexPath)) {
        if ([string]::IsNullOrWhiteSpace($line)) { continue }
        try { $entry = $line | ConvertFrom-Json } catch { continue }

        $title = [string](Get-ECKnowledgeProperty $entry @('title'))
        $domain = [string](Get-ECKnowledgeProperty $entry @('domain'))
        $text = [string](Get-ECKnowledgeProperty $entry @('text'))
        if (-not $text) { continue }

        $score = 0.0
        foreach ($term in $terms) {
            $score += 3.0 * (Get-ECKnowledgeOccurrenceCount $title $term)
            $score += 2.0 * (Get-ECKnowledgeOccurrenceCount $domain $term)
            $score += 1.0 * (Get-ECKnowledgeOccurrenceCount $text $term)
        }
        if ($normalizedPhrase.Length -ge 3) {
            if ($title.IndexOf($normalizedPhrase, [System.StringComparison]::OrdinalIgnoreCase) -ge 0) { $score += 2.0 }
            if ($text.IndexOf($normalizedPhrase, [System.StringComparison]::OrdinalIgnoreCase) -ge 0) { $score += 1.0 }
        }
        if ($score -le 0) { continue }

        $citation = [string](Get-ECKnowledgeProperty $entry @('citation'))
        [void]$scored.Add([pscustomobject]@{
            Score    = [Math]::Round($score, 6)
            Text     = $text
            Source   = [string](Get-ECKnowledgeProperty $entry @('source'))
            Domain   = $domain
            License  = [string](Get-ECKnowledgeProperty $entry @('license'))
            Dataset  = [string](Get-ECKnowledgeProperty $entry @('dataset'))
            Revision = [string](Get-ECKnowledgeProperty $entry @('revision'))
            Title    = $title
            Citation = $citation
            _Order   = $scored.Count
        })
    }

    $ranked = @($scored.ToArray() | Sort-Object -Property @{ Expression = 'Score'; Descending = $true }, @{ Expression = 'Source'; Descending = $false }, @{ Expression = '_Order'; Descending = $false })
    if ($ranked.Count -gt $Limit) { $ranked = @($ranked[0..($Limit - 1)]) }

    $results = New-Object System.Collections.ArrayList
    foreach ($item in $ranked) {
        [void]$results.Add([pscustomobject]@{
            Score    = $item.Score
            Text     = $item.Text
            Source   = $item.Source
            Domain   = $item.Domain
            License  = $item.License
            Dataset  = $item.Dataset
            Revision = $item.Revision
            Title    = $item.Title
            Citation = $item.Citation
        })
    }
    return $results.ToArray()
}

function ConvertTo-ECKnowledgeContextText {
    param([string]$Text)

    if ($null -eq $Text) { return '' }
    try { return [System.Security.SecurityElement]::Escape($Text) }
    catch {
        $amp = [string][char]38
        $lt = [string][char]60
        $gt = [string][char]62
        $semi = [string][char]59
        return $Text.Replace($amp, ($amp + 'amp' + $semi)).Replace($lt, ($amp + 'lt' + $semi)).Replace($gt, ($amp + 'gt' + $semi))
    }
}

function Get-ECKnowledgeContext {
    [CmdletBinding()]
    param(
        [string]$Query,
        [object]$Config,
        [bool]$Explicit = $false
    )

    $settings = Get-ECKnowledgeSettings $Config
    $paths = Get-ECKnowledgePaths $Config
    $manifest = Get-ECKnowledgeManifest $paths.manifestPath
    $contextDataset = $settings.dataset
    $contextRevision = $settings.revision
    if ($null -ne $manifest) {
        $manifestDataset = [string](Get-ECKnowledgeProperty $manifest @('dataset'))
        $manifestRevision = [string](Get-ECKnowledgeProperty $manifest @('revision'))
        if (-not [string]::IsNullOrWhiteSpace($manifestDataset)) { $contextDataset = $manifestDataset }
        if (-not [string]::IsNullOrWhiteSpace($manifestRevision)) { $contextRevision = $manifestRevision }
    }

    if (-not $settings.enabled) {
        return [pscustomobject]@{ Used = $false; Text = ''; Results = @(); Reason = 'knowledge-disabled' }
    }
    if (-not (Test-Path -LiteralPath $paths.indexPath -PathType Leaf)) {
        return [pscustomobject]@{ Used = $false; Text = ''; Results = @(); Reason = 'index-not-found' }
    }
    if ((-not $Explicit) -and -not (Test-ECKnowledgeQuery -Query $Query -Config $Config)) {
        return [pscustomobject]@{ Used = $false; Text = ''; Results = @(); Reason = 'query-not-matched' }
    }

    $results = @(Search-ECKnowledge -Query $Query -Config $Config -Limit $settings.maxResults)
    if ($results.Count -eq 0) {
        return [pscustomobject]@{ Used = $false; Text = ''; Results = @(); Reason = 'no-results' }
    }

    $opening = '<ec-knowledge-context>' + "`n"
    $closing = "`n" + '</ec-knowledge-context>'
    $maxChars = $settings.maxContextChars
    if ($maxChars -lt ($opening.Length + $closing.Length)) {
        return [pscustomobject]@{ Used = $false; Text = ''; Results = $results; Reason = 'context-limit-too-small' }
    }

    $context = $opening
    $used = $false
    foreach ($result in $results) {
        $separator = if ($used) { "`n" } else { '' }
        $source = ConvertTo-ECKnowledgeContextText ([string]$result.Source)
        $domain = ConvertTo-ECKnowledgeContextText ([string]$result.Domain)
        $license = ConvertTo-ECKnowledgeContextText ([string]$result.License)
        $dataset = ConvertTo-ECKnowledgeContextText $contextDataset
        $revision = ConvertTo-ECKnowledgeContextText $contextRevision
        $header = $separator + '[source=' + $source + ' domain=' + $domain + ' license=' + $license + ' dataset=' + $dataset + ' revision=' + $revision + ']' + "`n"
        $available = $maxChars - $closing.Length - $context.Length - $header.Length
        if ($available -le 0) { break }

        $body = ConvertTo-ECKnowledgeContextText ([string]$result.Text)
        if ($body.Length -gt $available) {
            $body = $body.Substring(0, $available)
            $lastAmp = $body.LastIndexOf([char]38)
            if ($lastAmp -ge 0) {
                $entityEnd = $body.IndexOf([char]59, $lastAmp)
                if ($entityEnd -lt 0) { $body = $body.Substring(0, $lastAmp) }
                else { $body = $body.Substring(0, $entityEnd + 1) }
            }
        }
        if (-not $body) { break }
        $context += $header + $body
        $used = $true
    }

    if (-not $used) {
        return [pscustomobject]@{ Used = $false; Text = ''; Results = $results; Reason = 'no-context-content' }
    }

    $context += $closing
    if ($context.Length -gt $maxChars) {
        return [pscustomobject]@{ Used = $false; Text = ''; Results = $results; Reason = 'context-limit-exceeded' }
    }
    return [pscustomobject]@{ Used = $true; Text = $context; Results = $results; Reason = 'ok' }
}

function Test-ECKnowledgeSafePath {
    param(
        [string]$Path,
        [string]$CacheRoot
    )

    if ([string]::IsNullOrWhiteSpace($Path)) { return $false }
    $normalized = $Path.Replace('\', '/')
    if ($normalized.StartsWith('/') -or $normalized -match '^[A-Za-z]:') { return $false }
    if ($normalized.IndexOf(':') -ge 0) { return $false }

    $segments = @($normalized.Split('/'))
    if ($segments.Count -eq 0) { return $false }
    foreach ($segment in $segments) {
        if (-not $segment -or $segment -eq '.' -or $segment -eq '..') { return $false }
        if ($segment.EndsWith(' ') -or $segment.EndsWith('.')) { return $false }
        if ($segment.IndexOfAny([System.IO.Path]::GetInvalidFileNameChars()) -ge 0) { return $false }
    }

    try {
        $root = [System.IO.Path]::GetFullPath($CacheRoot).TrimEnd([System.IO.Path]::DirectorySeparatorChar, [System.IO.Path]::AltDirectorySeparatorChar)
        $candidate = [System.IO.Path]::GetFullPath((Join-Path $root ($segments -join [System.IO.Path]::DirectorySeparatorChar)))
        $prefix = $root + [System.IO.Path]::DirectorySeparatorChar
        if (-not $candidate.StartsWith($prefix, [System.StringComparison]::OrdinalIgnoreCase)) { return $false }

        $current = $root
        foreach ($segment in $segments) {
            $current = Join-Path $current $segment
            if (Test-Path -LiteralPath $current) {
                $item = Get-Item -LiteralPath $current -Force -ErrorAction Stop
                if (($item.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0) { return $false }
            }
        }
        return $true
    }
    catch { return $false }
}

function ConvertTo-ECKnowledgeGlobRegex {
    param([string]$Pattern)

    $normalized = $Pattern.Replace('\', '/').Trim()
    if ($normalized.StartsWith('./')) { $normalized = $normalized.Substring(2) }
    $builder = New-Object System.Text.StringBuilder
    [void]$builder.Append('^')
    foreach ($character in $normalized.ToCharArray()) {
        if ($character -eq '*') { [void]$builder.Append('.*') }
        elseif ($character -eq '?') { [void]$builder.Append('.') }
        else { [void]$builder.Append([regex]::Escape([string]$character)) }
    }
    [void]$builder.Append('$')
    return $builder.ToString()
}

function Test-ECKnowledgeGlob {
    param(
        [string]$Path,
        [string]$Pattern
    )

    if ([string]::IsNullOrWhiteSpace($Pattern)) { return $false }
    $normalizedPath = $Path.Replace('\', '/')
    $regex = ConvertTo-ECKnowledgeGlobRegex $Pattern
    try {
        if ([regex]::IsMatch($normalizedPath, $regex, [System.Text.RegularExpressions.RegexOptions]::IgnoreCase)) { return $true }
        if ($Pattern.IndexOf('/') -lt 0) {
            $leaf = [System.IO.Path]::GetFileName($normalizedPath)
            if ([regex]::IsMatch($leaf, $regex, [System.Text.RegularExpressions.RegexOptions]::IgnoreCase)) { return $true }
        }
    }
    catch { }
    return $false
}

function Test-ECKnowledgeIncluded {
    param(
        [string]$Path,
        [object[]]$Include,
        [object[]]$Exclude
    )

    foreach ($pattern in @($Exclude)) {
        if (Test-ECKnowledgeGlob $Path ([string]$pattern)) { return $false }
    }
    if (@($Include).Count -eq 0) { return $true }
    foreach ($pattern in @($Include)) {
        if (Test-ECKnowledgeGlob $Path ([string]$pattern)) { return $true }
    }
    return $false
}

function Get-ECKnowledgeHttpStatusCode {
    param([object]$Exception)

    if ($null -eq $Exception) { return 0 }
    try {
        if ($null -ne $Exception.Response -and $null -ne $Exception.Response.StatusCode) {
            return [int]$Exception.Response.StatusCode
        }
    }
    catch { }
    return 0
}

function Get-ECKnowledgeNextPageUri {
    param([string]$Link)

    if ([string]::IsNullOrWhiteSpace($Link)) { return '' }
    $matches = [regex]::Matches($Link, '<([^>]+)>\s*;\s*rel="?next"?', [System.Text.RegularExpressions.RegexOptions]::IgnoreCase)
    foreach ($match in $matches) {
        $candidate = [string]$match.Groups[1].Value
        try {
            $uri = [System.Uri]$candidate
            if ($uri.Scheme -eq 'https' -and $uri.Host -ieq 'huggingface.co') {
                return $uri.AbsoluteUri
            }
        }
        catch { }
    }
    return ''
}

function Read-ECKnowledgeBoundedText {
    param(
        [System.IO.Stream]$InputStream,
        [int64]$MaximumBytes = 2097152
    )

    if ($null -eq $InputStream) { return '' }
    if ($MaximumBytes -le 0) { $MaximumBytes = 2097152 }
    $memory = New-Object System.IO.MemoryStream
    try {
        $buffer = New-Object byte[] 81920
        $total = [int64]0
        while ($true) {
            $read = $InputStream.Read($buffer, 0, $buffer.Length)
            if ($read -le 0) { break }
            if (($total + $read) -gt $MaximumBytes) {
                throw 'La respuesta de la API de Hugging Face excede el limite de bytes configurado.'
            }
            $memory.Write($buffer, 0, $read)
            $total += $read
        }
        return [System.Text.Encoding]::UTF8.GetString($memory.ToArray())
    }
    finally {
        $memory.Dispose()
    }
}

function Invoke-ECKnowledgeApiGet {
    param(
        [string]$Uri,
        [string]$Token = '',
        [switch]$WithMetadata,
        [int64]$MaximumBytes = 2097152
    )

    $request = $null
    $response = $null
    $input = $null
    $oldProtocol = [System.Net.ServicePointManager]::SecurityProtocol
    if ($MaximumBytes -le 0) { $MaximumBytes = 2097152 }
    try {
        [System.Net.ServicePointManager]::SecurityProtocol = $oldProtocol -bor [System.Net.SecurityProtocolType]::Tls12
        $request = [System.Net.HttpWebRequest]::Create($Uri)
        $request.Method = 'GET'
        $request.AllowAutoRedirect = $false
        $request.UserAgent = 'EC-CLI knowledge client'
        $request.Timeout = 30000
        $request.ReadWriteTimeout = 30000
        if (-not [string]::IsNullOrWhiteSpace($Token)) {
            $request.Headers['Authorization'] = 'Bearer ' + $Token
        }
        $response = $request.GetResponse()
        if ($response.ContentLength -gt $MaximumBytes) {
            throw 'La respuesta de la API de Hugging Face excede el limite de bytes configurado.'
        }
        $input = $response.GetResponseStream()
        $content = Read-ECKnowledgeBoundedText -InputStream $input -MaximumBytes $MaximumBytes
        if ($WithMetadata) {
            $nextUri = Get-ECKnowledgeNextPageUri ([string]$response.Headers['Link'])
            return [pscustomobject]@{ Content = $content; NextUri = $nextUri }
        }
        return $content
    }
    catch [System.Net.WebException] {
        $status = Get-ECKnowledgeHttpStatusCode $_.Exception
        $detail = ''
        try {
            if ($null -ne $_.Exception.Response) {
                $errorInput = $_.Exception.Response.GetResponseStream()
                $detail = Read-ECKnowledgeBoundedText -InputStream $errorInput -MaximumBytes $MaximumBytes
                if ($null -ne $errorInput) { $errorInput.Dispose() }
            }
        }
        catch {
            $detail = 'La respuesta de error supero el limite de bytes configurado.'
        }
        if ($detail.Length -gt 300) { $detail = $detail.Substring(0, 300) }
        $detail = ([regex]::Replace($detail, '\s+', ' ')).Trim()
        if (-not [string]::IsNullOrWhiteSpace($Token)) {
            $detail = $detail.Replace($Token, '[REDACTED]')
        }
        $_.Exception.Data['ECStatusCode'] = $status
        $message = "La solicitud a la API de Hugging Face fallo ($status)."
        if ($detail) { $message += ' ' + $detail }
        $message += Get-ECKnowledgeAccessHint $status
        throw $message
    }
    finally {
        if ($null -ne $input) { try { $input.Dispose() } catch { } }
        if ($null -ne $response) { try { $response.Close() } catch { } }
        [System.Net.ServicePointManager]::SecurityProtocol = $oldProtocol
    }
}

function ConvertTo-ECKnowledgeLicenseKey {
    param([object]$Value)

    if ($null -eq $Value) { return '' }
    if (($Value -is [System.Collections.IEnumerable]) -and -not ($Value -is [string])) {
        foreach ($item in $Value) {
            $candidate = ConvertTo-ECKnowledgeLicenseKey $item
            if ($candidate) { return $candidate }
        }
        return ''
    }
    if (-not ($Value -is [string]) -and -not ($Value -is [System.ValueType])) {
        foreach ($name in @('id', 'name', 'value')) {
            $candidate = Get-ECKnowledgeProperty $Value @($name)
            if ($null -ne $candidate) { return (ConvertTo-ECKnowledgeLicenseKey $candidate) }
        }
        return ''
    }

    $text = ([string]$Value).Trim().ToLowerInvariant()
    if (-not $text) { return '' }
    $text = $text -replace '[^a-z0-9.+-]+', '-'
    $text = $text -replace '-+', '-'
    return $text.Trim('-')
}

function Get-ECKnowledgeRemoteLicense {
    param([object]$DatasetInfo)

    if ($null -eq $DatasetInfo) { return '' }
    $cardData = Get-ECKnowledgeProperty $DatasetInfo @('cardData', 'card_data')
    $licenseValue = Get-ECKnowledgeProperty $cardData @('license', 'license_id', 'license_name')
    if ($null -eq $licenseValue) {
        $licenseValue = Get-ECKnowledgeProperty $DatasetInfo @('license', 'license_id', 'license_name')
    }
    $license = ConvertTo-ECKnowledgeLicenseKey $licenseValue
    if ($license) { return $license }

    foreach ($tag in @(Get-ECKnowledgeProperty $DatasetInfo @('tags'))) {
        $tagText = ([string]$tag).Trim().ToLowerInvariant()
        if ($tagText.StartsWith('license:')) {
            return (ConvertTo-ECKnowledgeLicenseKey $tagText.Substring(8))
        }
    }
    return ''
}

function Assert-ECKnowledgeRemoteMetadata {
    param(
        [object]$DatasetInfo,
        [object]$Settings
    )

    if ($null -eq $DatasetInfo) {
        throw 'Hugging Face no devolvio los metadatos del dataset; la descarga se cancela por seguridad.'
    }
    $remoteRevision = [string](Get-ECKnowledgeProperty $DatasetInfo @('sha', 'revision'))
    if (-not $remoteRevision) {
        throw 'Hugging Face no devolvio la revision del dataset; la descarga se cancela por seguridad.'
    }
    if ($remoteRevision -ine [string]$Settings.revision) {
        throw "La revision remota '$remoteRevision' no coincide con la revision configurada '$($Settings.revision)'."
    }

    $remoteLicense = Get-ECKnowledgeRemoteLicense $DatasetInfo
    if (-not $remoteLicense) {
        throw 'Hugging Face no devolvio la licencia del dataset; la descarga se cancela por seguridad.'
    }
    $configuredLicense = ConvertTo-ECKnowledgeLicenseKey ([string]$Settings.license)
    if (-not $configuredLicense) {
        throw 'La licencia del dataset no esta configurada; la descarga se cancela por seguridad.'
    }
    if ($remoteLicense -ne $configuredLicense) {
        throw "La licencia remota '$remoteLicense' no coincide con la licencia configurada '$configuredLicense'."
    }
}

function Get-ECKnowledgeDatasetInfo {
    param(
        [string]$Dataset,
        [string]$Token,
        [string]$Revision = '',
        [int64]$MaximumBytes = 2097152
    )

    $parts = $Dataset.Split('/')
    if ($parts.Count -ne 2 -or -not $parts[0] -or -not $parts[1]) {
        throw "Identificador de dataset de Hugging Face invalido: $Dataset"
    }
    $encoded = [uri]::EscapeDataString($parts[0]) + '/' + [uri]::EscapeDataString($parts[1])
    if ([string]::IsNullOrWhiteSpace($Revision)) {
        $uri = 'https://huggingface.co/api/datasets/' + $encoded + '?full=true'
    }
    else {
        $encodedRevision = [uri]::EscapeDataString($Revision)
        $uri = 'https://huggingface.co/api/datasets/' + $encoded + '/revision/' + $encodedRevision + '?full=true'
    }
    $text = Invoke-ECKnowledgeApiGet -Uri $uri -Token $Token -MaximumBytes $MaximumBytes
    if ([string]::IsNullOrWhiteSpace($text)) { return $null }
    try { return ($text | ConvertFrom-Json) }
    catch { return $null }
}

function Get-ECKnowledgeTreeEntries {
    param(
        [string]$Dataset,
        [string]$Revision,
        [string]$Token,
        [int64]$MaximumBytes = 2097152
    )

    $parts = $Dataset.Split('/')
    if ($parts.Count -ne 2 -or -not $parts[0] -or -not $parts[1]) {
        throw "Identificador de dataset de Hugging Face invalido: $Dataset"
    }
    $encodedDataset = [uri]::EscapeDataString($parts[0]) + '/' + [uri]::EscapeDataString($parts[1])
    $encodedRevision = [uri]::EscapeDataString($Revision)
    $uri = 'https://huggingface.co/api/datasets/' + $encodedDataset + '/tree/' + $encodedRevision + '?recursive=true&expand=false&limit=1000'
    $entries = New-Object System.Collections.ArrayList
    $nextUri = ''

    for ($page = 0; $page -lt 20; $page++) {
        $pageResult = Invoke-ECKnowledgeApiGet -Uri $uri -Token $Token -WithMetadata -MaximumBytes $MaximumBytes
        $text = [string]$pageResult.Content
        if ([string]::IsNullOrWhiteSpace($text)) { break }

        try { $parsed = $text | ConvertFrom-Json }
        catch { throw 'Hugging Face devolvio una respuesta de arbol invalida.' }

        foreach ($entry in @($parsed)) {
            if ($null -eq $entry) { continue }
            $type = [string](Get-ECKnowledgeProperty $entry @('type'))
            $path = [string](Get-ECKnowledgeProperty $entry @('path'))
            if (-not $path) { continue }
            if ($type -and $type -ne 'file') { continue }
            [void]$entries.Add($entry)
        }
        if ($entries.Count -gt 10000) { throw 'El arbol remoto de Hugging Face excede el limite de paginas permitido.' }

        $nextUri = [string]$pageResult.NextUri
        if (-not $nextUri) { break }
        try {
            $next = [System.Uri]$nextUri
            if ($next.Scheme -ne 'https' -or $next.Host -ine 'huggingface.co') {
                throw 'La paginacion de Hugging Face apunta a un host no confiable.'
            }
            $uri = $next.AbsoluteUri
        }
        catch {
            throw 'La paginacion de Hugging Face contiene una URL invalida.'
        }
    }

    if ($nextUri) { throw 'El arbol remoto de Hugging Face excede el limite de paginas permitido.' }
    return @($entries.ToArray() | Sort-Object -Property @{ Expression = { [string](Get-ECKnowledgeProperty $_ @('path')) } })
}

function Get-ECKnowledgeEntrySize {
    param([object]$Entry)

    $sizeValue = Get-ECKnowledgeProperty $Entry @('size')
    if ($null -eq $sizeValue) {
        $lfs = Get-ECKnowledgeProperty $Entry @('lfs')
        if ($null -ne $lfs) { $sizeValue = Get-ECKnowledgeProperty $lfs @('size') }
    }
    if ($null -eq $sizeValue) { return $null }
    try {
        $size = [int64]$sizeValue
        if ($size -lt 0) { return $null }
        return $size
    }
    catch { return $null }
}

function Test-ECKnowledgeRedirectHost {
    param([string]$Host)

    if (-not $Host) { return $false }
    $lower = $Host.ToLowerInvariant()
    return ($lower -eq 'huggingface.co' -or $lower.EndsWith('.hf.co'))
}

function Invoke-ECKnowledgeFileDownload {
    param(
        [string]$Uri,
        [string]$TemporaryPath,
        [string]$Token,
        [int64]$MaximumBytes,
        [int64]$ExpectedBytes = -1
    )

    $currentUri = [System.Uri]$Uri
    $response = $null
    $input = $null
    $output = $null
    $keepTemporary = $false
    $oldProtocol = [System.Net.ServicePointManager]::SecurityProtocol

    try {
        [System.Net.ServicePointManager]::SecurityProtocol = $oldProtocol -bor [System.Net.SecurityProtocolType]::Tls12
        for ($redirects = 0; $redirects -lt 6; $redirects++) {
            if ($currentUri.Scheme -ne 'https') { throw 'Las descargas de conocimiento deben usar HTTPS.' }
            if (-not (Test-ECKnowledgeRedirectHost $currentUri.Host)) { throw 'La descarga de conocimiento redirigio a un host no confiable.' }

            $request = [System.Net.HttpWebRequest]::Create($currentUri)
            $request.Method = 'GET'
            $request.AllowAutoRedirect = $false
            $request.UserAgent = 'EC-CLI knowledge client'
            $request.Timeout = 60000
            $request.ReadWriteTimeout = 60000
            if (-not [string]::IsNullOrWhiteSpace($Token) -and $currentUri.Host -ieq 'huggingface.co') {
                $request.Headers['Authorization'] = 'Bearer ' + $Token
            }

            try {
                $response = $request.GetResponse()
            }
            catch [System.Net.WebException] {
                $response = $_.Exception.Response
                if ($null -eq $response) {
                    $message = 'La descarga desde Hugging Face fallo.'
                    if (-not [string]::IsNullOrWhiteSpace($Token)) { $message = $message.Replace($Token, '[REDACTED]') }
                    throw $message
                }
            }

            $status = [int]$response.StatusCode
            if ($status -ge 300 -and $status -lt 400) {
                $location = $response.Headers['Location']
                $response.Close()
                $response = $null
                if (-not $location) { throw 'Hugging Face devolvio una redireccion sin ubicacion.' }
                $currentUri = New-Object System.Uri($currentUri, $location)
                continue
            }
            if ($status -ne 200) {
                $response.Close()
                $response = $null
                $message = "La descarga desde Hugging Face fallo ($status)."
                $message += Get-ECKnowledgeAccessHint $status
                throw $message
            }
            break
        }

        if ($null -eq $response) { throw 'Demasiadas redirecciones durante la descarga de conocimiento.' }
        $contentLength = $response.ContentLength
        if ($contentLength -ge 0 -and $contentLength -gt $MaximumBytes) {
            $response.Close()
            $response = $null
            throw 'El archivo de conocimiento excede el limite de tamano configurado.'
        }

        $input = $response.GetResponseStream()
        $output = New-Object System.IO.FileStream($TemporaryPath, [System.IO.FileMode]::CreateNew, [System.IO.FileAccess]::Write, [System.IO.FileShare]::None)
        $buffer = New-Object byte[] 81920
        $total = [int64]0
        while ($true) {
            $read = $input.Read($buffer, 0, $buffer.Length)
            if ($read -le 0) { break }
            if (($total + $read) -gt $MaximumBytes) {
                throw 'El archivo de conocimiento excede el limite de tamano configurado.'
            }
            $output.Write($buffer, 0, $read)
            $total += $read
        }
        $output.Flush()
        $output.Dispose()
        $output = $null

        if ($ExpectedBytes -ge 0 -and $total -ne $ExpectedBytes) {
            throw 'El tamano del archivo descargado no coincide con los metadatos del dataset.'
        }
        $keepTemporary = $true
        return $total
    }
    finally {
        if ($null -ne $output) { try { $output.Dispose() } catch { } }
        if ($null -ne $input) { try { $input.Dispose() } catch { } }
        if ($null -ne $response) { try { $response.Close() } catch { } }
        if (-not $keepTemporary -and (Test-Path -LiteralPath $TemporaryPath -PathType Leaf)) {
            Remove-Item -LiteralPath $TemporaryPath -Force -ErrorAction SilentlyContinue
        }
        [System.Net.ServicePointManager]::SecurityProtocol = $oldProtocol
    }
}

function Invoke-ECKnowledgeDownload {
    [CmdletBinding()]
    param([object]$Config)

    $settings = Get-ECKnowledgeSettings $Config
    $paths = Get-ECKnowledgePaths $Config
    $token = Get-ECKnowledgeToken $settings.tokenEnv

    if ([string]::IsNullOrWhiteSpace($token)) {
        $tokenHint = (@(Get-ECKnowledgeTokenNames $settings.tokenEnv) -join ' o ')
        if (-not $tokenHint) { $tokenHint = $settings.tokenEnv }
        throw "Se requiere un token de Hugging Face para descargar '$($settings.dataset)'. Defina '$tokenHint' en el entorno y vuelva a intentarlo."
    }
    if ($settings.revision -notmatch '^[0-9a-f]{40}$') {
        throw 'Las descargas de conocimiento requieren una revision inmutable de 40 caracteres del dataset.'
    }

    $datasetInfo = Get-ECKnowledgeDatasetInfo -Dataset $settings.dataset -Revision $settings.revision -Token $token -MaximumBytes $settings.maxApiBytes
    Assert-ECKnowledgeRemoteMetadata -DatasetInfo $datasetInfo -Settings $settings
    $entries = @(Get-ECKnowledgeTreeEntries -Dataset $settings.dataset -Revision $settings.revision -Token $token -MaximumBytes $settings.maxApiBytes)
    $selected = New-Object System.Collections.ArrayList
    $plannedBytes = [int64]0
    $seenOids = @{}
    foreach ($entry in $entries) {
        if ($selected.Count -ge $settings.maxFiles) { break }
        $remotePath = [string](Get-ECKnowledgeProperty $entry @('path'))
        $extension = [System.IO.Path]::GetExtension($remotePath).ToLowerInvariant()
        $isMetadataFile = ($remotePath -ieq 'LICENSE' -or $remotePath -ieq 'README.md')
        if (-not $isMetadataFile -and $extension -ne '.json' -and $extension -ne '.jsonl') { continue }
        if (-not (Test-ECKnowledgeSafePath $remotePath $paths.cacheDir)) { continue }
        if (-not (Test-ECKnowledgeIncluded $remotePath $settings.include $settings.exclude)) { continue }

        $size = Get-ECKnowledgeEntrySize $entry
        if ($null -ne $size) {
            if ($size -gt $settings.maxFileBytes) { continue }
            if (($plannedBytes + $size) -gt $settings.maxTotalBytes) { continue }
        }
        $oid = [string](Get-ECKnowledgeProperty $entry @('oid', 'blob_id'))
        if ($oid) {
            $oidKey = $oid.ToLowerInvariant()
            if ($seenOids.ContainsKey($oidKey)) { continue }
            $seenOids[$oidKey] = $true
        }
        [void]$selected.Add([pscustomobject]@{ Entry = $entry; Path = $remotePath; Size = $size })
        if ($null -ne $size) { $plannedBytes += $size }
    }

    if (-not (Test-Path -LiteralPath $paths.cacheDir -PathType Container)) {
        New-Item -ItemType Directory -Path $paths.cacheDir -Force | Out-Null
    }

    $downloaded = 0
    $skipped = 0
    $downloadedBytes = [int64]0
    foreach ($item in $selected) {
        $destination = Join-Path $paths.cacheDir ($item.Path.Replace('/', [System.IO.Path]::DirectorySeparatorChar))
        try {
            $destination = [System.IO.Path]::GetFullPath($destination)
        }
        catch { continue }
        if (-not (Test-ECKnowledgeSafePath $item.Path $paths.cacheDir)) { continue }

        if ($null -ne $item.Size -and (Test-Path -LiteralPath $destination -PathType Leaf)) {
            try {
                $existingSize = [int64](New-Object System.IO.FileInfo($destination)).Length
                if ($existingSize -eq $item.Size) {
                    $skipped++
                    continue
                }
            }
            catch { }
        }

        $destinationDirectory = Split-Path -Parent $destination
        if (-not (Test-Path -LiteralPath $destinationDirectory -PathType Container)) {
            New-Item -ItemType Directory -Path $destinationDirectory -Force | Out-Null
        }
        $temporaryPath = Join-Path $destinationDirectory ('.ec-knowledge-download-' + [guid]::NewGuid().ToString('N') + '.tmp')
        $remainingTotal = $settings.maxTotalBytes - $downloadedBytes
        $maximumBytes = [Math]::Min([int64]$settings.maxFileBytes, [int64]$remainingTotal)
        if ($maximumBytes -le 0) { break }

        $encodedSegments = @($item.Path.Split('/') | ForEach-Object { [uri]::EscapeDataString($_) })
        $encodedPath = $encodedSegments -join '/'
        $datasetParts = $settings.dataset.Split('/')
        $encodedDataset = [uri]::EscapeDataString($datasetParts[0]) + '/' + [uri]::EscapeDataString($datasetParts[1])
        $encodedRevision = [uri]::EscapeDataString($settings.revision)
        $downloadUri = 'https://huggingface.co/datasets/' + $encodedDataset + '/resolve/' + $encodedRevision + '/' + $encodedPath + '?download=true'

        $expectedBytes = [int64](-1)
        if ($null -ne $item.Size) { $expectedBytes = [int64]$item.Size }
        $bytes = Invoke-ECKnowledgeFileDownload -Uri $downloadUri -TemporaryPath $temporaryPath -Token $token -MaximumBytes $maximumBytes -ExpectedBytes $expectedBytes
        try {
            Move-ECKnowledgeFileAtomic $temporaryPath $destination
        }
        catch {
            if (Test-Path -LiteralPath $temporaryPath -PathType Leaf) {
                Remove-Item -LiteralPath $temporaryPath -Force -ErrorAction SilentlyContinue
            }
            throw
        }
        $downloaded++
        $downloadedBytes += $bytes
    }

    $indexStatus = New-ECKnowledgeIndex -Config $Config
    return [pscustomobject]@{
        Dataset    = $settings.dataset
        Downloaded = $downloaded
        Skipped    = $skipped
        Bytes      = $downloadedBytes
        Index      = $indexStatus
    }
}

Export-ModuleMember -Function @(
    'Get-ECKnowledgePaths', 'Get-ECKnowledgeStatus', 'Test-ECKnowledgeQuery',
    'ConvertTo-ECKnowledgeDocuments', 'Split-ECKnowledgeText', 'New-ECKnowledgeIndex',
    'Search-ECKnowledge', 'Get-ECKnowledgeContext', 'Invoke-ECKnowledgeDownload'
)
