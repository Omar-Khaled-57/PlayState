Add-Type -AssemblyName System.Drawing

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$outDir = Join-Path $root 'src/PlayState.App/Assets'
New-Item -ItemType Directory -Force -Path $outDir | Out-Null

$sizes = @(16, 24, 32, 48, 64, 256)
$images = @()

foreach ($size in $sizes) {
    $bitmap = New-Object System.Drawing.Bitmap($size, $size)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
    $graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic

    $background = [System.Drawing.Color]::FromArgb(255, 11, 18, 32)
    $accent = [System.Drawing.Color]::FromArgb(255, 45, 212, 191)

    $graphics.Clear($background)

    $points = @(
        (New-Object System.Drawing.Point([int]($size * 0.30), [int]($size * 0.20))),
        (New-Object System.Drawing.Point([int]($size * 0.80), [int]($size * 0.50))),
        (New-Object System.Drawing.Point([int]($size * 0.30), [int]($size * 0.80)))
    )

    $brush = New-Object System.Drawing.SolidBrush($accent)
    $graphics.FillPolygon($brush, $points)
    $brush.Dispose()
    $graphics.Dispose()

    $stream = New-Object System.IO.MemoryStream
    $bitmap.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
    $images += ,($size, $stream.ToArray())
    $stream.Dispose()
    $bitmap.Dispose()
}

$iconPath = Join-Path $outDir 'playstate.ico'
$file = [System.IO.File]::Create($iconPath)
$writer = New-Object System.IO.BinaryWriter($file)

$writer.Write([uint16]0)
$writer.Write([uint16]1)
$writer.Write([uint16]$images.Count)

$offset = 6 + (16 * $images.Count)
foreach ($entry in $images) {
    $size = $entry[0]
    $bytes = $entry[1]
    $writer.Write([byte]$(if ($size -eq 256) { 0 } else { $size }))
    $writer.Write([byte]$(if ($size -eq 256) { 0 } else { $size }))
    $writer.Write([byte]0)
    $writer.Write([byte]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]32)
    $writer.Write([uint32]$bytes.Length)
    $writer.Write([uint32]$offset)
    $offset += $bytes.Length
}

foreach ($entry in $images) {
    $writer.Write($entry[1])
}

$writer.Dispose()
$file.Dispose()

"Wrote $iconPath"
