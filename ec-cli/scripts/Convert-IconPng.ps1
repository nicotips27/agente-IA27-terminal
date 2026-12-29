# Convert-IconPng.ps1 - Convierte un PNG a .ico multi-tamano (16..256 px).
# Uso: .\Convert-IconPng.ps1 -Source <png> -Destination <ico>
# Codigo ASCII puro, sin dependencias externas (solo System.Drawing).

[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Source,
    [Parameter(Mandatory = $true)][string]$Destination,
    [int[]]$Sizes = @(16, 24, 32, 48, 64, 128, 256)
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

if (-not (Test-Path -LiteralPath $Source)) { throw "No existe el PNG de origen: $Source" }

# Carga con File.FromFile bloquea el archivo; se copia a un MemoryStream.
$bytes = [System.IO.File]::ReadAllBytes($Source)
$ms = New-Object System.IO.MemoryStream(,$bytes)
$sourceImage = [System.Drawing.Image]::FromStream($ms)

$images = New-Object System.Collections.ArrayList
try {
    foreach ($size in $Sizes) {
        $bitmap = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
        $graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $graphics.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
        $graphics.DrawImage($sourceImage, 0, 0, $size, $size)
        $graphics.Dispose()

        $rect = New-Object System.Drawing.Rectangle(0, 0, $size, $size)
        $locked = $bitmap.LockBits($rect, [System.Drawing.Imaging.ImageLockMode]::ReadOnly, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $stride = $locked.Stride
        $pixels = New-Object byte[] ($stride * $size)
        [System.Runtime.InteropServices.Marshal]::Copy($locked.Scan0, $pixels, 0, $pixels.Length)
        $bitmap.UnlockBits($locked)
        $bitmap.Dispose()

        $maskRow = [int]([Math]::Floor(($size + 31) / 32) * 4)
        [void]$images.Add([pscustomobject]@{
            Size      = $size
            Stride    = $stride
            Pixels    = $pixels
            MaskRow   = $maskRow
            ImageSize = 40 + ($size * $size * 4) + ($maskRow * $size)
        })
    }
}
finally {
    $sourceImage.Dispose()
    $ms.Dispose()
}

$directory = Split-Path -Parent $Destination
if ($directory -and (-not (Test-Path -LiteralPath $directory))) {
    New-Item -ItemType Directory -Path $directory -Force | Out-Null
}

$file = [System.IO.File]::Create($Destination)
$writer = New-Object System.IO.BinaryWriter($file)
try {
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$images.Count)

    $offset = 6 + (16 * $images.Count)
    foreach ($img in $images) {
        $dimension = if ($img.Size -ge 256) { 0 } else { $img.Size }
        $writer.Write([byte]$dimension)
        $writer.Write([byte]$dimension)
        $writer.Write([byte]0)
        $writer.Write([byte]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([uint32]$img.ImageSize)
        $writer.Write([uint32]$offset)
        $offset += $img.ImageSize
    }

    foreach ($img in $images) {
        $size = $img.Size
        $writer.Write([uint32]40)
        $writer.Write([int32]$size)
        $writer.Write([int32]($size * 2))
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([uint32]0)
        $writer.Write([uint32]((($size * $size * 4) + ($img.MaskRow * $size))))
        $writer.Write([int32]0)
        $writer.Write([int32]0)
        $writer.Write([uint32]0)
        $writer.Write([uint32]0)

        $rowBytes = $size * 4
        $stride = [int]$img.Stride
        for ($y = $size - 1; $y -ge 0; $y--) {
            $index = if ($stride -ge 0) { $y * $stride } else { ($size - 1 - $y) * (-$stride) }
            $writer.Write([byte[]]$img.Pixels, $index, $rowBytes)
        }

        $writer.Write((New-Object byte[] ($img.MaskRow * $size)))
    }
    $writer.Flush()
}
finally {
    $writer.Close()
    $file.Close()
}

Write-Host ("  Icono generado: {0}" -f $Destination)