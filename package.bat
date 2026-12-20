@echo off
setlocal DisableDelayedExpansion
cd /d "%~dp0"

rem Optional arguments override saved paths and environment configuration:
rem package.bat "<GamePath>" "<SpaceCorePath>"
if not "%~2"=="" (
    powershell -NoProfile -ExecutionPolicy Bypass -File ".\scripts\package-dev.ps1" -Interactive -GamePath "%~1" -SpaceCorePath "%~2"
) else if not "%~1"=="" (
    powershell -NoProfile -ExecutionPolicy Bypass -File ".\scripts\package-dev.ps1" -Interactive -GamePath "%~1"
) else (
    powershell -NoProfile -ExecutionPolicy Bypass -File ".\scripts\package-dev.ps1" -Interactive
)
set "PACKAGE_EXIT_CODE=%ERRORLEVEL%"
if not "%PACKAGE_EXIT_CODE%"=="0" (
    echo Package failed.
) else (
    explorer "%~dp0out"
)

pause
exit /b %PACKAGE_EXIT_CODE%
