# Rebuild a full atlas at a time so no saved mesh is left pointing at the previous UV layout.
# Example: ./make.ps1 -Atlas LightsMini -Samples 32
param(
    [ValidateSet('Lights', 'LightsMini')] [string[]]$Atlas = @('Lights', 'LightsMini'),
    [ValidateSet('all','model','bake','export','keep','encode','check','review')] [string]$Stage = 'all',
    [int]$Samples = 32
)
$ErrorActionPreference = 'Stop'
$shared = (Resolve-Path (Join-Path $PSScriptRoot '../../ooo-rovers/art')).Path
$encoder = (Resolve-Path (Join-Path $PSScriptRoot '../../ooo-launch-complex/art/complex/basis.py')).Path
$blender = if ($env:BLENDER) { $env:BLENDER } else { 'C:\Program Files\Blender Foundation\Blender 5.3\blender.exe' }
$python = Join-Path (Split-Path $blender) '5.3/python/bin/python.exe'
if (-not (Test-Path $python)) {
    $python = (Get-ChildItem (Split-Path $blender) -Recurse -Filter python.exe | Select-Object -First 1).FullName
}

function Invoke-LightBlender([string[]]$Arguments) {
    & $blender --background --factory-startup --python-exit-code 1 @Arguments
    if ($LASTEXITCODE -ne 0) { throw "Blender failed: $Arguments" }
}

function Invoke-LightPython([string[]]$Arguments) {
    & $python @Arguments
    if ($LASTEXITCODE -ne 0) { throw "Python failed: $Arguments" }
}

$previous = $env:KSA_ROVER_ART_ROOT
Push-Location $PSScriptRoot
try {
    $env:KSA_ROVER_ART_ROOT = $PSScriptRoot
    $parts = (Get-Content dims.json -Raw | ConvertFrom-Json).parts
    $run = { param($s) $Stage -eq 'all' -or $Stage -eq $s }
    foreach ($set in $Atlas) {
        $names = @($parts.PSObject.Properties.Name | Where-Object { $parts.$_.set -eq $set })
        if (-not $names.Count) { throw "No models in $set" }
        $first = $names[0]
        if (& $run 'model') {
            Invoke-LightBlender @('--python', 'lights.py', '--', '--part', $first)
        }
        if (& $run 'bake') {
            Invoke-LightBlender @("out/$first.blend", '--python', "$shared/bake.py", '--', '--samples', $Samples)
            Invoke-LightBlender @('--python', 'catman_plates.py', '--', '--atlas', $set)
        }
        foreach ($name in $names) {
            if (& $run 'export') {
                Invoke-LightBlender @("out/$name.blend", '--python', "$shared/export.py", '--', '--parts', $name)
            }
            if (& $run 'keep') {
                Invoke-LightBlender @("out/$name.blend", '--python', "$shared/keep.py")
            }
        }
    }
    if (& $run 'export') { Invoke-LightPython @('light_aim.py') }
    if (& $run 'encode') { Invoke-LightPython @($encoder, '--all') }
    if (& $run 'check') { Invoke-LightPython @("$shared/check.py") }
    if (& $run 'review') { & ./lights_review.ps1 }
}
finally {
    $env:KSA_ROVER_ART_ROOT = $previous
    Pop-Location
}
