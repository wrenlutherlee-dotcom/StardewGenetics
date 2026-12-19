@echo off
setlocal
cd /d "%~dp0"

set "GamePath=C:\storygames\8007\steamapps\common\Stardew Valley"
set "SpaceCorePath=%GamePath%\Mods\SpaceCore"

if not exist "%SpaceCorePath%\SpaceCore.dll" (
    echo SpaceCore.dll not found:
    echo %SpaceCorePath%
    pause
    exit /b 1
)

powershell -NoProfile -ExecutionPolicy Bypass -File ".\scripts\package-dev.ps1"

if errorlevel 1 (
    echo Package failed.
) else (
    explorer "%~dp0out"
)

pause