# EC.Web.psm1 - Herramientas web controladas para consultas y busquedas.
# Codigo ASCII para compatibilidad con Windows PowerShell 5.1.

$script:NetworkCache = $null

function Get-ECWebSettings {
    param([object]$Config = (Get-ECConfig))

    $web = $Config.web
    if (-not $web) {
        $web = [pscustomobject]@{
            enabled             = $false
            confirmRequests     = $true
            searchProvider      = 'duckduckgo'
            requestTimeoutSec   = 20
            maxResponseBytes    = 262144
            maxModelChars       = 50000
            maxResults          = 8
            allowHttp           = $false
            allowPrivateNetworks = $false
            allowedPorts        = @(443)
            userAgent           = 'EC-CLI/0.2 local-security-console'
            statusUrl           = 'https://www.cloudflare.com/cdn-cgi/trace'
            statusTimeoutSec    = 5
            braveApiKeyEnv      = 'BRAVE_SEARCH_API_KEY'
            searxngEndpoint     = ''
        }
    }
    return $web
}

function Test-ECWebEnabled {
    param([object]$Config = (Get-ECConfig))

    $override = Get-ECRuntime 'WebEnabled'
    if ($null -ne $override) { return [bool]$override }
    return [bool](Get-ECWebSettings -Config $Config).enabled
}

function Set-ECWebEnabled {
    param(
        [bool]$Enabled,
        [object]$Config = (Get-ECConfig)
    )

    Set-ECRuntime @{ WebEnabled = $Enabled }
    Write-ECAudit -Action 'web.state.change' -Target ([string]$Enabled) -Decision 'allow' -Details 'Herramientas web de sesion actualizadas.'
    return $Enabled
}

function Test-ECPrivateAddress {
    param([string]$Address)

    $ip = $null
    if (-not [System.Net.IPAddress]::TryParse($Address, [ref]$ip)) { return $true }

    if ($ip.AddressFamily -eq [System.Net.Sockets.AddressFamily]::InterNetwork) {
        $bytes = $ip.GetAddressBytes()
        $a = [int]$bytes[0]
        $b = [int]$bytes[1]
        $c = [int]$bytes[2]

        if ($a -eq 0 -or $a -eq 10 -or $a -eq 127) { return $true }
        if ($a -eq 100 -and $b -ge 64 -and $b -le 127) { return $true }
        if ($a -eq 169 -and $b -eq 254) { return $true }
        if ($a -eq 172 -and $b -ge 16 -and $b -le 31) { return $true }
        if ($a -eq 192 -and $b -eq 168) { return $true }
        if ($a -eq 168 -and $b -eq 63 -and $c -eq 129 -and [int]$bytes[3] -eq 16) { return $true }
        if ($a -eq 192 -and $b -eq 0 -and $c -eq 0) { return $true }
        if ($a -eq 192 -and $b -eq 0 -and $c -eq 2) { return $true }
        if ($a -eq 192 -and $b -eq 88 -and $c -eq 99) { return $true }
        if ($a -eq 198 -and ($b -eq 18 -or $b -eq 19)) { return $true }
        if ($a -eq 198 -and $b -eq 51 -and $c -eq 100) { return $true }
        if ($a -eq 203 -and $b -eq 0 -and $c -eq 113) { return $true }
        if ($a -ge 224) { return $true }
        return $false
    }

    if ($ip.AddressFamily -eq [System.Net.Sockets.AddressFamily]::InterNetworkV6) {
        if ([System.Net.IPAddress]::IsLoopback($ip)) { return $true }
        if ($ip.IsIPv6LinkLocal -or $ip.IsIPv6SiteLocal -or $ip.IsIPv6Multicast) { return $true }
        $bytes = $ip.GetAddressBytes()
        if ($bytes[0] -eq 0xfc -or $bytes[0] -eq 0xfd) { return $true }
        if ($bytes[0] -eq 0xfe -and (($bytes[1] -band 0xc0) -eq 0x80)) { return $true }
        # Solo se admiten unicast global 2000::/3, con reservas especiales bloqueadas.
        if ($bytes[0] -lt 0x20 -or $bytes[0] -gt 0x3f) { return $true }
        if ($bytes[0] -eq 0x20 -and $bytes[1] -eq 0x01 -and $bytes[2] -le 0x01) { return $true }
        if ($bytes[0] -eq 0x20 -and $bytes[1] -eq 0x01 -and $bytes[2] -eq 0x0d -and $bytes[3] -eq 0xb8) { return $true }
        if ($bytes[0] -eq 0x20 -and $bytes[1] -eq 0x02) { return $true }
        if ($bytes[0] -eq 0x3f -and (($bytes[1] -band 0xf0) -eq 0xf0)) { return $true }
        $isMapped = ($bytes.Length -eq 16)
        if ($isMapped) {
            for ($index = 0; $index -lt 10; $index++) {
                if ($bytes[$index] -ne 0) { $isMapped = $false; break }
            }
            if ($isMapped -and ($bytes[10] -ne 255 -or $bytes[11] -ne 255)) { $isMapped = $false }
        }
        if ($isMapped) {
            $mapped = ([int]$bytes[12]) + '.' + ([int]$bytes[13]) + '.' + ([int]$bytes[14]) + '.' + ([int]$bytes[15])
            return (Test-ECPrivateAddress -Address $mapped)
        }
        return $false
    }

    return $true
}

function Resolve-ECWebAddresses {
    param([string]$HostName)

    $parsed = $null
    if ([System.Net.IPAddress]::TryParse($HostName, [ref]$parsed)) {
        return @([string]$parsed)
    }

    try {
        $records = @(Resolve-DnsName -Name $HostName -ErrorAction Stop | Where-Object { $_.IPAddress })
        return @($records | ForEach-Object { [string]$_.IPAddress } | Select-Object -Unique)
    }
    catch {
        throw "No se pudo resolver el host '$HostName': $($_.Exception.Message)"
    }
}

function Test-ECWebUrl {
    param(
        [string]$Url,
        [object]$Config = (Get-ECConfig),
        [bool]$ResolveDns = $true
    )

    $settings = Get-ECWebSettings -Config $Config
    if ($Url.Length -gt 4096) { throw 'La URL supera 4096 caracteres.' }
    if ($Url -match '[\x00-\x20\\]') { throw 'La URL contiene caracteres no permitidos.' }
    $uri = $null
    if (-not [System.Uri]::TryCreate($Url, [System.UriKind]::Absolute, [ref]$uri)) {
        throw "URL invalida: $Url"
    }
    $uriBuilder = New-Object System.UriBuilder($uri)
    $uriBuilder.Fragment = ''
    $uri = $uriBuilder.Uri

    $scheme = $uri.Scheme.ToLowerInvariant()
    if ($scheme -eq 'http' -and -not [bool]$settings.allowHttp) {
        throw 'Solo se permite HTTPS.'
    }
    if ($scheme -ne 'http' -and $scheme -ne 'https') {
        throw "Esquema no permitido: $scheme"
    }
    if ($uri.UserInfo) { throw 'Las URLs con credenciales no se permiten.' }

    $port = $uri.Port
    $allowedPorts = @($settings.allowedPorts | ForEach-Object { [int]$_ })
    if ($allowedPorts.Count -gt 0 -and $allowedPorts -notcontains $port) {
        throw "Puerto no permitido: $port"
    }

    $hostName = $uri.IdnHost.ToLowerInvariant()
    if (-not $hostName -or $hostName -eq 'localhost' -or $hostName.EndsWith('.localhost') -or
        $hostName.EndsWith('.local') -or $hostName.EndsWith('.localdomain') -or
        $hostName.EndsWith('.internal') -or $hostName.EndsWith('.lan') -or
        $hostName.EndsWith('.home.arpa')) {
        throw 'Host local no permitido.'
    }

    $addresses = @()
    $parsedAddress = $null
    if ([System.Net.IPAddress]::TryParse($hostName, [ref]$parsedAddress)) {
        $addresses = @([string]$parsedAddress)
    }
    elseif ($ResolveDns) {
        $addresses = @(Resolve-ECWebAddresses -HostName $hostName)
        if ($addresses.Count -eq 0) { throw "El host '$hostName' no resolvio direcciones IP." }
    }

    if (-not [bool]$settings.allowPrivateNetworks) {
        foreach ($address in $addresses) {
            if (Test-ECPrivateAddress -Address $address) {
                throw "Destino privado o reservado bloqueado: $address ($hostName)"
            }
        }
    }

    return [pscustomobject]@{
        Allowed   = $true
        Uri       = $uri
        Host      = $hostName
        Addresses = @($addresses)
        Reason    = 'OK'
    }
}

function ConvertTo-ECWebText {
    param([string]$Html)

    if ([string]::IsNullOrWhiteSpace($Html)) { return '' }
    $text = [regex]::Replace($Html, '(?is)<script\b[^>]*>.*?</script>', ' ')
    $text = [regex]::Replace($text, '(?is)<style\b[^>]*>.*?</style>', ' ')
    $text = [regex]::Replace($text, '(?is)<noscript\b[^>]*>.*?</noscript>', ' ')
    $text = [regex]::Replace($text, '(?i)<br\s*/?>', "`n")
    $text = [regex]::Replace($text, '(?i)</p\s*>', "`n")
    $text = [regex]::Replace($text, '(?s)<[^>]+>', ' ')
    $text = [System.Net.WebUtility]::HtmlDecode($text)
    $text = [regex]::Replace($text, '[ \t]+', ' ')
    $text = [regex]::Replace($text, '(\r?\n\s*){2,}', "`n")
    return $text.Trim()
}

function Read-ECHttpHeaders {
    param(
        [System.IO.Stream]$Stream,
        [int]$MaxBytes = 32768
    )

    $memory = New-Object System.IO.MemoryStream
    $state = 0
    $count = 0
    while ($true) {
        $value = $Stream.ReadByte()
        if ($value -lt 0) { break }
        $memory.WriteByte([byte]$value)
        $count++
        if ($count -gt $MaxBytes) { throw 'Los headers HTTP superan el limite permitido.' }

        if ($value -eq 13) {
            if ($state -eq 0) { $state = 1 }
            elseif ($state -eq 2) { $state = 3 }
            else { $state = 0 }
        }
        elseif ($value -eq 10) {
            if ($state -eq 1) { $state = 2 }
            elseif ($state -eq 3) { break }
            else { $state = 0 }
        }
        else {
            $state = 0
        }
    }
    if ($state -ne 3) { throw 'La respuesta HTTP termino antes de completar los headers.' }

    $raw = [System.Text.Encoding]::ASCII.GetString($memory.ToArray())
    $memory.Dispose()
    $lines = @($raw -split "`r`n")
    if ($lines.Count -eq 0) { throw 'Respuesta HTTP sin status line.' }
    $statusMatch = [regex]::Match($lines[0], '^HTTP/\d(?:\.\d)?\s+(\d{3})')
    if (-not $statusMatch.Success) { throw "Status HTTP invalido: $($lines[0])" }

    $headers = @{}
    for ($index = 1; $index -lt $lines.Count; $index++) {
        $line = $lines[$index]
        if (-not $line) { break }
        $separator = $line.IndexOf(':')
        if ($separator -le 0) { continue }
        $name = $line.Substring(0, $separator).Trim().ToLowerInvariant()
        $value = $line.Substring($separator + 1).Trim()
        if ($headers.ContainsKey($name)) { $headers[$name] = [string]$headers[$name] + ', ' + $value }
        else { $headers[$name] = $value }
    }
    return [pscustomobject]@{
        StatusCode = [int]$statusMatch.Groups[1].Value
        Headers    = $headers
    }
}

function Read-ECHttpLine {
    param(
        [System.IO.Stream]$Stream,
        [int]$MaxBytes = 8192
    )

    $builder = New-Object System.Text.StringBuilder
    $count = 0
    while ($true) {
        $value = $Stream.ReadByte()
        if ($value -lt 0) { throw 'La respuesta HTTP termino de forma inesperada.' }
        $count++
        if ($count -gt $MaxBytes) { throw 'Una linea HTTP supera el limite permitido.' }
        if ($value -eq 10) { break }
        if ($value -ne 13) { [void]$builder.Append([char]$value) }
    }
    return $builder.ToString()
}

function Read-ECHttpExact {
    param(
        [System.IO.Stream]$Stream,
        [int]$Count
    )

    $buffer = New-Object byte[] $Count
    $offset = 0
    while ($offset -lt $Count) {
        $read = $Stream.Read($buffer, $offset, $Count - $offset)
        if ($read -le 0) { throw 'La respuesta HTTP termino antes de completar el body.' }
        $offset += $read
    }
    return $buffer
}

function Read-ECHttpBody {
    param(
        [System.IO.Stream]$Stream,
        [hashtable]$Headers,
        [int]$MaxBytes
    )

    $memory = New-Object System.IO.MemoryStream
    $truncated = $false
    $transferEncoding = ''
    if ($Headers.ContainsKey('transfer-encoding')) { $transferEncoding = [string]$Headers['transfer-encoding'] }

    if ($transferEncoding -match '(?i)chunked') {
        while ($true) {
            $line = Read-ECHttpLine -Stream $Stream
            $sizeText = ($line -split ';')[0].Trim()
            if (-not $sizeText) { throw 'Chunk HTTP sin tamanho.' }
            try { $size = [Convert]::ToInt64($sizeText, 16) }
            catch { throw "Tamano de chunk HTTP invalido: $sizeText" }
            if ($size -eq 0) {
                while ($true) {
                    $trailer = Read-ECHttpLine -Stream $Stream
                    if (-not $trailer) { break }
                }
                break
            }
            $remaining = $MaxBytes - $memory.Length
            if ($remaining -le 0) { $truncated = $true; break }
            if ($size -gt $remaining) {
                $part = Read-ECHttpExact -Stream $Stream -Count ([int]$remaining)
                $memory.Write($part, 0, $part.Length)
                $truncated = $true
                break
            }
            $part = Read-ECHttpExact -Stream $Stream -Count ([int]$size)
            $memory.Write($part, 0, $part.Length)
            [void](Read-ECHttpExact -Stream $Stream -Count 2)
        }
    }
    elseif ($Headers.ContainsKey('content-length')) {
        try { $length = [int64]$Headers['content-length'] }
        catch { throw 'Content-Length HTTP invalido.' }
        if ($length -gt $MaxBytes) { throw "La respuesta HTTP supera el limite de $MaxBytes bytes." }
        if ($length -gt 0) {
            $part = Read-ECHttpExact -Stream $Stream -Count ([int]$length)
            $memory.Write($part, 0, $part.Length)
        }
    }
    else {
        $buffer = New-Object byte[] 8192
        while ($true) {
            $remaining = $MaxBytes - $memory.Length
            if ($remaining -le 0) { $truncated = $true; break }
            $read = $Stream.Read($buffer, 0, [Math]::Min($buffer.Length, $remaining))
            if ($read -le 0) { break }
            $memory.Write($buffer, 0, $read)
        }
    }
    $bytes = $memory.ToArray()
    $memory.Dispose()
    return [pscustomobject]@{ Bytes = $bytes; Truncated = $truncated }
}

function Expand-ECWebBody {
    param(
        [byte[]]$Bytes,
        [string]$ContentEncoding,
        [int]$MaxBytes
    )

    $encoding = $ContentEncoding.Trim().ToLowerInvariant()
    if (-not $encoding -or $encoding -eq 'identity') {
        return [pscustomobject]@{ Bytes = $Bytes; Truncated = $false }
    }

    $input = New-Object System.IO.MemoryStream(,$Bytes)
    $output = New-Object System.IO.MemoryStream
    $decoder = $null
    if ($encoding -eq 'gzip' -or $encoding -eq 'x-gzip') {
        $decoder = New-Object System.IO.Compression.GZipStream($input, [System.IO.Compression.CompressionMode]::Decompress)
    }
    elseif ($encoding -eq 'deflate') {
        $decoder = New-Object System.IO.Compression.DeflateStream($input, [System.IO.Compression.CompressionMode]::Decompress)
    }
    else {
        $input.Dispose()
        throw "Codificacion de contenido no permitida: $encoding"
    }

    $truncated = $false
    try {
        $buffer = New-Object byte[] 8192
        while ($true) {
            $remaining = $MaxBytes - $output.Length
            if ($remaining -le 0) { $truncated = $true; break }
            $read = $decoder.Read($buffer, 0, [Math]::Min($buffer.Length, $remaining))
            if ($read -le 0) { break }
            $output.Write($buffer, 0, $read)
        }
        $resultBytes = $output.ToArray()
    }
    finally {
        $decoder.Dispose()
        $input.Dispose()
        $output.Dispose()
    }
    return [pscustomobject]@{ Bytes = $resultBytes; Truncated = $truncated }
}

function Invoke-ECPinnedHttp {
    param(
        [object]$Check,
        [hashtable]$Headers,
        [int]$TimeoutSec,
        [int]$MaxBytes,
        [string]$UserAgent = 'EC-CLI/0.2 local-security-console'
    )

    $lastError = $null
    foreach ($addressText in @($Check.Addresses)) {
        $tcp = $null
        $ssl = $null
        $buffered = $null
        try {
            $address = [System.Net.IPAddress]::Parse([string]$addressText)
            $tcp = New-Object System.Net.Sockets.TcpClient
            $connectTask = $tcp.ConnectAsync($address, [int]$Check.Uri.Port)
            if (-not $connectTask.Wait($TimeoutSec * 1000)) { throw "Timeout conectando a $addressText." }
            if ($connectTask.IsFaulted) { throw $connectTask.Exception.GetBaseException().Message }

            $scheme = $Check.Uri.Scheme.ToLowerInvariant()
            $transport = $tcp.GetStream()
            if ($scheme -eq 'https') {
                $ssl = New-Object System.Net.Security.SslStream($transport, $false)
                $ssl.ReadTimeout = $TimeoutSec * 1000
                $ssl.WriteTimeout = $TimeoutSec * 1000
                $certificates = New-Object System.Security.Cryptography.X509Certificates.X509CertificateCollection
                $protocols = [System.Security.Authentication.SslProtocols]::Tls12
                $ssl.AuthenticateAsClient([string]$Check.Host, $certificates, $protocols, $true)
                $transport = $ssl
            }
            $buffered = New-Object System.IO.BufferedStream($transport, 8192)

            $target = $Check.Uri.PathAndQuery
            if (-not $target) { $target = '/' }
            $hostHeader = [string]$Check.Host
            $defaultPort = if ($scheme -eq 'https') { 443 } else { 80 }
            if ([int]$Check.Uri.Port -ne $defaultPort) { $hostHeader += ':' + [string]$Check.Uri.Port }
            $requestLines = New-Object System.Collections.Generic.List[string]
            $requestLines.Add('GET ' + $target + ' HTTP/1.1')
            $requestLines.Add('Host: ' + $hostHeader)
            $requestLines.Add('User-Agent: ' + $UserAgent)
            $requestLines.Add('Accept-Encoding: gzip, deflate')
            $requestLines.Add('Connection: close')
            foreach ($key in $Headers.Keys) {
                $name = [string]$key
                $value = [string]$Headers[$key]
                if ($name -ieq 'Accept') { $requestLines.Add('Accept: ' + $value); continue }
                if ($name -ieq 'User-Agent') { $requestLines.Add('User-Agent: ' + $value); continue }
                if ($name -match '[^A-Za-z0-9-]' -or $value -match '[\r\n]') { throw "Header HTTP invalido: $name" }
                $requestLines.Add($name + ': ' + $value)
            }
            $requestText = ($requestLines -join "`r`n") + "`r`n`r`n"
            $requestBytes = [System.Text.Encoding]::UTF8.GetBytes($requestText)
            $buffered.Write($requestBytes, 0, $requestBytes.Length)
            $buffered.Flush()

            $responseHeaders = Read-ECHttpHeaders -Stream $buffered
            if ($responseHeaders.StatusCode -ge 300 -and $responseHeaders.StatusCode -lt 400) {
                $location = ''
                if ($responseHeaders.Headers.ContainsKey('location')) { $location = [string]$responseHeaders.Headers['location'] }
                return [pscustomobject]@{
                    StatusCode = $responseHeaders.StatusCode
                    Headers = $responseHeaders.Headers
                    Location = $location
                    ConnectedAddress = [string]$addressText
                }
            }

            $contentType = ''
            if ($responseHeaders.Headers.ContainsKey('content-type')) { $contentType = [string]$responseHeaders.Headers['content-type'] }
            $mediaType = $contentType.Split(';')[0].Trim().ToLowerInvariant()
            if (-not $mediaType) {
                if ($responseHeaders.StatusCode -eq 204 -or $responseHeaders.StatusCode -eq 304) {
                    return [pscustomobject]@{
                        StatusCode = $responseHeaders.StatusCode
                        Headers = $responseHeaders.Headers
                        ContentType = ''
                        Bytes = 0
                        Truncated = $false
                        Text = ''
                        ConnectedAddress = [string]$addressText
                    }
                }
                throw 'La respuesta HTTP no incluye Content-Type.'
            }
            $allowed = $mediaType.StartsWith('text/') -or
                       $mediaType -eq 'application/json' -or
                       $mediaType -eq 'application/xml' -or
                       $mediaType -eq 'application/xhtml+xml' -or
                       $mediaType.EndsWith('+json') -or
                       $mediaType.EndsWith('+xml')
            if (-not $allowed) { throw "Tipo de contenido no permitido: $mediaType" }

            $body = Read-ECHttpBody -Stream $buffered -Headers $responseHeaders.Headers -MaxBytes $MaxBytes
            $contentEncoding = ''
            if ($responseHeaders.Headers.ContainsKey('content-encoding')) { $contentEncoding = [string]$responseHeaders.Headers['content-encoding'] }
            $expanded = Expand-ECWebBody -Bytes $body.Bytes -ContentEncoding $contentEncoding -MaxBytes $MaxBytes
            $truncated = $body.Truncated -or $expanded.Truncated

            $encoding = [System.Text.Encoding]::UTF8
            $charset = [regex]::Match($contentType, '(?i)charset\s*=\s*["'']?([^;"'']+)')
            if ($charset.Success) {
                try { $encoding = [System.Text.Encoding]::GetEncoding($charset.Groups[1].Value.Trim()) } catch { }
            }
            $text = $encoding.GetString($expanded.Bytes)
            return [pscustomobject]@{
                StatusCode = $responseHeaders.StatusCode
                Headers = $responseHeaders.Headers
                ContentType = $contentType
                Bytes = $expanded.Bytes.Length
                Truncated = $truncated
                Text = $text
                ConnectedAddress = [string]$addressText
            }
        }
        catch {
            $lastError = $_.Exception.Message
        }
        finally {
            if ($buffered) { try { $buffered.Dispose() } catch { } }
            if ($ssl) { try { $ssl.Dispose() } catch { } }
            if ($tcp) { try { $tcp.Close() } catch { } }
        }
    }
    throw ('No se pudo conectar al host: ' + $lastError)
}

function Invoke-ECWebRequest {
    param(
        [string]$Url,
        [string]$Method = 'GET',
        [hashtable]$Headers = @{},
        [int]$TimeoutSec = 0,
        [int]$MaxBytes = 0,
        [object]$Config = (Get-ECConfig)
    )

    if ($Method -ine 'GET') { throw 'El cliente web solo permite GET.' }
    $settings = Get-ECWebSettings -Config $Config
    if (-not $TimeoutSec) { $TimeoutSec = [int]$settings.requestTimeoutSec }
    if (-not $MaxBytes) { $MaxBytes = [int]$settings.maxResponseBytes }
    $currentUrl = $Url
    $currentHeaders = @{}
    foreach ($key in $Headers.Keys) { $currentHeaders[[string]$key] = $Headers[$key] }
    $redirects = 0

    while ($true) {
        $check = Test-ECWebUrl -Url $currentUrl -Config $Config
        $response = Invoke-ECPinnedHttp -Check $check -Headers $currentHeaders -TimeoutSec $TimeoutSec `
            -MaxBytes $MaxBytes -UserAgent ([string]$settings.userAgent)
        if ($response.StatusCode -ge 300 -and $response.StatusCode -lt 400) {
            if (-not $response.Location) { throw 'La respuesta de redireccion no incluye Location.' }
            $redirects++
            if ($redirects -gt 4) { throw 'Demasiadas redirecciones.' }
            $nextUri = [System.Uri]::new($check.Uri, $response.Location)
            $nextUrl = $nextUri.AbsoluteUri
            if ($nextUri.Host -ine $check.Host) {
                foreach ($sensitive in @('Authorization', 'Proxy-Authorization', 'Cookie', 'X-Subscription-Token')) {
                    if ($currentHeaders.ContainsKey($sensitive)) { $currentHeaders.Remove($sensitive) }
                }
            }
            $currentUrl = $nextUrl
            continue
        }
        if ($response.StatusCode -lt 200 -or $response.StatusCode -ge 300) {
            throw "Error HTTP $($response.StatusCode) al consultar $currentUrl"
        }
        return [pscustomobject]@{
            Url = $currentUrl
            StatusCode = $response.StatusCode
            ContentType = $response.ContentType
            Bytes = $response.Bytes
            Truncated = $response.Truncated
            Text = $response.Text
            ConnectedAddress = $response.ConnectedAddress
        }
    }
}

function ConvertTo-ECAbsoluteResultUrl {
    param([string]$Href)

    if (-not $Href) { return '' }
    $href = [System.Net.WebUtility]::HtmlDecode($Href.Trim())
    if ($href.StartsWith('//')) { $href = 'https:' + $href }
    $uddg = [regex]::Match($href, '(?i)[?&]uddg=([^&]+)')
    if ($uddg.Success) {
        try { $href = [System.Uri]::UnescapeDataString($uddg.Groups[1].Value) } catch { }
    }
    return $href
}

function Invoke-ECDuckDuckGoSearch {
    param(
        [string]$Query,
        [int]$Limit,
        [object]$Config
    )

    $settings = Get-ECWebSettings -Config $Config
    $encoded = [System.Uri]::EscapeDataString($Query)
    $searchUrl = 'https://html.duckduckgo.com/html/?q=' + $encoded
    $response = Invoke-ECWebRequest -Url $searchUrl -Headers @{ Accept = 'text/html' } -Config $Config
    $html = [string]$response.Text

    $results = @()
    $pattern = '(?is)<a\b(?=[^>]*\bclass\s*=\s*["''][^"'']*result__a[^"'']*["''])[^>]*\bhref\s*=\s*["'']([^"'']+)["''][^>]*>(.*?)</a>'
    $titleMatches = @([regex]::Matches($html, $pattern))
    for ($index = 0; $index -lt $titleMatches.Count; $index++) {
        $match = $titleMatches[$index]
        $url = ConvertTo-ECAbsoluteResultUrl -Href $match.Groups[1].Value
        if (-not $url -or $url -notmatch '^https?://') { continue }
        $title = ConvertTo-ECWebText -Html $match.Groups[2].Value
        if (-not $title) { continue }
        $blockEnd = if ($index + 1 -lt $titleMatches.Count) { $titleMatches[$index + 1].Index } else { $html.Length }
        $block = $html.Substring($match.Index, $blockEnd - $match.Index)
        $snippet = ''
        $snippetMatch = [regex]::Match($block, '(?is)<a[^>]+class\s*=\s*["''][^"'']*result__snippet[^"'']*["''][^>]*>(.*?)</a>')
        if ($snippetMatch.Success) { $snippet = ConvertTo-ECWebText -Html $snippetMatch.Groups[1].Value }
        $results += [pscustomobject]@{
            title   = $title
            url     = $url
            snippet = $snippet
            provider = 'duckduckgo'
        }
        if ($results.Count -ge $Limit) { break }
    }

    if ($results.Count -eq 0) {
        throw 'DuckDuckGo no devolvio resultados utilizables. Prova /network test o cambia el proveedor de busqueda.'
    }
    return @($results)
}

function Invoke-ECBraveSearch {
    param(
        [string]$Query,
        [int]$Limit,
        [object]$Config
    )

    $settings = Get-ECWebSettings -Config $Config
    $keyName = [string]$settings.braveApiKeyEnv
    $apiKey = [Environment]::GetEnvironmentVariable($keyName)
    if ([string]::IsNullOrWhiteSpace($apiKey)) {
        throw "Falta la variable de entorno $keyName para el proveedor Brave."
    }
    $encoded = [System.Uri]::EscapeDataString($Query)
    $url = 'https://api.search.brave.com/res/v1/web/search?q=' + $encoded + '&count=' + $Limit
    $response = Invoke-ECWebRequest -Url $url -Headers @{ Accept = 'application/json'; 'X-Subscription-Token' = $apiKey } -Config $Config
    $payload = [string]$response.Text | ConvertFrom-Json
    $results = @()
    foreach ($item in @($payload.web.results)) {
        $results += [pscustomobject]@{
            title   = [string]$item.title
            url     = [string]$item.url
            snippet = [string]$item.description
            provider = 'brave'
        }
        if ($results.Count -ge $Limit) { break }
    }
    return @($results)
}

function Invoke-ECSearxngSearch {
    param(
        [string]$Query,
        [int]$Limit,
        [object]$Config
    )

    $settings = Get-ECWebSettings -Config $Config
    $endpoint = [string]$settings.searxngEndpoint
    if (-not $endpoint) { throw 'No se configuro el endpoint de SearXNG.' }
    $separator = if ($endpoint.Contains('?')) { '&' } else { '?' }
    $url = $endpoint + $separator + 'q=' + [System.Uri]::EscapeDataString($Query) + '&format=json'
    $response = Invoke-ECWebRequest -Url $url -Headers @{ Accept = 'application/json' } -Config $Config
    $payload = [string]$response.Text | ConvertFrom-Json
    $results = @()
    foreach ($item in @($payload.results)) {
        $results += [pscustomobject]@{
            title   = [string]$item.title
            url     = [string]$item.url
            snippet = [string]$item.content
            provider = 'searxng'
        }
        if ($results.Count -ge $Limit) { break }
    }
    return @($results)
}

function Invoke-ECWebSearch {
    param(
        [string]$Query,
        [int]$Limit = 0,
        [object]$Config = (Get-ECConfig)
    )

    $settings = Get-ECWebSettings -Config $Config
    if (-not $Limit) { $Limit = [int]$settings.maxResults }
    $query = $Query.Trim()
    if (-not $query) { throw 'La consulta de busqueda esta vacia.' }
    if ($query.Length -gt 300) { throw 'La consulta de busqueda supera 300 caracteres.' }

    switch ([string]$settings.searchProvider.ToLowerInvariant()) {
        'duckduckgo' { return @(Invoke-ECDuckDuckGoSearch -Query $query -Limit $Limit -Config $Config) }
        'brave'      { return @(Invoke-ECBraveSearch -Query $query -Limit $Limit -Config $Config) }
        'searxng'    { return @(Invoke-ECSearxngSearch -Query $query -Limit $Limit -Config $Config) }
        default      { throw "Proveedor de busqueda desconocido: $($settings.searchProvider)" }
    }
}

function Invoke-ECWebFetch {
    param(
        [string]$Url,
        [object]$Config = (Get-ECConfig)
    )

    $response = Invoke-ECWebRequest -Url $Url -Config $Config
    $text = [string]$response.Text
    $contentType = [string]$response.ContentType
    if ($contentType -match '(?i)text/html|application/xhtml') {
        $text = ConvertTo-ECWebText -Html $text
    }
    return [pscustomobject]@{
        url         = $response.Url
        statusCode  = $response.StatusCode
        contentType = $response.ContentType
        bytes       = $response.Bytes
        truncated   = $response.Truncated
        text        = $text
    }
}

function Get-ECWebAuditTarget {
    param(
        [string]$Name,
        [hashtable]$Arguments
    )

    if ($Name -eq 'web_search') {
        $query = [string]$Arguments.query
        $sha = [System.Security.Cryptography.SHA256]::Create()
        try {
            $bytes = $sha.ComputeHash([System.Text.Encoding]::UTF8.GetBytes($query))
            $hash = ([System.BitConverter]::ToString($bytes)).Replace('-', '').ToLowerInvariant()
        }
        finally { $sha.Dispose() }
        return ('query_sha256=' + $hash + ';length=' + $query.Length)
    }
    if ($Name -eq 'web_fetch') {
        $uri = $null
        if ([System.Uri]::TryCreate([string]$Arguments.url, [System.UriKind]::Absolute, [ref]$uri)) {
            return ($uri.GetLeftPart([System.UriPartial]::Path) + '?[REDACTED]')
        }
        return '[invalid-url-redacted]'
    }
    if ($Name -eq 'browser') {
        $browserUrl = [string]$Arguments.url
        $uri = $null
        if ([System.Uri]::TryCreate($browserUrl, [System.UriKind]::Absolute, [ref]$uri)) {
            $browserPart = $uri.GetLeftPart([System.UriPartial]::Path)
            if ($uri.Query) { $browserPart += '?[REDACTED]' }
            return $browserPart
        }
        return '[invalid-url-redacted]'
    }
    return ''
}

function Get-ECWebAuditDetails {
    param(
        [string]$Name,
        [hashtable]$Arguments,
        [string]$Message
    )

    $details = [string]$Message
    if ($Name -eq 'web_search') {
        $query = [string]$Arguments.query
        if ($query) {
            $details = $details.Replace($query, '[REDACTED]')
        }
    }
    elseif ($Name -eq 'web_fetch') {
        $url = [string]$Arguments.url
        if ($url) {
            $details = $details.Replace($url, (Get-ECWebAuditTarget -Name $Name -Arguments $Arguments))
        }
    }

    # Redacta query strings de cualquier URL que aparezca en el detalle del error.
    $details = [regex]::Replace(
        $details,
        '(?i)(https?://[^\s?#]+)(?:\?[^\s#]*)?(?:#[^\s]*)?',
        '$1?[REDACTED]'
    )
    return $details
}

function Get-ECNetworkStatus {
    param(
        [object]$Config = (Get-ECConfig),
        [switch]$Force,
        [switch]$NoRefresh
    )

    if ($NoRefresh) {
        if ($script:NetworkCache) { return $script:NetworkCache }
        return [pscustomobject]@{
            Online     = $false
            WebEnabled = (Test-ECWebEnabled -Config $Config)
            Checked    = $false
            CheckedAt  = (Get-Date)
            Error      = ''
        }
    }

    if (-not $Force -and $script:NetworkCache) {
        $age = ((Get-Date) - [datetime]$script:NetworkCache.CheckedAt).TotalSeconds
        if ($age -lt 30) { return $script:NetworkCache }
    }

    $settings = Get-ECWebSettings -Config $Config
    $status = [pscustomobject]@{
        Online     = $false
        WebEnabled = (Test-ECWebEnabled -Config $Config)
        Checked    = $true
        CheckedAt  = (Get-Date)
        Error      = ''
    }
    try {
        $response = Invoke-ECWebRequest -Url ([string]$settings.statusUrl) -TimeoutSec ([int]$settings.statusTimeoutSec) -MaxBytes 1024 -Config $Config
        $status.Online = ($response.StatusCode -ge 200 -and $response.StatusCode -lt 500)
    }
    catch {
        $status.Error = $_.Exception.Message
    }
    $script:NetworkCache = $status
    return $status
}

Export-ModuleMember -Function @(
    'Get-ECWebSettings', 'Test-ECWebEnabled', 'Set-ECWebEnabled',
    'Test-ECPrivateAddress', 'Resolve-ECWebAddresses', 'Test-ECWebUrl',
    'ConvertTo-ECWebText', 'Invoke-ECWebRequest', 'Invoke-ECWebSearch',
    'Invoke-ECWebFetch', 'Get-ECWebAuditTarget', 'Get-ECWebAuditDetails', 'Get-ECNetworkStatus'
)
