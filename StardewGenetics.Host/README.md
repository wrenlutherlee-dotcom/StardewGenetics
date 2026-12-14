# Development host / 开发宿主

## English

This project is the independent SMAPI 4 / .NET 6 development host for the new, legacy-free genetics engine. It references the production Core with `IncludeLegacyReference=false`, uses a distinct mod ID, and disables automatic deployment and ZIP packaging. It refuses to initialize alongside the 0.8.x preview mod.

**Implemented in source:** content discovery and validation, frozen Core definitions, SMAPI diagnostics, public startup API, host-only save checkpoint sessions, read-only material/inventory/plant binding adapters, a combined read-only player-and-loaded-crop inventory snapshot, and limited growth and flower-color hooks for already-bound crops.

**Not yet integrated or accepted:** reliable item identity writes, authoritative planting and harvesting transactions, inventory/container mutations, seed maker and pollination workflows, practical multiplayer synchronization, and complete Base gameplay. Read-only adapters must not be mistaken for real-game transaction integration.

**CI verification:** `full-build.yml` builds this Host using a self-hosted Windows runner. A passing build does not prove the mod runs correctly inside the game or that Harmony hook coverage is complete. `core-tests.yml` independently tests the production Core without legacy dependencies.

Build with Stardew Valley and SMAPI installed:

```sh
dotnet build StardewGenetics.Host/StardewGenetics.Host.csproj -c Release -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false
```

This development host must not be distributed as a playable release. Preserve existing game/save data when recovery or binding validation fails.

## 中文

本项目是新版独立遗传引擎对应的 SMAPI 4 / .NET 6 开发宿主，引用 `IncludeLegacyReference=false` 的生产 Core。使用独立模组 ID，禁用自动部署及打包；检测到 0.8.x 预览模组时拒绝启动。

**源码已实现：** 内容发现及验证、冻结 Core 规则、SMAPI 日志、启动 API、主机存档检查点会话、只读材料/背包/植株绑定适配，以及已绑定作物的有限生长和花色 Hook。

**尚未接入或验收：** 可靠的物品身份写入、主机权威种植和收获事务、实际库存及容器修改、种子制造机和自然授粉流程、多人联机状态同步、完整 Base 玩法。只读适配不能当作真实游戏事务已经完成。

**CI：** `full-build.yml` 使用 Windows 自托管 runner 构建 Host。构建成功不代表游戏内运行、Harmony Hook 覆盖或实机验收通过。`core-tests.yml` 另行验证不含旧版依赖的生产 Core。

需要安装游戏与 SMAPI 后使用以上命令构建。开发宿主不可作为可玩正式版本发布；绑定验证或恢复失败时必须保护现有游戏与存档数据。
