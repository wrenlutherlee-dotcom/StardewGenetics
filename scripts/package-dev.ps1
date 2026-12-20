# Builds the shared Release baseline and assembles the minimal development package.
# Package layout (extract directly into an isolated SMAPI Mods directory):
#   StardewGenetics.Host/  manifest.json, StardewGenetics.Host.dll, StardewGenetics.Core.dll, StardewGenetics.Host.deps.json
#   StardewGenetics.Base/  manifest.json, StardewGenetics.Base.dll, StardewGenetics.Base.deps.json, assets/, i18n/
# Third-party dependencies (StardewUI Continued, SpaceCore, optional Content Patcher) are installed separately.
# SpaceCore 1.28.4+ is required at runtime and referenced at build time via the configurable SpaceCorePath.

param(
    [string]$GamePath = $env:GamePath,
    [string]$SpaceCorePath = $env:SpaceCorePath
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$repoRoot = Split-Path -Parent $PSScriptRoot
$outRoot = Join-Path $repoRoot 'out'
$packageName = 'StardewGenetics.Dev'
$stageRoot = Join-Path $outRoot $packageName
$configuration = 'Release'

# Machine-specific directories are supplied by the caller; never hard-code them.
if ([string]::IsNullOrWhiteSpace($GamePath))
{
    throw "GamePath is required. Use -GamePath <installation-directory> or set the GamePath environment variable."
}
if (-not (Test-Path -LiteralPath $GamePath -PathType Container))
{
    throw "GamePath is not a directory: $GamePath"
}
$GamePath = (Resolve-Path -LiteralPath $GamePath).Path
if ([string]::IsNullOrWhiteSpace($SpaceCorePath))
{
    $SpaceCorePath = Join-Path $GamePath 'Mods\SpaceCore'
}
if (-not (Test-Path -LiteralPath (Join-Path $SpaceCorePath 'SpaceCore.dll') -PathType Leaf))
{
    throw "SpaceCore.dll was not found in '$SpaceCorePath'. Set -SpaceCorePath or the SpaceCorePath environment variable."
}
$SpaceCorePath = (Resolve-Path -LiteralPath $SpaceCorePath).Path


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
    'StardewGenetics.Host.deps.json'
)
$baseFiles = @(
    'manifest.json',
    'StardewGenetics.Base.dll',
    'StardewGenetics.Base.deps.json',
    'assets/genetics.json',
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
