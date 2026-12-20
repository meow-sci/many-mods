# KSA-style Blender proofs for the current light assemblies.
param([switch]$LayoutOnly)
$ErrorActionPreference = 'Stop'
$blender = if ($env:BLENDER) { $env:BLENDER } else { 'C:\Program Files\Blender Foundation\Blender 5.3\blender.exe' }
$showcase = (Resolve-Path (Join-Path $PSScriptRoot '../../../tools/modeling/showcase.py')).Path
$options = if ($LayoutOnly) { @('--sheets-only') } else { @() }
& $blender --background --factory-startup --python-exit-code 1 --python $showcase -- (Join-Path $PSScriptRoot 'showcase.json') --output (Join-Path $PSScriptRoot 'out/showcase') @options
if ($LASTEXITCODE -ne 0) { throw 'Could not render the lights.' }
