@echo off
setlocal EnableExtensions DisableDelayedExpansion
cd /d "%~dp0"
echo RedFox Toolkit 0.2.0 - local x64 release build
echo This only builds files inside this extracted folder. It does not install or modify GTA.
where cl.exe >nul 2>&1
if not errorlevel 1 goto havecompiler
set "VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
if not exist "%VSWHERE%" goto missing
set "VSROOT="
setlocal EnableDelayedExpansion
for /f "usebackq delims=" %%I in (`""!VSWHERE!" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath"`) do set "VSROOT=%%I"
endlocal & set "VSROOT=%VSROOT%"
if not defined VSROOT goto missing
if not exist "%VSROOT%\VC\Auxiliary\Build\vcvars64.bat" goto missing
call "%VSROOT%\VC\Auxiliary\Build\vcvars64.bat" || goto failed
:havecompiler
if /I "%VSCMD_ARG_TGT_ARCH%"=="x86" goto wrongarch
if /I "%VSCMD_ARG_TGT_ARCH%"=="arm64" goto wrongarch
if not exist "out" mkdir "out"
lib.exe /nologo /machine:x64 /def:src\ViceHook.def /out:out\ViceHook.lib || goto failed
cl.exe /nologo /std:c++17 /EHsc /O2 /MT /LD /W4 /utf-8 /D_CRT_SECURE_NO_WARNINGS /Iinclude src\addon.cpp /Fo:out\addon.obj /Fe:out\RedFoxEntityTracker.asi /link /MACHINE:X64 /IMPLIB:out\RedFoxEntityTracker.lib out\ViceHook.lib || goto failed
cl.exe /nologo /std:c++17 /EHsc /O2 /MT /LD /W4 /utf-8 /D_CRT_SECURE_NO_WARNINGS /Iinclude src\vehicle_addon.cpp /Fo:out\vehicle_addon.obj /Fe:out\RedFoxVehicleCapture.asi /link /MACHINE:X64 /IMPLIB:out\RedFoxVehicleCapture.lib out\ViceHook.lib || goto failed
echo.
echo Built: %CD%\out\RedFoxEntityTracker.asi
echo Built: %CD%\out\RedFoxVehicleCapture.asi
echo Game closed? Copy ONLY those two ASIs next to your existing Kerosene.asi.
echo Do not copy the generated LIB, EXP, or OBJ files.
echo.
pause
exit /b 0
:missing
echo Microsoft x64 C++ Build Tools are not installed.
echo Install official Visual Studio Build Tools with Desktop development with C++ and Windows SDK.
echo Then rerun this file or use an x64 Native Tools Command Prompt.
pause
exit /b 1
:wrongarch
echo Use the x64 Native Tools Command Prompt, not x86 or ARM64.
pause
exit /b 1
:failed
echo Build failed. Keep the compiler output and do not install any stale ASI from out.
pause
exit /b 1
