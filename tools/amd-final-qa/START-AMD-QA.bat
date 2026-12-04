@echo off
setlocal
powershell.exe -NoLogo -NoProfile -File "%~dp0Start-AMD-QA.ps1"
set "rc=%ERRORLEVEL%"
if not "%rc%"=="0" echo QA did not complete. No policy bypass or elevation attempted.
pause
exit /b %rc%
