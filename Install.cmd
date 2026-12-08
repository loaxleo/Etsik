@echo off
rem loaleo PC Tool - setup: no window, no questions; the app opens at the end
if not exist "%~dp0src\Setup.ps1" (
  echo.
  echo   Bitte die ZIP-Datei zuerst entpacken: Rechtsklick ^> Alle extrahieren.
  echo   Please extract the ZIP file first: right-click ^> Extract All.
  echo.
  pause
  exit /b 1
)
start "" powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "%~dp0src\Setup.ps1"
