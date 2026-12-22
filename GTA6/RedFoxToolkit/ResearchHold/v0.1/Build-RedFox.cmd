@echo off
setlocal EnableExtensions DisableDelayedExpansion
cd /d "%~dp0"
echo RedFox Research Hold - offline story mode prototype
echo Builds source locally only. Does not install or modify GTA.
where cl.exe >nul 2>&1
if not errorlevel 1 goto compiler
set "VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
if not exist "%VSWHERE%" goto missing
set "VSROOT="
for /f "usebackq delims=" %%I in (`""%VSWHERE%" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath"`) do set "VSROOT=%%I"
if not defined VSROOT goto missing
call "%VSROOT%\VC\Auxiliary\Build\vcvars64.bat" || goto fail
:compiler
if /I "%VSCMD_ARG_TGT_ARCH%"=="x86" goto fail
if /I "%VSCMD_ARG_TGT_ARCH%"=="arm64" goto fail
if not exist out mkdir out
if exist out\RedFoxResearchHold.asi del out\RedFoxResearchHold.asi
lib.exe /nologo /machine:x64 /def:src\ViceHook.def /out:out\ViceHook.lib || goto fail
cl.exe /nologo /std:c++17 /EHsc /O2 /MT /LD /W4 /utf-8 /D_CRT_SECURE_NO_WARNINGS /Iinclude src\addon.cpp /Fo:out\addon.obj /Fe:out\RedFoxResearchHold.asi /link /MACHINE:X64 /IMPLIB:out\RedFoxResearchHold.lib out\ViceHook.lib kernel32.lib || goto fail
echo Built out\RedFoxResearchHold.asi
echo Close game and launcher, then test by copying only this ASI next to your installed Kerosene.asi.
pause
exit /b 0
:missing
echo Install official Visual Studio Build Tools with Desktop development with C++ or use an x64 Native Tools Command Prompt.
pause
exit /b 1
:fail
echo Build failed. Do not install a stale ASI.
pause
exit /b 1
