@echo off
cd /d "%~dp0"
title Orvik
if exist "dist\Orvik.exe" goto run

dotnet --list-sdks 2>nul | findstr /b "8." >nul
if errorlevel 1 goto nosdk
goto build

:nosdk
echo .NET 8 SDK not found. / Ne nayden .NET 8 SDK.
where winget >nul 2>nul
if errorlevel 1 goto manual
echo Installing .NET 8 SDK with winget. Confirm the Windows prompt if it appears.
winget install --id Microsoft.DotNet.SDK.8 -e --accept-package-agreements --accept-source-agreements
echo.
echo Done. Close this window and run this file again.
pause
exit /b 0

:manual
echo Install .NET 8 SDK manually: https://dotnet.microsoft.com/download/dotnet/8.0
echo Then run this file again.
pause
exit /b 1

:build
echo First build of Orvik. It takes a few minutes. Do not close this window.
dotnet publish src\Orvik.Desktop\Orvik.Desktop.csproj -c Release -r win-x64 --self-contained false -o dist
if errorlevel 1 goto failed
if not exist "dist\Orvik.exe" goto failed
goto run

:failed
echo.
echo Build failed. Copy the error text above and send it to the developer.
pause
exit /b 1

:run
where ollama >nul 2>nul
if errorlevel 1 goto noollama
goto start

:noollama
echo Ollama not found. Install it from https://ollama.com/download
echo Then run in PowerShell: ollama pull qwen2.5:3b
pause

:start
start "" "dist\Orvik.exe"
