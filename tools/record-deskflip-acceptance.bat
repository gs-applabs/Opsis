@echo off
setlocal
powershell.exe -NoLogo -NoProfile -File "%~dp0record-physical-acceptance.ps1" -Scope DeskFlip
set "rc=%ERRORLEVEL%"
if not "%rc%"=="0" echo Recorder did not complete. No policy bypass is attempted.
pause
exit /b %rc%
