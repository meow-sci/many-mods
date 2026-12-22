<#
.SYNOPSIS
  Builds the rover models from the scripts in art/: model, bake, export, textures, check, preview.
.DESCRIPTION
  Parts with a "model" entry in dims.json are built by that family module (wheels.py, ...) into out/<Name>.blend and
  baked; a part marked "kept" is exported from its own art/<Name>.blend, which its own script builds and bakes (the Baja
  trucks and rally lamps: docs/rovers/baja-trucks.md); every other part comes from the block-out (out/blockout.blend) with
  flat textures. -Part limits the run to
  some parts, -Stage to one stage. BLENDER names the executable (default 5.3).
.EXAMPLE
  ./make.ps1                                  # everything
  ./make.ps1 -Part WheelChevron -Stage preview
#>
param(
  [string[]]$Part = @(),
  [ValidateSet('all', 'model', 'bake', 'export', 'textures', 'check', 'preview', 'keep', 'blueprints')][string]$Stage = 'all',
  [int]$Samples = 64,
  # Finished parts are judged in the game's own light ('game': black space, sun, the planet's light from below; see
  # docs/rovers/art.md, "Metal in the game's light"); 'daylight' is a bright sun and sky, 'studio' the older dim light.
  [ValidateSet('game', 'daylight', 'studio')][string]$Light = 'game'
)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$B = if ($env:BLENDER) { $env:BLENDER } else { 'C:\Program Files\Blender Foundation\Blender 5.3\blender.exe' }
$PY = Join-Path (Split-Path $B) '5.3\python\bin\python.exe'
if (-not (Test-Path $PY)) { $PY = (Get-ChildItem (Split-Path $B) -Recurse -Filter python.exe | Select-Object -First 1).FullName }

function Invoke-Blender([string[]]$BlenderArgs) {
  # Blender's warnings go to stderr, which Windows PowerShell would raise as errors under 'Stop'.
  $ErrorActionPreference = 'Continue'
  & $B --background --factory-startup --python-exit-code 1 @BlenderArgs 2>&1 | ForEach-Object { "$_" } | Where-Object { $_ -match '^(BLOCKOUT|BUILT|BAKE|EXPORT|VIEW|SHEET|SAVED|FLAT|INSTALLED|WARN)|Error|Traceback' }
  if ($LASTEXITCODE -ne 0) { throw "blender failed: $BlenderArgs" }
}

$dims = Get-Content dims.json -Raw | ConvertFrom-Json
$all = $dims.parts.PSObject.Properties.Name
$parts = if ($Part.Count) { $Part } else { $all }
$modular = @($parts | Where-Object { $dims.parts.$_.modular })
$finished = @($parts | Where-Object { $dims.parts.$_.model -and -not $dims.parts.$_.modular })
$kept = @($parts | Where-Object { $dims.parts.$_.kept })
$blocked = @($parts | Where-Object { -not $dims.parts.$_.model -and -not $dims.parts.$_.kept })
$run = { param($s) $Stage -eq 'all' -or $Stage -eq $s }
$t0 = Get-Date

if (& $run 'model') {
  if ($modular.Count) { Write-Host 'Modular assemblies use the editable Library.blend and linked assembly files.' }
  if ($blocked.Count) { Invoke-Blender @('--python', 'blockout.py', '--', '--parts', ($blocked -join ',')) }
  foreach ($p in $finished) { Invoke-Blender @('--python', "$($dims.parts.$p.model).py", '--', '--part', $p) }
}
if (& $run 'bake') {
  & $PY textures.py
  # Parts that share a texture set bake together once (bake.py brings in the set's other parts).
  $baked = @{}
  foreach ($p in $finished) {
    $q = $dims.parts.$p
    $set = if ($q.mirrorOf) { $dims.parts.($q.mirrorOf).set } else { $q.set }
    if ($baked[$set]) { continue }
    $baked[$set] = $true
    Invoke-Blender @("out/$p.blend", '--python', 'bake.py', '--', '--samples', $Samples)
  }
}
if (& $run 'export') {
  if ($blocked.Count) { Invoke-Blender @('out/blockout.blend', '--python', 'export.py', '--', '--parts', ($blocked -join ',')) }
  foreach ($p in $finished) { Invoke-Blender @("out/$p.blend", '--python', 'export.py', '--', '--parts', $p) }
  foreach ($p in $kept) { Invoke-Blender @("$p.blend", '--python', 'export.py', '--', '--parts', $p) }
  Invoke-Blender @('--python', '../../../tools/modeling/export_parts.py', '--', '--source', 'Parts.source.xml', '--output', '../assets', '--xml-name', 'OutOfOptionsRovers.xml')
}
if (& $run 'textures') {
  $previous = $env:KSA_ROVER_ART_ROOT
  try {
    $env:KSA_ROVER_ART_ROOT = $PSScriptRoot
    & $PY '../../ooo-launch-complex/art/complex/basis.py' --all
    if ($LASTEXITCODE -ne 0) { throw 'basis.py failed' }
  }
  finally {
    $env:KSA_ROVER_ART_ROOT = $previous
  }
}
if (& $run 'keep') {
  # The kept .blend files: the block-out, and each finished part wearing its installed textures.
  if ($blocked.Count -and -not $Part.Count) { Copy-Item out/blockout.blend blockout.blend }
  foreach ($p in $finished) { Invoke-Blender @("out/$p.blend", '--python', 'keep.py') }
}
if (& $run 'check') {
  Invoke-Blender @('--python', '../../../tools/modeling/export_parts.py', '--', '--source', 'Parts.source.xml', '--output', '../assets', '--xml-name', 'OutOfOptionsRovers.xml', '--check')
  & $PY check.py
  if ($LASTEXITCODE -ne 0) { throw 'check.py failed' }
}
if (& $run 'preview') {
  if ($blocked.Count) { Invoke-Blender @('out/blockout.blend', '--python', 'preview.py', '--', '--parts', ($blocked -join ','), '--res', '400', '--samples', '8', '--sheet', 'blockout') }
  foreach ($p in $finished + $kept) { Invoke-Blender @("$p.blend", '--python', 'preview.py', '--', '--parts', $p, '--views', 'quarter,side,inside,low,tread', '--sheet', $p, '--light', $Light, '--out', (Join-Path $PSScriptRoot 'out\previews')) }
  if ($modular.Count) {
    Invoke-Blender (@('--python', '../../../tools/modeling/showcase.py', '--', 'showcase.json', '--output', 'out/showcase', '--parts') + $modular + @('--profiles', 'studio', '--views', 'three-quarter', 'rear'))
  }
}
if (& $run 'blueprints') {
  Invoke-Blender @('--python', '../../../tools/modeling/blueprints.py', '--', 'blueprints.json')
}
Write-Host ("done in {0:n0} s" -f ((Get-Date) - $t0).TotalSeconds)
