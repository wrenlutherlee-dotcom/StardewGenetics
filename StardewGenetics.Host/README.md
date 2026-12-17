# Stardew Genetics Host

SMAPI 游戏适配与权威事务层，负责游戏实体、存档、恢复、权限及联机；不负责官方玩法设计、经济平衡、NPC 任务及玩法 UI，不依赖 Base。运行依赖仅 SMAPI（`MinimumApiVersion` 4.0.0）；不要求 Base、StardewUI Continued 或 Content Patcher，Content Patcher 仅作为可选最终资产扩展路径。

## 分发与安装

- Host 安装目录（`StardewGenetics.Host/`）：`manifest.json`、`StardewGenetics.Host.dll`、`StardewGenetics.Core.dll`、`StardewGenetics.Host.deps.json`。Core 作为独立领域程序集随 Host 分发，不单独创建 SMAPI 模组；Host 输出包含正确版本的 Core 程序集，Base 不复制 Host/Core 程序集。
- 统一开发安装包由仓库根目录脚本生成：`powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\package-dev.ps1` → `out/StardewGenetics.Dev/` 与 `out/StardewGenetics.Dev-0.1.0-alpha.zip`，包含 `StardewGenetics.Host/` 与 `StardewGenetics.Base/` 两个独立模组目录及完整官方资产/本地化文件；不包含旧 0.8.x 引擎、测试程序集、PDB、缓存或第三方程序集，不自动部署到游戏目录。
- 隔离验收时将产物放入隔离 Mods 目录：仅安装 Host 时只复制 `StardewGenetics.Host/`；Base 场景还需复制 `StardewGenetics.Base/` 并由玩家独立安装 StardewUI Continued 0.6.4-unofficial-mushymato.1（Nexus 43861）。
- 独立构建：`dotnet build StardewGenetics.Host/StardewGenetics.Host.csproj -c Release -t:Rebuild -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false`。

B3 起 Host 提供权威种质资源库：记录保存于 Core 检查点 `ExtensionDataStore`（与 `core.stored` 材料联合校验），虚拟槽参与既有联合库存/事务/恢复日志/保存证据，`IGeneticsHostGeneBank`/`HostApiCapabilities.GeneBank` 暴露受限只读与存入/取出/记录合并/共享保护操作（确认令牌绑定实际意图与前态、幂等/修订校验、提交后联合复核）；B3-R1 增加生产空槽写入准备/补偿规则、RGBA 模板保真、保护回执严格校验、受保护合并拒绝与受保护手动取出 `ManualOperation`/确认令牌、单次地址索引及交错恢复证据回归；B4 增加权威传统育种与实验植株服务（`breeding-v1` 检查点扩展、虚拟槽、育苗/取苗/移栽/自交/杂交/领取受限操作、金币证据与恢复门禁、`IGeneticsHostBreeding`/`HostApiCapabilities.Breeding` 兼容扩展，公共 API 仍为 `0.2.0-alpha`）；不建立独立存储/恢复框架，不改变 Core 规则或 `RealRemoteWritesEnabled=false`。自动化与打包验收候选结果、真实游戏验收步骤及未验证门禁见 [测试验收](../Docs/TESTING.md) 与 [需求](../Docs/REQUIREMENTS.md)。

[架构](../Docs/ARCHITECTURE.md) · [需求](../Docs/REQUIREMENTS.md) · [测试与构建](../Docs/TESTING.md) · [公共 API](../Docs/API.md)
