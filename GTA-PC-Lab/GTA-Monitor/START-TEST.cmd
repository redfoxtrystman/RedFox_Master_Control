@echo off
cd /d "%~dp0"
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\Test-Local.ps1"
set result=%errorlevel%
echo.
if not "%result%"=="0" echo TEST FAILED. Do not install the service. Share the output with the development chat.
pause
exit /b %result%
