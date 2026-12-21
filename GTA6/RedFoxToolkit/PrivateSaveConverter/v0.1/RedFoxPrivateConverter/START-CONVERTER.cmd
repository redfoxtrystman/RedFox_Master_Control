@echo off
setlocal
cd /d "%~dp0"
where py.exe >nul 2>&1
if not errorlevel 1 (
  py -3 convert.py
  pause
  exit /b
)
where python.exe >nul 2>&1
if not errorlevel 1 (
  python convert.py
  pause
  exit /b
)
echo Python 3.10+ is required. Download from https://www.python.org/downloads/windows/
pause
