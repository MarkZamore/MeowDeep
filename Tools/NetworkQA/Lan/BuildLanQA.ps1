param([string]$Work, [string]$Editor = "$env:ProgramFiles/Unity/Hub/Editor/6000.3.29f1/Editor/Unity.exe",
    [string]$SourceRoot = (Join-Path $PSScriptRoot '../../..'), [switch]$Performance)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path -LiteralPath $SourceRoot).Path
if (!$Work) { $Work = Join-Path ([IO.Path]::GetTempPath()) ('MeowDeep-LanQA-' + [Guid]::NewGuid().ToString('N')) }
$Work = [IO.Path]::GetFullPath($Work)
$temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
if (!$Work.StartsWith($temp,[StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $Work)) {
    throw 'Для QA нужен новый отдельный каталог в TEMP.'
}
$project = Join-Path $Work 'Game'
[IO.Directory]::CreateDirectory($project) | Out-Null
foreach ($name in 'Assets','Packages','ProjectSettings') {
    & robocopy (Join-Path $repo "Game/$name") (Join-Path $project $name) /E /R:1 /W:1 /NFL /NDL /NJH /NJS /NP | Out-Null
    if ($LASTEXITCODE -gt 7) { throw "Копирование $name прервано." }
}
$probe = Join-Path $project 'Assets/KittenFall/LanAcceptance'
[IO.Directory]::CreateDirectory($probe) | Out-Null
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'LanAcceptanceDriver.cs') -Destination $probe
$fusion = Join-Path $project 'Assets/Photon/MeowDeepBridge'
if ($Performance -or (Test-Path -LiteralPath $fusion)) {
    python (Join-Path $project 'Assets/KittenFall/Network/Photon/InstallBridge.py') --project $project
    if ($LASTEXITCODE -ne 0) { throw 'Не удалось обновить адаптер Fusion в тестовом проекте.' }
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'FusionAcceptanceAudio.cs') -Destination $fusion
}
if ($Performance) {
    python (Join-Path $PSScriptRoot '../Performance/prepare.py') $project
    if ($LASTEXITCODE -ne 0) { throw 'Не удалось установить датчики или отладочные сборки Fusion в QA-копию.' }
}
$exe = Join-Path $Work 'Player/MeowDeep.exe'
$stamp = [ordered]@{
    head = (git -C $repo rev-parse HEAD)
    worktree = @(git -C $repo status --porcelain -- Game)
    timeUtc = [DateTime]::UtcNow.ToString('o')
    source = 'independent QA project copied from this worktree'
    performance = [bool]$Performance
}
$stamp | ConvertTo-Json | Set-Content -Encoding utf8 (Join-Path $Work 'Player.source.json')
$log = Join-Path $Work 'build.log'
$arguments = @('-batchmode','-nographics','-quit','-job-worker-count','4','-projectPath',('"' + $project + '"'),
    '-buildTarget','StandaloneWindows64','-executeMethod','MeowDeep.EditorTools.JamProject.BuildWindows',
    '-meowOutput',('"' + $exe + '"'),'-logFile',('"' + $log + '"'))
$run = Start-Process -FilePath $Editor -ArgumentList $arguments -PassThru -WindowStyle Hidden
$run.WaitForExit()
if ($run.ExitCode -ne 0 -or !(Test-Path -LiteralPath $exe)) { throw "Ошибка QA-экспорта, журнал $log" }
if ($Performance) {
    $sdk = Join-Path $project 'Assets/Photon/Fusion/Assemblies/Debug/Fusion.Runtime.dll.debug'
    $built = Join-Path $Work 'Player/MeowDeep_Data/Managed/Fusion.Runtime.dll'
    if ((Get-FileHash -LiteralPath $sdk).Hash -ne (Get-FileHash -LiteralPath $built).Hash) {
        throw 'В тестовом Player отсутствует отладочная библиотека Fusion требуемой версии.'
    }
}
$exe
