# Builds the shared Release baseline and assembles the minimal development package.
# Package layout (extract directly into an isolated SMAPI Mods directory):
#   StardewGenetics.Host/  manifest.json, StardewGenetics.Host.dll, StardewGenetics.Core.dll, StardewGenetics.Host.deps.json
#   StardewGenetics.Base/  manifest.json, StardewGenetics.Base.dll, StardewGenetics.Base.deps.json, assets/, i18n/
# Third-party dependencies (StardewUI Continued, SpaceCore, optional Content Patcher) are installed separately.
# SpaceCore 1.28.4+ is required at runtime and referenced at build time via the configurable SpaceCorePath.

param(
    [string]$GamePath = $env:GamePath,
    [string]$SpaceCorePath = $env:SpaceCorePath,
    [switch]$Interactive,
    [switch]$ValidatePathsOnly
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$repoRoot = Split-Path -Parent $PSScriptRoot
$outRoot = Join-Path $repoRoot 'out'
$packageName = 'StardewGenetics.Dev'
$stageRoot = Join-Path $outRoot $packageName
$configuration = 'Release'

# Validate actual installations, not just directory existence.
$localPathFile = Join-Path $repoRoot '.packaging.local.json'
$gamePathExplicit = $PSBoundParameters.ContainsKey('GamePath')
$spaceCorePathExplicit = $PSBoundParameters.ContainsKey('SpaceCorePath')

function Resolve-LocalDirectory([string]$Path)
{
    if ([string]::IsNullOrWhiteSpace($Path)) { return $null }
    try
    {
        $candidate = [Environment]::ExpandEnvironmentVariables($Path.Trim().Trim('"'))
        $item = Get-Item -LiteralPath $candidate -ErrorAction Stop
        if ($item.PSProvider.Name -eq 'FileSystem' -and $item.PSIsContainer)
        {
            return $item.FullName
        }
    }
    catch { }
    return $null
}

function Resolve-GameDirectory([string]$Path)
{
    $directory = Resolve-LocalDirectory $Path
    if ($directory -and
        ((Test-Path -LiteralPath (Join-Path $directory 'Stardew Valley.dll') -PathType Leaf -ErrorAction SilentlyContinue) -or
         (Test-Path -LiteralPath (Join-Path $directory 'StardewValley.dll') -PathType Leaf -ErrorAction SilentlyContinue)) -and
        (Test-Path -LiteralPath (Join-Path $directory 'StardewModdingAPI.dll') -PathType Leaf -ErrorAction SilentlyContinue))
    {
        return $directory
    }
    return $null
}

function Resolve-SpaceCoreDirectory([string]$Path)
{
    $directory = Resolve-LocalDirectory $Path
    if ($directory -and
        (Test-Path -LiteralPath (Join-Path $directory 'SpaceCore.dll') -PathType Leaf -ErrorAction SilentlyContinue))
    {
        return $directory
    }
    return $null
}

function Get-SavedPath($Saved, [string]$Name)
{
    if ($null -ne $Saved)
    {
        $property = $Saved.PSObject.Properties[$Name]
        if ($null -ne $property -and $property.Value -is [string]) { return $property.Value }
    }
    return $null
}

function Find-GameDirectories
{
    # Only use standard install hints and Steam library metadata; never scan entire drives.
    $steamRoots = @()
    foreach ($key in @('HKCU:\Software\Valve\Steam',
        'HKLM:\SOFTWARE\Valve\Steam', 'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam'))
    {
        $registry = Get-ItemProperty -LiteralPath $key -ErrorAction SilentlyContinue
        if ($null -eq $registry) { continue }
        foreach ($name in @('SteamPath', 'InstallPath'))
        {
            $value = Get-SavedPath $registry $name
            if ($value) { $steamRoots += $value }
        }
    }
    foreach ($programRoot in @($env:ProgramFiles, ([Environment]::GetEnvironmentVariable('ProgramFiles(x86)'))))
    {
        if ([string]::IsNullOrWhiteSpace($programRoot)) { continue }
        $root = Resolve-LocalDirectory $programRoot
        if (-not $root) { continue }
        $steamRoots += (Join-Path $root 'Steam')
        foreach ($suffix in @('GOG Galaxy\Games\Stardew Valley', 'GOG Games\Stardew Valley'))
        {
            $game = Resolve-GameDirectory (Join-Path $root $suffix)
            if ($game) { $game }
        }
    }
    foreach ($steamRoot in @($steamRoots | Sort-Object -Unique))
    {
        $root = Resolve-LocalDirectory $steamRoot
        if (-not $root) { continue }
        $libraries = @($root)
        $libraryFile = Join-Path $root 'steamapps\libraryfolders.vdf'
        if (Test-Path -LiteralPath $libraryFile -PathType Leaf -ErrorAction SilentlyContinue)
        {
            try
            {
                $vdf = Get-Content -Raw -LiteralPath $libraryFile
                # Current VDF entries use "path"; older entries used a numeric key.
                foreach ($match in [regex]::Matches($vdf, '(?im)^\s*"(?:path|\d+)"\s*"([^"]+)"'))
                {
                    $value = $match.Groups[1].Value.Replace('\\', '\')
                    if ([IO.Path]::IsPathRooted($value)) { $libraries += $value }
                }
            }
            catch { Write-Warning "Unable to read Steam library metadata: $libraryFile" }
        }
        foreach ($library in @($libraries | Sort-Object -Unique))
        {
            $libraryRoot = Resolve-LocalDirectory $library
            if (-not $libraryRoot) { continue }
            $game = Resolve-GameDirectory (Join-Path $libraryRoot 'steamapps\common\Stardew Valley')
            if ($game) { $game }
        }
    }
}

function Read-InstallDirectory([string]$Prompt, [scriptblock]$Resolve, [string]$InvalidMessage)
{
    while ($true)
    {
        $entered = Read-Host $Prompt
        if ([string]::IsNullOrWhiteSpace($entered)) { throw 'Path selection cancelled.' }
        $resolved = & $Resolve $entered
        if ($resolved) { return $resolved }
        Write-Warning $InvalidMessage
    }
}

$saved = $null
if (Test-Path -LiteralPath $localPathFile -PathType Leaf -ErrorAction SilentlyContinue)
{
    try { $saved = Get-Content -Raw -LiteralPath $localPathFile | ConvertFrom-Json }
    catch { Write-Warning "Ignoring unreadable local path configuration: $localPathFile" }
}

$resolvedGame = Resolve-GameDirectory $GamePath
if (-not $resolvedGame -and -not [string]::IsNullOrWhiteSpace($GamePath))
{
    $message = "GamePath is not a Stardew Valley installation with SMAPI: '$GamePath'."
    if ($gamePathExplicit -and -not $Interactive) { throw $message }
    Write-Warning $message
}
if (-not $resolvedGame -and -not $gamePathExplicit)
{
    $resolvedGame = Resolve-GameDirectory (Get-SavedPath $saved 'GamePath')
    if (-not $resolvedGame)
    {
        $games = @()
        try { $games = @(Find-GameDirectories | Sort-Object -Unique) }
        catch { Write-Warning 'Automatic game installation detection failed; specify the installation directory manually.' }
        if ($games.Count -eq 1) { $resolvedGame = $games[0] }
        elseif ($games.Count -gt 1)
        {
            Write-Host 'Multiple Stardew Valley installations detected; select the one to build against:'
            $games | ForEach-Object { Write-Host "  $_" }
        }
    }
}
if (-not $resolvedGame)
{
    if (-not $Interactive)
    {
        throw 'GamePath could not be resolved. Supply -GamePath <game installation with SMAPI> or run package.bat interactively.'
    }
    $resolvedGame = Read-InstallDirectory 'Enter Stardew Valley installation directory (blank to cancel)' { param($Path) Resolve-GameDirectory $Path } 'Invalid game directory: Stardew Valley and StardewModdingAPI.dll must be installed there. Do not enter the project out directory.'
}
$GamePath = $resolvedGame

$resolvedSpaceCore = Resolve-SpaceCoreDirectory $SpaceCorePath
if (-not $resolvedSpaceCore -and -not [string]::IsNullOrWhiteSpace($SpaceCorePath))
{
    $message = "SpaceCore.dll was not found in '$SpaceCorePath'."
    if ($spaceCorePathExplicit -and -not $Interactive) { throw $message }
    Write-Warning $message
}
if (-not $resolvedSpaceCore -and -not $spaceCorePathExplicit)
{
    # Reuse a cached SpaceCore location only when the cached game matches the selected game.
    $savedGame = Resolve-GameDirectory (Get-SavedPath $saved 'GamePath')
    if ($savedGame -and $savedGame -eq $GamePath)
    {
        $resolvedSpaceCore = Resolve-SpaceCoreDirectory (Get-SavedPath $saved 'SpaceCorePath')
    }
    if (-not $resolvedSpaceCore)
    {
        $modsRoot = Join-Path $GamePath 'Mods'
        $resolvedSpaceCore = Resolve-SpaceCoreDirectory (Join-Path $modsRoot 'SpaceCore')
        if (-not $resolvedSpaceCore -and (Test-Path -LiteralPath $modsRoot -PathType Container -ErrorAction SilentlyContinue))
        {
            $locations = @(Get-ChildItem -LiteralPath $modsRoot -Recurse -File -Filter 'SpaceCore.dll' -ErrorAction SilentlyContinue |
                ForEach-Object { $_.DirectoryName } | Sort-Object -Unique)
            if ($locations.Count -eq 1) { $resolvedSpaceCore = Resolve-SpaceCoreDirectory $locations[0] }
            elseif ($locations.Count -gt 1)
            {
                Write-Host 'Multiple SpaceCore copies detected in Mods; select the intended directory:'
                $locations | ForEach-Object { Write-Host "  $_" }
            }
        }
    }
}
if (-not $resolvedSpaceCore)
{
    if (-not $Interactive)
    {
        throw 'SpaceCore.dll could not be resolved. Supply -SpaceCorePath <directory containing SpaceCore.dll> or run package.bat interactively.'
    }
    $resolvedSpaceCore = Read-InstallDirectory 'Enter directory containing SpaceCore.dll (blank to cancel)' { param($Path) Resolve-SpaceCoreDirectory $Path } 'Invalid SpaceCore directory: SpaceCore.dll is missing.'
}
$SpaceCorePath = $resolvedSpaceCore

Write-Host "Game directory:      $GamePath"
Write-Host "SpaceCore directory: $SpaceCorePath"

# Only interactive runs remember validated paths. The JSON is ignored by Git and is not packaged.
if ($Interactive)
{
    try
    {
        [ordered]@{ GamePath = $GamePath; SpaceCorePath = $SpaceCorePath } |
            ConvertTo-Json | Set-Content -LiteralPath $localPathFile -Encoding UTF8
    }
    catch { Write-Warning "Unable to remember local paths: $localPathFile" }
}

if ($ValidatePathsOnly)
{
    Write-Host 'Build paths validated; no build or packaging performed.'
    return
}

$hostSource = Join-Path $repoRoot "StardewGenetics.Host\bin\$configuration\net6.0"
$baseSource = Join-Path $repoRoot "StardewGenetics.Base\bin\$configuration\net6.0"
$coreSource = Join-Path $repoRoot "StardewGenetics.Core\bin\$configuration\net6.0"

function Assert-Package([bool]$Condition, [string]$Message)
{
    if (-not $Condition)
    {
        throw "Package validation failed: $Message"
    }
}

function Get-RelativeFiles([string]$Root)
{
    $prefixLength = $Root.TrimEnd('\', '/').Length + 1
    return @(Get-ChildItem -LiteralPath $Root -Recurse -File |
        ForEach-Object { $_.FullName.Substring($prefixLength).Replace('\', '/') } |
        Sort-Object)
}

Write-Host "Building StardewGenetics.sln ($configuration, Rebuild)..."
& dotnet build (Join-Path $repoRoot 'StardewGenetics.sln') -c $configuration -t:Rebuild `
    -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false `
    "-p:GamePath=$GamePath" "-p:SpaceCorePath=$SpaceCorePath"
if ($LASTEXITCODE -ne 0)
{
    throw "Solution build failed with exit code $LASTEXITCODE."
}

$hostFiles = @(
    'manifest.json',
    'StardewGenetics.Host.dll',
    'StardewGenetics.Core.dll',
    'StardewGenetics.Host.deps.json',
    'assets/sprites/auto_gamete.png'
)
$baseFiles = @(
    'manifest.json',
    'StardewGenetics.Base.dll',
    'StardewGenetics.Base.deps.json',
    'assets/genetics.json',
    'assets/default_crop_templates.json',
    'assets/breeding.json',
    'assets/evaluation.json',
    'assets/seed_pricing.json',
    'assets/npc_preferences.json',
    'assets/founder_sources.json',
    'assets/breeding_commissions.json',
    'assets/views/GeneticsBrowser.sml',
    'assets/views/Codex.sml',
    'assets/views/MaterialDetail.sml',
    'assets/views/GeneBank.sml',
    'assets/views/BreedingWorkbench.sml',
    'assets/views/EngineeringWorkbench.sml',
    'assets/views/GameteEngineeringWorkbench.sml',
    'assets/sprites/codex.png',
    'assets/sprites/codex.json',
    'assets/sprites/workbench.png',
    'assets/sprites/gene_engineering_workbench.png',
    'assets/sprites/carriers.png',
    'assets/sprites/seedlings.png',
    'assets/sprites/breeding.png',
    'assets/sprites/breeding.json',
    'assets/sprites/genetics_skill.png',
    'assets/sprites/genetics_skill.json',
    'i18n/default.json',
    'i18n/zh.json'
)

foreach ($relative in $hostFiles)
{
    $path = Join-Path $hostSource $relative
    Assert-Package (Test-Path -LiteralPath $path -PathType Leaf) "missing Host Release output '$relative'."
}
foreach ($relative in $baseFiles)
{
    $path = Join-Path $baseSource $relative
    Assert-Package (Test-Path -LiteralPath $path -PathType Leaf) "missing Base Release output '$relative'."
}

$hostManifestPath = Join-Path $hostSource 'manifest.json'
$baseManifestPath = Join-Path $baseSource 'manifest.json'
$hostManifest = Get-Content -Raw -LiteralPath $hostManifestPath | ConvertFrom-Json
$baseManifest = Get-Content -Raw -LiteralPath $baseManifestPath | ConvertFrom-Json

Assert-Package ($hostManifest.UniqueID -eq 'StardewGenetics.Host') "Host manifest UniqueID must be StardewGenetics.Host."
Assert-Package ($hostManifest.EntryDll -eq 'StardewGenetics.Host.dll') "Host manifest EntryDll must be StardewGenetics.Host.dll."
Assert-Package ($hostManifest.MinimumApiVersion -eq '4.0.0') "Host manifest MinimumApiVersion must be 4.0.0."
Assert-Package ($null -eq $hostManifest.PSObject.Properties['Dependencies']) "Host manifest must not declare mod dependencies."
Assert-Package ($null -eq $hostManifest.PSObject.Properties['UpdateKeys']) "Host manifest must not declare UpdateKeys."

$version = [string]$hostManifest.Version
Assert-Package (-not [string]::IsNullOrWhiteSpace($version)) "Host manifest Version is missing."
Assert-Package ([string]$baseManifest.Version -eq $version) "Host and Base manifest versions must match."
Assert-Package ($baseManifest.UniqueID -eq 'StardewGenetics.Base') "Base manifest UniqueID must be StardewGenetics.Base."
Assert-Package ($baseManifest.EntryDll -eq 'StardewGenetics.Base.dll') "Base manifest EntryDll must be StardewGenetics.Base.dll."
Assert-Package ($baseManifest.MinimumApiVersion -eq '4.0.0') "Base manifest MinimumApiVersion must be 4.0.0."
Assert-Package ($null -eq $baseManifest.PSObject.Properties['UpdateKeys']) "Base manifest must not declare UpdateKeys."

$dependencies = @($baseManifest.Dependencies)
$hostDependency = @($dependencies | Where-Object { $_.UniqueID -eq 'StardewGenetics.Host' })
Assert-Package ($hostDependency.Count -eq 1 -and $hostDependency[0].IsRequired -eq $true) `
    "Base manifest must require StardewGenetics.Host."
$uiDependency = @($dependencies | Where-Object { $_.UniqueID -eq 'focustense.StardewUI' })
Assert-Package ($uiDependency.Count -eq 1 -and $uiDependency[0].IsRequired -eq $true -and
    $uiDependency[0].MinimumVersion -eq '0.6.4-unofficial-mushymato.1') `
    "Base manifest must require focustense.StardewUI >= 0.6.4-unofficial-mushymato.1."
$spaceCoreDependency = @($dependencies | Where-Object { $_.UniqueID -eq 'spacechase0.SpaceCore' })
Assert-Package ($spaceCoreDependency.Count -eq 1 -and $spaceCoreDependency[0].IsRequired -eq $true -and
    $spaceCoreDependency[0].MinimumVersion -eq '1.28.4') `
    "Base manifest must require spacechase0.SpaceCore >= 1.28.4."
Assert-Package ($dependencies.Count -eq 3) "Base manifest must declare exactly Host, StardewUI Continued and SpaceCore dependencies."

$coreBuiltPath = Join-Path $coreSource 'StardewGenetics.Core.dll'
$coreInHostPath = Join-Path $hostSource 'StardewGenetics.Core.dll'
$coreBuiltHash = (Get-FileHash -LiteralPath $coreBuiltPath -Algorithm SHA256).Hash
$coreInHostHash = (Get-FileHash -LiteralPath $coreInHostPath -Algorithm SHA256).Hash
Assert-Package ($coreBuiltHash -eq $coreInHostHash) `
    "Host output StardewGenetics.Core.dll does not match the Core Release build output."

if (Test-Path -LiteralPath $stageRoot)
{
    Remove-Item -LiteralPath $stageRoot -Recurse -Force
}
$hostStage = Join-Path $stageRoot 'StardewGenetics.Host'
$baseStage = Join-Path $stageRoot 'StardewGenetics.Base'
New-Item -ItemType Directory -Path $hostStage -Force | Out-Null
New-Item -ItemType Directory -Path $baseStage -Force | Out-Null

foreach ($relative in $hostFiles)
{
    $destination = Join-Path $hostStage $relative
    $parent = Split-Path -Parent $destination
    if (-not (Test-Path -LiteralPath $parent))
    {
        New-Item -ItemType Directory -Path $parent -Force | Out-Null
    }
    Copy-Item -LiteralPath (Join-Path $hostSource $relative) -Destination $destination
}
foreach ($relative in $baseFiles)
{
    $destination = Join-Path $baseStage $relative
    $parent = Split-Path -Parent $destination
    if (-not (Test-Path -LiteralPath $parent))
    {
        New-Item -ItemType Directory -Path $parent -Force | Out-Null
    }
    Copy-Item -LiteralPath (Join-Path $baseSource $relative) -Destination $destination
}

$actualHostFiles = Get-RelativeFiles $hostStage
$actualBaseFiles = Get-RelativeFiles $baseStage
Assert-Package (($actualHostFiles -join "`n") -eq ((@($hostFiles) | Sort-Object) -join "`n")) `
    "Host package layout does not match the expected file list: $($actualHostFiles -join ', ')."
Assert-Package (($actualBaseFiles -join "`n") -eq ((@($baseFiles) | Sort-Object) -join "`n")) `
    "Base package layout does not match the expected file list: $($actualBaseFiles -join ', ')."

$allNames = @(Get-ChildItem -LiteralPath $stageRoot -Recurse -File | ForEach-Object { $_.Name })
foreach ($forbidden in @(
    'StardewGenetics.dll',
    'StardewUI.dll',
    'SpaceCore.dll',
    'ContentPatcher.dll',
    'GenericModConfigMenu.dll',
    'StardewValley.dll',
    'StardewModdingAPI.dll',
    '0Harmony.dll',
    'HarmonyLib.dll',
    'host-secret.bin'
))
{
    Assert-Package (-not ($allNames -contains $forbidden)) "package contains forbidden file '$forbidden'."
}
Assert-Package (-not ($allNames | Where-Object { $_ -like '*.pdb' -or $_ -like '*.Tests.dll' })) `
    "package contains PDB or test assemblies."
Assert-Package (-not (Test-Path -LiteralPath (Join-Path $hostStage 'StardewGenetics.Base.dll'))) `
    "Host package must not contain Base assemblies."
Assert-Package (-not (Test-Path -LiteralPath (Join-Path $baseStage 'StardewGenetics.Host.dll')) -and
    -not (Test-Path -LiteralPath (Join-Path $baseStage 'StardewGenetics.Core.dll'))) `
    "Base package must not redistribute Host or Core assemblies."

$zipPath = Join-Path $outRoot "$packageName-$version.zip"
if (Test-Path -LiteralPath $zipPath)
{
    Remove-Item -LiteralPath $zipPath -Force
}
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [System.IO.Compression.ZipFile]::Open($zipPath, [System.IO.Compression.ZipArchiveMode]::Create)
try
{
    foreach ($rootName in @('StardewGenetics.Host', 'StardewGenetics.Base'))
    {
        $rootPath = Join-Path $stageRoot $rootName
        foreach ($relative in (Get-RelativeFiles $rootPath))
        {
            $entryName = "$rootName/$relative"
            [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
                $zip, (Join-Path $rootPath $relative), $entryName,
                [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
        }
    }
}
finally
{
    $zip.Dispose()
}
$expectedZipEntries = @(
    ($hostFiles | ForEach-Object { "StardewGenetics.Host/$_" }) +
    ($baseFiles | ForEach-Object { "StardewGenetics.Base/$_" }) |
    Sort-Object
)
$zip = [System.IO.Compression.ZipFile]::OpenRead($zipPath)
try
{
    $zipEntries = @($zip.Entries |
        Where-Object { -not $_.FullName.EndsWith('/') } |
        ForEach-Object { $_.FullName.Replace('\', '/') } |
        Sort-Object)
    Assert-Package (($zipEntries -join "`n") -eq ($expectedZipEntries -join "`n")) `
        "Zip entries do not match the expected package layout."
}
finally
{
    $zip.Dispose()
}

Write-Host "Package directory: $stageRoot"
Write-Host "Package zip:       $zipPath"
Write-Host "Host files:        $($actualHostFiles -join ', ')"
Write-Host "Base files:        $($actualBaseFiles -join ', ')"
Write-Host "Package layout validation passed."
