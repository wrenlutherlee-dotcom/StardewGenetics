# Host 模块说明

Host 负责将 Core 接入 Stardew Valley，拥有游戏生命周期、物理实体、库存和 SMAPI 适配职责，不拥有遗传规则。

| 模块 | 职责 |
|---|---|
| Bootstrap / Content | SMAPI 生命周期、配置和内容加载、物种/物品角色映射、Core 启动注册及会话创建；`HostEffectContracts` 在冻结前注册 Host 内置游戏效果契约/处理器，不内置官方默认遗传资源或平衡。 |
| Persistence / Session | 存档身份、Core 检查点、联合事务日志、保存回调门禁、加载恢复及证据协调。 |
| Bindings | Item、Crop、载体与 Core 材料 ID 的版本化引用；验证存档、类型、物种、数量及活动状态。B2 新增只读实体检查 `IGeneticsHostEntityInspection`/`HostMaterialEntityLookupLogic` 与 ModEntry 提交代次材料快照缓存（提交/保存切换失效，主玩家/主屏/可用存档/真实加载 Crop 才可查询，不授予写入或跨玩家读取），供 Base 玩家悬停/详情使用；普通物品返回无绑定状态；B3 增加 `InspectionRevision` 只读代次供调用方悬停缓存失效。 |
| Germplasm Bank | B3 权威种质资源库：`HostGeneBank`（状态/编解码/不变量/虚拟槽地址与观察/快照/请求指纹/确认令牌/事件载荷/规划器）、`HostGeneBankIntentValidation`、`HostGeneBankService`、`HostGeneBankRuntimeAdapter`；记录保存于 Core 检查点 `ExtensionDataStore` 与 `core.stored` 生命周期一一对应，虚拟槽 `stardew.inventory/gene-bank/<recordId>` 纳入联合扫描/事务/恢复日志/保存证据；支持整叠/部分存入取出、空槽/兼容堆叠合并、记录合并、共享保护、模板属性保留、确认令牌、幂等/修订校验与提交后联合复核；由 `IGeneticsHostGeneBank`/`HostApiCapabilities.GeneBank` 暴露受限只读与操作入口，不建立独立存储/恢复框架；损坏/漂移/未收敛沿用既有保存/恢复门禁。 |
| Breeding | B4 权威传统育种与实验植株：`HostBreeding`（`breeding-v1` 状态/编解码/不变量/模板/虚拟槽/恢复意图白名单/生长与收获资格）、`HostBreedingPlanner`/`HostBreedingReproduction`、`HostBreedingService`/`HostBreedingRuntimeAdapter`/`HostBreedingRuntime`；批次状态与结果保存于 Core 检查点扩展并与生命周期/虚拟槽联合校验，育苗/取苗/移栽/自交/杂交/领取复用既有联合事务、精确库存写入/补偿、恢复日志与保存门禁，记录金币证据并在无法证明时拒绝恢复；`IGeneticsHostBreeding`/`HostApiCapabilities.Breeding` 暴露受限只读与操作入口；不建立独立存储/恢复框架，不改变 Core 规则或 `RealRemoteWritesEnabled=false`；真实游戏/UI/联机/性能待 B10。 |
| Inventory | 玩家背包、已加载地图作物及受支持容器的只读观察、槽位地址、指纹、数量和重复身份校验。 |
| Transactions | 统一执行门禁、前置快照、Core 候选、实体变更、逆序补偿、提交后复核及不确定状态隔离；种植与移除共用 HostJointInventoryAdapter，收获在此基础上增加 Crop 标记提交后处理。 |
| Lifecycle Hooks | 原版种植（含花盆）、成熟/突变、自然授粉、收获（含祝尼魔）、花色、再生、作物移除、机器输入消耗/种子制造机克隆及容器销毁保护的事件和 Harmony 适配。 |
| Multiplayer | SmapiNetworkAdapter 负责真实 SMAPI 来源/定向传输及生命周期；HostNetworkSession/HostNetworkClient 负责 A3.1 有界握手、租期及只读探测。A3.2 复用会话接入只读远端背包观察及最小授权视图；A3.3-A/B 在只读边界上承载受控授权（authorization/execution 封包、载荷哈希去重、Committed/Pending/Quarantined 裁决回执、Indeterminate 不确定证据）及规范拆分请求 `inventory.split`：HostRemoteTransactionCoordinator 全局串行签发规范拆分授权、占用槽位/材料、证据裁决并经同一 Core 事务存储独立观察验证后提交；HostRemoteTransactionAuthorization 严格编解码授权、执行证据与拆分意图；HostRemoteSplitService 在 Host 侧从意图生成候选与 Host 输出身份；HostRemoteSplitExecution 提供纯逻辑受控执行与逆序补偿，SmapiRemoteSplitExecutor 适配所属客机真实 Farmer.Items；SmapiRemoteSlotObservation 提供主/客机只读槽位读取。A3.4 在同一协调器/网络会话上扩展普通田间操作白名单 `field.founder.register`/`field.plant`/`field.harvest`/`field.remove`/`ground.pickup`/`ground.destroy`：`HostRemoteFieldProtocol` 严格编解码请求/授权，`HostRemoteFieldService` 复核真实观察与 Core 候选，`HostRemoteFieldWorld` 抽象 Host 田间观察与可补偿变更，`HostRemoteFieldExecution`/`SmapiRemoteFieldExecutor` 受控操作所属客机自身库存，`SmapiRemoteFieldWorld` 适配真实 Host 农夫/地图/作物/地面掉落。A3.4-R1 修复授权前 RecoveryRequired 未入账并复用既有账本隔离。A3.5 通过 `IRemoteManagedAuthorization` 让容器/商店/出货/消耗授权复用同一 `fieldLedger`：`HostRemoteStorageProtocol`/`HostRemoteStorageWorld`/`HostRemoteStorageService`/`HostRemoteStorageExecution` 覆盖背包↔普通/大箱子、主/迷你出货与共享/独立钱包、临时回购/次日转售库存、食用/普通赠礼/丢弃/明确销毁与 Host-only 结算/回购退出；生产使用 `BlockedRemoteStorageWorld` 保持拒绝。A3.6 在现有协议/缓存上增加严格 `RemoteInventoryDelta` 授权视图差量、有界完整快照回退、主动/重连/过期刷新与只读通知；修复跨业务 RequestId 复用、结果 Operation 一致性、终态防降级/隔离升级、旧会话缓存失效与重传限速保留，并复核容量、跨玩家观察与保存边界。生产 `RealRemoteWritesEnabled=false`：Host 拆分、字段及存储/消耗新请求返回 Unavailable、客机执行委托保持 null；保存边界不伪称取消原版保存，存在未收敛远端事务时挂起并冻结 Host 会话直到重载，真实远端写入门禁不开放。设计及范围见 [MULTIPLAYER](../../Docs/MULTIPLAYER.md)，实现状态仅见 REQUIREMENTS.md。 |

## 启动与内容发现边界

Host 可在没有 Base 的情况下加载 Core 及自有内容包，并运行当前已接入的普通作物生命周期及每日自然授粉调度；Host 不内置官方默认遗传资源或玩法平衡（目标归属 Base），B1 起正式官方资源库（46 种原版常规作物、3 套结构规范、九大类性状、229 条映射、138 条繁殖规则、草莓四倍体/葡萄三倍体进阶配置）归属 `StardewGenetics.Base/assets/genetics.json`，旧 0.8.x 内容及旧测试 `genetics.json` 不是官方默认资源；Host 仅通过 `HostEffectContracts` 提供内置游戏效果契约（生长速度/花色）及纯计划处理，不提供官方物种/性状配置。B0.3 Base 的 StardewUI Continued UI 仅在 Base 层接入，Host 不新增 UI/技能/配置框架依赖。内容入口：`SmapiContentDiscovery` 保留 Host 自有 SMAPI 内容包 `genetics.json` 读取；新增正式最终资产 `StardewGenetics.Host/GeneticsContent`（`GeneticsContentAsset`，`Dictionary<string, GeneticContentPack>`，键为已安装所有者 ID），Base 通过 `AssetRequested`（Medium）提供初始内容、Host 以空字典（Low）兜底，SMAPI 内容管线应用 Content Patcher `EditData` `Entries`/`Fields` 后由 `GeneticContentAssetMapping` 转回现有 `ContentPackSource`，统一交 `ContentPackLoader` 解析/校验/注册/冻结，不引用 Content Patcher 程序集、不解析补丁格式。`ModEntry` 在存在 Content Patcher 时通过其公开 `IsConditionsApiReady` 状态等待就绪（反射读取，超时保护 fail-closed）后再读取最终资产并冻结；冻结后资产失效仅记录警告、不重复注册或热更新。基础无 Base 运行不等于任意物种、容器或第三方资产已支持；第三方模组可不安装 Base 直接使用 Core/Host 正式公共能力，Base 不成为强制依赖；Base 可按职责直接接入自身玩法，但受保护实体、遗传材料及联合状态修改须经 Host 公共权威操作与事务边界。

## 普通田间作物生命周期

### 始祖与种植
- 存档加载及主玩家背包变化时，发现具有明确映射的普通种子候选并登记始祖材料。
- 仅接管具有显式映射的普通种子放置入口；执行前重新验证玩家、地图、地块、种子槽、物品指纹及精确实体引用。
- 事务调用原版 HoeDirt.plant，绑定实际创建的 Crop，再扣减准确种子数量；复扫联合库存并与 Core 投影核对。
- 种植失败按逆序补偿。无法证明安全的状态保留恢复证据并冻结写入。

### 成熟、表达与授粉
- Host 观察原版成熟状态转换并为成熟周期提交 Core 生命周期记录；每日授粉前补登记遗漏的首次及再生成熟。再生推进要求前周期成熟、再生收获回执按修订号递增；目标成熟已提交且未收获时仅补写实体标记，不以新时间重算突变。异常收获证据拒绝推进。
- 成熟突变由 Core 按已注册规则和确定性输入计算（B1 官方资源触发器 `stardew.maturity` 与稳定性门槛），Host 将结果绑定到真实植株；稳定性位点自然突变默认关闭，人工诱导方向保留定义。
- Host 采集游戏环境中的授粉候选及上下文（九宫格含自身候选，候选权重原样传递）；亲本资格、配子和融合结果由 Core 判定；B1-R1 官方物种配置自交/授粉、同物种异交/授粉与克隆规则，Host `NaturalPollinationRuleSelector` 按各规则合法候选权重选择本次规则后复用既有 Core 传粉/受精凭证、周期幂等与恢复事务，不开放跨物种；当前新 Host 未实现蜂房权重/天气概率修正，未新增或移除相关既有逻辑。
- 花色规划由遗传表达结果驱动，Host 将结果投影到原版花朵实体及收获物；B1 通过 `HostEffectContracts` 的 `flower_color` 契约与处理器使花卉映射可正常收获；生长初速由 `growth_speed` 契约驱动现有生长钩子，其余官方表格型效果仅计算未执行。
- 种植事务在 Core `PlantingPreparation` 候选阶段复用 `DevelopmentRules.Evaluate` 拒绝非存活种子；本地与远端种植均传入现有 `core.Development`，可存活但不育材料仍可种植，拒绝不创建授权/候选且不扣种子，数量守恒与恢复路径不变。
- 巨型作物临时安全门禁（B1-R2）：原版 `Crop.newDay` 调用 `Crop.TryGrowGiantCrop(bool, Random)` 时直接清空 `HoeDirt.crop` 并生成未绑定 GiantCrop，绕过 Host Crop 移除事务；Host `SmapiGiantCropHook` 在 `Crop.TryGrowGiantCrop` 前置检查 `TryGetGiantCrops` 候选尺寸与 `Crop.tilePosition` 候选矩形，范围内任一 HoeDirt Crop 带 `StardewGenetics.Host/material` 遗传绑定时设置 `__result=false` 并跳过原版巨型化，未受管理候选保持原版机制；`HostGiantCropGate` 承担纯逻辑判定。该门禁不删除/修改/重新登记遗传材料，不影响成熟、自然授粉、收获及再生，不开发完整巨型作物遗传系统或扩大事务架构；属于初版临时兼容策略，完整巨型作物遗传支持留待未来独立拓展。
- 已知能力边界：巨型作物完整遗传支持尚未实现（B1-R2 初版临时安全门禁仅阻止受管理 Crop 巨型化）；种子制造机特殊产出 770/499 保持原版未绑定；外部来源识别未实现，需后续专项评估/实机验证。

## 种质资源库（B3）

B3 在不改变 Core 遗传规则、不重设计 Host 基础架构前提下复用联合库存事务、检查点与恢复日志：种质库记录保存于 Core 检查点 `ExtensionDataStore`（`StardewGenetics.Host/gene-bank-v1`），与 `core.stored` 材料一一对应并严格校验；虚拟槽参与 `SmapiJointInventoryScanner` 联合视图、`HostGeneBankPlanner` 生成 Core 候选/计划、`HostGeneBankRuntimeAdapter` 复用 `HostJointInventoryAdapter`/`SmapiWritablePlayerSlots`/`HostSlotMutationBatch` 精确物理写入与补偿；`HostJointRecoveryJournal` 增加 `core.gene_bank.deposit`/`withdraw`/`merge` 规范计划白名单与 `core.gene_bank.protection` Core-only 回执识别，`ModEntry` 恢复/保存前/后扫描纳入种质库投影并拒绝损坏扩展。`HostGeneBankRequest` 只携带受限来源/目标/数量/预期修订与身份、`ManualOperation` 手动意图与绑定实际意图的确认令牌；物理槽写入与扩展记录提交联合校验，失败/漂移/未收敛进入既有冻结/恢复门禁。B3-R1 新增 `HostGeneBankSlotWriteRules` 统一空槽创建/移除/减量/合并写入准备并保持失败补偿/恢复门禁；模板保留完整 RGBA 花色（Alpha 默认 255，旧载荷兼容）；保护切换回执严格校验载荷字段/类型/身份/前后状态/修订/事件契约/指纹；`BankMatchesInventory` 使用单次地址索引；受保护记录合并由 Host 明确拒绝，受保护手动取出需显式手动意图与确认令牌，部分取出保留保护，客机无写入权限；`RealRemoteWritesEnabled=false` 保持。自动化覆盖纯逻辑/规划器/恢复/API 权限；真实游戏库存/UI/双机/存档/性能待 B10。

### 收获与移除

- 每日成熟与授粉前观察有明确绑定的原版枯死 Crop，提交 Core-only 生物死亡事务，不移除实体或改变材料数量。清除枯死植株仍复用现有联合移除事务；尚未登记死亡时在同一 Core 候选中补登记。死亡证据在实体写入前复核。Core Tests #1897 通过；Host 完整构建、实际实体恢复及特殊原版入口兼容待综合验收，不再主动扩大死亡模块。
- Crop.harvest 前置入口接入联合收获事务；生产入口仍有明确支持范围门禁，不得把 Core 多产物计划能力误写为所有原版路径均已开放。
- 收获物以新的材料批次身份登记，继承母株体细胞遗传信息；数量、品质、花色和物理槽位分别核验。向日葵主产物为首件花朵，不将原版随机种子数量当作额外花朵或无遗传种子；仅交付已形成的授粉周期子代，使用实际注册种子对象标识。每日与直接成熟收获复用同一授粉/受精调度方法，已有结果不重抽，未完成结果不允许收获。
- 再生收获保留同一植株身份并应用原版再生状态；非再生收获同步移除实体并结束 Core 生命周期。
- 已支持的普通作物破坏路径使用联合事务；未支持路径阻止执行或保持隔离，避免遗传记录成为孤儿。

## 联合事务与恢复

授权与精确前置校验 → Core 候选及材料计划 → Host 物理库存核验 → 持久化必要恢复证据 → 实体变更 → 失败逆序补偿或成功复核 → Core 提交 → 检查点与证据确认。

种植、收获、植株移除、明确地面材料销毁及背包/容器批次与消耗共享同一 HostJointTransactionExecutor、会话门禁、联合日志、槽位观察和恢复协调，且统一复用 HostJointInventoryAdapter 的库存兑现状态机（Applying/Applied 日志状态、计划身份比对、前后库存投影验证及故障隔离）。HostHarvestInventoryAdapter 仅保留收获专用的物理扫描/守卫和提交后 Crop 恢复标记清理；各业务工厂提供精确实体证明、物理操作及补偿，不再复制通用库存事务状态机。SmapiJointPlayerInventory 仅提供精确槽位预检、物理写入和候选库存复核；在 Applying 持久化前完成预检，保持既有失败门禁。普通实体槽替换复用 HostSlotMutationBatch 的精确前后态写入、逆序补偿，在真实写入及恢复前重新核对实体引用、数量及指纹；未绑定结算载荷也不得在状态漂移后覆盖或恢复。恢复同时检查存档检查点、事务日志、实体标记、物理占用、材料绑定和库存投影。截断未持久化事务尾链时，除检查当前意图的前态外，还必须重新验证前序已提交事务的 Core 候选快照、完整回执链及该历史边界的物理库存投影；日志内的检查点指纹本身不能替代前序提交证明。若加载恢复需要移除已写入游戏存档的 Crop 标记，当前进程中的移除不代表已经落盘，必须保留联合日志，直到后续加载的存档证明标记清理已持久化；Core 已提交的日志前缀可继续作为后续事务链的基础。SaveLoaded 通过同一历史边界分析器确认最终 Core 回执、受影响库存及全部历史地块，且标记为空才删除已提交多事务日志，截断后的前缀复用该确认入口；回调后重新核对日志身份。首笔为收获时，仅在初始日志保留精确提交前检查点，并核对其指纹、存档身份与修订；持久化前缀中的历史材料查询保持只读，不开放旧修订的写入或补偿权限。旧日志缺少首笔前态时继续安全拒绝推断。仅最终持久化确认允许略过已完成的纯背包始祖登记地块检查：须匹配唯一登记事件、规范玩家槽地址、数量、材料身份及登记载荷；仍逐槽验证整个库存历史。未知业务及部分回滚不享受此例外。已提交死亡/工具破坏移除使用与事件载荷完全匹配的单地块删除计划、最终 Core 终态材料和真实地块检查；此证据仅用于最终确认，不用于恢复前态或重建 Crop。成熟、授粉、受精无需制造虚假库存事务；在后续联合事务或游戏保存前核验连续 Core 回执并登记精确后继检查点指纹。跨修订间隔的收获保留实际前态；部分实体补偿仍要求精确事务前检查点。读档只接受已登记的后继指纹，不由事件类型推断未保存状态。最终确认单笔与多笔复用同一入口；真实地块、当前存活材料绑定、物种和最终成熟回执一致时，允许种植后正常生长与收获后合理的再生倒计时。旧周期成熟前态不能冒充再生后态；此只读条件不用于补偿，回滚快照保持严格。最终检查点已证明全部事务提交时，允许同一主机背包内换位、已支持普通地图箱子的完整材料转移及旧槽复用：依据材料身份串联已提交计划、核对最终 Core 数量与终态、当前有效槽位，田间保留精确地块投影，并继续要求无残留标记；该最终材料对账不授权跨容器历史回滚、拆分或合堆。正常保存前复用最终确认入口只读预检，Saved 后须从主存档主玩家 modData 读回精确检查点和本次唯一保存标记，并再次核验同一完整日志及实体库存，才允许清理；磁盘证据缺失、格式未知、预检失败或恢复冻结时保留日志，仍由 SaveLoaded 核验。恢复日志将超过 4 KiB 的 Core 候选和必要前态原文以 SHA-256 内容寻址、GZip 压缩并先于主日志落盘；相同原文只写一次，主日志更新仅引用，读取候选时校验长度和指纹。旧内联载荷可读；最终确认逐项复核快照，删除主日志后再回收关联及孤立文件。截断期间保留的文件不构成额外授权。前八笔历史达到阈值时转入独立追加归档，此后每笔只追加前一完成事务，主日志原子替换当前事务及计数、字节长度和链式指纹游标；读取验证授权前缀，未引用尾部不参与恢复。回滚先持久化较短游标，下一追加才截去孤立尾部；最终删除主日志后回收归档。会话内按授权前缀的 SHA-256 摘要复用只读历史条目；每次仍从磁盘读回授权字节，追加只解析新帧，较短游标重新解析，确认回调不得修改缓存证据。日志身份使用当前事务及认证游标，不再重序列化历史。HostRecoverySnapshotStore 统一负责不可变快照存储与清理；长候选可相对最近完整基准保存压缩字节差分，仅当计入文件头后至少节省 15% 且超过最低收益阈值才采用。差分不递归，基准和目标均校验精确原文长度与 SHA-256；前态仍可独立压缩，完整基准及差分仅在主日志清理后回收。移除固定历史笔数配额；库存和地块边界采用紧凑闭区间与求交，避免按地块展开全部事务边界。仅保留索引与归档字节长度的格式可表示性检查，无法追加时在实体事务开始前正常拒绝并允许保存；综合历史分析在地址观察前后复核同一日志与已保存边界，从该边界顺序校验各后续候选一次，复用已读取的历史证据，避免重复解码前缀；单笔历史查询和综合恢复仍使用同一候选校验规则。统一库存适配器固定只读基线与计划集合，复用构造时的投影，执行前后仍核验实际库存；收获工厂保留独立投影门禁，移除被投影覆盖的基线检查。单次日志查询复用条目、检查点及历史集合，回执连续性使用已有修订索引而非排序；不跨事务缓存验证结论。大规模归档读取与实际性能仍待验证。缺少完整历史证明时继续保留日志，不扩大既有受限恢复路径。混合、缺失、未知或不一致状态保留日志并禁止继续写入。恢复目标是最近有效存档，不承诺恢复全部未保存进度、任意第三方修改或磁盘损坏后的数据。

库存操作统一由 HostJointTransactionExecutor 使用精确物理槽描述（SmapiPhysicalItemSlot），全量转移保留原 Item 及身份，部分转移和显式合并使用 BatchJointPreparation、SmapiJointPlayerInventory、SmapiPlayerInventoryPreparation 与 SmapiWritablePlayerSlots 的现有候选、日志、写入和逆序补偿路径。普通/大箱子和迷你出货箱使用原版 Utility.ForEachLocation 扫描持久建筑内部；普通箱子与出货箱地址区分，排除临时生成地图、共享库存和冰箱。主机持有原版箱子互斥锁且物理列表、来源、目标及当前联合扫描确切匹配时允许操作。Shift+左键显式选择可合并批次（按目标容量及实际遗传规则核验），其他直接转移优先空槽，不自动合堆。动态列表追加失败恢复原列表长度。

原版常规货币商店的真实次日/当日库存及仅会话内回购托管纳入同一观察范围。回购展示代理独立于实际材料，ItemStockInformation.ItemToSyncStack 指向唯一权威 Item；购买直接从该实体作全量或部分转移，不使用绑定副本。出售与购买的余额、收益统计、商品行更新作为同一物理批次的附加可逆动作；原版次日转售左键及右键抽样规则保留，对进入转售的完整实际遗传批次保存其数量（不沿用原版可能把多件缩为单件的克隆行为）。若回购会话关闭而无真实次日库存，明确终止剩余临时材料。原版按 Name/Quality 的转售合并仅对未绑定普通物品生效，不得侵吞遗传批次。遗传转售库存不依赖商品索引同步键推断数量。

主/迷你出货箱待结算材料继续保有 Core 身份；通过菜单或原版建筑快捷入口全量/部分出货，主箱可撤回最后一件，迷你箱可取回。原版 Game1.newDayAfterFade 启动夜间任务前逐槽完成确定的联合消耗及未绑定等量结算物品置换，原版继续负责实际出货收款、订单回调、统计及清空。失败中断夜间入口并隔离，而非任由原版丢弃已绑定材料；主出货箱与临时回购未结算材料不得作为持久库存确认。当前已拦截的客机/玩家赠送路径拒绝受管理物品操作；不代表所有未支持原版/第三方入口或未装 Mod 客机均安全。后续 H12/H13 按公共联机契约收敛可信行动者、精确地址与会话请求，不创建独立恢复机制。

规范持久箱子、当日/次日真实转售库存按当前身份及数量参与已提交日志最终确认。纯库存旧存档边界仅认可规范批次计划、明确终止理由及实际持久材料，不许可任意跨容器历史补偿；主出货箱及临时回购地址只作为实际事务历史证据，不冒充持久存档。具体覆盖与验证状态见 REQUIREMENTS.md。

临时掉落使用 HostGroundSlotAddress（地图唯一名称与材料身份）及 SmapiGroundInventoryScanner 复用联合库存观察。SmapiGroundSlotMutation 复用精确空槽写入、全量转移和移除补偿；SmapiGroundPickupHook 接管绑定物品的 collect 以及 updateChunks 的明确移除结果。已提交的地面销毁仅在唯一事件与计划、Core 终态及实际地面空地址一致时可参与最终确认，允许混合已验证的背包换位；不扩张历史回滚和实体重建授权。HostGroundSaveOmissions 将普通地面材料的地址、身份和数量与原 Core 检查点指纹、时间绑定，在同一主存档中暂存（不保存实体）；最终确认校验真实保存的同一证明，加载时确认材料不在当前观察范围后确定性投影销毁终态，不修改继续运行的会话。待处理事务链未完整确认时不得用投影覆盖检查点；特殊重要物品不走省略入口。临时掉落保存边界遵循 [PERSISTENCE.md](../../Docs/PERSISTENCE.md)，普通及强制镰刀全部遗传产物、Grab 额外主产物、授粉子代和普通副产物已接入地面生成；Grab 首件仍使用精确背包槽。普通地面副产物使用同一写入和补偿适配，日志地址仅用于交付证据，不绑定材料、不修改原版拾取及存档机制；最终确认复用真实保存标记，未知尾链仍保留门禁。需求状态见 REQUIREMENTS.md。

## 多人背包观察

`SmapiRemoteInventoryObservation` 按可信 sender 解析实际在线 Farmer、当前地点与真实 Items；仅读取含空槽的完整当前背包，双采样验证列表和实体引用、数量与指纹。`HostRemoteInventoryObservation` 与 Core InventoryScan、InventoryRevisionTracker 复用单玩家观察修订及跨在线背包去重，向认证申请者投影有限的自身材料视图，`HostNetworkSession` 在既有队列内调度，客机复用 GeneticClientCache，不重新执行物理操作。无法观察、保存/恢复、会话失效均不授予操作权限。生产 A2 的本地主机写入、全量移动、拆分合并及恢复链不改变；未证明远端 NetFields 广播、竞争和存档边界前，远端业务入口继续拒绝。具体写入门禁见 [MULTIPLAYER](../../Docs/MULTIPLAYER.md)，验证状态见 REQUIREMENTS.md。

## 多人协同事务最小闭环

通信门禁与业务门禁分离：`SmapiNetworkAdapter` 的 `SessionReady` 仅覆盖会话/保存挂起/peer 通信与既有证据接收，`BusinessReady` 覆盖本地/自动事务与新远端请求授权。在途远端事务仍通过 `HostSaveSession` 外部门禁阻止本地/自动/其他远端事务推进 Core 修订，但所属客机合法执行报告可在 `SessionReady` 下抵达协调器，并在 `SessionUsable` 允许时经 Host 独立观察提交既有 Core 候选；保存冻结、隔离或恢复冻结期间可以记录/隔离已知事务证据，但不恢复授权或 Core 提交。`HostNetworkSession` 不丢弃冲突执行证据（相同证据幂等、不同证据交协调器安全裁决），已完成拆分请求的重复发送及客户端 `Kind="query"` 历史查询均按查询语义交 `HostRemoteSplitService` 只读查询协调器最新状态，不创建候选或授权；`HostNetworkClient` 在同一 Host 会话重新认证后按当前连接代际重传有界未确认执行证据（含过期 Uncertain），不重新执行/签发授权，Host 会话变化时清除旧缓存。客机本地单调时钟维护连接窗口，不比较 Host 绝对 `ExpiresAt`；Host 仍以自身时钟权威判定租期。

`HostRemoteTransactionCoordinator` 按「Host 权威协调、所属客机受控执行、Host 独立验证」承载规范拆分闭环：签发授权前复用 BatchInventoryPlan.FindSplitSource、InventoryScan、PhysicalInventoryGuard 与 InventoryTransactionValidation 核验材料身份、数量与槽位前态，原位减量槽位后态期望继承前态物理指纹与稳定属性指纹，新拆分材料物理指纹留待执行产生、稳定属性约束必须继承真实来源物品；客机执行成功仅记录 Executed，Host 经 SmapiRemoteSlotObservation.ReadHost 原始观察（不做生命周期解析，兼容 Core 提交前的新拆分材料）重新计算稳定属性指纹并核对后态、材料身份、数量及客机报告一致性后才经同一 Core 事务存储提交，事务标识复用 GeneticHostProtocol 的 `peer:…:requestId` 方案并作为 Core 回执键。首次授权把规范化 RemoteSplitRequest 的 SHA-256 摘要与 Actor、RequestId、TransactionId 绑定；重连或连接级去重缓存清空不能绕过内容摘要比较，相同 RequestId 不同内容一律拒绝。A3.3-B 增加全局保守串行与槽位/材料占用冲突检查：未终态事务期间拒绝新授权，并通过 `HostSaveSession.SetExternalGate` 阻止本地/种植/成熟/授粉/收获等事务推进 Core 修订；Core 修订漂移、提交失败或异常进入隔离并释放候选。证据缺失且仅观察前态时任何固定超时都不构成拒绝依据，保持待确认并周期只读复核；迟到后态同步可经独立观察提交；Uncertain 证据优先于租期判断，无论是否过期都保留并隔离而非解释为未执行，过期也不丢弃执行失败证据；冲突/不确定/不同证据、声称已执行但观察漂移、属性篡改或提交冲突进入隔离（经既有 save.BlockTransactions 阻断写入）；迟到消息不重开终态，已拒绝终态收到已执行/不确定新证据升级隔离；已拒绝事务墓碑裁剪后出现迟到 Applied/Uncertain 仍升级隔离、保持幂等并调用既有隔离门禁，`HasUnresolvedTransaction` 将墓碑隔离纳入保存边界识别；已提交墓碑继续保留 Core 回执与历史提交幂等，不撤销回执。回执查询严格绑定行动者/请求/事务身份与规范化请求摘要，非所属玩家不能借 Core 回执查询；终态裁剪后已提交/已拒绝转入保留请求摘要与必要安全裁决状态的有界墓碑（上限 1024，达上限拒绝新授权），不恢复旧请求执行权；待确认复核按 1 秒最小间隔节流。

拆分请求与受控执行：`RemoteSplitRequest` 仅表达槽位、数量与来源预期绑定/数量/指纹，经严格编解码与 Host 真实观察核对；`HostRemoteSplitService` 在 Host 侧生成 Core 候选、Host 派生输出材料身份与授权；`HandlePacket`/`Handle` 通过封包 Kind（`request`/`query`）明确区分新事务申请与历史查询：查询仅按行动者/RequestId/规范化摘要调用协调器 `Lookup`，命中返回当前裁决（进行中状态归一为 Pending，不返回授权载荷），未命中立即拒绝且不观察、不准备候选、不派生材料身份、不签发授权；重连后同一数据摘要的合法查询不因连接缓存清空而改变语义，在途事务业务门禁关闭或保存/隔离冻结时仍可取得既有状态但不恢复写入/提交权限。`HostRemoteSplitExecution` 验证授权唯一规范拆分形态、所属玩家、真实槽位、类型、绑定、数量、前态指纹及 Host 来源稳定属性约束，保留来源原实体及数量守恒，复制原版属性/允许的非遗传 ModData 并写入 Host 授权的目标身份，复用 HostSlotMutationBatch 逆序补偿；属性/类型/ModData 漂移拒绝执行，补偿结果无法证明时报告 Uncertain，Host 优先隔离而非按未执行处理。`HostNetworkClient` 仅接受本玩家、身份与规范形态一致的白名单授权，跨重连保留有界执行去重；`SmapiRemoteSplitExecutor` 仅操作当前所属客机真实 Farmer.Inventory（拒绝主机玩家或替换全局玩家）。生产 `RealRemoteWritesEnabled=false`：`ModEntry` 注册的拆分处理链在门禁关闭时返回 `Unavailable`，客机 `execute` 委托为 null，不签发授权、不开放普通玩家入口或调试写入命令。SMAPI Saving 没有取消原版保存的接口：`OnSaving` 不抛异常假装取消，而是先挂起网络、保留已收到证据并将未终态事务转待确认；存在未收敛（含已隔离及墓碑隔离）远端事务时冻结 Host 会话且不暂存新检查点直到重新加载，保存期间跳过租期推进与待确认复核；冻结/隔离期间既有事务证据可被收集但不会提交或重新授权；无跨存档网络事务日志。不构成通用分布式事务系统，不修改既有单人及主机本地库存事务，真实双机与保存持久化证据仍为开放写入前置阻塞。

## 多人普通田间生命周期（A3.4 软件实现，门禁关闭）

- A3.4-A：客机本地入口对明确映射的普通种子提交始祖登记/种植意图，不替换 `Game1.player`/`currentLocation`、不本地生成 Crop 或决定遗传结果。`SmapiRemoteFieldWorld.ObservePlayer/ObservePlantSite` 供 Host 只读观察远端 Farmer 槽位/位置/工具与加载地图土壤；`HostRemoteFieldService` 复用 `HostFounderCandidateSelection`、初始群体/花色、`FounderInventoryPlan`、`PlantingPreparation` 与守卫/校验生成 Core 候选和 `HostFieldAuthorization`。客机 `SmapiRemoteFieldExecutor` 仅在授权下写自身种子绑定或按精确数量扣减/移除种子；Host `SmapiRemoteFieldWorld` 驱动先在权威地块创建并绑定 Crop（记录精确可逆状态），再独立核对客机库存后态与 Host 田间实体提交 Core；失败可证明时回滚，不可证明或修订/提交失败进入隔离。
- A3.4-B：客机 Grab、普通镰刀、强制镰刀收获意图由 Host 核对工具/位置/Crop 绑定、成熟周期、授粉/受精结果与完整背包容量；复用 `HarvestPreparation`/`HarvestFlowerColorPlanning` 及既有周期逻辑，多产量、花色、再生、已形成授粉子代与普通未绑定副产物保持 A1 语义。Grab 首件由客机在授权下创建绑定新物品并交付自身空槽；额外遗传主产物、授粉子代、普通副产物由 Host 物理驱动交付 Host 地面精确 Debris；镰刀/强制镰刀全部产物由 Host 直接执行并独立验证后提交。`ModEntry` 在 Host 本地业务门禁被远端在途事务暂时关闭时保留生命周期/成熟待补处理并同日补跑；不新增地面跨存档持久化。
- A3.4-C：`field.remove` 区分工具破坏与枯死死亡并由 Host 驱动精确移除 Crop、复用 `PlantRemovalPreparation` 生命周期；`ground.pickup` 全量拾取保持材料身份且不制造虚假 Core 事务（Guest 受控接收同身份物品、Host 移除权威地面实体并独立复核）；`ground.destroy` 仅凭真实地面观察/原版移除证据触发 `MaterialDestructionPreparation`，未知缺失拒绝。普通未绑定地面物品仍走原版行为。生长、成熟、突变、花色、自然授粉及受精仍仅由 Host 调度，客机不独立推进 Core 周期。
- 生命周期延后与恢复边界：远端在途事务关闭 `save.CanBeginTransaction` 时，`OnDayStarted`/成熟/花色等不会永久跳过；日更在门禁恢复后补跑一次并按日去重。A3.4 未新增独立恢复框架或主机联合恢复日志覆盖远端混合实体；未证明的混合变更只进入待确认/隔离并阻断写入，保存开始冻结 Host 会话。真实双机、NetFields 同步和真实保存持久化未验收，`RealRemoteWritesEnabled=false` 期间不开放真实写入。
- A3.4-R1 定向修复：`HostRemoteTransactionCoordinator.Field.cs` 的 `IssueField`/`IssueManaged` 在 `driver.ApplyHostField()` 返回 `RecoveryRequired` 时将授权/候选/驱动条目写入既有 `fieldLedger` 并调用 `QuarantineField`，保留事务/请求摘要/行动者及驱动证据；历史查询、重复请求拒绝、`HasUnresolvedTransaction`/保存冻结与迟到证据处理沿用既有账本隔离语义，不新增平行恢复框架。地面拾取 Debris 同步顺序仍为双机待验证项。

## 多人容器、商店/出货与消耗（A3.5 软件实现，门禁关闭）

- 复用共享协调器字段账本：新增 `HostRemoteManagedAuthorization.cs`（`IRemoteManagedAuthorization`）让字段与 A3.5 授权共用 `fieldLedger`、墓碑、隔离、历史查询、请求摘要、串行及保存冻结；`HostRemoteStorageProtocol.cs` 定义 `RemoteStorageRequest`/`HostStorageAuthorization` 严格规范编解码/摘要与操作白名单 `storage.container.transfer`、`storage.shipping.deposit`/`withdraw`、`storage.shop.sell`/`buy`、`consume.food`/`gift`/`drop`/`destroy` 及 Host-only `storage.shipping.settle`/`storage.shop.retire`。`HostNetworkWire`/`HostNetworkSession`/`HostNetworkClient` 复用 `request`/`query`/`authorization`/`execution` 封包、载荷哈希去重、连接代际、重连重传与独立历史查询；`SmapiNetworkAdapter`/`ModEntry` 接入生产路由。
- `HostRemoteStorageWorld.cs` 提供容器完整槽位/位置/访问/mutex/容量/共享或独立钱包、普通 NPC 赠礼目标快照及 Host 变更计划/驱动接口；`HostRemoteStorageService.cs` 复核认证行动者真实观察，复用 `BatchJointPreparation`（拆分/合并/部分消耗）、`MaterialDestructionPreparation`、`InventoryScan`、`PhysicalInventoryGuard`、`InventoryTransactionValidation` 生成并验证 Core 候选，Host 世界提供权威金额报价；整批转移与地面丢弃为物理-only 不造虚假 Core 事务；Host-only 夜间出货结算（reason=shipping，等量未绑定载荷置换）与临时回购退出（reason=buyback-expired）复用同一账本与隔离门禁。`HostRemoteStorageExecution.cs` 为所属客机提供纯逻辑受控槽位执行器（移除/减量/原位移交/新建/合并），仅在成功后调用受控接口兑现一次食用/赠礼副作用；不决定材料身份、金额或终局。
- 生产阻塞与门禁：远端原版箱子/出货箱 mutex/访问权、`Farmer.CursorSlotItem` 可观察性、客机本地 `ShopMenu`/临时回购菜单/共享与独立钱包及食用赠礼等原版副作用执行权威、远端库存/商店/出货随主存档落盘重载均未证明，故生产使用 `BlockedRemoteStorageWorld`（查询仅读既有账本、新请求在门禁关闭时由 `ModEntry` 返回 Unavailable，`SmapiNetworkAdapter` 客机 `storageExecute` 保持 null）；不新增并行金币/钱包/商店系统，不开放真实写入或调试绕过。`RealRemoteWritesEnabled=false` 保持关闭；纯逻辑/内存替身测试不代表真实原版行为或双机实机验收。
- A3.5-R1 定向修复：`HostNetworkWire`、`HostNetworkSession` 与 `HostRemoteFieldService`/`HostRemoteStorageService.HandlePacket` 严格校验外层 Operation 与内部规范请求一致，不一致 request/query 在任何观察/候选/账本/授权/物理或经济变更前拒绝；`RemoteFieldSlotObservation` 分离玩家 48 槽 `Valid()`/`ValidPlayer()` 与容器 `ValidContainer(capacity)`（上限 128），`RemoteStorageObservationRules.ValidContainer` 及容器前态校验传入真实容量；`SettleShipping`/`ExpireBuyback` 在 128 槽满容量边界增加最终观察确保终止；生产协调器 `ApplyHostField`/`VerifyHostAfter`/`TryRollbackHost` 增加异常安全包装，仅完整前态可证明恢复才回滚返回 Rejected，中途异常或补偿无法证明进入既有账本隔离/Quarantined。测试 `FakeDriver` 改为独立保存槽位前态快照并验证完整恢复。

## A3.6 授权视图同步、生命周期与保存边界收口（软件实现，门禁关闭）

- 授权视图：复用 `HostRemoteInventoryObservation`、`InventoryRevisionTracker`、`GeneticClientCache`/`GeneticSynchronization` 与 `GeneticHostProtocol`。完整视图与新增严格规范化 `RemoteInventoryDelta` 同时携带 Core/Physical/View 三项修订；同连接优先发送增改删差量，无法形成合法差量时回退完整快照；`inventory.observe.full` 强制完整快照用于缓存失效/过期后的有界刷新（单在途、1 秒冷却）。客户端严格校验握手存档/运行时、会话/连接、作用域/行动者、基础视图修订与载荷规范化，拒绝旧快照、乱序/错误基础修订、跨会话/跨存档/非法载荷；失败清除无效缓存并在下一个允许窗口请求完整快照，不应用部分状态。事务终态结果或待确认裁决变化标记客机视图需主动刷新，`Drain` 推送 `Kind="view"` 只读视图（优先差量）；事务最终结果、客机本地库存变化与重连触发刷新；缓存未初始化/失效/过期时 `HasUsableView` 为假，生产受管理入口保持安全拒绝。`HostNetworkClient` 提供 `ViewChanged`/`RequestViewRefresh`，`SmapiNetworkAdapter` 与 `IGeneticsHostApi` 提供最小只读视图快照/刷新/变化通知；不开发 UI，视图仅只读投影。
- 生命周期修复：客机不同业务操作拒绝复用 RequestId；结果封包 Operation 必须匹配已记录原始请求，Host 执行回包校验请求身份/操作/状态；终态显式合并（Committed/Quarantined 不被迟到 Pending/Authorized/Rejected 覆盖，Rejected 只允许升级 Quarantined），迟到重复授权不重新执行；旧连接/旧 Host 会话 `SessionMismatch` 清除 Ready/视图缓存并要求重新认证，旧缓存不迁移；重连后执行证据继续按原报告重传但按 Host 速率额度分窗限速，剩余证据保留队列；连接级 `Clear` 保留仍需查询/裁决的请求及执行证据；队列/请求/执行/墓碑容量耗尽安全拒绝，不静默淘汰历史证据。
- 跨玩家与保存：离线/未加载/不可观察库存不视为不存在；在线背包观察仅做局部跨玩家重复校验，不宣称全局唯一；普通共享箱子/容器按唯一地址只扫描一次，主出货箱按实际所有者地址、迷你出货箱共享/独立钱包区分列表；远端观察失败不签发新授权，生产容器/商店/出货/消耗继续使用阻塞世界保持拒绝。保存开始无条件挂起网络、清空排队业务请求与连接视图但保留协调器在途证据并转待确认；存在未收敛/隔离事务时冻结 Host 会话直到重载，`Saved` 不解除恢复冻结；正常保存/重载重新握手并重新观察视图，旧会话缓存与授权不迁移；不新增跨存档网络日志或恢复框架。SMAPI `Saving` 无法取消原版保存。
- A3.6-R1 定向修复：视图 `ViewChanged` 通知前原子提交缓存、视图、最高接受修订、有效期与刷新状态；同一连接代际保留最高已接受修订下限，缓存失效后旧快照/同修订重放不能恢复有效缓存，仅严格更新完整快照可重建且仅真实会话/连接代际变化重置；在途只读观察复用 `QueueMs` 有界超时（3000ms）、当前连接内冷却重试、超时失效旧视图并忽略迟到旧响应、保留在途期间新增刷新需求；Host 主动推送前校验当前认证会话/连接/租期与 `MaxViewBytes` 长度限制且仅在可发送时更新 `LastView`；`SmapiNetworkAdapter` 只读视图查询/刷新入口核验客机身份、屏幕、世界/存档、保存状态与 Host peer 连接。
- 验证：Production Tests 778/778 通过（A3.6 新增 17 项 + A3.6-R1 新增 7 项定向回归），Host Release Rebuild 25 个既有 nullable 警告/0 错误；`RealRemoteWritesEnabled=false`，真实双机/分屏/无 Mod/真实同步与真实存档重载仍待实机验收，不宣称 H12/H13 闭环。

## A3.7 稳定性与代码收敛（真实写入关闭）

- 花卉联合事务：`JointInventoryTransaction` 对 `core.harvest.flower:` 计划依据权威 harvest 事件、母株身份、成熟周期、`PollinationOffspringRegistration.MaterialId`、保存的受精回执及候选 Core 材料严格区分花朵主产物与合法子代种子；花朵输出必须由 `HarvestFlowerColorPlanning` 验证颜色，合法子代种子必须无花朵颜色、数量 1、品质 0、身份/物种与候选材料一致；未知新增产物、不完整事件、伪造子代、缺失颜色或错误种子颜色拒绝。`Begin`、`Recover` 与现有 Host 准备/恢复路径共用基础角色判定，不改变遗传表达或授粉概率。
- 保存失败冻结：`HostSaveLifecycle.RunSave` 将保存前检查（游标归还、临时回购/出货库存）与 `StageCheckpoint` 统一到失败冻结路径；任一异常清除待确认状态、保留既有日志、不伪造暂存成功，Saved 不解除失败会话写入冻结，重复失败幂等，恢复检查点冻结保持。
- 运行时与观察：启动冻结后 `RuntimeRevision` 增加 `rules` 组件承载 `EffectiveRuleFingerprint`，未冻结/无指纹不开放网络会话；`HostNetworkClient` 初始自动观察与主动刷新共用单在途观察入口，不覆盖在途请求身份并保留在途刷新需求。
- 公共逻辑收敛：新增内部 `HostHarvestPlanPreparation` 统一本地/远端稳定收获产物 ID、单/多产物与花色规划；`ModEntry.TryPrepareHarvestCycleCore` 统一收获成熟周期/授粉回执/候选采集（保留本地位置与远端行动者/地点校验差异）；三个 Remote Service 共用状态映射、查询归一、终态与授权摘要/槽位派生；`HostRemoteStorageService` 抽取 `SettleShipping`/`ExpireBuyback` 共同观察、槽位筛选与材料校验；移除经核查无调用的内部方法（`SmapiInventoryScanner.ScanPlayer`、`SmapiContainerDiscovery.Discover`、`SmapiGrowthBaseline.Project`、`HostRemoteFieldOperations.UsesGuestInventory`、`HostRemoteStorageOperations.ValidContainerKind`、`RemoteStorageObservationRules.MatchesBoundSlot`、`HostNetworkSession.AuthorizeField`）。
- 有限性能：`SmapiHarvestSlotPreparation.Observe` 输出本次快照/观察，`SmapiHarvestTransaction` 复用首次准备结果移除立即重复扫描（独立写前复核、适配器投影验证、补偿/恢复观察保留）；批量花色规划单次恢复候选 Core。D3 容器地址索引经评估未实施高风险改动；无实机性能数据，不声称 C29 全面完成。
- A3.7-R1 定向修复：查询未命中（未知/非所属）与受控业务请求排队超时（含重连重复申请）返回非业务终态 `Unavailable`，业务层查询校验失败、摘要不符或跨操作冲突返回非终态 `Conflict`，入队前的无效载荷处理见 [联机协议](../../Docs/MULTIPLAYER.md)；仅匹配原请求身份/操作/摘要的真实业务裁决形成终态并确认执行证据，查询不推进过期授权状态。花卉联合事务补齐完整遗传结构（含 `Chromosomes` 副本数）、规范事务 ID、事件负载指纹、母株/周期/移除或保留状态、完整授粉回执/子代交付与兼容母株规则指纹校验；候选子代与受精回执仍精确比较身份与完整结构。Host 前向/部分恢复补齐规范身份与负载指纹校验，复用 Core 现有派生/比较方法，不改变事务 ID、存档格式或遗传规则。
- 收获事件的 `adapterId` 用于物种映射（`stardew`），`plan.AdapterId` 用于库存地址（`stardew.inventory`）。`HostHarvestIntentPlan.ValidateEffects` 核对本地主机预检时的花卉负载指纹并复算花色。前向和部分恢复从日志分别核对映射标识和库存计划，不能用库存标识替代物种映射标识。A3.7-R2 的验证范围见 [测试说明](../../Docs/TESTING.md)。

## A4 生命周期与生产入口（自动化与构建通过，实机待验收）

- 容器/销毁：`SmapiContainerHook` 阻止包含受管理物品的箱子销毁/内容倾倒、含受管理作物花盆及含受管理输出的机器爆炸/移除吞料；普通空容器与搬运保持原版。共享箱、冰箱、第三方/自动化容器仍未支持，客机写入保持关闭。
- 种子制造机与机器输入：`SmapiMachineHook` 拦截 `Object.performObjectDropInAction`/`PlaceInMachine`/`ConsumeInventoryItem`，全部受管理输入消耗经 `HostJointTransactionExecutor` 联合事务（`reason=processing`）；普通机器输出保持未绑定。原版 `(BC)25` 种子制造机正常同物种种子产物使用 `ClonalProductionPreparation` 与 `ExecuteClonalProduction` 消耗输入、在机器 `heldObject` 输出槽原位绑定克隆产物并保留原版时间与 1–4 产量；混合种子/远古水果等特殊产出按原版保留未绑定；未绑定但映射的收获物先经始祖登记再进入同一流程。`machine:<location>:x,y/held` 作为持久槽位参与观察、补偿、前向恢复与最终确认。
- 花盆：`HostPlantSite` 统一解析普通地块与 `IndoorPot.hoeDirt`；`IndoorPot.performObjectDropInAction` 接入普通种植事务，`pot-crop:x,y` 与地块地址独立，扫描/生长/成熟/花色/授粉候选/收获/移除/标记恢复/最终确认复用普通 Crop 逻辑。花盆销毁/爆炸保护；客机花盆请求当前阻塞。
- 祝尼魔：`Crop.harvest` 祝尼魔路径由 Host 权威预检（`HarvestSlotGuard.IsJunimoHarvest`），全部遗传产物预留并写入祝尼魔屋输出箱 `stock:junimo-hut:<guid>`，普通副产物沿用地面路径；满箱阻止收获不吞料；再生/非再生状态、标记恢复、最终确认与前向恢复接入，真实祝尼魔同步待验收。
- 蘑菇/无性物种边界：仅具有纯 Clonal 规则且 item/harvest 映射一致的收获物（如基础蘑菇）进入背包时登记始祖；Core `ClonalProductionPreparation` 支持后续克隆。原版蘑菇洞/蘑菇原木无输入亲本，新产出不构造隐藏亲本或新培育玩法，进入背包时初始化/保留身份；真实内容映射与实机待验收。
- 测试与门禁：Production Tests 857/857 通过，Host Release Build 成功（14 警告/0 错误）；`RealRemoteWritesEnabled=false` 保持，真实双机/实体/存档验收延后。设计状态唯一来源见 [REQUIREMENTS](../../Docs/REQUIREMENTS.md)。

## A5 Core 契约适配与生产回归（自动化通过，实机待验收）

- A5 未扩大 Host 功能边界、事务/恢复实现、联机协议或原版容器/机器范围；`RealRemoteWritesEnabled=false` 保持。既有始祖登记、种植、成熟突变（含可选 `MutationStabilityRule` 门槛）、自然授粉、普通/再生收获、花盆、祝尼魔、种子制造机克隆、普通机器消耗、库存堆叠/拆分、存档恢复及多人协调入口均按 Core 旧契约重新回归。
- Core 侧必要适配：`ClonalProductionPreparation` 拒绝非法时钟且不准备事务；稳定键序快照、生命周期不可变快照复用与表达/突变校验不改变 Host 事务身份、存档格式或业务授权条件。内容包新增可选 `MutationGates` 字段，未配置时既有内容/有效规则指纹不变。
- 验证：Production Tests 881/881 通过（0 失败、0 跳过），Host Release Build 成功（14 个既有 nullable 警告、0 错误）；未查询 GitHub Actions。自动化与构建不代表真实双机、真实机器/花盆/祝尼魔/实体/存档或综合实机验收。

## A6 公共 API 与扩展契约（候选，自动化通过，实机待验收）

- Host 公共 API：`IGeneticsHostApi` 版本升至 `0.2.0-alpha`，新增 `GetStatus`（初始化/存档会话/多人角色/写入能力/`RemoteWritesEnabled=false`）、`GetResources`（当前已提交 Core 只读资源）、`GetMappings`、`GetEvents`、`SubmitOperation`、`RegistrationCompleted` 与 `SaveSessionChanged`；保留既有 `RegisterStartup`、`GetQuery` 与客机只读授权视图/刷新/通知。`StartupApi` 仅接受已安装模组所有者；未初始化/无存档/客机/无写入能力时返回明确状态，不暴露内部事务执行器、恢复日志或可写存储。
- 宿主操作入口：`SubmitOperation` 当前仅支持映射背包槽始祖登记与遗传材料堆叠拆分/合并，复用既有 `SmapiFounderBootstrap` 与 `HostJointTransactionExecutor` 权威事务；同存档请求 ID 与内容相同时返回复用，不同内容冲突拒绝；失败/不确定状态按既有门禁冻结写入并返回 `RecoveryRequired`。未来育种台/工程设备需先实现宿主权威事务，不提供空实现。
- 事件通知：`StartupApi` 维护当前存档事件会话，仅发布已成功提交事务的领域事件；本地种植/克隆/收获/移除/消耗/合并拆分/始祖登记/成熟/授粉/受精/死亡等已接入提交点发布事件，订阅者异常被隔离；资源注册完成与存档会话状态变化通过专用生命周期通知。事件为会话内非持久通知，不保证跨读档/重启重放，恢复过程不重放历史事件。`RealRemoteWritesEnabled=false` 下远端事务不产生生产成功通知。
- 资源与映射：主玩家存档打开时创建基于已提交 Core 存储的只读 `ResourceSession` 与 `CommittedResourceReader`；关闭/切换存档撤销读取；客机不开放主机资源写入。`GetQuery().GetCatalog()` 同步提供 Core 定义/规则/映射快照。
- Core/Host 边界：Core 增加公共查询/预测/稳定性、扩展生命周期定义与物种策略注册；Host 仅做适配、权限、事件投影与既有事务入口，不重新实现遗传计算或并行事务/恢复/联机协议。Content Patcher 最终资产映射仍未接入；A6 未新增运行时依赖或框架接入。
- 验证：Production Tests 893/893 通过（0 失败、0 跳过），Host Release Build 14 个既有 nullable 警告、0 错误；`RealRemoteWritesEnabled=false` 保持。自动化与构建不替代真实双机、真实游戏实体/存档或综合实机验收；未进入 A7/Base，不声明 Core/Host 最终冻结。

## A7 Core/Host 最终收敛与冻结候选（自动化通过，实机待验收）

- 集中审查修复：`ModEntry.OnSaveLoaded` 失败路径统一 `CloseSave` 关闭存档会话/资源/事件并清理运行引用，客机加载同样清理旧主机引用；`TryRegisterFounders`/`SubmitHostOperation` 对 `RecoveryRequired` 优先阻断写入而非按普通校验拒绝；`OnSaving` 显式校验保存身份后暂存检查点；`SmapiFounderBootstrap` 初始扫描复用同一已提交状态恢复，避免逐槽重复恢复。`GetEvents` 统一按已安装所有者提供，文档与实现一致。
- nullable 警告处理：通过 `NotNullWhen` 契约标注（`CoreSaveState.TryRestore`、`GeneticsCore.TryRestoreSave`、`HarvestCropMutationMarkerCodec.TryDecode`、`HostJointRecoveryJournal.TryCollectJointHistory`）、可空适配器工厂委托签名、局部空值校验修复 14 个既有警告；未使用 null-forgiving、全局屏蔽或修改编译配置。最终 Host Release Build 0 警告/0 错误。
- 边界保持：Core/Host 公共 API 版本保持 `0.2.0-alpha`，CoreSaveSnapshot/TransactionCheckpoint v1 不变，不新增依赖/文档结构；`RealRemoteWritesEnabled=false` 保持，联机协议/协调器/权限门禁未修改；A7 时 Content Patcher 最终资产映射、未来物种玩法及 Base 玩法未实现（Base 独立工程随后在 B0.1 建立；B0.2 已实现最终资产映射与 Base 最小官方内容框架自动化候选）。A7 Production Tests 896/896 通过（0 失败、0 跳过），Core Release Rebuild 0 警告/0 错误；建立 Core/Host 冻结候选基线。当前 Core 进入开发冻结、Host 进入基础架构冻结、公共 API 软冻结，Base 架构及框架选型已确认；B0.1–B0.3 已建立 Base 独立工程、最小运行基础、官方最小遗传内容框架及 StardewUI Continued 最小只读 UI 浏览器（自动化验收候选，真实游戏、Content Patcher 与 StardewUI Continued 加载待验证），SpaceCore/GMCM 仅完成能力/必要性调查未接入，Base 完整玩法、持久化与其他第三方玩法框架集成尚未实施；Core/Host 生产源码与公共 API 未因 B0.3 修改，正式冻结与真实双机/综合实机验收仍待用户确认。

## 支持范围与维护

具体覆盖范围、未支持入口及验收状态以仓库级 [REQUIREMENTS](../../Docs/REQUIREMENTS.md) 为唯一来源。本文件不维护第二份状态表。局部库存扫描不能被描述为全世界库存或全局唯一性证明。特殊容器、果树、采集物、强制镰刀、祝尼魔及第三方特殊收获路径须逐项核查。Core Tests 不证明真实 SMAPI 保存、进程终止恢复、多人实机行为或游戏内兼容性。

架构见 [ARCHITECTURE](../../Docs/ARCHITECTURE.md)，事务见 [PERSISTENCE](../../Docs/PERSISTENCE.md)，联机见 [MULTIPLAYER](../../Docs/MULTIPLAYER.md)，验收见 [TESTING](../../Docs/TESTING.md)。

## 扩展边界

Host 负责游戏成熟时机、空间候选、蜂房及环境采集、自然授粉调度、实体变更、权威事务、恢复及联机权限；Core 决定遗传资格、概率及子代；Base 为官方基础拓展包（Official Base Expansion），与其他遗传学玩法拓展包处于同一架构层级，负责官方默认遗传资源、基础官方玩法与玩法平衡及玩法 UI，不承担向第三方提供通用玩法/持久化/网络/事务/插件框架的义务。必要定义与映射加载后基础生命周期不依赖 Base；Host 可依 Base 或第三方模组的真实需求扩展必要的游戏适配与公共操作，但不得反向依赖 Base，也不得为每种设备重复建设独立事务系统。未来不同实体按实际生命周期适配，不强制复用 Crop 状态机；机器复用现有事务。Base 可直接使用已确认的游戏机制与第三方玩法框架，但涉及受保护游戏实体、遗传材料及联合状态修改的操作必须通过 Host 正式公共操作接口；Base 可拥有独立玩法持久化数据但不得成为 Core/Host 第二权威来源（见仓库级 ARCHITECTURE.md、PERSISTENCE.md、MULTIPLAYER.md）。


## B5.3 科研贡献/技能/职业（2026-12-18，历史记录；Host 公共 API 未改；真实 XP 默认关闭）

- B5.3 本身未修改 Host 公共 API/事务/恢复/网络/存档格式与 `RealRemoteWritesEnabled=false`；`genetics-codex-v2`、SpaceCore 技能/职业注册与科研概览均在 Base 内实现；Host 仅作为只读事件/资源来源。B5.3 期间育种家费用折扣因 Host 无法权威校验 `FeePerItem` 报告阻塞，繁育专家产出/资源倍率因缺 Host 权威操作入口未接线，人工杂交无独立费用入口。
- 通用玩法权威策略与职业效果闭环由 B5.3-R1 实现（见下节）；`HostBreedingRequest.FeePerItem` 保留兼容但在已注册基础规则时必须匹配权威基础值，Host 重新计算实际费用/消耗/产出并比对预览期望字段，旧接口不得绕过权威规则。

## B5.3-R1 通用玩法权威策略与职业效果模块（2026-12-18，开发完成、自动化验收通过、实机验收待完成；API 版本仍为 `0.2.0-alpha`）

- **Host 新增/变更模块**：`IGeneticsHostGameplayPolicies.cs`（公共契约：操作/策略类别、范围、基础规则/策略定义、只读上下文、调整结果、报价与策略行、预览请求、注册表接口、`IGeneticsHostGameplayPolicies`）；`HostGameplayPolicies.cs`（`HostGameplayPolicyRegistry` 命名空间/唯一 ID/范围/容量/冻结；`HostGameplayPolicyEngine` 稳定排序倍率组合、BigInteger/4 位小数输入校验、金币最终总额半值远离零取整、材料/产出 10^-12 固定精度余数、冲突/缺失/异常/非法值/溢出拒绝与日志；`HostGameplayRemainderState`/`HostGameplayRemainderCodec` Core 扩展 `StardewGenetics.Host/gameplay-policy-remainders-v1` 版本 1、≤256 条、规范编码/严格拒绝损坏；`HostGameplayPolicyAccess`）；`StartupApi` 实现 `IGeneticsHostGameplayPolicies`、`HostApiCapabilities.GameplayPolicies`、初始化注册/冻结/预览权限与客机拒绝；`HostBreedingService`/`HostBreedingPlanner`/`HostBreeding.cs` 接入育苗与人工自交/杂交策略报价、预览/期望校验、余数候选写入、载荷与恢复白名单/金币证据兼容（含 `core.breeding.start`）；`ModEntry` 接入策略引擎、预览回调、种子制造机无性繁殖产出策略/额外产物/余数钩子与日志，仍不依赖 Base/SpaceCore、不识别职业 ID；物理适配 `SmapiPlayerInventoryPreparation`/`SmapiWritablePlayerSlots` 支持未绑定机器输出物品原位数量增加+绑定与精确逆序补偿；Core 仅最小兼容扩展 `PhysicalInventoryGuard.ForPlan`（未绑定受管理实体物品允许计划增量）与 `ClonalProductionPreparation.Prepare` 带宿主状态钩子重载；`IGeneticsHostApi` 能力位新增 `GameplayPolicies`，`HostBreedingRequest` 新增可选 `ExpectedGoldCost`/`ExpectedMaterialConsumption`/`ExpectedOutputQuantity`，版本保持 `0.2.0-alpha`。
- **玩法/事务语义**：基础规则仅由可信玩法模组注册（Nursery 费用/消耗/产出、ArtificialHybridization 费用；ClonalProduction 采用 Host 从原版机器读取的权威基础，仅允许产出调整策略）；策略只返回受约束倍率/生效状态，不操作背包/金币/遗传材料/存档；无匹配策略保持基础规则，未注册基础规则且存在策略时 fail-closed；多基础规则冲突拒绝；合法免费操作支持；育苗消耗 0 保留来源与最低必要资源（4 收获物可批量或逐次培育 5 株消耗 4），人工杂交批量费用 22.5→23 统一取整并拒绝伪造 `FeePerItem`/过期期望费用/金币不足；余数按玩家/操作/资源或产物类型/有效策略组合及版本与基础值隔离，跨天/保存读回保留、职业暂失冻结/恢复、配置或版本变化不继承；余数与金币/材料/产出在同一 Core 候选提交，复用既有联合事务/恢复日志/检查点/保存补偿门禁，预览/失败/取消不修改余数，不新建平行事务引擎；未验证的保存崩溃窗口/并发原子性不宣称保证。
- **Base/UI 接线与延期**：Base `assets/breeding.json` 新增 `HybridizationFee=10`；`GeneticsSkillConfig` 默认 0.75/1.25/0.8（其余中性）；`GameplayProfessionPolicies` 注册 4 基础规则+4 策略；`ModEntry` 获取/校验策略 API 与能力位、注册失败禁用 Base，职业状态仅经唯一 SpaceCore 适配边界读取并核对上下文玩家；`BreedingRuntime`/`BreedingViewModels`/`BreedingWorkbench.sml`/中英 i18n 以 Host 报价提供者显示基础/最终数值、倍率、策略说明/展开明细、未生效与阻塞并须重新确认；`ProgressionOverview` 如实更新育种家/繁育专家状态，基因工程师 B6、遗传学家 B8/B9 等延期；研究员科研 +25%、选育专家批次容量 +50%、技术解锁与既有可见性/存档/联机门禁保持。
- **验证与门禁**：Production 996/996、Base 181/181（0 失败/0 跳过；新增 `B5R1GameplayPolicyTests` 11 项与 `B5R1GameplayPoliciesTests` 5 项）、Core/Host Release Rebuild 0 警告/0 错误、Base/Solution 0 错误与既有 2 个 SpaceCore MSB3277 警告、`scripts/package-dev.ps1` 布局校验与 `git diff --check` 通过；真实游戏工作台/种子制造机/保存读回/崩溃窗口/SpaceCore/StardewUI/双机/长期性能与 B10 平衡未实机验证，保留 B10/专项门禁；`RealRemoteWritesEnabled=false`、真实 XP 默认关闭、不扩展 X01；详见仓库 `Docs/BASE_DESIGN.md` 2.6/26、`Docs/API.md`、`Docs/PERSISTENCE.md`、`Docs/MULTIPLAYER.md`、`Docs/TESTING.md` 与 Base README。

## B5.3-R2 定向收敛（2026-12-18，开发完成、自动化验收通过、实机验收待完成；公共 Host API 未变）

- **余数生命周期/诊断**：`HostGameplayPolicies.cs` 保留 v1 编码/键隔离/256 条上限/零清理/非零不逐出（无生效策略分支不删除当前基础组合键非零条目）/容量满 `host.gameplay_policy.remainder_capacity` fail-closed；容量诊断日志新增同资源冻结/玩家覆盖/零=0/非零不逐出/自动清理禁用与“当前注册表不能证明永久失效”说明；未新增玩家 UI 或可写维护 API，主动废弃非零余额语义待用户确认。`HostBreedingPlanner`/`HostBreedingService` 预览/拒绝/提交与恢复日志/金币证据边界不变。
- **受控克隆与库存保护**：`ModEntry`/`HostJointTransactionExecutor` 仅在 `core.propagation.clonal` 单一事件与规范载荷校验通过后走 Core `ForControlledClonalOutput`；`SmapiJointPlayerInventory`/`SmapiPlayerInventoryPreparation` 仅受控克隆路径允许已映射未绑定输出槽按计划增加数量并重新核验真实槽位原数量/指纹/绑定/映射/最大堆叠，`SmapiWritablePlayerSlots` 保持原位扩容+绑定+精确逆序补偿；普通 `PhysicalInventoryGuard.ForPlan` 恢复严格等量，不影响普通库存/普通机器/已绑定/其他第三方路径；`ClonalProductionPreparation` 宿主回调只可修改 `Extensions`，非扩展领域状态改动/异常/false 整候选拒绝。
- **验证与门禁**：Production 1005/1005、Base 181/181、Core/Host Release Rebuild 0/0、Base/Solution 既有 2 个 MSB3277/0 错误、打包/JSON/i18n/`git diff --check` 通过；真实游戏/保存崩溃窗口/SpaceCore/StardewUI/双机与主动余数废弃语义待专项/B10 与用户确认；`RealRemoteWritesEnabled=false`、真实 XP/每日汇总默认关闭保持；详见仓库 `Docs/TESTING.md` B5.3-R2 节、`Docs/PERSISTENCE.md`、`Docs/API.md`。

## B6.0 基因工程 Host 调查同步（2026-12-18，仅文档；未改 Host 源码）

- **现有模块与缺口**：`HostBreeding*`/`IGeneticsHostBreeding` 管理传统育种批次/虚拟槽/领取/`breeding-v1`，`HostJointTransactionExecutor`/`HostJointRecoveryJournal`/`HostSaveSession`/`HostSaveLifecycle`/`HostCheckpointStorage` 提供联合事务/恢复/保存门禁，`ModEntry` 订阅 `SaveLoaded/DayStarted/Saving/Saved/ReturnedToTitle` 并实现物理库存/时钟读取（`DaysPlayed*10000+timeOfDay`），`HostGameplayPolicies`/`IGeneticsHostGameplayPolicies` 提供现有三类策略与余数。**缺口**：无工程任务/公开操作/承载物 D12 模型持久化/工程策略/日内 `TimeChanged` 时钟接入；`HostBreeding` 的 `Ready` 为动态派生、任务状态仅 `InProgress/Claimed/Failed`、`breedingResults` 为内存缓存，不能原样用于 D12.7 的持久 `Processing/Ready/Claimed` 工程任务。`SmapiInventoryScanner` 仅主玩家背包，普通箱未完整纳入事务（`SmapiContainerHook` 仅销毁/倾倒保护）；`SmapiNetworkAdapter.RealRemoteWritesEnabled` 保持 `const false`。
- **B6.2/B6.3 设计边界（未实现）**：按 D12.7 复用现有联合事务/恢复/保存/虚拟槽/受管材料身份/策略冻结模式，新增（待批准）工程任务持久化与受限 Host 操作：权威无副作用预览；提交扣来源/空白载体/费用并锁方案/建任务；完成按游戏时间登记唯一结果/托管并置 Ready；领取失败保持 Ready、成功置 Claimed；重复幂等/冲突、缺依赖保留阻塞、故障/恢复证据；通用 `ProcessingDuration`/`OperationCapacity` 与工程操作/基础规则策略，提交时冻结策略结果；承载物复用受管身份/堆叠拆分/转移/守恒/容器/恢复；普通箱/特殊容器不支持范围明确拒绝。时钟语义（游戏日/游戏小时/跨日/睡眠/暂停/多人主机）需先定义并真实游戏核验，不假设 24 现实小时。真实 XP/远端写入门禁保持关闭；无 Base 的第三方仍可使用合法能力，不得绕过 Host 权威。
- **验证状态**：B6.0 仅文档，未 build/test，无新增 Host 代码/测试/实机结果；B6 任务/故障注入/恢复/存读档/权限/无 Base 测试列 [Docs/TESTING.md](../../Docs/TESTING.md) B6.0/G 节与 B6.2/B6.5；真实游戏保存崩溃/双机/时间/容器留 B10/专项。详见 [Docs/BASE_DESIGN.md](../../Docs/BASE_DESIGN.md) 28、[Docs/API.md](../../Docs/API.md) B6.0、[Docs/PERSISTENCE.md](../../Docs/PERSISTENCE.md) B6.0。

## B6.1 Core 交付后的 Host 模块同步（2026-12-18，Host 源码未改；E1–E7 已补充归档）

- **Core 新能力可复用点**：`GeneticsCore.InheritanceEngineering` 提供无副作用 `PlanExtraction`/`PlanEdit` 与候选 `CoreSaveState` 应用 `ApplyExtraction`/`ApplyEdit`，包含来源/载体消耗规划、空白资源 `ResourceRequirement`、独立身份模板/`Engineering` 家系/`EngineeringTrace` 与 `sg-inheritance-plan-v1:` 指纹；`CoreSaveState.Lifecycle` 增量提供 `FindCarrier`/`TrackCarrier`/`ChangeCarrierState`/`SplitCarrier`/`MergeCarriers`/`ConsumeCarriers`，`EngineeringTraces` 保存溯源，`InheritanceCarrierBindingCodec` v1 解析承载物堆叠数量/资源/载荷指纹；`GeneticsCore.InheritanceDefinitions` 提供冻结的载体定义/物种能力/跨物种兼容规则。Host 现有 `HostBreeding*`/`HostJointTransactionExecutor`/`HostJointRecoveryJournal`/`HostSaveSession`/`HostCheckpointStorage`/`HostGameplayPolicies` 模式保持不变。
- **B6.2 待实现（未改 Host）**：受限 Host 工程公共接口/能力位/错误码/请求指纹/幂等与冲突、无副作用权威预览、`Processing/Ready/Claimed` 持久任务与虚拟槽托管/领取失败保持 Ready、缺依赖保留阻塞、恢复日志白名单与保存门禁复用、提交时冻结策略结果；E5 背包/普通箱/种质库物理容器/绑定/自动合并保护与工程仅消耗背包（普通箱现有缺口本轮未闭环）；E6 世界时间契约/`TimeChanged` 或等效权威时间推进/24 游戏小时一日/睡眠晕倒/暂停离线/读档恢复/上取整 10 游戏分钟/跨日与多人实机核验（不改育种时钟、不直接 `DaysPlayed*10000+timeOfDay` 算术）；E2/E3/E4/E7 的 Host 策略扩展（工程操作/`ProcessingDuration` 乘法/`OperationCapacity` 整数加法分离编辑/并行目标/GoldFee 复用/载体消耗不可折扣）、保留旧接口与枚举值并新增能力标识、B6.5 统一 `0.3.0-alpha` 依赖契约（不承诺未验证二进制兼容）、无 Base 第三方可用且不暴露强制完成/直接改任务状态接口。Host 不依赖 Base/SpaceCore、不识别职业 ID；`RealRemoteWritesEnabled=false`、真实 XP 默认关闭保持。
- **验证/未验证**：B6.1 未修改 Host 生产源码或测试，Host Release Rebuild 0 警告/0 错误、Core/Base 回归通过（Production 1025/1025、Base 181/181、Solution 0 错误与既有 2 个 MSB3277 警告、`git diff --check` 通过，详见 [Docs/TESTING.md](../../Docs/TESTING.md) B6.1）；Host 工程任务/事务/恢复日志/故障注入/容器/真实时钟/双机/保存崩溃窗口/第三方加载均未实现/未验证，留 B6.2/B6.5 与 B10/专项；不宣称已支持或实机通过，不进入 B6.2。

## B6.1-R1 异步衔接调查同步（2026-12-18，Host 未改）

- **调查结论**：Core B6.1-R1 修复了提取/编辑同步事务完整性、预检无部分写入与旧公共签名保留；但同步 `ApplyExtraction/ApplyEdit` 仍在完成时重新规划并要求来源/目标/载体 active/stored，Host B6.2 若在提交时消耗输入、到期完成会失败。Host 现有 `HostBreeding*`/`HostJointTransactionExecutor`/`HostJointRecoveryJournal`/`HostSaveSession`/`HostCheckpointStorage`/`HostGameplayPolicies` 仅覆盖传统育种/现有策略/保存恢复，不足以直接支持异步工程；需 B6.2 新增任务三态持久化、冻结计划完成（Core 新最小 API 待批）、托管虚拟槽/领取、恢复日志白名单、世界时间与容器绑定闭环，防止重复完成/登记/领取不依赖内存缓存。
- **验证**：R1 未改 Host 源码/测试/公共 API；Host/Base/Solution Release Rebuild 0 错误与既有 2 个 MSB3277 警告、Production 1030/1030、Base 181/181、`git diff --check` 通过（详见 [Docs/TESTING.md](../../Docs/TESTING.md) B6.1-R1）；详细方案见 [Docs/BASE_DESIGN.md](../../Docs/BASE_DESIGN.md) 28.9 与 [Docs/ARCHITECTURE.md](../../Docs/ARCHITECTURE.md) B6.1-R1；真实游戏/UI/双机/保存崩溃窗口/第三方加载未验证，不进入 B6.2。

## B6.2 即时基因工程 Host 模块增补（2026-12-19）

- **公共契约**：`IGeneticsHostEngineering.cs`（接口/DTO/解锁定义与上下文/`HostEngineeringRequestFingerprint`）；`IGeneticsHostApi.cs` 增量 `HostApiCapabilities.Engineering`；`IGeneticsHostGameplayPolicies.cs` 增量工程操作、`ModificationSurcharge`、`EffectiveModificationCount`、`EngineeringUnlocks`、`RegisterEngineeringUnlock`；`IGeneticsHostGeneBank.cs` 增量 `HostGeneBankRecord.IsCarrier`。
- **核心规划与事务**：`HostEngineering.cs`（错误码/地址与容器模型/槽位观察/物理写规格/事件载荷/计划模型/预览结果可见性过滤/预期凭证校验）；`HostEngineeringPlanner.cs`（从当前 Core 状态与受限容器视图无副作用规划提取/编辑：Core Plan/Apply 候选验证、费用与解锁、显式/自动输出槽位、种质库记录变化、空白载体/金币/物理写规格、事件载荷、事务指纹与 `PlanToken`）；`HostEngineeringService.cs`（权威预览/执行、持久回执重放、`HostJointTransactionExecutor` 提交、提交后 Core/种质库/投影库存/金币核验、`HostEngineeringRuntimeAdapter` 物理槽/金币/空白载体精确写入与 `HostSlotMutationBatch` 补偿、`HostEngineeringRecovery` 加载前普通资源证据核对）；`HostEngineeringContainerSet.cs`（仅观察 player/gene-bank/显式合法普通箱，读取完整空槽/普通物品/绑定载体，拒绝特殊容器与越权箱子）；`SmapiInheritanceCarrierBinding.cs`（载体物品绑定/回滚）；`HostEngineeringIntentValidation.cs`（恢复日志工程载荷与计划白名单校验）。
- **策略/入口接线**：`HostGameplayPolicies.cs` 增量工程基础规则支持与 `EvaluateEngineeringFee`（BigInteger 向上取整、ModificationSurcharge 仅基础规则）、`EvaluateEngineeringUnlocks`（冻结/命名空间/异常 fail-closed）、快照解锁摘要；`StartupApi.cs` 实现 `IGeneticsHostEngineering`、能力位、权限/主玩家/初始化/存档/写门禁与完成回执内存加速（持久回执由服务查 Core 事务存储）；`ModEntry.cs` 构造 `HostEngineeringService`、暴露预览/执行回调、恢复/异常时冻结写入。
- **种质库/恢复/库存适配**：`HostGeneBank.cs` 增量载体记录标记/编解码/不变量/观察/快照与规划器可选继承注册表校验；`HostJointRecoveryJournal.cs` 增量工程事件白名单、`HostEngineeringResourceEvidence` 记录/校验/加载检查与载体对账；`SmapiInheritanceCarrierBinding` 物品绑定 key；`SmapiItemContainer.ObserveItem` 观察载体绑定；`InventoryScan`/`GeneticInventoryValidation`/`LifecycleService.ExportCarriers` Core 增量由 Core 文档记录；`SmapiItemFingerprint`/`HostGeneBankTemplate` 模板排除两绑定 key；`SmapiBatchHook.IsManaged` 保护载体；`SmapiPhysicalItemSlot.List` 支持普通箱空槽索引扩展与精确补偿。
- **事务流程与边界**：接收请求→主玩家/存档/容器权限→载入 Core/种质库状态→重新规划/费用/策略/解锁/凭证→Core 候选（Apply*、种质库扩展）→联合事务（意图日志→物理写入与补偿→投影快照验证→Core 提交→检查点）→提交后核验；拒绝/异常不产生部分状态；不建任务/队列/暂存/新日志/新存档系统；真实游戏/UI/联机未实机验证。

## B6.3 Host 种质库载体管理与背包/普通箱载体批次转移增补（2026-12-19，自动化验收候选）

- **种质库载体管理**：扩展 `HostGeneBank.cs`（`HostGeneBankSourceRules`、`HostGeneBankCarrierQuery`、来源/目标槽 `IsCarrier`/`CarrierBindingRaw`、载体存入/取出/合并规划、模板/等价/绑定/保护/确认校验）、`HostGeneBankService.cs`（载体来源/目标构造、`QueryCarriers`、载体输出/合并物理写入、提交后核验）、`HostGeneBankSlotWriteRules.cs`（材料/载体互斥的移除/减量/合并/新建槽位规则与载体描述符校验）、`SmapiGeneticItemFactory.cs`（`CreateCarrierFromTemplate`/`CreateCarrierSplit`）、`SmapiPlayerInventoryPreparation.cs`/`SmapiWritablePlayerSlots.cs`（载体槽原位数量/绑定更新与补偿、`PlayerSlotStateChange.IsCarrier`），复用既有 `SubmitGeneBankOperation` 与 `gene-bank-v1` 扩展/联合事务，不新增仓库/扩展键/任务。
- **载体批次转移**：新增 `HostCarrierTransferRules.cs`（当前主机玩家背包/游标与规范普通箱地址白名单）；`HostEngineeringContainerSet.IsAccessibleOrdinaryChest` 复用 B6.2 普通箱判定/访问范围；`ModEntry.ValidateCarrierBatchTransferBoundary` 在 `InterceptManagedTransfer` 强制边界；`SmapiBatchHook` 拒绝载体进出主/迷你出货箱、`SmapiContainerDiscovery` 拒绝载体进入迷你出货箱/出货（普通材料保留既有路径）；`HostJointTransactionExecutor`/`SmapiJointPlayerInventory` 传递 `CurrentCarrier`/`CandidateCarrier`/`Inheritance` 以便载体拆分/合并复用精确槽位/补偿/恢复；`StartupApi`/`ModEntry` 公开 `QueryGeneBankCarriers` 回调。
- **Core 配套**：见 Core Docs/MODULES.md B6.3（部分合并重载/批量载体准备/校验/物理守卫）；Host 不直接依赖 Base/职业 ID。
- **边界与验证**：仅纯规则/规划/恢复日志/StartupApi 与模拟故障注入在自动化测试中运行；真实 SMAPI 菜单/物品实例/普通箱/保存崩溃窗口/双机/第三方自动化未实机验证；`RealRemoteWritesEnabled=false` 保持；详见仓库 `Docs/TESTING.md` B6.3。
