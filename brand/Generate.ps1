# Run with pwsh -NoProfile -File Generate.ps1 on Windows. The source uses
# only absolute linear gradients, filled paths, and circles in a square viewBox.
# Requires no design-tool export, font, package, or internet connection.
#Requires -Version 7.0
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore

function Read-AvatarVector([string] $File) {
    [xml] $source = Get-Content -LiteralPath $File -Raw
    $svg = $source.svg
    if ($svg.viewBox -ne '0 0 512 512') { throw 'Expected a 512-unit square viewBox' }

    $palette = @{}
    foreach ($gradient in $svg.defs.linearGradient) {
        if ($gradient.gradientUnits -ne 'userSpaceOnUse') { throw 'Gradient must use absolute coordinates' }
        $brush = [System.Windows.Media.LinearGradientBrush]::new()
        $brush.MappingMode = 'Absolute'
        $brush.StartPoint = [System.Windows.Point]::new($gradient.x1, $gradient.y1)
        $brush.EndPoint = [System.Windows.Point]::new($gradient.x2, $gradient.y2)
        foreach ($stop in $gradient.stop) {
            $brush.GradientStops.Add([System.Windows.Media.GradientStop]::new($stop.'stop-color', $stop.offset))
        }
        $brush.Freeze()
        $palette["url(#$($gradient.id))"] = $brush
    }

    $drawing = [System.Windows.Media.DrawingVisual]::new()
    $context = $drawing.RenderOpen()
    try {
        $context.PushTransform([System.Windows.Media.ScaleTransform]::new(4, 4))
        foreach ($element in $svg.ChildNodes) {
            if ($element.LocalName -in 'defs', 'title', 'desc', '#comment') { continue }
            $paint = $palette[$element.fill]
            if (!$paint) { $paint = [System.Windows.Media.SolidColorBrush]::new($element.fill) }
            switch ($element.LocalName) {
                'path' {
                    $geometry = [System.Windows.Media.Geometry]::Parse($element.d)
                    $context.DrawGeometry($paint, $null, $geometry)
                }
                'circle' {
                    $p = [System.Windows.Point]::new($element.cx, $element.cy)
                    $context.DrawEllipse($paint, $null, $p, $element.r, $element.r)
                }
                default { throw "Unsupported element $($element.LocalName)" }
            }
        }
        $context.Pop()
    } finally { $context.Close() }
    $master = [System.Windows.Media.Imaging.RenderTargetBitmap]::new(2048, 2048, 96, 96, [System.Windows.Media.PixelFormats]::Pbgra32)
    $master.Render($drawing)
    $master.Freeze()
    return $master
}

function Get-AvatarFrame($Master, [int] $Size) {
    $scale = $Size / $Master.PixelWidth
    $transform = [System.Windows.Media.ScaleTransform]::new($scale, $scale)
    $scaled = [System.Windows.Media.Imaging.TransformedBitmap]::new($Master, $transform)
    return [System.Windows.Media.Imaging.FormatConvertedBitmap]::new($scaled, [System.Windows.Media.PixelFormats]::Bgra32, $null, 0)
}

function ConvertTo-AvatarPng($Bitmap) {
    $encoder = [System.Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($Bitmap))
    $stream = [System.IO.MemoryStream]::new()
    try {
        $encoder.Save($stream)
        return ,$stream.ToArray()
    } finally { $stream.Dispose() }
}

# Small frames are bottom-up BGRA bitmaps for legacy Windows icon readers.
# Fully transparent pixels also set their bit in the DWORD-aligned AND mask.
function ConvertTo-AvatarDib($Bitmap) {
    $n = [int]$Bitmap.PixelWidth
    $stride = 4 * $n
    $maskStride = 4 * [int][Math]::Ceiling($n / 32)
    $pixels = [byte[]]::new($n * $stride)
    $mask = [byte[]]::new($n * $maskStride)
    $Bitmap.CopyPixels($pixels, $stride, 0)
    $stream = [System.IO.MemoryStream]::new()
    $writer = [System.IO.BinaryWriter]::new($stream)
    try {
        foreach ($value in @(40, $n, (2 * $n), 0x200001, 0, $pixels.Length, 0, 0, 0, 0)) { $writer.Write([int]$value) }
        for ($y=0; $y -lt $n; $y++) {
            $offset = ($n - 1 - $y) * $stride
            $writer.Write($pixels, $offset, $stride)
            for ($x=0; $x -lt $n; $x++) {
                if ($pixels[$offset + 4 * $x + 3] -eq 0) {
                    $mask[$y * $maskStride + ($x -shr 3)] += 128 -shr ($x % 8)
                }
            }
        }
        $writer.Write($mask)
        return ,$stream.ToArray()
    } finally { $writer.Dispose() }
}

function Write-AvatarIcon([string]$File, $Frames) {
    $stream = [System.IO.MemoryStream]::new()
    $writer = [System.IO.BinaryWriter]::new($stream)
    try {
        $writer.Write([uint16]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]$Frames.Count)
        $offset = 6 + 16 * $Frames.Count
        foreach ($entry in $Frames.GetEnumerator()) {
            $size = [byte]($entry.Key % 256)
            $writer.Write($size)
            $writer.Write($size)
            $writer.Write([uint16]0)
            $writer.Write([uint16]1)
            $writer.Write([uint16]32)
            $writer.Write([int]$entry.Value.Length)
            $writer.Write([int]$offset)
            $offset += $entry.Value.Length
        }
        foreach ($frame in $Frames.Values) { $writer.Write($frame) }
        [System.IO.File]::WriteAllBytes($File, $stream.ToArray())
    } finally { $writer.Dispose() }
}

$art = Read-AvatarVector (Join-Path $PSScriptRoot 'avatar.svg')
[System.IO.File]::WriteAllBytes((Join-Path $PSScriptRoot 'avatar.png'), (ConvertTo-AvatarPng (Get-AvatarFrame $art 512)))
$small = Read-AvatarVector (Join-Path $PSScriptRoot 'avatar-small.svg')
$frames = [ordered]@{}
foreach ($n in 16,20,24,32,40,48,64,96,128,256) {
    $source = if ($n -le 24) { $small } else { $art }
    $frame = Get-AvatarFrame $source $n
    if ($n -le 48) { $frames.Add($n, (ConvertTo-AvatarDib $frame)) }
    else { $frames.Add($n, (ConvertTo-AvatarPng $frame)) }
}
Write-AvatarIcon (Join-Path $PSScriptRoot 'Zapret3.ico') $frames
