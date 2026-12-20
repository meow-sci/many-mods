# Export the authored Blender library and assemblies, encode the retained masters, and verify.
param(
    [ValidateSet('all','export','encode','check','review','showcase','blueprints','legacy-model')] [string]$Stage = 'all',
    [ValidateSet('Lights','LightsMini')] [string[]]$Atlas = @('Lights','LightsMini'),
    [switch]$Review
)
$ErrorActionPreference = 'Stop'
$exporter = (Resolve-Path (Join-Path $PSScriptRoot '../../../tools/modeling/export_parts.py')).Path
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
    $exportArgs = @('--python', $exporter, '--', '--source', 'Parts.source.xml',
                    '--output', '../assets', '--xml-name', 'RoverLights.xml')
    if ($Stage -in @('all','export')) { Invoke-LightBlender $exportArgs }
    if ($Stage -in @('all','encode')) { Invoke-LightPython @($encoder, '--all', '--texture-prefix', 'PreGame_Rover_') }
    if ($Stage -in @('all','check')) {
        Invoke-LightBlender ($exportArgs + @('--check'))
        Invoke-LightBlender @('--python', '../tools/check-bracket-clearance.py')
        Invoke-LightPython @('../tools/check-parts.py')
    }
    if ($Stage -eq 'legacy-model') {
        $parts = (Get-Content dims.json -Raw | ConvertFrom-Json).parts
        foreach ($set in $Atlas) {
            $first = $parts.PSObject.Properties.Name | Where-Object { $parts.$_.set -eq $set } | Select-Object -First 1
            Invoke-LightBlender @('--python', 'lights.py', '--', '--legacy-preview', '--part', $first)
        }
    }
    if ($Stage -eq 'review' -or $Review) { & ./lights_review.ps1 }
    if ($Stage -eq 'showcase') {
        $showcase = (Resolve-Path (Join-Path $PSScriptRoot '../../../tools/modeling/showcase.py')).Path
        Invoke-LightBlender @('--python', $showcase, '--', 'showcase.json', '--output', 'out/showcase')
    }
    if ($Stage -eq 'blueprints') {
        $blueprints = (Resolve-Path (Join-Path $PSScriptRoot '../../../tools/modeling/blueprints.py')).Path
        Invoke-LightBlender @('--python', $blueprints, '--', 'blueprints.json')
    }
}
finally {
    $env:KSA_ROVER_ART_ROOT = $previous
    Pop-Location
}
