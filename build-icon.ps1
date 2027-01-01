# Draws one icon: the logo of the installed Claude app with a named ribbon.
# Small sizes show only the first letter, because a name is unreadable there.
param(
    [Parameter(Mandatory)][string]$Label,
    [Parameter(Mandatory)][string]$OutFile,
    [int]$Color = 0
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$logo = [Drawing.Image]::FromFile((Join-Path (Get-AppxPackage Claude).InstallLocation 'assets\Square310x310Logo.scale-400.png'))
# The logo fills the middle half of the image
$q = [int]($logo.Width / 4)
$srcRect = New-Object Drawing.Rectangle $q, $q, (2 * $q), (2 * $q)

function New-Canvas($n) {
    $b = New-Object Drawing.Bitmap $n, $n, ([Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [Drawing.Graphics]::FromImage($b)
    $g.SmoothingMode = 'AntiAlias'; $g.InterpolationMode = 'HighQualityBicubic'; $g.PixelOffsetMode = 'HighQuality'
    return $b, $g
}
function New-Brush($hex) { New-Object Drawing.SolidBrush ([Drawing.ColorTranslator]::FromHtml($hex)) }

# Draws a string as an outline, scaled to fit and centred in the box
function Add-Label($g, $text, $x, $y, $w, $h, $brush) {
    $p = New-Object Drawing.Drawing2D.GraphicsPath
    $ff = New-Object Drawing.FontFamily 'Segoe UI'
    $p.AddString($text, $ff, 1, 300, (New-Object Drawing.PointF 0, 0), [Drawing.StringFormat]::GenericTypographic)
    $r = $p.GetBounds()
    $k = [Math]::Min($w / $r.Width, $h / $r.Height)
    $m = New-Object Drawing.Drawing2D.Matrix
    $m.Translate($x + ($w - $r.Width * $k) / 2, $y + ($h - $r.Height * $k) / 2)
    $m.Scale($k, $k); $m.Translate(-$r.X, -$r.Y)
    $p.Transform($m); $g.FillPath($brush, $p)
}

function New-Master($c, [bool]$small) {
    $b, $g = New-Canvas 1024
    if ($small) {
        $g.DrawImage($logo, (New-Object Drawing.Rectangle 92, 0, 840, 840), $srcRect, 'Pixel')
        $top = 500; $fold = 0
    } else {
        $g.DrawImage($logo, (New-Object Drawing.Rectangle 102, 20, 820, 820), $srcRect, 'Pixel')
        $top = 650; $fold = 60
        # folded ends of the ribbon, behind the front panel
        $d = New-Brush $c.Dark
        $g.FillPolygon($d, [Drawing.PointF[]]@((New-Object Drawing.PointF 0, $top), (New-Object Drawing.PointF 102, ($top - $fold)), (New-Object Drawing.PointF 102, $top)))
        $g.FillPolygon($d, [Drawing.PointF[]]@((New-Object Drawing.PointF 1024, $top), (New-Object Drawing.PointF 922, ($top - $fold)), (New-Object Drawing.PointF 922, $top)))
    }
    $bottom = 1000
    $g.FillRectangle((New-Brush $c.Fill), 0, $top, 1024, ($bottom - $top))
    if ($small) { Add-Label $g $c.Letter 100 ($top + 60) 824 ($bottom - $top - 120) (New-Brush $c.Text) }
    else        { Add-Label $g $c.Name 50 ($top + 60) 924 ($bottom - $top - 120) (New-Brush $c.Text) }
    $g.Dispose(); return $b
}

function Resize($img, $n) {
    # Halve repeatedly so the small sizes stay clean
    $cur = $img; $sz = $img.Width
    while ($sz / 2 -ge $n) { $sz = $sz / 2; $b, $g = New-Canvas $sz; $g.DrawImage($cur, 0, 0, $sz, $sz); $g.Dispose(); $cur = $b }
    if ($sz -ne $n) { $b, $g = New-Canvas $n; $g.DrawImage($cur, 0, 0, $n, $n); $g.Dispose(); $cur = $b }
    return $cur
}

$sizes = 256, 128, 96, 64, 48, 40, 32, 24, 20, 16
$palette = @(
    @{ Fill = '#2F80C4'; Dark = '#1C5484'; Text = '#FFFFFF' },
    @{ Fill = '#CDB57F'; Dark = '#8D7848'; Text = '#2B2517' },
    @{ Fill = '#7D4A7E'; Dark = '#522F53'; Text = '#FFFFFF' },
    @{ Fill = '#3E8E5A'; Dark = '#285C3A'; Text = '#FFFFFF' }
)
$c = $palette[$Color % $palette.Count]
$c.Name = $Label; $c.Letter = $Label.Substring(0, 1).ToUpper()

$big = New-Master $c $false; $small = New-Master $c $true
$blobs = @()
foreach ($n in $sizes) {
    $img = if ($n -ge 48) { Resize $big $n } else { Resize $small $n }
    $ms = New-Object IO.MemoryStream
    $img.Save($ms, [Drawing.Imaging.ImageFormat]::Png); $blobs += , $ms.ToArray()
}

# ICO file: header, directory, then the PNG images
$bw = New-Object IO.BinaryWriter ([IO.File]::Create($OutFile))
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
$off = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $d = [byte]($sizes[$i] % 256)
    $bw.Write($d); $bw.Write($d); $bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]32)
    $bw.Write([uint32]$blobs[$i].Length); $bw.Write([uint32]$off); $off += $blobs[$i].Length
}
foreach ($b in $blobs) { $bw.Write([byte[]]$b) }
$bw.Close()
