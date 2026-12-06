# Start-EC-Gui-Secure.ps1 - Abre la GUI con un token temporal heredado.
# El token solo vive en el entorno del proceso lanzador y del worker hijo.
[CmdletBinding()]
param(
    [string]$TokenEnv = 'HF_TOKEN',
    [string]$GuiPath = ''
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

if ($TokenEnv -notmatch '^[A-Za-z_][A-Za-z0-9_]*$') {
    throw 'El nombre de la variable de entorno del token no es valido.'
}

$gui = $GuiPath
if (-not $gui) { $gui = Join-Path $root 'EC.GUI.exe' }
if (-not (Test-Path -LiteralPath $gui -PathType Leaf)) {
    throw "No se encontro la interfaz grafica: $gui"
}

$existing = [Environment]::GetEnvironmentVariable($TokenEnv, 'Process')
if ([string]::IsNullOrWhiteSpace($existing) -and $TokenEnv -ieq 'HF_TOKEN') {
    $existing = [Environment]::GetEnvironmentVariable('HUGGING_FACE_HUB_TOKEN', 'Process')
}

$temporary = $false
if ([string]::IsNullOrWhiteSpace($existing)) {
    Write-Host ("Token no configurado. Ingrese {0} de forma oculta;" -f $TokenEnv)
    Write-Host 'solo existira mientras esta ventana de EC GUI permanezca abierta.'
    $secure = Read-Host ("{0} (oculto)" -f $TokenEnv) -AsSecureString
    $token = ''
    $tokenPtr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
    try {
        $token = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($tokenPtr)
    }
    finally {
        [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($tokenPtr)
        $secure.Dispose()
    }
    if ([string]::IsNullOrWhiteSpace($token)) {
        throw 'No se ingreso un token de Hugging Face.'
    }
    [Environment]::SetEnvironmentVariable($TokenEnv, $token, 'Process')
    $temporary = $true
    $token = $null
}

try {
    Write-Host 'Iniciando EC GUI con acceso temporal a Hugging Face...'
    $process = Start-Process -FilePath $gui -WorkingDirectory $root -PassThru
    [void]$process.WaitForExit()
}
finally {
    if ($temporary) {
        [Environment]::SetEnvironmentVariable($TokenEnv, $null, 'Process')
    }
}
