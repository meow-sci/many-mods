# One opaque sheet for the gantry and three enamel exhibit plates. See materials._cells.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$image = [Drawing.Bitmap]::new(512, 512, [Drawing.Imaging.PixelFormat]::Format24bppRgb)
$g = [Drawing.Graphics]::FromImage($image)
$g.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
$g.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
$g.TextRenderingHint = [Drawing.Text.TextRenderingHint]::AntiAliasGridFit
$g.Clear([Drawing.ColorTranslator]::FromHtml('#253039'))
$mark = [Drawing.Image]::FromFile((Join-Path $PSScriptRoot '../../../../branding/catman/horizontal-dark.png'))
$g.DrawImage($mark, [Drawing.Rectangle]::new(0, 4, 512, 132))
$mark.Dispose()

function New-SignBrush($hex) { [Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml($hex)) }
function New-SignFont($size, $weight) {
    [Drawing.Font]::new('Bahnschrift', $size, [Drawing.FontStyle]$weight, [Drawing.GraphicsUnit]::Pixel)
}
$copper = New-SignBrush '#BC7B47'
$gold = New-SignBrush '#E9BC57'
$white = New-SignBrush '#F3F1E9'
$silver = New-SignBrush '#BBC1C5'
$number = New-SignFont 60 Bold
$title = New-SignFont 43 Bold
$detail = New-SignFont 27 Regular
function Add-ExhibitPlate($index, $heading, $caption) {
    $top = 140 + 124 * ($index - 1)
    $g.FillRectangle($copper, 111, ($top + 23), 5, 78)
    $g.DrawString("0$index", $number, $gold, 15, ($top + 27))
    $g.DrawString($heading, $title, $white, 130, ($top + 16))
    $g.DrawString($caption, $detail, $silver, 133, ($top + 69))
}
Add-ExhibitPlate 1 'CHEVRON WHEEL' '0.50 m   /   24 GROUSERS'
Add-ExhibitPlate 2 'SUSPENSION' 'LONG-TRAVEL CORNER XL'
Add-ExhibitPlate 3 'ROVER CORE' 'AVIONICS   /   20 W'
# The same sheet supplies diffuse and backlighting. Compensate for KSA's 1.25 emissive gain.
$tint = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(51, 0, 0, 0))
$g.FillRectangle($tint, 0, 0, 512, 512)
foreach ($resource in $copper, $gold, $white, $silver, $number, $title, $detail, $tint, $g) { $resource.Dispose() }
$image.Save((Join-Path $PSScriptRoot '../textures/Complex_RoverLab_Diffuse.png'), [Drawing.Imaging.ImageFormat]::Png)
$image.Dispose()
