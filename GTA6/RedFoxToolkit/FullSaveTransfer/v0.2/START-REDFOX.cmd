@echo off
setlocal
cd /d "%~dp0"
where py.exe >nul 2>&1
if not errorlevel 1 (
  py -3 gui.py
  if errorlevel 1 pause
  exit /b
)
where python.exe >nul 2>&1
if not errorlevel 1 (
  python gui.py
  if errorlevel 1 pause
  exit /b
)
echo Python 3.10+ and Tkinter are required. Install from https://www.python.org/downloads/windows/
pause
