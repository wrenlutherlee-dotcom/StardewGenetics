# Stardew Genetics — Crop Breeding and Genetic Engineering

**Development line: `1.0.0-alpha.5` · Public API: `0.3.0-alpha`**

A single-player Stardew Valley genetics and crop breeding framework with an official gameplay expansion. Breed and select material across 46 vanilla crop species, propagate selected lines, manage germplasm and varieties, and explore genetic engineering and research progression. Alpha is a testable candidate, not a guarantee of stability or compatibility.

- **Core** — independent genetics engine.
- **Host** — game adapter, authoritative transactions, materials, save and recovery.
- **Base** — official genetics content, gameplay, research and UI. Eligible unconfigured modded crops use the configurable standard default genetics template; dedicated content packs take priority.

Multiplayer and split-screen are not supported in this Alpha. Ordinary wild forage, seasonal wild seeds and mixed seeds remain unmanaged; existing genetically bound wild materials are retained. The frozen 0.8.x implementation is historical only.

Alpha.5-C integrates Cold Tolerance, Heat Resistance and Drought Tolerance into real crop season, planting and consecutive dry-day behavior. Official thresholds and UI descriptions are shared, while greenhouses, Ginger Island, indoor pots, unmanaged crops and non-season planting restrictions keep their vanilla rules.

## Install and build

Requires Stardew Valley 1.6, SMAPI 4.0+, StardewUI Continued (0.6.4-unofficial-mushymato.1+) and SpaceCore (1.28.4+). GMCM and Content Patcher are optional. Install the two packaged Host/Base folders under the game's Mods directory; Core is included with Host. Do not mix with 0.8.x. Back up saves first.

On Windows, double-click `package.bat` to resolve the game/SpaceCore directories and build the development package. Explicit parameters remain available:

```powershell
.\scripts\package-dev.ps1 -GamePath "<GamePath>" -SpaceCorePath "<SpaceCorePath>"
```

Resolution order: explicit parameters, valid `GamePath` / `SpaceCorePath` environment variables, valid local cache, then automatic detection (Steam library metadata, common install directories and the selected game's Mods folder). The game must contain Stardew Valley and SMAPI assemblies, and the SpaceCore directory must contain `SpaceCore.dll`. If automatic detection is unavailable or ambiguous, the batch launcher prompts for paths. Interactive runs remember validated paths in the ignored `.packaging.local.json` file; remove it or pass new explicit paths to change them. Direct non-interactive script runs never prompt; use `-Interactive` to enable prompts and caching, and `-ValidatePathsOnly` to resolve paths without building. Output is under `out/`; third-party DLLs and the local cache are not included.

## Documentation

- [Player guide](Docs/Other/Player/WIKI.md) · [Settings](Docs/Other/Player/SETTINGS.md) · [Crops](Docs/Other/Player/CROPS.md) · [Changelog](Docs/Other/CHANGELOG.md)
- [Developer guide (EN)](Docs/DEVELOPER_GUIDE.md) · [开发者指南](Docs/DEVELOPER_GUIDE.zh-CN.md) · [Public API](Docs/API.md)
- [Development rules](AGENTS.md) · [Architecture](Docs/ARCHITECTURE.md) · [Requirements](Docs/REQUIREMENTS.md) · [Roadmap](Docs/ROADMAP.md) · [Testing](Docs/TESTING.md)

## 简体中文

星露谷遗传育种模组，采用 Core（独立遗传引擎）、Host（游戏适配及权威事务）、Base（官方内容与玩法）三层架构。当前 `1.0.0-alpha.5` 为功能范围收敛的候选版本，正式支持目标为单人游戏；科研经验结算和每日实践汇总开启，多人与分屏暂停，远端写入保持关闭。46 种常规作物纳入正式遗传范围，普通野外采集、四季野种和混合种子保持原版行为；已有野生遗传绑定保持兼容。Alpha.5-C 已将耐寒、耐暑、耐旱接入真实季节、播种与连续缺水保护，并统一显示入口与阈值来源；温室、姜岛、室内花盆、未受管理作物及其他非季节种植限制维持原版。后续以修复、性能、平衡及兼容性维护为主，不默认新增玩法。实机、构建及自动化证据分别见 [测试与验收](Docs/TESTING.md)。
