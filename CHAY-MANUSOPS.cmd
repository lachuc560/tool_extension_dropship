@echo off
setlocal
powershell.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0ManusOps-source-main-71d684d\ManusOps\scripts\start-local.ps1"
set "MANUSOPS_EXIT=%ERRORLEVEL%"
echo.
pause
exit /b %MANUSOPS_EXIT%
