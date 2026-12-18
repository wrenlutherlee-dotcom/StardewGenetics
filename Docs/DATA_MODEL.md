# 数据模型与生命周期

## 遗传记录与身份
遗传记录包含物种、结构、类别、倍性、染色体与位点副本、规则指纹、异常、权限 ID、修改历史及可选来源。已记录随机结果序列化后不得重抽。结构异常、存活及生殖能力分别判断。权限注册本身不产生算法效果；设置须授权，配子权限不自动遗传。配子倍性为 0 当且仅当基因为空；纯化后的空万能配子可参与互补但双空失败。稳定性门槛由可选 `MutationStabilityRule` 按结构/触发器/物种配置，缺失或禁用时保持原逐副本突变规则。查询/预测与模拟返回不可变记录与只读快照，不创建正式材料身份或改变父本；纯繁殖预测对无法低成本精确枚举的规则返回能力限制，不将随机模拟当作完整概率分布。导出与指纹使用稳定键序，恢复仍深拷贝反序列化集合。

## 生命周期与物种策略定义
核心级 `LifecycleRegistry` 保存内置及扩展注册的生命周期状态/转换定义，并在创建/恢复每个存档时应用；扩展状态/转换须属所有者命名空间（转换至少一端），缺失定义的新存档恢复拒绝并保留原文。物种数据优先由结构、初始倍性/模板、发育、繁殖、突变、稳定性门槛、表达/互作及生命周期定义驱动；需要自定义代码的物种仅通过每物种唯一启动策略（`SpeciesKernelRegistration`/`SpeciesKernelContext`）接入自定义配子形成或克隆，复用默认 `IGeneticKernel` 能力，不建立平行遗传引擎。自定义生命周期定义及物种策略描述符在配置时纳入有效规则指纹，未配置时保持既有指纹格式；材料角色保留 `item/seed/plant/harvest/gamete/spore/vegetative` 稳定标识及扩展映射角色字符串。

## 家系
LineageService 记录始祖身份、亲本节点、操作 ID 与世代，使用稳定唯一节点及家系 ID。有性生殖按已知双亲最大世代加一；克隆、突变、工程保留世代。跨家系默认新家系，可选第一亲本家系；未知或混合来源不虚构世代。祖先查询去重。

## 批次生命周期
LifecycleService 的拆分、整批合并及部分消耗使用独立材料及事件 ID。拆分保留遗传和家系；合并要求相同活动或存储状态，旧批次保留为已消耗记录。终止记录数量是历史数量，不是可用库存。修改前校验，候选 CoreSaveState 用于事务回滚及持久化。

拆分与合并独立于可选历史保存结构化来源 ID 和贡献数量；快照校验来源序号唯一、材料引用存在、数量为正、父来源序号早于子来源。HistoryLevel.Off 仍保留批次祖先，不意味着所有消耗增量都独立记录。

## 遗传等价与合并
GeneticEquivalence 比较物种、结构、类别、倍性及含缺失位置的完整同源染色体签名。整体同源副本置换等价，相位变化不等价，未知相位拒绝。ExactRecord 忽略材料身份和同源编号；SameLineage 要求家系引用完全一致而非仅家系 ID。权限、异常、修改记录及规则指纹须一致，可附加限制。MaterialMergeService 准备新结果，保留一致家系或标记混合家系及未知世代，清除单一 Origin 并保留来源 ID。不发生繁殖或世代增加。游戏物品属性及实体数量由 Host 另行校验。

## 遗传变化历史
ChangeGenetics 在活动或存储材料上记录实际结构变化，保留 MaterialId。除 Off 外保存前后快照、供体 ID、操作 ID、时间及共享生命周期序号。相同结构不重复记录；供体引用须存在，供体消耗独立处理。整批变化，部分批次须先拆分或使用经确认的事务契约。调用者提供真实结果及正确家系引用，结构比较受表示方式影响。

## 维护边界
本文件收敛上述数据契约，不将早期原型的未实现声明作为当前状态。自动生命周期接入、公共 API、历史清理、持久化及权限执行的实际覆盖在 REQUIREMENTS.md 核查。存档与恢复另见 PERSISTENCE.md，遗传规则另见 GENETICS.md。

## B6.0 基因工程概念模型（2026-12-18，规划；非现有字段，不构成实现）

> 以下为 D12.1–D12.7 调查后的概念边界，**当前代码不存在这些新字段/类型/存档键**；具体字段、名称、序列化、版本与兼容由 B6.1/B6.2 设计并另行批准。现有 `GeneticRecord`/`CarrierService`/`GeneticCarrier` 仍保持整份材料/整份载体语义，不因本规划自动改变。

- **现有模型为何不足**：`GeneticRecord` 绑定物种/schema 与整组染色体/倍性，`MaterialValidation` 校验整材料；`CarrierService` 只装载整份 `GeneticRecord`，不保存单等位基因来源/日期/资源 ID 与受管材料身份；`LifecycleService` 的批次数量语义与 `MaterialBindingCodec` 一叠一 `MaterialId` 无法直接表达“不同/相同来源的等价承载物堆叠”。反例：不同等位基因、不同位点、不同来源物种/来源材料/日期或空载/满载不得堆叠；承载物不是可种植个体；一次提取只能从一份来源生成一份承载物；多倍体按实际替换数消耗匹配承载物。
- **规划中的承载物概念（待批准）**：空白/已装载承载物为受管物理载体材料，具备自身定义/资源标识、数量/状态/唯一/可堆叠身份规则；已装载载荷保留一个特定等位基因（所属物种/schema、位点、等位基因稳定引用）及来源字段（资源 ID、位点、来源物种、来源材料 ID、日期、操作/溯源关联）；永久不衰减、一次性使用；身份规则决定哪些已装载载体可等价堆叠，堆叠/拆分/转移/合并/消耗须守恒且不能克隆来源；所有展示/分类/检索/档案受现有可见性与难度约束。是否复用受管材料 codec/新 kind/独立 namespace 属 B6.1 设计决策。
- **规划中的提取/编辑结果（待批准）**：合法定向提取消耗 1 来源材料 + 1 空白载体并生成单等位基因载体，保留来源材料/日期/资源链；编辑方案包含目标材料/新建独立身份、目标染色体副本/位点、替换等位基因/供体载体、原子多位点集合、规则/策略快照引用；结果为新独立材料身份（不沿用来源 ID）、血缘 `Engineering`（单亲保留世代）、遗传变化历史与来源/供体记录，不自动成为登记品种或获得稳定性资格，不直接写表型/不凭空造等位基因；结构/倍性编辑、植株直接编辑延期/禁止；普通收获只可作提取来源。
- **规划中的工程任务概念（待批准，见 PERSISTENCE.md）**：Host 持久任务包含任务 ID、操作者、输入快照、编辑方案、规则/策略快照、开始/完成时间、状态 `Processing/Ready/Claimed`、结果身份、托管产物槽与请求幂等/恢复证据；提交锁定/消耗资源，完成登记唯一结果并置 Ready，领取转移托管产物并置 Claimed（失败保持 Ready）；不建平行事务/恢复系统，不宣称严格原子/至多一次。游戏时间语义（游戏分钟/日、跨日/睡眠/暂停/多人主机）须先定义并真实游戏核验，不能假设游戏日等于现实 24 小时。
- **与旧版差异**：旧 0.8.x 的整份配子/万能配子/旧 `CarrierService` 整记录载体、旧 `Core_Carrier` 配方与直接改游戏状态不构成新数据模型；旧 `CarrierService` 作为已有技术原语保留/兼容评估，但新工程不得用其整记录语义冒充 D12.2 单等位基因载体。

## B6.1 单等位基因遗传承载物与工程溯源（2026-12-18，Core 已实现，自动化验收候选）

> 以下为实际实现模型，取代上方 B6.0 概念规划；Core 字段/类型位于 `StardewGenetics.Core.Inheritance`，未改变既有 `GeneticRecord`/`GeneticMaterial`/`CarrierService` 语义。

- **空白与已装载分离（E1）**：空白承载物仅通过 `InheritanceCarrierDefinition(Id, ResourceId, BlankResourceId)` 与提取规划的 `ResourceRequirement(BlankResourceId,1,Consume=true)` 表达，是普通耗材，不进入 `LifecycleService`、不分配 `MaterialId`、无载荷；已装载载体为 `InheritanceCarrier(int DataVersion, InheritanceCarrierPayload? Payload)` + 可选 `MaterialId`，不嵌入整份 `GeneticRecord` 或 Host `ModData`。`DataVersion=1`；未知版本/空载荷/缺失字段/非法时间/负副本位置由 `InheritanceCarrierValidation` 拒绝。
- **载荷/来源字段**：`InheritanceCarrierPayload(DefinitionId, ResourceId, SourceSpeciesId, SourceSchema, LocusId, SourceCopyPosition, AlleleId, SourceMaterialId, ExtractedAt, TraceId)`；定义/资源 ID 来自注册定义，位点/等位基因以稳定 ID 引用注册 schema，日期为 Core `GeneticTime`（Host 在 B6.2 提供游戏时间），不存整份基因组或表型；载荷与快照不可变（只读 record + 标量/不可变引用）。
- **身份与堆叠等价**：已装载载体复用 `LifecycleService` 的 `MaterialId`/状态转换/事件序号/历史/批次来源，但存放于独立 `TrackedCarrier` 字典；`Find`/`FindCarrier` 隔离，材料 ID 与载体 ID 全局互斥。`InheritanceCarrierRules.Equivalent` 忽略材料身份、要求 `DataVersion` 与全部载荷字段（定义、资源、来源物种/schema、位点、来源副本位置、等位基因、来源材料 ID、提取时间、TraceId）逐项一致；空载/满载不在同一模型内，天然不互堆叠。`SplitCarrier`/`MergeCarriers` 仅在相同活动或存储状态、等价载荷与合法数量下执行，保留原载荷/溯源、记录拆分/合并来源并守恒数量；非等价合并、非法拆分、已消耗/终止状态复用拒绝；已装载不可种植、繁殖、重载或再次使用（材料生命周期路径不识别载体 ID，编辑/消耗后终止）。
- **序列化/绑定/指纹**：`InheritanceCarrierCodec` 版本 1 稳定 JSON 编解码（要求 `MaterialId`，拒绝未知版本/坏字段/非法载荷）；`InheritanceCarrierFingerprint` 对载荷规范化 JSON 计算 `sg-inheritance-carrier-v1:<sha256>`（不含材料身份，等价载体共享指纹、字段变化改变指纹）；`InheritanceCarrierBindingCodec` 版本 1 `{Version,SaveId,CarrierMaterialId}` 与旧 `MaterialBindingCodec` 分离，解析并校验权威载体、数量、资源 ID 与可选载荷指纹（Unbound/Invalid/ForeignSave/Missing/Inactive/QuantityMismatch/ResourceMismatch/PayloadMismatch/Resolved）；普通箱/容器物理绑定与堆叠保护留 B6.2 Host 阶段。旧 `MaterialBindingCodec` v1 仍只针对整份 `GeneticMaterial`，未改写。
- **提取/编辑结果与溯源**：`InheritanceEngineeringService.PlanExtraction` 仅读取权威状态，校验来源材料身份/物种/位点/精确副本位置（`CopyPositions`，支持稀疏相位）/真实等位基因/物种能力角色/定义/ID 唯一性，输出 `InheritanceExtractionPlan`（含 `InheritanceCarrier`、来源材料消耗 1、空白资源 Requirement 1、`EngineeringTrace`、`sg-inheritance-plan-v1:` 指纹）。`PlanEdit` 校验种子/可无性材料能力角色、目标位点与指定副本、原子多位点、每替换匹配真实载体并支持同批次多单位按实际数量扣减、显式跨物种兼容映射（必须映射到目标位点真实等位基因）、禁止无变化/结构/倍性/未知位点/植株/收获物目标/直接表型字段与 `IgnoreSpeciesRestriction` 绕过；输出 `InheritanceEditPlan`（`ResultRecord` 为新独立身份模板，`MaterialId=null`、`Lineage` 挂接 `Engineering` 单亲保留世代或显式新家系 Unknown 节点、`Annotations.Origin/Modifications` 记录工程操作、来源材料与载体消耗、逐替换 `InheritanceEditChange`、`EngineeringTrace`、指纹）。`ApplyExtraction`/`ApplyEdit` 在候选 `CoreSaveState` 上重新规划比对指纹后消耗来源/载体并登记载体/新材料、`Engineering` 家系节点与 `EngineeringTrace`；重复/过期/篡改/冲突拒绝且预览无副作用；不自动创建品种登记或稳定性资格。
- **工程溯源存储与快照**：`EngineeringTraceStore` 追加式只读快照保存 `EngineeringTrace(Id, Kind=Extraction/Edit, Time, SourceMaterialId, ResultMaterialId, ConsumedCarriers, Changes, RuleRevision, LineageNodeId)`，提供 `Find`/`ForResult`/`ForSource`/`ExportSnapshot`/`Restore`（版本 1、唯一 ID、结构/引用校验）。`LifecycleSnapshot.Carriers`（可空，无载体时省略字段）与 `CoreSaveSnapshot.Engineering`（可空，无 trace 时省略字段）为旧档兼容的可选增量字段；`CoreSaveState` 恢复校验载体来源材料/定义引用/trace 引用/家系引用；缺失定义经 `ProtectedSaveLoader` 返回 `MissingDefinitions` 并保留原文。同一材料的同 ID 遗传变化仍用既有 `GeneticChangeEntry`/`ChangeGenetics`；新独立身份的工程变化由 `EngineeringTrace.Changes`/`Annotations`/`Lifecycle` 历史承载，不复用同 ID 约束。
- **规则/定义注册与指纹**：`InheritanceDefinitionRegistry` 冻结前注册 `InheritanceCarrierDefinition`、`SpeciesInheritanceCapability(SpeciesId, ExtractionSourceRoles, EditableRoles)` 与 `CrossSpeciesInheritanceRule(Id, DonorSpeciesId, DonorLocusId, RecipientSpeciesId, RecipientLocusId, AlleleMapping?)`（唯一物种能力/唯一组合、校验物种/schema/位点/映射两侧等位基因）；`EffectiveRuleRevision` 仅在注册了任意继承定义时把 `InheritanceCarriers/Capabilities/Compatibility` 纳入 `sg-effective-v2`，未注册时保持既有指纹；`GeneticsCapability.InheritanceEngineering` 与 `GeneticsCatalog` 可选列表反映能力/定义，`GeneticsCore.InheritanceDefinitions`/`InheritanceEngineering` 为 Core 入口。
- **未在 Core 表达（后续批次）**：默认提取 200G/基因工程师减免/不折扣载体/费用公式/时长/职业/Lv 解锁/配方空白承载物内容/工作台并行槽位/游戏世界时钟/普通箱与种质库物理存取/四页 UI/档案 UI/品种登记/稳定性资格均由 Host/Base（B6.2–B6.4）实现；Core 仅持有可再生定义、`GeneticTime` 与纯领域合法性/身份/溯源。
- **B6.1-R1 自审补充**：`ApplyExtraction/ApplyEdit` 先对调用方计划做完整字段/指纹一致性校验并以重新规划的权威计划执行，所有写入前完成生命周期/溯源预检，失败不产生部分状态；材料来源消耗（`core.batch.consume`）、载体登记（`TrackCarrier`）、家系节点与 `EngineeringTrace` 写入同一 Core 候选 `CoreSaveState`。计划包含结果载体/新 `GeneticRecord` 模板、来源/载体消耗、替换变化、家系引用、`RuleRevision` 与指纹，但不内嵌定义/schema/规则快照或独立父系 `LineageNode` 快照；已消耗材料记录在生命周期中保留以支持家系父引用校验。B6.2 异步任务需持久化冻结计划与输入快照并在提交消耗输入后使用新的 Core 冻结结果登记路径（未实现，建议见 [BASE_DESIGN.md](BASE_DESIGN.md) 28.9 与 [ARCHITECTURE.md](ARCHITECTURE.md) B6.1-R1）。

## B6.2 即时工程数据/契约增补（2026-12-19）

- **Core 增量**：`ObservedInventorySlot` 新增 init 属性 `InheritanceCarrierBinding`（v1 `InheritanceCarrierBinding` JSON 原文）与 `CarrierResourceId`（实际资源物品 ID）；与 `Binding` 互斥；`InventoryScan.Scan` 新增可选 `findCarrier`/`InheritanceDefinitionRegistry?` 参数解析/校验 `TrackedCarrier` 并加入 `GeneticInventorySnapshot`（`MaterialId` 字段承载材料或载体受管 ID）；`GeneticInventoryValidation.MatchesLifecycle` 兼容载体；`LifecycleService.ExportCarriers()` 只读导出。旧 `GeneticInventorySlot`/`GeneticInventoryPlan`/`MaterialBindingCodec` v1/`CarrierService` 未改语义。
- **Host 物理载体物品**：ModData key `StardewGenetics.Host/inheritanceCarrier`（与 `StardewGenetics.Host/material` 互斥）保存 `InheritanceCarrierBinding(Version=1,SaveId,CarrierMaterialId)`；物品堆叠数量须等于 `TrackedCarrier.Quantity`；稳定模板指纹排除两个绑定 key；空白载体为普通物品无受管身份。
- **Host 种质库**：`HostGeneBankRecordState` 增量 `bool Carrier`（默认 false；编解码省略 false 字段保持旧 JSON 形状）；`HostGeneBankRecord` 公共只读快照增量 init 属性 `IsCarrier`；载体记录与 Core `TrackedCarrier(core.stored)` 一一对应，模板 `QualifiedItemId == payload.ResourceId`；材料记录原字段语义不变。
- **Host 工程事务载荷**：事件类型 `core.engineering.extract` / `core.engineering.edit`（主题为结果 ID），`HostEngineeringEventPayload` 保存 Kind、RulesRevision、RequestId、RequestFingerprint、SourceId、ResultId/Kind/ItemId/SpeciesId/DefinitionId、TraceId、BlankConsumed、CarrierConsumptions、BlankChanges、GoldBaseCost/ModificationSurcharge/GoldCost、MoneyBefore/After、`GeneticInventoryPlan` 与 `GeneticTime`；恢复日志 Entry 增量 `EngineeringResources`（`HostEngineeringResourceEvidence`：TransactionId、MoneyBefore/After、普通空白载体前后列表）；均复用既有检查点/恢复日志，不新增任务/存档系统。
- **无任务字段**：不新增 `Processing/Ready/Claimed`、任务 ID/冻结凭证/工程时钟/托管槽/领取队列数据字段；工程结果即时进入背包/普通箱/种质库记录。

## B6.3 工程规则/内容与载体管理数据增补（2026-12-19）

- **Base 配置模型**：`BreedingContentPack`/`assets/breeding.json` 新增 `ExtractionFee=500`、`GeneEditingFee=2000`、`GeneEditingModificationSurcharge=1000`（1..1000）、`BlankCarrierPrice=1000`、`BlankCarrierRecipe`（refined quartz 1 / copper bar 1 / fiber 5→1）、`GeneWorkbenchRecipe`（hardwood 20 / iron bar 10 / gold bar 5 / refined quartz 10 / battery pack 1→1）；`TechnologyUnlockConfig.GeneEngineeringBasic=5`、`GeneEngineeringAdvanced=8`；`GeneticsSkillConfig.Effects.GeneEngineeringCostMultiplier=0.75`（0.25..1.0）。配置校验/克隆隔离，旧资产缺省字段按默认值读取。
- **官方内容/能力**：`assets/genetics.json` 增 `StardewGenetics.Base.carrier.generic`（`ResourceId=(O)StardewGenetics.Base_LoadedCarrier`、`BlankResourceId=(O)StardewGenetics.Base_BlankCarrier`）与 46 物种 `InheritanceCapabilities`（提取来源 `harvest`/`seed`、可编辑 `seed`；默认无 `InheritanceCompatibility`）；物品 ID `StardewGenetics.Base_BlankCarrier`/`StardewGenetics.Base_LoadedCarrier`、设备 ID `StardewGenetics.Base_GeneEngineeringWorkbench`；空白承载物普通 `Object`（Category 0/Type Basic，堆叠 999，Price=1000，不注册商店），已装载承载物 Price=0 由 Host 绑定；工作台为可放置 BigCraftable，无独立数据模型。
- **Core 载体数据/合并**：不新增存档字段/任务/时钟；`LifecycleService.MergeCarriers` 新增部分合并重载，`quantity<=0`、超量、非等价、状态/事件校验失败均拒绝；成功时来源保留剩余数量/状态并记合并事件、接收方消耗、新批次获得总计数量与来源，`BatchOrigins` 记录实际贡献数量；旧 7 参数整批合并签名保持。`TrackedCarrier`/`InheritanceCarrierPayload`/`InheritanceCarrierBindingCodec` v1/`gene-bank-v1` 记录结构未变（载体记录复用 `Carrier` 标志）。
- **Host 查询/转移 DTO**：新增只读 `HostGeneBankCarrierFilter`/`HostGeneBankCarrierEntry`/`HostGeneBankCarrierQueryResult`（非持久化 DTO），按 `HostEngineeringInfoVisibility` 遮蔽隐藏遗传字段并拒绝隐藏字段筛选；`HostGeneBankReadStatus.InvalidRequest` 追加；载体物理物品仍使用既有 `InheritanceCarrierBindingCodec` v1 ModData 绑定，未新增第二身份/库存模型。普通遗传材料数据/绑定/旧档形状保持。

## B6.5 工程只读投影模型增补（2026-12-19）

- **无持久化模型变更**：不新增/修改 Core 存档快照、生命周期/载体/工程溯源、检查点、种质库扩展、恢复日志或 Base 存档字段；版本字符串 `0.3.0-alpha` 不是存档 schema 版本（`CoreSaveSnapshot.Version=1`、`TransactionCheckpoint.Version=1` 不变）。
- **Host 只读 DTO（非持久化）**：`HostEngineeringCarrierFilter(Visibility, SpeciesId?, LocusId?, AlleleId?, DefinitionId?)`、`HostEngineeringCarrierEntry(SlotIndex, Resolved, CarrierMaterialId?, Quantity, QualifiedItemId, Visibility, SpeciesId?, DefinitionId?, ResourceId?, LocusId?, SourceCopyPosition?, AlleleId?, SourceMaterialId?, TraceId?, ExtractedAtClockId?, ExtractedAtTick?)`、`HostEngineeringCarrierQueryResult(Status, ErrorCode?, CoreRevision, Entries?)` 与 `HostEngineeringCarrierQueryStatus`；`HostEngineeringPhenotypePredictionStatus { Known, Unknown, Restricted }`、`HostEngineeringPhenotypeValue(NumericValue?, DiscreteValues?, Blocked)`、`HostEngineeringPhenotypeEffect(EffectId, Before?, After?, Changed)`、`HostEngineeringPhenotypePrediction(Status, ReasonCode?, Effects?)`；`HostEngineeringPreviewResult.PredictedPhenotype` 为 init 只读字段。均仅由当前权威 Core 状态/临时背包观察计算，不回写数据；`HostApiCapabilities.EngineeringCarrierProjection=1<<13`、`EngineeringPhenotypePrediction=1<<14` 为新增能力位。
- **Base 展示**：载体记录继续复用 `HostGeneBankRecord.IsCarrier` 与 `gene-bank-v1` 状态/模板数据；Base `GeneBankRecordView.IsCarrier/CarrierSummary` 与客机可选共享字段仅为展示投影，不构成第二权威数据源。
