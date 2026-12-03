@echo off
setlocal
if not defined UNITY_PLUGIN_API set "UNITY_PLUGIN_API=C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Data\PluginAPI"
if /I not "%VSCMD_ARG_TGT_ARCH%"=="x64" exit /b 2
if not exist "%~dp0..\Plugins\x86_64" mkdir "%~dp0..\Plugins\x86_64"
cl /nologo /O2 /MT /W4 /wd4191 /EHsc /LD /I"%UNITY_PLUGIN_API%" "%~dp0SteamEarly.cpp" /Fo"%TEMP%\MeowDeepSteamEarly.obj" /link /IMPLIB:"%TEMP%\MeowDeepSteamEarly.lib" /OUT:"%~dp0..\Plugins\x86_64\GfxPluginKittenFallSteam.dll"
exit /b %errorlevel%
