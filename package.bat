@echo off
setlocal
cd /d "%~dp0"

rem Optional arguments override existing environment configuration:
rem package.bat "<GamePath>" "<SpaceCorePath>"
if not "%~1"=="" set "GamePath=%~1"
if not "%~2"=="" set "SpaceCorePath=%~2"
if not defined GamePath (
    set /p "GamePath=Enter Stardew Valley installation directory: "
)
if not defined GamePath (
    echo GamePath is required.
    pause
    exit /b 1
)
if not defined SpaceCorePath set "SpaceCorePath=%GamePath%\Mods\SpaceCore"

powershell -NoProfile -ExecutionPolicy Bypass -File ".\scripts\package-dev.ps1"
set "PACKAGE_EXIT_CODE=%ERRORLEVEL%"
if not "%PACKAGE_EXIT_CODE%"=="0" (
    echo Package failed.
) else (
    explorer "%~dp0out"
)

pause
exit /b %PACKAGE_EXIT_CODE%
