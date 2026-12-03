param([string]$Editor = "$env:ProgramFiles/Unity/Hub/Editor/6000.3.29f1/Editor/Unity.exe")
$ErrorActionPreference='Stop'
$repo=(Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
$work=Join-Path $repo ('Build/Checks/SteamPlayer-'+[Guid]::NewGuid().ToString('N').Substring(0,8))
$project=Join-Path $work 'Game'
[IO.Directory]::CreateDirectory($project) | Out-Null
foreach($name in 'Assets','Packages','ProjectSettings') {
    & robocopy (Join-Path $repo "Game/$name") (Join-Path $project $name) /E /R:1 /W:1 /NFL /NDL /NJH /NJS /NP | Out-Null
    if ($LASTEXITCODE -gt 7) { throw "Копирование $name прервано." }
}
Copy-Item -LiteralPath (Join-Path $repo 'Game/steam_appid.txt') -Destination $project
$probe=Join-Path $project 'Assets/SteamAcceptance'
[IO.Directory]::CreateDirectory($probe) | Out-Null
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'SteamAcceptance.cs') -Destination $probe
$assemblies=@{name='MeowDeep.SteamAcceptance';references=@('MeowDeep','MeowDeep.Photon','FishNet.Runtime','PhotonVoice','PhotonVoice.API','PhotonRealtime','com.rlabrecque.steamworks.net')}
$assemblies | ConvertTo-Json | Set-Content -Encoding UTF8 -LiteralPath (Join-Path $probe 'MeowDeep.SteamAcceptance.asmdef')
$exe=Join-Path $work 'Player/MeowDeep.exe'
$log=Join-Path $work 'build.log'
$arguments=@('-batchmode','-nographics','-quit','-job-worker-count','4','-projectPath',('"'+$project+'"'),
    '-buildTarget','StandaloneWindows64','-executeMethod','MeowDeep.EditorTools.JamProject.BuildWindows',
    '-meowOutput',('"'+$exe+'"'),'-logFile',('"'+$log+'"'))
$run=Start-Process -FilePath $Editor -ArgumentList $arguments -PassThru -WindowStyle Hidden
$run.WaitForExit()
if ($run.ExitCode -ne 0 -or !(Test-Path -LiteralPath $exe)) { throw "Ошибка QA-экспорта, журнал $log" }
$exe
