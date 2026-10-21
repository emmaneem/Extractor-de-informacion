@echo off
setlocal
cd /d "%~dp0"
if not exist ".venv\Scripts\python.exe" (
  echo Primero ejecuta PROBAR_EN_WINDOWS.cmd.
  pause
  exit /b 1
)
".venv\Scripts\python.exe" app.py
if errorlevel 1 (
  echo La aplicacion termino con un error. Anota el mensaje sin incluir datos personales.
  pause
  exit /b 1
)
