@echo off
rem Starts the built app without a console window of its own. ASCII only on purpose.
setlocal
cd /d "%~dp0"

set APP=src\GhNvda.App\bin\Debug\net10.0-windows\GhNvda.App.exe
if not exist "%APP%" (
  echo [error] The app is not built yet. Run build.cmd first.
  exit /b 1
)

start "" "%APP%"
exit /b 0
