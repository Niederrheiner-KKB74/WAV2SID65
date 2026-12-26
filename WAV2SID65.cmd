@echo off
setlocal
call "%~dp0build.cmd"
if errorlevel 1 (
    pause
    exit /b 1
)
start "" "%~dp0bin\WAV2SID65.exe" %*
