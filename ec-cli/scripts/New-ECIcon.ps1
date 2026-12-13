# New-ECIcon.ps1 - Icono de marca de EC CLI (estilo macOS oscuro).
#
# Dibuja un squircle con degradado, anillo de acento y prompt ">_" y escribe un
# .ico multi-tamano sin compresion, compatible con cualquier Windows.
# Uso:
#   . "$PSScriptRoot\New-ECIcon.ps1"
#   Save-ECIcon -Path "$PSScriptRoot\..\src\launcher\ec.ico"
#
# El diseno se pinta una sola vez a alta resolucion (supermuestreo) y se reduce
# con interpolacion bicubica, de modo que 16 px se ve tan limpio como 256 px.
# Codigo ASCII puro, finales LF, sin dependencias externas.

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$script:EcIconPalette = @{
    BackTop     = [System.Drawing.Color]::FromArgb(255, 58, 58, 60)
    BackBottom  = [System.Drawing.Color]::FromArgb(255, 28, 28, 30)
    RingTop     = [System.Drawing.Color]::FromArgb(255, 90, 200, 250)
    RingBottom  = [System.Drawing.Color]::FromArgb(255, 10, 132, 255)
    Accent      = [System.Drawing.Color]::FromArgb(255, 10, 132, 255)
    Cursor      = [System.Drawing.Color]::FromArgb(255, 242, 242, 247)
    HaloTop     = [System.Drawing.Color]::FromArgb(20, 10, 132, 255)
    HaloBottom  = [System.Drawing.Color]::FromArgb(0, 10, 132, 255)
    Highlight   = [System.Drawing.Color]::FromArgb(46, 255, 255, 255)
}

function New-ECSquirclePoints {
    <#
      Superelipse |x|^n + |y|^n = 1 (n alto = squircle tipo macOS).
      Devuelve puntos absolutos ya ajustados al lienzo pedido.
    #>
    param(
        [float]$Width,
        [float]$Height,
        [float]$Inset = 0.0,
        [double]$Power = 4.6,
        [int]$Samples = 288
    )
    $inner = $Width - (2.0 * $Inset)
    $innerH = $Height - (2.0 * $Inset)
    $list = New-Object System.Collections.ArrayList
    for ($i = 0; $i -lt $Samples; $i++) {
        $angle = (2.0 * [Math]::PI) * ([double]$i / [double]$Samples)
        $cos = [Math]::Cos($angle)
        $sin = [Math]::Sin($angle)
        $nx = [Math]::Sign($cos) * [Math]::Pow([Math]::Abs($cos), 2.0 / $Power)
        $ny = [Math]::Sign($sin) * [Math]::Pow([Math]::Abs($sin), 2.0 / $Power)
        $px = [float]($Inset + (($nx + 1.0) * 0.5 * $inner))
        $py = [float]($Inset + (($ny + 1.0) * 0.5 * $innerH))
        [void]$list.Add((New-Object System.Drawing.PointF($px, $py)))
    }
    return ,$list
}

function New-ECSquirclePath {
    param(
        [float]$Width,
        [float]$Height,
        [float]$Inset = 0.0,
        [double]$Power = 4.6,
        [int]$Samples = 288
    )
    $points = New-ECSquirclePoints -Width $Width -Height $Height -Inset $Inset -Power $Power -Samples $Samples
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddLines([System.Drawing.PointF[]]($points.ToArray()))
    $path.CloseFigure()
    $path.FillMode = [System.Drawing.Drawing2D.FillMode]::Winding
    return $path
}

function New-ECStrokedLine {
    <# Linea con extremos redondeos: dos segmentos del prompt ">". #>
    param(
        [System.Drawing.Graphics]$Graphics,
        [System.Drawing.PointF]$From,
        [System.Drawing.PointF]$To,
        [float]$Thickness,
        [System.Drawing.Color]$Color,
        [int]$Alpha = 255,
        [string]$Cap = 'Round'
    )
    $pen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb($Alpha, $Color), $Thickness)
    $pen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
    $capMode = [System.Drawing.Drawing2D.LineCap]::Round
    if ($Cap -eq 'Flat') { $capMode = [System.Drawing.Drawing2D.LineCap]::Flat }
    $pen.StartCap = $capMode
    $pen.EndCap = $capMode
    $Graphics.DrawLine($pen, $From, $To)
    $pen.Dispose()
}

function New-ECIconMaster {
    <#
      Pinta el icono una vez a alta resolucion y devuelve el Bitmap maestro.
      -Compact dibuja versiones de 16 a 32 px: anillo mas grueso y un solo chevron
      grueso, porque el prompt completo no se lee a ese tamano.
    #>
    param(
        [int]$Size = 1024,
        [switch]$Compact
    )

    $palette = $script:EcIconPalette
    $bitmap = New-Object System.Drawing.Bitmap($Size, $Size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $graphics.CompositingMode = [System.Drawing.Drawing2D.CompositingMode]::SourceOver
    $graphics.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
    $graphics.Clear([System.Drawing.Color]::Transparent)

    $width = [float]$Size
    $height = [float]$Size
    $canvas = New-Object System.Drawing.RectangleF(0, 0, $width, $height)

    # 1. Cuerpo del squircle con degradado vertical (grises macOS).
    $outerInset = [float](0.005 * $Size)
    $outerPath = New-ECSquirclePath -Width $width -Height $height -Inset $outerInset -Power 4.6 -Samples 288
    $backBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        $canvas, $palette.BackTop, $palette.BackBottom, [System.Drawing.Drawing2D.LinearGradientMode]::Vertical)
    $graphics.FillPath($backBrush, $outerPath)

    # 2. Anillo de acento: figura hueca entre dos squircles.
    $ringInset = if ($Compact) { [float](0.100 * $Size) } else { [float](0.088 * $Size) }
    $innerPath = New-ECSquirclePath -Width $width -Height $height -Inset $ringInset -Power 4.6 -Samples 288
    $ringPath = New-Object System.Drawing.Drawing2D.GraphicsPath
    $ringPath.AddPath($outerPath, $false)
    $ringPath.AddPath($innerPath, $false)
    $ringPath.FillMode = [System.Drawing.Drawing2D.FillMode]::Alternate
    $ringBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        $canvas, $palette.RingTop, $palette.RingBottom, [System.Drawing.Drawing2D.LinearGradientMode]::Vertical)
    $graphics.FillPath($ringBrush, $ringPath)

    # 3. Brillo superior: recorre el borde interno del squircle, solo la mitad de arriba.
    $clip = New-Object System.Drawing.Region($outerPath)
    $graphics.SetClip($clip, [System.Drawing.Drawing2D.CombineMode]::Intersect)
    $allPoints = New-ECSquirclePoints -Width $width -Height $height -Inset $ringInset -Power 4.6 -Samples 288
    $topPoints = New-Object System.Collections.ArrayList
    foreach ($point in $allPoints) {
        if ($point.Y -lt ($height * 0.5)) { [void]$topPoints.Add($point) }
    }
    if ($topPoints.Count -ge 2) {
        $topPath = New-Object System.Drawing.Drawing2D.GraphicsPath
        $topPath.AddLines([System.Drawing.PointF[]]($topPoints.ToArray()))
        $highlightPen = New-Object System.Drawing.Pen($palette.Highlight, [float](0.011 * $Size))
        $highlightPen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
        $highlightPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
        $highlightPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
        $graphics.DrawPath($highlightPen, $topPath)
        $highlightPen.Dispose()
    }
    $graphics.ResetClip()

    # 4. Halo suave detras del prompt (solo en el diseno completo).
    if (-not $Compact) {
        $haloRect = New-Object System.Drawing.RectangleF([float](0.20 * $Size), [float](0.22 * $Size), [float](0.60 * $Size), [float](0.56 * $Size))
        $haloPath = New-Object System.Drawing.Drawing2D.GraphicsPath
        $haloPath.AddEllipse($haloRect)
        $haloBrush = New-Object System.Drawing.Drawing2D.PathGradientBrush(,$haloPath.PathPoints)
        $haloBrush.CenterColor = $palette.HaloTop
        $haloBrush.SurroundColors = @($palette.HaloBottom)
        $haloBrush.CenterPoint = New-Object System.Drawing.PointF([float](0.5 * $Size), [float](0.5 * $Size))
        $graphics.FillPath($haloBrush, $haloPath)
        $haloPath.Dispose()
    }

    # 5. Brillo diagonal interno (profundidad iOS): banda suave sin tocar el anillo.
    $glossClip = New-Object System.Drawing.Region($innerPath)
    $graphics.SetClip($glossClip, [System.Drawing.Drawing2D.CombineMode]::Intersect)
    $glossRect = New-Object System.Drawing.RectangleF(0, 0, $width, [float]($height * 0.44))
    $glossBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        $glossRect, [System.Drawing.Color]::FromArgb(20, 255, 255, 255),
        [System.Drawing.Color]::FromArgb(0, 255, 255, 255),
        [System.Drawing.Drawing2D.LinearGradientMode]::Vertical)
    $graphics.FillRectangle($glossBrush, $glossRect)
    $glossBrush.Dispose()
    $graphics.ResetClip()
    $glossClip.Dispose()

    # 6. Prompt ">_" dibujado a mano (sin fuentes: nitido en cualquier tamano).
    if ($Compact) {
        # Un solo chevron grueso y centrado: es lo unico que se lee en 16-32 px.
        $chevronTop = New-Object System.Drawing.PointF([float](0.340 * $Size), [float](0.300 * $Size))
        $chevronMid = New-Object System.Drawing.PointF([float](0.615 * $Size), [float](0.500 * $Size))
        $chevronBottom = New-Object System.Drawing.PointF([float](0.340 * $Size), [float](0.700 * $Size))
        $chevronThickness = [float](0.128 * $Size)
        # Resplandor corto y simetrico: sin mancha alrededor del nucleo.
        $glowThickness = [float]($chevronThickness * 1.9)
        New-ECStrokedLine -Graphics $graphics -From $chevronTop -To $chevronMid -Thickness $glowThickness -Color $palette.Accent -Alpha 22
        New-ECStrokedLine -Graphics $graphics -From $chevronMid -To $chevronBottom -Thickness $glowThickness -Color $palette.Accent -Alpha 22
        New-ECStrokedLine -Graphics $graphics -From $chevronTop -To $chevronMid -Thickness $chevronThickness -Color $palette.Accent -Alpha 255
        New-ECStrokedLine -Graphics $graphics -From $chevronMid -To $chevronBottom -Thickness $chevronThickness -Color $palette.Accent -Alpha 255
    }
    else {
        $chevronTop = New-Object System.Drawing.PointF([float](0.330 * $Size), [float](0.300 * $Size))
        $chevronMid = New-Object System.Drawing.PointF([float](0.525 * $Size), [float](0.500 * $Size))
        $chevronBottom = New-Object System.Drawing.PointF([float](0.330 * $Size), [float](0.700 * $Size))
        $chevronThickness = [float](0.082 * $Size)

        # Estela muy corta: realza el nucleo sin emborronar el borde.
        $glowThickness = [float]($chevronThickness * 1.85)
        New-ECStrokedLine -Graphics $graphics -From $chevronTop -To $chevronMid -Thickness $glowThickness -Color $palette.Accent -Alpha 20
        New-ECStrokedLine -Graphics $graphics -From $chevronMid -To $chevronBottom -Thickness $glowThickness -Color $palette.Accent -Alpha 20
        New-ECStrokedLine -Graphics $graphics -From $chevronTop -To $chevronMid -Thickness $chevronThickness -Color $palette.Accent -Alpha 255
        New-ECStrokedLine -Graphics $graphics -From $chevronMid -To $chevronBottom -Thickness $chevronThickness -Color $palette.Accent -Alpha 255

        # Cursor tipo pastilla (rounded): se lee como bloque de consola, no como punto.
        $pillWidth = [float](0.140 * $Size)
        $pillHeight = [float](0.088 * $Size)
        $pillX = [float](0.558 * $Size)
        $pillGlowHeight = [float]($pillHeight * 1.55)
        $centerY = [float]($Size * 0.5)
        $pillY = [float]($centerY - ($pillHeight * 0.5))
        $pillRect = New-Object System.Drawing.RectangleF($pillX, $pillY, $pillWidth, $pillHeight)
        $pillGlowY = [float]($centerY - ($pillGlowHeight * 0.5))
        $pillGlowRect = New-Object System.Drawing.RectangleF($pillX, $pillGlowY, $pillWidth, $pillGlowHeight)
        $pillGlowBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(20, $palette.Cursor))
        $graphics.FillRectangle($pillGlowBrush, $pillGlowRect)
        $pillGlowBrush.Dispose()
        $pillPath = New-Object System.Drawing.Drawing2D.GraphicsPath
        $pillPath.AddEllipse($pillRect)
        $pillBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, $palette.Cursor))
        $graphics.FillPath($pillBrush, $pillPath)
        $pillPath.Dispose(); $pillBrush.Dispose()
    }

    # El modo compacto no crea haloCursor ni haloPath: solo se libera lo usado.
    if ($backBrush) { $backBrush.Dispose() }
    if ($ringBrush) { $ringBrush.Dispose() }
    if ($haloBrush) { $haloBrush.Dispose() }
    if ($ringPath) { $ringPath.Dispose() }
    if ($innerPath) { $innerPath.Dispose() }
    if ($outerPath) { $outerPath.Dispose() }
    if ($haloPath) { $haloPath.Dispose() }
    if ($clip) { $clip.Dispose() }
    $graphics.Dispose()
    return $bitmap
}

function New-ECIconBitmap {
    <# Version final del icono a un tamano concreto (supermuestreo + bicubico). #>
    param(
        [int]$Size,
        [System.Drawing.Bitmap]$Master
    )
    $bitmap = New-Object System.Drawing.Bitmap($Size, $Size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $graphics.CompositingMode = [System.Drawing.Drawing2D.CompositingMode]::SourceCopy
    $graphics.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
    $graphics.DrawImage($Master, 0, 0, $Size, $Size)
    $graphics.Dispose()
    return $bitmap
}

function Save-ECIcon {
    <# Escribe el .ico con todos los tamanos habituales de Windows. #>
    param(
        [string]$Path,
        [int[]]$Sizes = @(16, 24, 32, 48, 64, 128, 256),
        [int]$MasterSize = 1024
    )

    $fullMaster = $null
    $compactMaster = $null
    $images = New-Object System.Collections.ArrayList
    try {
        foreach ($size in $Sizes) {
            # Menos de 48 px el prompt completo no se lee: se usa el diseno compacto.
            if ($size -lt 48) {
                if (-not $compactMaster) { $compactMaster = New-ECIconMaster -Size $MasterSize -Compact }
                $master = $compactMaster
            }
            else {
                if (-not $fullMaster) { $fullMaster = New-ECIconMaster -Size $MasterSize }
                $master = $fullMaster
            }
            $bitmap = New-ECIconBitmap -Size $size -Master $master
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
        if ($compactMaster) { $compactMaster.Dispose() }
        if ($fullMaster) { $fullMaster.Dispose() }
    }

    $directory = Split-Path -Parent $Path
    if ($directory -and (-not (Test-Path -LiteralPath $directory))) {
        New-Item -ItemType Directory -Path $directory -Force | Out-Null
    }

    $file = [System.IO.File]::Create($Path)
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
}