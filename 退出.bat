@echo off
setlocal
set "PS1=%~dp0SoundScreenScheduler.ps1"
if not exist "%PS1%" (
    echo [ERROR] SoundScreenScheduler.ps1 not found next to this file.
    pause
    exit /b 1
)
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File "%PS1%" -Stop
ping -n 2 127.0.0.1 >nul
exit /b 0