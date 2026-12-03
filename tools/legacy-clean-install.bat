@echo off
setlocal
powershell.exe -NoLogo -NoProfile -File "%~dp0legacy-clean-install.ps1"
set "rc=%ERRORLEVEL%"
if not "%rc%"=="0" echo Operation refused or cancelled. No policy bypass attempted.
pause
exit /b %rc%
