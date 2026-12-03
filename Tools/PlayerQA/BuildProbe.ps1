$ErrorActionPreference = 'Stop'
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
$installation = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (!$installation) { throw 'Required: MSVC x64, Windows SDK with C++/WinRT.' }
$dev = Join-Path $installation 'Common7/Tools/VsDevCmd.bat'
$work = [IO.Directory]::CreateDirectory((Join-Path $PSScriptRoot '../../Build/Checks/PlayerQA')).FullName
Push-Location $work
try {
    $command = 'call "{0}" -arch=x64 -host_arch=x64 >nul && cl /nologo /std:c++20 /EHsc /utf-8 /O2 /MT /W3 "{1}\WindowProbe.cpp" /link windowsapp.lib d3d11.lib dwmapi.lib shell32.lib ole32.lib gdi32.lib user32.lib propsys.lib oleaut32.lib uiautomationcore.lib /OUT:WindowProbe.exe' -f $dev,$PSScriptRoot
    & cmd.exe /d /c $command
    if ($LASTEXITCODE -ne 0) { throw 'WindowProbe compilation failed.' }
} finally { Pop-Location }
