@echo off
setlocal
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Prepare-Install.ps1" -DryRun %*
set "rc=%ERRORLEVEL%"
pause
exit /b %rc%
