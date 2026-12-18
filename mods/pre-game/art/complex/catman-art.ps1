# The approved rover lights wordmark, adapted to a generic weathered industrial maker plate.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$scale = 3
$image = [Drawing.Bitmap]::new(768,768)
$g = [Drawing.Graphics]::FromImage($image)
$g.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
$g.Clear([Drawing.ColorTranslator]::FromHtml('#253039'))
$g.ScaleTransform($scale,$scale)

function Fill($colour,$x,$y,$w,$h) {
    $brush = [Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml($colour))
    $g.FillRectangle($brush,[single]$x,[single]$y,[single]$w,[single]$h)
    $brush.Dispose()
}

# Physical face is about 3.1:1, with a thin metal border and the same muted amber line as the lights.
Fill '#929A9A' 4 4 248 80
Fill '#2D353B' 6 6 244 76
Fill '#151F25' 8 8 240 72
Fill '#B87C49' 22 22 4 44
$family = [Drawing.FontFamily]::new('Bahnschrift')
$path = [Drawing.Drawing2D.GraphicsPath]::new([Drawing.Drawing2D.FillMode]::Winding)
$path.AddString('catman',$family,[int][Drawing.FontStyle]::Bold,100,[Drawing.PointF]::Empty,[Drawing.StringFormat]::GenericTypographic)
$bounds = $path.GetBounds()
$factor = [math]::Min(178/$bounds.Width,37/$bounds.Height)
$matrix = [Drawing.Drawing2D.Matrix]::new()
$matrix.Translate(-$bounds.X,-$bounds.Y,[Drawing.Drawing2D.MatrixOrder]::Append)
$matrix.Scale($factor,$factor,[Drawing.Drawing2D.MatrixOrder]::Append)
$matrix.Translate(33+(178-$bounds.Width*$factor)/2,24+(37-$bounds.Height*$factor)/2,[Drawing.Drawing2D.MatrixOrder]::Append)
$path.Transform($matrix)
$brush = [Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#C9CBCD'))
$g.FillPath($brush,$path)
$brush.Dispose(); $matrix.Dispose(); $path.Dispose(); $family.Dispose()
foreach ($x in 13,243) {
    $brush = [Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#929B9F'))
    $g.FillEllipse($brush,[single]($x-2.5),41,5,5)
    $brush.Dispose()
}
# Localised wear on the enamel and border, with a restrained patina over the print.
$random = [Random]::new(3917)
for ($i=0;$i -lt 140;$i++) {
    $x=$random.Next(7,249); $y=$random.Next(8,78)
    $alpha=$random.Next(12,73)
    $brush=[Drawing.SolidBrush]::new([Drawing.Color]::FromArgb($alpha,126,130,130))
    $g.FillRectangle($brush,[single]$x,[single]$y,[single]($random.NextDouble()*1.5+.25),[single]($random.NextDouble()*.6+.25))
    $brush.Dispose()
}
$g.Dispose()
$output=[Drawing.Bitmap]::new(256,256,[Drawing.Imaging.PixelFormat]::Format24bppRgb)
$down=[Drawing.Graphics]::FromImage($output)
$down.InterpolationMode=[Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
$down.DrawImage($image,[Drawing.Rectangle]::new(0,0,256,256))
$down.Dispose(); $image.Dispose()
$output.Save((Join-Path $PSScriptRoot '../textures/Complex_Catman_Diffuse.png'),[Drawing.Imaging.ImageFormat]::Png)
$output.Dispose()
