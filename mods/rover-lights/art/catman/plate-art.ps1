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

foreach ($wattage in @('20W','10W','7W')) {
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
    Draw-FittedText $graphics 'catman' 'Bahnschrift' ([Drawing.FontStyle]::Bold) ([Drawing.RectangleF]::new(160, 80, 510, 200)) '#C9CBCD'
    Draw-FittedText $graphics $wattage 'Bahnschrift' ([Drawing.FontStyle]::Regular) ([Drawing.RectangleF]::new(706, 109, 169, 142)) '#A5ADB1'
    $graphics.Dispose()
    $image.Save((Join-Path $PSScriptRoot "plate-$wattage.png"), [Drawing.Imaging.ImageFormat]::Png)
    $image.Dispose()
}
