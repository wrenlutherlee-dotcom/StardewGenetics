@echo off
setlocal
cd /d "%~dp0"

set /p "VERSION=Enter new version (e.g. 1.0.0-alpha.1): "
if not defined VERSION exit /b 1

powershell -NoProfile -ExecutionPolicy Bypass -Command ^
    "$ErrorActionPreference = 'Stop';" ^
    "$v = $env:VERSION;" ^
    "if ($v -notmatch '^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$') { throw 'Invalid version' };" ^
    "$files = @('StardewGenetics.Host/manifest.json','StardewGenetics.Base/manifest.json','StardewGenetics.Core/StardewGenetics.Core.csproj','StardewGenetics.Host/StardewGenetics.Host.csproj','StardewGenetics.Base/StardewGenetics.Base.csproj');" ^
    "$updates = @{};" ^
    "foreach ($f in $files) {" ^
    "  $c = Get-Content -LiteralPath $f -Raw;" ^
    "  if ($f.EndsWith('.json')) {" ^
    "    $pattern = '(\x22Version\x22\s*:\s*\x22)[^\x22]+(\x22)';" ^
    "  } else {" ^
    "    $pattern = '(<Version>)[^<]+(</Version>)';" ^
    "  };" ^
    "  if ([regex]::Matches($c,$pattern).Count -ne 1) { throw ('Invalid version declaration: ' + $f) };" ^
    "  $updates[$f] = [regex]::Replace($c,$pattern,('${1}' + $v + '${2}'));" ^
    "};" ^
    "foreach ($f in $files) {" ^
    "  [IO.File]::WriteAllText((Resolve-Path $f).Path,$updates[$f]);" ^
    "  Write-Host ('Updated: ' + $f) -ForegroundColor Green;" ^
    "}"

if errorlevel 1 (
    echo Version update failed.
    pause
    exit /b 1
)

echo.
echo Version updated to %VERSION%
git diff --stat
pause