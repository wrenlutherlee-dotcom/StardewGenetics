@echo off
cd /d "%~dp0"

powershell -NoProfile -ExecutionPolicy Bypass -File ".\scripts\package-dev.ps1"

if errorlevel 1 (
    echo Package failed.
) else (
    explorer "%~dp0out"
)

pause