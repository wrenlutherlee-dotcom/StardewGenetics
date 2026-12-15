# Development host / 开发宿主

## English

This project is the independent SMAPI 4 / .NET 6 development host for the new, legacy-free genetics engine. It references the production Core with `IncludeLegacyReference=false`, uses a distinct mod ID, and disables automatic deployment and ZIP packaging. It refuses to initialize alongside the 0.8.x preview mod.

**Implemented in source:** content discovery and validation, frozen Core definitions, SMAPI diagnostics, public startup API, host-only save checkpoint sessions, authoritative ordinary planting transactions, combined player-and-loaded-crop inventory scanning, maturity-cycle tracking, and the first recoverable harvest transaction components (Crop mutation, exact-slot genetic output insertion, journal state transitions, and post-commit marker cleanup).

**Not yet integrated or accepted:** the production harvest preparation/call path and `Crop.harvest` Prefix, cross-load reconciliation of interrupted harvest markers, vanilla-equivalent harvest yield/quality calculation, multi-quality output batches, inventory/container workflows beyond the supported player/field scope, seed maker and pollination workflows, practical multiplayer synchronization, and complete Base gameplay. The presence of harvest transaction components does not mean in-game harvesting is enabled.

**CI verification:** `full-build.yml` builds this Host using a self-hosted Windows runner. A passing build does not prove the mod runs correctly inside the game or that Harmony hook coverage is complete. `core-tests.yml` independently tests the production Core without legacy dependencies.

Build with Stardew Valley and SMAPI installed:

```sh
dotnet build StardewGenetics.Host/StardewGenetics.Host.csproj -c Release -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false
```

This development host must not be distributed as a playable release. Preserve existing game/save data when recovery or binding validation fails.

## 中文

本项目是新版独立遗传引擎对应的 SMAPI 4 / .NET 6 开发宿主，引用 `IncludeLegacyReference=false` 的生产 Core。使用独立模组 ID，禁用自动部署及打包；检测到 0.8.x 预览模组时拒绝启动。

**源码已实现：** 内容发现及验证、冻结 Core 规则、SMAPI 日志、启动 API、主机存档检查点会话、普通作物主机权威种植事务、玩家/已加载田间作物联合库存扫描、成熟周期记录，以及首批可恢复收获事务组件（Crop 变更、精确空槽遗传产物写入、日志阶段记录和提交后标记清理）。

**尚未接入或验收：** 生产收获准备调用链及 `Crop.harvest` 前置钩子、收获标记跨读档恢复对账、原版等价的产量/品质计算、多品质产物批次、支持范围外的库存/容器流程、种子制造机和自然授粉、实际多人联机同步及完整 Base 玩法。收获事务组件存在不代表游戏内收获已经开放。

**CI：** `full-build.yml` 使用 Windows 自托管 runner 构建 Host。构建成功不代表游戏内运行、Harmony Hook 覆盖或实机验收通过。`core-tests.yml` 另行验证不含旧版依赖的生产 Core。

需要安装游戏与 SMAPI 后使用以上命令构建。开发宿主不可作为可玩正式版本发布；绑定验证或恢复失败时必须保护现有游戏与存档数据。
