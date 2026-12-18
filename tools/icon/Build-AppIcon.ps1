# Draws the app icon (a waveform on a blue tile, ending in a bright "now" dot like the graphs' right edge)
# and writes
#   src\InputVisualizer.App\Assets\app.ico       16 to 256 px, embedded in the exe
#   src\InputVisualizer.App\Assets\app-icon.png  512 px, for the README or a release page
# Usage (Windows PowerShell 5.1, which ships WPF):
#   powershell -NoProfile -STA -ExecutionPolicy Bypass -File tools\icon\Build-AppIcon.ps1
# Each size is drawn from the vector shapes rather than scaled down from one bitmap, which keeps
# the 16 and 24 px frames sharp. The design grid is 256 x 256 units.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, WindowsBase

$assets = Join-Path $PSScriptRoot '..\..\src\InputVisualizer.App\Assets'
New-Item -ItemType Directory -Force $assets | Out-Null
$assets = Resolve-Path $assets
$icoSizes = 16, 20, 24, 32, 40, 48, 64, 128, 256

# Helper names avoid built-in aliases (for example R is Invoke-History), which win over functions.
function New-IconBrush([string]$hex) {
    $b = (New-Object System.Windows.Media.BrushConverter).ConvertFromString($hex); $b.Freeze(); $b
}
function New-IconRect([double]$x, [double]$y, [double]$w, [double]$h) { New-Object System.Windows.Rect($x, $y, $w, $h) }
function New-IconPoint([double]$x, [double]$y) { New-Object System.Windows.Point($x, $y) }
function New-IconPen($brush, [double]$width) {
    $p = New-Object System.Windows.Media.Pen($brush, $width)
    $p.StartLineCap = 'Round'; $p.EndLineCap = 'Round'; $p.LineJoin = 'Round'; $p.Freeze(); $p
}

$white = New-IconBrush '#FFFFFF'
$glow  = New-IconBrush '#7FDBFF'
$grid  = New-IconPen (New-IconBrush '#33FFFFFF') 6

# The waveform: one and a half sine periods, ending at the "now" dot on the centre line.
$waveStart = 44.0; $waveEnd = 196.0; $mid = 128.0
$wave = New-Object System.Windows.Media.StreamGeometry
$ctx = $wave.Open()
$steps = 96
for ($i = 0; $i -le $steps; $i++) {
    $t = $i / $steps
    $x = $waveStart + $t * ($waveEnd - $waveStart)
    $amp = 50
    $y = $mid - $amp * [math]::Sin($t * 3 * [math]::PI)
    if ($i -eq 0) { $ctx.BeginFigure((New-IconPoint $x $y), $false, $false) }
    else { $ctx.LineTo((New-IconPoint $x $y), $true, $true) }
}
$ctx.Close(); $wave.Freeze()
$endY = $mid

function Draw-Icon($dc, [int]$size) {
    $top = [System.Windows.Media.ColorConverter]::ConvertFromString('#3D95FF')
    $bottom = [System.Windows.Media.ColorConverter]::ConvertFromString('#1546B8')
    $bg = New-Object System.Windows.Media.LinearGradientBrush($top, $bottom, 90); $bg.Freeze()
    $dc.DrawRoundedRectangle($bg, $null, (New-IconRect 8 8 240 240), 52, 52)
    # Centre line only where there are pixels to spare; at 16-24 px it would just muddy the wave.
    if ($size -ge 32) { $dc.DrawLine($grid, (New-IconPoint 36 $mid), (New-IconPoint 220 $mid)) }
    $stroke = if ($size -le 24) { 28 } else { 22 }
    $dc.DrawGeometry($null, (New-IconPen $white $stroke), $wave)
    # "now" dot at the right edge of the trace
    $dc.DrawEllipse($glow, (New-IconPen $white 8), (New-IconPoint $waveEnd $endY), 20, 20)
}

function Render-Icon([int]$size) {
    $v = New-Object System.Windows.Media.DrawingVisual
    $dc = $v.RenderOpen()
    $k = $size / 256.0
    $dc.PushTransform((New-Object System.Windows.Media.ScaleTransform($k, $k)))
    Draw-Icon $dc $size
    $dc.Pop(); $dc.Close()
    $bmp = New-Object System.Windows.Media.Imaging.RenderTargetBitmap($size, $size, 96, 96, [System.Windows.Media.PixelFormats]::Pbgra32)
    $bmp.Render($v); $bmp.Freeze(); $bmp
}

function Get-PngBytes($bitmap) {
    $enc = New-Object System.Windows.Media.Imaging.PngBitmapEncoder
    $enc.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $ms = New-Object System.IO.MemoryStream; $enc.Save($ms); $ms.ToArray()
}

# Classic ICO frame (BITMAPINFOHEADER, bottom-up straight-alpha BGRA, empty AND mask). Frames
# below 256 px use this because some Windows readers mis-render PNG frames at small sizes.
function Get-DibBytes($bitmap) {
    $s = $bitmap.PixelWidth
    $bgra = New-Object System.Windows.Media.Imaging.FormatConvertedBitmap($bitmap, [System.Windows.Media.PixelFormats]::Bgra32, $null, 0)
    $pixels = New-Object byte[] ($s * $s * 4)
    $bgra.CopyPixels($pixels, $s * 4, 0)
    $ms = New-Object System.IO.MemoryStream
    $w = New-Object System.IO.BinaryWriter $ms
    $w.Write([UInt32]40); $w.Write([Int32]$s); $w.Write([Int32]($s * 2))
    $w.Write([UInt16]1); $w.Write([UInt16]32); $w.Write([UInt32]0); $w.Write([UInt32]0)
    $w.Write([Int32]0); $w.Write([Int32]0); $w.Write([UInt32]0); $w.Write([UInt32]0)
    for ($y = $s - 1; $y -ge 0; $y--) { $w.Write($pixels, $y * $s * 4, $s * 4) }
    $w.Write((New-Object byte[] ([int]([math]::Ceiling($s / 32) * 4) * $s)))
    $w.Flush(); $ms.ToArray()
}

$frames = foreach ($s in $icoSizes) {
    $bmp = Render-Icon $s
    $data = if ($s -ge 256) { Get-PngBytes $bmp } else { Get-DibBytes $bmp }
    , @($s, $data)
}

$ico = New-Object System.IO.MemoryStream
$w = New-Object System.IO.BinaryWriter $ico
$w.Write([UInt16]0); $w.Write([UInt16]1); $w.Write([UInt16]$frames.Count)
$offset = 6 + 16 * $frames.Count
foreach ($f in $frames) {
    $dim = if ($f[0] -ge 256) { 0 } else { $f[0] }
    $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([UInt16]1); $w.Write([UInt16]32)
    $w.Write([UInt32]$f[1].Length); $w.Write([UInt32]$offset)
    $offset += $f[1].Length
}
foreach ($f in $frames) { $w.Write([byte[]]$f[1]) }
$w.Flush()
[System.IO.File]::WriteAllBytes((Join-Path $assets 'app.ico'), $ico.ToArray())
[System.IO.File]::WriteAllBytes((Join-Path $assets 'app-icon.png'), (Get-PngBytes (Render-Icon 512)))

# Optional preview sheet (all sizes side by side) when a path is given as the first argument.
if ($args.Count -gt 0) {
    $sheet = New-Object System.Windows.Media.DrawingVisual
    $dc = $sheet.RenderOpen()
    $dc.DrawRectangle((New-IconBrush '#F3F3F3'), $null, (New-IconRect 0 0 760 280))
    $x = 10
    foreach ($s in 16, 24, 32, 48, 64, 128, 256) {
        $dc.DrawImage((Render-Icon $s), (New-IconRect $x 10 $s $s)); $x += $s + 14
    }
    $dc.Close()
    $bmp = New-Object System.Windows.Media.Imaging.RenderTargetBitmap(760, 280, 96, 96, [System.Windows.Media.PixelFormats]::Pbgra32)
    $bmp.Render($sheet)
    [System.IO.File]::WriteAllBytes($args[0], (Get-PngBytes $bmp))
}
"Wrote app.ico ($($icoSizes -join ', ') px) and app-icon.png (512 px) to $assets"
