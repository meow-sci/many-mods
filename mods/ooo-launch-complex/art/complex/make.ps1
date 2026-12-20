<#
.SYNOPSIS
  Builds the launch complex from the scripts in art/complex/: model, surfaces, export, check, preview.
.DESCRIPTION
  model    runs m_<module>.py through kit.py into out/<module>.blend (site metres, as built)
  surfaces writes the materials (assets/PreGameComplex_Materials.xml) and any missing texture (flat 64 px placeholders
           until surfaces/*.py exist; -Force rewrites them)
  export   writes assets/Meshes/Complex/<Module>.glb, assets/PreGameComplex_<Module>.xml, art/complex/scene/<module>.json,
           out/<module>.check.json and merges complex/game/Content/scene.json
  textures compresses changed PNG masters (art/textures) into assets/Textures/*.ktx2 (basis.py --all)
  check    check.py over the modules given (budgets, closed shells, colliders) and always the walks and the craft's room
  preview  preview.py: every fixed view in daylight and a sheet (out/previews/sheet-day.png); -Night adds the night views
-Module limits model and export to some modules (the merge and the walks always take every exported module). BLENDER names
the executable (default 5.3).
.EXAMPLE
  ./make.ps1                                   # everything
  ./make.ps1 -Module admin                     # rebuild Mission Control, export, check, preview
  ./make.ps1 -Module vab -Stage model,export
  ./make.ps1 -Stage preview -Views aerial,reception
#>
param(
  [string[]]$Module = @(),
  [ValidateSet('all', 'model', 'surfaces', 'export', 'textures', 'check', 'preview')][string[]]$Stage = @('all'),
  [string]$Views = '',
  [switch]$Night,
  [switch]$Force
)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$B = if ($env:BLENDER) { $env:BLENDER } else { 'C:\Program Files\Blender Foundation\Blender 5.3\blender.exe' }
$PY = Join-Path (Split-Path $B) '5.3\python\bin\python.exe'
if (-not (Test-Path $PY)) { $PY = (Get-ChildItem (Split-Path $B) -Recurse -Filter python.exe | Select-Object -First 1).FullName }
$all = @('shells', 'vab', 'railway', 'pad', 'admin', 'science', 'crew', 'grounds', 'dish', 'cart', 'proving', 'engines', 'mcdeans', 'catman', 'roverlab') | Where-Object { Test-Path "m_$_.py" }   # modules not started yet are left out
$mods = if ($Module.Count) { $Module } else { $all }
$run = { param($s) $Stage -contains 'all' -or $Stage -contains $s }

function Invoke-Blender([string[]]$BlenderArgs) {
  # Blender's warnings go to stderr, which Windows PowerShell would raise as errors under 'Stop'.
  $ErrorActionPreference = 'Continue'
  & $B --background --factory-startup --python-exit-code 1 @BlenderArgs 2>&1 | ForEach-Object { "$_" } |
    Where-Object { $_ -match '^(BUILT|DOME|EXPORT|XML|FRAGMENT|SCENE|WARN|PREVIEW|RENDER|SHEET)|Error:.*(?<!Shadow buffer.*)$|Traceback|^  File' }
  if ($LASTEXITCODE -ne 0) { throw "blender failed: $BlenderArgs" }
}

$t0 = Get-Date
if (& $run 'surfaces') {
  $env:PYTHONIOENCODING = 'utf-8'
  if ($Force) { & $PY materials.py --force } else { & $PY materials.py }
  if ($LASTEXITCODE -ne 0) { throw 'materials.py failed' }
  & ./catman-art.ps1
  & ./roverlab-art.ps1
}
if (& $run 'model') {
  foreach ($m in $mods) { Invoke-Blender @('--python', 'kit.py', '--', '--module', $m) }
}
if (& $run 'export') {
  foreach ($m in $mods) { Invoke-Blender @("out/$m.blend", '--python', 'export.py') }
}
if (& $run 'textures') {
  & $PY basis.py --all
  if ($LASTEXITCODE -ne 0) { throw 'basis.py failed' }
  if ($mods -contains 'cart') {
    $previous = $env:KSA_ROVER_ART_ROOT
    try {
      $env:KSA_ROVER_ART_ROOT = (Resolve-Path '../../../ooo-rovers/art').Path
      & $PY basis.py --all
      if ($LASTEXITCODE -ne 0) { throw 'OutOfOptions texture encode failed' }
    } finally {
      $env:KSA_ROVER_ART_ROOT = $previous
    }
  }
}
if (& $run 'check') {
  $ca = @()
  if ($Module.Count -eq 1) { $ca = @('--module', $Module[0]) }
  & $PY check.py @ca
  if ($LASTEXITCODE -ne 0) { throw 'check.py found problems' }
}
if (& $run 'preview') {
  $pa = @('--python', 'preview.py', '--', '--sheet', 'sheet-day')
  if ($Views) { $pa += @('--views', $Views) }
  Invoke-Blender $pa
  if ($Night) {
    $na = @('--python', 'preview.py', '--', '--night', '--sheet', 'sheet-night', '--views', $(if ($Views) { $Views } else { 'aerial,mission-control,pad,plaza' }))
    Invoke-Blender $na
  }
}
'make: done in {0:n0} s' -f ((Get-Date) - $t0).TotalSeconds
