# 统一需求清单

本清单记录各层唯一需求状态。状态依据当前 `feature/core-extraction-opencode` 源码树、测试项目纳入范围及实际验证结果核定。自动化已验证仅表示相应核心逻辑有测试覆盖且同一源码快照的 Core Tests 已通过，不代表游戏实机验收。部分实现表示存在代码入口/测试，但需求范围尚未完整闭合。

状态：待核查、未实现、部分实现、已实现、自动化已验证、实机已验收、已冻结。

核验基线：`feature/core-extraction-opencode`，本地 HEAD `946333538614aaf8023d48440a867ffbb797d95d`（A3.6 提交）加本轮 A3.6-R1 未提交工作区改动。A3.6 软件层收口与 R1 定向修复完成；用户确认暂不具备双机环境，真实双机/真实网络同步/真实存档持久化验收延期且不阻塞其他可独立验证的软件开发，真实双机/保存持久化门禁保留。Production Tests：778/778 通过、0 失败、0 跳过（保留 771 基线并新增 7 项 A3.6-R1 定向回归：视图通知原子性 1 项、连接内修订下限/旧快照重放与跨连接重置 2 项、观察超时/迟到响应/在途刷新需求保留 2 项、主动推送过期租期与保存边界 2 项）；Host Release Rebuild（`-t:Rebuild`）成功，25 个既有 nullable 警告（Core 11、Host 14），0 错误，无新增警告。`RealRemoteWritesEnabled=false`；本轮未查询远程 CI，双机、网络同步与真实存档持久化仍未验收。上述测试/构建为本轮本地实际执行结果，未查询远程 CI。

## Core

| ID | 需求 | 状态 | 源码、测试证据及边界 |
|---|---|---|---|
| C01 | 独立核心 | 自动化已验证 | StardewGenetics.Core 独立项目；Production AssemblyBoundaryTests/RuntimeBoundaryTests。生产构建默认排除旧引擎。 |
| C02 | 物种与规则 | 部分实现 | Definitions/DefinitionRegistry、ReproductionRegistry、DevelopmentRules；注册冻结测试覆盖，扩展规则覆盖仍需核验。 |
| C03 | 染色体位点等位基因 | 自动化已验证 | Contracts、Definitions、Core/Data；ContractTests、ChromosomeSegregationTests、SparseLocusEditingTests。 |
| C04 | 基因型倍性校验 | 自动化已验证 | MaterialValidation、StructureAssessment；MaterialValidationTests、StructureAssessmentTests。 |
| C05 | 分离重组 | 自动化已验证 | ChromosomeSegregation、Recombination；ChromosomeSegregationTests、RecombinationTests。 |
| C06 | 配子及异常 | 自动化已验证 | GameteFusion、GametePermissions、DevelopmentRules；GameteFusionTests、SparseFusionTests。 |
| C07 | 融合与子代 | 自动化已验证 | GameteFusion、OffspringDevelopment、ReproductionPipeline；融合与发育测试覆盖。 |
| C08 | 存活萌发 | 自动化已验证 | DevelopmentRules、StructureAssessment；OffspringDevelopmentTests、DevelopmentRulesTests。 |
| C09 | 有性繁殖 | 部分实现 | ReproductionPipeline、JournaledReproduction；Core 测试覆盖计算流程，Host 全部原版入口尚未验收。 |
| C10 | 无性克隆 | 自动化已验证 | ReproductionPipeline/OffspringDevelopment 的克隆路径；相关繁殖测试覆盖，物种玩法接入另计。 |
| C11 | 自交杂交授粉 | 部分实现 | PollinationService、PollinationPreparation、FertilizationPreparation；Core 事务测试存在，Host 田间候选采集及实机仍待验收。 |
| C12 | 突变稳定性 | 自动化已验证 | MutationService、OffspringDevelopment；ExpressionTests、OffspringDevelopmentTests 覆盖核心判定。 |
| C13 | 显性性状 | 自动化已验证 | AlleleExpression、TraitExpression、PhenotypeService；AlleleExpressionTests、PhenotypeServiceTests。 |
| C14 | 基因互作 | 自动化已验证 | GeneInteractions、GeneticConditions、DosageTraits；GeneInteractionTests、ExpressionTests。 |
| C15 | 原子工程操作 | 自动化已验证 | Engineering OperationRegistry、JournaledOperations、Chromosome/Locus Editing；工程与随机隔离测试覆盖。 |
| C16 | 始祖初始群体 | 自动化已验证 | InitialMaterialFactory、FounderInventoryPlan；InitialMaterialFactoryTests、InitialPopulationTests、FlowerFounderSelectionTests。 |
| C17 | 家系世代亲本 | 自动化已验证 | LineageService、OffspringRegistration；LineageServiceTests、OffspringRegistrationTests。 |
| C18 | 历史来源 | 自动化已验证 | LifecycleService、BatchOrigin、GeneticHistory；LifecyclePersistenceTests、GeneticHistoryTests。 |
| C19 | 材料身份生命周期 | 自动化已验证 | GeneticMaterial、LifecycleService、MaterialBinding；LifecycleServiceTests、MaterialBindingTests。 |
| C20 | 拆分合并消耗 | 自动化已验证 | LifecycleService.Batches、MaterialMergeService；BatchJointPreparationTests、BatchLifecycleTests、BatchInventoryPlanTests 和 MaterialMergeTests 覆盖完整/部分合并、拆分、整批/部分消耗、数量投影及终态；第三批新增 Host 联合事务回归同属本地 569 项通过范围。 |
| C21 | 序列化恢复 | 部分实现 | CoreSaveState、ProtectedSaveLoader、TransactionCheckpoint；快照及恢复测试存在，完整 Host/真实存档恢复仍未验收。 |
| C22 | 确定性随机幂等 | 自动化已验证 | CalculationRandom、CalculationJournal、CommittedCalculations；CalculationRandomTests、CalculationJournalTests、CommittedCalculationsTests。 |
| C23 | 统一事务 | 部分实现 | CoreTransactions、JointInventoryTransaction；Core/Production 事务测试覆盖，Host 游戏实体全路径及崩溃边界仍待验收。 |
| C24 | 公共API | 部分实现 | IStardewGeneticsApi 与 Query/Registry/Operations/Resources/Events 已存在；API 标记 Alpha，稳定性及完整授权面未定。 |
| C25 | 内容注册 | 自动化已验证 | GeneticContentPack、DefinitionRegistry、ContentFingerprint；ContentPackLoaderTests、DefinitionRegistryTests。 |
| C26 | 事件权限契约 | 部分实现 | GeneticEvents、ReliableEventDelivery、事件策略入口及测试存在；完整 Host 订阅者生命周期和副作用确认待核验。 |
| C27 | 数据版本规则兼容 | 部分实现 | DefinitionFingerprint、RuleCompatibility、SchemaCompatibility；兼容性测试存在，正式迁移策略与历史版本覆盖未完成。 |
| C28 | 联机数据协议 | 部分实现 | 复用 GeneticHostProtocol 握手比较和 GeneticClientCache；A3.1/A3.2 Host 会话门禁及只读观察沿用。A3.3-A 接入 Host 受控授权、所属客机执行证据与 Host 独立验证（事务标识复用请求身份）；A3.3-B 补齐规范拆分请求意图、严格编解码、客机受控执行器、串行资源与保存门禁、重连结果查询、有界拒绝墓碑及不确定证据隔离；A3.3-B-R1 明确保存冻结、请求摘要绑定、Host 稳定属性验证与过期 Uncertain 隔离；A3.3-B-R2 修复网络就绪/本地业务门禁分离、冲突与迟到证据重传裁决、墓碑裁剪后隔离与跨进程单调时钟问题；最终定向修复以独立 `query` 封包语义将历史结果查询与事务申请分离，查询未命中不创建候选或授权。A3.4 扩展普通田间请求/授权/执行证据/查询封包及共享协调器字段账本，支持始祖登记、种植、收获、移除、地面拾取与明确销毁，保留请求摘要绑定、串行、墓碑、重连重传、隔离与只读查询。A3.4-R1 修复 `IssueField` 在 Host `ApplyHostField` 返回 `RecoveryRequired` 时未登记字段账本/隔离墓碑的问题，保留事务身份、摘要、行动者与驱动证据并参与查询/重复拒绝/保存未收敛检查。A3.5 在同一共享字段账本（`IRemoteManagedAuthorization`）和协调器上扩展 `storage.*`/`consume.*` 严格请求、授权、执行证据与查询语义，复用 A2 批次拆分/合并/消耗/销毁与 Host 权威观察；A3.5-R1 强化外层/内部操作一致性、容器槽位独立容量校验与协调器异常/补偿安全路径；Production Tests 754/754 通过，Host Release Rebuild 25 警告/0 错误。A3.6 软件层补充授权视图主动/重连/过期刷新与严格差量（Core/Physical/View 修订分离、增改删、基础修订/存档/运行时/作用域/会话校验、旧快照/乱序拒绝、失败有界完整快照回退、最小只读通知/刷新入口），跨业务 RequestId 唯一、结果 Operation 一致性、迟到状态防降级与 Rejected→Quarantined 隔离升级、重传限速保留和容量安全拒绝；A3.6-R1 修复视图通知状态提交顺序、同连接最高已接受修订下限与旧快照重放防护、在途观察有界超时重试/迟到响应隔离/在途刷新需求保留、主动推送租期与包长校验及客机只读视图上下文门禁；Production Tests 778/778 通过。真实远端库存/田间/容器/商店/出货/消耗写入仍关闭，双机实机与真实 NetFields/存档收敛仍缺。 |
| C29 | 性能及数据增长 | 未实现 | 未发现可作为验收依据的性能基准、长期存档增长或大规模材料压力测试。 |
| C30 | 仅授权测试存档重置 | 部分实现 | DataRecovery/ProtectedSaveLoader 提供恢复及授权重建边界；测试覆盖存在，真实测试档授权流程仍需 Host 验收。 |

## Host

| ID | 需求 | 状态 | 源码、测试证据及边界 |
|---|---|---|---|
| H01 | SMAPI生命周期 | 部分实现 | ModEntry 注册启动、保存、加载、返回标题等事件；完整生命周期与多屏/异常路径需实机验收。 |
| H02 | Core存档会话 | 部分实现 | HostSaveSession、HostSaveLifecycle；HostSaveSessionTests/HostSaveLifecycleTests，真实存档加载仍待验收。 |
| H03 | 内容加载 | 部分实现 | SmapiContentDiscovery、SmapiContainerDiscovery、StartupApi；需核对实际内容包及第三方加载场景。 |
| H04 | 日志 | 已实现 | SmapiGeneticsLogger、Core GeneticsLogger；生产代码有明确日志适配。日志级别及异常场景仍可补充验收。 |
| H05 | 映射 | 部分实现 | SpeciesBindings、SmapiContentDiscovery、SmapiMaterialBinding；当前支持显式映射，覆盖面需逐物种核对。 |
| H06 | Item绑定 | 部分实现 | SmapiMaterialBinding、MaterialBinding、SmapiGeneticItemFactory；实际物品类型与所有入口仍需验收。 |
| H07 | Crop绑定 | 部分实现 | SmapiPlantBinding、CropBindingGuard、HostCropInventoryObservation；主要普通作物路径已接入，异常实体场景待验收。 |
| H08 | 持久化 | 部分实现 | HostCheckpointStorage、HostSaveSession、CoreSaveState；文件/检查点测试存在，真实游戏存档边界未验收。 |
| H09 | 必要恢复 | 部分实现 | SaveLoaded 已接入受限单事务及多事务补偿，内存补偿后保留日志并冻结新遗传事务，等待保存及重载。SaveLoaded 已接入多事务最终联合确认：完整 Core 回执、最终库存边界、全部历史 Crop 边界及无残留标记同时匹配才清理日志；回滚截断后的已提交前缀复用此入口，证明不足仍保留。确认回调后复核完整日志及 Core 检查点。新日志仅在首笔为收获时保留精确前态检查点，已提交前缀的历史实体可只读查询；旧日志缺少该前态时仍拒绝推断。最终日志确认允许已提交且事件、地址和单槽库存计划一致的纯背包始祖登记，不误要求 Crop 证明；已提交的工具破坏/死亡移除根据一致的 Core 事件、库存计划、终态材料和真实空地块完成最终确认；不因此授权重建已删除 Crop。其他无实体证明的操作仍拒绝确认。成熟/授粉/受精等已知 Core-only 回执允许跨联合事务修订间隔，保存或后续联合事务前登记精确后继检查点指纹，未知修订仍拒绝；历史收获使用实际前态。单笔和多笔最终确认共用地块检查，允许同一存活绑定植株的正常生长及再生倒计时，成熟周期须与最终 Core 回执一致；回滚仍要求原有精确快照。完整最终存档允许同一主机背包的材料换位和旧槽位复用，逐材料核对最终数量、终态和当前绑定，田间仍按精确地址核验；未证明的跨容器转移、拆分和堆叠不适用。正常 Saving/Saved 配对在清理前须通过前后实体检查及真实主存档的检查点、本次唯一标记读取验证；未证明或恢复冻结时继续保留日志。日志大载荷改为独立压缩的不可变内容寻址快照，主日志仅保存引用和事务状态，避免状态更新重写历史 Core 快照；需用时校验原文指纹并恢复原文，最终确认后回收，旧内联格式仍可读。完成历史超过轻量内联阈值后，历史元数据改为带指纹连续性的独立追加归档，主日志只保留已授权前缀游标和当前事务；中断追加不改变旧游标，截断先提交游标再处理未引用尾部。会话复用只读历史前缀的解析结果，仍逐次读取授权字节并验证摘要，追加仅解析新帧，身份比对不重序列化历史。移除固定 1024 笔事务配额；库存与地块历史边界采用紧凑区间及求交，保留精确、冲突及部分应用判定，仅日志格式无法表示下一归档前缀时在实体事务前拒绝，不冻结正常保存；长候选跨修订采用有界完整基准字节差分，仅在显著减少压缩体积时启用；原文指纹、长度和完整基准均须校验，既有内联及完整压缩格式仍可读。综合历史分析复用同一检查点及日志视图，地址观察回调后重新核验日志身份与已保存边界，后续候选逐笔顺序解码及恢复，不重复读取已验证前缀；中间候选失败不返回部分授权。单次日志读取、检查点解码、历史集合及修订索引已复用，消除重复回执排序；Core Tests #1883 通过，实际游戏大规模性能仍待验收。未覆盖实体补偿及综合实机验收仍待处理。 |
| H10 | 统一联合事务 | 部分实现 | `HostJointTransactionExecutor`、`HostTransactionExecutionGate`、`HostSlotMutationBatch` 共用执行门禁与补偿基础；种植、植株移除及收获现在统一复用 `HostJointInventoryAdapter` 的库存应用状态机。`HostHarvestInventoryAdapter` 收敛为收获专用物理扫描/守卫与提交后 Crop 标记清理委托，不再复制 Applying/Applied 日志转换、计划比对、投影复核及故障隔离逻辑。 背包、容器堆叠/拆分及遗传消耗的 `SmapiJointPlayerInventory` 亦委托同一通用适配器，保留 Applying 前精确槽位预检及物理写入后候选投影确认。共享适配器补充预检及 Applying 前后顺序断言；精确槽位替换在执行/逆序补偿时核对原实体、数量及指纹，未知前后态拒绝覆盖，并补充状态漂移、结算载荷及失败补偿回归测试；第三批相关模拟物理库存、事务中断及补偿回归已通过本地 Production Tests，Host 构建通过。Core 提交后日志完成中断的恢复边界已有自动化验证；各业务 Factory 的实体证明、真实 Crop 变更及全路径崩溃边界仍待验收。 |
| H11 | API | 部分实现 | IGeneticsHostApi、StartupApi 存在；A3.6 增加客机只读授权视图快照、只读刷新入口与变化通知（不授予写入）；公开给其他 Mod 的稳定契约与权限边界仍为 Alpha。 |
| H12 | 联机通信 | 部分实现 | SmapiNetworkAdapter 接入定向消息和 peer 生命周期；HostNetworkSession/Client 实现握手、来源验证、会话/连接代际、有界请求与只读探测回执。A3.3-A 新增 authorization/execution 封包、载荷哈希去重及 Committed/Pending/Quarantined 回执；A3.3-B 新增 inventory.split 意图封包、严格 RemoteSplitRequest 校验、执行不确定 Indeterminate 状态、连接内回复缓存与重连后结果查询、客机跨重连执行去重及 Host 拆分处理链 fail-closed 接线；A3.3-B-R1 将规范化 RemoteSplitRequest 的 SHA-256 摘要绑定到 Actor/RequestId/TransactionId，重连或连接缓存清空、终态裁剪后不同内容仍拒绝；A3.3-B-R2 分离通信/证据接收与本地业务/新授权门禁，冲突及迟到的 Uncertain 证据交由协调器隔离，客机在同一 Host 会话合法重新认证后有界重传未确认执行证据，客机本地单调时钟窗口不比较 Host 绝对时钟；最终定向修复新增独立 `query` 封包 Kind，查询经传输层与业务入口显式保留历史查询语义，未命中不准备 Core 候选/不签发授权，重连和业务门禁关闭时合法查询仍返回当前裁决状态。A3.4 增加普通田间操作封包路由、授权/执行载荷严格解码与字段请求去重/查询语义，生产链受 `RealRemoteWritesEnabled=false` 门禁保护。A3.4-R1 恢复失败隔离登记复用既有账本；A3.5 增加 `storage.*`/`consume.*` 请求/授权/执行证据/查询封包路由与客机有界去重，生产 `RealRemoteWritesEnabled=false` 下新请求返回 Unavailable、查询只读阻塞世界（不写）。A3.6 增加授权视图严格差量/有界完整快照回退、主动与重连/过期刷新、跨业务 RequestId 冲突拒绝、结果 Operation 校验与终态防降级、旧会话错误失效、重传证据限速保留；A3.6-R1 修复视图通知原子性、连接内修订下限防重放、在途观察超时重试/迟到响应隔离与主动推送租期/长度门禁；真实双机仍待验收，生产写入门禁保持关闭。 |
| H13 | 主机权威同步 | 部分实现 | A3.2 只读观察与本玩家授权视图入口已接入；A3.3-A/B 已接入 Host 生成候选与规范拆分授权、所属客机受控执行、Host 独立观察验证后提交 Core 的最小闭环（规范拆分），并加入串行槽位/材料占用、过期不凭超时拒绝、冲突证据隔离、有界终态墓碑、非所属玩家回执隔离、规范化请求摘要绑定、Host 独立稳定属性继承验证与非所属/保存前外部事务门禁；A3.3-B-R1 修正保存边界：SMAPI Saving 不可取消原版保存，不抛异常伪造禁止，存在未收敛远端事务时挂起并冻结 Host 会话直到重载，过期 Uncertain 优先隔离；A3.3-B-R2 将在途远端事务的本地业务门禁与既有证据接收/提交门禁分离，冲突证据由网络层转交协调器，拒绝事务墓碑裁剪后仍可升级隔离并进入保存边界识别，跨进程租期改由主客机各自本地单调时钟约束；最终定向修复严格隔离新事务申请与历史结果查询，查询命中仅返回当前真实裁决（Active/Executed/Pending 归一为 Pending，不返回授权载荷），查询未命中仅拒绝且不进入观察、Core 候选准备或授权签发，重连清空连接缓存及业务门禁关闭不改变查询语义也不恢复写入权限。A3.4 在统一协调器上增加普通田间 Host 候选/授权、客机受控自身库存执行、Host 田间变更驱动、独立前后态验证及物理-only 地面拾取（不造虚假 Core 事务）；混合变更无法证明补偿时进入隔离。真实远端库存/田间写入仍关闭；真实 NetFields 权威同步、远端背包与田间保存落盘证明及双机实机未完成；既有主机 A1/A2 不变。未装 Mod、分屏和未支持的原版/第三方路径不视为安全。A3.4-R1 将授权前 `RecoveryRequired` 登记到既有字段隔离账本；A3.5 在共享协调器账本上增加 Host 权威的容器/商店/出货/消耗裁决状态机，Host 独立观察、可证明补偿与隔离/保存冻结沿用同一机制；生产容器/商店/出货/消耗自适应使用阻塞式世界保持拒绝。A3.6 在客户端按 Core/Physical/View 分离修订应用严格差量，拒绝旧快照、乱序/错误基础修订、跨会话/跨存档/错误运行时与非法载荷，失败时清除无效缓存并触发有界完整快照刷新；事务终态/实际观察变化/重连/库存变化触发必要刷新，客户端与 Host API 提供最小只读通知与刷新入口，视图仅作只读投影不修改实际库存；A3.6-R1 进一步要求通知前完整提交缓存/视图/修订/有效期/刷新状态、缓存失效保留同连接修订下限拒绝旧快照重放、在途观察有界超时并在当前连接内重试且隔离迟到响应、Host 主动推送前核验连接租期与包长限制、客机只读视图入口核验有效游戏上下文/玩家身份/保存状态/屏幕与 Host 连接。 |
| H14 | 种子始祖 | 部分实现 | SmapiFounderBootstrap、HostFounderCandidateSelection；当前入口限明确映射的玩家库存种子。A3.4 增加客机映射普通种子始祖登记意图：Host 复核真实玩家槽位/映射/指纹并确定性生成身份与 Core 候选，所属客机仅在受控授权下写入绑定、不改变数量与稳定属性，Host 独立观察验证后提交；重复/替换/未映射拒绝已自动化验证，真实双机仍待验收。 |
| H15 | 产物始祖 | 部分实现 | 收获材料准备及绑定路径存在；所有普通/特殊产物始祖入口尚未闭合。 |
| H16 | 现有植株 | 部分实现 | 现有 Crop 绑定/观察与恢复基础存在；旧档全地图植株补登记覆盖未证实。 |
| H17 | 初始花色匹配 | 部分实现 | FlowerFounderSelection、SmapiFlowerColorHook；花色匹配测试存在，全部原版花朵/旧档场景待验收。 |
| H18 | 田间种植 | 部分实现 | SmapiPlantingInputHook、SmapiVanillaPlantingAdapter、SmapiPlantingTransaction；仅接管明确映射普通种子入口。A3.4 增加客机种植意图：Host 核对行动者/地图/地块/映射/Core 材料并复用 PlantingPreparation，Host 权威地块创建/绑定与客机受控种子扣减、独立验证后提交；单/多粒、非空或失效地块、竞争、实体失败与 Core 提交失败隔离已自动化验证；真实写入门禁关闭。 |
| H19 | 生长性状 | 部分实现 | SmapiGrowthHook、SmapiGrowthBaseline、Core Effect projection；具体效果与全部作物实机覆盖待验收。 |
| H20 | 成熟 | 部分实现 | SmapiMaturityHook、SmapiMaturityTransaction；成熟周期提交与实体标记存在；每日授粉前补登记首次及再生成熟，依据成熟与再生收获回执修订顺序推进，已提交成熟仅补写标记，异常收获证据拒绝推进。Core Tests #1890 通过；Host 接线仍待完整游戏构建及综合实机验证。 |
| H21 | 成熟突变 | 部分实现 | Core MutationService + SmapiMaturityTransaction/HarvestCropMutationRecovery；自动化测试存在，实机尚未验收。 |
| H22 | 自然授粉候选 | 部分实现 | SmapiDailyPollination、SmapiPollinationCandidates；日更新候选采集存在，空间/环境与物种范围待核验。 |
| H23 | 授粉受精 | 部分实现 | PollinationService、PollinationPreparation、PollinationFertilizationPreparation；Core 事务与 Host 调度存在，联机/实机未验收。 |
| H24 | 收获子代种子 | 部分实现 | PollinationOffspringReceipt/Registration 与收获联合事务接入，合法受精结果仅生成唯一周期子代并保留家系及世代，实际种子映射允许与植株对象标识不同；主机 Grab/镰刀统一交付真实遗传掉落。每日与直接成熟收获共用授粉/受精周期处理，未处理周期补判，已提交结果不重抽；损坏或未结束结果拒绝收获。A3.4 远端收获复用同一周期/子代交付逻辑，已形成子代按 Host 授权地面交付并自动化验证；真实双机、完整构建及综合实机验收仍待完成。 |
| H25 | 普通产物遗传 | 部分实现 | SmapiHarvestTransaction、HostHarvestInventoryAdapter；普通产物准备与身份绑定存在，全部产物路径未覆盖。 |
| H26 | 多产量 | 部分实现 | Core HarvestPreparation/HarvestMultiOutputPreparation 支持多输出计划；Host 入口明确限制，不能视为全路径支持。 |
| H27 | 收获花色 | 部分实现 | HarvestFlowerColorPlanning、SmapiFlowerColorHook 已接入实际主机收获，包括多产物与地面交付；子代不继承花朵颜色实体属性。实际收获花朵全路径待自动化、完整构建及实机验收。 |
| H28 | 再生 | 部分实现 | Harvest事务和Crop状态变更基础存在；跨周期/故障恢复及实机闭环待验收。 |
| H29 | 非再生移除 | 部分实现 | SmapiHarvestTransaction 与非再生生命周期同步路径存在；完整实体删除与Core结束状态待验收。 |
| H30 | 工具破坏 | 部分实现 | SmapiPlantRemovalHook/Transaction、PlantRemovalProof；已接入可确认破坏入口，工具覆盖范围待实机核验。 |
| H31 | 季节死亡及其他移除 | 部分实现 | 独立生物状态默认 Unknown；单个活跃个体死亡登记保留材料身份、数量及绑定，死亡事务按材料身份幂等，明确生物状态禁止普通批次合并/拆分。每日成熟与授粉前观察原版枯死 Crop；死亡移除必要时在同一联合事务补登记死亡，其他移除保留已有生物状态。死亡个体拒绝遗传修改、成熟、授粉、受精及收获。Core Tests #1897 通过；Host 完整构建、实际实体恢复及其他原版特殊入口兼容仍待综合验收。主动功能扩展结束，仅修复验证发现的缺陷。 |
| H32 | 特殊副产物 | 部分实现 | 小麦干草（40%）及纤维混合种子（10%）按原版抽样顺序创建未绑定 Item 型 Debris，不占背包槽、不生成 Core 材料；与遗传产物和 Crop 共用精确物理批次及逆序补偿。普通地面输出以收获周期及位置生成仅日志使用的交付证据，与 Crop 前态一并持久化；最终确认仍需真实主存档标记，不要求原版临时掉落跨存档存在。旧版普通背包输出证据继续兼容；未保存普通地面输出仅在旧检查点、完整联合前态和已加载空地图均明确时允许现有日志截断，不重建或猜测普通物品；未知尾链继续隔离。向日葵按原版首件花朵收获；原版额外随机种子不作为普通物品或额外花朵发放，复用已确认田间授粉周期规则，仅交付已形成且具合法种子映射的唯一遗传子代（未成种为零）。普通/强制镰刀与 Grab 共用同一遗传及物理事务。当前 A1 主机普通田间收获实现范围已接入，仍待完整游戏构建及实机验收。A3.4 增加客机 Grab/镰刀/强制镰刀收获意图与 Host 候选/授权链路：Grab 首件客机背包受控创建、额外主产物/子代/普通副产物 Host 地面交付、满包/多产量/花色/再生/授粉子代/普通副产物及物理失败隔离已自动化验证；真实写入门禁关闭。 |
| H33 | 镰刀等收获 | 部分实现 | Harmony 传递原版强制镰刀参数；Host 在实际镰刀工具、受支持作物及完整预检条件下普通/强制镰刀收获按原版路径将遗传主产物及已形成授粉子代交付真实 Item 型 Debris，不要求主产物空背包槽；普通副产物亦改为原版地面路径；Grab 首件背包、额外遗传主产物及授粉子代地面交付。收获 Core 准备调用使用内容映射命名空间 stardew 而非物理库存适配器 stardew.inventory；新增地面产物最终确认测试，覆盖拾取、省略及拒绝未知缺失。预检证据区分 Grab、原版镰刀与已授权强制镰刀，重新验证时不得改变调用路径；两种镰刀均跳过 Grab 幸运翻倍抽样，新增路由与抽样测试。已加载地图中携带绑定的 Item 型 Debris 纳入联合只读扫描，以地图及材料身份生成稳定地址；复用数量、映射、指纹及重复材料检查。原版 Debris 不随主存档序列化，无同一保存省略证明时，含临时地面槽位的快照不得用于最终日志确认；已实现 Item 型 Debris 精确空槽写入和撤销适配（已接入镰刀收获生成）；原版 Debris.collect 已接入主机遗传物品全量拾取，转移同一实体、重新扫描确认，失败逆序补偿且不重复登记材料；原版 updateChunks 明确返回移除且仍持有绑定 Item 时，使用统一联合事务精确移除并将材料记为 core.destroyed，最终确认核验材料终态和地面缺失；不根据扫描缺失推定销毁。A3.4 增加客机地面全量拾取受控授权（Guest 仅接收同身份物品到自身槽位、Host 移除权威地面实体并独立验证，物理-only 不造虚假 Core 事务）与明确销毁请求（必须有真实地面观察，未知缺失拒绝）；同一掉落竞争与保存冻结已自动化验证，真实写入门禁关闭。已提交的精确地面销毁回执可与主机背包换位共同参与最终库存确认；普通临时地面材料的身份/数量省略证明与同一 Core 检查点随主存档暂存；运行会话保持活跃，加载确认实际缺失后在独立候选中确定性结束生命周期；最终提交确认支持该证明与主机背包换位，不授权历史回滚。重要物品与其他未知清理入口、复杂未保存尾链仍待处理。不要求跨存档重建原版未序列化的 Debris，满包镰刀遗传产物已支持，普通副产物也不占用背包容量，尚待自动化、完整游戏构建及实机验收。 |
| H34 | 祝尼魔 | 部分实现 | 收获适配器接收 JunimoHarvester 参数；实际祝尼魔收获路径与归属需实机确认。 |
| H35 | 花盆 | 未实现 | 未发现花盆种植/成熟/收获生命周期的专用适配与验收证据。 |
| H36 | 制种机克隆 | 未实现 | 新 Core/Host 未发现已接入原版种子制造机的生产事务；旧版实现不计入。 |
| H37 | 蘑菇无性繁殖 | 未实现 | 无菌类物种专用克隆与游戏产物接入证据；旧版种子制造机方案不计入。 |
| H38 | 果树及可种采集物扩展接口 | 部分实现 | Core 物种/内容注册与 Host 映射可扩展；果树/采集物专用生命周期未实现。 |
| H39 | 背包扫描 | 部分实现 | SmapiInventoryScanner、FounderBootstrap；仅主机玩家背包登记/观察路径，完整库存一致性待验收。 |
| H40 | 地图作物扫描 | 部分实现 | SmapiCropInventoryScanner、SmapiJointCropHistory；仅已加载/受支持地图实体，不构成全世界扫描证明。 |
| H41 | 箱子容器 | 部分实现 | 联合库存观察纳入持久地图及建筑内部普通/大箱子和主机迷你出货箱；地址区分普通与出货箱，按地图唯一名称、瓦片及槽号核验。原版 ItemGrabMenu 主机持锁下支持全量、右键单件/Shift+右键半批转移，Shift+左键显式同基因型合并及按容量部分转入；复用统一批次事务、精确物理转移、库存投影和逆序补偿。普通箱子部分转移/合并的模拟库存联合事务回归已通过，Host 构建通过；未覆盖共享箱、冰箱、客机及第三方/自动化容器，实机待验收。A3.5-A 以纯逻辑协议/服务/执行器覆盖所属客机背包与普通/大箱子之间的整批、部分拆分及显式合并、访问/互斥锁/位置/材料身份与数量校验、竞争及隔离补偿（38 项存储测试含此路径与容器独立槽位容量）；远端游标 `Farmer.CursorSlotItem` 不在主机可观察同步背包中，保持拒绝；生产远端容器自适应因无法证明原版互斥锁/访问权与物理同步权威而使用阻塞世界，`RealRemoteWritesEnabled=false`。 |
| H42 | 转移 | 部分实现 | 主机背包/游标、地面掉落、普通/大箱子、迷你/主出货箱、原版常规货币商店真实库存支持已授权材料全量转移（原身份）及明确部分转移（Core 拆分）；普通箱子显式合并按实际数量兑现。回购、转售、出货撤回保持材料身份，不重新登记始祖，不自动合堆。规范持久槽位纳入最终保存对账，纯批次未保存后缀按真实旧检查点、材料身份、数量、当前有效持久地址核验；不授权跨容器历史实体重建。跨玩家网络赠送及客机操作需 H12/H13 主机权威传输阶段，原版克隆式玩家礼物入口目前拒绝绑定材料；集中回归已将背包拆分、普通箱子部分合并及未保存后缀的历史验证接入真实联合事务协调器（模拟物理库存）；上述回归已通过本地 Production Tests，Host 构建通过；实际游戏入口操作仍待实机验收。A3.5-A/B 在共享协调器账本上实现背包↔普通/大箱子、主/迷你出货箱、商店回购/次日转售库存及消耗路径的纯逻辑转移与金额/数量守恒校验，覆盖整批/部分拆分/显式合并、并发竞争、重复请求与断线/过期证据；生产远端容器/商店/出货路径仍因原版访问权、经济副作用权威与同步未证明而阻塞。 |
| H43 | 同基因型堆叠 | 部分实现 | Core GeneticEquivalence/MaterialMergeService 已实现；LifecycleService 与 BatchInventoryPlan 增加按实际转入量的部分合并，保留剩余来源身份、记录实际来源贡献；Core Tests #1917 及 Full Game Build #912 通过；本次补齐部分合并联合候选准备及主机已占用遗传槽原位数量、身份写入（复用精确逆序补偿），相关自动化回归已通过，Host 构建通过。主机原版 InventoryPage 左键显式完整/部分合并已接入联合事务；原版自动合堆及未授权右键拆分拒绝遗传物品，合并核对原版兼容性、类型、品质、花色及非遗传 ModData。游标加入联合库存观察与精确槽位写入；已提交规范批次计划复用最终材料身份对账与保存确认，游标须归还真实背包槽；未保存纯库存批次后缀可从有效存档核验原材料并确认边界（见 H45）。实机待验收；主机普通/大箱子 Shift+左键复用同一规则和精确槽位写入；来源剩余数量仍按 Core 规则保留，客机及其他特殊菜单待后续权威适配。A3.5-A 软件层复用 `BatchJointPreparation`/Core 合并语义验证客机背包与箱子显式合并（稳定属性一致、部分/整批、来源剩余身份保留），生产远端执行仍阻塞关闭。 |
| H44 | 混合家系 | 自动化已验证 | Core MaterialMergeService 支持混合来源语义；主机显式合并使用 SameGenotype 并由 Core 记录混合家系及实际来源贡献，自动合并仍禁用。MaterialMergeTests、BatchLifecycleTests、BatchJointPreparationTests 已通过；Host 构建通过，实际游戏显式合并仍待实机验收。 |
| H45 | 拆分数量 | 自动化已验证 | Core LifecycleService 支持批次拆分；Host 明确槽位拆分执行入口复用联合事务，精确识别规范拆分计划并通过原物品 getOne 复制独立拆分产物，校验品质、花色及非遗传 ModData、重新绑定新材料身份；规范计划识别测试已通过。原版主机 InventoryPage 与普通/大箱子菜单右键单个、Shift+右键半批拆分，商店及出货按原版实际选择数量复用同一拆分执行器；整批换位保留原物品，保存前归还游标，已提交批次复用最终材料对账及确认。仅含规范批次/始祖登记的未保存后缀，按真实加载检查点、首次涉及材料身份及原数量、实际主机背包及已支持持久库存槽和无残留 Crop 标记进行双重核验；复用现有日志边界确认，不要求重现游标位置，不重建物品；已保存前缀仍须通过独立最终确认。异常关闭菜单优先归还游标；无法精确补偿则阻止新的遗传事务。混合其他业务的未保存后缀仍沿用既有联合恢复门禁，不放宽未知状态。规范拆分、数量守恒及模拟物理库存的联合事务回归已通过，Host 构建通过；当前主机支持范围内的实机操作、保存重载及异常恢复仍待验收，客机和特殊容器不在本项已验证范围。A3.5-A/B/C 软件层在共享协调器上覆盖客机背包↔容器、出货、商店库存及部分消耗的规范拆分与数量守恒（纯逻辑/内存替身），生产远端路径仍阻塞关闭。 |
| H46 | 出售赠礼丢弃消耗 | 部分实现 | Core 明确数量消耗及终止历史；Host 主机背包垃圾桶/Delete、普通手持食用、普通 NPC 接受礼物已接入。常规货币商店出售时按实际去向转移至唯一回购或真实次日库存，无回购/转售才终止；金钱、材料物理操作及商品行共用补偿。买回与次日购买从真实库存兑现，展示代理不作为第二份材料；每日商店迁移禁止遗传材料被原版 Name/Quality 合并，持续保留实际材料。主出货箱快捷/菜单出货与最后一件撤回、迷你出货箱放入/取出保留材料；快捷入口 NetInt 坐标读取已改用 Value（5747cc2），已确认当前源码本地 Host 构建通过；原版夜间结算开始前按确切数量联合终止并置换等量未绑定结算载荷，原版负责收益、统计及出货回调。临时回购结束后终止未买回材料，未结算临时库存不得用于保存确认。规范库存历史及金钱/槽位联合补偿、连续出售、部分购买、临时回购到期和主/迷你出货结算的联合事务与保存边界回归（模拟物理库存）已通过本地 Production Tests；Host 构建通过。普通路径仍待实机验收；特殊订单/任务直接交付、加工、客机及第三方入口按后续范围核查。A3.5-B/C 软件层以 Host 权威报价/世界抽象复用商店临时回购、真实次日转售库存、主/迷你出货箱与共享/独立钱包，以及食用/普通 NPC 赠礼/丢弃/明确销毁路径；覆盖金额与材料数量守恒、重复扣款/退款/副作用幂等、菜单关闭/断线/夜间结算边界及原版副作用只兑现一次（纯逻辑替身）。不新增并行金币/钱包/商店系统；生产远端经济副作用与菜单/钱包同步权威未证明，保持阻塞拒绝与门禁关闭。 |
| H47 | 加工自动化 | 未实现 | 未发现原版加工机及 Automate 等自动化模组的遗传消耗/产物适配。 |
| H48 | 满包原版行为 | 部分实现 | Grab 仅要求首件遗传主产物独立空背包槽，容量不足在 Core 候选准备及联合事务前拒绝并提示；额外遗传主产物、授粉子代、普通副产物均预留地面交付，镰刀全部产物不要求空背包槽。已接入地面精确写入、主机拾取、明确自然销毁及普通临时掉落保存省略处理。普通副产物保持原版未绑定拾取与存续，遗传拾取暂不合并；特殊转移、未知未保存尾链及普通物品堆叠尚未完整覆盖。不持久化或重建普通地面掉落实体，待综合验收。A3.5-A/B/C 软件层补充满包/目标占用拒绝、背包↔箱子/出货/商店槽位容量与部分数量校验；纯物理地面丢弃保持材料 active 且不造虚假 Core 事务，不确定执行进入隔离/保存冻结。 |
| H49 | 其他模组默认作物 | 部分实现 | ContentPack/物种注册与 Host 内容发现基础存在；自动为未知第三方作物安全赋默认规则尚未证实。 |
| H50 | 综合生命周期验收 | 未实现 | 综合实机验收尚未完成；不得由单元测试或独立构建替代。 |

## A3 多人联机专项源码核查

A3.1 在 `a2c485dc` 专项审查基线后接入通信门禁；以下为 C28/H12/H13 子能力证据，不新增需求编号。在 A3.1 提交 `484c04e` 后，用户反馈本地 Production Tests 585/585 通过（含原 569 项及新增 16 项，0 失败、0 跳过，生成 15 警告）；Host 的内部 SMAPI API 引用错误在 `2c337bb` 修正（Game1.version）；用户反馈修正后 Host Release Build 成功，25 警告、0 错误，耗时 2.6 秒。修复未修改 Core 或专项测试。自动化和构建门禁通过，真实双机仍待验收。

| 核查项 | 状态 | 源码及验证边界 |
|---|---|---|
| 协议握手及请求检查 | 自动化已验证（纯逻辑） | 原 Core 协议回归保留；A3.1 HostNetworkWire/Session 复用握手比较，校验实际来源、Actor、版本、共享游戏身份、RuntimeRevision、随机会话/连接、租期、请求 ID、字段及白名单。新增专项测试通过，真实 SMAPI 传输及运行时指纹仍待实机核对。 |
| 客户端缓存与差量 | 自动化已验证（纯逻辑） | 原 Core 缓存/差量回归保留；A3.2 在探测后请求当前玩家只读背包视图并复用 GeneticClientCache 完整替换、旧连接/重连清除；A3.6 接入严格差量、主动/重连/过期刷新、失败有界完整快照回退与只读通知/刷新入口；无实际 UI/Base，真实双机时序仍待实机验收。 |
| Host 消息发送与接收 | 已实现（构建通过） | ModEntry 注册 SmapiNetworkAdapter；SMAPI ModMessageReceived、PeerConnected、PeerDisconnected、UpdateTicked，主客机定向发送及只读 probe；A3.3-B 接入 authorization/execution/inventory.split 封包与 Host/客机 fail-closed 处理链；Host Release Build 25 警告/0 错误；真实定向消息及双机行为待验收。 |
| 身份与权限 | 部分实现 | A3.1 核验真实发送者；A3.2 按该 ID 解析唯一在线远端 Farmer、当前地点、原版游戏存档及其真实背包，观察时再核验引用；A3.3-B 仅允许所属客机在本机真实 Farmer.Items 执行 Host 授权规范拆分，执行器生产接线仍受关闭写入门禁保护；不授予通用物理写权限。 |
| 客机材料及库存请求 | 部分实现 | 保留 protocol.probe/inventory.observe 只读请求；A3.3-B 新增 inventory.split 意图请求（仅槽位、数量与预期前态约束），Host 生成 Core 候选、输出材料身份与授权；生产 `RealRemoteWritesEnabled=false` 时拆分请求返回 Unavailable 且客机执行器缺失，不产生授权或写入；未覆盖原版/第三方及未装 Mod 路径仍须实机核查。 |
| 材料身份与数量同步 | 部分实现 | `MaterialBindingCodec`、`InventoryScan`、`GeneticInventoryValidation` 核验绑定与已观察槽位；`SmapiJointInventoryScanner.Scan` 只观察传入主机玩家及指定容器/地图；`InventoryRevisionTracker` 用于 A3.2 远端观察链；A3.3-B 复用 `PhysicalInventoryGuard` 与 `InventoryTransactionValidation` 校验前后态与数量守恒，物理指纹使用确定性内容/排序 ModData 哈希而非进程内引用身份。真实远端写入关闭，局部扫描不能证明全局唯一或缺失即销毁。 |
| 联合事务与多人协调 | 部分实现 | `HostJointTransactionExecutor`、`HostJointInventoryAdapter`、`HostTransactionExecutionGate` 与 `JointInventoryTransaction` 已用于主机业务；A3.3-B 远端协调器保持简单全局串行并校验槽位/材料占用，独立观察后经同一 Core 事务存储提交，不直接写主机侧远端 Farmer.Items；主机本地/自动事务由 `HostSaveSession` 外部门禁避让在途远端事务；A3.3-B-R2 区分通信/证据接收、本地业务发起、新远端授权与既有候选提交门禁，在途事务期间仍接受所属客机合法证据并在会话允许时提交既有候选。 |
| 重复请求及幂等 | 部分实现 | 原 Core 事务回执去重保留；A3.1/A3.2 连接内探测/观察去重；A3.3-B 拆分请求按请求标识及载荷哈希去重并缓存回执，客机执行结果跨重连保留有界去重；A3.3-B-R1 在 Host 事务层绑定规范化请求 SHA-256 摘要，同一 RequestId 仅当行动者/请求/事务/内容摘要全同才复用（被拒或终态后不同内容仍拒绝），终态裁剪用保留摘要的有界墓碑保持幂等与拒绝，非所属玩家不能借 Core 回执查询他人结果；A3.3-B-R2 移除执行证据传输层冲突丢弃，相同证据幂等、不同证据交协调器裁决，已完成拆分请求缓存回执重新查询当前裁决，墓碑裁剪后迟到 Applied/Uncertain 保持隔离且幂等；最终定向修复以 `query` Kind 与申请封包可核验区分，历史查询严格校验行动者/请求摘要并复用协调器 Lookup，未命中不创建候选或授权。 |
| 断线、重连、过期请求 | 部分实现 | 对端断开/失去可信观察移除队列与连接；A3.3-B 租期到期/断线/保存只进入待确认，不凭固定超时拒绝；迟到同步可由 Host 独立观察验证提交，迟到消息不重开终态；合法所属客机重连后可按原请求查询既有终态结果；A3.3-B-R2 允许同一 Host 会话内合法重新认证后按当前连接代际重传有界未确认执行证据（包括过期 Uncertain），不重新执行/签发授权；旧连接与旧 Host 会话缓存不迁移；客机本地单调时钟维护连接窗口，主机仍用自身时钟权威判定；真实重连仍待实机验收；最终定向修复保证历史结果查询使用独立查询语义，连接缓存清空后仍按当前裁决返回 Pending/Committed/Rejected/Quarantined 且不生成候选。 |
| 同材料/同容器竞争 | 部分实现 | 既有主机串行执行及槽位/指纹前态验证；`SmapiContainerDiscovery.MoveChest` 验证本地主机菜单和 mutex 持锁。A3.3-B 远端授权占用目标槽位与材料绑定、未终态期间拒绝并发授权并注册 HostSaveSession 外部串行门禁阻止本地/自动事务推进 Core 修订；跨玩家共享锁、真实远端库存及共享/独立钱包容器唯一地址、冲突结果仍缺。 |
| 保存、加载及联机恢复 | 部分实现 | `HostSaveSession/HostSaveLifecycle` 的保存/恢复门禁、现有联合日志及检查点有测试；A3.3-B-R1 明确 SMAPI Saving 无取消接口，保存开始时先挂起网络、保留已收到证据并将未终态事务挂起为待确认；存在未收敛（含隔离）远端事务时冻结 Host 会话且不暂存新检查点直到重载，保存窗口不签发/提交/推进租期或复核；A3.3-B-R2 冻结/隔离期间可安全收集既有事务证据但不恢复授权或提交，墓碑迟到证据升级的隔离同样进入 `HasUnresolvedTransaction`；A3.6 复核 SaveLoaded/Saving/Saved/ReturnedToTitle/PeerDisconnected 接线，保存挂起清空排队业务请求与连接视图、保留协调器在途证据，Saved 不解除重载冻结，旧会话缓存与授权不迁移至新存档会话；该冻结不能取消已经开始的游戏保存，远端物理写入与主机 Core 检查点/真实存档落盘一致性仍无证明，真实写入门禁保持关闭。 |
| SMAPI Multiplayer API 接入 | 已实现（构建通过） | 使用 SMAPI 原生 Multiplayer API；先核验 ModID/消息类型/实际 peer 再读取受限内部 JSON；分屏拒绝；Host Release Build 25 警告/0 错误；SMAPI 外层反序列化及真实消息仍待实机验证。 |
| 双机/分屏实机 | 实机待验收 | A3.1 仍须真实双机握手、定向探测响应、断线与主机重载、存档/规则不匹配和保存期间拒绝；分屏本阶段不支持；后续业务实机门禁不变。A3.3-C 用户确认暂缓实机验收，不阻塞可独立验证的软件开发。 |
| A3.4 普通田间生命周期（软件层） | 自动化已验证（纯逻辑/门禁关闭） | 新增 `HostRemoteFieldProtocol`/`HostRemoteFieldWorld`/`HostRemoteFieldService`/`HostRemoteFieldExecution`、`HostRemoteTransactionCoordinator.Field` 扩展、`SmapiRemoteFieldWorld`/`SmapiRemoteFieldExecutor` 生产适配及 ModEntry/SmapiNetworkAdapter 入口接线；覆盖客机始祖登记、种植、Grab/镰刀/强制镰刀收获、多产量、再生、花色、授粉子代、普通副产物、工具/枯死移除、地面全量拾取与明确销毁、生命周期延后补处理、竞争/幂等/重连重传/查询/隔离/保存冻结；Production Tests 713/713 基线通过，Host Release Rebuild 25 既有警告/0 错误；`RealRemoteWritesEnabled=false`，真实双机、真实 NetFields 同步及保存持久化未验收。 |
| A3.4-R1 隔离记录定向修复（软件层） | 自动化已验证（纯逻辑/门禁关闭） | `HostRemoteTransactionCoordinator.IssueField`/`IssueManaged` 在 `ApplyHostField()` 返回 `RecoveryRequired` 时把事务写入既有字段账本并经 `QuarantineField` 隔离，保留事务/请求摘要/行动者/驱动证据；历史查询、重复申请拒绝、未收敛检查、保存冻结与迟到证据处理复用既有机制，不新增恢复日志或平行事务框架；新增 2 项定向测试。地面拾取清空 Debris.item 与客机定位原始掉落的真实同步顺序仍待双机验证，不凭推测改写原版网络权威；A3.5-R1 保留并复用该账本隔离语义；Production Tests 754/754 通过，Host Release Rebuild 25 既有警告/0 错误，真实写入门禁关闭。 |
| A3.5-R1 定向修复（软件层） | 自动化已验证（纯逻辑/门禁关闭，生产适配阻塞） | R1.1 `HostNetworkWire`/`HostNetworkSession`/`HostRemoteFieldService`/`HostRemoteStorageService` 严格校验外层封包 Operation 与内部规范请求 Operation 一致，不一致的 request/query 在观察、候选准备、账本登记、授权、物理或经济变更前拒绝（2 项回归，含会话层异操作封包）；R1.2 `RemoteFieldSlotObservation` 区分玩家 48 槽与容器独立容量（`Valid()`/`ValidPlayer()` 保持玩家上限，`ValidContainer(capacity)` 按容器容量与 128 总上限校验，`ValidContainer`/容器目标槽验证改用容器容量），新增高索引空槽、整批转移、部分拆分、显式合并与越界/超大容量拒绝回归，并修复 Host-only 出货结算/临时回购退出循环在 128 槽全处理后的终止判断（增加最终观察，2 项最大容量回归）；R1.3 检查并最小修复生产协调器异常安全：`ApplyHostField` 异常按 RecoveryRequired/既有账本隔离处理，`VerifyHostAfter`/`TryRollbackHost` 异常安全降级为失败并进入隔离，仅完整前态可证明恢复时返回 Rejected；重写测试 `FakeDriver` 保存独立槽位前态快照并验证完整恢复（已占用槽合并、部分取出、部分购买后明确未执行恢复库存/钱包、中途异常与补偿失败进入 Quarantined，不虚报 Rejected）。Production Tests 754/754 通过，Host Release Rebuild 25 既有警告/0 错误，`RealRemoteWritesEnabled=false`，真实双机未验收。 |
| A3.5 容器/商店/出货/消耗（软件层） | 自动化已验证（纯逻辑/门禁关闭，生产适配阻塞） | 复用共享协调器字段账本（`IRemoteManagedAuthorization`）与既有墓碑/隔离/查询/串行/保存冻结，新增 `HostRemoteStorageProtocol`/`HostRemoteStorageWorld`/`HostRemoteStorageExecution`/`HostRemoteStorageService` 及网络封包路由：覆盖所属客机背包与普通/大箱子转移（整批/部分拆分/显式合并）、主/迷你出货箱与共享/独立钱包、商店临时回购/次日转售库存与报价/金额、食用/普通 NPC 赠礼/丢弃/明确销毁，以及菜单关闭临时回购退出与夜间出货结算；复用 `BatchJointPreparation`/`MaterialDestructionPreparation`/`InventoryScan`/`PhysicalInventoryGuard`/`InventoryTransactionValidation`。新增 `HostRemoteStorageTransactionTests`（含 A3.5-R1 定向回归共 38 项）覆盖访问/互斥锁/槽位/数量/指纹漂移、竞争、重复请求与摘要冲突、满包与堆叠、重复金额/副作用、断线/过期/迟到/冲突证据、明确未执行回滚与不确定隔离、Core 提交失败、保存冻结与关闭门禁；Production Tests 754/754 通过，Host Release Rebuild 25 既有警告/0 错误。生产容器/商店/出货/消耗自适应因原版互斥锁/访问权、客机本地菜单/钱包/副作用权威、远端游标可观察性及保存持久化未证明而使用阻塞式世界保持拒绝，客机存储执行委托为 null，`RealRemoteWritesEnabled=false`；真实双机未验收。 |
| A3.6 授权视图同步与生命周期收口（软件层） | 自动化已验证（纯逻辑/门禁关闭，生产适配阻塞） | 复用 `GeneticClientCache`/`GeneticSynchronization`/`InventoryRevisionTracker`/`HostRemoteInventoryObservation`/`GeneticHostProtocol`，新增 `RemoteInventoryDelta` 严格规范化编解码与增改删应用（Core/Physical/View 修订分离、基础视图修订/作用域/行动者/存档/运行时/会话校验、旧快照与乱序差量拒绝）、`inventory.observe.full` 有界完整快照回退、Host 终态/待确认裁决主动视图推送、客户端视图过期/失效/通知/刷新入口与 `IGeneticsHostApi` 只读视图/刷新事件；修复跨业务 RequestId 复用、结果 Operation 不匹配、迟到 Pending/Authorized/Rejected 覆盖已确认终态（保留 Rejected→Quarantined 隔离升级）、旧会话 SessionMismatch 继续使用缓存、重传证据超限丢失与重传队列限速保留；容量耗尽安全拒绝且不淘汰必要请求/执行证据；复核 SaveLoaded/Saving/Saved/ReturnedToTitle/PeerDisconnected 接线，保存挂起清理排队业务请求并保留在途证据、Saved 不解除重载冻结。Production Tests 778/778 通过（A3.6 新增 17 项 + A3.6-R1 新增 7 项定向回归），Host Release Rebuild 25 既有警告/0 错误；`RealRemoteWritesEnabled=false`，生产容器/商店/出货/消耗继续阻塞拒绝；真实双机、分屏、无 Mod 客机、真实 NetFields/同步权威与保存重载仍待实机验收。 |

A3.2 经用户确认在缺少双机验收环境时推进独立只读切片（基线 `d563e799`），不更改 A3.1、A2 已有实机待验收状态。新增 `HostRemoteInventoryObservationTests` 16 个 Fact，包含真实 Core 扫描/候选规则、A2 精确转移和补偿的内存替身、客户端较晚覆盖风险模拟、认证请求与授权视图；原 585 项测试及入口不删除。预期发现 601 项，实际执行 Production Tests 和 Host Release Build 均因执行环境无 dotnet 失败（非编译结果）；本轮源码、测试新增量和静态核查不能记录为已通过。

**A3.2 写入技术门禁未关闭**：1.6 公开反编译代码显示 Farmer.Items 持有 NetRef<Inventory>，Inventory 下层为 NetObjectList<Item>；常规 `broadcastFarmerDeltas` 仅发布本地玩家 Farmer root，服务端仍会处理并转发客机 delta。无法由主机内存写入证明远端收敛或阻止旧客机状态覆盖。现有 A2 执行器、准备/写入适配器和恢复地址仍限定主机 Game1.player，全部保留；不走模拟业务执行器、不授权任何远端写入。只读切片不等于 A3.2 最小事务闭环完成；A3.3-A/B 保持真实远端写入关闭，A3.3-C 需双机与保存证据验收后才有条件开放（用户已确认当前无双机环境，实机验收延期，不阻塞其他可独立验证的软件开发）；A3.4 已在关闭的真实写入门禁后完成普通田间生产适配与自动化验证，真实双机/保存持久化门禁保留；A3.4-R1 完成授权前恢复失败隔离登记修复，地面拾取同步顺序仍待双机验证。A3.5 在相同关闭门禁后完成现有 A2 容器/商店/出货/消耗路径的软件实现与自动化验证，生产容器/商店/出货/消耗适配因原版访问权、菜单/钱包/副作用权威与同步未证明而保持阻塞拒绝。具体契约及源码引用见 [MULTIPLAYER.md](MULTIPLAYER.md)，验证要求见 [TESTING.md](TESTING.md)，阶段门禁见 [ROADMAP.md](ROADMAP.md)。

A3.3 在 A3.2 只读边界上完成 Host 权威协调、所属客机受控执行、Host 独立验证的最小生产闭环（基线 `b6eef2e`）：新增 `HostInventoryAuthorization`/`RemoteExecutionEvidence` 严格编解码、`HostRemoteTransactionCoordinator` 裁决器（签发规范拆分授权、证据裁决、独立原始槽位观察验证后经同一 Core 事务存储提交，待确认/隔离状态不盲目重试或补偿）、wire `authorization`/`execution` 封包及会话级载荷哈希去重、`SmapiRemoteSlotObservation` 生产主/客机只读槽位读取，并接入 ModEntry/SmapiNetworkAdapter。事务标识复用 `GeneticHostProtocol` 的 `peer:…:requestId` 方案并作为 Core 回执键。新增 `HostRemoteTransactionTests` 13 个 Fact（合法授权执行、非法发送者、非所属库存、前态漂移、重复授权/结果、非法材料身份与数量、执行未验证中间态、结果丢失观察恢复、断线不确定不盲目重试、待确认周期复核、租期到期、写入门禁关闭、严格编解码），实际执行 Production Tests 614/614 通过（含 A3.2 基线 601 项），Host Release Build 通过（0 错误）。生产无任何业务触发签发授权且客机受控执行器保持缺失，真实远端库存写入门禁仍关闭；双机实机验收未执行，不构成多人联机实机闭环。

A3.3 定向审查修复（基线 `9eb85f8`，不重新设计多人事务架构、不扩大恢复范围）：1) 强化物理指纹精确比较（授权前态指纹继承至原位后态期望，客机报告与 Host 观察绑定/数量/指纹完全一致）、观察中物理绑定唯一性及授权槽位数量守恒双重断言；2) 裁决器接入 `HostSaveSession` 门禁（保存/会话暂停期间不签发新授权、不提交 Core 事务），`SmapiNetworkAdapter.OnTick` 保存期间不推进租期、不复核待确认事务；3) ledger 区分未完成事务容量与终态去重记录；4) 待确认周期复核按 1 秒最小间隔节流。原 20 项专项回归保留。

A3.3-B 受控执行与事务安全收口（历史基线 `c55e796`，成果已随提交 `7972185` 纳入仓库）：1) 协调器改为全局保守串行并显式检查槽位/材料占用冲突，`HostSaveSession` 新增 `SessionUsable` 与外部串行门禁，在途远端事务期间阻止本地/种植/成熟/授粉/收获等事务推进 Core 修订；Core 修订漂移或 Core 提交失败/异常进入隔离并释放候选，不静默重建、不重试。2) 移除固定 3 秒同步宽限拒绝语义：证据缺失且仅观察前态时始终保持待确认，迟到后态同步经独立观察提交；冲突/不确定执行证据进入隔离，迟到消息不重开终态。3) 回执查询绑定行动者/请求身份与事务标识，拒绝非所属玩家伪造查询；终态已提交经 Core 回执幂等、拒绝记录转入有界墓碑（上限 1024，达上限拒绝新授权），裁剪后不能重新签发已拒绝或已提交请求。4) 新增规范拆分请求 `inventory.split`（严格 `RemoteSplitRequest` 编解码）、Host 拆分处理链 `HostRemoteSplitService`（Host 生成 Core 候选、输出材料身份与授权）、传输层拆分请求/结果去重与重连查询、客机跨重连执行去重及不确定 `Indeterminate` 证据封包。5) 新增纯逻辑执行器 `HostRemoteSplitExecution` 与真实客机适配 `SmapiRemoteSplitExecutor`：仅操作所属客机真实 `Farmer.Items`，重新核对会话/授权/槽位/类型/绑定/数量/指纹，保留原实体、复制原版属性与非遗传 ModData、绑定 Host 新身份，精确写授权槽位并复用逆序补偿；补偿不可证明时报告不确定；原版自动合堆路径继续受既有守卫与精确写入复核保护。6) 存在未终态远端事务时 `OnSaving` 曾尝试抛异常拒绝保存（A3.3-B-R1 已修正：SMAPI Saving 无取消接口，改为挂起/冻结并明确技术限制）；生产 `RealRemoteWritesEnabled=false`，Host 拆分处理链明确返回 `Unavailable` 且客机执行器保持缺失。`HostRemoteTransactionTests` 20 → 39（新增 19 项），Production Tests 640/640 通过（0 失败、0 跳过），Host Release Build（Rebuild）成功（25 个既有警告、0 错误，新增文件无新警告）。真实远端库存写入门禁保持关闭；双机实机、真实 NetFields 广播/旧状态覆盖、远端背包随主机保存落盘与 Core 检查点一致性未验证，作为真实写入前的明确阻塞保留。

A3.3-B-R1 四项定向安全修复（经在线审查确认提交 `7972185bccb029a38430c9eb0a551c82d0cb7ba7`）：1) 保存安全：源码核查确认 SMAPI/Stardew 1.6 的 Saving 在 SaveGameMenu 保存阶段触发且无取消接口，异常会被记录后保存继续；移除 `OnSaving` 抛异常伪阻断，改为先无条件挂起网络、保留已收到证据并挂起未终态事务，存在未收敛（含隔离）远端事务时冻结 Host 会话且不暂存新检查点直到重载，`Saved` 不解除冻结，保存窗口不签发/提交/推进租期或复核；无法证明可取消原版保存，真实写入门禁保持关闭。2) RequestId 内容绑定：`RemoteSplitRequest` 以固定字段顺序规范化为 UTF-8 JSON 并计算 SHA-256，首次授权与 Actor/RequestId/TransactionId 绑定；重复请求须全同才复用，不同内容/重连清缓存/终态裁剪重放/非所属玩家均拒绝，已提交与已拒绝终态均保留摘要墓碑并维持上限。3) Host 独立属性继承验证：区分遗传材料身份绑定、物理实体指纹与排除遗传身份绑定的稳定属性指纹；授权根据 Host 真实来源物品生成稳定属性约束，新拆分物品物理指纹待执行产生但稳定属性须继承；客机执行器验证并继承约束，Host 独立观察重新计算稳定属性指纹且与客机报告一致后才提交，属性/类型/ModData 漂移隔离，缺失/非法或不一致不提交。4) 过期 Uncertain 优先：`ReportEvidence` 将 Uncertain 判断移至租期判断之前，租期内/外均保留有效证据并进入隔离，不以过期丢弃执行失败证据，隔离后普通报告不覆盖且 Core 不提交。`HostRemoteTransactionTests` 39 → 52（新增 13 项），Production Tests 653/653 全部通过（0 失败、0 跳过）；Host Release Build 及完整 Rebuild 成功（25 个既有警告、0 错误，无新增警告）；真实远端库存写入门禁保持关闭，双机/真实保存持久化阻塞不变。

A3.3-B-R2 生产接线与证据裁决安全收口（基于提交 `7972185` 的未提交工作区）：1) 生产门禁分离：`SmapiNetworkAdapter` 区分通信/证据接收就绪与本地业务/新请求授权就绪；在途远端事务仍使 `HostSaveSession.CanBeginTransaction` 为 false 并阻止新远端授权/其他事务，但所属客机合法执行报告仍可经 `HostNetworkSession` 抵达协调器，并在 `SessionUsable` 允许时由 Host 独立观察提交既有 Core 候选；保存/隔离/恢复冻结期间允许记录/隔离已知事务证据但不提交、不重新授权。2) 执行证据裁决与重传：`HostNetworkSession` 移除执行报告按载荷冲突丢弃，相同证据幂等、不同证据交协调器裁决；已完成拆分请求缓存回执重新查询协调器最新状态，不再掩盖 Pending/Rejected/Committed/Quarantined；`HostNetworkClient` 复用有界执行去重记录，在同一 Host 会话合法重新认证后按当前连接代际重传未确认证据（含过期 Uncertain），不重新执行、不重发失效授权、不迁移旧连接/旧 Host 会话缓存；过期 Applied 证据仍执行授权前后态一致性校验。3) 墓碑隔离：终态墓碑保留必要安全裁决状态，已拒绝事务裁剪后收到 Applied/Uncertain 仍升级隔离并幂等调用既有隔离门禁，`HasUnresolvedTransaction` 识别墓碑隔离；请求摘要、容量上限、非所属玩家拒绝与已提交 Core 回执幂等保持不变。4) 跨进程计时：Host 继续以自身单调时钟判定挑战/事务租期；客机不再比较 Host 绝对 `ExpiresAt`，改以本地单调时钟维护挑战接收后的安全窗口，延迟/重复/旧连接授权与轮换 Host 会话按既有握手/运行时代际拒绝。`HostRemoteTransactionTests` 52 → 69 用例（新增 16 个 Fact/Theory 方法、17 个用例），Production Tests 670/670 通过（0 失败、0 跳过）；Host Release Build 及完整 Rebuild 成功（25 个既有警告、0 错误，无新增警告）；真实远端库存写入门禁保持关闭，双机/真实保存持久化阻塞不变。

A3.3-B 最终定向收口（基于提交 `789191c7ab0695d3905444abe44e0c5c60edcef0` 的未提交工作区）：1) 事务申请与历史结果查询语义隔离：`HostNetworkClient.QuerySplit` 使用严格 `Kind="query"` 封包（保留原 `Operation="inventory.split"` 与规范化请求载荷），`HostNetworkWire.TryDecode` 校验查询封包；`HostNetworkSession` 为查询建立独立队列/查询语义且不受新请求业务授权门禁限制，不再仅依赖连接级缓存推断；`HostRemoteSplitService.HandlePacket`/`Handle(..., queryOnly:true)` 仅调用协调器 `Lookup` 返回当前可安全关联裁决，查询未命中立即拒绝，不进入观察、Core 候选准备、材料身份派生或授权签发；查询命中不返回授权载荷、不执行 Verify/提交，Active/Executed/Pending 归一为 Pending，终态保持 Committed/Rejected/Quarantined；查询仍校验行动者、RequestId、规范化摘要、墓碑及非所属玩家。2) 回归测试：新增 7 个经 `HostNetworkClient`/`HostNetworkSession`/`HostRemoteSplitService`/协调器协作链路的用例，覆盖首次前置拒绝后槽位空闲查询不重授权、未抵达请求查询不建候选、重连后查询 Pending/Committed/Rejected/Quarantined、在途事务本地业务门禁关闭仍可查询、保存冻结与隔离查询不恢复授权/提交、摘要不一致查询拒绝、非所属/未知/伪造查询拒绝；`HostRemoteTransactionTests` 69 → 76 用例，Production Tests 677/677 通过（0 失败、0 跳过）；Host Release Build 及完整 Rebuild 成功（25 个既有警告、0 错误，无新增警告）；真实远端库存写入门禁保持关闭，双机/真实保存持久化阻塞不变。

A3.4 普通田间生命周期软件实现（基于提交 `0a028321` 的未提交工作区，`RealRemoteWritesEnabled=false`）：按用户授权在 A3.3-C 实机验收延期期间完成可独立验证的软件开发，保留真实双机、网络同步及保存持久化门禁。1) A3.4-A 始祖与种植：新增 `field.founder.register`/`field.plant` 意图、严格请求/授权编解码与 SHA-256 摘要绑定；Host 通过 `SmapiRemoteFieldWorld` 观察真实远端玩家槽位/位置/工具与 Host 地图/土壤，复用 `HostFounderCandidateSelection`、初始群体/花色、`FounderInventoryPlan`、`PlantingPreparation`、`PhysicalInventoryGuard`/`InventoryTransactionValidation` 生成候选；客机 `HostRemoteFieldExecution`/`SmapiRemoteFieldExecutor` 仅在授权下写自身绑定或扣减精确种子，Host 先应用可证明补偿的田间创建/绑定，独立观察客机后态与田间实体并验证后才提交 Core。2) A3.4-B 收获：新增 `field.harvest`（Grab/普通镰刀/强制镰刀）；复用成熟/授粉/受精与 `HarvestPreparation` 计划，Grab 首件由客机受控创建并交付自身背包，额外主产物、已形成授粉子代、花色地面输出、普通未绑定副产物由 Host 田间驱动交付地面；Host 独立核对行动者位置/工具/成熟周期/满包/实体前后态，竞争与物理失败/补偿不可证明进入待确认或隔离。3) A3.4-C 移除、地面与调度：新增 `field.remove`（工具破坏/枯死死亡区分与 Core 生命周期）、`ground.pickup`（全量拾取保持材料身份、不发生 Core 数量变更、不造虚假 Core 事务）及 `ground.destroy`（仅真实原版移除证据触发、未知缺失拒绝）；增长/成熟/花色/授粉/受精仍由 Host 唯一调度，`ModEntry` 对远端在途事务造成的本地门禁关闭保留生命周期待补处理，避免同日永久遗漏；地面不新增跨存档持久化/重建。4) 统一安全边界：全部操作复用同一 `HostRemoteTransactionCoordinator` 串行/墓碑/隔离/请求摘要/只读查询/保存挂起冻结门禁，`HostNetworkSession`/`HostNetworkClient` 扩展字段请求、授权、执行证据、重连重传与独立 `query`；`ModEntry` 在 `RealRemoteWritesEnabled=false` 时对新字段请求返回 Unavailable（仅允许只读历史查询），客机执行委托为 null，原版入口对受管理操作保持 fail-closed。新增 `HostRemoteFieldTransactionTests` 36 项，Production Tests 713/713 通过（0 失败、0 跳过）；Host Release Rebuild 成功（25 个既有警告、0 错误、无新增警告）。真实双机、客机库存/田间原版 delta 收敛、双方同时物理操作与真实存档持久化仍未验收；远端混合田间/库存事务不进入既有主机联合恢复日志，不确定状态只进入待确认/隔离并冻结保存边界，崩溃/进程终止后的混合物理状态恢复无额外保证，真实写入门禁继续保持关闭。

A3.4-R1 与 A3.5 联合开发（基于本地 HEAD `a9b3d14` 的未提交工作区，`RealRemoteWritesEnabled=false`）：A3.4-R1 修复 `HostRemoteTransactionCoordinator.Field.cs` 中 `IssueField` 在 `driver.ApplyHostField()` 返回 `RecoveryRequired` 时仅回调隔离而未入账的缺陷；现在以既有 `fieldLedger` 登记 `Quarantined` 条目并调用 `QuarantineField` 释放候选、保留授权身份/请求摘要/行动者及驱动证据，历史查询、重复请求、`HasUnresolvedTransaction` 保存冻结和迟到证据均复用既有隔离语义；新增 2 项定向回归（账本/查询/重复/迟到证据及 Host 保存冻结）。地面拾取清空 `Debris.item` 与客机 `LocateGround` 的网络同步先后风险未凭推测改写，继续作为双机实机门禁。A3.5 复用共享协调器字段账本（新增 `IRemoteManagedAuthorization` 通用视图，不建立第三个事务框架）和既有墓碑/隔离/查询/串行/保存冻结，新增 `HostRemoteStorageProtocol`/`HostRemoteStorageWorld`/`HostRemoteStorageExecution`/`HostRemoteStorageService`，并在 `HostNetworkWire`/`HostNetworkSession`/`HostNetworkClient`/`SmapiNetworkAdapter`/`ModEntry` 增加 `storage.*`/`consume.*` 封包路由与生产阻塞接线：Host 观察并校验容器访问/互斥锁/位置/槽位/材料绑定/数量/物理与稳定属性指纹，复用 `BatchJointPreparation` 的拆分/合并/消耗与 `MaterialDestructionPreparation` 生成候选，复用 `InventoryScan`/`PhysicalInventoryGuard`/`InventoryTransactionValidation` 校验；所属客机仅执行自身槽位受控变更并仅在成功时兑现一次食用/赠礼等原版副作用；整批物理转移与地面丢弃不造虚假 Core 事务；明确未执行由 Host 回滚可证明变化，不确定/冲突/迟到证据进入隔离并参与保存未收敛检查；商店临时回购到期/夜间出货结算等 Host-only 路径复用同一账本与隔离。A3.5 首轮新增 29 项 `HostRemoteStorageTransactionTests`（含网络链、共享/独立钱包、重复金额/副作用、满包、漂移、竞争、断线/过期、Core 提交失败、保存冻结与阻塞生产世界）；Production Tests 744/744 基线通过（0 失败、0 跳过），Host Release Rebuild 成功（25 个既有 nullable 警告、0 错误、无新增警告）。A3.5-R1 定向修复（基于本地 HEAD `e7ca901` 的未提交工作区）：1) 操作一致性：`HostNetworkWire` 解码、`HostNetworkSession` 入队/去重前及字段/存储服务 `HandlePacket` 均校验外层 Operation 与内部请求 Operation 一致，不一致 request/query 立即拒绝且不产生 Core 修订、物理/经济变更、账本条目或未收敛事务；2) 容器槽位容量：玩家背包保持 48 槽 `Valid()`/`ValidPlayer()`，容器改用独立容量 `ValidContainer(capacity)`（上限 128）并由 `RemoteStorageObservationRules.ValidContainer` 与容器槽位前态校验传入真实容量，新增 70 槽容器高索引空槽整批/部分拆分/显式合并/越界与 128 槽满容量 Host-only 结算/回购退出循环终止回归；3) 补偿证据与异常安全：测试 `FakeDriver` 保存独立槽位前态快照并在逆序补偿后逐字段/身份/钱包验证，生产协调器对 `ApplyHostField` 异常按 RecoveryRequired 进入既有账本隔离，对 `VerifyHostAfter`/`TryRollbackHost` 异常安全降级并在无法证明完整前态恢复时进入 Quarantined，仅可证明恢复才返回 Rejected；新增已占用槽合并、部分容器取出、部分购买金额/库存补偿、补偿失败与中途异常隔离回归。本轮新增 10 项测试（字段 R1.1 1 项、存储 R1.1/R1.2/R1.3 9 项），Production Tests 754/754 通过（0 失败、0 跳过），Host Release Rebuild 成功（25 个既有 nullable 警告、0 错误、无新增警告）。未开放业务及具体阻塞：远端原版箱子/出货箱互斥锁与访问权无法由主机对客机本地 `ItemGrabMenu`/持锁状态证明，远端 `Farmer.CursorSlotItem` 不在主机可观察的同步背包观察中（游标路径拒绝），客机本地商店/回购菜单、独立/共享钱包扣款与发货统计、NPC 好感度/食用效果等原版副作用无法由主机独立验证且无原版 NetFields/保存重放证据，远端库存/商店/出货/消耗随主机存档落盘与重载一致性未证明；故生产 `BlockedRemoteStorageWorld` 对所有新请求保持拒绝（`ModEntry` 在门禁关闭时返回 `Unavailable`，`SmapiNetworkAdapter` 客机存储执行委托为 null），真实双机实机验收未执行。直接玩家赠送、特殊任务交付、特殊容器、机器及第三方模组入口不在本轮范围；A3.6 与 Base 未进入。

A3.6 授权视图同步与生命周期收口（基于本地 HEAD `414578241f7db399dbec6a34e58abe63198c44da` 的未提交工作区，`RealRemoteWritesEnabled=false`）：1) 授权视图与同步：复用 `GeneticClientCache`/`GeneticSynchronization`/`InventoryRevisionTracker`/`HostRemoteInventoryObservation`，新增严格规范化 `RemoteInventoryDelta`（增改删、Core/Physical/View 修订分离、基础视图修订/作用域/行动者校验），客户端复用 Core 缓存差量应用并校验存档/运行时/会话/连接/旧快照/乱序；Host 终态事务、待确认裁决变化主动推送最新视图（同连接优先差量，否则完整快照），新增 `inventory.observe.full` 有界完整快照刷新（单在途 + 1 秒冷却 + 缓存失效/过期强制完整）；事务终态、客机本地库存变化与重连触发刷新；新增 `ViewChanged`/`RequestViewRefresh`/`HasUsableView` 与 `IGeneticsHostApi` 只读授权视图/刷新/变化通知入口，视图仅为只读投影。2) 会话生命周期：客机跨业务 RequestId 全局唯一并拒绝复用；客户端/会话层校验结果封包 Operation 与原始请求一致；终态防降级（Committed/Quarantined 不再被迟到 Pending/Authorized/Rejected 覆盖，Rejected 允许升级 Quarantined，Rejected 不接受迟到 Committed/Authorized）；旧连接/旧 Host 会话 `SessionMismatch` 清除 Ready/缓存并要求重新认证；重传证据按 Host 速率额度分窗发送并保留剩余队列；连接级清理保留仍可查询/裁决的请求与执行证据，容量耗尽安全拒绝不淘汰历史请求。3) 容量、跨玩家与保存：复核 `MaxPeers`/`MaxQueue`/`MaxRequests`/`MaxPerSecond`、账本/墓碑/视图载荷与客户端缓存边界，新增客户端请求容量与重传窗口回归、14000 字节内最大 48 槽视图容量断言；离线/未加载/不可观察库存不视为空，共享箱子/背包按唯一地址/在线帧去重，主出货箱按持有者地址与迷你出货箱共享/独立钱包读取语义复核，观察失败不产生写入授权，局部观察不宣称全局唯一，生产容器/商店/出货/消耗继续使用阻塞世界保持拒绝；保存开始挂起网络、清空排队业务请求并保留在途证据，存在未收敛/隔离事务时保存冻结直至重载且 `Saved` 不解除，旧会话缓存不迁移至新存档。新增 17 项定向回归（视图 9、会话 5、字段 2、存储 1），Production Tests 771/771 通过（0 失败、0 跳过）；Host Release Rebuild 成功（25 个既有 nullable 警告、0 错误、无新增警告）。真实双机、分屏、无 Mod 客机、真实 NetFields/同步权威、真实容器互斥锁/菜单/钱包/副作用及保存落盘重载仍待实机验收，H12/H13 不宣称闭环，`RealRemoteWritesEnabled=false` 保持关闭。

A3.6-R1 最终定向修复（基于本地 HEAD `946333538614aaf8023d48440a867ffbb797d95d` 的未提交工作区，`RealRemoteWritesEnabled=false`）：R1.1 修复视图通知原子性，`ApplyViewSnapshot`/`ApplyViewDelta` 在触发 `ViewChanged` 前完成缓存、视图、最高接受修订、有效期与刷新状态更新，订阅者立即调用 `HasUsableView` 或读取视图不会再错误清空新视图；R1.2 在同一连接代际保留最高已接受 Core/Physical/View 修订下限，缓存失效/差量失败/观察失败不清除约束，旧快照与同修订重放不能恢复有效缓存，当前连接内须由严格更新的完整快照重建，仅真实会话/连接代际变化重置；R1.3 为在途只读观察增加复用 `QueueMs` 的有界超时（3000ms）、当前连接内冷却后重试、超时失效旧视图、丢弃迟到旧响应，并保留在途观察期间新增的刷新需求；R1.4 Host 主动视图推送前核验当前认证会话/连接与租期有效，复用 `MaxViewBytes` 外包长度限制且仅在可发送时更新 `LastView`，`SmapiNetworkAdapter` 只读视图查询/刷新入口核验客机上下文、主屏幕、世界就绪、当前存档 ID、玩家身份、保存状态与 Host peer 连接。新增 7 项定向回归（视图 5、会话/保存边界 2），Production Tests 778/778 通过（0 失败、0 跳过）；Host Release Rebuild 成功（25 个既有 nullable 警告、0 错误、无新增警告）。真实双机、分屏、无 Mod 客机、真实 NetFields/同步权威与保存持久化仍待实机验收，不宣称 H12/H13 闭环，`RealRemoteWritesEnabled=false` 保持关闭。

## 本轮扩展能力源码核查

- C31：通用材料角色与物种定义基础已存在，但生殖内核仍按物种注入；当前生产 `ContractGeneticKernel` 的分离/克隆能力不等于完整重组及任意物种生命周期已完成。
- C32：表型、发育、遗传等价、材料历史、家系和事件能力已有公共入口；纯繁殖预测及独立稳定性查询尚未进入新公共 Query。旧版预测实现被生产构建排除，不计入完成度。
- H51：Host 的启动、普通作物生命周期和每日自然授粉调度不要求 Base；当前范围仍受显式映射、主机权威和普通 Crop 入口限制。
- H52：Core 契约基础存在，但 Host 尚未提供完整的运行期实体/效果/容器/机器/扩展存档适配。接口存在不代表游戏侧闭环。
- H53：当前内容发现仅读取 SMAPI 自有内容包的 `genetics.json`，没有 Content Patcher 最终资产映射接入。

## 本轮代码收敛核验

- 种植、植株移除和收获均通过 `HostJointInventoryAdapter` 执行统一库存状态机：持久化 Applying、执行物理变更、核对投影、持久化 Applied，并在任何不确定结果下隔离，避免重复应用。
- `HostHarvestInventoryAdapter` 保留为收获专用策略壳，只负责收获扫描/物理守卫、物理批次委托及提交后 Crop 恢复标记清理；不再重复实现通用日志状态转换和库存投影校验。多输出/花色及 Crop 收尾仍属于真实收获职责。
- `SmapiJointPlayerInventory` 处理普通玩家库存计划，与田间实体联合适配器职责不同；当前没有依据将其合并为一个通用大型适配器。
- 本轮未删除业务专用恢复流程；仅收敛重复的库存执行状态机。旧版 `StardewGenetics/` 与 `StardewGenetics.Tests/` 继续作为冻结参考，不纳入新 Core/Host 的完成度判断。

## 核验边界与待办

1. Core 自动化测试覆盖的是生产 Core 程序集及选定的 Host 纯逻辑文件；它不证明 SMAPI 生命周期、真实游戏实体、真实存档文件、多人消息传输或第三方 Mod 兼容。
2. Host 当前有大量适配与事务代码，但多项需求仅部分实现。尤其 H12/H13、H32/H33/H35/H36/H37/H41/H47/H50 不应因 Core 协议、旧版 0.8.x 或抽象模型存在而标记完成。
3. 生产项目 `StardewGenetics.Core.csproj` 默认通过 `IncludeLegacyReference=false` 排除旧引擎文件；Host 显式引用该生产配置。旧版 `StardewGenetics/` 与 `StardewGenetics.Tests/` 仍在仓库中作为冻结参考，不能作为新 Core/Host 的完成证据。
4. `StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj` 显式链接部分 Host 纯逻辑源码并纳入 Core 测试；这不是完整 Host 集成测试。旧版测试项目仍引用 legacy reference。
5. A3（C28/H12/H13）按 ROADMAP.md 的阶段门禁推进；复用 A1/A2 既有主机业务及恢复，不重复开发已核实能力。后续再处理尚未支持的生命周期/容器及特殊收获入口；最终由用户完成综合实机验收。
6. Core/Host 自动化与综合实机验收全部完成后方可冻结；用户负责本地综合实机验收、master 合并及正式发布。

## 验收范围

覆盖原版普通作物、花色、蘑菇、花盆、镰刀、祝尼魔、制种机、容器与多人联机；其他模组作物支持注册及默认规则，不保证任意第三方特殊行为。加工默认只保证正确消耗，不自动继承遗传。蜂房环境由 Host 提供，规则与玩法分层。果树及可种采集物仅要求扩展接口。恢复最近有效存档，不承诺全部未保存进度或任意第三方非法修改恢复。Core/Host 自动化及综合实机验收后冻结。

## 定稿新增需求
以下为规划，不代表已实现；既有 C01–C30、H01–H50 保留。
| ID | 需求 | 状态 |
|---|---|---|
| C31 | 物种无关的材料、发育、生殖角色及策略扩展 | 部分实现 | `GeneticRecord`/材料契约、`MaterialRoles`（含 seed/plant/harvest/gamete/spore/vegetative）、Species/Schema 注册及独立 `DevelopmentRule`/`ReproductionDefinition` 已提供通用基础；但生殖执行仍依赖按物种提供的 `IGeneticKernel`，当前生产 `ContractGeneticKernel` 仅覆盖配子分离与克隆且明确暂不执行交换重组。跨物种生命周期策略及非作物实体尚未完整验证。 |
| C32 | 纯预测、性状、稳定性、家系查询及已提交事件契约 | 部分实现 | `IGeneticsQuery` 提供校验、发育评估、表型计算和遗传等价；`IGeneticsResources` 提供材料历史及家系/祖先查询；`IGeneticsEvents` 提供按事件类型订阅并在投递时授权。当前公开 Query 未提供不消耗随机状态/不写计算日志的繁殖预测接口，也未提供独立稳定性评价查询；旧 `GeneticsService.Prediction` 属生产排除的参考引擎，不能作为新 API 已实现的证据。 |
| H51 | 必要定义及映射加载后无 Base 的基础生命周期及自然授粉 | 部分实现 | `ModEntry` 通过 SMAPI 内容包加载和启动注册初始化 Core，不依赖 Base；主机存档加载后接入种植/成熟/收获/移除入口，`OnDayStarted` 调度 `SmapiDailyPollination`。当前限主机权威及明确映射的普通作物路径，尚未覆盖所有物种与完整生命周期，因此不标记已实现。 |
| H52 | 实体、效果、容器、机器、授权操作及扩展存档契约 | 部分实现 | Core 已有材料角色、效果动作注册/验证、容器观察契约、所有者命名空间注册、授权操作/资源/事件及扩展数据存储；Host 当前公开 API 仅启动注册和只读 Query，容器/机器物理适配、扩展数据写入授权及其存档检查点集成未闭环。 |
| H53 | Content Patcher 最终资产映射兼容路径 | 未实现 | 当前 `SmapiContentDiscovery.Read` 只枚举 Host 自有 SMAPI 内容包并读取 `genetics.json`；未发现读取 Content Patcher 应用补丁后的最终资产或对应物种/物品映射适配。不得将未来契约描述为已接入。 |
| B01 | 默认物种、基因、性状、突变、互作及繁殖内容库 | 未实现 |
| B02 | 种质库、精确及包含检索、家系筛选、批量操作及保护 | 未实现 |
| B03 | 人工育种、实验植株、隔离、筛选、扩繁 | 未实现 |
| B04 | 基因工程台、预览、耗材及权限 | 未实现 |
| B05 | 科研、发现、实验、职业、突破及解锁；计划复用 SpaceCore 技能/职业基础设施，Base 自行定义科研、奖励及权限规则 | 未实现 |
| B06 | 图鉴、鉴定、家系展示及科研记录 | 未实现 |
| B07 | 品系、品种登记、稳定性评价 | 未实现 |
| B08 | 四档难度、信息及辅助配置 | 未实现 |
| B09 | 科研、育种、收集、品鉴及种子订单委托 | 未实现 |
| B10 | NPC 个体性状偏好与送礼评价 | 未实现 |
| B11 | 感官及遗传品鉴、品种评比 | 未实现 |
| B12 | 独立种子经济、估值及交易 | 未实现 |
| B13 | 新基因型、新品种、预定义新作物解锁及野生种质 | 未实现 |
| B14 | 遗传机器与玩法配方 | 未实现 |
| B15 | 国际化、配置与 StardewUI 界面；GMCM 可选接入 | 未实现 |
| B16 | 玩法存档、多人权限及玩法扩展 | 未实现 |
| E01 | 基因、性状、物种内容扩容 | 待核查 |
| E02 | 果树、普通树木及嫁接 | 未实现 |
| E03 | 高级菌类及菌种培养 | 未实现 |
| E04 | 采集物遗传及驯化 | 未实现 |
| E05 | 高级机器及自动化 | 未实现 |
| E06 | Content Patcher、StardewUI、SpaceCore、GMCM、Automate 及第三方内容兼容；实际版本与集成待验证 | 待核查 |
| E07 | 动物繁殖及品系 | 未实现 |
| E08 | NPC 生育及子代遗传 | 未实现 |
| E09 | 动态新物种、新作物及种子 | 未实现 |
| E10 | 高级市场、品鉴赛事及社会玩法 | 未实现 |
| E11 | 鱼类遗传学、水产繁育及鱼塘生命周期适配 | 未实现 |
| B17 | Base 第三方框架最小集成及分发验证（见 ARCHITECTURE.md、ROADMAP.md），不重复开发通用基础设施 | 未实现 |
当前仅 C31/C32/H51–H53 为新增冻结前核查项，优先复用已有契约；不要求提前实现未来适配器。H37 基础蘑菇克隆仍属当前范围，H12/H13 联机仍为当前门禁。E11、B17 不属于当前 A 阶段实现范围。
