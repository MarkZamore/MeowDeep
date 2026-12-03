param([string]$DevCmd)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot/../..").Path
if (!$DevCmd) {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
    $vs = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
    if (!$vs) { throw 'Install MSVC x64 and Windows SDK to build MeowDeepFootage.' }
    $DevCmd = Join-Path $vs 'Common7/Tools/VsDevCmd.bat'
}
$work = [IO.Directory]::CreateDirectory((Join-Path $root 'Build/Capture')).FullName
$plugin = [IO.Directory]::CreateDirectory((Join-Path $root 'Game/Assets/KittenFall/Console/Plugins/x86_64')).FullName
Push-Location $work
try {
    $compile = 'call "{0}" -arch=x64 -host_arch=x64 >nul && cl /nologo /std:c++17 /EHsc /O2 /W4 /MT /LD "{1}\MeowDeepFootage.cpp" /link mfplat.lib mfreadwrite.lib mfuuid.lib ole32.lib /OUT:MeowDeepFootage.dll' -f $DevCmd,$PSScriptRoot
    & cmd.exe /d /c $compile
    if ($LASTEXITCODE -ne 0) { throw "C++ plugin build failed ($LASTEXITCODE)" }
    Copy-Item -LiteralPath "$work/MeowDeepFootage.dll" -Destination $plugin
} finally { Pop-Location }
