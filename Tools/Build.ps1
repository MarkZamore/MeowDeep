param(
    [ValidateSet('Author','EditTests','PlayTests','Windows')] [string]$Task = 'Windows',
    [string]$Editor = "$env:ProgramFiles/Unity/Hub/Editor/6000.3.29f1/Editor/Unity.exe",
    [ValidatePattern('\Aprerelease-[1-9][0-9]*\z')] [string]$PrereleaseTag
)
$ErrorActionPreference = 'Stop'
if ($PrereleaseTag -and $Task -ne 'Windows') { throw '-PrereleaseTag requires the Windows task.' }
$repo = (Resolve-Path "$PSScriptRoot/..").Path
$project = Join-Path $repo 'Game'
if (Test-Path -LiteralPath (Join-Path $project 'Assets/Photon/MeowDeepBridge')) {
    python (Join-Path $project 'Assets/MeowDeep/Network/Photon/InstallBridge.py') --project $project
    if ($LASTEXITCODE -ne 0) { throw 'Could not synchronize the installed Fusion bridge.' }
}
$checks = [IO.Directory]::CreateDirectory((Join-Path $repo 'Build/Checks')).FullName
$arguments = @('-projectPath', ('"'+$repo+'/Game"'), '-logFile', ('"'+$checks+'/'+$Task+'.log"'))
switch ($Task) {
    Author { $arguments += @('-batchmode','-nographics','-quit','-executeMethod','MeowDeep.EditorTools.JamProject.Generate') }
    Windows {
        $arguments += @('-batchmode','-quit','-activeBuildProfile','"Assets/MeowDeep/Windows x64.asset"',
                        '-executeMethod','MeowDeep.EditorTools.JamProject.BuildWindows')
    }
    EditTests { $arguments += @('-batchmode','-runTests','-testPlatform','EditMode','-testFilter','MeowDeep.Tests','-testResults',('"'+$checks+'/edit.xml"')) }
    PlayTests { $arguments += @('-runTests','-testPlatform','PlayMode','-testFilter','MeowDeep.Tests','-testResults',('"'+$checks+'/play.xml"')) }
}
if ($PrereleaseTag) { $arguments += @('-meowPrereleaseTag', $PrereleaseTag) }
$p = Start-Process -FilePath $Editor -ArgumentList $arguments -WindowStyle Hidden -Wait -PassThru
if ($p.ExitCode -ne 0) { throw "$Task returned $($p.ExitCode). See $checks/$Task.log." }
