# Install the two official Photon packages into a closed MeowDeep Unity project.
param(
    [Parameter(Mandatory)] [string]$Fusion,
    [Parameter(Mandatory)] [string]$Voice,
    [string]$Project = (Join-Path $PSScriptRoot '../../Game'),
    [string]$Editor = "$env:ProgramFiles/Unity/Hub/Editor/6000.3.29f1/Editor/Unity.exe"
)
$ErrorActionPreference = 'Stop'
$projectPath = (Resolve-Path -LiteralPath $Project).Path
$editorPath = (Resolve-Path -LiteralPath $Editor).Path
$fusionPackage = (Resolve-Path -LiteralPath $Fusion).Path
$voicePackage = (Resolve-Path -LiteralPath $Voice).Path
$bridge = Join-Path $projectPath 'Assets/KittenFall/Network/Photon/InstallBridge.py'
if (!(Test-Path -LiteralPath $bridge)) { throw "Expected a MeowDeep Unity project at $projectPath" }
if (Test-Path -LiteralPath (Join-Path $projectPath 'Assets/Photon/PhotonLibs/Photon3Unity3D.dll')) {
    throw 'Move the previous Photon SDK and its .meta outside Assets before installing Fusion.'
}
if ((Get-FileHash -Algorithm SHA256 -LiteralPath $fusionPackage).Hash -ne
    'fa390a5b1e976d926906bff4c03077dd1fdbb9ba69d6fe9d8333a2b2211174eb') {
    throw 'Expected the official Fusion SDK 2.1.4 Stable Build 2500 package. SHA-256 does not match.'
}
if ((Get-FileHash -Algorithm SHA256 -LiteralPath $voicePackage).Hash -ne
    'cec9055019a591b96d115bc76abc04be909a412d390e7097dd90b2d155093380') {
    throw 'Expected the official Unity Voice SDK 2.65 for Realtime 5. SHA-256 does not match.'
}

python (Join-Path $PSScriptRoot 'InstallMetaVoice.py') --project $projectPath
if ($LASTEXITCODE -ne 0) { throw 'Could not install MetaVoiceChat.' }
$logs = [IO.Directory]::CreateDirectory((Join-Path $projectPath 'Logs')).FullName
foreach ($sdk in @(@{Name='Fusion'; Path=$fusionPackage}, @{Name='Voice'; Path=$voicePackage})) {
    $log = Join-Path $logs ("MeowDeep-Import" + $sdk.Name + ".log")
    $arguments = @('-batchmode', '-nographics', '-quit', '-projectPath', ('"' + $projectPath + '"'),
                   '-importPackage', ('"' + $sdk.Path + '"'), '-logFile', ('"' + $log + '"'))
    $result = Start-Process -FilePath $editorPath -ArgumentList $arguments -WindowStyle Hidden -Wait -PassThru
    if ($result.ExitCode -ne 0) { throw "Unity import of $($sdk.Name) failed. See $log." }
}
python $bridge --project $projectPath
if ($LASTEXITCODE -ne 0) { throw 'Could not configure the Fusion bridge.' }
