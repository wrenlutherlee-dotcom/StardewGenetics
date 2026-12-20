# Core 模块说明

> **Alpha.2 当前基线（2026-12-20）**：发行候选版本 `1.0.0-alpha.2`，公共 API `0.3.0-alpha`。本轮以 `f9995a0b100992b614d837d3c6094a4accbbf554` 为审查起点；以分支实际源码为准。以下已有阶段报告中的提交状态、测试数字、门禁和值均为各阶段历史证据，不作为当前验收或现行配置。当前维护以缺陷修复、性能、平衡和兼容性为主；真实游戏及本轮构建验收不能由历史测试替代。

Core 是独立遗传学引擎，不依赖游戏、SMAPI、Harmony、Host 或 Base。

| 模块 | 职责 |
|---|---|
| Contracts / Definitions | 身份、遗传结构、染色体、位点、等位基因、物种及规则定义与校验；拒绝重复位点坐标、空白模板标识及配子倍性/内容不一致，零倍体空配子规范化。 |
| Reproduction | 配子形成、染色体分离与重组、融合、子代形成、发育评估、克隆及授粉遗传结果；支持纯化空万能配子互补、确定性供体排序/重复拒绝与克隆深复制；支持启动期注册物种特定 `IGeneticKernel` 策略并复用默认核。 |
| Expression | 基因表达、剂量、条件表达、互作、突变及表型聚合；可选 `MutationStabilityRule` 自然突变门槛、物种限定突变/互作、纯稳定性概率计算及冻结前表达引用校验。 |
| Engineering | 对已登记遗传材料执行受约束的复制、编辑、分离及其他工程操作；稀疏删除全部位点输出合法零倍体空配子，配方校验操作与输入契约。旧 `CarrierService`/`GeneticCarrier` 仍为整份 `GeneticRecord` 载体，保留旧语义不用于 B6.1 单等位基因承载物。 |
| Inheritance（B6.1 新增） | 独立单等位基因遗传承载物定义/载荷/快照/版本化编解码/载荷指纹/全字段等价/绑定 v1；物种提取/编辑能力契约与显式跨物种兼容规则；纯提取/精准编辑规划与候选状态应用（指定副本/多倍体/原子多位点/真实等位基因/每替换按实际数量消耗匹配载体/无变化与结构倍性表型拒绝/独立新身份/Engineering 家系/EngineeringTrace）；`InheritanceDefinitionRegistry` 启动注册/冻结与 `EngineeringTraceStore` 溯源；不接触库存/金币/职业/游戏时钟/工作台/UI。 |
| Materials / Lineage / History | 材料身份、批次数量、生命周期、亲本、世代、家系及历史来源；核心级生命周期状态/转换注册并应用到各存档，恢复校验已知非有性后代与亲本家系一致，查询/导出复用内部不可变快照。 |
| Persistence | 存档快照、版本/规则指纹、计算日志、提交回执及恢复候选验证；稳定键序遗传快照，可选稳定性门槛、扩展生命周期定义或物种策略配置参与有效规则指纹（未配置时保持既有格式）。 |
| Operations / Transactions | 计算请求幂等、候选状态准备、权威提交、材料授权及事务边界。 |
| Integration | 游戏无关的库存计划、联合事务契约、恢复证据及同步协议；克隆/成熟事务使用确定性随机与幂等回执，非法时钟/失败不产生部分提交。 |
| API | 受限查询（含目录/能力、结构/表达、兼容性、显式随机模拟、纯概率预测、稳定性）、注册、操作、资源与事件入口；运行期注册关闭。 |

## 调用与维护约束

1. 定义和规则先注册、校验并冻结，再创建存档级运行时。
2. 存档运行时隔离家系、材料生命周期、授粉状态及计算日志；恢复构造独立候选并完整校验。
3. 遗传算法只产生可验证的计算结果和候选状态，不直接操作游戏实体或库存。
4. 材料授权与操作授权在提交路径再次核验；请求 ID、输入指纹和修订号约束幂等与并发冲突。
5. 已提交事件与事务回执关联；事件投递不能代替提交。
6. 同一遗传规则只能有一个权威实现；Host、Base 和扩展不得复制遗传算法。
7. 材料 ID、家系 ID、个体身份、批次身份和基因型等价表达不同语义。`ClonalProductionPreparation` 仅通过已注册 Clonal 规则消耗来源材料并登记独立克隆批次，不直接提交库存或实体。
8. 有性生殖、无性克隆、工程操作及自然授粉使用明确业务入口，共用底层定义与校验。
9. Core 负责遗传状态与提交证据；游戏实体恢复和物理库存证明由 Host 负责。
10. 新增模块前先检查现有职责能否承载；拆分类文件不意味着新增架构层。

权威规则、数据、持久化、扩展及多人协议分别见仓库级 [GENETICS](../../Docs/GENETICS.md)、[DATA_MODEL](../../Docs/DATA_MODEL.md)、[PERSISTENCE](../../Docs/PERSISTENCE.md)、[EXTENSIONS](../../Docs/EXTENSIONS.md)、[MULTIPLAYER](../../Docs/MULTIPLAYER.md)。需求状态只维护在 [REQUIREMENTS](../../Docs/REQUIREMENTS.md)。

## A7 最终审计确认

A7 复核遗传学基础（基因组/倍性/分离/融合/有性/无性/突变/表达/家系/生命周期/确定性/指纹）与物种策略/生命周期扩展，确认规则入口唯一、默认核复用与存档恢复边界一致，不新增遗传规则或未来物种玩法。Core Release Rebuild 0 警告/0 错误；Production Tests 896/896（含 A7 新增 3 项注册/预测/资源授权回归）。公共 API 保持 `0.2.0-alpha` 软冻结候选，Core 进入开发冻结、Host 进入基础架构冻结；正式冻结仍待用户综合实机验收确认。Base 架构及框架选型已确认；B0.1–B0.3 已建立 Base 独立工程、最小运行基础、官方最小遗传内容资产框架及 StardewUI Continued 最小只读 UI 浏览器（自动化验收候选，真实游戏、Content Patcher 与 StardewUI Continued 加载待验证；见仓库级 ARCHITECTURE.md、ROADMAP.md），Core 生产源码及公共 API 在本轮任务中保持未修改，Core 不依赖任何新增玩法框架。

## 当前公共查询能力边界

A6 扩展 `IGeneticsQuery`：保留校验、发育评估、表型计算和遗传等价，新增结构评估、位点表达、能力与定义目录、亲本兼容性、显式随机模拟、纯繁殖概率预测及独立稳定性门槛查询。A7 集中复核确认上述查询/预测/模拟无生产副作用且返回只读快照；修复未知规则预测限制码为 `core.prediction.unknown_rule`、无效/空注册引用统一返回 `InvalidOrDuplicate`、遗传变化历史引用授权检查。材料历史、遗传变化、生命周期定义及家系/祖先查询位于 `IGeneticsResources`，事件订阅位于 `IGeneticsEvents`。`PredictReproduction` 仅在低成本可精确枚举条件下返回精确概率分布，对重组/非整倍体/丢失/随机发育失败/触发式突变/自定义策略返回 `Unsupported`，对超组合上限返回 `LimitExceeded`；不会无限枚举，也不将一次随机模拟表述为完整概率分布。预测与稳定性查询不消耗生产随机、不写计算日志、不创建正式材料、不改变父本或存档。不得引用生产排除的旧 `GeneticsService.Prediction` 作为新 Core 能力。物种无关的材料角色已包含 item/seed/plant/harvest/gamete/spore/vegetative，物种可数据驱动配置结构、倍性/发育、突变/表达规则及生命周期定义；需要自定义代码的物种策略通过启动注册的 `SpeciesKernelRegistration` 提供 `IGeneticKernel` 并复用 `GeneticKernelContext.Default`，不建立平行遗传引擎。`ContractGeneticKernel.Extract` 委托 `ChromosomeSegregation.Split`，已支持 `RecombinationPer100`（生产自然生殖默认零率，冻结参数生效，A3.7 回归覆盖），算法存在与完整扩展/实机验收仍需区分。内容指纹与有效规则指纹共用内部规范化 JSON 递归写入，仅在实际配置稳定性门槛、扩展生命周期定义或物种策略时纳入新字段以保持既有指纹兼容；联机联合事务按权威事件/母株/周期/规范事务身份与事件负载指纹/受精回执/候选材料区分花朵主产物与子代种子，所有花朵输出仍由表型规划器验证颜色；候选子代与权威回执材料按身份、类别、倍性、染色体副本数、等位基因及 CopyIndices 精确一致（内部共享结构与精确比较，LifecycleService 原行为不变），母株与子代仅比较物种/结构兼容，不要求兼容规则指纹完全相同。

## 扩展边界

遗传材料生命周期、发育、生殖资格、授粉概率及遗传结果归 Core；空间环境、实际成熟时机与实体操作归 Host；官方默认遗传资源、玩法平衡、经济、UI 及技能职业归属 Base（见[架构](../../Docs/ARCHITECTURE.md)）。不得强制所有物种遵循作物生命周期。当前 Core 内置项仅为通用领域运行必需定义（材料角色、生命周期状态/转换、基础工程/编辑/分离操作注册及本地化资源），不是官方默认作物内容；旧 0.8.x 内容及旧测试 `genetics.json` 仅为冻结参考或测试夹具，均不构成官方默认资源。扩展核查见 [REQUIREMENTS](../../Docs/REQUIREMENTS.md) C31/C32。

## B6.0 基因工程调查同步（2026-12-18，仅文档；未改 Core 源码）

- 生产 Core 的工程模块仍为现有 `Engineering/*` 通用原语：`BasicOperations`、`ChromosomeEditing`、`SparseLocusEditing`、`LocusEditing`、`SegregationOperations`、`OperationRegistry`、`OperationRecipes`、`CarrierService`、`JournaledOperations`；`CarrierService` 只承载整份 `GeneticRecord`/空载体，无单等位基因、来源字段（资源 ID/位点/来源物种/来源材料/日期）或受管承载物身份/等价堆叠。旧 `StardewGenetics/Core` 与旧 `GeneEditingService*` 仍在生产构建排除范围，仅历史参考。
- D12.1–D12.7 已归档（[BASE_DESIGN.md](../../Docs/BASE_DESIGN.md) 2.7/28、[REQUIREMENTS.md](../../Docs/REQUIREMENTS.md) B6.0）：Core 规划负责单等位基因承载物/空白载体模型、破坏性定向提取与合法编辑（替换/原子多位点/指定副本/Core 合法性下跨物种；结构/倍性编辑延期）、独立新身份/血缘 `Engineering`/溯源与序列化兼容。这些尚未实现，具体字段/新契约/指纹与旧载体兼容待 B6.1 设计并批准；不得以 `CarrierService` 整记录语义或旧版万能配子替代。B6.0 未 build/test，未修改任何 Core 源码或游戏文件。

## B6.1 Core 实施同步（2026-12-18，Core 自动化验收候选；E1–E7 已补充归档）

- **新增模块与文件**：`Inheritance/` 下 `InheritanceCarrier.cs`（载荷/快照/结构校验/等价规则）、`InheritanceCarrierCodec.cs`（编解码/载荷指纹）、`InheritanceDefinitionRegistry.cs`（载体定义/物种能力/跨物种兼容注册与引用校验）、`InheritanceEngineeringService.cs`（纯 `PlanExtraction`/`PlanEdit`、`ApplyExtraction`/`ApplyEdit`、错误码/请求/计划/指纹）、`EngineeringTraceStore.cs`（`EngineeringTrace` 溯源/变化记录与可选快照）、`InheritanceCarrierBindingCodec.cs`（v1 绑定/解析）；`History/LifecycleService.Carriers.cs` 与 `LifecycleService.Persistence.cs` 增量支持 `TrackedCarrier`（共享状态机/事件/历史/批次来源/恢复，ID 与材料互斥）；`Lineage/LineageService.cs` 抽取 `TryPlanDescend` 纯预览并保持 `Descend` 行为；`Persistence/CoreSaveState.cs`/`ProtectedSaveLoader.cs` 可选 `Carriers`/`Engineering` 字段、`EngineeringTraces` 与可选 `InheritanceDefinitionRegistry` 恢复校验；`Runtime/GeneticsCore.cs`/`EffectiveRuleRevision.cs`/`Api/*`/`Content/GeneticContentPack.cs` 增量注册面、能力位、目录、内容包新阶段与条件规则指纹。旧 `Engineering/*` 原语、`CarrierService` 完整记录语义、生产排除旧引擎（`AssemblyBoundaryTests`）保持不变；未引入游戏/SMAPI/Host/Base/第三方依赖，未引入金币/职业/时钟/工作台/UI。
- **边界与后续**：E1 空白普通耗材/已装载独立模型；E7 Core 注册/能力/目录/可选快照/条件指纹最小增量扩展与旧调用兼容；E2–E6 的费用/解锁/配方/并行槽/世界时间/普通箱/四页 UI、Host 工程任务/事务/持久化/策略扩展与 B6.5 `0.3.0-alpha` 版本统一不在 Core B6.1 实现；Host API/能力位/策略枚举未改。验证：新增 20 项 Production 测试，Production 1025/1025、Base 181/181、Core/Host Release Rebuild 0/0、Base/Solution 既有 2 个 SpaceCore MSB3277 警告、`git diff --check` 通过；真实游戏/UI/双机/旧二进制兼容/第三方真实加载未验证，详见 [TESTING.md](../../Docs/TESTING.md) B6.1 与 [API.md](../../Docs/API.md) B6.1。

## B6.1-R1 Core 自审修复记录（2026-12-18，自动化验收候选；Host 未改）

- **事务与契约修复**：`InheritanceEngineeringService.ApplyExtraction/ApplyEdit` 增加调用方计划完整字段/指纹一致性校验与权威重规划结果使用；写入前增加 `LifecycleService` 事件容量/来源或材料消耗/载体登记/材料登记预检与 `EngineeringTraceStore.CanRecord` 预检，失败零部分状态；`LifecycleService` 预检复用既有 `TryPrepareCarrier`/`Available`/`AvailableCarrier` 逻辑，新增 internal 预检方法不改变公开业务语义；`LifecycleService` 旧单参数构造保留并新增双参数构造；`CoreSaveState.Create/TryRestore`、`ProtectedSaveLoader.Load` 旧签名保留并新增含 `InheritanceDefinitionRegistry?` 的重载以降低已有二进制调用风险；`LineageService` 内部重构保持有效路径行为与测试，`IGeneticsRegistry` 新增方法等剩余兼容风险留 B6.5 统一评估。
- **B6.2 衔接建议（未实现）**：Core 当前仅提供同步候选应用；异步任务提交消耗输入后到期完成需要新增冻结方案完成/结果登记 API（不重新要求输入 active，校验计划/规则修订/定义/唯一结果/trace/家系/幂等，缺依赖阻塞），并需 Host 持久任务/时间/托管槽/容器/策略与恢复日志协同；本轮未增加该 API、未改 Host/Base，详细建议见 [Docs/BASE_DESIGN.md](../../Docs/BASE_DESIGN.md) 28.9 与 [Docs/API.md](../../Docs/API.md) B6.1-R1。验证：新增 5 项 R1 Production 测试（`B6InheritanceR1Tests`），Production 1030/1030、Base 181/181、Core/Host Release Rebuild 0/0、Base/Solution 既有 2 个 SpaceCore MSB3277 警告、`git diff --check` 通过；真实游戏/UI/双机/旧二进制兼容未验证（[TESTING.md](../../Docs/TESTING.md) B6.1-R1）。

## B6.2 Core 模块增补（2026-12-19）

- `Integration/InventoryScan.cs`：载体槽观察解析/互斥绑定校验/定义校验，可选参数兼容旧扫描；`Integration/GeneticInventory.cs`：库存生命周期校验接受载体批次。
- `History/LifecycleService.Carriers.cs`：`ExportCarriers()` 只读导出受管载体快照。
- 不新增 Core 任务/时钟/容器/费用/金币/持久化模块；Host 工程模块通过既有 `InheritanceEngineering` 与 `CoreTransactions` 使用 Core 能力，详见 Host Docs/MODULES.md B6.2。

## B6.3 Core 载体批次与部分合并增补（2026-12-19）

- `History/LifecycleService.Carriers.cs`：新增 `MergeCarriers(..., int quantity, ...)` 部分合并重载（来源剩余/状态保留、接收方消耗、新批次总数与 `BatchOrigins` 实际贡献；非法数量/非等价/状态/事件容量拒绝），旧 7 参数完整合并重载保留；不新增载体/存档字段。
- `Integration/BatchJointPreparation.cs`：候选识别受管载体后调用 `SplitCarrier`/部分 `MergeCarriers`，载体合并要求 `SameGenotype` 且无 mixedFamily；普通材料路径/旧事件/指纹格式保持。
- `Integration/InventoryTransactionValidation.cs`/`PhysicalInventoryGuard.cs`：库存投影/lifecycle 匹配接受载体状态；物理守卫接受互斥的载体绑定（`InheritanceCarrierBinding`/`CarrierResourceId`）参与计划前态匹配，但消耗仍拒绝绑定/载体槽。
- 不新增 Core 任务/时钟/容器/费用/金币/持久化模块；`GeneticsApiVersion.Current=0.2.0-alpha` 与旧签名/旧行为保持。验证：Production 1077/1077、Base 193/193、Core Release Rebuild 0/0；真实游戏/实机未验证，详见仓库 `Docs/TESTING.md` B6.3。

## B7.0 Core 模块调查同步（2026-12-19，仅文档；无源码变更）

- B7.0 未新增/修改 Core 模块、公共类型、规则、存档字段或测试；B7.1–B7.5 待批准/未开始。`Expression/PhenotypeService`、`TraitExpression`、`DosageTraits`、`GeneInteractions` 继续是客观表型的唯一实现；现有 `Effects` 全部 Priority 聚合、范围/条件/互作/夹取语义不变，且多数官方物种初始不含 Sweetness/Acidity/Aroma/Spiciness 位点（缺失效果不输出），供 B7.1 评价引擎按可选/必要缺失处理；当前没有苦味/鲜味/口感/涩度/果胶/硬度/含水量/含油量/干物质/风味效果，不在 B7 新增。用途评价/曲线/规则/缓存/品鉴/加工转换/经济/加工品载荷全部归 Base（加工品不进入 Core 生命周期/家系/材料身份）；评价/加工/第三方扩展设计与证据见仓库 `Docs/BASE_DESIGN.md` 2.8/29 与 `Docs/DATA_MODEL.md` B7.0。
- **B7.3-S 后续状态（2026-12-19，仅文档；无 Core 源码/API 变更）**：B7.1/B7.2 已自动化验收候选完成；B7.3-A/R1 加工纯逻辑完成并保留但暂不接入真实游戏；**B7.3-B/C 暂缓且未实现**，加工品仍不进入 Core 模块/生命周期/家系/材料身份；T01–T03 已批准架构方案仅作历史设计记录并冻结实施授权，T04 尚未确认；B7.4 继续开发但排除加工产品专属界面及交互，B7.5 随后完成；版本 `0.3.0-alpha` 与三项门禁 false 保持；详见仓库 `Docs/REQUIREMENTS.md` B7.3-S、`Docs/ROADMAP.md` 与 `Docs/BASE_DESIGN.md` 32.9。
- **B7.5 最终状态（2026-12-19，无 Core 源码/API 变更）**：B7（缩减后有效开发范围）开发收敛完成、自动化验收候选，真实游戏及 UI 验收待完成；Core 仍唯一提供客观表型与遗传规则，未新增/修改 Core 模块、公共类型、规则、存档字段或测试；B7.3-A 加工纯逻辑保留但不接入游戏、加工品不进入 Core 生命周期/家系/材料身份；B7.3-B/C 暂缓未实现、B5.4 未完成、X02/X03 与 B8–B10 未进入。详见仓库 `Docs/REQUIREMENTS.md` B7.5 与 `Docs/TESTING.md` B7.5。

## X02 多命名始祖群 Core 模块增补（2026-12-19，自动化验收候选）

- `Definitions/GeneticDefinitions.cs`：`SpeciesDefinition.FounderPopulations`（可选/`WhenWritingNull`）、`FounderPopulationDefinition`、`AlleleWeightEntry`（嵌套于既有物种定义，不新增注册类别/持久化模型）。
- `Definitions/DefinitionRegistry.cs`：物种内群体名称唯一/标识规范/数量上限 256、加权池与等位基因分布二选一校验、模板位点/等位基因/倍性/重复/正整数权重/long 边界校验、深拷贝快照；非法整体拒绝且不落库。
- `Definitions/InitialMaterialFactory.cs` 与 `Integration/FlowerFounderSelection.cs`：既有默认签名/行为保持，新增显式命名群体重载（加权池相对权重/单一候选固定；等位基因分布逐副本 `NextInt64` 抽取/模板未覆盖位点回退 `InitialGenes`/谓词精确枚举上限 100000/显式未知群体 `ArgumentException` 不回退）；输出普通 `GeneticRecord`；`DefinitionFingerprint` 不含群体配置、既有内容/有效规则指纹在未配置时保持固定基线。
- 不修改繁殖、家系、克隆、生命周期、存档/检查点/事务/网络模块；Core 不依赖 Base/SpaceCore；真实游戏/CP 未实机。详见仓库 `Docs/REQUIREMENTS.md` X02、`Docs/TESTING.md` X02；测试 Production 1099/1099、Base 383/383。X02-R1 定向自审未发现生产缺陷，未改 Core 生产源码/配置，仅增补上述回归测试与文档。

## X03 来源映射层 Core 模块说明（2026-12-19；Core 生产源码零改动）

- **未新增/修改 Core 生产模块**：来源上下文（`HostOperationRequest.FounderSourceType`/`FounderSourceId`）、映射配置/校验/解析（Base `FounderSourceContent`）、解析器注册与事务指纹处理（Host `IGeneticsHostFounderSources`/`HostFounderCandidateSelection`/`SmapiFounderBootstrap`/`StartupApi`）均在 Host/Base；Core 仅继续提供 X02 `FounderPopulations` 生成、`MaterialValidation.Strict` 与既有 `CoreTransactions`/检查点/恢复机制。解析结果经既有 `FounderPopulation` 参数传入 `InitialMaterialFactory`，来源不进入材料/家系/生命周期/存档/事件。
- **测试与文档**：Core 生产项目 Release Rebuild 0 警告/0 错误；Production `X03FounderSourceMappingTests` 6 项（X03 5 + X03-R1 1）覆盖 Host 解析优先级/标识/失败、请求幂等、无 Base 注册表、来源语义指纹/旧指纹兼容/回执与冻结候选复用/失败零写入及 X03-R1 解析器异常隔离/数量守恒，详见仓库 `Docs/TESTING.md` X03/X03-R1；X03-R1 无 Core 生产源码/公共 API 改动；真实游戏/Content Patcher 未实机，B8 未进入。
