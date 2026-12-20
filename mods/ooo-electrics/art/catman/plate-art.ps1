Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = 'Stop'

function Draw-FittedText($graphics, $word, $familyName, $style, $rect, $colour) {
    $family = [Drawing.FontFamily]::new($familyName)
    $path = [Drawing.Drawing2D.GraphicsPath]::new([Drawing.Drawing2D.FillMode]::Winding)
    $path.AddString($word, $family, [int]$style, 100, [Drawing.PointF]::Empty, [Drawing.StringFormat]::GenericTypographic)
    $bounds = $path.GetBounds()
    $factor = [math]::Min($rect.Width/$bounds.Width, $rect.Height/$bounds.Height)
    $transform = [Drawing.Drawing2D.Matrix]::new()
    $transform.Translate(-$bounds.X, -$bounds.Y, [Drawing.Drawing2D.MatrixOrder]::Append)
    $transform.Scale($factor, $factor, [Drawing.Drawing2D.MatrixOrder]::Append)
    $transform.Translate(($rect.X+($rect.Width-$bounds.Width*$factor)/2), ($rect.Y+($rect.Height-$bounds.Height*$factor)/2), [Drawing.Drawing2D.MatrixOrder]::Append)
    $path.Transform($transform)
    $brush = [Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml($colour))
    $graphics.FillPath($brush, $path)
    $brush.Dispose(); $transform.Dispose(); $path.Dispose(); $family.Dispose()
}

# 50 x 18 mm, 20 px per mm. The transparent outer ring preserves the original border and hardware.
$image = [Drawing.Bitmap]::new(1000,360,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
$graphics = [Drawing.Graphics]::FromImage($image)
$graphics.Clear([Drawing.Color]::Transparent)
$graphics.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
$dark = [Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#253039'))
$graphics.FillRectangle($dark, 100, 51, 800, 258)
$dark.Dispose()
$accent = [Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#BC7B47'))
$graphics.FillRectangle($accent, 126, 100, 14, 160)
$accent.Dispose()

Draw-FittedText $graphics 'catman' 'Bahnschrift' ([Drawing.FontStyle]::Bold) ([Drawing.RectangleF]::new(160, 80, 350, 200)) '#C9CBCD'
Draw-FittedText $graphics 'all the' 'Bahnschrift' ([Drawing.FontStyle]::Regular) ([Drawing.RectangleF]::new(559, 146, 209, 68)) '#BBC1C5'

# Three normal diagonals of the W meet a yellow bolt in place of the final rising stroke.
$silver = [Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#BBC1C5'))
$graphics.FillPolygon($silver, [Drawing.PointF[]]@(
    [Drawing.PointF]::new(784, 146), [Drawing.PointF]::new(801, 214),
    [Drawing.PointF]::new(812, 214), [Drawing.PointF]::new(827, 166),
    [Drawing.PointF]::new(838, 214), [Drawing.PointF]::new(850, 214),
    [Drawing.PointF]::new(833, 146), [Drawing.PointF]::new(821, 146),
    [Drawing.PointF]::new(807, 194), [Drawing.PointF]::new(796, 146)
))
$silver.Dispose()

# Scale the complete bolt uniformly from its squared base at the W valley. The point extends
# 25 percent above the 68 px cap height without changing the bolt's aspect ratio.
$bolt = [Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#E9BC57'))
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
$graphics.FillPolygon($bolt, $boltPoints)
$bolt.Dispose()
$graphics.Dispose()
$image.Save((Join-Path $PSScriptRoot 'plate-all-the-w.png'), [Drawing.Imaging.ImageFormat]::Png)
$image.Dispose()
