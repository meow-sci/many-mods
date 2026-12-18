# Recreate the Catman originals as outlined SVGs, transparent PNGs and a proof sheet.
# Windows PowerShell or PowerShell on Windows with the Bahnschrift system font.
Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = 'Stop'

function New-FittedTextPath($text, $style, $rect) {
    $family = [Drawing.FontFamily]::new('Bahnschrift')
    $path = [Drawing.Drawing2D.GraphicsPath]::new([Drawing.Drawing2D.FillMode]::Winding)
    $path.AddString($text, $family, [int]$style, 100, [Drawing.PointF]::Empty, [Drawing.StringFormat]::GenericTypographic)
    $bounds = $path.GetBounds()
    $factor = [math]::Min($rect.Width / $bounds.Width, $rect.Height / $bounds.Height)
    $transform = [Drawing.Drawing2D.Matrix]::new()
    $transform.Translate(-$bounds.X, -$bounds.Y, [Drawing.Drawing2D.MatrixOrder]::Append)
    $transform.Scale($factor, $factor, [Drawing.Drawing2D.MatrixOrder]::Append)
    $transform.Translate(($rect.X + ($rect.Width - $bounds.Width * $factor) / 2), ($rect.Y + ($rect.Height - $bounds.Height * $factor) / 2), [Drawing.Drawing2D.MatrixOrder]::Append)
    $path.Transform($transform)
    $transform.Dispose()
    $family.Dispose()
    return $path
}

function New-PathShape($ink, $path) {
    [pscustomobject]@{ Ink = $ink; Path = $path; Rect = $null }
}

function New-RectangleShape($ink, $x, $y, $width, $height) {
    [pscustomobject]@{ Ink = $ink; Path = $null; Rect = [Drawing.RectangleF]::new($x, $y, $width, $height) }
}

function Move-PathShape($shape, $x, $y) {
    $path = $shape.Path.Clone()
    $transform = [Drawing.Drawing2D.Matrix]::new()
    $transform.Translate($x, $y)
    $path.Transform($transform)
    $transform.Dispose()
    New-PathShape $shape.Ink $path
}

# Design coordinates are those of the approved 1000 × 360 px, 50 × 18 mm service plate.
$wordmark = New-PathShape 'Wordmark' (New-FittedTextPath 'catman' ([Drawing.FontStyle]::Bold) ([Drawing.RectangleF]::new(160, 80, 350, 200)))
$phrase = New-PathShape 'Lettering' (New-FittedTextPath 'all the' ([Drawing.FontStyle]::Regular) ([Drawing.RectangleF]::new(559, 146, 209, 68)))
$stripe = New-RectangleShape 'Stripe' 126 100 14 160

$wPath = [Drawing.Drawing2D.GraphicsPath]::new([Drawing.Drawing2D.FillMode]::Winding)
$wPath.AddPolygon([Drawing.PointF[]]@(
    [Drawing.PointF]::new(784, 146), [Drawing.PointF]::new(801, 214),
    [Drawing.PointF]::new(812, 214), [Drawing.PointF]::new(827, 166),
    [Drawing.PointF]::new(838, 214), [Drawing.PointF]::new(850, 214),
    [Drawing.PointF]::new(833, 146), [Drawing.PointF]::new(821, 146),
    [Drawing.PointF]::new(807, 194), [Drawing.PointF]::new(796, 146)
))
$w = New-PathShape 'Lettering' $wPath

# Exact approved bolt geometry. Scale uniformly from the squared valley anchor.
$boltScale = (68 * 1.25) / 79
$valley = [Drawing.PointF]::new(850.5, 214)
$boltPoints = [Drawing.PointF[]]@(
    [Drawing.PointF]::new(9.5, 0), [Drawing.PointF]::new(-9.5, 0),
    [Drawing.PointF]::new(9.5, -28), [Drawing.PointF]::new(-1.5, -28),
    [Drawing.PointF]::new(34.5, -79), [Drawing.PointF]::new(22.5, -41),
    [Drawing.PointF]::new(34.5, -41)
)
for ($i = 0; $i -lt $boltPoints.Length; $i++) {
    $point = $boltPoints[$i]
    $boltPoints[$i] = [Drawing.PointF]::new(($valley.X + $point.X * $boltScale), ($valley.Y + $point.Y * $boltScale))
}
$boltPath = [Drawing.Drawing2D.GraphicsPath]::new([Drawing.Drawing2D.FillMode]::Winding)
$boltPath.AddPolygon($boltPoints)
$bolt = New-PathShape 'Bolt' $boltPath

$palettes = [ordered]@{
    dark = @{ Wordmark = '#C9CBCD'; Lettering = '#BBC1C5'; Stripe = '#BC7B47'; Bolt = '#E9BC57'; Plate = '#253039' }
    light = @{ Wordmark = '#253039'; Lettering = '#394654'; Stripe = '#A65B2E'; Bolt = '#A87413'; Plate = '#EEECE7' }
}

# Stacked artwork shifts the original outlines intact, including the complete W and its bolt.
$layouts = [ordered]@{
    horizontal = @{
        Title = 'Horizontal mark'; View = [Drawing.RectangleF]::new(100, 75, 814, 210)
        Shapes = @($stripe, $wordmark, $phrase, $w, $bolt)
    }
    stacked = @{
        Title = 'Stacked mark'; View = [Drawing.RectangleF]::new(100, 68, 436, 224)
        Shapes = @(
            (New-RectangleShape 'Stripe' 126 88 14 178)
            (Move-PathShape $wordmark 0 -55)
            (Move-PathShape $phrase -399 52)
            (Move-PathShape $w -399 52)
            (Move-PathShape $bolt -399 52)
        )
    }
    wordmark = @{
        Title = 'Wordmark only'; View = [Drawing.RectangleF]::new(100, 75, 436, 210)
        Shapes = @($stripe, $wordmark)
    }
    plate = @{
        Title = '50 × 18 mm service plate'; View = [Drawing.RectangleF]::new(0, 0, 1000, 360)
        Shapes = @((New-RectangleShape 'Plate' 100 51 800 258), $stripe, $wordmark, $phrase, $w, $bolt)
    }
}

function Format-Number([single]$value) {
    $value.ToString('0.####', [Globalization.CultureInfo]::InvariantCulture)
}

function Format-Point($point) {
    "$(Format-Number $point.X) $(Format-Number $point.Y)"
}

function ConvertTo-SvgPath($path) {
    $commands = [Collections.Generic.List[string]]::new()
    $points = $path.PathPoints
    $types = $path.PathTypes
    for ($i = 0; $i -lt $points.Length; $i++) {
        # GDI+ stores cubic Bezier segments as three consecutive points. The final point carries CloseSubpath.
        switch ($types[$i] -band 7) {
            0 { $commands.Add("M $(Format-Point $points[$i])") }
            1 { $commands.Add("L $(Format-Point $points[$i])") }
            3 {
                $commands.Add("C $(Format-Point $points[$i]) $(Format-Point $points[$i+1]) $(Format-Point $points[$i+2])")
                $i += 2
            }
            default { throw "Unsupported path point type $($types[$i])" }
        }
        if ($types[$i] -band 128) { $commands.Add('Z') }
    }
    return $commands -join ' '
}

function Write-Svg($file, $layout, $palette) {
    $view = $layout.View
    $box = "$(Format-Number $view.X) $(Format-Number $view.Y) $(Format-Number $view.Width) $(Format-Number $view.Height)"
    $lines = [Collections.Generic.List[string]]::new()
    $lines.Add('<svg xmlns="http://www.w3.org/2000/svg" width="' + $view.Width + '" height="' + $view.Height + '" viewBox="' + $box + '" role="img">')
    $lines.Add('  <title>Catman ' + $layout.Title + '</title>')
    foreach ($shape in $layout.Shapes) {
        $fill = $palette[$shape.Ink]
        if ($null -ne $shape.Rect) {
            $rect = $shape.Rect
            $lines.Add('  <rect x="' + (Format-Number $rect.X) + '" y="' + (Format-Number $rect.Y) + '" width="' + (Format-Number $rect.Width) + '" height="' + (Format-Number $rect.Height) + '" fill="' + $fill + '"/>')
        } else {
            $lines.Add('  <path fill="' + $fill + '" fill-rule="nonzero" d="' + (ConvertTo-SvgPath $shape.Path) + '"/>')
        }
    }
    $lines.Add('</svg>')
    [IO.File]::WriteAllLines($file, $lines, [Text.UTF8Encoding]::new($false))
}

function Write-Png($file, $layout, $palette, $scale) {
    $view = $layout.View
    $image = [Drawing.Bitmap]::new([int]($view.Width * $scale), [int]($view.Height * $scale), [Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [Drawing.Graphics]::FromImage($image)
    $graphics.Clear([Drawing.Color]::Transparent)
    $graphics.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $transform = [Drawing.Drawing2D.Matrix]::new($scale, 0, 0, $scale, -$view.X * $scale, -$view.Y * $scale)
    $graphics.Transform = $transform
    foreach ($shape in $layout.Shapes) {
        $brush = [Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml($palette[$shape.Ink]))
        if ($null -ne $shape.Rect) {
            $graphics.FillRectangle($brush, $shape.Rect)
        } else {
            $graphics.FillPath($brush, $shape.Path)
        }
        $brush.Dispose()
    }
    $graphics.Dispose()
    $transform.Dispose()
    $image.Save($file, [Drawing.Imaging.ImageFormat]::Png)
    $image.Dispose()
}

foreach ($layoutKey in $layouts.Keys) {
    foreach ($paletteKey in $palettes.Keys) {
        $stem = Join-Path $PSScriptRoot "$layoutKey-$paletteKey"
        Write-Svg "$stem.svg" $layouts[$layoutKey] $palettes[$paletteKey]
        Write-Png "$stem.png" $layouts[$layoutKey] $palettes[$paletteKey] 3
    }
}
Write-Png (Join-Path $PSScriptRoot 'plate-dark-original.png') $layouts.plate $palettes.dark 1

# A contact sheet composites the transparent production PNGs over typical housing colours.
$image = [Drawing.Bitmap]::new(2400, 1800)
$graphics = [Drawing.Graphics]::FromImage($image)
$graphics.Clear([Drawing.ColorTranslator]::FromHtml('#101922'))
$graphics.TextRenderingHint = [Drawing.Text.TextRenderingHint]::AntiAliasGridFit
$graphics.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic

function Write-Label($text, $x, $y, $size, $colour = '#E5E9EC') {
    $font = [Drawing.Font]::new('Bahnschrift', [single]$size, [Drawing.GraphicsUnit]::Pixel)
    $brush = [Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml($colour))
    $graphics.DrawString($text, $font, $brush, [single]$x, [single]$y)
    $brush.Dispose()
    $font.Dispose()
}

function Write-ArtPanel($file, $x, $y, $width, $height, $background) {
    $brush = [Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml($background))
    $graphics.FillRectangle($brush, $x, $y, $width, $height)
    $brush.Dispose()
    $art = [Drawing.Image]::FromFile($file)
    $factor = [math]::Min(($width - 80) / $art.Width, ($height - 28) / $art.Height)
    $w = $art.Width * $factor
    $h = $art.Height * $factor
    $graphics.DrawImage($art, [Drawing.RectangleF]::new(($x + ($width - $w) / 2), ($y + ($height - $h) / 2), $w, $h))
    $art.Dispose()
}

Write-Label 'CATMAN' 48 25 24 '#D9A16D'
Write-Label 'Electric-part markings' 44 60 60
Write-Label 'Dark housings' 48 135 33
Write-Label 'Light housings' 1220 135 33
$row = 0
foreach ($layoutKey in $layouts.Keys) {
    $y = 222 + $row * 386
    Write-Label $layouts[$layoutKey].Title 48 ($y - 42) 28 '#9BAAB6'
    Write-ArtPanel (Join-Path $PSScriptRoot "$layoutKey-dark.png") 48 $y 1132 324 '#19232B'
    Write-ArtPanel (Join-Path $PSScriptRoot "$layoutKey-light.png") 1220 $y 1132 324 '#F5F4EF'
    $row++
}
Write-Label 'Outlined SVG originals and transparent, 3× PNG masters' 48 1740 26 '#9BAAB6'
$graphics.Dispose()
$image.Save((Join-Path $PSScriptRoot 'contact-sheet.png'), [Drawing.Imaging.ImageFormat]::Png)
$image.Dispose()

foreach ($shape in $layouts.stacked.Shapes) {
    if ($shape.Path) { $shape.Path.Dispose() }
}
foreach ($shape in @($wordmark, $phrase, $w, $bolt)) { $shape.Path.Dispose() }
