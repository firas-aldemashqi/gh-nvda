@echo off
rem Builds the whole solution with the .NET 10 SDK. ASCII only on purpose.
setlocal
cd /d "%~dp0"

where dotnet >nul 2>nul
if errorlevel 1 (
  echo [error] dotnet was not found on PATH.
  echo Install the .NET 10 SDK with:  winget install --id Microsoft.DotNet.SDK.10 -e
  exit /b 1
)

for /f "tokens=1 delims=." %%v in ('dotnet --version') do set MAJOR=%%v
if %MAJOR% LSS 10 (
  echo [error] The installed SDK is version %MAJOR%. .NET 10 or newer is required.
  dotnet --list-sdks
  exit /b 1
)

echo Building GhNvda.sln ...
dotnet build GhNvda.sln -c Debug -warnaserror --nologo
if errorlevel 1 (
  echo.
  echo [error] The build failed. The messages above say where.
  exit /b 1
)

echo.
echo Build OK. Start the app with run.cmd
exit /b 0
