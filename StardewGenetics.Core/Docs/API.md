# Core API

> **Alpha.2 当前基线（2026-12-20）**：发行候选版本 `1.0.0-alpha.2`，公共 API `0.3.0-alpha`。本轮以 `f9995a0b100992b614d837d3c6094a4accbbf554` 为审查起点；以分支实际源码为准。以下已有阶段报告中的提交状态、测试数字、门禁和值均为各阶段历史证据，不作为当前验收或现行配置。当前维护以缺陷修复、性能、平衡和兼容性为主；真实游戏及本轮构建验收不能由历史测试替代。

Core 提供与游戏无关的遗传能力。跨模块契约以仓库级 [公共 API](../../Docs/API.md) 为准；本文件说明能力边界，不复制接口签名。

- **Genetics**：材料/基因组校验、结构合法性、位点表达、遗传等价、发育评估、表型表达、能力/定义目录、亲本兼容性、显式随机模拟、纯繁殖概率预测及独立稳定性门槛查询。查询不写日志、不消耗生产随机、不创建正式材料、不改变父本或存档；预测在受限规则下精确枚举，无法低成本精确计算或超组合上限时返回明确能力限制。
- **Registry**：启动阶段注册物种、遗传结构、位点、等位基因、规则、突变稳定性门槛、性状、效应、载体、配方、扩展生命周期状态/转换及物种特定遗传策略；完成后冻结。重复标识、缺失引用、非法定义及冻结后注册拒绝；扩展标识受所有者命名空间约束。
- **Operations**：执行有身份、指纹和修订约束的遗传计算及可选批次操作；计算不等于实体兑现、库存扣料或事务提交。Core 提供隔离候选准备服务供可信宿主使用。
- **Resources**：查询已登记材料、生命周期、遗传变化历史、生命周期定义、家系节点、祖先关系及授权扩展数据；返回不可变快照/只读集合。
- **Events**：发布已提交领域事件，并按订阅者授权范围投递；提供可靠游标投递工具。事件不持久化保证由宿主决定。

Core 不依赖 Stardew Valley、SMAPI、Harmony、Host、Base 或第三方游戏框架；不公开可变运行时、候选状态、任意事务回调或绕过授权的修改入口。材料身份、家系身份和基因型等价不可互相替代。Core 只提供通用遗传领域能力、合法性约束、资源注册契约及领域运行必需定义；官方默认作物遗传资源、默认基因/性状内容及玩法平衡目标归属 Base（见仓库级 ARCHITECTURE.md），现有内置项不含官方默认内容；B0.1–B0.3 已建立 Base 独立工程、最小官方样本资产 `StardewGenetics.Base/assets/genetics.json`（临时验证参数，非完整官方内容/最终平衡）与 StardewUI Continued 最小只读 UI 浏览器（真实游戏/Content Patcher/StardewUI Continued 加载待验证）；B0.3 未修改 Core 公共 API 或生产源码，Core 不依赖 StardewUI/SpaceCore/GMCM，只读浏览器仅消费既有 `GetCatalog()` 快照。A4 新增内部宿主事务组合件 `ClonalProductionPreparation` 与 `GeneticsCore.CreateClonalOutcome`（仅接受已注册 Clonal 规则），属于 Core/Host 集成契约而非稳定公开查询 API。A5 补充结构地址/模板校验、配子倍性/空载体规则、可选 `MutationStabilityRule` 稳定性门槛及物种限定、冻结前表达交叉引用校验、确定性候选/规则排序与稳定快照。A6 公开 `GeneticsApiVersion.Current=0.2.0-alpha`、`GeneticsCapabilities`/`GeneticsCatalog`、`AssessStructure`/`EvaluateExpression`、`CheckReproduction`/`SimulateReproduction`/`PredictReproduction`、`EvaluateStability`、Resources 的遗传变化与生命周期定义查询，以及 `RegisterSpeciesKernel`/`RegisterLifecycleState`/`RegisterLifecycleTransition`；`ReproductionPrediction` 明确区分 `Exact`、`Unsupported`、`LimitExceeded`。A7 完成公开契约集中审查与最小修复：未知规则预测返回 `Unsupported` 与 `core.prediction.unknown_rule`，缺失/空 Schema 等无效注册返回 `InvalidOrDuplicate`，`GetGeneticHistory` 对供体材料与前后记录家系引用执行授权；复核确认查询/模拟/预测/稳定性查询无生产副作用、返回只读快照、注册冻结与恢复边界一致。公共 API 保持 `0.2.0-alpha` 候选并建立 Core/Host 冻结候选基线，未冻结为最终版本，具体签名与能力以源码为准。

定义见 [DATA_MODEL](../../Docs/DATA_MODEL.md)，规则见 [GENETICS](../../Docs/GENETICS.md)，扩展见 [EXTENSIONS](../../Docs/EXTENSIONS.md)，需求状态见 [REQUIREMENTS](../../Docs/REQUIREMENTS.md)。

## B6.0 基因工程 API 边界（2026-12-18，仅文档；未改 Core 公共 API）

- 当前 Core 公开 API 仍为 `0.2.0-alpha`，未新增/修改接口；`IGeneticsOperations.CalculateEngineering` 仅计算日志/回执，不等于提取、扣料、费用、时间、任务或持久化授权；`CarrierService`/`GeneticCarrier`/`CarrierTransferPlan` 现有语义为整份 `GeneticRecord` 载体，**不是** D12.2 单等位基因遗传承载物模型。
- 已归档需求 D12.1–D12.7 与调查（[BASE_DESIGN.md](../../Docs/BASE_DESIGN.md) 2.7/28、[REQUIREMENTS.md](../../Docs/REQUIREMENTS.md) B6.0）要求 Core 负责单等位基因/空白承载物数据、来源/日期/溯源、定向提取与编辑合法性（替换/原子多位点/指定副本/Core 合法性下跨物种；结构/倍性编辑延期）、独立结果身份/血缘 `Engineering`/遗传变化历史；这些契约尚未设计/批准/实现，不能从旧 `GeneEditingService`/旧引擎或通用编辑原语推定已具备。任何 Core 公共扩展须另行批准并考虑存档/指纹/第三方兼容；`RealRemoteWritesEnabled=false` 与真实 XP 默认关闭保持。B6.0 未 build/test，详见 [TESTING.md](../../Docs/TESTING.md) B6.0。

## B6.1 单等位基因遗传承载物与工程 API（2026-12-18，Core 已实现自动化验收候选；补充归档 E1–E7）

- **新增 Core 能力（`StardewGenetics.Core.Inheritance`）**：`InheritanceCarrierDefinition(Id, ResourceId, BlankResourceId)`、`SpeciesInheritanceCapability(SpeciesId, ExtractionSourceRoles, EditableRoles)`、`CrossSpeciesInheritanceRule(Id, DonorSpeciesId, DonorLocusId, RecipientSpeciesId, RecipientLocusId, AlleleMapping?)`、`InheritanceCarrier`/`InheritanceCarrierPayload`（v1 不可变载荷：定义/资源/来源物种/schema/位点/来源副本位置/等位基因/来源材料/提取 `GeneticTime`/TraceId）、`InheritanceCarrierCodec`/`InheritanceCarrierFingerprint`/`InheritanceCarrierRules`（稳定序列化 `sg-inheritance-carrier-v1:` 载荷指纹与全字段等价）、`InheritanceCarrierBinding`/`InheritanceCarrierBindingCodec` v1（独立于旧 `MaterialBindingCodec`）、`InheritanceEngineeringService`（`PlanExtraction`/`PlanEdit` 纯规划 + `ApplyExtraction`/`ApplyEdit` 权威候选应用 + `sg-inheritance-plan-v1:` 计划指纹 + `InheritanceErrorCodes`）、`EngineeringTrace`/`EngineeringTraceStore`/`EngineeringSnapshot`。空白承载物仍为普通耗材（仅定义 `BlankResourceId` 与提取规划 `ResourceRequirement`），不分配受管 ID。
- **规划/应用语义**：提取校验真实来源材料/物种/位点/精确副本位置（`CopyPositions`，含稀疏相位）/真实等位基因/角色能力/定义/新 ID 与 trace 不重复；编辑校验种子/可无性材料能力角色（Plant/Harvest 硬拒绝）、指定副本、多倍体/原子多位点、每替换匹配真实载体并按批次数量消耗、显式跨物种兼容映射到目标真实等位基因、无变化/结构/倍性/未知位点/伪造材料拒绝、不读取 `IgnoreSpeciesRestriction`；结果独立新身份（不复用来源 ID）、`Engineering` 单亲家系保留世代或显式新家系 Unknown 节点、`Annotations.Origin/Modifications` 与 `EngineeringTrace` 记录逐替换前后变化/载体/规则修订，不自动登记品种/稳定性资格；预览不修改任何权威状态/不登记家系；应用在候选 `CoreSaveState` 重规划并校验指纹后消耗来源/载体并登记唯一载体/新材料与溯源，重复/过期/篡改/冲突拒绝且不产生部分结果。不接触库存、金币、职业、游戏时钟、工作台或 UI。
- **注册/目录/资源/持久化增量**：`IGeneticsRegistry` 追加 `RegisterInheritanceCarrier`/`RegisterInheritanceCapability`/`RegisterInheritanceCompatibility`（所有者命名空间/冻结关闭）；内容包可选 `InheritanceCarriers`/`InheritanceCapabilities`/`InheritanceCompatibility`；`GeneticsCapability.InheritanceEngineering=1<<11`；`GeneticsCatalog` 追加可选列表；`GeneticsCore.InheritanceDefinitions`/`InheritanceEngineering`；`LifecycleService` 追加 `TrackedCarrier`/`TrackCarrier`/`ChangeCarrierState`/`SplitCarrier`/`MergeCarriers`/`ConsumeCarriers`/`FindCarrier`（共享既有状态/事件/历史/恢复，材料与载体 ID 互斥）；`LifecycleSnapshot.Carriers` 与 `CoreSaveSnapshot.Engineering` 为可空可选字段（无数据不序列化，旧档兼容），`CoreSaveState.EngineeringTraces` 新增，`CoreSaveState.Create/TryRestore`/`ProtectedSaveLoader.Load` 末尾追加可选 `InheritanceDefinitionRegistry?`（无注册表不恢复/登记载体，缺失定义 fail-closed）；`EffectiveRuleRevision` 仅在存在继承定义时纳入新字段（未注册基线 `sg-effective-v2` 不变）；旧 `CarrierService`/`GeneticCarrier`/`MaterialBindingCodec`/`IGeneticsOperations.CalculateEngineering` 语义保持不变。
- **兼容/待批边界**：`GeneticsApiVersion.Current` 保持 `0.2.0-alpha`；Host API/能力位/策略枚举本轮未改；B6.5 统一升级 Core/Host/Base 依赖契约至 `0.3.0-alpha`、不承诺未经验证二进制兼容；E2–E6 费用/解锁/配方/槽位/时钟/普通箱与四页 UI 属 Host/Base B6.2–B6.4，不在 Core API。`RealRemoteWritesEnabled=false`、`RealExperienceSettlementEnabled=false`、`DailyPracticeSummaryEnabled=false` 保持。测试见仓库级 [TESTING.md](../../Docs/TESTING.md) B6.1（Production 1025/1025、Base 181/181、Core/Host Release Rebuild 0/0、Base/Solution 既有 2 个 SpaceCore MSB3277 警告、`git diff --check` 通过）；真实游戏/UI/双机/旧二进制兼容未验证。

## B6.1-R1 Core API 自审修复与 B6.2 衔接建议（2026-12-18，Core 自动化验收候选；Host 未改）

- **R1-A 行为修复**：`InheritanceEngineeringService.ApplyExtraction/ApplyEdit` 在重新规划后与调用方 `InheritanceExtractionPlan`/`InheritanceEditPlan` 做完整字段与指纹一致性校验（`SameExtractionPlan`/`SameEditPlan`；篡改 `SourceConsumption`/`Carrier`/`Changes`/`TargetMaterialId`/`NewCarrierMaterialId` 等返回 `core.inheritance.stale_plan`），仅使用重规划权威计划执行；写入前新增生命周期预检（`LifecycleService.CanAppendEvents/CanConsumeBatch/CanTrackMaterial/CanTrackCarrier/CanConsumeCarriers`）与 `EngineeringTraceStore.CanRecord` 预检，预检失败不消耗来源/目标/载体且不写载体/结果/家系/溯源。成功提取每次消耗 1 来源单位，数量 N 最多 N 次，来源消耗/载体或新材料登记/`EngineeringTrace` 同一 `CoreSaveState` 候选；空白载体仍仅 `ResourceRequirement` 由 Host 扣除。
- **R1-B 签名兼容修复**：旧二进制签名保留并通过新重载承接继承定义注册表：`LifecycleService(DefinitionRegistry)` 旧 + `LifecycleService(DefinitionRegistry, InheritanceDefinitionRegistry?)` 新；`CoreSaveState.Create` 旧 6 参数 + 新 7 参数；`CoreSaveState.TryRestore` 旧 8 参数 + 新 9 参数；`ProtectedSaveLoader.Load` 旧 7 参数 + 新 8 参数。`GeneticsApiVersion.Current` 仍 `0.2.0-alpha`；既有 `GeneticsCapability` 枚举值不变（仅追加 `1<<11`）；`CarrierService`/`GeneticCarrier`/`MaterialBindingCodec` 未改；旧 Core v1 存档/旧 JSON 形状/未注册基线规则指纹兼容。`IGeneticsRegistry` 新增方法对自行实现该接口的外部模组为源/二进制变更（仓内实现已同步），留 B6.5 统一契约与兼容评估；不引入复杂适配框架。
- **R1-C 异步工程 API 建议（未实现）**：现有同步 `ApplyExtraction/ApplyEdit` 重新规划要求输入仍 active/stored，不能在 B6.2 提交消耗输入后直接用于到期完成。建议 B6.2 经批准新增最小 Core 冻结方案完成/结果登记 API：以冻结计划与已消耗输入证据登记唯一结果/家系/`EngineeringTrace`，不要求输入重新 active；仍校验计划完整性/规则修订/定义可用/结果 ID+trace+家系唯一/幂等重复完成（返回已有结果或冲突）；规则变化或定义缺失保留任务并阻塞；不新增 Host 任务/时钟/策略/权限到 Core。计划已含结果基因型/注释/来源/载体消耗/变化/规则修订/家系/身份/指纹，但未内嵌定义快照与独立父节点快照，B6.2 任务需冻结输入快照并持久化任务 schema；详见 [Docs/API.md](../../Docs/API.md) B6.1-R1 与 [BASE_DESIGN.md](../../Docs/BASE_DESIGN.md) 28.9。验证：新增 5 项 R1 Production 测试，Production 1030/1030、Base 181/181、Core/Host Release Rebuild 0/0、Base/Solution 既有 2 个 SpaceCore MSB3277 警告、`git diff --check` 通过（[TESTING.md](../../Docs/TESTING.md) B6.1-R1）；真实游戏/UI/双机/旧二进制兼容未验证。

## B6.2 Core 最小兼容增量（2026-12-19，保持既有签名语义）

- `ObservedInventorySlot` 增量 init 属性 `InheritanceCarrierBinding`（`InheritanceCarrierBindingCodec` v1 JSON 原文）与 `CarrierResourceId`；与 `Binding` 互斥。
- `InventoryScan.Scan` 追加可选参数 `Func<string,TrackedCarrier?>? findCarrier=null, InheritanceDefinitionRegistry? inheritance=null`（旧调用原签名源兼容）；显式提供时解析/校验已装载承载物绑定/资源/定义并纳入 `GeneticInventorySnapshot`；未提供时跳过载体槽保持旧材料扫描行为。
- `GeneticInventoryValidation.MatchesLifecycle` 同时接受 `Lifecycle.Find` 与 `Lifecycle.FindCarrier` 的有效受管身份/数量/状态；`LifecycleService.ExportCarriers()` 返回受管载体批次只读快照。
- 既有 `InheritanceEngineeringService.Plan/Apply*`、`CarrierService`、`MaterialBindingCodec`、`GeneticsApiVersion.Current=0.2.0-alpha` 与遗传算法/规则行为未变。

## B6.3 Core 载体部分合并与批次兼容增量（2026-12-19）

- **新增重载**：`LifecycleService.MergeCarriers(string firstId, string secondId, string newId, int quantity, GeneticTime time, string firstEvent, string secondEvent, string newEvent)` 支持按指定数量部分合并等价载体；`quantity<=0`/超过来源数量/非等价/状态不同/事件容量不足/非活动状态均拒绝且不修改状态。成功时来源保留剩余数量及状态/批次事件、接收方整批消耗、新批次获得 `quantity+接收数量` 及来源 `BatchOrigins` 贡献记录；旧 7 参数整批合并重载保持并由新重载委托。
- **批次准备/校验**：`BatchJointPreparation` 在候选状态识别受管载体并调用 `SplitCarrier`/部分 `MergeCarriers`（载体合并仅允许 `SameGenotype` 且无 mixedFamily）；`InventoryTransactionValidation`/`PhysicalInventoryGuard` 接受载体绑定/受管载体身份进行前态/计划校验，但消耗/消耗计划仍拒绝载体槽（载体仅可由工程/载体拆分合并/种质库等专用路径处理）。
- **兼容边界**：无新增存档字段/任务/时钟/异常；`GeneticsApiVersion.Current=0.2.0-alpha` 不变，`CarrierService`/`MaterialBindingCodec`/`InheritanceEngineeringService` 行为不变；B6.5 统一 `0.3.0-alpha` 兼容收敛；自动化与未验证边界见仓库 `Docs/TESTING.md` B6.3。

## B6.5 Core 版本对齐与复用边界（2026-12-19）

- `GeneticsApiVersion.Current = "0.3.0-alpha"`，`StardewGenetics.Core.csproj` `<Version>0.3.0-alpha</Version>`；Core 公共接口/记录签名、遗传算法、规则、表型服务、存档/检查点/规则指纹与旧枚举值未修改。
- B6.5 Host 背包载体只读投影与工程表型预测分别在 Host 层实现：前者仅调用 Core 公共生命周期/载体校验原语；后者直接复用 `PhenotypeService.Evaluate` 与 `InheritanceEngineering.PlanEdit` 的权威候选记录，不在 Core 新增第二套表型/工程 API。存档格式版本（`CoreSaveSnapshot.Version=1`）不变。
- 自动化与实机边界见仓库 `Docs/TESTING.md` B6.5；真实游戏/UI/双机/旧二进制兼容未验证。

## B7.0 Core API 边界调查（2026-12-19，仅文档；无变更）

- B7.0 未修改 `StardewGenetics.Core` 源码、公共 API、能力位、枚举、存档/规则指纹或版本（`GeneticsApiVersion.Current=0.3.0-alpha` 保持）；B7.1–B7.5 未开始。
- 多用途评价/品鉴/加工表型/经济规则归 Base 玩法层，不进入 Core 查询或遗传规则；Core 已提供的客观表型入口 `IGeneticsQuery.EvaluatePhenotype(GeneticRecord)`（返回 `PhenotypeEffect`，含 NumericValue/DiscreteValues/Blocked/Contributors/Interactions，无匹配贡献时不输出该效果）以及 `GetCatalog`/`EvaluateExpression`/`PredictReproduction`/`SimulateReproduction` 足够供 Base 评价引擎与预测用途展示使用，无需新增 Core 公共方法。
- B7 不得通过 Core 新增果胶/硬度/含水量/含油量/干物质/风味/苦味/鲜味/口感/涩度等遗传效果来迁就加工候选示例（当前官方 16 Base 效果 + 2 Host 效果无上述项）；如未来经批准扩展遗传资源，须另行走 Core 内容/白名单/校验/本地化/测试/兼容流程，不属 B7.0 或 B7 默认范围。评价引擎输入必须把 Core 中“效果缺失/`Blocked`/数值 0”严格区分（[BASE_DESIGN.md](../../../Docs/BASE_DESIGN.md) 29.2-A/B）；Core 不感知用途、评分、售价、机器、品鉴记录或加工产品身份，加工品不得写入 Core `LifecycleService`/家系/材料模型。
- **B7.3-S 后续状态（2026-12-19，仅文档；无 Core 源码/API 变更）**：B7.1/B7.2 已自动化验收候选完成；B7.3-A/R1 纯逻辑完成并保留但按 B7.3-S 暂不接入真实游戏；**B7.3-B/C 暂缓且未实现**，加工品仍不进入 Core 生命周期/家系/材料身份；B7.3-B-T01–T03 已批准架构方案仅作历史设计记录并冻结实施授权，T04 尚未确认；B7.4 继续开发但排除加工产品专属界面及交互，B7.5 随后完成；`GeneticsApiVersion.Current=0.3.0-alpha` 与三项门禁 false 保持；详见仓库 `Docs/REQUIREMENTS.md` B7.3-S、`Docs/ROADMAP.md` 与 `Docs/BASE_DESIGN.md` 32.9。
- **B7.5 最终状态（2026-12-19，无 Core 源码/API 变更）**：B7（缩减后有效开发范围）开发收敛完成、自动化验收候选，真实游戏及 UI 验收待完成；本轮未修改 Core 公共 API/能力位/版本/规则/存档与测试，B7.3-A 纯逻辑保留但不接入游戏、B7.3-B/C 暂缓未实现、B5.4 未完成、X02/X03 与 B8–B10 未进入；Production Tests 1085/1085、Base Tests 380/380 与 Release 构建通过，详见仓库 `Docs/REQUIREMENTS.md` B7.5 与 `Docs/TESTING.md` B7.5。

## X02 多命名始祖群 Core 兼容扩展（2026-12-19，自动化验收候选；保持 `0.3.0-alpha`）

- **定义/注册**：`SpeciesDefinition` 新增可选 init 属性 `FounderPopulations`（未配置 null，`JsonIgnore WhenWritingNull` 保持旧内容/有效规则指纹）；新增 `FounderPopulationDefinition(Name, WeightedGenotypes?, AlleleDistribution?)` 与 `AlleleWeightEntry(Allele, Weight)`；加权池复用 `InitialPopulationEntry`；两种策略二选一，名称物种内唯一/规范标识，权重正整数字段与集合在 `DefinitionRegistry.RegisterSpecies` 深拷贝/严格校验并防 long 溢出，失败 `InvalidTemplate` 且不注册/不部分发布内容；`ContentPackLoader` 的 `Species` 阶段自动支持，无新增注册接口/阶段。
- **生成入口**：既有 `InitialMaterialFactory.Create`/`CreateFounder`/`Select`/`CreateTrackedFounder` 与 `FlowerFounderSelection.Select` 签名/未指定群体行为保持；新增显式群体重载（`Create(speciesId,populationName,random)`、`CreateFounder(...,populationName,random)`、`Select(...,predicate,populationName)`、`CreateTrackedFounder(...,random,populationName,historyLevel,predicate)`、`FlowerFounderSelection.Select(...,populationName)`）。显式空白/未知群体抛 `ArgumentException` 不回退；加权池单一候选固定且不耗随机；等位基因分布按模板位点 Ordinal 顺序/声明顺序逐副本以 `Random.NextInt64(long)` 抽取，未覆盖位点沿用 `InitialGenes`，单一等位基因不耗随机；带谓词精确枚举上限 `MaxConditionalDistributionCandidates=100000`，超限/权重溢出明确抛 `InvalidOperationException`；全部候选经 `CreateTemplate`/`MaterialValidation.Strict`，结果为普通 `GeneticMaterial`（无群体字段/标签/存档/家系变化）；`DefinitionFingerprint` 仍排除群体配置，`EffectiveRuleRevision`/内容指纹复用现有机制。
- **验证与边界**：Production Tests 1099/1099（`X02FounderPopulationTests` 14 项 = X02 10 + X02-R1 4）、Base Tests 383/383（X02 2 + X02-R1 1）、Core Release Rebuild 0 警告/0 错误；X02-R1 核查单一等位基因填充/条件枚举上限与溢出/事务恢复与预测缓存键，未发现 Core 生产缺陷且无 Core 源码改动（仅测试/文档）；未新增存档字段/能力位/多人权限，真实游戏/Content Patcher 未实机验证，X03/B8 未进入。详见仓库 `Docs/REQUIREMENTS.md` X02、`Docs/EXTENSIONS.md` X02、`Docs/TESTING.md` X02。

## X03 来源上下文 Core 边界说明（2026-12-19；Core 生产源码/公共 API 零改动）

- **复用既有 Core 能力**：X03 来源上下文、声明式映射、解析器注册、请求校验、事务指纹与 Base 内容校验全部位于 Host/Base；Core 生产源码、注册接口、`FounderPopulations`/`InitialMaterialFactory`/`FlowerFounderSelection`、事务/持久化/联机契约未改动。来源只影响首次初始化时的命名群体选择（通过既有 X02 `FounderPopulation` 参数进入 `CreateTrackedFounder`/`CreateTemplate`），不写入 `GeneticMaterial`/`GeneticRecord`/家系/生命周期/事件/存档或材料身份。
- **兼容与验证**：默认/无来源显式群体指纹与 X02 完全兼容；来源映射结果仅为普通 `GeneticMaterial` 生成路径输入；无 Base 时 Core/Host 默认路径与第三方显式群体仍可用。X03 新增测试位于 Production `X03FounderSourceMappingTests`（6 项，含 X03-R1 1 项）与 Base `X03FounderSourceTests`（6 项，含 X03-R1 1 项），结果见仓库 `Docs/TESTING.md` X03/X03-R1（Production 1105/1105、Base 390/390，Core Release Rebuild 0 警告/0 错误；隔离本地开发打包通过）；真实游戏/Content Patcher/多人未实机，B8 未进入。
