# Stardew Genetics Host

SMAPI 游戏适配与权威事务层，负责游戏实体、存档、恢复、权限及联机；不负责官方玩法设计、经济平衡、NPC 任务及玩法 UI，不依赖 Base。运行依赖仅 SMAPI（`MinimumApiVersion` 4.0.0）；不要求 Base、StardewUI Continued 或 Content Patcher，Content Patcher 仅作为可选最终资产扩展路径。

## 分发与安装

- Host 安装目录（`StardewGenetics.Host/`）：`manifest.json`、`StardewGenetics.Host.dll`、`StardewGenetics.Core.dll`、`StardewGenetics.Host.deps.json`。Core 作为独立领域程序集随 Host 分发，不单独创建 SMAPI 模组；Host 输出包含正确版本的 Core 程序集，Base 不复制 Host/Core 程序集。
- 统一开发安装包由仓库根目录脚本生成：`powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\package-dev.ps1` → `out/StardewGenetics.Dev/` 与 `out/StardewGenetics.Dev-0.3.0-alpha.zip`（版本取自当前 manifest），包含 `StardewGenetics.Host/` 与 `StardewGenetics.Base/` 两个独立模组目录及完整官方资产/本地化文件；不包含旧 0.8.x 引擎、测试程序集、PDB、缓存或第三方程序集，不自动部署到游戏目录。
- 隔离验收时将产物放入隔离 Mods 目录：仅安装 Host 时只复制 `StardewGenetics.Host/`；Base 场景还需复制 `StardewGenetics.Base/` 并由玩家独立安装 StardewUI Continued 0.6.4-unofficial-mushymato.1（Nexus 43861）。
- 独立构建：`dotnet build StardewGenetics.Host/StardewGenetics.Host.csproj -c Release -t:Rebuild -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false`。

B3 起 Host 提供权威种质资源库：记录保存于 Core 检查点 `ExtensionDataStore`（与 `core.stored` 材料联合校验），虚拟槽参与既有联合库存/事务/恢复日志/保存证据，`IGeneticsHostGeneBank`/`HostApiCapabilities.GeneBank` 暴露受限只读与存入/取出/记录合并/共享保护操作（确认令牌绑定实际意图与前态、幂等/修订校验、提交后联合复核）；B3-R1 增加生产空槽写入准备/补偿规则、RGBA 模板保真、保护回执严格校验、受保护合并拒绝与受保护手动取出 `ManualOperation`/确认令牌、单次地址索引及交错恢复证据回归；B4 增加权威传统育种与实验植株服务（`breeding-v1` 检查点扩展、虚拟槽、育苗/取苗/移栽/自交/杂交/领取受限操作、金币证据与恢复门禁、`IGeneticsHostBreeding`/`HostApiCapabilities.Breeding` 兼容扩展，公共 API 仍为 `0.2.0-alpha`）；不建立独立存储/恢复框架，不改变 Core 规则或 `RealRemoteWritesEnabled=false`。自动化与打包验收候选结果、真实游戏验收步骤及未验证门禁见 [测试验收](../Docs/TESTING.md) 与 [需求](../Docs/REQUIREMENTS.md)。

B6.1–B6.5 起 Host 提供权威即时基因工程与载体投影能力：`IGeneticsHostEngineering`（`PreviewEngineering`/`ExecuteEngineering`/`QueryPlayerCarriers`）与 `HostApiCapabilities.Engineering`/`EngineeringCarrierProjection`/`EngineeringPhenotypePrediction`；种质库/工程复用既有联合事务、恢复、保存门禁与权限，不开放新写入类别或远端写入。B6.5 版本统一为 `0.3.0-alpha`（Host/Core/Base 工程与 manifest、`GeneticsApiVersion.Current`）；Host 仅只读解析当前主机玩家背包真实物品/绑定与当前权威 Core 载体记录，无法确认槽位不携带猜测载荷；工程预览以 Core `PlanEdit` 权威候选记录调用既有 `PhenotypeService` 返回 `PredictedPhenotype`（Known/Unknown/Restricted，仅确定性遗传表达，不保证随机/环境结果），预览/载体查询均无副作用、不耗资源、不改变随机状态或修订；隐藏字段按四档可见性遮蔽且拒绝隐藏筛选。B6.5 修复并闭合 Base 端多候选误报与种质库载体出入库界面接线，自动化结果见 [TESTING.md](../Docs/TESTING.md) B6.5，真实游戏/UI/双机/保存窗口/第三方加载与 B10 平衡未实机验证；`RealRemoteWritesEnabled=false` 保持。

B5.3-R1 起 Host 提供通用玩法权威策略基础设施：`IGeneticsHostGameplayPolicies`/`HostApiCapabilities.GameplayPolicies`（金币费用、材料消耗、产出数量三类类型化策略与可信基础规则、命名空间唯一 ID、初始化注册/运行冻结、只读权威上下文、确定性倍率组合与统一取整、10^-12 固定精度确定性余数、异常/非法/冲突/溢出拒绝与日志、无副作用预览与权限/客机拒绝）；Host 不依赖 Base/SpaceCore、不认识职业 ID，第三方无需 Base 可用；育苗/人工自交杂交/种子制造机受控无性繁殖接入权威费用/消耗/产出，余数存于 Core 检查点扩展 `gameplay-policy-remainders-v1`（≤256、键隔离、零清理/非零不逐出/容量满拒绝）并复用既有联合事务/恢复日志/补偿/保存门禁；最小 Core 兼容扩展 `PhysicalInventoryGuard.ForPlan` 允许受管理未绑定实体物品计划增量与 `ClonalProductionPreparation` 兼容重载附加宿主候选状态；`HostBreedingRequest` 保留旧构造并新增可选期望字段（费用/消耗/产出变化时拒绝重新确认），旧 `FeePerItem` 在已注册基础规则时必须匹配权威基础值且不得绕过。新增 `B5R1GameplayPolicyTests` 11 项；自动化验证 Production 996/996、Base 181/181、构建/打包/`git diff --check` 通过，真实游戏/双机/保存崩溃窗口/SpaceCore/StardewUI 未实机验证，保留 B10/专项门禁（详见 [BASE_DESIGN.md](../Docs/BASE_DESIGN.md) 2.6/26、[API.md](Docs/API.md)、[MODULES.md](Docs/MODULES.md)、[TESTING.md](../Docs/TESTING.md)）。

[架构](../Docs/ARCHITECTURE.md) · [需求](../Docs/REQUIREMENTS.md) · [测试与构建](../Docs/TESTING.md) · [公共 API](../Docs/API.md)
