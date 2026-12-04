param(
    [ValidateSet('Models','Cinema','Atlas','Verify','All')]
    [string]$Target = 'All',
    [string]$Blender,
    [ValidateRange(1,64)]
    [int]$Threads = 4
)

$ErrorActionPreference = 'Stop'
$projectRoot = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
if (-not $Blender) {
    $application = Get-Command blender -ErrorAction SilentlyContinue
    if ($application) {
        $Blender = $application.Source
    } else {
        $Blender = Join-Path ${env:ProgramFiles(x86)} 'Steam/steamapps/common/Blender/blender.exe'
    }
}
if (-not (Test-Path -LiteralPath $Blender -PathType Leaf)) {
    throw 'Set -Blender to the path of Blender 5.3 or newer.'
}

function Invoke-ModelScript([string]$Name) {
    & $Blender -b --factory-startup -t $Threads --python-exit-code 1 -P (Join-Path $PSScriptRoot $Name)
    if ($LASTEXITCODE -ne 0) { throw "Blender failed while running $Name." }
}

function Invoke-PaintScript([string]$Name) {
    & python (Join-Path $PSScriptRoot $Name)
    if ($LASTEXITCODE -ne 0) { throw "Python failed while running $Name." }
}

Push-Location $projectRoot
try {
    if ($Target -in 'Models','All') {
        Invoke-PaintScript 'paint.py'
        Invoke-ModelScript 'stages.py'
        Invoke-ModelScript 'traveller.py'
        Invoke-ModelScript 'final_key.py'
        Invoke-ModelScript 'shop_items.py'
        Invoke-ModelScript 'expedition_chest.py'
        Invoke-ModelScript 'plank.py'
        Invoke-PaintScript 'graphics.py'
        Invoke-PaintScript 'unity_art.py'
    }
    if ($Target -in 'Cinema','All') { Invoke-ModelScript 'cinema.py' }
    if ($Target -in 'Atlas','All') {
        Invoke-ModelScript 'field_studies.py'
        Invoke-PaintScript 'atlas.py'
        Invoke-PaintScript 'layout_plans.py'
    }
    if ($Target -in 'Models','Verify','All') { Invoke-ModelScript 'verify_models.py' }
} finally {
    Pop-Location
}
