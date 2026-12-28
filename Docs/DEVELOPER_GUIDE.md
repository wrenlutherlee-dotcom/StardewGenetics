# Stardew Genetics — Developer Guide (Framework Developer Preview)

> **Alpha.2 update (2026-12-20):** The B6.5 examples below describe a historical baseline. See [API.md](API.md) for the current contracts. Alpha.2 targets single-player only. Multiplayer and split-screen writes/synchronization remain suspended, `RealRemoteWritesEnabled=false`; single-player experience settlement and daily practice summaries are enabled. Ordinary wild forage and mixed/seasonal wild seeds are not automatically managed. Existing genetic wild materials remain compatible.
>
> `RegisterGameplayUnlock` accepts only Nursery, ArtificialHybridization, BatchClaim, UprootPlant and ExperimentalPlanting; use `RegisterEngineeringUnlock` for Extraction and GeneEditing. Nursery/hybridization preview and submission construct the same policy context; submission still independently validates permissions.
>
> Double-click `package.bat` on Windows to resolve installation paths automatically (explicit parameters, valid environment settings, local cache, then Steam/common install hints and the selected game's Mods folder). Invalid or ambiguous paths prompt for manual selection. The game and SMAPI assemblies and `SpaceCore.dll` must exist in the respective directories. Interactive runs remember validated paths in the ignored `.packaging.local.json` file. Direct calls via `./scripts/package-dev.ps1 -GamePath "<GamePath>" -SpaceCorePath "<SpaceCorePath>"` remain non-interactive by default; use `-Interactive` for prompts/cache or `-ValidatePathsOnly` for path checking without a build. Game and third-party DLLs and the local cache are not distributed.

[English](DEVELOPER_GUIDE.md) | [简体中文](DEVELOPER_GUIDE.zh-CN.md)

> **Source baseline (Git SHA):** `f218a78004fbb090f4664fec8eac0384635acc47` (`feature/core-extraction-opencode`, B6.4 baseline; this guide includes B6.5 changes on top of that baseline)
> **Current distribution version:** `1.0.0-alpha.4` (public API remains `0.3.0-alpha`)
> **Public API version:** `0.3.0-alpha` (`GeneticsApiVersion.Current`, `IGeneticsHostApi.ApiVersion`, `HostApiStatus.ApiVersion`)
> **Status:** Framework Developer Preview — APIs, DTOs, content formats and save formats may change; no long-term source/binary compatibility is promised.
> **Historical guide baseline date:** 2026-12-19

This guide describes how third-party SMAPI mod and content-pack developers integrate with the Stardew Genetics Core/Host framework. The English document is the primary external version; the Chinese document is a parallel translation with the same structure, examples and technical semantics. If any existing document disagrees with the actual production source, the current branch source and current public API document are authoritative. Do not infer planned or legacy behavior from older documents or from the frozen 0.8.x source tree.

---

## 1. Introduction

Stardew Genetics is a genetics and breeding framework for *Stardew Valley* written in C# for SMAPI. It separates the game-independent genetic domain engine (**Core**) from the SMAPI game adapter and authoritative transaction layer (**Host**). An optional official gameplay expansion (**Base**) is distributed as a separate SMAPI mod and consumes the same public Core/Host contracts that third-party mods use.

### 1.1 Positioning and design goals

- **Game-independent genetics domain:** Core owns genetic identity, genome structures, chromosomes/loci/alleles, ploidy, gamete formation and fusion, chromosome segregation/recombination, development, mutation, gene interactions, trait/dosage expression, phenotype aggregation, lineage, lifecycle/material batches, inheritance carriers and engineering planning. Core does not reference Stardew Valley, SMAPI, Harmony, Host, Base or third-party gameplay frameworks.
- **Explicit authority split:** Core computes and validates genetic state and prepares candidates. Host validates real game entities, inventory, money, save state and permissions, and commits changes through joint inventory/Core transactions with recovery evidence. Host owns protected materials, bindings, the gene bank, breeding batches, engineering execution, gameplay policy execution, persistence and multiplayer authority.
- **Deterministic and fail-closed safety:** Rules are registered during startup, validated and frozen into an effective rule fingerprint. Unknown rules, missing definitions, invalid bindings, stale revisions, unproven recovery state and guest/remote writes are rejected rather than guessed or silently repaired.
- **Data-driven extension with limited code hooks:** Most content is declarative (`genetics.json` or the final SMAPI content asset). Code extension is limited to startup registration (`IGeneticsRegistry`), species genetic kernels, and typed gameplay fee/consumption/output/unlock policies. Namespaces, duplicate checks and the startup freeze boundary apply to all of them.
- **No mandatory Base dependency:** A third-party mod can use Core/Host without installing Base. Installing Base does not make Base a general plugin, persistence, networking or transaction framework for third parties.

### 1.2 Applicable scenarios

This framework is intended for:

- Adding custom species, schemas, loci/alleles, traits, dosage effects, mutations, interactions, reproduction/development rules and item/crop mappings.
- Building custom breeding, propagation, gene-engineering, storage or genetics inspection gameplay on top of Host's authoritative APIs and read-only snapshots.
- Supplying declarative genetic content packs or Content Patcher edits of the final genetic content asset.
- Registering custom fee, material-consumption, output-quantity and engineering-unlock policies for Host gameplay operations.
- Building read-only viewers, codex-like UIs or analytics over frozen catalog/query snapshots and committed resources.

It is **not** intended for:

- Directly writing save files, checkpoints, recovery journals, Host `ModData` bindings or Core internal state.
- Replacing Host's authoritative inventory/material transaction layer with a parallel transaction or storage system.
- Editing protected game entities/materials without Host validation.
- Treating Core as a complete farming, NPC, economy, quest, UI or multiplayer gameplay layer.

### 1.3 Target developers

The guide targets SMAPI mod developers familiar with C#, .NET/SMAPI mod loading, manifests and game content assets, plus content-pack authors who only need the declarative JSON schema and startup/freeze semantics. Player installation and gameplay documentation belong in [Docs/Other](../Docs/Other) and the [Base README](../StardewGenetics.Base/README.md); this guide is for developers.

### 1.4 Framework is not complete Base gameplay

Core/Host provide **general genetic rules, authoritative host integration and public contracts**, not a finished game:

- **Base** is the official base expansion (official 46 vanilla crops, official default traits/balance/content, codex, gene bank UI, breeding workbench, engineering workbench UI, SpaceCore skill/profession integration, Base-owned progress/favorites persistence). It is an optional SMAPI mod, not part of Core/Host.
- **Without Base**, no official species, crops, items, traits, carriers, breeding recipes, engineering fees/unlocks or skills are installed. Core/Host still run, but your mod (or a content pack/final asset) must provide every definition and game asset it needs.
- Base default gameplay strategies (fees, unlocks, profession effects, breeding parameters, balance) are **Base content**, not mandatory framework rules. Third parties may define their own valid rules through the same public extension points.
- Current preview limitations (remote multiplayer writes disabled, unverified real-game integration, feature gaps) are listed in Section 12.

---

## 2. Architecture

### 2.1 Core, Host, Base and third-party responsibilities

| Layer | Deliverable | Responsibilities | Dependencies / boundaries |
|---|---|---|---|
| **Core** | `StardewGenetics.Core.dll` (net6.0 class library, shipped inside the Host folder with Host) | Domain contracts/DTOs, definitions and validation, reproduction/segregation/fusion, expression/mutation/phenotype, inheritance carriers and engineering planning/apply, lifecycle/lineage/history, persistence snapshot/transactions, Core public API contracts | No Stardew Valley, SMAPI, Harmony, Host, Base or third-party gameplay framework dependencies. Not a standalone SMAPI mod. `GeneticsCore` is an internal composition root for trusted Host integration, not a stable third-party gameplay entry. |
| **Host** | `StardewGenetics.Host` SMAPI mod (`UniqueID` = `StardewGenetics.Host`, version `0.3.0-alpha`, `MinimumApiVersion` `4.0.0`) | Loads content packs/final asset, owns SMAPI lifecycle hooks and game entity/inventory bindings, authoritative joint transactions and recovery, save gates, gene bank, breeding, engineering, gameplay policies, and the public API object returned by `GetApi()` | Depends on Core. Must not depend on Base, SpaceCore, StardewUI, GMCM or Content Patcher assemblies. Content Patcher is optional and only used through a minimal SMAPI API contract for readiness probing. Does not contain official default content or balance. |
| **Base** (optional) | `StardewGenetics.Base` SMAPI mod (`UniqueID` = `StardewGenetics.Base`, version `0.3.0-alpha`) | Official default content and gameplay (codex, gene bank UI, breeding workbench, engineering workbench, skills via SpaceCore, Base-owned gameplay persistence) | Depends on Host, StardewUI Continued (`focustense.StardewUI` >= `0.6.4-unofficial-mushymato.1`) and SpaceCore (`spacechase0.SpaceCore` >= `1.28.4`). Uses Core/Host public APIs. Not required by Core, Host or third-party mods. |
| **Third-party mod / content pack** | Your SMAPI mod and/or content pack | Provides its own definitions, content, game items, gameplay loops/UI, policies and persistence; consumes public Core/Host contracts | Declare manifest dependency on `StardewGenetics.Host` when using Host. Never add a dependency on `StardewGenetics.Core` as a SMAPI mod. Do not copy Host/Core DLLs into your mod. Never bypass Host authority for protected entities/materials. |

Dependency direction:

```text
Third-party SMAPI mod / content pack ──▶ Host (SMAPI mod) ──▶ Core (net6.0 library)
Base (optional official expansion)  ──▶ Host (SMAPI mod) ──▶ Core (net6.0 library)
Base may also use its own approved gameplay frameworks (StardewUI Continued, SpaceCore, Content Patcher) directly.
Core never depends on Host, Base, SMAPI, game assemblies or third-party frameworks.
Host never depends on Base or SpaceCore and does not recognize Base profession IDs.
```

### 2.2 Public contracts versus internal implementation

**Formal third-party entry points (use these):**

- **Host public API via SMAPI `GetApi`** with mod ID `StardewGenetics.Host`:
  - `IGeneticsHostApi` (status, startup registration, query, resources, mappings, events, restricted operations, authorized view)
  - `IGeneticsHostEntityInspection` (read-only real Item/Crop binding inspection)
  - `IGeneticsHostGeneBank` (authoritative gene bank snapshots, restricted operations, carrier query)
  - `IGeneticsHostBreeding` (authoritative breeding snapshots and restricted operations)
  - `IGeneticsHostGameplayPolicies` (read policies, register policies in startup window, preview quotes)
  - `IGeneticsHostEngineering` (authoritative engineering preview/execute, backpack loaded-carrier read-only projection, and preview phenotype prediction projection)
  - `IGeneticsHostPolicyRegistry` (passed into `RegisterGameplayPolicies` callback only)
- **Content registration entry points:**
  - A SMAPI content pack with `ContentPackFor.UniqueID = "StardewGenetics.Host"` and a root `genetics.json`, or
  - The final SMAPI asset `StardewGenetics.Host/GeneticsContent` (constant `GeneticsContentAsset.Name`), type `Dictionary<string, StardewGenetics.Core.Content.GeneticContentPack>`; Base and Content Patcher `EditData` both use this asset, or
  - The `IGeneticsHostApi.RegisterStartup(ownerId, callback)` startup callback receiving an owner-scoped `IGeneticsRegistry` before rules freeze.
- **Core data/query contracts** in `StardewGenetics.Core.*` namespaces (for example `GeneticRecord`, `GeneticMaterial`, `GeneticsCatalog`, `GeneticEvent`, DTOs, enums) referenced through Host-exposed query/resource/event/registration APIs.

**Internal or host-only implementation (do not call, reflect on, or depend on):**

- Host internal executors/services/planners/protocols: `HostJointTransactionExecutor`, `HostJointRecoveryJournal`, `HostGeneBankService`, `HostBreedingService`, `HostEngineeringService`, `HostNetworkSession`, `HostRemoteTransactionCoordinator`, `SmapiNetworkAdapter`, `StartupApi` constructor/internal members, etc.
- Host-managed `ModData` keys (`StardewGenetics.Host/material`, `StardewGenetics.Host/inheritanceCarrier`) and internal binding JSON formats. They are physical binding implementation, not an extension contract.
- Save/checkpoint data (`StardewGenetics.Host/CheckpointV1`, `StardewGenetics.Host/SaveConfirmationV1`, `StardewGenetics.Host/GroundSaveOmissionsV1`, `genetics-checkpoint`), recovery journal files under the save-adjacent `StardewGenetics.Recovery/` directory (legacy `joint-recovery/` files are copied there on load), `host-secret.bin`, and internal `ExtensionDataStore` keys (`gene-bank-v1`, `breeding-v1`, `gameplay-policy-remainders-v1`). Do not read, edit or clear them yourself.
- `GeneticsCore` direct construction/mutation, `GeneticsApiSession`/`OperationSession`/`ResourceSession`/`EventSession`/`RegistrationSession` construction, `LifecycleService`/`LineageService`/`InitialMaterialFactory` direct mutation, and other trusted-host assembly helpers. They are public types for the trusted Host integration, not third-party SMAPI gameplay entry points.
- The legacy `StardewGenetics/` project (`UniqueID` `StardewGenetics.Core`, version `0.8.2`) is a frozen 0.8.x reference excluded from the production solution. Do not install it. Host detects a loaded mod with ID `StardewGenetics.Core` and disables itself (`Legacy preview detected. Development host disabled.`).

### 2.3 Startup and initialization lifecycle

1. SMAPI calls Host `Entry`: Host creates the single public API object (`StartupApi`) and returns it from `GetApi()`.
2. On early update ticks, if Content Patcher is installed, Host probes its public `IsConditionsApiReady` property through a minimal SMAPI API contract (`GetApi`, no Content Patcher assembly reference). It waits up to 300 update ticks and fails closed on timeout; if Content Patcher is not installed it proceeds immediately.
3. Host loads owned SMAPI content packs (`genetics.json`) and the final asset `StardewGenetics.Host/GeneticsContent`, then loads/validates/registers all declarative content through `ContentPackLoader`. Any content error means no candidate runtime is published.
4. Host registers its two built-in game effect contracts (`StardewGenetics.Host.effect.growth_speed`, `StardewGenetics.Host.effect.flower_color`), then executes `RegisterStartup` callbacks in deterministic owner-ID order.
5. Inside this window a mod may call `IGeneticsHostGameplayPolicies.RegisterGameplayPolicies` to register policies; Host freezes policy registrations.
6. Host calls `GeneticsCore.FreezeRules()`: all registries freeze, cross-references are validated and the effective rule fingerprint is computed. Any exception in a callback or freeze failure aborts Host startup.
7. Host completes runtime initialization (runtime revision fingerprint, Harmony patches). Only after all of this succeeds does Host publish `GetQuery()` and raise `RegistrationCompleted` once, and `GetStatus().IsInitialized` becomes `true`.
8. On save load, the main player/Host opens the save session, checkpoint, recovery journal and event/resource sessions; `SaveSessionChanged` reports `Available` / `Saving` / `Saved` / `Frozen` / `Unavailable`. Guests initialize read-only runtime and do not open host save sessions or events.

Practical timing for third-party mods: acquire the API and (if needed) call `RegisterStartup` in `GameLaunched`; register gameplay policies inside the startup callback; subscribe to `RegistrationCompleted` before requesting registration; use `GetQuery()` only after `GetStatus().IsInitialized` or `RegistrationCompleted`; access save-scoped resources/events/operations only when the save session is available.

---

## 3. Installation

### 3.1 Game, SMAPI and runtime requirements (players)

- **Verified local baseline:** *Stardew Valley* `1.6.15` (`1.6.15.24356`), SMAPI `4.5.2`, Windows. Other game/SMAPI combinations have not been verified.
- **Declared minimums:** Host `manifest.json` declares `MinimumApiVersion` `4.0.0`, no `MinimumGameVersion` and no mod dependencies. Base declares `MinimumApiVersion` `4.0.0` and three required dependencies below. Because Host uses 1.6-era game APIs and the project builds/tests against 1.6.15, treat 1.6.15 + SMAPI 4.5.2 as the verified baseline, not as a guarantee for older versions.
- **Host runtime dependencies:** only SMAPI and the Host distribution files. Host does **not** require Base, StardewUI Continued, SpaceCore, GMCM or Content Patcher. Content Patcher is optional: when installed, Host uses it only for final-asset editing compatibility and readiness waiting.
- **Host distribution layout (`StardewGenetics.Host/`):** `manifest.json`, `StardewGenetics.Host.dll`, `StardewGenetics.Core.dll`, `StardewGenetics.Host.deps.json`. Core is shipped inside this folder as a library; it is not a separate SMAPI mod and must not be installed separately.
- **Do not install the legacy 0.8.x mod:** a mod with `UniqueID` `StardewGenetics.Core` (the old `StardewGenetics/manifest.json` project) causes Host to disable itself on startup.
- **Base runtime (only if you use Base):** install the separate `StardewGenetics.Base/` folder plus its required dependencies:
  - `StardewGenetics.Host` (required)
  - `focustense.StardewUI` — StardewUI Continued, minimum version `0.6.4-unofficial-mushymato.1` (Nexus Mods 43861)
  - `spacechase0.SpaceCore` — minimum version `1.28.4`
  Base does not bundle Host, Core, StardewUI or SpaceCore assemblies.
- **Unified development package (maintainers/testers):** `scripts/package-dev.ps1` rebuilds the solution in Release and assembles `out/StardewGenetics.Dev/StardewGenetics.Host/` and `out/StardewGenetics.Dev/StardewGenetics.Base/` plus a zip. It does not deploy to the game directory and does not include third-party DLLs.

### 3.2 Development environment and assembly references

- **Target framework:** Core, Host and Base target `net6.0`.
- **Verified local SDK:** Core and Host have been built locally with **.NET SDK 8.0.428** on Windows. The repository does not commit a `global.json` and does not declare a formal SDK support matrix; compatibility with other SDK versions is not verified or promised. Use an SDK able to build `net6.0` projects (newer SDKs may emit `NETSDK1138` end-of-life warnings for `net6.0`, which are not build failures).
- **Game/SMAPI references for builds:** the projects use `Pathoschild.Stardew.ModBuildConfig` `4.4.0`, which discovers the game installation or accepts `-p:GamePath="<path to Stardew Valley>"`.
- **Reference built Host/Core assemblies in your mod with `Private=false`:** your mod must compile against `StardewGenetics.Host.dll` and `StardewGenetics.Core.dll` from the Host distribution (or local build output), but must **not** copy them into your mod folder. At runtime SMAPI loads your mod alongside Host's assemblies.
- **Build commands used by the repository (for reference):**

```powershell
dotnet build StardewGenetics.Core/StardewGenetics.Core.csproj -c Release -p:IncludeLegacyReference=false
dotnet build StardewGenetics.Host/StardewGenetics.Host.csproj -c Release -t:Rebuild -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false
```

For Base builds, SpaceCore must also be available locally (`SpaceCorePath`, defaulting to `$(GamePath)\Mods\SpaceCore`).

**Example third-party mod project file** (`Example.GeneticsAddon.csproj`):

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net6.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <AssemblyName>Example.GeneticsAddon</AssemblyName>
    <RootNamespace>Example.GeneticsAddon</RootNamespace>
    <!-- Point this at the folder containing the built/installed Host and Core DLLs. -->
    <StardewGeneticsHostDir Condition="'$(StardewGeneticsHostDir)' == ''">..\StardewGenetics.Host</StardewGeneticsHostDir>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Pathoschild.Stardew.ModBuildConfig" Version="4.4.0" />
    <Reference Include="StardewGenetics.Host">
      <HintPath>$(StardewGeneticsHostDir)\StardewGenetics.Host.dll</HintPath>
      <Private>false</Private>
    </Reference>
    <Reference Include="StardewGenetics.Core">
      <HintPath>$(StardewGeneticsHostDir)\StardewGenetics.Core.dll</HintPath>
      <Private>false</Private>
    </Reference>
  </ItemGroup>
</Project>
```

### 3.3 Manifest dependency declaration

**Code mod using Host API (`manifest.json`):**

```json
{
  "Name": "Example Genetics Addon",
  "Author": "Example Author",
  "Version": "1.0.0",
  "Description": "Minimal third-party Stardew Genetics addon example.",
  "UniqueID": "Example.GeneticsAddon",
  "EntryDll": "Example.GeneticsAddon.dll",
  "MinimumApiVersion": "4.0.0",
  "Dependencies": [
    { "UniqueID": "StardewGenetics.Host", "IsRequired": true }
  ]
}
```

- `UniqueID` is your installed owner ID. It must be used consistently as `ownerId` in Host API calls and as the namespace prefix of every definition you register (`<OwnerId>.<resource>`).
- Do not declare `StardewGenetics.Core` as a SMAPI dependency (it is a library, not a mod; the legacy mod with that ID conflicts with Host).
- Do not declare Base, StardewUI Continued, SpaceCore or Content Patcher unless your own mod actually uses them. This guide's examples depend only on Host.

**Content pack (`manifest.json` + `genetics.json` in the pack root):**

```json
{
  "Name": "Example Genetics Content",
  "Author": "Example Author",
  "Version": "1.0.0",
  "Description": "Minimal Stardew Genetics content pack example.",
  "UniqueID": "Example.GeneticsContent",
  "ContentPackFor": {
    "UniqueID": "StardewGenetics.Host"
  }
}
```

- The content pack `UniqueID` must equal `OwnerId` inside `genetics.json`.
- Content Patcher packs are separate packs (`ContentPackFor.UniqueID = "Pathoschild.ContentPatcher"`); they can edit the final asset `StardewGenetics.Host/GeneticsContent` with `EditData`. Host does not reference Content Patcher assemblies and does not parse its patches; it consumes the final SMAPI asset.

### 3.4 Core/Host/Base installation relationship

- **Core** is never installed as an independent SMAPI mod. It travels with Host.
- **Host** is the framework runtime mod. Install Host if your mod uses any genetics API or wants Host-managed lifecycle/content.
- **Base** is an optional separate mod depending on Host plus StardewUI Continued and SpaceCore. Third-party mods should not require Base unless they intentionally consume Base's official content/gameplay. A third-party mod installed with Host only is a supported architecture; Base not installed simply means no official default content or Base gameplay policies exist.
- **Player runtime vs developer SDK:** players need SMAPI, built mod files and (optionally) Base and its dependencies. They do not need the .NET SDK, source tree, ModBuildConfig, Content Patcher (unless another mod requires it) or SpaceCore/StardewUI (unless Base is installed).

---

## 4. Quick Start

This minimal third-party mod depends only on Host, requests no Base content, and safely handles Host API unavailability, version mismatch, missing capabilities and failed startup registration.

### 4.1 `manifest.json`

```json
{
  "Name": "Example Genetics Addon",
  "Author": "Example Author",
  "Version": "1.0.0",
  "Description": "Minimal third-party Stardew Genetics addon example.",
  "UniqueID": "Example.GeneticsAddon",
  "EntryDll": "Example.GeneticsAddon.dll",
  "MinimumApiVersion": "4.0.0",
  "Dependencies": [
    { "UniqueID": "StardewGenetics.Host", "IsRequired": true }
  ]
}
```

### 4.2 `ModEntry.cs`

```csharp
using System;
using StardewGenetics.Core.Api;
using StardewGenetics.Host;
using StardewModdingAPI;
using StardewModdingAPI.Events;

namespace Example.GeneticsAddon;

public sealed class ModEntry : Mod
{
    private const string HostModId = "StardewGenetics.Host";
    private IGeneticsHostApi? _host;
    private IGeneticsQuery? _query;

    public override void Entry(IModHelper helper)
    {
        helper.Events.GameLoop.GameLaunched += OnGameLaunched;
    }

    private void OnGameLaunched(object? sender, GameLaunchedEventArgs e)
    {
        try
        {
            _host = Helper.ModRegistry.GetApi<IGeneticsHostApi>(HostModId);
            if (_host == null)
            {
                Monitor.Log("Stardew Genetics Host API is unavailable; addon disabled.", LogLevel.Warn);
                return;
            }
            HostApiStatus status = _host.GetStatus();
            if (!string.Equals(_host.ApiVersion, GeneticsApiVersion.Current, StringComparison.Ordinal) ||
                !string.Equals(status.ApiVersion, GeneticsApiVersion.Current, StringComparison.Ordinal))
            {
                Monitor.Log(
                    $"Incompatible Host API version: api='{_host.ApiVersion}', status='{status.ApiVersion}', expected='{GeneticsApiVersion.Current}'; addon disabled.",
                    LogLevel.Error);
                return;
            }
            const HostApiCapabilities required = HostApiCapabilities.Query |
                HostApiCapabilities.Definitions | HostApiCapabilities.StartupRegistration |
                HostApiCapabilities.Resources | HostApiCapabilities.EventSubscription;
            if ((status.Capabilities & required) != required)
            {
                Monitor.Log(
                    $"Host API is missing required capabilities: {required & ~status.Capabilities}.",
                    LogLevel.Error);
                return;
            }
            if (status.IsInitialized)
            {
                AttachQuery();
                return;
            }
            _host.RegistrationCompleted += OnRegistrationCompleted;
            if (!_host.RegisterStartup(ModManifest.UniqueID, registry =>
                {
                    // Register code-defined schemas/species/rules here (see Section 6),
                    // or ship a genetics.json content pack targeting StardewGenetics.Host.
                }))
            {
                _host.RegistrationCompleted -= OnRegistrationCompleted;
                Monitor.Log(
                    "Host rejected startup registration (window closed or owner not installed); addon disabled.",
                    LogLevel.Warn);
            }
        }
        catch (Exception ex)
        {
            Monitor.Log($"Failed to acquire Stardew Genetics Host API: {ex.Message}", LogLevel.Error);
        }
    }

    private void OnRegistrationCompleted()
    {
        _host!.RegistrationCompleted -= OnRegistrationCompleted;
        AttachQuery();
    }

    private void AttachQuery()
    {
        _query = _host!.GetQuery();
        if (_query == null)
        {
            Monitor.Log("Host reported registration completion but no query API is available; addon disabled.",
                LogLevel.Error);
            return;
        }
        GeneticsCapabilities capabilities = _query.Capabilities;
        if (!capabilities.RulesFrozen ||
            (capabilities.Features & GeneticsCapability.ReproductionPrediction) == 0)
        {
            Monitor.Log("Required genetics query capabilities are unavailable; addon disabled.", LogLevel.Warn);
            _query = null;
            return;
        }
        Monitor.Log(
            $"Stardew Genetics ready (API {capabilities.ApiVersion}, rules frozen: {capabilities.RulesFrozen}).",
            LogLevel.Info);
    }
}
```

### 4.3 What the Quick Start demonstrates

1. **API acquisition:** `Helper.ModRegistry.GetApi<IGeneticsHostApi>("StardewGenetics.Host")` returns `null` when Host is missing or failed to publish an API. The sample null-checks it and disables itself.
2. **API version check:** `GeneticsApiVersion.Current` is `0.3.0-alpha`. Both `IGeneticsHostApi.ApiVersion` and `HostApiStatus.ApiVersion` are compared with exact ordinal equality. A mismatch disables the addon instead of calling potentially incompatible contracts.
3. **Host capability detection:** required `HostApiCapabilities` flags are checked from `GetStatus().Capabilities`. Optional interfaces (`IGeneticsHostEntityInspection`, `IGeneticsHostGeneBank`, `IGeneticsHostBreeding`, `IGeneticsHostGameplayPolicies`, `IGeneticsHostEngineering`) should similarly be fetched via `GetApi<T>("StardewGenetics.Host")` **and** gated by their capability bit plus a null check. Engineering read-only projections additionally advertise `EngineeringCarrierProjection` (`1<<13`) and `EngineeringPhenotypePrediction` (`1<<14`); treat a missing bit or null `PredictedPhenotype` as unknown rather than assuming support.
4. **Initialization timing:** Host initializes on early update ticks after `GameLaunched`. If `status.IsInitialized` is already `true`, the sample uses `GetQuery()` immediately. Otherwise it subscribes `RegistrationCompleted` **before** calling `RegisterStartup`, because completion fires once after rules freeze and runtime initialization. Registering after Host already completed returns `false`.
5. **Startup registration:** the callback receives an owner-scoped `IGeneticsRegistry` before freeze. It is the place for code-defined content (Section 6) and starts before `RegistrationCompleted`. The owner ID must match your installed manifest `UniqueID`; otherwise `RegisterStartup` returns `false`.
6. **Core query capability detection:** after registration completes, `GetQuery()` returns `null` only if Host startup failed or did not complete. `IGeneticsQuery.Capabilities` reports API version, `GeneticsCapability` flags, `RulesFrozen` and the effective rule fingerprint. Check the exact feature bits you depend on (here `ReproductionPrediction`) before using them.
7. **Safe failure handling:** missing Host, wrong version, missing capability, rejected startup registration, missing query and exceptions all log and disable the addon instead of crashing or assuming Base is present. The sample never throws out of a startup callback: an exception escaping a `RegisterStartup` callback aborts Host initialization for the whole process.

---

## 5. Genetic Model

The following concepts are implemented in production Core. Planned ideas from older design notes are not described as implemented here.

### 5.1 Chromosomes, loci and alleles

- `SchemaReference(string Id, int Version)` identifies a genome structure version. `IsValid` requires a non-empty ID and positive version.
- `GenomeSchema(SchemaReference Identity, IReadOnlyList<ChromosomeSpec> Chromosomes, IReadOnlyList<LocusSpec> Loci)`:
  - `ChromosomeSpec(int Number, int Length)` — chromosome numbers must be unique and positive; lengths must be positive.
  - `LocusSpec(string Id, int Chromosome, int Position, IReadOnlyList<AlleleSpec> Alleles)` — locus IDs must be unique within the schema, positions must lie in `[0, Length]`, and `(Chromosome, Position)` addresses must be unique.
  - `AlleleSpec(string Id, int Dominance)` — allele IDs must be non-empty and unique per locus. `Dominance` is an integer; higher values dominate under dominance expression. Display names/descriptions are not stored in Core definitions; they belong to content/mod localization.
- Core does not have a separate mutable "gene" registry entity: a schema defines loci and alleles as stable IDs, and trait/mutation/interaction/dosage rules reference those locus and allele IDs.

### 5.2 Genetic material and records

- `GeneticMaterial(GeneticIdentity Identity, GeneticMaterialKind Kind, int Ploidy, IReadOnlyDictionary<int, int> Chromosomes, IReadOnlyDictionary<string, IReadOnlyList<string>> Genes)` with optional `CopyIndices`:
  - `GeneticIdentity(string SpeciesId, SchemaReference Schema, string? RuleFingerprint = null)` binds a material to a species, schema and optional historical rule fingerprint.
  - `Kind` is `Individual` or `Gamete`. Material kind does not by itself decide viability or fertility.
  - `Ploidy` is the material ploidy (individual ploidy must be `>= 1`; gamete ploidy `0` is valid only for an empty gene set — pure/empty gametes are a special case).
  - `Chromosomes` maps chromosome number to actual chromosome copy count; missing entries default to `Ploidy` in validation/segregation paths.
  - `Genes` maps locus ID to an ordered list of allele IDs, one entry per present allele copy. For a complete individual, the copy count must match that chromosome's copy count. `CopyIndices` stores the sparse copy positions aligned with `Genes`; order preserves linkage phase. Unknown phase (missing `CopyIndices` for a present locus) is detected by structure assessment/equivalence checks.
- `GeneticRecord(int DataVersion, GeneticMaterial Material, LineageReference? Lineage = null)` plus `MaterialId` and `Annotations`:
  - `DataVersion` is persisted format data version (`1` in current records).
  - `MaterialId` is assigned when Host/Core lifecycle tracks a material; it is not part of the raw genetic value and is not inferred from genotype.
  - `Annotations` contains `Abnormalities` (`GeneticAbnormality(RuleId, Type, Origin)`), gamete `Permissions` (for example `core.ignore_species_restriction`), `Modifications` (`GeneticModification(OperationId, SourceRecordId?)`), and `Origin` (`GeneticOrigin(OperationId, ParentRecordIds)`).
- Validation layers: `ContractValidation.Validate(record)` checks basic shape; `IGeneticsQuery.Validate(record)` checks definitions, species/schema consistency, ploidy, chromosome/locus/allele membership, copy counts/copy indices, and rule fingerprint compatibility (the default `RuleCompatibility.Compatible` does not require strict fingerprint equality; strict compatibility compares against the current schema/species fingerprint in strict paths such as initial-template validation).
- `AssessStructure` returns a derived `StructureReport(Valid, Complete, PhaseKnown, Issues)`; structure issues are computed and are not written into `Annotations.Abnormalities`.

### 5.3 Genotype, equivalence, lineage and material identity

These are distinct concepts:

| Concept | Meaning | Current implementation |
|---|---|---|
| **Genotype / genetic equivalence** | Complete homologous chromosome content (species, schema, kind, ploidy, chromosome copy counts, allele sequences with linkage phase, including missing positions). | `IGeneticsQuery.Equivalent` / `GeneticEquivalence` compares homologous chromosome signatures, ignoring copy numbering but preserving phase; unknown phase returns not equivalent. It is not identity or lineage equality. |
| **Material identity** | A tracked material batch ID (`MaterialId`) with lifecycle state, quantity, timestamps and history. | `LifecycleService` / `TrackedMaterial`; `MaterialId` is separate from genotype and from lineage node ID. |
| **Batch origin** | How a material/carrier batch came from split/merge operations. | `BatchOrigin(MaterialId, BatchOriginKind.Split/Merge, Sequence, Sources)` with positive contribution quantities and ordering validation. |
| **Lineage** | Family/node/generation relationship. | `LineageReference(FamilyId, NodeId?, Generation?, LineageStatus)` and `LineageNode(Id, FamilyId, SpeciesId, LineageOperation, RuleId, Parents, Generation?, Status)`. |
| **Merge policy** | What relationship is required to merge two batches. | `MergePolicy.ExactRecord`, `SameLineage`, `SameGenotype`; `MaterialMergeService.Prepare` validates equivalence, annotations/permissions/abnormalities/modifications/rule fingerprint equality, lineage policy, optional mixed-family ID and optional custom constraint. Mixed-family merges produce `LineageStatus.Mixed` with null generation and no single `Origin`. |

Lineage rules: `LineageOperation` is `Initial`, `Sexual`, `Clonal`, `Mutation` or `Engineering`; founders start at generation `0`; sexual offspring use the maximum known parent generation + 1; clonal/mutation/engineering operations preserve generation; unknown/mixed parents produce unknown generation; a hybrid family either creates a new family or uses the first parent's family depending on `HybridFamilyPolicy`. Ancestor queries are available read-only through `IGeneticsResources`.

### 5.4 Species and ploidy

- `SpeciesDefinition(string Id, SchemaReference Schema, int InitialPloidy, IReadOnlyDictionary<string, IReadOnlyList<string>> InitialGenes)` with optional `InitialPopulation`:
  - `InitialGenes` is the default founder template: every listed locus must have exactly `InitialPloidy` valid allele IDs. `InitialPopulation` entries have positive relative `Weight` and the same locus set/ploidy; current validation allows up to 10,000 entries.
  - `InitialMaterialFactory` (trusted-host Core helper) creates founder records from the template or weighted initial population. The initial population is not a genetic trait. Multiple named initial populations/source channels are a deferred design item and are not implemented.
- Ploidy is explicit per material and per chromosome copy count. The model supports odd ploidy and differing chromosome copy counts:
  - `SegregationOptions(SegregationMode Mode, OddSplit Odd = OddSplit.Random, double NondisjunctionChance = 0, double LossChance = 0, double RecombinationPer100 = 0)` controls gamete formation; `SegregationMode` is `SingleGamete`, `Complete` or `Partial` (production default is single gamete with zero nondisjunction/loss/recombination unless configured or adjusted by interactions).
  - `FusionPolicy(bool RequireEqualPloidy = false, bool RequireEqualChromosomeCopies = false, int MaxOffspringPloidy = int.MaxValue, bool AllowSparseOffspring = false)` constrains gamete fusion; default allows differing parent ploidy combinations.
  - `ParentPloidyPolicy(int Below = 1, int Above = 1, ParentPloidyReference Reference = ParentPloidyReference.Both)` constrains offspring ploidy relative to parent ploidy; references are `First`, `Second`, `Minimum`, `Maximum`, `Mean`, `Both`, `Either`.
  - `DevelopmentRule` sets viable/fertile ploidy ranges, required loci, lethal/sterile abnormality types, allowed missing/extra chromosomes and a random development failure chance. `AssessDevelopment` returns `Valid`, `Viable`, `Fertile`, `Abnormalities` and `Reasons`. It describes genetic developmental capability, not the actual in-game alive/dead state (`TrackedMaterial.BiologicalStatus` is `Unknown`/`Alive`/`Dead`).

### 5.5 Traits, dosage, effects, interactions and mutations

- **Effects (`EffectDefinition(Id, Aggregation, Minimum?, Maximum?)`)**: aggregations are `Sum`, `Product`, `Minimum`, `Maximum`, `Priority`, `DiscreteSet`. `DiscreteSet` effects cannot have min/max. Core evaluates phenotype `PhenotypeEffect(EffectId, NumericValue?, DiscreteValues, Blocked, Contributors, Interactions)`; it does not execute game effects.
- **Conditional traits (`TraitRule`)**: `Id`, `Schema`, `EffectId`, allele `Conditions` (`AlleleCondition(LocusId, AlleleId, Minimum = 1, Maximum = null)` counts allele copies), `Priority`, exactly one of `NumericValue`/`DiscreteValue`, optional `SpeciesId`. For each effect ID, the highest-priority matching rule is selected (tie broken by rule ID in evaluation ordering). Freeze validation requires the referenced effect to exist and the value type to match the effect aggregation (discrete vs numeric).
- **Dosage traits (`DosageTraitRule`)**: a locus's expressed alleles are evaluated under `AlleleExpressionMode` (`Dominance`, `Codominance`, `Dosage`) and `DosageBasis` (`PresentCopies`, `ChromosomeCopies`), mapped to allele values, plus baseline, clamped by optional min/max. `IGeneticsQuery.EvaluateExpression` returns `LocusExpression`/`AlleleDose` details.
- **Gene interactions (`GeneInteractionRule`)**: `StageId`, `TargetId`, allele `Conditions`, same-chromosome `PhaseConditions` (`PhaseCondition(PhaseAllele(LocusId, AlleleId)...)`), `InteractionAction` (`Multiply`, `Add`, `Block`), `Value`, `Priority`, optional `SpeciesId`. Interactions are computed on a fixed genetic snapshot and do not recursively trigger other interactions.
- **Mutations (`MutationDefinition`)**: `TriggerId`, `LocusId`, `From` -> `To` allele, `Chance` in `[0, 1]`, allele `Conditions`, optional `SpeciesId`. Each copy mutates at most once per trigger evaluation; conditions read the pre-mutation snapshot.
- **Stability gates (`MutationStabilityRule`)**: configured per schema + trigger + species, with `StableAlleleId`, `UnstableAlleleId`, `BaseChance`, `MissingChance` (default `0.75`) and `AllowStabilityMutation`. `IGeneticsQuery.EvaluateStability(record, triggerId)` returns `StabilityAssessment(TriggerId, RuleConfigured, StabilityGateChance)` without consuming random state or writing logs.
- **Host-executed game effects:** Host registers only `StardewGenetics.Host.effect.growth_speed` (numeric priority effect mapped to crop growth speed) and `StardewGenetics.Host.effect.flower_color` (discrete RGB color effect). Third-party traits can reference these effect IDs, but other effect IDs are calculation-only unless your own gameplay layer consumes `EvaluatePhenotype` and applies its effect without bypassing Host authority.

### 5.6 Inheritance carriers and engineering model

The current single-allele engineering model lives in `StardewGenetics.Core.Inheritance`:

- **Blank carrier:** an ordinary consumable resource identified by `InheritanceCarrierDefinition.BlankResourceId`; it has no managed material ID, is not tracked by `LifecycleService`, and is consumed by extraction.
- **Loaded carrier:** `InheritanceCarrier(int DataVersion, InheritanceCarrierPayload? Payload = null)` with optional `MaterialId`. Payload fields are `DefinitionId`, `ResourceId`, `SourceSpeciesId`, `SourceSchema`, `LocusId`, `SourceCopyPosition`, `AlleleId`, `SourceMaterialId`, `ExtractedAt` (`GeneticTime(ClockId, Tick)`) and `TraceId`. Current `DataVersion` is `1`.
- **Carrier rules:** `InheritanceCarrierValidation` validates fields and definition/species/schema/locus/allele references; `InheritanceCarrierRules.Equivalent` ignores material ID and requires every payload field (definition, resource, species, schema, locus, source copy position, allele, source material ID, extraction time, trace ID) to match. Loaded carriers use `LifecycleService`'s tracked-carrier state (`TrackedCarrier`, `FindCarrier`, split/partial merge/consume, `core.stored` in gene bank) with IDs globally disjoint from material IDs. They are not plantable individuals, not reproduction parents, and cannot be re-extracted or edited as targets.
- **Registration contracts:** `InheritanceCarrierDefinition(Id, ResourceId, BlankResourceId)`, `SpeciesInheritanceCapability(SpeciesId, ExtractionSourceRoles, EditableRoles)`, `CrossSpeciesInheritanceRule(Id, DonorSpeciesId, DonorLocusId, RecipientSpeciesId, RecipientLocusId, AlleleMapping?)`. Cross-species allele transfer is rejected unless an explicit compatibility rule maps donor alleles to real recipient locus alleles; `IgnoreSpeciesRestriction` is not a bypass for engineering.
- **Legacy carrier types:** `CarrierDefinition`/`CarrierService`/`GeneticCarrier` and `Carriers`/`Recipes` content categories still exist for old whole-`GeneticRecord` engineering primitives. They are **not** the B6.1 single-allele carrier model and must not be presented to users as the current engineering carrier system.

### 5.7 Lifecycle states and history

- Built-in states: `core.active`, `core.stored`, `core.transferred`, `core.sold`, `core.lost`, `core.unknown` (non-terminal) and `core.consumed`, `core.destroyed`, `core.dead` (terminal). Core transitions allow any non-terminal state to any registered state; extensions may register additional states/transitions with namespace rules. `LifecycleState(Id, Terminal)`.
- `TrackedMaterial(Record, State, Quantity, Level, CreatedAt, UpdatedAt)` plus `BiologicalStatus`. `HistoryLevel` is `Off`, `Basic`, `Standard`, `Detailed` or `Protected`; `MaterialHistoryEntry` stores event sequence/IDs/state/quantity/detail; `GeneticChangeEntry` stores before/after genetic records, donor material IDs, operation ID and time.
- Terminal/heirloom quantities are historical, not available stock. `TrackedMaterial.Quantity` is the available count only in active/stored states. Death (`RecordDeath`) records `BiologicalStatus.Dead` while keeping material identity/quantity; environment death is not a genetic abnormality.

---

## 6. Resource Registration

### 6.1 Registration contracts and timing

Resources enter Core through two surfaces that share the same registries and validation:

1. **Declarative content** (no custom C# code required):
   - **SMAPI content pack** targeting Host: `ContentPackFor.UniqueID = "StardewGenetics.Host"`, root file `genetics.json`, content pack `UniqueID` must equal `OwnerId` in the JSON.
   - **Final SMAPI asset** `StardewGenetics.Host/GeneticsContent` (`GeneticsContentAsset.Name`), typed as `Dictionary<string, GeneticContentPack>` keyed by installed owner ID. Base supplies its official pack through `AssetRequested`; Content Patcher can `EditData` entries/fields; your code mod can also provide entries through `AssetRequested`. Host reads owned content packs and the final asset before freezing.
2. **Code registration** inside `IGeneticsHostApi.RegisterStartup(ownerId, callback)`:
   - Host creates an owner-scoped `IGeneticsRegistry` for each registered installed owner and executes callbacks after declarative content registration and built-in effect contracts are registered, but before policy freeze and rule freeze.
   - Callbacks run only once at startup. Any exception escaping a callback aborts Host startup; catch/log errors inside your callback if you do not want to fail the whole Host.

`GeneticContentPack` fields (`FormatVersion = 1`): `OwnerId`, `Version` (parseable `System.Version` string), `Dependencies` (owner IDs, no duplicates, must exist in loaded packs, no cycles), and optional arrays `Schemas`, `Species`, `Effects`, `Development`, `Reproduction`, `Mutations`, optional `MutationGates`, optional `LifecycleStates`/`LifecycleTransitions`, `Interactions`, `Traits`, `Dosage`, `Carriers`, `Recipes`, optional `InheritanceCarriers`, `InheritanceCapabilities`, `InheritanceCompatibility`, and `Bindings`. JSON property names are case-insensitive and enum values use string names (integer enum values are not accepted by the configured converter). The DTO is **not** a frozen JSON schema; do not rely on unknown extra properties having defined behavior.

Declarative stage order: `Schemas → Species → Effects → Development → Reproduction → Mutations → MutationGates → LifecycleStates → LifecycleTransitions → Interactions → Traits → Dosage → Carriers → InheritanceCarriers → InheritanceCapabilities → InheritanceCompatibility → Bindings → Recipes`. A failure in any stage fails the whole candidate load and reports errors with owner, stage, index, code and (when available) resource ID. There is no partial registration and no runtime hot reload.

Content registration in the `IGeneticsRegistry` contract (all methods return `RegistrationStatus`):

| Method | Registers | Namespace / validation highlights |
|---|---|---|
| `RegisterSchema(GenomeSchema)` | Genome structure | Schema ID in owner namespace; unique ID/version; valid chromosomes/loci/alleles/addresses. |
| `RegisterSpecies(SpeciesDefinition)` | Species + founder template/initial population | Species ID in owner namespace; schema must exist; template alleles/ploidy valid; initial population bounded. |
| `RegisterBinding(SpeciesBinding)` | Game object/role mapping | Identity key uses `CarrierDefinitionId ?? SpeciesId`, which must be in owner namespace; `(AdapterId, ObjectId, Role)` unique; species must exist or carrier definition valid (for legacy carrier mappings). |
| `RegisterReproduction(ReproductionDefinition)` | Self/cross/clonal reproduction rule | Rule ID and `SpeciesId` in owner namespace; compatible species must exist; clonal rules require `Direct` transfer and no fusion; non-cross rules cannot list compatible species. |
| `RegisterDevelopment(DevelopmentRule)` | Species viability/fertility/development rule | `SpeciesId` in owner namespace; species/schema must exist; required loci/alleles valid. |
| `RegisterMutation(MutationDefinition)` | Triggered mutation rule | Rule ID and referenced schema ID in owner namespace; alleles/conditions valid; unique ID. |
| `RegisterMutationGate(MutationStabilityRule)` | Stability gate | Rule ID and schema in owner namespace; unique per schema+trigger+species; stable/unstable alleles exist. |
| `RegisterInteraction(GeneInteractionRule)` | Gene interaction | Rule ID and schema in owner namespace; conditions/phase conditions valid on same chromosome. |
| `RegisterTrait(TraitRule)` | Conditional trait rule | Rule ID and schema in owner namespace; effect registered at freeze; numeric/discrete type matches effect. |
| `RegisterDosage(DosageTraitRule)` | Dosage trait rule | Rule ID and schema in owner namespace; locus/alleles/mode/basis valid; effect registered at freeze. |
| `RegisterEffect(EffectDefinition)` | Phenotype effect definition | Effect ID in owner namespace; aggregation/min/max valid; unique ID. |
| `RegisterCarrier(CarrierDefinition)` | Legacy whole-record carrier definition | ID in owner namespace; legacy Core engineering primitive. |
| `RegisterRecipe(OperationRecipe)` | Legacy operation recipe | ID in owner namespace; operation exists; input count/kind matches operation signature; resources valid. |
| `RegisterSpeciesKernel(SpeciesKernelRegistration)` | Species-specific gamete/clone kernel | Kernel ID and species ID in owner namespace; one kernel per species; unique ID; species exists. |
| `RegisterLifecycleState(LifecycleState)` | Additional lifecycle state | State ID in owner namespace; unique; core built-ins cannot be re-registered. |
| `RegisterLifecycleTransition(LifecycleTransition)` | Lifecycle transition | At least one endpoint in owner namespace; both states registered; source non-terminal; unique. |
| `RegisterInheritanceCarrier(InheritanceCarrierDefinition)` | Single-allele carrier definition | ID in owner namespace; non-empty resource/blank IDs; unique. |
| `RegisterInheritanceCapability(SpeciesInheritanceCapability)` | Species extraction/editable role contract | Uses `SpeciesId` as scoped ID, so species must be in owner namespace; species exists; unique per species; non-empty distinct roles. |
| `RegisterInheritanceCompatibility(CrossSpeciesInheritanceRule)` | Explicit cross-species compatibility | Rule ID in owner namespace; donor/recipient species exist and differ; loci/alleles exist; mapping keys/values valid; unique per species+locus pair. |

`RegistrationStatus` values: `Registered`, `Closed` (session closed / frozen), `ForeignNamespace` (ID or required target not under `<ownerId>.`), `InvalidOrDuplicate` (invalid definition, missing/failed reference or duplicate). In the content loader, an underlying registry rejection is reported as `InvalidOrDuplicate` with owner/stage/index/resource ID.

### 6.2 Identifier and naming rules

- **Owner ID** (`ownerId`): dot-separated non-empty segments containing only `A-Z`, `a-z`, `0-9`, `_` and `-`; cannot equal `core` or start with `core.` (case-insensitive). Use your SMAPI manifest `UniqueID`.
- **Resource IDs**: every ID you register must start with `<ownerId>.` (for example `Example.GeneticsAddon.schema.basic`). Rules that reference a schema/species/carrier as an owned target require that target to be under the same owner namespace. For a binding, the scoped identity is `CarrierDefinitionId ?? SpeciesId`; this means you cannot add mappings for species or carrier definitions owned by another mod through your own registration callback (for example, you cannot register a binding for a Base species; provide your own species/items or coordinate with the owner).
- **Global/per-registry uniqueness:** duplicate IDs in the same registry are rejected; duplicate binding keys `(AdapterId, ObjectId, Role)` are rejected; trait and dosage rules cannot share the same contribution ID for the same effect; stability gates are unique per `(schema, trigger, species)`; cross-species compatibility is unique per `(donor species, donor locus, recipient species, recipient locus)`; a species can have only one kernel and one inheritance capability.
- Display/localization text is not stored in Core definitions. Use stable IDs and localize in your own assets/i18n; Core keeps definitions language-independent.

### 6.3 Conflict handling and freeze

- Declarative content validation and code callback failures are fail-closed: the candidate runtime is not published, Host logs content errors and disables itself rather than running with partial content.
- After `GeneticsCore.FreezeRules()`, all registries are frozen; `RegistrationSession` is closed and archive/runtime `IGeneticsRegistry` (if any) returns `Closed` for every registration method. Attempts to register after freeze are rejected; there is no runtime mutation or hot reload.
- `GeneticsCore.FreezeRules` validates cross references that cannot be checked at individual registration time (for example trait/dosage references to registered effects and numeric vs discrete compatibility) and computes `EffectiveRuleFingerprint` (`sg-effective-v2:...`). Optional inheritance definitions, mutation stability gates, custom lifecycle definitions and species kernels participate in the fingerprint only when configured; content revision (`ContentRevision`) is tracked separately.
- After freeze, a change or invalidation of `StardewGenetics.Host/GeneticsContent` (for example Content Patcher conditions changing) only logs a warning; frozen definitions and the running save are not hot-updated. Restart with changed content; if definitions required by a saved record are missing or incompatible, restore fails closed and preserves the original save text.
- `GetCatalog()` / `GetMappings()` / `IGeneticsQuery.GetCatalog()` expose only frozen, read-only snapshots. They are the safe way to inspect registered definitions at runtime.

### 6.4 What third parties must provide themselves

Without Base installed, the framework provides only core domain mechanics (material roles, built-in lifecycle states/transitions, basic Core engineering operations and built-in Host effect contracts). Your mod/content pack must provide:

- Your own schema(s), species definition(s), founder templates/initial populations, effects, traits, dosage rules, mutations/stability gates, interactions, development and reproduction rules, and bindings for your species.
- The actual Stardew game content/assets referenced by `ObjectId` in bindings (for example `Data/Objects`, `Data/Crops`, sprites, recipes, shop entries, localization). Bindings only declare mappings; they do not create items or crops. Do not hijack another mod's existing `(AdapterId, ObjectId, Role)` mapping.
- For experimental-plant breeding (`IGeneticsHostBreeding`): a species must have a sexual reproduction rule, a `seedling` role mapping for an `(O)...` seedling item, a matching `plant` role mapping whose `ObjectId` is that seedling item ID without the `(O)` prefix, and a canonical `seed` role mapping whose `ObjectId` differs from the seedling item ID. Otherwise Host breeding rejects with `seedling_required`/`unsupported_species`/etc.
- For engineering (`IGeneticsHostEngineering`): `InheritanceCarrierDefinition` entries with real resource IDs/items for blank and loaded carriers, `SpeciesInheritanceCapability` entries for extractable/editable roles, optional `CrossSpeciesInheritanceRule` mappings, and (without Base) base fee rules (`GoldFee` for Extraction, `GoldFee` and optionally `ModificationSurcharge` for GeneEditing) registered through `RegisterGameplayPolicies`. Without a fee base rule, engineering preview/execute is blocked (`host.gameplay_policy.base_missing` / `host.engineering.policy_unavailable`). Unlock rules are optional; no unlock rules means unlocked by default.
- Your own gameplay UI, economy/balance, tasks, quests, localization, items, recipes and gameplay persistence. Do not rely on Base default content or Base policies unless Base is installed intentionally.
- For non-built-in phenotypic effects: your own gameplay code that reads `IGeneticsQuery.EvaluatePhenotype` and applies results to your own entities/UI; do not bypass Host for protected entities.

### 6.5 Minimal declarative content pack example

`manifest.json`:

```json
{
  "Name": "Example Genetics Content",
  "Author": "Example Author",
  "Version": "1.0.0",
  "Description": "Minimal Stardew Genetics content pack example.",
  "UniqueID": "Example.GeneticsContent",
  "ContentPackFor": {
    "UniqueID": "StardewGenetics.Host"
  }
}
```

`genetics.json` (all item IDs are example placeholders provided by the content author; the pack validates structurally but gameplay requires you to create those Stardew items/crops/assets):

```json
{
  "FormatVersion": 1,
  "OwnerId": "Example.GeneticsContent",
  "Version": "1.0.0",
  "Dependencies": [],
  "Schemas": [
    {
      "Identity": { "Id": "Example.GeneticsContent.schema.basic", "Version": 1 },
      "Chromosomes": [
        { "Number": 1, "Length": 100 },
        { "Number": 2, "Length": 80 }
      ],
      "Loci": [
        {
          "Id": "Example.GeneticsContent.locus.color",
          "Chromosome": 1,
          "Position": 10,
          "Alleles": [
            { "Id": "Example.GeneticsContent.allele.red", "Dominance": 2 },
            { "Id": "Example.GeneticsContent.allele.white", "Dominance": 1 }
          ]
        },
        {
          "Id": "Example.GeneticsContent.locus.size",
          "Chromosome": 2,
          "Position": 20,
          "Alleles": [
            { "Id": "Example.GeneticsContent.allele.large", "Dominance": 1 },
            { "Id": "Example.GeneticsContent.allele.small", "Dominance": 1 }
          ]
        }
      ]
    }
  ],
  "Species": [
    {
      "Id": "Example.GeneticsContent.species.glowflower",
      "Schema": { "Id": "Example.GeneticsContent.schema.basic", "Version": 1 },
      "InitialPloidy": 2,
      "InitialGenes": {
        "Example.GeneticsContent.locus.color": [
          "Example.GeneticsContent.allele.red",
          "Example.GeneticsContent.allele.white"
        ],
        "Example.GeneticsContent.locus.size": [
          "Example.GeneticsContent.allele.large",
          "Example.GeneticsContent.allele.small"
        ]
      },
      "InitialPopulation": []
    }
  ],
  "Effects": [
    { "Id": "Example.GeneticsContent.effect.glow", "Aggregation": "DiscreteSet" },
    {
      "Id": "Example.GeneticsContent.effect.height",
      "Aggregation": "Sum",
      "Minimum": 0,
      "Maximum": 10
    }
  ],
  "Development": [
    {
      "SpeciesId": "Example.GeneticsContent.species.glowflower",
      "MinViablePloidy": 1,
      "MaxViablePloidy": 4,
      "MinFertilePloidy": 2,
      "MaxFertilePloidy": 2,
      "RequiredLoci": ["Example.GeneticsContent.locus.color"],
      "LethalAbnormalityTypes": [],
      "SterileAbnormalityTypes": []
    }
  ],
  "Reproduction": [
    {
      "Id": "Example.GeneticsContent.repro.self",
      "SpeciesId": "Example.GeneticsContent.species.glowflower",
      "Mode": "SelfFertilization",
      "Transfer": "Direct",
      "CompatibleSpecies": []
    },
    {
      "Id": "Example.GeneticsContent.repro.cross",
      "SpeciesId": "Example.GeneticsContent.species.glowflower",
      "Mode": "CrossFertilization",
      "Transfer": "Pollination",
      "CompatibleSpecies": ["Example.GeneticsContent.species.glowflower"]
    },
    {
      "Id": "Example.GeneticsContent.repro.clone",
      "SpeciesId": "Example.GeneticsContent.species.glowflower",
      "Mode": "Clonal",
      "Transfer": "Direct",
      "CompatibleSpecies": []
    }
  ],
  "Traits": [
    {
      "Id": "Example.GeneticsContent.trait.warm_glow",
      "Schema": { "Id": "Example.GeneticsContent.schema.basic", "Version": 1 },
      "EffectId": "Example.GeneticsContent.effect.glow",
      "Conditions": [
        {
          "LocusId": "Example.GeneticsContent.locus.color",
          "AlleleId": "Example.GeneticsContent.allele.red",
          "Minimum": 1,
          "Maximum": 2
        }
      ],
      "Priority": 10,
      "DiscreteValue": "warm"
    }
  ],
  "Dosage": [
    {
      "Id": "Example.GeneticsContent.dosage.height",
      "Schema": { "Id": "Example.GeneticsContent.schema.basic", "Version": 1 },
      "LocusId": "Example.GeneticsContent.locus.size",
      "EffectId": "Example.GeneticsContent.effect.height",
      "Mode": "Dosage",
      "Basis": "ChromosomeCopies",
      "AlleleValues": {
        "Example.GeneticsContent.allele.large": 3.0,
        "Example.GeneticsContent.allele.small": 1.0
      },
      "Baseline": 0.0,
      "Minimum": 0.0,
      "Maximum": 10.0,
      "Priority": 0
    }
  ],
  "Bindings": [
    {
      "AdapterId": "stardew",
      "ObjectId": "(O)Example.GeneticsContent_GlowSeed",
      "Role": "seed",
      "SpeciesId": "Example.GeneticsContent.species.glowflower"
    },
    {
      "AdapterId": "stardew",
      "ObjectId": "Example.GeneticsContent_GlowPlant",
      "Role": "plant",
      "SpeciesId": "Example.GeneticsContent.species.glowflower"
    },
    {
      "AdapterId": "stardew",
      "ObjectId": "(O)Example.GeneticsContent_GlowHarvest",
      "Role": "harvest",
      "SpeciesId": "Example.GeneticsContent.species.glowflower"
    },
    {
      "AdapterId": "stardew",
      "ObjectId": "(O)Example.GeneticsContent_GlowItem",
      "Role": "item",
      "SpeciesId": "Example.GeneticsContent.species.glowflower"
    }
  ],
  "InheritanceCarriers": [
    {
      "Id": "Example.GeneticsContent.carrier.allele",
      "ResourceId": "(O)Example.GeneticsContent_LoadedCarrier",
      "BlankResourceId": "(O)Example.GeneticsContent_BlankCarrier"
    }
  ],
  "InheritanceCapabilities": [
    {
      "SpeciesId": "Example.GeneticsContent.species.glowflower",
      "ExtractionSourceRoles": ["harvest", "seed"],
      "EditableRoles": ["seed"]
    }
  ]
}
```

### 6.6 Minimal code registration example

This sample uses the code mod owner `Example.GeneticsAddon`; invoke `SampleRegistration.Register(registry, ...)` inside your `RegisterStartup` callback (or adapt the calls directly). Its IDs, placeholders and helper `Check` are sample-local; it only calls real `IGeneticsRegistry` methods.

```csharp
using System;
using System.Collections.Generic;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.Inheritance;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Reproduction;

namespace Example.GeneticsAddon;

public static class SampleRegistration
{
    public const string OwnerId = "Example.GeneticsAddon";

    public static bool Register(IGeneticsRegistry registry, Action<string>? onFailure = null)
    {
        bool Check(RegistrationStatus status, string id)
        {
            if (status == RegistrationStatus.Registered) return true;
            onFailure?.Invoke($"{id}: {status}");
            return false;
        }

        var schemaRef = new SchemaReference("Example.GeneticsAddon.schema.basic", 1);
        if (!Check(registry.RegisterSchema(new GenomeSchema(
                schemaRef,
                new[] { new ChromosomeSpec(1, 100) },
                new[]
                {
                    new LocusSpec("Example.GeneticsAddon.locus.color", 1, 10, new[]
                    {
                        new AlleleSpec("Example.GeneticsAddon.allele.red", 2),
                        new AlleleSpec("Example.GeneticsAddon.allele.white", 1)
                    })
                })), "schema")) return false;

        if (!Check(registry.RegisterSpecies(new SpeciesDefinition(
                "Example.GeneticsAddon.species.glowflower",
                schemaRef,
                2,
                new Dictionary<string, IReadOnlyList<string>>
                {
                    ["Example.GeneticsAddon.locus.color"] = new[]
                    {
                        "Example.GeneticsAddon.allele.red",
                        "Example.GeneticsAddon.allele.white"
                    }
                })), "species")) return false;

        if (!Check(registry.RegisterEffect(new EffectDefinition(
                "Example.GeneticsAddon.effect.glow", EffectAggregation.DiscreteSet)), "effect")) return false;

        if (!Check(registry.RegisterTrait(new TraitRule(
                "Example.GeneticsAddon.trait.red_glow",
                schemaRef,
                "Example.GeneticsAddon.effect.glow",
                new[]
                {
                    new AlleleCondition(
                        "Example.GeneticsAddon.locus.color",
                        "Example.GeneticsAddon.allele.red", 1, 2)
                },
                10,
                DiscreteValue: "warm")), "trait")) return false;

        if (!Check(registry.RegisterDevelopment(new DevelopmentRule(
                "Example.GeneticsAddon.species.glowflower",
                1, 4, 2, 2,
                new[] { "Example.GeneticsAddon.locus.color" },
                Array.Empty<string>(),
                Array.Empty<string>())), "development")) return false;

        if (!Check(registry.RegisterReproduction(new ReproductionDefinition(
                "Example.GeneticsAddon.repro.self",
                "Example.GeneticsAddon.species.glowflower",
                ReproductionMode.SelfFertilization,
                TransferMode.Direct,
                Array.Empty<string>())), "reproduction")) return false;

        if (!Check(registry.RegisterBinding(new SpeciesBinding(
                "stardew",
                "(O)Example.GeneticsAddon_GlowSeed",
                MaterialRoles.Seed,
                "Example.GeneticsAddon.species.glowflower")), "binding")) return false;

        if (!Check(registry.RegisterInheritanceCarrier(new InheritanceCarrierDefinition(
                "Example.GeneticsAddon.carrier.allele",
                "(O)Example.GeneticsAddon_LoadedCarrier",
                "(O)Example.GeneticsAddon_BlankCarrier")), "inheritance carrier")) return false;

        if (!Check(registry.RegisterInheritanceCapability(new SpeciesInheritanceCapability(
                "Example.GeneticsAddon.species.glowflower",
                new[] { MaterialRoles.Harvest, MaterialRoles.Seed },
                new[] { MaterialRoles.Seed })), "inheritance capability")) return false;

        if (!Check(registry.RegisterSpeciesKernel(new SpeciesKernelRegistration(
                "Example.GeneticsAddon.kernel.default",
                "Example.GeneticsAddon.species.glowflower",
                "1.0.0",
                (random, context) => context.Default)), "species kernel")) return false;

        return true;
    }
}
```

---

## 7. Genetic Operations

Operations fall into four distinct categories. Do not confuse a Core calculation or Host preview with an authoritative committed write.

### 7.1 Pure computation and read-only queries (`IGeneticsQuery`)

`IGeneticsHostApi.GetQuery()` returns `IGeneticsQuery` after Host initialization. All methods are read-only, do not write logs/save/material identities, do not consume production random state and do not modify parents or the save.

| Operation | Purpose | Notes / limits |
|---|---|---|
| `Validate(record)` | Returns `IReadOnlyList<MaterialError>` | Checks contract, species/schema, ploidy, chromosomes, loci/alleles, copy counts/phase and fingerprint compatibility. Does not create/track material. |
| `AssessStructure(record)` | Returns `StructureReport` | Derived structure validity/completeness/phase issues; does not write anomalies. |
| `AssessDevelopment(record)` | Returns `DevelopmentAssessment` | Viability/fertility/required loci/abnormalities/random failure rule for the species' development rule; not gameplay alive state. |
| `EvaluatePhenotype(record)` | Returns `IReadOnlyList<PhenotypeEffect>` | Individual material only; evaluates trait/dosage/interaction rules and effect aggregation; does not execute game effects. |
| `EvaluateExpression(record, locusId, mode, basis)` | Returns `LocusExpression` | Individual only; `AlleleExpressionMode` (`Dominance`, `Codominance`, `Dosage`) and `DosageBasis` (`PresentCopies`, `ChromosomeCopies`). |
| `Equivalent(first, second)` | `bool` | Full homologous chromosome equivalence ignoring material identity, preserving phase; invalid/unknown-phase records return false. |
| `Capabilities` | `GeneticsCapabilities` | API version, `GeneticsCapability` feature flags, `RulesFrozen`, effective rule fingerprint (non-null after freeze). |
| `GetCatalog()` | `GeneticsCatalog` | Frozen read-only snapshot of schemas, species, bindings, reproduction/development, mutations/gates, interactions, traits, dosage, effects, carriers, operation signatures, recipes, permissions, material roles, species kernels, lifecycle states/transitions, and inheritance carriers/capabilities/compatibility. |
| `CheckReproduction(ruleId, first, second?)` | `ReproductionCompatibility` | Pure compatibility check: rule/mode/transfer/transfer-required/clonal/errors/blocking status; does not consume random state. |
| `SimulateReproduction(ruleId, first, second?, random, resolveOffspring?)` | `ReproductionOutcome` | Caller supplies explicit `Random`; simulates gamete formation, fusion and offspring development after compatibility; no logging/save/material ID; not a probability distribution. |
| `PredictReproduction(ruleId, first, second?, resolveOffspring?, maxCombinations = 4096)` | `ReproductionPrediction` | Exact enumeration only when no recombination/aneuploidy/loss/random development failure/triggered mutation/custom species kernel and combinations fit the cap (default 4096, hard cap 100000). Otherwise returns `Unsupported` or `LimitExceeded` with no partial distribution. `resolveOffspring` is used for cross-species target resolution when required. |
| `EvaluateStability(record, triggerId)` | `StabilityAssessment` | Returns whether a stability rule is configured and its gate chance; no random consumption or logging. |

Pure prediction does not support all possible future stochastic rules: recombination, nondisjunction/loss, random development failure, triggered mutations, custom species kernels and unresolved cross-species targets cause explicit `Unsupported`/`LimitExceeded` outcomes rather than approximate or truncated distributions. `SimulateReproduction` is a single simulation, not a probability estimate.

### 7.2 Read-only previews and snapshots on Host

- `GetStatus()`, `GetQuery()`, `GetMappings()` — initialization/version/capability/save-role status and frozen query/mapping snapshots.
- `GetResources(ownerId)` — committed material/history/genetic-change/batch-origin/lineage/lifecycle-definition/extension-data read-only queries. Not available before save/on guests.
- `GetEvents(ownerId)` — committed event subscriptions (exact event type filtering, delivery authorization, no persisted replay).
- `InspectEntity(ownerId, entity)` — read-only resolution of a real `Item` or `Crop` to its committed material binding; no mutation.
- `GetAuthorizedInventoryView()` / `RequestAuthorizedInventoryViewRefresh()` — guest-side read-only own-material projection/revision/refresh; not a transaction receipt or write permission.
- `GetGeneBank(ownerId)`, `QueryGeneBankCarriers(ownerId, filter)` — read-only gene bank snapshots (no mutation).
- `QueryPlayerCarriers(ownerId, filter)` (on `IGeneticsHostEngineering`) — read-only authoritative projection of loaded carriers in the current host player's backpack (`Resolved`/identity/quantity/visible payload/source fields filtered by `HostEngineeringInfoVisibility`); unresolved slots carry no guessed payload; no mutation or write capability. Base uses it for workbench matching/filtering and gene bank deposit eligibility instead of reading ModData bindings.
- `GetBreeding(ownerId)` — read-only authoritative breeding batches/parents/attempts/outputs.
- `GetGameplayPolicies(ownerId)`, `PreviewGameplayOperation(ownerId, request)` — registered policy summary and no-side-effect fee/consumption/output quote.
- `PreviewEngineering(ownerId, request)` — authoritative no-side-effect engineering preview with gold quote, policy lines, unlock result, visibility-filtered expected result, `PlanToken`, and optional `PredictedPhenotype` projection (`Known`/`Unknown`/`Restricted`); it does not consume resources, create identities, advance revisions, reserve slots or change random state. `Known` means Host evaluated the same Core candidate record used by execution through the existing `PhenotypeService`; `Restricted` omits effect entries at hidden tiers; `Unknown` means the operation cannot provide an authoritative phenotype (e.g. extraction produces a carrier whose phenotype depends on a recipient). The projection represents deterministic genetic expression only and does not guarantee random mutations or environment-dependent outcomes.

### 7.3 Logged Core calculations and batch primitive (`IGeneticsOperations`)

`IGeneticsOperations` is part of the Core public API surface but is **not exposed through `IGeneticsHostApi`** in this preview. It is used by the trusted Host session and host-side tests; third-party SMAPI mods must use Host APIs instead of trying to construct `OperationSession`/`GeneticsApiSession`. Semantics if you are implementing a trusted host integration:

- `CalculateEngineering(requestId, OperationRequest)` / `CalculateReproduction(requestId, ruleId, first, second?)` write a calculation journal entry and return `CalculationReceipt<T>` (`Calculated`, `Reused`, `Conflict`, `InProgress`). They do not deduct inventory, deliver game items, charge money, create lineage or persist a transaction; they are not previews without side effects (they journal calculations) and are not authoritative writes.
- `ExecuteBatch(requestId, expectedRevision, BatchRequest)` executes Core-side `Split`/`Merge`/`Consume` batch state transitions only when the Host provides `BatchTransactionSession`; it does not modify game inventories/entities. Request IDs are scoped per owner; identical fingerprint returns `Reused`, different fingerprint returns `Conflict`, rejected requests return `Rejected`.
- Built-in Core operation IDs are listed by `GetCatalog().Operations` (for example `BasicOperations.Copy` = `core.engineering.copy`, `Unrestrict`/`Restrict`, chromosome/locus editing and segregation operations). `CarrierService`/whole-record carrier and `OperationRecipes` are legacy/general Core primitives, not the current authoritative engineering path.

### 7.4 Authoritative Host operations (writes)

All authoritative writes below require the local main player (single player or multiplayer host), `GetStatus().IsInitialized == true`, a loaded usable save session, world/screen readiness and an open write gate (`CanWrite` / `CanBeginTransaction`); guests and unavailable/recovery states are rejected. They never accept arbitrary genetic records, fabricated IDs, item templates or direct inventory plans from the caller; Host re-reads authoritative state, validates revisions/identities/quantities and commits through joint transactions with recovery evidence.

| Operation | Interface / method | What it does | Key limits / behavior |
|---|---|---|---|
| **Founder registration** | `IGeneticsHostApi.SubmitOperation(HostOperationRequest(RequestId, RegisterInventoryFounder, SourceSlot, -1, 1))` | Registers an eligible mapped seed stack in the host player's backpack as a tracked founder material + founder lineage node, using initial population selection. | Player backpack only; `TargetSlot` must be `-1`, `Quantity` `1`; already-managed slot returns `Reused`/`host.founder.already_bound`; host source/character checks; idempotent request cache. |
| **Material split** | `SubmitOperation(..., SplitInventoryMaterial, SourceSlot, TargetSlot, Quantity)` | Splits a tracked material/carrier stack from source backpack slot into an empty target backpack slot, preserving genetic content/lineage; partial quantities create a new batch ID. | Both slots are player backpack slots; source must be managed material or carrier; target slot must be empty; quantity valid and less than/source-bounded (whole-stack move to empty slot is also supported by Host batch path); `MergePolicy.SameGenotype` context. |
| **Material merge** | `SubmitOperation(..., MergeInventoryMaterial, SourceSlot, TargetSlot, Quantity)` | Merges part/all of source stack into a non-empty compatible target backpack stack using `SameGenotype` policy; preserves/sets lineage according to Core merge rules. | Target must be non-empty compatible managed stack/type/template; source/target same-save player backpack; mixed lineage requires a new mixed family ID internally; same-genotype equivalence and annotations checks apply. |
| **Sexual breeding (authoritative)** | `IGeneticsHostBreeding.SubmitBreedingOperation(ownerId, HostBreedingRequest)` with `Nursery`, `StartSelfBatch`, `StartCrossBatch`, `ClaimBatch`, `UprootPlant` | `Nursery`: consumes mapped harvest material + money to create experimental seedlings. `StartSelfBatch`/`StartCrossBatch`: occupies experimental-plant parent stack(s), computes attempts with Core simulation deterministic seed, charges fee via policies, stores batch and offspring in Host virtual slots. `ClaimBatch`: delivers ready batch parents/outputs into empty backpack slots. `UprootPlant`: converts a loaded experimental crop (within 1 tile of player, current location, pot/field, valid growth stage, not pollinated/pending/busy) into a seedling item with transplant reduction metadata. | Main player only; backpack slots and (for uproot) current loaded location tile/pot; requires `seedling`/`plant`/`seed` mappings and sexual rule; limits: attempts 1..100, fee 0..1,000,000, duration 1..30 days, transplant reduction 0..7 days, max 64 current batches/8 history batches, max age 36500 days; deterministic outputs; idempotent request cache; `RecoveryRequired` freezes writes. |
| **Gene bank** | `IGeneticsHostGeneBank.SubmitGeneBankOperation(ownerId, HostGeneBankRequest)` with `DepositInventory`, `WithdrawToInventory`, `MergeRecords`, `SetProtection` | Deposit from player backpack slot (whole/partial) into authoritative bank record (material or loaded carrier); withdraw to explicit/auto player backpack slot; merge two whole bank records of compatible material/carrier/template with same-genotype (carrier requires full payload equivalence); protection is a shared boolean stored with the record. | Main player only; target/source slots player backpack or bank records; deposit requires expected source material/quantity; withdraw/mix requires expected target/material/quantity and revisions; protected record cannot be merged (`host.bank.protected_merge_forbidden`); protected manual withdraw requires `ManualOperation=true` + confirmation token; mixed-lineage merge requires token; partial deposit/withdraw creates new IDs via Core split; record template preserves qualified item ID/quality/RGBA color/non-genetic ModData; templates must match existing `item` role mapping for normal materials or carrier definition/template for carriers; request idempotency + revisions. |
| **Engineering (extraction / precise editing)** | `IGeneticsHostEngineering.PreviewEngineering(ownerId, request)` / `ExecuteEngineering(ownerId, request)` | `Extraction`: destructively consumes 1 source material + 1 blank carrier + gold, immediately delivers a unique loaded single-allele carrier. `GeneEditing`: consumes 1 target material + matching loaded carriers per replacement + gold, immediately delivers a unique new material with `Engineering` lineage/trace; supports atomic multi-locus/specified-copy replacements and explicit cross-species compatibility rules. | Main player only; containers only `"player"` (host current player backpack), `"gene-bank"`, or explicitly selected accessible ordinary chest `"chest:<location>:<x>,<y>"`; other players/fridges/shipping/shops/machines/special containers rejected; preview is no-side-effect and provides `PlanToken`/expected result under `Visibility` plus optional `PredictedPhenotype`; execute re-plans and requires matching `ExpectedCoreRevision`, `ExpectedGoldCost`/`ExpectedPlanToken` when supplied; identical `RequestId` + normalized fingerprint replays persistent receipt as `Reused`, different payload conflicts; no async task/queue/time; write failure/uncertainty returns `RecoveryRequired` and freezes writes. |
| **Gameplay policy preview** | `IGeneticsHostGameplayPolicies.PreviewGameplayOperation(ownerId, HostGameplayPreviewRequest)` | Computes authoritative quote for Nursery/ArtificialHybridization (ClonalProduction preview invalid/not supported through this request path) from real player slots and current policy/remainder state. | Main player only; no side effects; returns `HostGameplayQuoteResult` with `Blocked`/`InvalidRequest`/`Unauthorized`/`Unavailable`; execution still re-reads state and checks expected values. |

### 7.5 Pure query example

```csharp
using System;
using System.Collections.Generic;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.Reproduction;

public static class QuerySample
{
    public static void Run(IGeneticsQuery query, GeneticRecord record, GeneticRecord other, string ruleId)
    {
        IReadOnlyList<MaterialError> errors = query.Validate(record);
        StructureReport structure = query.AssessStructure(record);
        DevelopmentAssessment development = query.AssessDevelopment(record);
        IReadOnlyList<PhenotypeEffect> effects = query.EvaluatePhenotype(record);
        LocusExpression expression = query.EvaluateExpression(record, "Example.GeneticsContent.locus.color",
            AlleleExpressionMode.Dominance, DosageBasis.ChromosomeCopies);
        bool equivalent = query.Equivalent(record, other);
        GeneticsCapabilities capabilities = query.Capabilities;
        GeneticsCatalog catalog = query.GetCatalog();
        var first = new ReproductionParent("individual-1", record);
        ReproductionCompatibility compatibility = query.CheckReproduction(ruleId, first);
        ReproductionOutcome simulated = query.SimulateReproduction(ruleId, first, null, new Random(1234));
        ReproductionPrediction prediction = query.PredictReproduction(ruleId, first, null, null, 4096);
        StabilityAssessment stability = query.EvaluateStability(record, "mature");
    }
}
```

### 7.6 Authoritative engineering preview/execute example

```csharp
using StardewGenetics.Host;

public static class EngineeringSample
{
    public static void Run(IGeneticsHostEngineering engineering, string ownerId, long coreRevision)
    {
        var request = new HostEngineeringRequest(
            "extract-request-001",
            HostEngineeringOperation.Extraction,
            ExpectedCoreRevision: coreRevision,
            Source: new HostEngineeringSlotRef("player", "0"),
            Role: "harvest",
            LocusId: "Example.GeneticsContent.locus.color",
            CopyPosition: 0,
            CarrierDefinitionId: "Example.GeneticsContent.carrier.allele",
            BlankCarrier: new HostEngineeringSlotRef("player", "1"),
            Output: new HostEngineeringSlotRef("player", ""),
            Visibility: HostEngineeringInfoVisibility.Full);
        HostEngineeringPreviewResult preview = engineering.PreviewEngineering(ownerId, request);
        if (preview.Status != HostEngineeringPreviewStatus.Available) return;
        HostEngineeringPhenotypePrediction? phenotype = preview.PredictedPhenotype;
        HostEngineeringCarrierQueryResult carriers = engineering.QueryPlayerCarriers(ownerId,
            new HostEngineeringCarrierFilter(HostEngineeringInfoVisibility.Full));
        request = request with
        {
            ExpectedGoldCost = preview.GoldCost,
            ExpectedPlanToken = preview.PlanToken
        };
        HostEngineeringOperationResult result = engineering.ExecuteEngineering(ownerId, request);
    }
}
```

### 7.7 Hybridization, clonal propagation and natural lifecycle

- **Sexual hybridization:** pure compatibility/prediction/simulation go through `IGeneticsQuery`; authoritative self/cross batches go through `IGeneticsHostBreeding` (`StartSelfBatch`/`StartCrossBatch`, then `ClaimBatch`). Cross-species sexual compatibility requires an explicit `CompatibleSpecies` entry in the reproduction rule and schema compatibility; Base does not open cross-species natural pollination.
- **Clonal (asexual) propagation:** pure `CheckReproduction`/`SimulateReproduction`/`PredictReproduction` support registered `Clonal` rules (single parent, copied genetic content without birth annotations). Authoritative clonal production in the current Host is handled internally for the vanilla Seed Maker path (`core.propagation.clonal`); there is **no generic public Host "create clone" operation** for arbitrary third-party devices. Third-party mods needing custom cloning must not bypass Host; wait for an approved Host contract or limit themselves to pure preview/simulation and observing Host-managed clonal events.
- **Natural growth/maturity/pollination/harvest/removal:** Host manages these through SMAPI/Harmony hooks for bindings/mapped species (planting, growth speed, flower color, maturity mutations/stability, natural pollination via registered self/cross-pollination rules, harvest, seed maker clonal output, plant removal/death). Third parties observe committed results via `GetEvents`/`GetResources` and query APIs; they must not duplicate these hooks or directly mutate managed crops/materials. Host blocks giant-crop formation when a genetically managed Crop is in the candidate area (temporary safety gate; complete giant-crop genetics is not implemented). Built-in Base gameplay UI/actions are Base-owned consumers of these Host paths.
- **Do not bypass Host:** never write `StardewGenetics.Host/material` or `StardewGenetics.Host/inheritanceCarrier` ModData, never edit checkpoint/recovery files, never mutate `GeneticsCore`/`LifecycleService`/`LineageService` directly from a SMAPI mod, never create items with fake bindings, never use Harmony to duplicate Host-managed planting/harvest/machine/container mutations, and never send Host's internal network messages yourself. Host validates bindings, quantities, revisions and recovery state; bypassing it leads to rejected transactions, broken inventories/identities, lost history, save corruption/freeze or multiplayer divergence.

---

## 8. Data Management

### 8.1 Genetic material identity and quantity conservation

- **Identity is host-managed:** Host/Core assigns stable material IDs (and loaded-carrier IDs, lineage node/family IDs, gene-bank record IDs, breeding batch IDs). Third parties read IDs from APIs/snapshots/events and may store references to them in their own data, but cannot choose or forge material identities through public Host operations. Constructing a `GeneticRecord` with an arbitrary `MaterialId` does not make it authoritative; Host/AuthoritativeMaterialAuthorization verifies the committed record, complete content fingerprint, active/stored state and ownership.
- **One material ID, one tracked batch:** `LifecycleService` tracks each batch ID with state and quantity. Splitting a stack/batch creates a new batch ID and reduces the source; quantities sum conserves the original quantity. Merging checks equivalence/merge policy and replaces inputs with a new batch (or consumes/transfers according to operation), recording `BatchOrigin` contributions; terminal old records retain historical quantities but are not spendable stock. Consuming/destroying/removing moves the tracked quantity to a terminal state and history; it never creates a duplicate live batch.
- **Loaded carriers obey the same conservation:** loaded carrier batches use `TrackedCarrier` with globally disjoint IDs from material IDs; only exact payload-equivalent carriers can merge; split/partial merge conserve quantity; blank carriers are ordinary consumables with no managed ID and cannot be confused with loaded carriers. Loaded carriers cannot be planted, bred, re-extracted or used as editing targets; they are consumed by gene editing.
- **No duplication from retries/previews:** `PreviewReproduction`, `PreviewEngineering`, `PreviewGameplayOperation`, `GetBreeding`, `GetGeneBank` and `SimulateReproduction` create no authoritative state/IDs/resources. Host authoritative writes use transactions and receipts; same `RequestId` + same normalized payload must not charge/consume/create twice; different payload with same `RequestId` returns `Rejected` (`host.request.conflict` or equivalent).
- **Batch/bank/breeding virtual slots:** gene-bank records and breeding batches use Host virtual inventory addresses (`stardew.inventory/gene-bank/<recordId>`, `stardew.inventory/breeding/<materialId>`) inside the same Host joint transaction/recovery system. Third parties never construct or edit those addresses; use the Host APIs.

### 8.2 Inventory binding and gene bank

- **Binding:** Host binds physical `Item`/`Crop` objects to tracked material/carrier IDs using versioned save-scoped ModData (`StardewGenetics.Host/material`, `StardewGenetics.Host/inheritanceCarrier`). Host validates SaveId, material/carrier existence, state (`core.active`/`core.stored`), quantity equals tracked quantity, item/crop mapping and physical fingerprint. Use `IGeneticsHostEntityInspection.InspectEntity(ownerId, itemOrCrop)` to read a binding safely; `HostMaterialLookupStatus` values are `Available`, `UnsupportedEntity`, `Unbound`, `InvalidBinding`, `ForeignSave`, `MissingMaterial`, `InactiveMaterial`, `QuantityMismatch`, `MappingMismatch`, `Unauthorized`, `Unavailable`. Only `Available` (`Resolved == true`) carries a read-only `TrackedMaterial`.
- **Inventory/bank transactions:** Deposits/withdrawals/merges/splits through Host APIs preserve identity, quantities, item template (qualified item ID, quality, full RGBA color and non-genetic ModData for gene bank templates), and update lifecycle state (`core.active` ↔ `core.stored`) in the same Core candidate and joint transaction as physical player inventory writes. Gene bank records live in Host-owned Core extension key `StardewGenetics.Host/gene-bank-v1`; each record maps one-to-one to a `core.stored` material or loaded carrier; corrupted/unknown payloads are rejected and preserved, never silently reset.
- **Protection and confirmation:** `Protected` is a shared flag on the bank record. Protected records cannot be merged. Manual withdrawal from a protected record requires `ManualOperation = true` and a `ConfirmationToken` bound to the record, material, quantity, target slot, pre-state fingerprints, protection/mixed flags and revisions. Merging records with mixed lineage also requires a token (`HostGeneBankConfirmationFlags.MixedLineage`). The first request without a token returns `HostOperationStatus.ConfirmationRequired` with the token; resubmit the same intent with the token. Any state/quantity/revision change invalidates the token (`host.bank.confirmation_stale`); never reuse an old token or cache it for a different action. If confirmation is not required and you send an unexpected token, Host rejects (`host.bank.confirmation_unexpected`).
- **Gene bank carrier query:** `QueryGeneBankCarriers(ownerId, HostGeneBankCarrierFilter)` returns only `Carrier=true` records consistent with `core.stored` carrier state. `HostEngineeringInfoVisibility` controls exposed fields: `Full` exposes all; `NoChromosomeStructure` hides `SourceCopyPosition`; `NoAlleleDetails` additionally hides `LocusId`/`AlleleId`; `SpeciesOnly` returns only basic record info + `SpeciesId`. Filtering on a hidden field returns `InvalidRequest` (`host.bank.filter_restricted`); null/invalid filter returns `InvalidRequest` (`host.bank.invalid_request`). Do not use filters or counts to infer hidden fields. Base's gene bank UI consumes this query together with `QueryPlayerCarriers` to render carrier records and to enable the existing manual whole/one deposit (split), withdraw (whole/one/quantity, split) and one-click equivalent merge flows; guests receive filtered read-only display fields (`IsCarrier`/`CarrierSummary` are additive optional fields on the existing Base-private sync protocol v1).
- **Backpack carrier query:** `IGeneticsHostEngineering.QueryPlayerCarriers(ownerId, HostEngineeringCarrierFilter?)` returns `HostEngineeringCarrierQueryResult(Status, ErrorCode?, CoreRevision, Entries?)` for the current host player's backpack only. Host validates real items/bindings against committed Core lifecycle carriers; resolved entries expose visible payload/source/quantity fields, while stale/forged/missing/inactive/quantity-mismatched/resource-mismatched/double-bound entries are returned with `Resolved=false` and no identity/payload. Hidden-field filters return `InvalidRequest` (`host.engineering.filter_restricted`), invalid/null filters return `InvalidRequest` (`host.engineering.invalid_request`); do not use counts/order/errors to infer hidden data. Unresolved or unavailable projections must be treated as unknown; do not read `StardewGenetics.Host/inheritanceCarrier` ModData directly.

### 8.3 Failures, duplicates, stale previews and recovery

| Situation | Typical Host result / code | Recommended handling |
|---|---|---|
| Not initialized / no save / world or screen not ready | `Uninitialized`, `Unavailable`, `host.api.uninitialized`, `host.save.unavailable`, `host.world.unavailable` | Wait for `RegistrationCompleted`/`SaveSessionChanged(Available)` and main-screen world readiness; retry after state is valid. |
| Guest or non-main-player caller | `Unauthorized`, `host.main_player_required`, read status `Unauthorized` | Do not retry as a write from a guest; use read-only guest view/query and implement host-authoritative gameplay sync separately (not provided by Host API). |
| Save saving/frozen/recovery gate closed | `Unavailable`, `host.transaction_gate_closed`, `RecoveryRequired`, `host.transaction.recovery_required` | Stop issuing writes. On `RecoveryRequired` or `SaveSessionChanged(Frozen)`, do not attempt manual file/journal repair; log and ask the player to reload after resolving; preserve evidence. |
| Same `RequestId`, different payload | `Rejected`, `host.request.conflict` | Generate a new `RequestId` for the changed intent. Never reuse an ID with modified fields/expected values. |
| Same `RequestId`, identical payload | `Reused` (with original result where supported) | Treat as success/idempotent replay, do not re-apply side effects in your own state twice. |
| Stale revision / changed source/target/record / stale preview | `host.bank.stale`, `host.bank.source_changed`, `host.bank.target_changed`, `host.bank.record_changed`, `host.breeding.stale`, `host.breeding.source_changed`, `host.breeding.preview_changed`, `host.engineering.stale_revision`, `source_changed`, `target_changed`, `plan_changed`, `preview_stale` | Re-read authoritative snapshot (which includes current revisions), re-preview if applicable, rebuild the request with current expected fields/IDs/token, and submit with a **new** `RequestId`. |
| Confirmation required / stale token | `ConfirmationRequired` (+ token), `host.bank.confirmation_stale`, `host.bank.manual_operation_required` | For protected/mixed-lineage operations, resubmit the same intent with valid `ManualOperation`/token; if stale, restart from fresh snapshot and obtain a new token. |
| Invalid request/container/capacity | `InvalidRequest`, `host.request.invalid`, `host.invalid_request`, `host.bank.invalid_request`, `host.engineering.container_unsupported`/`container_forbidden`/`container_unavailable`/`no_output_space`, `host.breeding.no_space`/`unsupported_item`/`seedling_required` | Fix caller inputs/container/mappings/capacity; do not fabricate IDs or bypass whitelist. |
| Resource/money/policy blocking | `host.breeding.insufficient_resources`, `insufficient_money`, `host.engineering.gold_insufficient`, `locked`, `host.gameplay_policy.base_missing`/`policy_unavailable`/`overflow` | Refresh preview/snapshot, fix prerequisites/unlocks/base fee rules or provide funds/items; re-preview rather than trusting stale quote. |

**Idempotency scope:** Host API request-result caches are bounded (up to 1024 results) and cleared when the save session closes/reloads or returns to title; engineering additionally replays its result from persistent Core transaction receipts by deterministic transaction ID. Do not rely on `Reused` across a save reload for operations other than engineering; after reload/recovery, re-read state/revision and submit a new request if needed. `RequestId` values should be stable for a logical operation during a session, unique across different operations, and never reused with changed content.

**Transaction and save lifecycle:** Host uses one joint transaction flow: validate authorization/state → prepare Core candidate and material/carrier plans → verify real entities/inventory → write/verify recovery evidence → apply physical entity changes with reverse compensation on failure → commit Core candidate/receipt → re-verify post-commit Core/bank/inventory state → save-boundary confirmation. `SaveSessionChanged` reports `Unavailable` (no usable session), `Available` (normal reads/writes possible subject to gates), `Saving` (save started; new transactions blocked), `Saved` (save callback completed; normal gates may reopen after verification), `Frozen` (save/recovery failure or unresolved remote state; writes blocked until reload). This notification is not replayed after restart; always check `GetStatus()` and snapshots after load.

### 8.4 Persistence responsibilities

| Owner | Data persisted by the framework | Notes |
|---|---|---|
| **Core/Host framework** | Core save snapshot (`CoreSaveSnapshot` v1): lineage nodes/families, tracked materials/carriers and lifecycle states/quantities, material/genetic change history, batch origins, operation/reproduction calculation journals, pollination state, fulfillment receipts, engineering traces, extension data store entries, committed transaction receipts/checkpoint (embedded in host player `modData` key `StardewGenetics.Host/CheckpointV1` or SMAPI save data `genetics-checkpoint` fallback); Host joint recovery journal files under the save-adjacent `StardewGenetics.Recovery/` directory (legacy `StardewGenetics.Host/joint-recovery/` copied on load); `host-secret.bin` identity secret in Host directory; Host extension keys `StardewGenetics.Host/gene-bank-v1`, `breeding-v1`, `gameplay-policy-remainders-v1`. | Host owns atomic commit, recovery evidence, validation and save gates. Do not read/write/delete these directly; exact file formats are internal and may change. Core `IGeneticsResources.ReadExtensionData(key)` is a read-only view for the caller's existing owner-scoped extension entries only; there is no public Host extension-data write API. |
| **Base** (if installed) | `genetics-codex-v2` SMAPI save data (with `genetics-codex-v1` kept as read-only migration source), `genetics-bank-favorites-v1` / guest favorite files, `config.json` preferences. | Base-private gameplay/knowledge persistence; not Core/Host authoritative genetics state. Third parties must not depend on Base keys. |
| **Third-party mod** | All your own gameplay/UI/config/progress data, versioned and validated by you (SMAPI `ReadConfig`/`WriteConfig`, `Data.ReadSaveData`/`WriteSaveData`, or your own files). | Must not duplicate authoritative genetic records/material quantities/gene bank/batches as a second writable authority. Store stable references (`MaterialId`, lineage node/family ID, bank `RecordId`, `BatchId`) and re-query Host. Implement your own versioning, corruption fail-closed handling, migration and multiplayer sync/permissions (host-authoritative, guests read-only) if your gameplay uses them. |

### 8.5 Gene bank example

```csharp
using StardewGenetics.Host;

public static class GeneBankSample
{
    public static void Run(IGeneticsHostGeneBank bank, string ownerId)
    {
        HostGeneBankSnapshot snapshot = bank.GetGeneBank(ownerId);
        if (snapshot.Status != HostGeneBankReadStatus.Available || snapshot.Records == null) return;
        var request = new HostGeneBankRequest(
            "deposit-request-001",
            HostGeneBankAction.DepositInventory,
            ExpectedCoreRevision: snapshot.CoreRevision,
            ExpectedBankRevision: snapshot.BankRevision,
            SourceSlot: 0,
            Quantity: 1,
            ExpectedMaterialId: "material-id-from-your-snapshot",
            ExpectedQuantity: 1);
        HostGeneBankOperationResult result = bank.SubmitGeneBankOperation(ownerId, request);
        if (result.Status == HostOperationStatus.ConfirmationRequired)
        {
            request = request with { ConfirmationToken = result.ConfirmationToken };
            result = bank.SubmitGeneBankOperation(ownerId, request);
        }
        HostGeneBankCarrierQueryResult carriers = bank.QueryGeneBankCarriers(ownerId,
            new HostGeneBankCarrierFilter(
                Visibility: HostEngineeringInfoVisibility.NoAlleleDetails,
                SpeciesId: "Example.GeneticsContent.species.glowflower"));
    }
}
```

Note: the sample's deposit request would normally use actual source material/quantity values from `GetGeneBank`/your snapshot; the strings shown are placeholders to keep the example minimal.

---

## 9. Extension Points

### 9.1 Actual extension surfaces

| Surface | How to use | What it can extend | Constraints |
|---|---|---|---|
| **Declarative content pack / final asset** | SMAPI content pack targeting Host with `genetics.json`, or entries in final asset `StardewGenetics.Host/GeneticsContent` (Content Patcher `EditData` or `AssetRequested`) | Schemas, species, effects, development, reproduction, mutations, stability gates, lifecycle states/transitions, interactions, traits, dosage, legacy carriers/recipes, single-allele inheritance carriers/capabilities/compatibility, bindings | Startup only; owner ID = installed mod/content pack ID; namespace/duplicate/reference validation; freeze; no hot reload; whole load fails on errors. |
| **Startup code registration** | `IGeneticsHostApi.RegisterStartup(ownerId, Action<IGeneticsRegistry>)` | Same definitions plus code-only species kernels (`RegisterSpeciesKernel`); any combination with declarative content | Installed owner; callback before freeze, sorted by owner; exception aborts Host startup; no runtime registration. |
| **Species genetic kernel** | `RegisterSpeciesKernel(new SpeciesKernelRegistration(Id, SpeciesId, Version, Create))`; `Create(Random random, GeneticKernelContext context) => IGeneticKernel?` | Custom gamete formation (`Extract`) or clonal copying (`CloneGeneticContent`) for one species; context exposes `SpeciesId`, `Schema`, `Species`, `Segregation` options and `Default` kernel | Kernel ID and species ID in owner namespace; one kernel per species; reuse `context.Default` for default behavior; return `null` rejects kernel availability; version enters catalog/fingerprint; pure prediction degrades to `Unsupported` for species with custom kernels. |
| **Gameplay policies** | `IGeneticsHostGameplayPolicies.RegisterGameplayPolicies(ownerId, Action<IGeneticsHostPolicyRegistry>)` during startup window (call inside `RegisterStartup` callback for deterministic timing) | Base rules (`RegisterBaseRule`) for trustworthy operation base fees/consumption/output/surcharge; adjustment policies (`RegisterGoldFeePolicy`, `RegisterMaterialConsumptionPolicy`, `RegisterOutputQuantityPolicy`) evaluated with read-only Host context; engineering unlock rules (`RegisterEngineeringUnlock`) | Owner namespace `<ownerId>.`; total registrations including unlock rules ≤ 128; valid scope/operation-kind matrix; frozen with Host; callbacks must be pure and return bounded adjustments; exceptions/invalid results reject transactions and log; no direct state mutation. |
| **Host built-in game effects** | Reference `StardewGenetics.Host.effect.growth_speed` or `StardewGenetics.Host.effect.flower_color` in your `TraitRule.EffectId` / `DosageTraitRule.EffectId` | Traits/dosage that drive crop growth speed (numeric, clamped 0.5..2.0 by Host execution contract) or flower color (`#RRGGBB` discrete color) | Effect definitions/contracts are registered by Host before freeze; your other effects remain calculation-only unless you implement gameplay execution yourself. |
| **Host authoritative gameplay APIs** | `IGeneticsHostBreeding`, `IGeneticsHostGeneBank`, `IGeneticsHostEngineering`, `IGeneticsHostEntityInspection`, `IGeneticsHostApi.SubmitOperation` | Authoritative breeding, storage, engineering, inspection and limited material operations for your own gameplay/UI/economy | Main player/host only; whitelisted containers/slots; host validates state/revisions/items; no arbitrary mutation; your gameplay data stays yours. |
| **Base official content** (optional, not required) | Install Base if you want official content; Base itself uses the same content asset + startup callbacks + policy API | Official default crops/traits/carriers/fees/unlocks/skills/UI | Base defaults are not framework laws. Do not make your mod depend on Base unless intentional; without Base, supply your own content/rules/fees/unlocks. |

### 9.2 Gameplay policy registration example

This example registers (for owner `Example.GeneticsAddon`) a GoldFee base rule for Extraction, a 0.9× GoldFee adjustment policy for Extraction, and an Extraction unlock rule that unlocks from game day 1. It is called inside the startup registration window. `RegisterGameplayPolicies` returns `true` when the callback ran without throwing; **you must still inspect each registration status** because individual registrations can fail with `Closed`, `ForeignNamespace`, `InvalidOrDuplicate`, `LimitReached` or `Unauthorized`.

```csharp
using StardewGenetics.Host;

public static class PolicySample
{
    public static bool RegisterPolicies(IGeneticsHostGameplayPolicies policies, string ownerId,
        System.Action<string> log)
    {
        return policies.RegisterGameplayPolicies(ownerId, registry =>
        {
            HostGameplayPolicyRegistrationStatus baseStatus = registry.RegisterBaseRule(
                new HostGameplayBaseRuleDefinition(
                    "Example.GeneticsAddon.fee.extraction",
                    HostGameplayPolicyKind.GoldFee,
                    new HostGameplayPolicyScope(HostGameplayOperationKind.Extraction,
                        SpeciesId: "Example.GeneticsAddon.species.glowflower"),
                    200,
                    "Example extraction base fee"));
            if (baseStatus != HostGameplayPolicyRegistrationStatus.Registered)
                log($"Base rule registration failed: {baseStatus}");
            HostGameplayPolicyRegistrationStatus policyStatus = registry.RegisterGoldFeePolicy(
                new HostGameplayPolicyDefinition(
                    "Example.GeneticsAddon.policy.extraction_discount",
                    HostGameplayPolicyKind.GoldFee,
                    new HostGameplayPolicyScope(HostGameplayOperationKind.Extraction,
                        SpeciesId: "Example.GeneticsAddon.species.glowflower"),
                    "Example extraction discount"),
                context => context.Operation == HostGameplayOperationKind.Extraction
                    ? new HostGameplayPolicyAdjustment(0.9m, true, "Example discount")
                    : new HostGameplayPolicyAdjustment(1m, false));
            if (policyStatus != HostGameplayPolicyRegistrationStatus.Registered)
                log($"Policy registration failed: {policyStatus}");
            HostGameplayPolicyRegistrationStatus unlockStatus = registry.RegisterEngineeringUnlock(
                new HostEngineeringUnlockDefinition(
                    "Example.GeneticsAddon.unlock.extraction",
                    new HostGameplayPolicyScope(HostGameplayOperationKind.Extraction,
                        SpeciesId: "Example.GeneticsAddon.species.glowflower"),
                    "Example extraction unlock"),
                context => context.GameDay >= 1);
            if (unlockStatus != HostGameplayPolicyRegistrationStatus.Registered)
                log($"Unlock registration failed: {unlockStatus}");
        });
    }
}
```

Policy operation/kind support matrix (current preview):

| Operation | Base rule kinds | Adjustment policy kinds | Unlock rules |
|---|---|---|---|
| `Nursery` | GoldFee, MaterialConsumption, OutputQuantity | GoldFee, MaterialConsumption, OutputQuantity | No |
| `ArtificialHybridization` | GoldFee | GoldFee | No |
| `ClonalProduction` | None (Host reads vanilla machine base values; no external base rules) | OutputQuantity only | No |
| `Extraction` | GoldFee | GoldFee | Yes |
| `GeneEditing` | GoldFee, ModificationSurcharge | GoldFee | Yes |

Policy constraints: policy IDs/names/descriptions and scopes are validated (ID ≤ 200 chars in owner namespace, Name ≤ 200, Description ≤ 1000, condition strings ≤ 256); multipliers: GoldFee `0..10`, MaterialConsumption `0.01..4`, OutputQuantity `1..10`, combined multiplier ≤ 1,000,000, combined consumption ≥ 0.01; base gold 0..1,000,000, base unit values 1..1000 (gold allows 0); no negative/zero consumption multipliers; no script engine, no arbitrary transaction modification, no shared mutable state across calls. Gold totals are rounded once with half-away-from-zero; material/output rounding uses deterministic 10^-12 remainders stored by Host in `StardewGenetics.Host/gameplay-policy-remainders-v1` (bounded 256 entries, never auto-evicts non-zero remainders, rejects capacity overflow). Policy exceptions/invalid values/overflow block the related operation and are logged.

### 9.3 Base default gameplay strategies are not mandatory framework rules

- Base ships official default species/content, breeding parameters, extraction/editing fees, blank carrier recipe, unlock levels, profession effects and UIs. Those are Base assets/configuration and Base-private implementation, not Core/Host constants.
- A third-party mod without Base must register its own base rules if it wants `IGeneticsHostEngineering` or policy-backed breeding fees to work; without a registered Extraction/GeneEditing base rule, engineering preview/execute fails blocked with `host.gameplay_policy.base_missing` (or `host.engineering.policy_unavailable` if policies engine is unavailable). Host breeding without any registered base rule retains legacy fee handling (`FeePerItem` semantics) as described in Host API docs; with registered base rules, `FeePerItem` must match the authoritative base or the request is rejected (`host.gameplay_policy.fee_mismatch`).
- Third parties may define different fees, unlock criteria, breeding parameters, content and gameplay loops; Host only enforces the public contract, bounds and consistency. Do not hardcode Base IDs/values in shared framework contracts.

---

## 10. Multiplayer

### 10.1 Host-authoritative architecture

- The **main player (host)** is the sole authority for Core genetics state, protected physical inventory/crops/materials, gene bank, breeding batches, engineering, gameplay policies and commits. Host validates every request against real state and commits through its joint transaction/recovery system.
- **Guests** submit no authoritative writes in this preview. Host public API calls from a guest return explicit unauthorized/unavailable results, and the guest's `Role` is `HostMultiplayerRole.Guest`. The guest runs the same frozen content/rules for local query/catalog purposes and receives only read-only projections where supported.
- **`RealRemoteWritesEnabled` is a compile-time `false`** in `SmapiNetworkAdapter`. All remote transaction write paths (inventory split/plant/harvest/remove/ground pickup/destroy, container/shop/shipping/consumption) are gated off for production; guest executors are `null`; only read-only queries/views are allowed. Do not attempt to enable it via reflection/config or build your mod assuming remote writes work.

### 10.2 Role and capability matrix

| Caller / state | `Role` | `IsSaveSessionAvailable` | `CanWrite` | `RemoteWritesEnabled` | Available behavior |
|---|---|---|---|---|---|
| Not in world / not main screen | `Unknown` | `false` | `false` | `false` | Entity/save operations unavailable; API status still readable. |
| Single player (main player, screen 0) | `SinglePlayer` | `true` when save usable | `true` when world ready, save gate open, not blocked | `false` | Full host-authoritative read/preview/write APIs subject to save/write gates. |
| Multiplayer host / main player | `Host` | `true` when save usable | same as above (local host player) | `false` | Full host-authoritative APIs for local main player; guest requests not granted write authority. |
| Multiplayer guest | `Guest` | `false` (no local host save session) | `false` | `false` | `GetQuery()`/`GetMappings()` read-only after init; `GetAuthorizedInventoryView()` own-material snapshot when handshake/view valid; refresh request + change notification; all writes/entity inspection/resources/events/gene bank/breeding/engineering/gameplay preview return unauthorized/unavailable/null as documented. |

### 10.3 Read-only guest capabilities

- `IGeneticsHostApi.GetAuthorizedInventoryView()` returns `HostAuthorizedInventoryView(CoreRevision, PhysicalRevision, ViewRevision, Materials)` where each `HostAuthorizedMaterial(Index, MaterialId, Quantity, Fingerprint)` is only the guest's own authorized backpack material projection. It contains no genome/full core state and is not a transaction receipt or ownership proof beyond Host authorization.
- `RequestAuthorizedInventoryViewRefresh()` asks Host for a bounded refresh; refresh is rate/context-limited. `AuthorizedInventoryViewChanged` fires on view change/clear/expiry; always re-read `GetAuthorizedInventoryView()` and handle `null`/stale revisions; do not poll aggressively.
- Guest read-only view invalidation occurs on saving/reload/connection change/session mismatch; caches are not migrated across sessions.
- Host event subscriptions (`GetEvents`), resources (`GetResources`), entity inspection (`InspectEntity`), gene bank, breeding, engineering and gameplay preview/execute are not granted to guests in this preview.

### 10.4 Multiplayer limitations and non-claims

- Complete multiplayer support is **not implemented or verified**. Real two-machine gameplay, remote inventory/field synchronization, save/reload convergence, split-screen genetics, third-party integration and host migration/reconnection scenarios have not been verified on real hardware.
- Base has its own Base-private read-only guest sync for codex/gene-bank display snapshots via Base SMAPI messages; that is **not** part of the Host public API, does not grant write permission, and does not make multiplayer complete/verified. Do not rely on Base internals from third-party code.
- If your third-party gameplay has shared multiplayer state, you own its versioning, host authority, read-only guest handling, conflict/failure behavior and verification; never let a guest write shared authoritative data locally and assume Host will adopt it.

---

## 11. API Reference

Detailed rationale and historical contract notes are in [Docs/API.md](API.md), [Core API](../StardewGenetics.Core/Docs/API.md), [Core Modules](../StardewGenetics.Core/Docs/MODULES.md), [Host API](../StardewGenetics.Host/Docs/API.md) and [Host Modules](../StardewGenetics.Host/Docs/MODULES.md). This section is a developer-facing index of the current public surface; when in doubt, the source at the baseline commit is authoritative.

### 11.1 Conventions, versions and shared enums

- `GeneticsApiVersion.Current = "0.3.0-alpha"`; `GeneticsApiVersion.DefaultMaxPredictionCombinations = 4096`.
- Host `ApiVersion` and `HostApiStatus.ApiVersion` both expose `GeneticsApiVersion.Current`. Current Core/Host/Base project versions and Host/Base manifest versions are `1.0.0-alpha.4`; Core assembly has no separate SMAPI ID.
- Call game-entity/Host APIs on the SMAPI main thread. `ownerId` must be an installed mod/content-pack ID. Request IDs must be non-empty, ≤ 200 chars where validated, trimmed and free of control characters; reuse only for identical normalized payloads within a session.
- Effective rule fingerprint (`sg-effective-v2:...`) changes with definitions/rules (and optional inheritance definitions, mutation gates, custom lifecycle definitions, species kernels when configured); saved records with incompatible/missing definitions fail closed.
- **Core `GeneticsCapability` flags:** `None = 0`, `MaterialValidation = 1<<0`, `StructureAssessment = 1<<1`, `DevelopmentAssessment = 1<<2`, `PhenotypeEvaluation = 1<<3`, `LocusExpression = 1<<4`, `GeneticEquivalence = 1<<5`, `DefinitionCatalog = 1<<6`, `ReproductionCompatibility = 1<<7`, `ReproductionSimulation = 1<<8`, `ReproductionPrediction = 1<<9`, `StabilityEvaluation = 1<<10`, `InheritanceEngineering = 1<<11`. The current query implementation advertises all flags; check `Capabilities.RulesFrozen` and the specific bits you use.
- **Host `HostApiCapabilities` flags:** `None = 0`, `Query = 1<<0`, `Definitions = 1<<1`, `StartupRegistration = 1<<2`, `AuthorizedInventoryView = 1<<3`, `EventSubscription = 1<<4`, `SaveStatus = 1<<5`, `HostOperations = 1<<6`, `Resources = 1<<7`, `EntityInspection = 1<<8`, `GeneBank = 1<<9`, `Breeding = 1<<10`, `GameplayPolicies = 1<<11`, `Engineering = 1<<12`, `EngineeringCarrierProjection = 1<<13`, `EngineeringPhenotypePrediction = 1<<14`. Current `StartupApi.SupportedCapabilities` includes all of these; still check `GetStatus().Capabilities` and interface casts for forward/backward compatibility. Base `RequiredCapabilities` requires both B6.5 engineering projection bits alongside the earlier required bits.
- **Host enums:** `HostMultiplayerRole { Unknown, SinglePlayer, Host, Guest }`; `HostSaveSessionState { Unavailable, Available, Saving, Saved, Frozen }`; `HostOperationKind { RegisterInventoryFounder, SplitInventoryMaterial, MergeInventoryMaterial }`; `HostOperationStatus { Completed, Reused, Rejected, Unavailable, Uninitialized, Unauthorized, Unsupported, InvalidRequest, RecoveryRequired, ConfirmationRequired }`; `HostMaterialEntityKind { Unknown, Item, Plant }`; `HostMaterialLookupStatus { Available, UnsupportedEntity, Unbound, InvalidBinding, ForeignSave, MissingMaterial, InactiveMaterial, QuantityMismatch, MappingMismatch, Unauthorized, Unavailable }`; `GeneticsCapability` and Host capability flags above.
- **Core status enums:** `RegistrationStatus { Registered, Closed, ForeignNamespace, InvalidOrDuplicate }`; `TransactionStatus { Prepared, Committed, Reused, Conflict, Rejected }`; `CalculationStatus { Calculated, Reused, Conflict, InProgress }`; `MaterialError`, `ContractError`, `ReproductionError`, `ReproductionStatus`, `FusionStatus` as declared in Core.

### 11.2 Core public interfaces

Core interfaces live in `StardewGenetics.Core.Api` (assembly `StardewGenetics.Core.dll`). SMAPI third-party mods normally receive `IGeneticsQuery` via `IGeneticsHostApi.GetQuery()`, `IGeneticsResources` via `GetResources(ownerId)`, `IGeneticsEvents` via `GetEvents(ownerId)` and `IGeneticsRegistry` only inside `RegisterStartup`. `IStardewGeneticsApi` and `IGeneticsOperations` are host-assembled Core API surfaces; they are documented here for contract completeness and are not directly returned by `IGeneticsHostApi`.

#### `IStardewGeneticsApi` (`StardewGenetics.Core.Api`)

| Member | Signature | Notes |
|---|---|---|
| Version | `string ApiVersion { get; }` | Returns `GeneticsApiVersion.Current` (`0.3.0-alpha`). |
| Query | `IGeneticsQuery Genetics { get; }` | Pure query/prediction surface. |
| Registry | `IGeneticsRegistry Registry { get; }` | Null/closed outside startup; runtime registry is `ClosedRegistry` for `GeneticsApiSession` scopes. |
| Operations | `IGeneticsOperations Operations { get; }` | Logged calculations/batch primitive for trusted host sessions. |
| Resources | `IGeneticsResources Resources { get; }` | Read-only committed resource queries. |
| Events | `IGeneticsEvents Events { get; }` | Committed event subscriptions. |

`GeneticsApiSession` (trusted-host assembly helper) exposes `ForOwner(owner)` and `Close()`; it is not a third-party entry point. `GeneticsCore` is an internal-style composition root marked in source as Alpha/internal not stable public API.

#### `IGeneticsQuery` (`StardewGenetics.Core.Api`)

| Method | Signature | Capability bit | Preconditions / side effects / errors / limits |
|---|---|---|---|
| Validate | `IReadOnlyList<MaterialError> Validate(GeneticRecord record)` | `MaterialValidation` | Pure; returns validation errors (`InvalidContract`, `InvalidPloidy`, `UnknownSpecies`, `UnknownSchema`, `SpeciesSchemaMismatch`, `UnknownChromosome`, `UnknownLocus`, `UnknownAllele`, `CopyCountMismatch`, `FingerprintMismatch`); does not throw for normal invalid content. |
| AssessStructure | `StructureReport AssessStructure(GeneticRecord record)` | `StructureAssessment` | Pure; returns `Valid/Complete/PhaseKnown/Issues`. |
| AssessDevelopment | `DevelopmentAssessment AssessDevelopment(GeneticRecord record)` | `DevelopmentAssessment` | Pure; returns `Valid/Viable/Fertile/Abnormalities/Reasons`; requires an individual with a registered species development rule or returns unresolved/false assessment. |
| EvaluatePhenotype | `IReadOnlyList<PhenotypeEffect> EvaluatePhenotype(GeneticRecord record)` | `PhenotypeEvaluation` | Pure; individual only; evaluates trait/dosage/interaction/effect aggregation; throws `ArgumentException` for invalid input in lower-level service; catalog/query path checks validation. Does not apply game effects. |
| EvaluateExpression | `LocusExpression EvaluateExpression(GeneticRecord record, string locusId, AlleleExpressionMode mode = AlleleExpressionMode.Dominance, DosageBasis basis = DosageBasis.ChromosomeCopies)` | `LocusExpression` | Pure; individual only; requires registered schema/locus; invalid input throws `ArgumentException`; defaults dominance/chromosome copies. |
| Equivalent | `bool Equivalent(GeneticRecord first, GeneticRecord second)` | `GeneticEquivalence` | Pure; invalid or unknown-phase records return `false`; ignores material identity/lineage/annotations except validation requirements. |
| Capabilities | `GeneticsCapabilities Capabilities { get; }` | all (snapshot) | Returns `ApiVersion`, `Features`, `RulesFrozen`, `EffectiveRuleFingerprint` (null before freeze). |
| GetCatalog | `GeneticsCatalog GetCatalog()` | `DefinitionCatalog` | Frozen read-only snapshot of all registered definitions/rules/operations/roles/kernels/lifecycle/inheritance data; includes `RulesFrozen` and `EffectiveRuleFingerprint`. |
| CheckReproduction | `ReproductionCompatibility CheckReproduction(string ruleId, ReproductionParent first, ReproductionParent? second = null)` | `ReproductionCompatibility` | Pure; checks rule existence/species/parent count/self vs cross individual relation/schema/compatible species/viability/fertility; returns errors/blocking status `Rejected`/`ParentInfertile` etc.; does not consume random state. |
| SimulateReproduction | `ReproductionOutcome SimulateReproduction(string ruleId, ReproductionParent first, ReproductionParent? second, Random random, Func<GeneticRecord, GeneticRecord, string?>? resolveOffspring = null)` | `ReproductionSimulation` | Caller supplies `Random`; returns `ReproductionOutcome(Status, Offspring?, Assessment?, Fusion?, Errors?)`; does not log/write/save/create material ID; not exact probability distribution; null arguments/gaps throw. |
| PredictReproduction | `ReproductionPrediction PredictReproduction(string ruleId, ReproductionParent first, ReproductionParent? second = null, Func<GeneticRecord, GeneticRecord, string?>? resolveOffspring = null, int maxCombinations = GeneticsApiVersion.DefaultMaxPredictionCombinations)` | `ReproductionPrediction` | Pure exact enumeration when supported; `maxCombinations` must be >0, hard cap `100000`; `Capability` is `Exact`/`Unsupported`/`LimitExceeded`; `Exact` outcomes sum probability mass 1 and group by genetic equivalence; non-exact returns no partial distribution. Unknown rule returns `Unsupported` + `core.prediction.unknown_rule`; invalid parent/rule arguments may throw. |
| EvaluateStability | `StabilityAssessment EvaluateStability(GeneticRecord record, string triggerId)` | `StabilityEvaluation` | Pure; returns `(TriggerId, RuleConfigured, StabilityGateChance)`; no random consumption or logging. |

#### `IGeneticsRegistry` (`StardewGenetics.Core.Api`)

All 19 methods return `RegistrationStatus`: `RegisterSchema(GenomeSchema)`, `RegisterSpecies(SpeciesDefinition)`, `RegisterBinding(SpeciesBinding)`, `RegisterReproduction(ReproductionDefinition)`, `RegisterDevelopment(DevelopmentRule)`, `RegisterMutation(MutationDefinition)`, `RegisterMutationGate(MutationStabilityRule)`, `RegisterInteraction(GeneInteractionRule)`, `RegisterTrait(TraitRule)`, `RegisterDosage(DosageTraitRule)`, `RegisterEffect(EffectDefinition)`, `RegisterCarrier(CarrierDefinition)`, `RegisterRecipe(OperationRecipe)`, `RegisterSpeciesKernel(SpeciesKernelRegistration)`, `RegisterLifecycleState(LifecycleState)`, `RegisterLifecycleTransition(LifecycleTransition)`, `RegisterInheritanceCarrier(InheritanceCarrierDefinition)`, `RegisterInheritanceCapability(SpeciesInheritanceCapability)`, `RegisterInheritanceCompatibility(CrossSpeciesInheritanceRule)`. Registration rules, namespace checks, statuses and examples are in Section 6. `RegistrationSession`/`ScopedRegistry`/`ClosedRegistry` are host-side session helpers, not third-party entry points.

#### `IGeneticsOperations` (`StardewGenetics.Core.Api`)

| Method | Signature | Notes / side effects / limits |
|---|---|---|
| ExecuteBatch | `TransactionResult ExecuteBatch(string requestId, long expectedRevision, BatchRequest request)` | Requires a host-provided `BatchTransactionSession`; request action `Split`/`Merge`/`Consume`; `BatchRequest(BatchAction Action, string SourceId, int Quantity, GeneticTime Time, string? SecondId = null, string? OutputId = null, MergePolicy Policy = MergePolicy.SameGenotype, string? MixedFamilyId = null)`; commits Core batch state only, not game inventory/entities; request ID scoped by owner; same fingerprint returns `Reused`, different returns `Conflict`, invalid/closed returns `Rejected`/throws on closed session; no public Host API exposes this. |
| CalculateEngineering | `CalculationReceipt<OperationResult> CalculateEngineering(string requestId, OperationRequest request)` | Trusted host operation; validates inputs/materials and authorization; writes calculation journal/returned entry (`Calculated`/`Reused`/`Conflict`/`InProgress`); `OperationRequest(string OperationId, IReadOnlyList<GeneticRecord> Inputs, IReadOnlyDictionary<string,string>? Parameters = null)`; does not deduct/deliver resources or create authoritative materials. |
| CalculateReproduction | `CalculationReceipt<ReproductionOutcome> CalculateReproduction(string requestId, string ruleId, ReproductionParent first, ReproductionParent? second = null)` | Trusted host operation; validates parents/materials; journals calculation; same receipt statuses; does not commit resources/identity. |

#### `IGeneticsResources` (`StardewGenetics.Core.Api`)

All methods are read-only and query the latest committed snapshot at call time through Host's committed reader; they return immutable/read-only copies; authorization checks apply to referenced lineage/donor IDs and can throw `UnauthorizedAccessException` or `InvalidOperationException` when the session is closed.

| Method | Signature | Returns / notes |
|---|---|---|
| FindBatchOrigin | `BatchOrigin? FindBatchOrigin(string materialId)` | Split/merge origin sources/contributions, or null. |
| FindMaterial | `TrackedMaterial? FindMaterial(string materialId)` | Current committed tracked material snapshot (record/state/quantity/history level/timestamps/biological status), or null; checks lineage references. |
| GetHistory | `IReadOnlyList<MaterialHistoryEntry> GetHistory(string materialId)` | Lifecycle history entries for the material ID. |
| GetGeneticHistory | `IReadOnlyList<GeneticChangeEntry> GetGeneticHistory(string materialId)` | Genetic before/after snapshots/donors/time; authorizes donor material IDs and lineage references in before/after. |
| FindLineage | `LineageNode? FindLineage(string nodeId)` | Lineage node or null; snapshots parent array. |
| GetAncestors | `IReadOnlyList<LineageNode> GetAncestors(string nodeId)` | All ancestors; rejects whole query if any ancestor is unauthorized. |
| GetLifecycleStates | `IReadOnlyList<LifecycleState> GetLifecycleStates()` | Current save's lifecycle state definitions snapshot. |
| GetLifecycleTransitions | `IReadOnlyList<LifecycleTransition> GetLifecycleTransitions()` | Current save's lifecycle transition definitions snapshot. |
| ReadExtensionData | `ExtensionData? ReadExtensionData(string key)` | Reads the caller owner's existing extension entry `(OwnerId, Key)` only: `ExtensionData(OwnerId, Key, Version, Revision, Payload)`; no write API. |

#### `IGeneticsEvents` (`StardewGenetics.Core.Api`)

| Method | Signature | Notes |
|---|---|---|
| Subscribe | `bool Subscribe(string subscriptionId, string eventType, Action<GeneticEvent> handler)` | Returns false if session closed/blank IDs/null handler/duplicate subscription ID; subscription ID is scoped per owner; exact event type match; authorization checked at delivery; subscriber exceptions are isolated by Host; `GeneticEvent(TransactionId, Index, Revision, Type, SubjectId, Payload)`; event types include `GeneticEventTypes` constants and Host event strings such as `core.gene_bank.deposit`/`withdraw`/`merge`, `core.breeding.nursery`/`start`, `core.engineering.extract`/`edit`. |
| Unsubscribe | `bool Unsubscribe(string subscriptionId)` | Removes subscription, false if missing/closed. Events are not persisted/replayed across reload or reconnect. |

### 11.3 Host public interfaces and DTOs

`StartupApi` (internal constructor, returned by `ModEntry.GetApi()`) implements all five Host extension interfaces plus `IGeneticsHostApi`. Retrieve them with `Helper.ModRegistry.GetApi<T>("StardewGenetics.Host")` and gate usage by `HostApiCapabilities` and null checks.

#### `IGeneticsHostApi` (`StardewGenetics.Host`)

| Member | Signature | Preconditions / side effects / errors / limits | Capability |
|---|---|---|---|
| ApiVersion | `string ApiVersion { get; }` | Returns `0.3.0-alpha`; compare exactly. | — |
| GetStatus | `HostApiStatus GetStatus()` | Pure; returns `HostApiStatus(ApiVersion, Capabilities, IsInitialized, IsSaveSessionAvailable, CanWrite, Role, RemoteWritesEnabled)`; `RemoteWritesEnabled` always `false`. | `SaveStatus` |
| RegisterStartup | `bool RegisterStartup(string ownerId, Action<IGeneticsRegistry> register)` | Before completion/freeze; owner must be installed mod ID; duplicate owner or closed window/blank callback returns `false`; callback invoked once sorted by owner; callback exception aborts Host startup. | `StartupRegistration` |
| GetQuery | `IGeneticsQuery? GetQuery()` | `null` before initialization or failed startup; read-only. | `Query` |
| GetResources | `IGeneticsResources? GetResources(string ownerId)` | Requires initialized + installed owner + host save session; returns null otherwise/on guest; scoped read-only resource view invalidated on save change. | `Resources` |
| GetMappings | `IReadOnlyList<SpeciesBinding>? GetMappings()` | Returns frozen catalog bindings snapshot or null before init; includes both species and legacy carrier bindings. | `Definitions` |
| GetEvents | `IGeneticsEvents? GetEvents(string ownerId)` | Requires initialized + installed owner + host event session (save loaded); null otherwise/guest; session invalidated on save close. | `EventSubscription` |
| SubmitOperation | `HostOperationResult SubmitOperation(HostOperationRequest request)` | `HostOperationRequest(string RequestId, HostOperationKind Kind, int SourceSlot, int TargetSlot = -1, int Quantity = 1)`; host main player only; founder/split/merge as in Section 7.4; returns `HostOperationResult(HostOperationStatus Status, string? ErrorCode = null)`; exceptions freeze transactions and return `RecoveryRequired` (`host.operation.failed`). | `HostOperations` |
| GetAuthorizedInventoryView | `HostAuthorizedInventoryView? GetAuthorizedInventoryView()` | Guest-only read-only own-material view; null if not guest/not ready/view invalid/expired. | `AuthorizedInventoryView` |
| RequestAuthorizedInventoryViewRefresh | `bool RequestAuthorizedInventoryViewRefresh()` | Guest-only bounded refresh request; false if context not ready/throttled/unsupported. | `AuthorizedInventoryView` |
| AuthorizedInventoryViewChanged | `event Action? AuthorizedInventoryViewChanged` | Guest view changed/cleared/expired notification; no persisted replay. | `AuthorizedInventoryView` |
| RegistrationCompleted | `event Action? RegistrationCompleted` | Fires once after registration, policy freeze, rule freeze and runtime initialization all complete; not replayed if already fired; subscriber exceptions isolated. | `StartupRegistration` |
| SaveSessionChanged | `event Action<HostSaveSessionState>? SaveSessionChanged` | State changes `Unavailable/Available/Saving/Saved/Frozen`; not replayed; subscriber exceptions isolated; guests have no host save session and may only observe clear/reset (`Unavailable`) notifications, never host `Available`/`Saving`/`Saved` sessions. | `SaveStatus` |

Related DTOs: `HostApiStatus` above; `HostOperationRequest`/`HostOperationResult` above; `HostAuthorizedInventoryView(long CoreRevision, long PhysicalRevision, long ViewRevision, IReadOnlyList<HostAuthorizedMaterial> Materials)`; `HostAuthorizedMaterial(int Index, string MaterialId, int Quantity, string Fingerprint)`.

#### `IGeneticsHostEntityInspection` (`StardewGenetics.Host`)

| Member | Signature | Notes |
|---|---|---|
| InspectEntity | `HostMaterialEntityLookup InspectEntity(string ownerId, object? entity)` | Read-only; requires installed owner, Host initialized, main player, main screen, world ready, save session usable; accepts real `StardewValley.Item` or `StardewValley.Crop`; validates binding SaveId/format, material existence/state (`core.active`/`core.stored`), quantity equal to stack/tracked quantity, explicit mapping, plant location/current reference; returns `HostMaterialEntityLookup(Status, MaterialId?, SpeciesId?, ObjectId?, Role?, EntityKind, TrackedMaterial? Material)` where `Resolved == (Status == Available && Material != null && MaterialId non-empty)`. Never mutates or reads cross-player data. |
| InspectionRevision | `long InspectionRevision => 0` (default interface member; `StartupApi` implements) | Increments on committed material changes/save load/close; use to invalidate your caches; exceptions return 0 in `StartupApi`. |

`HostMaterialLookupStatus`: `Available`, `UnsupportedEntity`, `Unbound`, `InvalidBinding`, `ForeignSave`, `MissingMaterial`, `InactiveMaterial`, `QuantityMismatch`, `MappingMismatch`, `Unauthorized`, `Unavailable`.

#### `IGeneticsHostMaterialEligibility` (`StardewGenetics.Host`)

| Member | Signature | Notes |
|---|---|---|
| QueryMaterialEligibility | `HostMaterialEligibility QueryMaterialEligibility(string ownerId, object? entity, HostMaterialUse use)` | Alpha R03-R1 read-only unified material eligibility query; reuses Host entity resolution, frozen catalog mappings and existing breeding/gene bank/engineering rules; `HostMaterialUse` is `BreedingNursery`/`BreedingParent`/`GeneBankDeposit`/`EngineeringExtraction`/`EngineeringGeneEditing`; returns `HostMaterialEligibility(Status, Relevant, Eligible, ReasonCode, ProvenRoles, OperationRole, Lookup)`. Never mutates entities/inventory/genetic state/XP/transactions and never grants write authorization; exposes no raw receipts or transaction logs; local main-player entities only. |
| QueryGeneBankMaterialEligibility | `HostMaterialEligibility QueryGeneBankMaterialEligibility(string ownerId, string recordId, HostMaterialUse use)` | Read-only eligibility for a current-save gene bank record; caches read-only results by commit generation; missing/invalid records, guests and unavailable sessions fail closed. |

`ProvenRoles` combines explicit mappings with committed harvest provenance (`seed`+`harvest` dual-use items include `harvest` only with valid provenance; split inherits provenance, merge requires every contributing source to be proven, missing/cyclic/over-limit chains fail closed). `ReasonCode` uses stable `host.material.*`/`host.breeding.*`/`host.bank.*`/`host.engineering.*` codes mapped by Base to existing localized keys. Capability bit: `HostApiCapabilities.MaterialEligibility`.

#### `IGeneticsHostGeneBank` (`StardewGenetics.Host`)

| Member | Signature | Preconditions / side effects / errors / limits |
|---|---|---|
| GetGeneBank | `HostGeneBankSnapshot GetGeneBank(string ownerId)` | Read-only; installed owner, initialized, host/main player, main screen/world, save session usable; returns `HostGeneBankSnapshot(HostGeneBankReadStatus Status, string? ErrorCode, long CoreRevision, long BankRevision, IReadOnlyList<HostGeneBankRecord>? Records)`; statuses `Available/Unavailable/Uninitialized/Unauthorized/Corrupt/InvalidRequest`; record fields `RecordId, MaterialId, Quantity, QualifiedItemId, DisplayName, Quality, HostGeneBankColor? Color, Protected, HostMaterialEntityLookup Lookup, bool IsCarrier` (`Color` RGBA byte alpha default 255; `IsCarrier` init property default false). No mutation. |
| SubmitGeneBankOperation | `HostGeneBankOperationResult SubmitGeneBankOperation(string ownerId, HostGeneBankRequest? request)` | Host main player/local write gate only; actions `DepositInventory`, `WithdrawToInventory`, `MergeRecords`, `SetProtection`; request fields `RequestId, Action, ExpectedCoreRevision, ExpectedBankRevision, SourceSlot=-1, RecordId=null, TargetRecordId=null, TargetSlot=-1, Quantity=1, ExpectedMaterialId=null, ExpectedQuantity=0, ExpectedTargetMaterialId=null, ExpectedTargetQuantity=0, ProtectionValue=null, ConfirmationToken=null, ManualOperation=false`; result `HostGeneBankOperationResult(HostOperationStatus Status, string? ErrorCode, IReadOnlyList<string>? AffectedRecordIds, HostGeneBankConfirmationFlags Confirmations, string? ConfirmationToken, int TargetSlot=-1)`; same `RequestId` + normalized payload idempotent within session (`Reused`), different payload conflict; `ConfirmationRequired` for protected manual withdraw/mixed-lineage merge with token; protected merge rejected; post-commit mismatch/exception => `RecoveryRequired`; no direct record editing. |
| QueryGeneBankCarriers | `HostGeneBankCarrierQueryResult QueryGeneBankCarriers(string ownerId, HostGeneBankCarrierFilter? filter)` | Read-only; host/main player only; filter `HostGeneBankCarrierFilter(HostEngineeringInfoVisibility Visibility = Full, string? SpeciesId = null, string? LocusId = null, string? AlleleId = null, string? DefinitionId = null)`; result `HostGeneBankCarrierQueryResult(HostGeneBankReadStatus Status, string? ErrorCode, long CoreRevision, long BankRevision, IReadOnlyList<HostGeneBankCarrierEntry>? Entries)`; `HostGeneBankCarrierEntry(RecordId, MaterialId, Quantity, QualifiedItemId, Protected, Visibility, SpeciesId, DefinitionId?, ResourceId?, LocusId?, int? SourceCopyPosition?, AlleleId?, SourceMaterialId?, TraceId?, ExtractedAtClockId?, long? ExtractedAtTick?)`; visibility filtering as in Section 8.2; null/invalid/hidden-field filter => `InvalidRequest`; corrupt/material mismatch => `Corrupt`. |

`HostOperationStatus.ConfirmationRequired` is returned with `ConfirmationToken` and `Confirmations` flags (`ProtectedRecord`, `MixedLineage`). `HostGeneBankConfirmationFlags` is `[Flags]`: `None = 0`, `ProtectedRecord = 1`, `MixedLineage = 2`.

#### `IGeneticsHostBreeding` (`StardewGenetics.Host`)

| Member | Signature | Preconditions / side effects / errors / limits |
|---|---|---|
| GetBreeding | `HostBreedingSnapshot GetBreeding(string ownerId)` | Read-only; installed owner, initialized, host/main player, screen/world, save usable; returns `HostBreedingSnapshot(HostBreedingReadStatus Status, string? ErrorCode, long CoreRevision, long BreedingRevision, long CurrentDay, IReadOnlyList<HostBreedingBatchView>? Batches)`; statuses `Available/Unavailable/Uninitialized/Unauthorized/Corrupt`; batch view fields `BatchId, Kind ("Self"/"Cross"), RuleId, SpeciesId, HostBreedingBatchStatus Status (InProgress/Ready/Claimed/Failed), SubmittedDay, ReadyDay, Attempts, OutputCount, Parents (HostBreedingParentView: Index, MaterialId, QualifiedItemId, DisplayName, Quality, Color, Lookup), AttemptResults (HostBreedingAttemptView: Index, Status, FusionStatus, Viable, Fertile, Ploidy, OutputMaterialId), Outputs (HostBreedingOutputView: Index, AttemptIndex, MaterialId, QualifiedItemId, DisplayName, Lookup)`. No mutation. |
| SubmitBreedingOperation | `HostBreedingOperationResult SubmitBreedingOperation(string ownerId, HostBreedingRequest? request)` | Host main player/local write gate only; actions `Nursery`, `StartSelfBatch`, `StartCrossBatch`, `ClaimBatch`, `UprootPlant`; `HostBreedingRequest` positional fields `RequestId, Action, ExpectedCoreRevision, ExpectedBreedingRevision, SourceSlot=-1, SecondSlot=-1, Quantity=1, ExpectedSourceQuantity=0, ExpectedSecondQuantity=0, ExpectedMaterialId=null, ExpectedSecondMaterialId=null, ExpectedMoney=null, BatchId=null, LocationName=null, TileX=-1, TileY=-1, Pot=false, FeePerItem=0, DurationDays=1, TransplantReductionDays=1, RuleId=null` plus init properties `ExpectedGoldCost`, `ExpectedMaterialConsumption`, `ExpectedOutputQuantity`; result `HostBreedingOperationResult(HostOperationStatus Status, string? ErrorCode, string? BatchId, int CreatedCount, int OutputCount, int FailedCount, int MoneySpent, int TargetSlot, IReadOnlyList<string>? OutputMaterialIds)`; limits/errors as in Section 7.4 and Troubleshooting; same request ID + normalized payload (including expected optional fields) idempotent within session, different payload conflict; `RecoveryRequired` freezes writes. |

#### `IGeneticsHostGameplayPolicies` and `IGeneticsHostPolicyRegistry` (`StardewGenetics.Host`)

| Member | Signature | Notes |
|---|---|---|
| GetGameplayPolicies | `HostGameplayPolicySnapshot? GetGameplayPolicies(string ownerId)` | Installed owner required; returns frozen snapshot `HostGameplayPolicySnapshot(bool Frozen, IReadOnlyList<HostGameplayBaseRuleDefinition> BaseRules, IReadOnlyList<HostGameplayPolicyDefinition> Policies)` plus init `EngineeringUnlocks` list; null if owner not installed/blank. Read-only; can be read before/after freeze (Frozen reports state). |
| RegisterGameplayPolicies | `bool RegisterGameplayPolicies(string ownerId, Action<IGeneticsHostPolicyRegistry> register)` | Allowed during startup initialization window before Host freezes policies; owner valid/installed; returns false if closed/window closed/callback throws; callback receives owner-scoped registry; inspect individual `HostGameplayPolicyRegistrationStatus` results. |
| PreviewGameplayOperation | `HostGameplayQuoteResult PreviewGameplayOperation(string ownerId, HostGameplayPreviewRequest? request)` | Host main player, initialized, screen/world, save usable; request `HostGameplayPreviewRequest(HostGameplayOperationKind Operation, int SourceSlot, int SecondSlot = -1, int Quantity = 1, bool Cross = false)`; returns `HostGameplayQuoteResult(HostGameplayQuoteStatus Status, string? ErrorCode, HostGameplayQuote? Quote, long CoreRevision, long BreedingRevision)`; statuses `Available/Unavailable/Unauthorized/Uninitialized/InvalidRequest/Blocked`; quote includes operation/quantity/gold base+final+multiplier/material consumption base+final+multiplier/output base+final+multiplier and `Policies` lines; no side effects; `ClonalProduction` preview returns `InvalidRequest` `host.gameplay_policy.invalid_context`; quantity 1..100, valid source slot/operation. |
| RegisterBaseRule | `HostGameplayPolicyRegistrationStatus RegisterBaseRule(HostGameplayBaseRuleDefinition rule)` | `HostGameplayBaseRuleDefinition(string Id, HostGameplayPolicyKind Kind, HostGameplayPolicyScope Scope, int BaseValue, string Name, int Version = 1, string? Description = null)`; only allowed operation/kind combos in matrix; base gold 0..1,000,000, non-gold unit 1..1000; no evaluator; ID in owner namespace; total registrations ≤128; frozen -> `Closed`. |
| RegisterGoldFeePolicy / RegisterMaterialConsumptionPolicy / RegisterOutputQuantityPolicy | `HostGameplayPolicyRegistrationStatus RegisterGoldFeePolicy(HostGameplayPolicyDefinition policy, Func<HostGameplayPolicyContext, HostGameplayPolicyAdjustment> evaluate)` (same shape for other kinds) | `HostGameplayPolicyDefinition(string Id, HostGameplayPolicyKind Kind, HostGameplayPolicyScope Scope, string Name, int Version = 1, string? Description = null)`; kind must match method; evaluator receives `HostGameplayPolicyContext(PlayerId, SaveId, Operation, Quantity, SpeciesId?, MaterialId?, ItemId?, EquipmentId?, GameDay, TimeOfDay, Season?, Variant?, BaseConsumptionQuantity, BaseOutputQuantity, OutputItemId?)` + init `EffectiveModificationCount`; returns `HostGameplayPolicyAdjustment(decimal Multiplier, bool Active = true, string? Note = null)`; active multiplier bounds/matrix apply; inactive must be multiplier 1; frozen/closed statuses. `HostGameplayPolicyScope(Operation, SpeciesId?, ItemId?, Variant?)` validates non-control trimmed strings ≤256; `Variant` intended for artificial hybridization mode (e.g. `"self"`/`"cross"`). |
| RegisterEngineeringUnlock | `HostGameplayPolicyRegistrationStatus RegisterEngineeringUnlock(HostEngineeringUnlockDefinition definition, Func<HostEngineeringUnlockContext, bool> evaluate)` | `HostEngineeringUnlockDefinition(Id, Scope (Extraction or GeneEditing only, Variant null), Name, Version = 1, Description?)`; `HostEngineeringUnlockContext(PlayerId, SaveId, Operation, SpeciesId?, MaterialId?, ItemId?, CarrierDefinitionId?, EquipmentId?, GameDay, TimeOfDay, Season?)`; evaluator exception fail-closed (blocks); ID owner namespace/unique/total ≤128; frozen `Closed`. |

Related types: `HostGameplayOperationKind { Nursery, ArtificialHybridization, ClonalProduction, Extraction, GeneEditing }`; `HostGameplayPolicyKind { GoldFee, MaterialConsumption, OutputQuantity, ModificationSurcharge }`; registration statuses `{ Registered, Closed, Unauthorized, ForeignNamespace, InvalidOrDuplicate, LimitReached }`; quote statuses `{ Available, Unavailable, Unauthorized, Uninitialized, InvalidRequest, Blocked }`; `HostGameplayPolicyLine(PolicyId, OwnerId, Kind, Name, Description, Version, Multiplier, Active, Effective, Note)`; `HostGameplayQuote(Operation, Quantity, GoldBasePerUnit, GoldBaseCost, GoldCost, GoldMultiplier, MaterialConsumptionBase?, MaterialConsumption?, MaterialConsumptionMultiplier, OutputQuantityBase?, OutputQuantity?, OutputQuantityMultiplier, Policies)`. `ModificationSurcharge` is only valid for `RegisterBaseRule` on GeneEditing and supplies per-effective-replacement surcharge base value; it is not a normal adjustment policy.

#### `IGeneticsHostEngineering` (`StardewGenetics.Host`)

| Member | Signature | Preconditions / side effects / errors / limits |
|---|---|---|
| PreviewEngineering | `HostEngineeringPreviewResult PreviewEngineering(string ownerId, HostEngineeringRequest? request)` | Host main player, installed owner, initialized, world/save usable (preview needs `SessionUsable` not full write gate); no side effects; returns `HostEngineeringPreviewResult(Status, ErrorCode, Operation?, CoreRevision, SourceMaterialCost, BlankCarrierCost, LoadedCarrierCost, GoldBaseCost, ModificationSurcharge, GoldCost, GoldMultiplier, Policies?, TargetSlot?, Unlocked, FailedUnlocks?, ExpectedResult?, PlanToken?)` plus init property `PredictedPhenotype?` (`HostEngineeringPhenotypePrediction(Status, ReasonCode?, Effects?)`; `Status { Known, Unknown, Restricted }`, effects expose only `EffectId`, before/after `HostEngineeringPhenotypeValue(NumericValue?, DiscreteValues?, Blocked)` and `Changed`). `HostEngineeringPreviewStatus { Available, Unavailable, Unauthorized, Uninitialized, InvalidRequest, Blocked }`; expected result filtered by `Visibility` (`HostEngineeringInfoVisibility { Full, NoChromosomeStructure, NoAlleleDetails, SpeciesOnly }`); Full/NoChromosomeStructure prediction = `Known`, NoAlleleDetails/SpeciesOnly = `Restricted` (no effects), extraction = `Unknown` (`extraction_requires_recipient`), evaluation unavailable = `Unknown` (`prediction_unavailable`). Deterministic genetic expression only; no guarantee for random/environment outcomes. Blocked reasons include `host.engineering.locked` + `FailedUnlocks`, `gold_insufficient`, `carrier_insufficient`, `blank_carrier_insufficient`, `no_output_space`, policy errors, Core inheritance errors. |
| ExecuteEngineering | `HostEngineeringOperationResult ExecuteEngineering(string ownerId, HostEngineeringRequest? request)` | Host main player + write gate; re-plans/validates authoritative state, revisions, gold/expected cost, plan token, inventory/containers; commits immediately in a single joint transaction (no async task/queue/storage time); result `HostEngineeringOperationResult(Status, ErrorCode?, TransactionId?, ResultId?, ResultKind?, ResultSpeciesId?, ResultItemId?, TraceId?, GoldSpent, TargetSlot?, PlanToken?)`; `Status` uses `HostOperationStatus` (`Completed`, `Reused`, `Rejected`, `Unavailable`, `Uninitialized`, `Unauthorized`, `Unsupported`, `InvalidRequest`, `RecoveryRequired`); same `RequestId` + normalized fingerprint replays persistent receipt as `Reused`; different payload `host.request.conflict`; stale expected revision `host.engineering.stale_revision`; changed cost/plan `host.engineering.plan_changed`/`preview_stale`; container/role/capacity/gold/unlock/policy errors as listed; exceptions/mismatch return `RecoveryRequired` and freeze writes. |
| QueryPlayerCarriers | `HostEngineeringCarrierQueryResult QueryPlayerCarriers(string ownerId, HostEngineeringCarrierFilter? filter)` | Read-only current host player backpack loaded-carrier projection; default interface implementation returns `Unavailable` (`host.engineering.carrier_query.unsupported`) for older implementers. Owner installed, Host initialized, main player/host role, save usable; statuses `HostEngineeringCarrierQueryStatus { Available, Unavailable, Uninitialized, Unauthorized, Corrupt, InvalidRequest }`; filter `HostEngineeringCarrierFilter(Visibility = Full, SpeciesId?, LocusId?, AlleleId?, DefinitionId?)`; entry `HostEngineeringCarrierEntry(SlotIndex, Resolved, CarrierMaterialId?, Quantity, QualifiedItemId, Visibility, SpeciesId?, DefinitionId?, ResourceId?, LocusId?, int? SourceCopyPosition?, AlleleId?, SourceMaterialId?, TraceId?, ExtractedAtClockId?, long? ExtractedAtTick?)`; hidden/invalid filter => `InvalidRequest` (`host.engineering.filter_restricted`/`host.engineering.invalid_request`); unresolved entries have no identity/payload; no side effects or write capability. |

Request types: `HostEngineeringSlotRef(string Container, string Slot = "")` — container accepted only `"player"`, `"gene-bank"`, or canonical `"chest:<location>:<x>,<y>"`; slot is numeric backpack/chest index (string) or bank record ID; empty slot for output means auto-select/new record. `HostEngineeringReplacement(string LocusId, int CopyPosition, HostEngineeringSlotRef Carrier)`; `HostEngineeringRequest(string RequestId, HostEngineeringOperation Operation, long ExpectedCoreRevision, HostEngineeringSlotRef Source, string Role, string? LocusId = null, int CopyPosition = -1, string? CarrierDefinitionId = null, IReadOnlyList<HostEngineeringReplacement>? Replacements = null, HostEngineeringSlotRef? BlankCarrier = null, HostEngineeringSlotRef? Output = null, HostEngineeringInfoVisibility Visibility = Full, int? ExpectedGoldCost = null, string? ExpectedPlanToken = null)`. `HostEngineeringOperation { Extraction, GeneEditing }`. Extraction requires `LocusId`, `CopyPosition >= 0`, `CarrierDefinitionId`, no replacements; `BlankCarrier` optional (if omitted, auto-finds blank carrier in player then source container; gene bank blank not allowed). GeneEditing requires non-empty `Replacements`, forbids `LocusId`/`CopyPosition`/`CarrierDefinitionId`/`BlankCarrier`; target role must be editable; plants rejected (`PlantNotAllowed`); output may be `"player"`/`"gene-bank"`/accessible ordinary chest; auto output order: freed source/target/carrier/blank slots first, then player backpack, else `no_output_space`. Visibility does not change execution result or stored data; hidden preview fields are null.

`HostEngineeringResultPreview(string Kind, string SpeciesId, int? Ploidy = null, string? DefinitionId = null, string? ResourceId = null, IReadOnlyList<HostEngineeringChangePreview>? Changes = null, string? LocusId = null, string? AlleleId = null)`; `HostEngineeringChangePreview(string LocusId, int CopyPosition, string BeforeAllele, string AfterAllele)`; `HostEngineeringPhenotypeValue(double? NumericValue, IReadOnlyList<string>? DiscreteValues, bool Blocked)`; `HostEngineeringPhenotypeEffect(string EffectId, HostEngineeringPhenotypeValue? Before, HostEngineeringPhenotypeValue? After, bool Changed)`; `HostEngineeringPhenotypePrediction(HostEngineeringPhenotypePredictionStatus Status, string? ReasonCode = null, IReadOnlyList<HostEngineeringPhenotypeEffect>? Effects = null)`; `HostEngineeringCarrierQueryResult(HostEngineeringCarrierQueryStatus Status, string? ErrorCode = null, long CoreRevision = 0, IReadOnlyList<HostEngineeringCarrierEntry>? Entries = null)`; `HostEngineeringUnlockDefinition(string Id, HostGameplayPolicyScope Scope, string Name, int Version = 1, string? Description = null)`; `HostEngineeringUnlockContext(long PlayerId, string SaveId, HostEngineeringOperation Operation, string? SpeciesId, string? MaterialId, string? ItemId, string? CarrierDefinitionId, string? EquipmentId, long GameDay, int TimeOfDay, string? Season)`.

#### Public content asset constant

`StardewGenetics.Host.GeneticsContentAsset.Name = "StardewGenetics.Host/GeneticsContent"` — SMAPI final asset name; type `Dictionary<string, StardewGenetics.Core.Content.GeneticContentPack>`.

### 11.4 Error code and limit summary

Full lists and rationale are in [Host API](../StardewGenetics.Host/Docs/API.md) and [Docs/API.md](API.md). Common stable codes:

| Domain | Representative codes / statuses |
|---|---|
| Ownership/initialization/write gate | `host.owner.unauthorized`, `host.api.uninitialized`, `host.save.unavailable`, `host.world.unavailable`, `host.main_player_required`, `host.transaction_gate_closed`, `host.write.unavailable`, `host.request.invalid`, `host.request.conflict`, `host.operation.failed`, `host.operation.unsupported`, `host.transaction.recovery_required` |
| Host founder/batch operations | `host.founder.invalid_request`, `host.founder.unavailable`, `host.founder.already_bound`, `host.founder.not_eligible`, `host.inventory.invalid_request`, `host.inventory.unavailable`, `host.batch.rejected` |
| Gene bank | `host.bank.unavailable`, `host.bank.payload_invalid`, `host.bank.invariant_failed`, `host.bank.stale`, `host.bank.invalid_request`, `host.bank.filter_restricted`, `host.bank.source_changed`, `host.bank.target_changed`, `host.bank.record_missing`, `host.bank.record_changed`, `host.bank.unsupported_item`, `host.bank.invalid_quantity`, `host.bank.duplicate_record`, `host.bank.target_unavailable`, `host.bank.no_space`, `host.bank.merge_incompatible`, `host.bank.merge_overflow`, `host.bank.protected_merge_forbidden`, `host.bank.manual_operation_required`, `host.bank.confirmation_required`, `host.bank.confirmation_stale`, `host.bank.confirmation_unexpected`, `host.bank.plan_invalid`, `host.bank.transaction_rejected`, `host.bank.post_commit_mismatch`, `host.bank.inventory_unavailable`, `host.bank.corrupt` |
| Breeding | `host.breeding.unavailable`, `host.breeding.corrupt`, `host.breeding.invalid_request`, `host.breeding.stale`, `host.breeding.source_changed`, `host.breeding.unsupported_item`, `host.breeding.seedling_required`, `host.breeding.harvest_not_viable`, `host.breeding.insufficient_individuals`, `host.breeding.rule_missing`, `host.breeding.incompatible`, `host.breeding.incompatible_parents`, `host.breeding.parent_infertile`, `host.breeding.parent_not_viable`, `host.breeding.preview_changed`, `host.breeding.insufficient_resources`, `host.breeding.insufficient_money`, `host.breeding.invalid_quantity`, `host.breeding.no_space`, `host.breeding.crop_unavailable`, `host.breeding.too_far`, `host.breeding.crop_busy`, `host.breeding.crop_unsupported`, `host.breeding.unsupported_species`, `host.breeding.growth_too_early`, `host.breeding.crop_pollinated`, `host.breeding.template_mapping`, `host.breeding.plan_invalid`, `host.breeding.transaction_rejected`, `host.breeding.post_commit_mismatch` |
| Gameplay policies | `host.gameplay_policy.invalid_context`, `base_conflict`, `base_missing`, `policy_invalid`, `too_many_policies`, `overflow`, `remainder_capacity`, `corrupt`, `capacity`, `fee_mismatch`, `unlock_invalid` (all prefixed `host.gameplay_policy.`) |
| Engineering | `host.engineering.invalid_request`, `invalid_state`, `inventory_invalid`, `source_changed`, `target_changed`, `role_invalid`, `carrier_changed`, `carrier_insufficient`, `blank_carrier_insufficient`, `invalid_stack_binding`, `container_unsupported`, `container_forbidden`, `container_unavailable`, `target_invalid`, `no_output_space`, `gold_insufficient`, `locked`, `policy_unavailable`, `plan_changed`, `preview_stale`, `stale_revision`, `transaction_rejected`, `internal`, `post_commit_mismatch`, `filter_restricted`, `carrier_unavailable`, `carrier_query.unsupported` (prefixed `host.engineering.`), plus `host.request.conflict` |
| Core inheritance engineering | `core.inheritance.invalid_request`, `rules_not_frozen`, `invalid_plan`, `stale_plan`, `missing_material`, `forged_material`, `invalid_material`, `inactive_material`, `unsupported_source`, `unsupported_target`, `source_role_not_allowed`, `target_role_not_allowed`, `plant_not_allowed`, `unknown_definition`, `missing_dependency`, `unknown_locus`, `invalid_selection`, `phase_unknown`, `structure_change_forbidden`, `unknown_allele`, `cross_species_forbidden`, `cross_species_allele_forbidden`, `carrier_not_material`, `material_not_carrier`, `missing_carrier`, `invalid_carrier`, `inactive_carrier`, `carrier_mismatch`, `carrier_insufficient`, `duplicate_target`, `no_change`, `duplicate_identity`, `duplicate_trace`, `duplicate_event`, `invalid_time`, `lineage_invalid`, `invalid_result`, `state_conflict`, `insufficient_material` |
| Core prediction/merge/operations | `core.prediction.unknown_rule`, `core.prediction.parent_infertile`, `core.prediction.incompatible_parents`; `core.merge.structure`, `core.merge.annotations`, `core.merge.lineage`, `core.merge.origin`, `core.merge.custom`, `core.merge.mixed_id`; `core.operation.unknown`, `core.operation.invalid_input`, `core.operation.invalid_output`, `core.operation.failed`; `core.recipe.unknown`, `core.recipe.invalid_inputs`, `core.recipe.insufficient_resources`, `core.recipe.output_count`, `core.recipe.invalid_output` |

---

## 12. Known Limitations

### 12.1 Developer Preview status

- This is **Framework Developer Preview** (distribution `1.0.0-alpha.4`; public API `0.3.0-alpha`). APIs, DTOs, enum values, JSON content shape, save/checkpoint shape, error codes and behavior may change without long-term compatibility guarantees. B6.5 aligned Core/Host/Base versions to `0.3.0-alpha`; this is a source-level baseline and does not promise binary compatibility with earlier builds.
- Public API soft-freeze documents describe compatibility intent, not a promise of source/binary stability; external implementations of interfaces such as `IGeneticsRegistry`, `IGeneticsHostGeneBank` or `IGeneticsHostPolicyRegistry` must be recompiled when members are added in future versions. Consume Host's implementation rather than implementing Host interfaces yourself.
- Existing docs may contain historical statements; this guide and the baseline source are aligned. Where older docs conflict with source, source wins.

### 12.2 Multiplayer

- Remote multiplayer writes are **closed**: `RealRemoteWritesEnabled = false`; guests are read-only; no guest authorization to execute writes; remote write entry points reject production writes. Complete multiplayer is not supported or validated on real machines yet.
- Real two-machine cooperative play, split-screen, guest sync, save/reload convergence, reconnection and third-party compatibility are unverified. Base's optional read-only codex/gene bank sync is Base-private and not Host public API.

### 12.3 Real-game verification

- Automated tests, pure-logic planners, memory stores and isolated builds do not equal real-game acceptance. Real *Stardew Valley* loading, Content Patcher readiness/timing, StardewUI Continued rendering/input, Harmony patch interaction, real save/load and crash-window recovery, performance, long-running saves and multiplayer remain unverified in the baseline records. Treat real-game behavior as preview/unverified and test your own mod in game.
- Specific known gameplay limitations: managed crops are blocked from vanilla giant-crop formation (temporary safety gate; complete giant-crop genetics is not implemented); Seed Maker special-output cloning/source identification has known gaps; only `growth_speed`/`flower_color` Host effects are executed by Host, other effects are calculation-only; Base independent detection gameplay is deferred; Base's real XP settlement is disabled/closed; Base gameplay balance/features are not final.
- B6.5 engineering scope limits: engineering is immediate preview/execute only (async tasks/queues/processing clock/parallel workbench slots/duration-capacity profession effects/archive page remain deferred by the B6.2 design decision); extraction remains single-target only; workbench output selection is container-level (auto/backpack/gene bank), not per-slot UI; `PredictedPhenotype` covers deterministic Core phenotype expression only and does not guarantee random mutations or environment-dependent outcomes; `QueryPlayerCarriers` is a read-only backpack projection and unresolved/stale/forged carriers remain unknown/unavailable and must be validated by Host preview/execute. B6.5 real-game, UI rendering/input, save/reload, multiplayer, SpaceCore profession, third-party loading and B10 balance verification remain unverified.

### 12.4 Save migration

- There is **no 0.8.x compatibility or migration layer**. Legacy `StardewGenetics/` (UniqueID `StardewGenetics.Core`) is frozen reference; Host disables itself if a legacy mod with that ID is loaded.
- Current Core save format (`CoreSaveSnapshot.Version = 1`) and transaction checkpoint format (`Version = 1`) use additive optional fields (carriers, engineering traces, extensions) that preserve old JSON shape when absent, but missing/changed definitions or unknown/corrupt data fail closed and preserve the original save text; there is no automatic general migration framework or runtime hot reload. Third-party data migration is your own responsibility.
- Base's `genetics-codex-v1` → `genetics-codex-v2` migration is Base-private and unrelated to Core/Host saves; do not depend on Base keys.

### 12.5 Unsupported containers and operations in the public API

- **Containers:** Host public write APIs only support the local host main player's backpack slots, the Host gene bank, explicit accessible ordinary chests for engineering (`chest:<location>:<x>,<y>`), breeding parent/output through player backpack and loaded field/pot crops, and Host-managed lifecycle paths. Arbitrary other-player inventories, fridges, shipping bins/mini-shipping bins, shops, machines, Junimo chests, special/automation containers, global storage, cursor slots and third-party automation are not exposed as public write containers and are rejected in engineering/gene bank/carrier transfer whitelists.
- **Operations:** No generic public Host API for arbitrary item/entity mutation, cloning device production, planting/harvesting/removal or machine output creation by third parties; no direct Core batch/transaction session via Host API; no generic carrier/recipe custom registration beyond the documented content categories; no runtime registration/reloading; no public extension-data write API; no async engineering task/queue/time API (engineering is immediate synchronous preview/execute only: Extraction/GeneEditing); no structural/ploidy engineering (only allele extraction/precise allele replacement under Core legality); no direct plant editing (`PlantNotAllowed`); no automatic cross-species allele transfer without an explicit `CrossSpeciesInheritanceRule`; no cross-species sexual reproduction without explicit `CompatibleSpecies` and compatible schema; no general host persistence/sync API for third-party data.
- **Legacy `Carriers`/`Recipes`/`CarrierService`** are not the current single-allele engineering model; do not use them as a substitute for `InheritanceCarrierDefinition`/`IGeneticsHostEngineering`.

### 12.6 Content and policy constraints

- `GeneticContentPack` is not a frozen JSON schema; unknown extra JSON properties and future fields are not a compatibility contract. Whole-pack errors fail closed; content is frozen at startup; content asset invalidation after freeze only warns. Third-party content cannot register definitions in another owner's namespace, cannot bind another owner's species/carrier through its own callback, and cannot redefine built-in lifecycle/effect IDs.
- Gameplay policies are limited to typed multipliers and unlock predicates; no script engine, no direct mutation, max 128 total registrations, bounded ranges and deterministic 10^-12 remainders (max 256 entries, non-zero remainders never auto-evicted; capacity overflow rejects). Without Base or your own registered base rules, engineering is blocked by missing base fees (`base_missing`), and breeding fee behavior is limited to legacy semantics.
- Base default content/policies are optional and not mandatory framework rules; do not assume Base presence, Base IDs, Base config fields or Base UI internals in third-party code.

---

## 13. Troubleshooting

| Symptom / log | Likely cause | Resolution |
|---|---|---|
| `GetApi<IGeneticsHostApi>("StardewGenetics.Host")` returns `null`; "Host API is unavailable" | Host mod missing/disabled, manifest dependency missing, Host failed startup, or legacy `StardewGenetics.Core` mod loaded | Ensure `StardewGenetics.Host/` is installed, manifest declares required dependency on `StardewGenetics.Host`, remove any legacy `StardewGenetics.Core` mod. Check SMAPI log for `Legacy preview detected`, `Genetics host initialization failed`, `Content error`, or Content Patcher timeout (`Genetics host initialization aborted: Content Patcher did not report ready...`). Fix/remove offending content pack or CP readiness issue; do not try to use Host while blocked. |
| Version mismatch error (`Host API version '...' does not match expected '0.3.0-alpha'`) | Wrong Host build or your mod checks a different API version | Match Host distribution and compile-time Core/Host contracts to the same `0.3.0-alpha` baseline; compare both `api.ApiVersion` and `GetStatus().ApiVersion` to `GeneticsApiVersion.Current` exactly. Do not call APIs after mismatch; update your mod or Host. |
| `Host API is missing required capabilities: ...` or `GetApi<IGeneticsHostEngineering>` returns `null` | Host build lacks optional capability bit/interface, or you didn't check capability before cast | Check `GetStatus().Capabilities` flags (`EntityInspection`, `GeneBank`, `Breeding`, `GameplayPolicies`, `Engineering`, `EngineeringCarrierProjection`, `EngineeringPhenotypePrediction`) and null-check `GetApi<T>`; degrade/disable feature. Current baseline `StartupApi` implements all six interfaces and advertises all capability bits, but future/older builds may differ. For B6.5 read-only projections, a missing bit/method or null `PredictedPhenotype` must be treated as unknown/unsupported rather than guessed. |
| `RegisterStartup` returns `false` | Host already finished initialization/freeze, duplicate owner registration, owner ID not installed/not matching manifest UniqueID, or callback null | Call `RegisterStartup` in `GameLaunched` before first Host completion (or when `status.IsInitialized == false`); pass your installed `ModManifest.UniqueID`; register once. If `status.IsInitialized` is already true, use `GetQuery()` directly. |
| Registration returns `ForeignNamespace` | Resource ID or required target (schema/species/carrier/species kernel) is not prefixed with `<ownerId>.`; owner ID is `core`/`core.*` or has invalid characters | Rename all IDs to `<YourManifestUniqueID>.<name>`, use only `A-Za-z0-9_-` segments separated by dots, and register bindings/rules only for your own species/carriers. |
| Registration returns `InvalidOrDuplicate`; content errors like `OwnerId / Stage / Index / Code / ResourceId` | Duplicate ID/key, missing referenced schema/species/effect/allele/operation, invalid template/ploidy/loci/copied addresses, bad lifecycle transition, duplicate stability gate/capability/compatibility, missing `genetics.json`/OwnerId mismatch/FormatVersion!=1/unparseable Version/dependency cycle | Read every logged content error; fix duplicate/missing/invalid definitions; ensure `OwnerId == manifest UniqueID`, `FormatVersion = 1`, `Version` valid, dependencies exist and acyclic. Do not expect partial startup: Host fails closed until content is valid. |
| Registration returns `Closed`; "startup registration window is closed" | Attempted registration after freeze/abort or outside startup | Move registration into `RegisterStartup` callback; there is no runtime registration/hot reload. |
| Host startup failed after your registered callback; SMAPI log shows exception during startup | Your `RegisterStartup` callback threw (or policy freeze failed) | Exceptions escaping callbacks abort Host startup. Catch exceptions inside callbacks, inspect `RegistrationStatus`/policy statuses, log failures and decide safe fallback; do not throw. |
| `GetQuery()` returns `null` or `GetResources`/`GetEvents` return `null` | Host not initialized/failed; no save loaded; caller is guest; owner not installed; session closed | Wait for `RegistrationCompleted`/`SaveSessionChanged(Available)`; call on main player host with loaded save; check `GetStatus().IsInitialized` and `IsSaveSessionAvailable`; use `GetResources`/`GetEvents` only for installed `ownerId`. `GetQuery()` should be valid after initialization (also on guest once runtime initialized), but save/resource/event APIs remain host/save scoped. |
| `InspectEntity` returns `Unauthorized` / `Unavailable` / `Unbound` / `InvalidBinding` / `QuantityMismatch` / `MappingMismatch` | Guest or non-main player; not initialized/world not ready/save blocked; passed non-Item/Crop object; no binding or stale/corrupted binding; item count doesn't match tracked material; no explicit mapping | Call on main player, main screen, world ready, save usable; pass actual `StardewValley.Item` or `Crop`; treat non-`Available` as read-only refusal; never patch ModData or guess mapping; fix content mapping/item count via proper Host operations. |
| Transaction returns `Unavailable`/`Unauthorized`/`InvalidRequest` | Guest/non-main player; save saving/frozen/unavailable; world/screen not ready; malformed request/slot/container; missing owner install | Check `GetStatus()`, `SaveSessionChanged`, role, request fields/owner ID/container whitelist; wait for write gate; never retry guest writes from guest. |
| `RecoveryRequired` / `host.transaction.recovery_required` / save frozen | Host transaction uncertainty, recovery/evidence mismatch, exception during write, save staging failure, or unresolved remote transaction | Stop all writes immediately. Host has frozen transactions; do not delete/edit `StardewGenetics.Recovery` or legacy `joint-recovery` files, checkpoints, modData or save files. Ask player to back up save and reload; inspect SMAPI log. Retry only after a clean reload and valid session/gates. |
| Same `RequestId` returns `Rejected` `host.request.conflict` | Reused request ID with different normalized payload (including expected fields/plan token/confirmation fields) | Use a new unique `RequestId` for changed request; keep same ID only for exact idempotent replay. |
| `host.bank.stale` / `host.breeding.stale` / `host.breeding.preview_changed` / `host.engineering.plan_changed` / `preview_stale` / `stale_revision` / `source_changed` / `target_changed` / `record_changed` | Core/bank/breeding revisions changed, source slot/item/record changed, preview quote changed, or expected cost/material/output changes | Re-read authoritative snapshot, re-preview, rebuild request with fresh `ExpectedCoreRevision`/`Expected*Revision`/expected fields/tokens and a new `RequestId`. |
| Gene bank returns `ConfirmationRequired` / `host.bank.confirmation_stale` / `manual_operation_required` / `protected_merge_forbidden` | Protected record requires explicit manual withdraw + token; mixed-lineage merge requires token; protected record cannot be merged; state changed invalidated token | Show confirmation UI with actual records/quantities; resubmit with `ManualOperation = true` and the returned `ConfirmationToken` (same intent). If token stale, restart from fresh snapshot; never cache/reuse tokens across different actions or state changes. Protected merge is not allowed. |
| Engineering blocked: `host.gameplay_policy.base_missing`, `host.engineering.policy_unavailable`, `host.engineering.locked`, `gold_insufficient`, `carrier_insufficient`, `blank_carrier_insufficient`, `no_output_space`, `container_unsupported` / `container_forbidden` / `container_unavailable`, `role_invalid` | No registered base GoldFee/ModificationSurcharge rules (common when Base is not installed), unlock rule returned false, insufficient gold/materials/carriers/space, container outside player/gene-bank/accessible ordinary chest, role mismatch, or target plant/uneditable role | Register base rules and optional unlocks in startup policy callback; provide blank/loaded carriers and real items; use allowed containers; acquire enough gold/space; ensure source/target role mapping and species capability allow operation. Re-preview after any change. |
| Breeding rejected: `seedling_required`, `unsupported_item`, `unsupported_species`, `rule_missing`, `incompatible_parents`, `parent_infertile`, `parent_not_viable`, `insufficient_individuals`, `insufficient_resources`, `insufficient_money`, `no_space`, `crop_unavailable`/`too_far`/`crop_busy`/`crop_pollinated`/`growth_too_early` | Missing `seedling`/matching `plant`/`seed` mappings or sexual reproduction rule; wrong soil/role/material; no compatible/infertile/not viable parents; insufficient stack count (cross same slot needs ≥2); fee/resources/money; container/slot full; uproot target not in current loaded location/within 1 tile/too early/busy/pollinated; policy preview mismatch | Fix content mappings/rules, use appropriate experimental-plant items/slots, satisfy parent/stack/fee conditions, re-read snapshot and re-preview; uproot only loaded current-location pot/field crop within 1 tile that is not busy/pollinated and has enough growth. |
| Policy registration fails (`Closed`/`Unauthorized`/`ForeignNamespace`/`InvalidOrDuplicate`/`LimitReached`) | Registration after freeze, owner not installed, ID not `<ownerId>.`, unsupported operation/kind/scope/Variant, out-of-range base/multiplier/name/description, duplicate ID, total registrations >128 | Register inside `RegisterStartup` callback; follow operation/kind matrix; fix IDs/ranges; keep total ≤128; inspect each status (wrapper returning `true` only means callback did not throw). |
| Host disabled due to legacy mod / old save not loading | Legacy `StardewGenetics.Core` mod loaded, or saved definitions/rules missing/changed/incompatible, or corrupt checkpoint/extension payload | Remove legacy mod; restore the matching content/mod versions or let Host preserve original save and fail closed; do not edit save/checkpoint files. Use backups and report incompatibility with details. If Host logs legacy preview detected, it intentionally disables itself. |
| Build errors referencing Stardew Valley/SMAPI or missing SpaceCore | GamePath not detected, missing ModBuildConfig reference, or building Base without local SpaceCore | Build with ModBuildConfig `4.4.0`; pass `-p:GamePath="<Stardew Valley>"` if auto-detection fails; for Base set `SpaceCorePath` to local SpaceCore folder. For third-party mods, reference Host/Core with `Private=false` and don't build Base unless needed. |

---

## 14. Feedback and Contributions

- **Repository:** <https://github.com/wrenlutherlee-dotcom/StardewGenetics>
- **Preview baseline branch:** `feature/core-extraction-opencode` (current guide baseline commit `3e47ae6cbd97d7b276268ce3bb32c9d5100a06b8`)
- **Feedback / bug reports:** open a GitHub Issue at <https://github.com/wrenlutherlee-dotcom/StardewGenetics/issues> with your environment (game and SMAPI versions, Host/Base version, .NET SDK if building, installed content packs, minimal reproduction steps and relevant SMAPI log lines). For save/recovery issues, do not upload private saves without redacting personal data; include error codes and logs.
- **Contributions:** open a Pull Request against the appropriate development branch (do not target `master` for preview work). Follow the repository's [AGENTS.md](../AGENTS.md), [TESTING.md](TESTING.md) and module docs:
  - Keep Core independent of game/SMAPI/Host/Base/third-party frameworks.
  - Keep Host independent of Base/SpaceCore and do not duplicate genetic algorithms or introduce parallel transaction/recovery frameworks.
  - Preserve public contract compatibility where possible; document API/behavior changes and add xUnit coverage; use the repository's validation and `git diff --check` checks.
  - Real-game, multiplayer and save/reload verification claims must be backed by actual evidence; automated tests are not a substitute for real-game acceptance.
- **Existing authoritative documents:** [Docs/API.md](API.md), [Docs/ARCHITECTURE.md](ARCHITECTURE.md), [Docs/EXTENSIONS.md](EXTENSIONS.md), [Docs/DATA_MODEL.md](DATA_MODEL.md), [Docs/MULTIPLAYER.md](MULTIPLAYER.md), [Docs/PERSISTENCE.md](PERSISTENCE.md), [Docs/GENETICS.md](GENETICS.md), [Docs/TESTING.md](TESTING.md), [Core API](../StardewGenetics.Core/Docs/API.md), [Core Modules](../StardewGenetics.Core/Docs/MODULES.md), [Host API](../StardewGenetics.Host/Docs/API.md), [Host Modules](../StardewGenetics.Host/Docs/MODULES.md), [Base README](../StardewGenetics.Base/README.md).
