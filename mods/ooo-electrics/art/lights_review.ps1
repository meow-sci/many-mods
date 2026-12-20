# Render the saved lights with Blender, then assemble the three proof sheets with Windows GDI+.
param([switch]$LayoutOnly, [switch]$ComparisonOnly)
$ErrorActionPreference = 'Stop'
if (-not $LayoutOnly) {
    $blender = if ($env:BLENDER) { $env:BLENDER } else { 'C:\Program Files\Blender Foundation\Blender 5.3\blender.exe' }
    $options = if ($ComparisonOnly) { @('--', '--comparison-only') } else { @() }
    & $blender --background --factory-startup --python-exit-code 1 --python (Join-Path $PSScriptRoot 'lights_review.py') @options
    if ($LASTEXITCODE -ne 0) { throw 'Could not render the lights.' }
}
Add-Type -AssemblyName System.Drawing
$dir=Join-Path $PSScriptRoot 'out/review'
function Draw-Label($text, $x, $y, $size, $color, $font='Bahnschrift', [switch]$Right) {
    $f = [Drawing.Font]::new($font,[single]$size,[Drawing.FontStyle]::Regular,[Drawing.GraphicsUnit]::Pixel)
    $brush=[Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml($color))
    if ($Right) { $x -= $g.MeasureString($text,$f).Width }
    $g.DrawString($text,$f,$brush,[single]$x,[single]$y)
    $f.Dispose()
    $brush.Dispose()
}
$original=@(
    @('Amber', 'Marker strips', '500 mm    /    2 W each', 'A / B'),
    @('Flood', 'Flood bar', '450 mm    /    20 W', 'C'),
    @('Twin', 'Twin headlight bar', '360 mm    /    14 W', 'D'),
    @('Pod', 'Spotlight', '120 mm    /    7 W', 'E')
)
$compact=@(
    @('ButtonAmber', 'Marker LEDs', '108 mm    /    0.6 W each', 'F / G'),
    @('FloodS', 'Short flood bar', '250 mm    /    10 W', 'H'),
    @('StripS', 'Short LED strip', '120 mm    /    2 W', 'I'),
    @('StripL', 'Long LED strip', '400 mm    /    6 W', 'J')
)
$modeIndex=0
$sheets = @('day','rear','lit','mini-day','mini-rear','mini-lit','family')
if ($ComparisonOnly) { $sheets = @() }
foreach($sheet in $sheets) {
    $modeIndex+=1
    $family=$sheet -eq 'family'
    $mini=$sheet.StartsWith('mini-')
    $mode=if($family){'lit'}else{$sheet.Split('-')[-1]}
    $panels=if ($family) { $original+$compact } elseif ($mini) { $compact } else { $original }
    $footer=1300 + ($panels.Count - 4) * 273
    $dark=($mode -eq 'lit')
    $ink=if($dark){'#EFEFEB'}else{'#17222C'}
    $dimmer=if($dark){'#9FAFB9'}else{'#586773'}
    $accent=if($dark){'#F89E53'}else{'#B04E1C'}
    $bg=if($dark){'#0F161E'}else{'#F2F2EF'}
    $bmp=[Drawing.Bitmap]::new(2048,($footer+10))
    $g=[Drawing.Graphics]::FromImage($bmp)
    $g.Clear([Drawing.ColorTranslator]::FromHtml($bg))
    $g.InterpolationMode=[Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.TextRenderingHint=[Drawing.Text.TextRenderingHint]::AntiAliasGridFit
    $g.SmoothingMode=[Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $heading=@{day='Optics and finish';rear='Mounts and cooling';lit='Emissive masks'}[$mode]
    if ($mini) { $heading=@{day='Compact lights';rear='Profiles and mounting';lit='Compact lights'}[$mode] }
    if ($family) { $heading='Out of Power Systems' }
    $overline=if($family){'TEN PARTS   /   0.6 TO 20 W'}else{"OUT OF POWER SYSTEMS   /   0$modeIndex"}
    Draw-Label $overline 47 32 24 $accent 'Consolas'
    Draw-Label $heading 43 65 56 $ink
    $study=@{day='Daylight   /   lamps off';rear='24° elevation   /   fixed markers';lit='Low light   /   simulated white emission'}[$mode]
    Draw-Label $study 1998 88 27 $dimmer -Right
    for ($i=0; $i -lt $panels.Count; $i++) {
        $p=$panels[$i]
        $x=48+($i%2)*988
        $y=158+[math]::Floor($i/2)*546
        $im=[Drawing.Image]::FromFile((Join-Path $dir "Light$($p[0])-$mode.png"))
        $g.DrawImage($im,[Drawing.Rectangle]::new($x,$y,964,432))
        $im.Dispose()
        $code=$p[3]
        Draw-Label $code ($x-3) ($y+453) 27 $accent 'Consolas'
        $inset=if($code.Length -gt 1){94}else{39}
        Draw-Label $p[1] ($x+$inset) ($y+448) 34 $ink
        Draw-Label $p[2] ($x+964) ($y+456) 25 $dimmer -Right
    }
    $pen=[Drawing.Pen]::new([Drawing.ColorTranslator]::FromHtml($dimmer),1)
    $g.DrawLine($pen,48,($footer-78),2000,($footer-78))
    $pen.Dispose()
    Draw-Label 'BLENDER   /   STUDIO RENDERS' 46 ($footer-51) 20 $dimmer 'Consolas'
    Draw-Label 'Views scaled individually' 1998 ($footer-54) 22 $dimmer -Right
    $bmp.Save((Join-Path $dir "ooo-electrics-$sheet.png"),[Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose()
    $bmp.Dispose()
}

# comparison.png is an orthographic render at 2.2 pixels/mm. Do not stretch the image or the ruler.
$bmp = [Drawing.Bitmap]::new(2048,1050)
$g = [Drawing.Graphics]::FromImage($bmp)
$g.Clear([Drawing.ColorTranslator]::FromHtml('#0F161E'))
$g.TextRenderingHint = [Drawing.Text.TextRenderingHint]::AntiAliasGridFit
$g.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
$im = [Drawing.Image]::FromFile((Join-Path $dir 'comparison.png'))
$g.DrawImage($im,[Drawing.Rectangle]::new(0,138,2048,840))
$im.Dispose()
$warm = '#F89E53'
$white = '#EFEFEB'
$line = [Drawing.Pen]::new([Drawing.ColorTranslator]::FromHtml('#91A6B4'), 1.5)
$tick = [Drawing.Pen]::new([Drawing.ColorTranslator]::FromHtml($warm), 2)
Draw-Label 'OUT OF POWER SYSTEMS   /   SCALE' 54 24 23 $warm 'Consolas'
Draw-Label 'Relative size' 50 53 54 $white
Draw-Label '100 mm' 1710 64 27 $white -Right
$g.DrawLine($line,1750,88,1970,88)
for ($i=0; $i -le 10; $i++) {
    $height = if ($i%5 -eq 0) { 14 } else { 7 }
    $x = 1750+22*$i
    $g.DrawLine($tick,$x,(88-$height),$x,(88+$height))
}
function Draw-Span($centre, $y, $span) {
    $left = $centre - $span/2
    $right = $centre + $span/2
    $g.DrawLine($line,$left,$y,$right,$y)
    foreach ($x in $left,$right) { $g.DrawLine($tick,$x,($y-10),$x,($y+10)) }
}
function Draw-Dimension($code,$width,$centre,$y,$span) {
    if ($code -eq 'F + G') {
        Draw-Span 1649 $y $span
        Draw-Span 1908 $y $span
    } else {
        Draw-Span $centre $y $span
    }
    $f = [Drawing.Font]::new('Bahnschrift',28,[Drawing.GraphicsUnit]::Pixel)
    $label = "$code    /    $width"
    $labelWidth = $g.MeasureString($label,$f).Width
    $f.Dispose()
    Draw-Label $label ($centre-$labelWidth/2) ($y+16) 28 $white
}
Draw-Dimension 'J' '400 mm' 606 411 880
Draw-Dimension 'I' '120 mm' 1343 411 264
Draw-Dimension 'F + G' 'Ø108 mm' 1779 475 237.6
Draw-Dimension 'C' '450 mm' 606 563 990
Draw-Dimension 'H' '250 mm' 1563 563 550
Draw-Label 'BLENDER   /   ORTHOGRAPHIC VIEW' 50 1000 20 '#9FAFB9' 'Consolas'
Draw-Label 'All six parts at the same scale' 1990 998 22 '#9FAFB9' -Right
$line.Dispose()
$tick.Dispose()
$bmp.Save((Join-Path $dir 'ooo-electrics-scale.png'),[Drawing.Imaging.ImageFormat]::Png)
$g.Dispose()
$bmp.Dispose()
