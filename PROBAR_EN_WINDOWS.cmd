@echo off
setlocal
cd /d "%~dp0"
echo Sistema Documental Portable v0.3.1 - pruebas con documentos ficticios
echo.
py -3.12-64 --version >nul 2>&1
if errorlevel 1 (
  echo Falta Python 3.12 de 64 bits o el lanzador py. Consulta LEEME_PRUEBAS_WINDOWS.md.
  goto error
)
py -3.12-64 verificar_wheels.py
if errorlevel 1 goto error
if not exist ".venv\Scripts\python.exe" (
  py -3.12-64 -m venv .venv
  if errorlevel 1 goto error
)
".venv\Scripts\python.exe" -m pip install --no-index --find-links=wheels -r requirements.txt
if errorlevel 1 goto error
echo.
echo Ejecutando pruebas automatizadas...
".venv\Scripts\python.exe" pruebas.py
if errorlevel 1 goto error
echo.
echo Verificando el paquete de documentos ficticios...
".venv\Scripts\python.exe" verificar_paquete.py
if errorlevel 1 goto error
echo.
echo PRUEBAS AUTOMATIZADAS APROBADAS. Revisa tambien las pruebas manuales del LEEME.
pause
exit /b 0
:error
echo.
echo HUBO UNA FALLA. Toma una captura de esta ventana sin mostrar documentos personales.
pause
exit /b 1
