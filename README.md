# Stardew Genetics — Crop Breeding and Genetic Engineering

**Development line: `1.0.0-alpha.2` · Public API: `0.3.0-alpha`**

A single-player Stardew Valley genetics and crop breeding framework with an official gameplay expansion. Breed and select material across 46 vanilla crop species, propagate selected lines, manage germplasm and varieties, and explore genetic engineering and research progression. Alpha is a testable candidate, not a guarantee of stability or compatibility.

- **Core** — independent genetics engine.
- **Host** — game adapter, authoritative transactions, materials, save and recovery.
- **Base** — official genetics content, gameplay, research and UI.

Multiplayer and split-screen are not supported in this Alpha. Ordinary wild forage, seasonal wild seeds and mixed seeds remain unmanaged; existing genetically bound wild materials are retained. The frozen 0.8.x implementation is historical only.

## Install and build

Requires Stardew Valley 1.6, SMAPI 4.0+, StardewUI Continued (0.6.4-unofficial-mushymato.1+) and SpaceCore (1.28.4+). GMCM and Content Patcher are optional. Install the two packaged Host/Base folders under the game's Mods directory; Core is included with Host. Do not mix with 0.8.x. Back up saves first.

From the repository root, configure the game and SpaceCore installation directories, then build the development package on Windows:

```powershell
.\scripts\package-dev.ps1 -GamePath "<GamePath>" -SpaceCorePath "<SpaceCorePath>"
```

Alternatively run `package.bat "<GamePath>" "<SpaceCorePath>"`, or set the `GamePath` / `SpaceCorePath` environment variables. SpaceCorePath defaults to Mods/SpaceCore under GamePath. Output is under `out/`; third-party DLLs are not included.

## Documentation

- [Player guide](Docs/Other/Player/WIKI.md) · [Settings](Docs/Other/Player/SETTINGS.md) · [Crops](Docs/Other/Player/CROPS.md) · [Changelog](Docs/Other/CHANGELOG.md)
- [Developer guide (EN)](Docs/DEVELOPER_GUIDE.md) · [开发者指南](Docs/DEVELOPER_GUIDE.zh-CN.md) · [Public API](Docs/API.md)
- [Development rules](AGENTS.md) · [Architecture](Docs/ARCHITECTURE.md) · [Requirements](Docs/REQUIREMENTS.md) · [Roadmap](Docs/ROADMAP.md) · [Testing](Docs/TESTING.md)

## 简体中文

星露谷遗传育种模组，采用 Core（独立遗传引擎）、Host（游戏适配及权威事务）、Base（官方内容与玩法）三层架构。当前 `1.0.0-alpha.2` 为功能范围收敛的候选版本，正式支持目标为单人游戏；科研经验结算和每日实践汇总开启，多人与分屏暂停，远端写入保持关闭。46 种常规作物纳入正式遗传范围，普通野外采集、四季野种和混合种子保持原版行为；已有野生遗传绑定保持兼容。后续以修复、性能、平衡及兼容性维护为主，不默认新增玩法。实机、构建及自动化证据分别见 [测试与验收](Docs/TESTING.md)。
