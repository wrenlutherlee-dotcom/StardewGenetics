# 多人联机与同步契约

> **Alpha.2 当前基线（2026-12-20）**：发行候选版本 `1.0.0-alpha.2`，公共 API `0.3.0-alpha`。本轮以 `f9995a0b100992b614d837d3c6094a4accbbf554` 为审查起点；以分支实际源码为准。以下已有阶段报告中的提交状态、测试数字、门禁和值均为各阶段历史证据，不作为当前验收或现行配置。当前维护以缺陷修复、性能、平衡和兼容性为主；真实游戏及本轮构建验收不能由历史测试替代。
>
> 单人运行是唯一支持目标；多人/分屏写入和同步暂停，`RealRemoteWritesEnabled=false` 继续保持。单人科研经验结算 `RealExperienceSettlementEnabled=true`、每日实践汇总 `DailyPracticeSummaryEnabled=true`，两者不是远端写入门禁。普通野外采集、四季野种（495–498）及混合种子（770）不自动纳入当前遗传材料生产；46 种常规作物为正式范围，既有野生遗传绑定保留兼容。 当前权限、功能范围与技术路线见 [需求与状态](REQUIREMENTS.md)。

> **历史阶段状态（2026-12-20，Alpha R05 单人运行收敛；自动化验收候选；待实机复验；未提交；基线 HEAD `3031cda` `fix 取苗`）：** Alpha 当前仅支持单人运行；多人联机与分屏为**暂缓而非永久取消**。既有 A3/A4/A6 多人基础设施、消息类型、协调器、恢复/保存门禁及全部测试保留不删除、不破坏性重构；Host/Base 在多人角色或本地多人/分屏下统一拒绝写入门禁（`host.alpha.single_player_only`）并暂停遗传写入与同步，只读界面显示明确本地化说明；单人存档加载不再初始化多人网络握手/协调器/客机同步。恢复多人前须完成真实双机/分屏与保存持久化验证、用户明确授权独立专项、逐项复核安全门禁；`RealRemoteWritesEnabled=false` 保持。详见文末 Alpha R05 续多人边界。

## B8.5-B 首发范围与多人联机开发冻结（2026-12-19，用户已确认）

- **首发支持目标**：首发唯一完整支持目标为**单人游戏**。多人联机与分屏暂不支持；本版本发布说明必须明确多人暂不支持，不宣称联机安全已验证，也不得把既有自动化/门禁关闭记录描述为多人玩法完成或实机验收。
- **保留的既有基础与安全测试**：既有 A3/A4/A6 多人基础设施（协议/会话/协调器/只读同步/远端执行适配等）、必要 fail-closed 防线与安全回归测试原样保留，作为历史软件实现与自动化测试记录；不删除、不重构，不新增客机入口、网络消息、同步字段、远端事务、多人 UI 或双机/分屏专项验收。
- **安全门禁**：`RealRemoteWritesEnabled=false` 保持；既有 `RealExperienceSettlementEnabled=false`、`DailyPracticeSummaryEnabled=false` 同样保持，不擅自改变。保留必要 fail-closed 安全防护（客机/远端/未授权/保存恢复冻结等继续拒绝）；发现可能损坏存档或复制物品的明确风险须报告并定向处理。
- **路线与发布关系**：多人功能完善、联机验收与分屏支持不作为 B9/B10 或单人首发前置；B10 只承担单人首发验收，原多人/双机/分屏验收条目按本冻结从首发门禁移除并保留为历史记录。仅用户明确授权后才可开启独立多人专项。
- **历史记录边界**：本文件其余 A3/A4/A6 及 B2–B8.3 多人章节均为历史软件实现、设计或自动化测试记录（`RealRemoteWritesEnabled=false` 为当时与当前共同状态）；其中“B10 双机/分屏验收”“客机主动贡献/检测/经验专项”“B8 及专项审批”等后续计划不再作为首发或 B10 前置；与本冻结冲突的执行计划以本节为准。保留全部历史测试数量与未实机说明，不把冻结改写为已实现或已验收。
- **验证**：本轮未修改 Host/Base/Core 生产源码、网络消息、同步字段、协议、存档或测试；既有 Production 1185/1185、Base 404/404 回归与 Release 构建通过；三项安全门禁 false；未执行也未计划双机/分屏专项验收；详见 [TESTING.md](TESTING.md) B8.5 与 [REQUIREMENTS.md](REQUIREMENTS.md) B8.5。

## 主机权威

主机是 Core 遗传数据及受管理物理库存的唯一权威。客机只发操作意图、维护只读授权视图和原版显示，不允许本地先扣料/生成材料再要求主机承认；普通不涉及遗传材料的原版行为保持不变。主机验证协议、存档身份、运行时修订号、可信玩家身份和授权；执行器验证载荷、所有权、真实资源，串行执行并复用可证实的结果。恢复、保存或不确定状态期间阻止新请求。协议门禁不等于实际 SMAPI 网络接入；实现状态统一见 [REQUIREMENTS.md](REQUIREMENTS.md)。

## A3.1 通信门禁

A3.1 基线仅允许只读 `protocol.probe`，不持有业务执行器、不调用 `GeneticHostProtocol.Handle`、不生成 Core 事务或发布资源视图。复用 `GeneticHostProtocol.HandshakesMatch` 及 `GeneticClientCache`；后者只创建空的会话范围缓存并在失效时清除。实现、编译及实机状态以 REQUIREMENTS.md 为准。

- SMAPI 消息类型 `Genetics.Protocol.A3.1`，定向发送至同 ModID 的具体玩家。传输层验证真实 FromPlayerID、peer 安装 Mod、主/客机角色、主机实际在线 Farmer；只从当前 MasterPlayer 接受主机响应，载荷 Actor 仅用于一致性检查而不授予身份。主屏之外不处理，分屏不支持本阶段。
- 客机 hello → 主机 challenge → 客机 confirm → 主机 ready；客机随后发探测 request。协议为 1，存档身份取双方共享的原版 uniqueIDForThisGame（不替代 Core 持久 SaveId），RuntimeRevision 由已加载内容指纹、Host/Core 实际程序集标识、游戏公开版本 Game1.version / SMAPI Constants.ApiVersion 计算。双方必须使用兼容内容与二进制。每次主机加载创建随机会话，挑战签发独立随机连接令牌并回显客机 nonce；主机确认前绝不处理请求。
- 每个挑战拥有主机单调时钟 30 秒租期，客机握手失败后每 10 秒重试，确认后每 20 秒重新握手；无需同步两台机器的系统时钟。旧会话/连接、修改租期、未确认请求拒绝；断连、失去可信观察、开始保存及重载清理/失效，不建立跨存档日志。客机保持空缓存，握手成功不代表业务就绪。
- SMAPI 先处理外层消息，本 Mod 在身份检查、每 peer 每秒 12 条限制之后读取字符串，再检查内部 UTF-8 JSON 最大 2048 字节、12 个固定字段、禁止未知/重复字段、类型及 GUID 令牌。无可信关联或畸形包直接丢弃。最多 32 peer、64 待处理请求、每连接 64 个请求 ID、每 tick 处理最多 8 条；排队满/记录满返回 Unavailable，等待 3 秒超时拒绝。拒绝伪造 Actor、未知操作及异常响应源；排队后再次核验当前连接、在线身份及保存/恢复门禁。
- 回执语义：Accepted 仅协议接受/探测完成（没有业务成功）；Rejected 拒绝身份、兼容性、未握手或过期队列；Conflict 同一已知探测 ID 复用为不同操作；Unavailable 未就绪或满限额；InvalidRequest 非白名单/字段；SessionMismatch 会话、连接或租期不匹配。重复待处理探测不重复入队，已完成探测复用回执；有限租期内的探测去重不代替 A3.2 全会话业务幂等。
- 安全范围：网络无任何遗传写入能力，既有客机受管理挂钩继续拒绝，非主机通用已绑定物品扣料补拒绝。Mod 消息无法保护未安装 Mod 的原版/第三方直接 NetFields 写入，也不承诺 SMAPI 外层反序列化前的消息大小限制；不支持不兼容与分屏遗传联机写入，实机必须独立核查。

## A3.2 当前只读背包切片与写入门禁

- 沿用 A3.1 双向握手、当前 peer、存档/运行时、队列、租期及保存/恢复门禁；探测完成后客机自动请求 `inventory.observe`。不接受客户端指定目标玩家、槽位、材料、数量或权限。主机再次依据实际 sender 解析唯一在线远端 Farmer，验证当前地点、原版存档身份及真实列表；从同一权威 Core 检查点读取材料。
- `SmapiRemoteInventoryObservation` 两次采集在线玩家实际 Items（含 host），要求合法容量、真实空槽、同一 Farmer/Inventory/Location/Item 引用及稳定数量、绑定与指纹。缺失、歧义、容量不一致、重复实体、不匹配绑定或重复材料使本次观察失败，而非空背包。使用 `InventoryScan`/MaterialBindingCodec 进行当前在线背包范围去重，`InventoryRevisionTracker` 每玩家独立跟踪观察（普通物品变化、引用/位置/容量变化、失效后重观测均推进）；不覆盖游标、离线 Farmer、其他容器或未同步的 NetFields。
- 仅定向返回请求玩家已验证材料的槽号、身份、数量、指纹，以及分别独立的 Core、物理观察、视图修订；不发布其他玩家、普通物品、Core 内部状态或原始绑定。当前限定 48 槽及 33 个玩家观察者（含主机）；超限拒绝，非实际原版容量或写入授权。请求仍仅有 12 固定字段，最大 2048 UTF-8 字节；仅客机接受可信 observed 回包的额外 Payload，载荷最大 14000 UTF-8 字节、外层上限 30048 字节，严格规范化解码及材料/索引唯一性检查。未知或带载荷的请求拒绝。
- `Observed` 仅表示一次只读主机观察，不是成功写入/远端实体已同步。与 probe 共用连接内请求 ID 和队列：重复待处理观察不重复入队，完成后的重复只读请求返回 Unavailable（不把旧视图作为新观察），异操作冲突。观察失败/超限返回 Unavailable。客机只接受对应连接及请求，复用 GeneticClientCache 全量替换；新握手、断开失效。A3.2 阶段暂无主动业务差量、真实 UI 或业务级幂等（A3.6 已在该视图上补充严格差量、主动/过期刷新与只读通知，见后文），不得把观察修订当作事务回执，不修改游戏物品。
- 源码核查（公开 1.6 反编译仓库固定提交 `5225ef409e42a6159a82cf81200bf6eb315c9961`，非本机游戏 DLL）：[Game1.getOnlineFarmers](https://github.com/Dannode36/StardewValleyDecompiled/blob/5225ef409e42a6159a82cf81200bf6eb315c9961/Stardew%20Valley/StardewValley/Game1.cs#L10499-L10503) 包含主机；[Farmer.Items / netItems](https://github.com/Dannode36/StardewValleyDecompiled/blob/5225ef409e42a6159a82cf81200bf6eb315c9961/Stardew%20Valley/StardewValley/Farmer.cs#L1634-L1635) 为实际 Inventory，[Inventory](https://github.com/Dannode36/StardewValleyDecompiled/blob/5225ef409e42a6159a82cf81200bf6eb315c9961/Stardew%20Valley/StardewValley.Inventories/Inventory.cs#L13-L60) 基于包含空槽的 NetObjectList，支持索引读写。但 [broadcastFarmerDeltas](https://github.com/Dannode36/StardewValleyDecompiled/blob/5225ef409e42a6159a82cf81200bf6eb315c9961/Stardew%20Valley/StardewValley/Multiplayer.cs#L272-L285) 的常规广播限定本地玩家 root，[GameServer](https://github.com/Dannode36/StardewValleyDecompiled/blob/5225ef409e42a6159a82cf81200bf6eb315c9961/Stardew%20Valley/StardewValley.Network/GameServer.cs#L679-L727) 处理并转发客机 delta；不能据此保证主机远端修改会回传、后达的旧状态不覆盖或持久化正确。与 SMAPI 公共连接 API 契约一致：连接身份不等于物理写权限。
- 所有远端事务写入口（拆分、合并、整批/部分转移及后续业务）仍拒绝；不放宽 Game1.player / ReferenceEquals、本地事务与保存恢复门禁，不构造虚假 Core 事务。未来须证明可靠远端写入、冲突控制及保存/恢复，再复用 A2 真实执行链和实际回执；内存替身不足以通过此门禁。需求与验证状态见 REQUIREMENTS.md / TESTING.md。

## A3.3 协同事务最小闭环（Host 授权、所属客机受控执行、Host 独立验证）

- 采用 Host 权威协调、所属客机受控执行、Host 独立验证。Host 签发受控授权 `HostInventoryAuthorization`（事务标识、目标玩家、涉及槽位、操作前预期状态、允许操作、操作后预期状态），事务标识复用 `GeneticHostProtocol` 的 `peer:…:requestId` 方案并直接作为 Core 回执键，不新建平行身份系统。A3.3 当前白名单仅 `inventory.split`（A3.4 普通田间操作白名单见下节），且签发时强制 `BatchInventoryPlan.FindSplitSource` 规范拆分，复用 `InventoryScan`、`PhysicalInventoryGuard`、`InventoryTransactionValidation` 核验材料身份、数量与槽位前态；原位减量槽位的后态期望继承前态物理指纹与稳定属性指纹，新拆分材料物理指纹留待执行产生，但 Host 必须根据真实来源物品生成不含遗传身份绑定的稳定属性指纹约束（原版类型、品质、花色及允许继承的非遗传 ModData），遗传规则、材料身份、数量及最终裁决权保留在 Host。
- 传输：封包 Kind `authorization`（Host→客机，Status Authorized）、`execution`（客机→Host，Status Executed/NotExecuted/Indeterminate）、拆分意图 `request`（客机→Host，Operation `inventory.split`，严格 `RemoteSplitRequest` 载荷）及历史结果查询 `query`（客机→Host，Status 空，Operation `inventory.split`，同一规范化 `RemoteSplitRequest` 载荷）；`query` 在封包解码、会话队列与 Host 业务入口均保持独立查询语义，不是新事务申请，不触发候选准备或授权签发。载荷经严格规范化编解码（排序、字段、指纹、绑定、容量上限、行动者/请求/事务标识一致性），沿用 A3.1 会话/连接/租期/保存门禁。`RemoteSplitRequest` 的规范化内容计算 SHA-256 并在 Host 首次授权时与 Actor、RequestId、TransactionId 共同绑定；同一 RequestId 仅当行动者、请求、事务标识与内容摘要全部一致时才复用既有授权/裁决，不同来源槽、目标槽、数量、绑定或指纹一律拒绝，连接级去重缓存因断线重连清空不能绕过 Host 事务层去重。会话对拆分申请按请求标识及载荷哈希去重并缓存回执，但已完成申请的重复发送按查询语义重新交由协调器裁决，不得让缓存授权覆盖最新 Pending/Rejected/Committed/Quarantined 状态；`query` 封包不进入新申请授权校验，查询未命中返回非终态 `Unavailable`，不进入观察/Core 候选/材料派生/授权签发，命中时只返回当前可安全关联裁决（Active/Executed/Pending 归一为 Pending，不返回授权载荷），且仍校验行动者、RequestId、规范化摘要、墓碑与非所属玩家；执行报告不再按载荷冲突丢弃：相同证据保持幂等，经真实发送者/行动者/操作/事务身份核验的不同证据全部进入协调器安全裁决流程，由协调器隔离或保持终态并复用回执。主机侧裁决回执新增 Committed/Pending/Quarantined/Indeterminate 对应信号。
- 客机 `HostNetworkClient` 仅接受本玩家、与包内请求标识/操作/事务标识一致且为唯一规范拆分形态的授权；执行前经注入的只读槽位观察核对实际前态，过期、重复、非法或状态不匹配的授权拒绝执行并如实报告。相同事务内容只执行一次并在同一 Host 存档会话内跨连接重连保留有界报告；冲突内容不执行。`HostNetworkClient.QuerySplit` 构造独立 `Kind="query"` 封包，重连清空连接级请求缓存不会改变其历史查询语义；申请（`RequestSplit`）与查询（`QuerySplit`）在解码与业务入口明确区分。同一 Host 会话重新认证后，客机按当前连接代际重传既有未确认执行证据（固定绑定在既有有界去重记录中），不重新执行、不重新生成候选、不重新签发失效授权；Host 会话令牌变化时清除旧缓存，旧连接或旧 Host 会话授权不得重新执行。客机本地单调时钟从挑战接收起维护安全有效窗口，不比较 Host 绝对单调时钟值；Host 仍以自身时钟权威判定挑战与事务租期，因此时钟偏移或重连不扩大 Host 授予的业务权限。执行器输出 Applied、明确 NotExecuted 或 Uncertain；补偿结果无法证明时必须报告不确定，不得虚报未执行。A3.3-B 已提供真实客机适配 `SmapiRemoteSplitExecutor`，但生产写入门禁 `RealRemoteWritesEnabled=false` 下仍不接入执行委托（execute 为 null），任何授权只报告未执行，绝不修改真实库存。
- Host 裁决器 `HostRemoteTransactionCoordinator` 不凭客机自报成功认定完成：客机执行成功仅记录 Executed，Host 通过独立原始槽位观察（`SmapiRemoteSlotObservation.ReadHost`，不做生命周期解析，以兼容 Core 提交前的新拆分材料）核对操作后状态、材料身份、数量、物理指纹与重新计算的稳定属性指纹后才经同一 Core 事务存储提交（复用 `CoreTransactions` 回执去重）；客机报告指纹必须与 Host 独立观察一致，属性漂移、指纹缺失/非法或 Host 无法读取新物品属性均不提交（缺失/不可读保持待确认，可证篡改隔离）。区分客机执行成功、Host 验证成功与最终提交；观察不可用、断线、租期到期、结果丢失进入待确认（PendingConfirmation），冲突/不确定/不同证据、声称已执行但观察漂移、Core 修订漂移或 Core 提交冲突/异常进入隔离（Quarantined，经既有 `save.BlockTransactions` 阻断主机写入）。Uncertain 证据优先于普通租期判断：无论租期是否过期都必须保留并进入隔离，不解释为未执行；过期也不丢弃执行失败证据，后续只读复核可据此裁决；过期 Applied 证据仍必须先通过授权前后态一致性校验，非法内容隔离而非绕过。绝不盲目重新执行或补偿；待确认事务由周期只读观察复核（结果丢失可提交、明确未执行且观察前态一致才拒绝）。
- 超时与同步安全：执行证据缺失且仅观察到前态时，旧前态与任何固定超时都不能证明远端未执行（迟到原版库存同步仍可能到达），因此不再存在固定 3 秒宽限拒绝；待确认持续只读观察，直到迟到后态被 Host 完整观察到（提交）、明确未执行证据加前态观察（拒绝）或会话失效/重载。迟到证据不得重开终态；已拒绝终态收到可能已执行/不确定的新证据时升级为隔离而非提交。物理指纹与稳定属性指纹精确比较贯穿验证（授权前态继承至原位后态期望，新拆分材料继承来源稳定属性约束，客机报告结果与 Host 独立观察的绑定/数量/物理与稳定属性指纹完全一致），观察中同一物理绑定不得出现在多个槽位，授权槽位前后态数量守恒在签发与提交前双重断言。
- 资源占用、串行与异常规则（A3.3-B）：`Issue` 在当前会话/保存门禁可用且通过全部校验后，在同一主机线程原子加入 Authorized 条目；未终态条目（Authorized/Executed/PendingConfirmation）占用目标玩家的授权槽位与材料绑定，并启用简单保守的全局串行门禁，任何新授权都因既有未终态事务被拒绝，且通过 `HostSaveSession` 外部串行门禁阻止本地/种植/成熟/授粉/收获等事务推进 Core 修订。终态 Committed/Rejected/Quarantined 释放占用：Committed/Rejected 转入有界终态墓碑（合计上限 1024，保留规范化请求摘要及必要安全裁决状态，达上限拒绝新授权），相同请求保持幂等、不同内容拒绝；已拒绝事务裁剪前后收到合法所属玩家的 Applied/Uncertain 迟到证据保持一致隔离语义（幂等调用既有隔离门禁并进入 `HasUnresolvedTransaction` 保存边界），不重新生成 Core 候选或签发授权；已提交事务仍以 Core 回执保持历史提交事实与幂等，不撤销回执。终态裁剪不恢复旧请求执行权，也不能为已提交事务重新创建候选。`Expire`/`MarkDisconnected`/`Suspend` 只将未终态转待确认，不释放占用；观察异常或证据缺失保持待确认。占用由 ledger 状态派生，无独立锁对象或跨存档锁，协调器随主机会话/返回标题销毁，不存在永久锁死路径。隔离继续调用 `save.BlockTransactions`。
- 保存与持久化边界：SMAPI/Stardew 1.6 的 Saving 事件在 SaveGameMenu 开始保存时触发，没有取消原版保存的接口，处理器抛异常会被记录而保存继续，因此 Host 不通过抛异常假装阻止保存。保存开始时先无条件挂起网络（`SetSaving(true)`/会话 `Suspend`），把未终态远端事务转待确认并保留已收到证据；若存在未收敛（含已隔离）远端事务，则冻结当前 Host 会话、不暂存新检查点直到重新加载，`Saved` 不解除冻结。保存/会话门禁（`HostSaveSession.SessionUsable`）关闭期间不签发新授权、不提交 Core 事务；`SmapiNetworkAdapter.OnTick` 保存期间不推进租期、不复核待确认事务。门禁区分通信/证据接收就绪（会话仍活动且非保存挂起）与本地业务/新请求授权就绪：在途远端事务使本地事务门禁关闭但所属客机合法执行证据仍可送达协调器并在会话允许时提交既有核心候选；保存后冻结、隔离或恢复冻结期间仍可安全记录/隔离已知事务证据，但不恢复业务写权限、不签发新授权也不提交 Core。该冻结不能取消已经开始的游戏保存，也不能由主机单方面追回已投递给客机的授权；当前仍无可靠原版入口前置门禁，故真实写入前必须证明客机端授权失效、同步时序与保存持久化，保持门禁关闭。
- 幂等、裁剪与重连查询：ledger 容量区分未完成事务（64）与终态记录；已拒绝与已提交记录裁剪进入保留规范化请求摘要的有界终态墓碑（合计上限 1024，达上限拒绝新授权），已提交仍经 Core 回执保持幂等，裁剪后相同内容不重发、不同内容拒绝且不能重新签发。回执查询与证据裁决严格绑定当前行动者、请求标识、规范化请求摘要、事务标识与操作，非所属玩家不能借 Core 回执查询其他事务结果。合法所属客机重连后可用独立 `query` 封包按原请求身份查询当前裁决（Committed/Pending/Rejected/Quarantined；进行中状态归一为 Pending，不返回授权载荷），Host 不重新生成候选或执行，查询未命中返回非终态 `Unavailable`；在途远端事务关闭本地业务授权门禁或保存/隔离冻结期间，只要通信门禁允许，合法历史查询仍可取得既有状态且不恢复授权或 Core 提交；同一 Host 存档会话重新认证后客机可按当前连接代际重传有界未确认执行证据，Host 对过期 Uncertain 仍执行隔离语义；Host 会话改变、旧连接或过期挑战包不迁移执行权。客机侧保留有界的请求/执行结果去重记录。待确认周期复核按 1 秒最小间隔节流。
- 生产接线与 A3.3-B 最小调用链：`ModEntry` → `SmapiNetworkAdapter` → 裁决器/会话 → wire `inventory.split` 意图（`RemoteSplitRequest`，仅槽位、数量、预期来源绑定/数量/指纹）→ `HostRemoteSplitService`（Host 校验真实观察、绑定规范化请求摘要、生成 Core 候选、Host 派生输出材料身份与稳定属性约束，经协调器签发授权）→ 客机会话 → `HostRemoteSplitExecution`/`SmapiRemoteSplitExecutor`（验证并继承稳定属性约束）→ 真实物理前后态证据 → 裁决器独立观察验证（重新计算稳定属性指纹）→ Core 提交。当前生产 `RealRemoteWritesEnabled=false`：Host 拆分处理链明确返回 `Unavailable`，客机执行委托为 null，不开放其他操作、普通玩家入口或调试写入命令；无模拟业务作为正常生产逻辑。该闭环不修改既有单人及 Host 本地玩家库存事务，不绕过遗传材料身份与数量守恒。A3.4 普通田间操作复用同一协调器与门禁，但同样保持 `RealRemoteWritesEnabled=false`，仅允许受门禁保护的生产适配与自动化验证。验证状态见 REQUIREMENTS.md / TESTING.md。
- 真实写入前技术阻塞（保持门禁关闭）：1) 公开反编译源码不能证明主机对远端 Farmer.Items 写入（或客机执行后原版 NetFields/delta 回传）在真实双机中稳定收敛且不被迟到旧状态覆盖；2) 主机单次内存观察不等于远端背包随主机存档落盘或 Core 检查点持久化一致性证明；3) SMAPI Saving 无法取消原版保存，Host 只能在保存边界挂起/冻结，保存/断线/租期在真实网络时序下仍可能产生未证明的时空窗口；4) 双机实机与真实游戏保存重载尚未执行；5) A3.4 的 Host 权威 Crop/地面实体与客机本地 Crop/Debris/库存原版同步权威边界、同时物理操作及读档后的混合实体一致性尚未实机证明，远端混合田间/库存事务不新增独立持久化恢复日志。仅内存替身、协议测试和 Host 构建通过不替代上述验证，本轮不通过增加事务框架或大规模保存 Harmony 重构掩盖阻塞。

## A3.4 普通田间生命周期（软件实现，真实写入门禁保持关闭）

- 用户已确认当前暂不具备双机环境，A3.3-C 实机验收延期，不阻塞其他可独立验证的软件开发；以下 A3.4 软件实现保持 `RealRemoteWritesEnabled=false`，不宣称真实多人联机已验收，真实双机、网络同步和保存持久化门禁保留。除明确列出的普通作物范围外，不扩大箱子/出货/消耗/花盆/祝尼魔/制种机/特殊收获/第三方入口/Base 能力。
- 统一原则：Host 保留遗传规则、随机、时间、Core 候选、材料身份及最终裁决；客机只提交操作意图与必要前态，不决定基因组、产物数量、家系、世代或新材料身份；Host 按认证发送者解析唯一真实玩家并重新核对地图、地块、物品、材料绑定、数量、位置/工具/权限；所属客机仅可按受控授权操作自身真实库存，不替换 `Game1.player`/`Game1.currentLocation` 或伪造主机身份；Host 独立复核完整 Guest 库存前后态与 Host 权威田间实体后才提交 Core。仅涉及物理移动的全量地面拾取不造虚假 Core 事务。
- 操作与请求：新增严格规范化 `RemoteFieldRequest` 与 SHA-256 摘要，白名单为 `field.founder.register`（映射普通种子槽位预期前态）、`field.plant`（种子槽位/绑定/数量/指纹及目标地图瓦片）、`field.harvest`（目标 Crop 绑定/指纹/位置、Grab/普通镰刀/强制镰刀模式与工具标识）、`field.remove`（工具破坏/枯死死亡区分与工具标识）、`ground.pickup`（地面材料身份/原始数量/指纹及可选合法背包目标槽）、`ground.destroy`（真实地面实体身份证据）。请求沿用 `HostNetworkWire`/`HostNetworkSession` 的定向来源、会话/连接/租期、队列、限速、保存/恢复门禁与每连接请求去重；字段 `request`/`query` 严格区分，`query` 只查既有裁决，不进入观察、候选准备、材料身份派生或授权签发；字段请求重复发送按查询语义交处理链，不同载荷冲突拒绝。
- 授权与执行：Host 生成严格 `HostFieldAuthorization`（绑定 Actor/RequestId/TransactionId/请求摘要、目标位置/模式/工具、田间源预期、Guest 槽位 Before/After 与 Harvest 新建物品规格；新物品身份、品质、花色、绑定及稳定属性由 Host 决定）。所属客机 `HostNetworkClient` 仅接受本玩家、请求身份/摘要一致且操作/槽位合法的授权；`HostRemoteFieldExecution`/`SmapiRemoteFieldExecutor` 核对真实本机前态后仅执行自身库存受控变更（始祖绑定、精确种子扣减/移除、Grab 首件创建绑定、地面全量转移到自身空槽并清理本机掉落），相同事务只执行一次并跨重连保留有界证据/重传；无法证明补偿时报告 Uncertain，不虚报未执行。
- Host 权威田间与裁决：`HostRemoteFieldService` 校验行动者状态、映射、原版位置/工具/成熟/授粉周期与 Core 材料，复用 `HostFounderCandidateSelection`、初始群体/花色、`FounderInventoryPlan`、`PlantingPreparation`、`HarvestPreparation`、`HarvestFlowerColorPlanning`、`PlantRemovalPreparation`、`MaterialDestructionPreparation` 及既有成熟/授粉/受精逻辑生成候选；`SmapiRemoteFieldWorld` 在 Host 权威字段应用可补偿实体变更（种植 Crop 创建+绑定、收获 Crop 再生/移除与地面遗传/未绑定普通副产物、移除 Crop、地面移除），并通过 `HostRemoteTransactionCoordinator.Field` 与 A3.3 共享串行、请求摘要、墓碑、隔离、观察复核与保存挂起冻结。混合 Guest 库存与 Host 田间变更在签发前应用 Host 实体并由精确驱动提供后态验证/逆序补偿；Guest 明确未执行且 Host 补偿可证明才拒绝，补偿不可证明或 Host 后态/属性/Core 修订不一致进入隔离；移除、镰刀收获、明确销毁等无 Guest 库存变更操作由 Host 在相同门禁下直接执行并独立复核后提交。地面销毁只由真实原版移除证据触发，不因扫描缺失推定；普通副产物保持未绑定原版语义，不生成 Core 材料。生长、成熟、突变、花色、自然授粉、受精仍由 Host 唯一调度；远端事务暂时关闭本地业务门禁时 `ModEntry` 记录生命周期待补处理并在门禁恢复后同日补跑，不重复周期提交；不新增地面掉落跨存档持久化或重建。
- 生产入口与门禁：`ModEntry`/`SmapiNetworkAdapter` 接入客机种植/Grab/镰刀/移除/地面拾取/明确销毁与始祖登记意图（原版受管理入口在客机保持拦截，门禁关闭或未就绪时不回退原版兑现）；真实写入门禁 `RealRemoteWritesEnabled=false` 时 Host 对新字段请求返回 `Unavailable`（只读 `query` 仍可查既有状态），客机执行委托为 null，不签发字段授权、不修改真实库存或田间实体。验证状态及真实双机/保存持久化阻塞见 REQUIREMENTS.md / TESTING.md。

### A3.4-R1 提交后定向审查修复（软件层完成，真实写入关闭）
- 软件收尾缺陷已修复：`HostRemoteTransactionCoordinator.Field.cs` 的 `IssueField`/`IssueManaged` 在 `driver.ApplyHostField()` 返回 `RecoveryRequired` 时，将包含授权（事务标识/请求摘要/操作/行动者）、候选与驱动的事务条目写入既有 `fieldLedger`，再经 `QuarantineField` 清除 Core 候选、置为 `Quarantined` 并调用既有隔离门禁。复用原有账本、墓碑/隔离与保存门禁，不新增独立恢复日志或平行事务框架。历史查询、重复请求（不重签授权/不创建候选）、`HasUnresolvedTransaction` 保存未收敛识别、重复/迟到 NotExecuted/Uncertain 证据幂等与 Host 保存冻结均已由 2 项定向测试验证；Production Tests 754/754 通过，Host Release Rebuild 25 既有警告/0 错误。
- 实机待证（保持门禁）：`IssueField` 在签发授权前执行 Host `ApplyGround` 清空 Debris.item；所属客机 `ExecuteGroundPickup` 仍须通过 `LocateGround` 找到原始掉落实体并移入背包。若原版同步先于授权抵达，客机可能报告 NotExecuted；Host 若已失去原始 Debris 对象也可能无法证明补偿。内存双端替身不能证明真实消息/实体同步顺序。双机可用后测试授权先到/实体更新先到、延迟与乱序、掉落消失、补偿和重载；保持真实门禁关闭，不凭假设改写原版网络权威。

## A3.5 现有 A2 容器、商店/出货与消耗路径（软件实现，真实写入门禁保持关闭）

- 范围与统一原则：复用 A3.3/A3.4 的同一 `HostRemoteTransactionCoordinator` 账本/隔离/墓碑/历史查询/请求摘要/串行/保存挂起冻结机制；新增 `IRemoteManagedAuthorization` 让字段与 A3.5 操作共享同一 `fieldLedger`，不按容器或业务操作建立独立事务框架。新增 `RemoteStorageRequest`/`HostStorageAuthorization` 严格规范化 JSON 编解码与 SHA-256 摘要，`HostNetworkWire`/`HostNetworkSession`/`HostNetworkClient` 复用 `request`/`query`/`authorization`/`execution` 封包语义、每请求去重、连接代际、重连重传与独立历史查询；`HostRemoteStorageService` 仅接受认证行动者，不接受客机提供的材料身份、金额、候选或输出身份，Host 生成材料/金额/候选并独立观察验证后才提交 Core。
- 操作白名单：`storage.container.transfer`（所属客机背包槽↔普通箱子/大箱子，Mode deposit/withdraw，整批、部分拆分、显式合并）、`storage.shipping.deposit`/`storage.shipping.withdraw`（主出货箱仅允许撤回最后一件完整堆叠到空槽；迷你出货箱按原版共享/独立钱包解析真实列表；Mode main/mini）、`storage.shop.sell`/`storage.shop.buy`（Mode buyback 临时回购库存、resale 真实次日转售库存、sell 另有 retire 直接终止；Host 世界提供权威报价，金额作为可逆副作用进入同一驱动计划）、`consume.food`（食用 1 件，Core 消耗 reason=food）、`consume.gift`（普通 NPC 赠礼 1 件，Host 观察目标位置/CanReceiveGifts/Eligibility，Core reason=gift）、`consume.drop`（纯物理地面转移；整批保留原身份/不提交 Core，部分转移复用 Core 拆分，材料保持 `core.active`，不误判为终止）、`consume.destroy`（仅整堆明确销毁，复用 `MaterialDestructionPreparation` 产生 `core.destroyed`）。另有 Host-only `storage.shipping.settle`（夜间前将主/迷你出货箱已绑定材料按原版 reason=shipping 联合消耗并置换等量未绑定结算载荷）与 `storage.shop.retire`（菜单关闭/断线终止未买回临时回购材料，reason=buyback-expired），均经同一 `ExecuteHostOnlyManaged` 账本与隔离门禁。未新增并行金币、钱包或商店系统。
- Host 权威与安全裁决：Host 观察真实玩家槽位、容器完整槽位列表、位置/瓦片、访问权限、原版互斥锁（箱子/大箱子/迷你出货箱需要 mutex 持有）、容量、共享/独立钱包所有者、库存材料绑定/数量/物理指纹/稳定属性指纹，校验请求前态与唯一材料身份；复用 `BatchJointPreparation.Prepare/PrepareConsumption`、`MaterialDestructionPreparation`、`InventoryScan`、`PhysicalInventoryGuard`、`InventoryTransactionValidation` 准备和验证 Core 候选；所属客机 `HostRemoteStorageExecution` 仅按 `HostStorageAuthorization` 精确修改自身槽位（移除/减量/原位移交/新建/合并）并在成功时通过受控接口兑现一次原版食用/赠礼副作用；Host 驱动负责容器/库存/地面/金额变更与可证明逆序补偿。整批移动与地面丢弃为物理-only，不造虚假 Core 事务；明确 NotExecuted 且 Host 独立观察前态未变时回滚可证明的 Host 变更并拒绝，补偿不可证明、`Uncertain`、冲突/迟到证据、Core 修订漂移或提交失败进入隔离并调用既有保存门禁；过期/断线只进入待确认并由只读观察复核，不盲目重试。保存开始冻结 Host 会话时，共享账本中的隔离/未收敛条目同样参与 `HasUnresolvedTransaction`。
- 生产阻塞与门禁：远端普通/大箱子与出货箱的原版互斥锁/容器访问权无法由主机对客机本地 `ItemGrabMenu`/持锁声明独立证明；`Farmer.CursorSlotItem` 不在主机可观察的远端同步背包观察范围（游标路径保持拒绝）；客机本地 `ShopMenu`/临时回购菜单、独立/共享钱包扣款与收益统计、NPC 好感度/食用效果等原版经济/世界副作用无法由主机独立验证或安全重放，且无真实 NetFields/保存重载证据证明远端库存/商店/出货一致落盘。因此生产适配使用 `BlockedRemoteStorageWorld`：`ModEntry` 在 `RealRemoteWritesEnabled=false` 时对非查询新请求返回 `Unavailable`，仅允许只读历史查询（当前无既有条目返回拒绝），`SmapiNetworkAdapter` 的客机存储执行委托保持 null，绝不打开真实写入或调试绕过；不提供生产金币/钱包/商店替代系统。直接玩家赠送、特殊任务交付、特殊容器、机器、第三方模组操作及 Base 玩法不在本阶段范围。
- 验证状态：纯逻辑与内存替身（`HostRemoteStorageTransactionTests` 共 38 项，含 A3.5-R1 定向回归）覆盖容器访问/非所属玩家/互斥锁/位置、槽位/材料/数量/物理指纹漂移、同容器竞争、重复请求与不同载荷重放/历史查询、满包/目标占用、部分拆分与显式合并、重复金额与重复副作用、断线/过期/迟到/冲突证据、明确未执行回滚与 uncertain 隔离、Core 提交失败、保存冻结与阻塞生产世界；Production Tests 754/754 通过，Host Release Rebuild 25 既有警告/0 错误。以上不证明真实 SMAPI 双机、真实原版互斥锁/菜单/钱包/副作用或保存持久化，`RealRemoteWritesEnabled=false` 保持关闭，真实双机/保存重放门禁保留。
- A3.5-R1 定向修复（软件层，真实写入保持关闭）：1) 操作一致性：`HostNetworkWire` 严格解码、`HostNetworkSession` 入队/去重前及 `HostRemoteFieldService`/`HostRemoteStorageService.HandlePacket` 均校验外层封包 Operation 与内部规范请求 Operation 一致；不一致的 `request`/`query` 在观察、候选准备、账本登记、授权签发及任何物理/经济变更之前拒绝（服务返回 Rejected，会话层返回 InvalidRequest），不产生 Core 修订或未收敛事务。2) 槽位容量：`RemoteFieldSlotObservation.Valid()`/`ValidPlayer()` 维持玩家背包 48 槽上限；新增 `ValidContainer(capacity)` 按容器已证明容量校验（容器总上限 128），`RemoteStorageObservationRules.ValidContainer` 与容器槽位前态校验使用容器容量，不放宽玩家限制；Host-only 出货结算/临时回购退出循环增加一次最终观察，保证满 128 槽全部处理后正确终止并确认无残留绑定材料，避免边界返回未完成。3) 补偿证据与异常安全：测试 `FakeDriver` 保存独立槽位前态字段/引用快照，逆序补偿后逐字段、引用、稳定/物理指纹与钱包余额验证，不能仅凭恢复被修改对象引用认定成功；生产 `HostRemoteTransactionCoordinator.Field` 对 `ApplyHostField` 异常按 `RecoveryRequired` 写入既有字段账本并隔离（保留事务/摘要/行动者/驱动），对 `VerifyHostAfter`/`TryRollbackHost` 异常安全降级为失败；仅完整前态可证明恢复时回滚并返回 Rejected，补偿失败、中途异常或无法证明恢复进入 Quarantined 并参与保存未收敛冻结。新增回归覆盖异操作 request/query/会话封包、70 槽容器高索引空槽整批/部分拆分/显式合并/越界与超大容量拒绝、128 槽满容量结算/回购退出、已占用槽合并后明确未执行、部分容器取出后明确未执行、部分商品购买失败后库存与金币补偿、补偿失败及 Host 中途异常隔离；Production Tests 754/754 通过，Host Release Rebuild 25 既有警告/0 错误。以上仍为纯逻辑/内存替身验证，原版互斥锁/菜单/钱包/副作用、远端游标与保存持久化仍待双机实机验收。

## A3.6 授权视图同步、生命周期与保存边界收口（软件实现，真实写入门禁保持关闭）

- 视图与差量：复用 `HostRemoteInventoryObservation` 完整授权视图、`GeneticClientCache`/`GeneticSynchronization` 差量契约与 `InventoryRevisionTracker` 观察修订。完整视图区分 `CoreRevision`、`PhysicalRevision`、`ViewRevision`；同范围视图修订单调，纯物理材料转移不推进 Core 修订但推进实际观察的物理/视图修订。新增严格规范化 `RemoteInventoryDelta`（`ScopeId`、`Actor`、三项修订、`BaseViewRevision`/`ViewRevision`、`Upserts`、`Removed`）支持增/改/删；线格式严格校验握手存档/运行时、会话/连接、授权作用域/行动者、基础视图修订与载荷规范化，不合法/跨会话/旧快照/乱序差量不应用。受支持的 48 槽玩家视图始终在现有 14000 字节载荷内（已由最大载荷测试验证），不引入分页、分片或流式框架。
- 刷新与通知：既有 `inventory.observe` 首次/重连或同连接刷新在具备基础视图时优先返回严格差量，无法形成合法差量时回退完整快照；新增只读 `inventory.observe.full` 强制完整快照，用于客户端缓存失效/过期后的有界刷新（单在途、1 秒冷却）。Host 事务终态结果或待确认裁决变化会标记对应客机视图需主动刷新，在 `Drain` 中发送 `Kind="view"` 只读推送（优先差量）；客户端在该消息/结果封包到达时校验会话与修订，失败则清空无效缓存并请求完整快照，绝不将部分错误状态写入视图。事务最终结果、客机本地库存变化与重连/重新握手触发必要刷新；视图缓存未初始化、失效或过期时 `HasUsableView` 为假，生产受管理入口保持安全拒绝。`HostNetworkClient` 提供 `ViewChanged`/`RequestViewRefresh`/`HasUsableView`，`SmapiNetworkAdapter` 与 `IGeneticsHostApi` 暴露最小只读视图快照、刷新入口和变化通知，供未来 Base 使用；不开发菜单/UI，不以视图修改实际库存。
- 会话生命周期修复：客机以全局请求标识表拒绝不同业务操作复用同一 RequestId；客户端结果封包必须匹配已记录原始请求操作，Host 执行结果回包亦校验原请求身份/操作/非空状态。终态一致性采用显式合并：`Committed`/`Quarantined` 不被迟到 `Pending`/`Authorized`/`Rejected` 覆盖，`Rejected` 仅允许升级为 `Quarantined`，其余进行中状态可进入合法终态；迟到重复授权不重新执行。旧连接/旧 Host 会话的 `SessionMismatch` 错误使客户端清空 Ready/视图缓存并重新认证；旧会话缓存与授权不迁移。重连后未确认执行证据继续按原报告重传，但按 Host 每 peer 速率额度分窗限速（每窗口保留剩余队列，不再一次性发送导致部分证据被持续丢弃）；连接级 `Clear` 保留仍可查询/裁决的请求与执行证据。容量耗尽（请求/执行缓存、队列、peer、墓碑等）安全拒绝且不淘汰仍必要的历史请求/证据；请求/执行与墓碑上限保持有界。
- 跨玩家观察与保存边界：离线、未加载或不可观察库存不被视为空或不存在；`HostRemoteInventoryObservation` 仅对当前捕获的在线帧做局部跨玩家重复材料校验并清除非在线玩家旧观察，不宣称全世界材料唯一性。共享箱子/容器在持久位置枚举中按唯一地址仅扫描一次；主出货箱按实际玩家所有者地址区分，迷你出货箱共享钱包读取共享列表、独立钱包读取对应玩家列表，不按访问者重复计数或混淆钱包。远端观察失败/不可用不签发新授权；真实容器互斥锁/访问权、客机本地菜单/钱包/副作用权威与远端游标仍无法由 Host 证明，生产 `BlockedRemoteStorageWorld`、客机执行委托为 null、`RealRemoteWritesEnabled=false` 保持拒绝。保存开始挂起网络并清空排队业务请求/连接视图，但在途协调器证据保留并转待确认；存在未收敛或隔离事务时冻结 Host 会话直至重载，`Saved` 不解除该冻结；正常保存恢复后重新握手/观察视图；旧会话缓存不迁移至新存档会话。SMAPI `Saving` 无法取消原版保存，不伪造取消。
- 验证边界：Production Tests 771/771 通过（含 A3.6 新增 17 项定向回归：视图快照/差量/刷新/过期/旧会话 9 项，跨操作 RequestId、结果操作一致性、终端升级、终态视图推送、保存窗口队列清理与重传限速 5 项，字段 2 项、存储 1 项），Host Release Rebuild 25 个既有 nullable 警告/0 错误，未查询远程 CI；A3.6-R1 定向修复后 Production Tests 778/778 通过，Host Release Rebuild 25 个既有警告/0 错误。以上仍为纯逻辑/内存替身验证；真实双机、必要分屏、无 Mod 客机、真实 NetFields/同步权威、真实容器互斥锁/菜单/钱包/副作用及真实存档重载重放仍待实机验收，不以自动化/构建替代，不宣称 H12/H13 闭环或 Core/Host 最终冻结。

### A3.6-R1 最终定向修复（软件层完成，真实写入关闭）

- R1.1 通知原子性：`HostNetworkClient` 的 `ApplyViewSnapshot`/`ApplyViewDelta` 在触发 `ViewChanged` 前完成缓存替换/校验、视图引用、最高接受修订、`viewExpiresAt` 与刷新需求提交；`InvalidateView`/`Clear`/超时失效同样先提交清空状态再通知。订阅者收到通知后立即调用 `HasUsableView(now)` 或读取 `InventoryView` 不会因旧有效期/刷新状态错误清空新视图。
- R1.2 旧视图防重放：同一连接代际（`Session:Connection`）保留最高已接受的 Core/Physical/View 修订下限与单调性约束；差量失败、观察失败、缓存失效仅清空缓存与当前视图，不清除修订下限。旧快照、同修订重放与过旧差量不能恢复有效缓存；当前连接内必须由严格更新的完整快照（`ObserveFull`）重建，只有真实会话或连接代际变化（新 challenge/ready）才重置修订约束；旧连接数据仍由既有会话/连接/租期校验拒绝。
- R1.3 刷新生命周期：在途只读观察增加有界超时（复用 `HostNetworkSession.QueueMs` = 3000ms）与当前连接内重试，仍沿用单在途观察、1 秒冷却、Host 队列/请求/速率限制；超时后失效旧视图并保留重试需求，迟到旧响应按请求身份/超时被忽略，不污染当前缓存；在途观察期间新增的刷新请求保留到响应完成后继续执行。观察失败或超时不再无限期维持旧视图为最新。
- R1.4 推送与入口门禁：`HostNetworkSession.PushDirtyViews` 发送主动视图前验证当前认证 `Challenge` 的会话、连接代际、确认状态与 `now < ExpiresAt`，过期连接不读取观察回调也不发送；观察回包与主动推送均复用 `HostNetworkWire.MaxViewBytes` 外包长度限制，且仅在有效可发送后提交 `LastView`，避免差量基线漂移。`SmapiNetworkAdapter` 的只读视图查询与刷新入口核验客机身份、主屏幕、世界就绪、当前存档 ID、玩家/Master 身份、非保存状态及 Host peer 在线连接。
- 验证：新增 7 项定向回归（视图通知原子性、缓存失效旧快照重放与观察失败重放、跨连接修订重置、观察超时重试与迟到响应、在途刷新需求保留、过期租期不推送、保存边界清理视图缓存并要求新快照），Production Tests 778/778 通过（0 失败、0 跳过），Host Release Rebuild 25 个既有 nullable 警告/0 错误；`RealRemoteWritesEnabled=false`，真实双机、分屏、无 Mod 客机、真实同步与保存重载实机验收门禁保持保留。

### A3.7 协议与运行时一致性（软件层完成，真实写入关闭）

- 历史查询语义：查询队列/传输超时与不可用返回 `Unavailable`，不再伪装为业务 `Rejected`；业务层查询校验失败、摘要不符或跨操作冲突以非终态 `Conflict` 返回，不污染原请求的 Operation、PayloadHash、去重记录或客户端事务状态；协调器未找到所属记录时返回 `Unavailable`，不创建候选或授权。正常重复请求转历史查询的幂等语义保留，独立只读查询不覆盖内部去重记录。客户端仅在可信且匹配原请求身份/操作/摘要的业务终态结果到达时更新请求状态并确认执行证据，不再因查询失败停止重连重传或清除协调器账本/隔离证据；既有 Committed/Quarantined 防降级与 Rejected→Quarantined 隔离升级保持。三个 Remote Service 的状态映射、查询归一、基础终态与授权编码摘要计算统一复用共享规则。
- 运行时规则指纹：Host 在启动回调全部完成并冻结规则后，构建 `RuntimeRevision` 时显式纳入 `RuntimeComponent("rules","1",core.EffectiveRuleFingerprint)`；内容指纹、Host/Core 程序集标识与游戏/SMAPI 版本组件保持。规则未冻结或有效规则指纹缺失时拒绝计算/打开网络会话，握手比较仍要求运行时修订一致。
- 观察生命周期：`HostNetworkClient` 将探测后的初始自动观察与主动刷新统一到同一单在途观察入口；已有在途观察（含主动刷新）时探测结果不得覆盖其请求身份，并保留在途期间新增刷新需求；超时、迟到/重复响应、冷却与连接切换沿用既有语义，视图修订下限与通知原子性不回退。
- 查询结果语义区分（A3.7-R1）：查询未命中（协调器无记录/未知事务/非所属）返回非业务终态 `Unavailable`，不得形成原事务的 `Rejected` 终态；查询传输超时/不可用同样返回 `Unavailable`；封包解码失败时不进入业务查询，`HostNetworkSession` 在入队前发现无效查询载荷或内外操作不一致时返回 `error/InvalidRequest`。进入业务服务后，查询校验失败、请求摘要不符或跨操作冲突返回非终态 `Conflict`；仅匹配行动者、请求身份与摘要的真实业务裁决才返回 `Pending`/`Committed`/`Rejected`/`Quarantined`。受控业务请求排队超时同样返回 `Unavailable`（普通 Probe/只读观察保留原有独立超时语义），重连后重复申请不会因传输超时被错误锁定为拒绝；查询只读不推进过期授权状态，非法查询/超时均不确认执行证据、不清除账本/隔离、不停止重传。
- A3.7-R1 的 Production Tests 838/838 通过（A3.7 817 基线 + R1 新增 21 项：查询未命中/超时/重连重复申请/三服务网络链 7 项，花卉子代染色体/规则指纹/事件身份/恢复 14 项）、Host Release Rebuild 25 个既有 nullable 警告/0 错误；`RealRemoteWritesEnabled=false` 保持，真实双机与保存持久化验收门禁不变。
- A5 Core 收敛未修改 Host 联机协议、协调器、恢复日志或写入门禁；新增突变稳定性门槛仅在内容配置时纳入 `EffectiveRuleFingerprint`，既有未配置规则指纹保持兼容，握手仍要求运行时修订一致。自然授粉候选排序、突变规则排序与纯稳定性概率查询不消耗额外事务随机性，避免重连/重试导致不同遗传结果；`RealRemoteWritesEnabled=false` 与真实双机/保存持久化门禁继续保留。

## A3 后续最小必要设计

### 传输与会话

- Host 增加薄 SMAPI 消息适配及每存档请求协调器，复用 `GeneticHostProtocol`、`GeneticClientCache`，不将 SMAPI 引入 Core。接入 `Helper.Events.Multiplayer.ModMessageReceived/PeerConnected/PeerDisconnected`（必要时 `PeerContextReceived` 仅用于早期兼容信息），通过 `Helper.Multiplayer.SendMessage` 定向请求主机、结果及授权视图定向发回特定客机；见 [SMAPI Events](https://stardewvalleywiki.com/Modding:Modder_Guide/APIs/Events) 与 [Multiplayer API](https://stardewvalleywiki.com/Modding:Modder_Guide/APIs/Multiplayer)。
- 消息只接受预期 ModID/类型、真实连接身份（FromPlayerID、已批准 peer 与主机观察到的 Farmer），客机只接受当前可信主机发来的回执/视图；载荷中的身份不作为授权来源。握手须校验协议、存档、有效运行时修订（复用 RuntimeRevision，涵盖规则/内容/适配器版本与配置）及 Host 会话代际。一次主机加载生成新会话代际，重连更新连接握手代际但保留同一主机会话内已知请求结果。未就绪、错误会话、未握手、无兼容 Mod 或不明屏幕身份不得执行遗传请求。
- `PeerConnected` 不代表存档/库存已准备完成；握手后仍需实际观察，不依赖客机 InventoryChanged 或仅因枚举到在线玩家就授予写权限。主机退出/重载清理请求队列与会话；分屏状态隔离（必要时 SMAPI PerScreen），不得让次屏启动/关闭全局 Host 保存会话。兼容客户端安装 Mod 并执行拒绝策略是前提；对不装 Mod 或任意直接修改 NetFields 的对端不能宣称安全。若不能阻止不兼容连接触达受管理材料，则禁止该配置下的遗传联机写入并明确不支持，不能仅靠消息认证宣称防作弊。

### 请求身份、授权与执行

- 封包只传白名单操作 ID、请求 ID、会话/连接约束、Core 与必要物理观察修订、源/目标稳定地址、材料 ID、期望数量/指纹或目标地块及合法参数。数量表示请求意图，不是库存事实；不接受客户提供的基因组、候选 Core/库存计划、输出 ID、密钥、价格或权限决定。解析前核验发送者与消息类型，对载荷长度、字段、类型、队列、频率及过期窗口设界；拒绝未知操作。材料/对象不存在、地块不可达、容器不可用、权限不清或实际前态变化时返回拒绝/冲突，不执行任何变更。
- 引入最小可信行动者上下文（认证 Farmer ID/主机解析的 Farmer、会话、位置、可访问物理槽位）；本地主机也是同一边界的行动者。Host 中 `Context.IsMainPlayer` 仍是执行机器门禁，但远端行动者不可等同 `Game1.player`。不替换全局 Game1.player/currentLocation/activeClickableMenu、不伪造菜单或锁，不全局删除 ReferenceEquals 守卫；逐入口改为真实对象、位置、来源/目标权限、容量、持锁及即时前态校验。
- 复用现有 `HostJointTransactionExecutor`、`HostJointInventoryAdapter`、`HostSlotMutationBatch`、`PhysicalInventoryGuard`、`InventoryTransactionValidation`、Core 准备/提交与既有恢复日志。消息接收只解析/排队，由主机游戏线程按有界顺序验证并执行；主机本地操作、自动生命周期与远端命令共用写入门禁，不创建第二事务系统。普通/大箱子执行时必须取得原版可验证的 mutex/容器所有权与真实槽位，重检位置、同一实体和实际权限，不能将客机菜单或其持锁声明当作证据。
- 首先实机探查主机对远端 Farmer/NetFields 的读取、写入、同步回传和存档行为；未证明主机写入会稳定收敛、不会被原版客机回放覆盖前，不开放相应操作。若引擎只允许客机写某字段，先暂停该路径并确认替代设计，不以客机自报成功替代权威提交。表现/音效/本地菜单刷新由结果驱动，不再次执行库存变更；涉及本地游戏副作用的食用、赠礼、商店等逐项核验。

### 幂等与结果

规范 Core 指纹包括操作 ID、显式规则修订号、有序遗传输入、身份、数据版本、染色体计数、等位基因顺序、稀疏位置、家系、标记、可选宿主输入身份及参数。字典顺序规范化，序列顺序保留；从实际执行快照计算。规则修订及宿主身份由调用方提供。等价连续和显式映射可产生不同指纹；请求身份不等于基因型等价。当前协议载荷文本按原文哈希。

- 同一主机会话内，以（存档、会话代际、认证玩家、RequestId）隔离幂等身份；相同请求意图只能执行一次，改变载荷/约束复用 ID 返回冲突。重放先确认会话、发送者、指纹及结果查询权限，再返回已证实结果；仅首次/未开始请求执行实际资源授权，避免因已扣料而将成功重放误判成失败。连接代际变化不允许旧连接包执行；同一主机会话重连可在重新握手后查询原请求。
- 现有 `GeneticHostProtocol.Handle` 的网络 ID/指纹及 `TransactionResult` 不能直接套在生产 `HostJointTransactionExecutor` 现有 ID/指纹和 `JointCommitStatus` 上。需最小调整协议回执契约及业务准备的关联方式：将请求键、规范意图和实际事务 ID/指纹绑定于可信执行证据；有 Core 提交的操作复用同一实际事务及回执，保持现有业务 ID/随机、收获花色等语义；不额外创建只为网络去重的第二笔 Core 交易。不得直接使用客户端载荷作为 Core 候选或业务指纹。多步成熟/授粉→收获等使用现有周期身份及实际主操作结果，不能把前置 Core 提交当作收获成功。
- 整批物理转移/换位、地面全量拾取等可能不改变 Core 修订或产生回执。通过有限会话请求结果记录、精确前后态验证和物理修订绑定成功，不强行制造 Core 提交。请求队列去重状态需覆盖等待、执行、已完成及不确定；有界保留期外必须拒绝旧 ID（例如主机签发的序号窗口/过期代际，不因缓存淘汰而重新执行）。既有 Core 回执保留仍遵循其契约，不随网络缓存清理。
- 结果应明确成功/已复用、拒绝、冲突、暂不可用、恢复所需或结果不确定，并含请求身份、可公开的权威修订及必要刷新提示。只有联合执行及必要提交后校验全部成功才确认当前会话成功；Core 回执存在但实体完成/清理或门禁异常时必须返回恢复所需，不能由回执存在自动认定 Accepted。当前会话成功不等于已持久保存；未知结果不得用新 ID 盲目重试。
- 断连发生在未开始请求：取消/失效且不改状态；已经开始：由主机执行至已验证提交或遵循现有补偿/隔离，断线不删除事务证据、不因网络失败启动业务回滚或重复执行。重新连接通过原请求结果查询、授权视图刷新及重新观察；主机重载后旧会话操作一律失效，按最近有效存档和既有回执/实体证据确认状态，不承诺恢复全部未保存请求，不增设跨存档网络事务日志。

### 物理范围与保存

- `InventoryScan`、`MaterialBindingCodec` 和既有槽位守卫继续作为数量、身份及物理前态依据。补齐生产联合扫描/地址解析的多玩家范围，在每次授权中同时观察相关行动者、受影响及共享容器，消除共享库存多次枚举；复核其他可观察相关玩家的重复材料。局部未知范围不得宣称全世界一致性，离线/未加载/不可观察材料不能作为空槽、丢失或重新登记始祖。上线/重连须重新观察，无法证明地址便拒绝相应写入。
- 稳定容器身份必须与真实列表对应；普通共享箱不按访问者重复计数，独立钱包的迷你/主出货箱按实际库存所有者区分，共同钱包共享列表去重。原版商店临时回购和游标不直接当作持久容器；客机断线/切图/菜单关闭时须安全归还或隔离，实际持久性按现有契约。调整现有保存前后观察、地址解析和必要补偿证据以识别远端所有者，不新建恢复框架，不扩大临时掉落跨存档边界。
- 任何时点（尤其 Saving、恢复开始、返回标题、地图及玩家实体不可用）需阻止新事务，现有事务门禁决定结果；先确认远端持久背包、共享/独立存储和在途/临时槽位可验证，才开放可保存的远端业务。现有 SaveLoaded/Saving/Saved、日志与最近有效存档恢复原则不变。

## A4 原版生命周期与生产入口宿主权威门禁

A4 新增入口全部保持主机权威且不新增平行事务/恢复框架：花盆投料、机器投入消耗（含种子制造机克隆）、祝尼魔自动收获与容器销毁保护均复用现有 `HostJointTransactionExecutor`、`HostJointInventoryAdapter` 联合日志、槽位守卫、逆序补偿和保存冻结。客机对花盆/机器输入与容器销毁保持拒绝或仅提交既有受控意图，`RealRemoteWritesEnabled=false` 时新请求仍返回 `Unavailable`，不签发远端写入授权；祝尼魔仅由主玩家模拟路径执行。新增持久槽位（`machine:` 输出、`stock:junimo-hut:`、`pot-crop:`）纳入 `InventoryScan`/恢复/最终确认，但真实远端 NetFields、双机与真实存档落盘仍待验收；自动化与内存/纯逻辑测试不代表真实联机通过。

## A6 公共 Host API 与权限边界（候选，写入关闭保持）

- Host `IGeneticsHostApi.GetStatus()` 暴露初始化、当前存档会话可用性、`CanWrite`、`Role`（Unknown/SinglePlayer/Host/Guest）与 `RemoteWritesEnabled=false`，供 Base/扩展判断当前多人联机权限；客机提交操作返回 `Unauthorized`，未初始化/无存档/无写入能力分别返回 `Uninitialized`/`Unavailable`，不通过公开 API 授予远端写入或绕过 Host 权威。
- `SubmitOperation` 仅支持主玩家在当前存档可用且拥有写入能力时执行宿主验证过的受限操作（始祖登记与遗传堆叠拆分/合并），复用既有 `HostJointTransactionExecutor`/联合日志/保存冻结与恢复边界；同一存档请求 ID 重复提交相同内容返回复用、不同内容冲突拒绝，不暴露内部事务执行器、恢复日志或可写存储。权限/作用域/请求身份校验不替代既有网络协议；真实远端写入仍由 `RealRemoteWritesEnabled=false` 关闭。
- 公共事件与资源查询限制在主玩家已提交 Core 状态与已安装所有者；客机只保留既有只读授权视图/刷新/通知语义。事件通知只在成功提交后发布、订阅者异常隔离、不持久化、不跨读档重放，不作为网络同步或持久化恢复依据；`SaveSessionChanged`/`RegistrationCompleted` 为进程内状态通知，不改变保存/重连门禁。真实双机、分屏、真实 NetFields/保存重放门禁继续保留。
- A7 集中审查确认联机协议、协调器、请求摘要/幂等/隔离/保存门禁和权限边界保持不变；Host API 资源/事件按已安装所有者提供，客机无主机资源/事件入口且 `SubmitOperation` 返回 `Unauthorized`；`RealRemoteWritesEnabled=false` 继续保持，生产远端拆分/字段/存储写入仍拒绝，真实双机与保存持久化验收延期并如实记录，不因自动化通过开放远端写入。

## Base 与 Host 多人联机职责边界（B0.4 收敛）

Base 正式定位为官方基础拓展包（Official Base Expansion）及独立 SMAPI 模组，与其他玩法拓展包同级，不承担通用网络协议或通用插件/事务框架义务。Base 可负责自身玩法菜单/UI、NPC 对话及互动、品鉴、育种委托、技能职业、玩法经济及自己负责的游戏事件，但不得绕过 Host 现有的权威事务、遗传材料身份管理、库存一致性、持久化恢复及多人联机权限机制。涉及受保护游戏实体、遗传材料及联合状态修改的操作必须通过 Host 正式公共操作接口执行；Host 的 `IGeneticsHostApi.GetStatus()` 权限/角色信息、只读授权视图、事件订阅与受限 `SubmitOperation` 等公共入口可供 Base/第三方使用，客机只读授权视图不授予写入，`RealRemoteWritesEnabled=false` 保持。

- 多人玩法边界随具体玩法按需实现，不提前建设通用同步框架。区分本地显示偏好与主机权威玩法配置；主机权威玩法配置与同步规则按玩法阶段确认。
- 遗传图鉴及已发现知识全农场共享；既有合法掌握/检测基础记录随对应材料或正式知识记录共享；科研经验、技能、职业及个人研究成就独立计算，经验按实际贡献结算，不向所有联机玩家重复发放、不因重复操作刷取。B5.2-R 正常玩法知识获取由主机权威写入并与客机只读同步，不新增检测存档字段/协议或客机写入权限，不自动产生贡献/XP。
- Base 玩法持久化（见 PERSISTENCE.md）不得成为 Core 遗传状态或 Host 权威事务状态的第二权威来源；种质资源库（B3 已确认：共享库存/共享保护由主机权威、个人收藏按玩家/存档隔离、客机只读过滤共享、仅主机写入门禁）、育种/工程、加工等涉及遗传材料的多人写入与共享/锁定范围须遵循 Host 权威操作、材料身份与库存一致性机制，其余范围在对应玩法阶段确认。
- Base 独立工程已随 B0.1 建立（仅运行基础，真实游戏加载待验证）；B0.3 只读浏览器仅在本地读取冻结目录，不建立新多人消息协议、不产生网络写入；B0.4 仅完成文档定位与边界收敛；B2 已实现图鉴知识/科研难度的主机权威只读同步（见下节，自动化验收候选）；其余 Base 玩法及多人联机尚未实现或验证。B0.5 与后续阶段继续保留真实双机、分屏、保存持久化、真实远端 NetFields/库存落盘等验证门禁；第三方模组可按同样契约直接使用 Core/Host，无需安装 Base，亦须遵守主机权威与写入门禁。既有 A1–A7 联机实现与真实双机/保存持久化待验收状态不变。

### B2 图鉴共享与科研难度同步（自动化验收候选）

- **职责**：B2 图鉴知识与存档级科研难度为农场共享玩法数据，由主机（主玩家）权威维护并写入 SMAPI 存档数据；客机只读接收共享知识，不能在本地记录共享发现、不能切换主机难度、不能伪造知识；个人技能/经验/职业属于后续 B5，不进入本阶段共享状态。不提前建设通用同步框架。
- **最小 Base 侧协议**：在 Base 模组 ID `StardewGenetics.Base` 上使用 SMAPI `SendMessage`/`ModMessageReceived` 发送两类最小消息：主机→客机 `codex.sync`（`CodexSyncMessage`：协议版本 2（B5.1 起；旧版本 1 快照被拒绝）、主机存档会话 ID、递增修订、经 `CodexSaveStateCodec` 编码的只读共享知识 v2 状态 JSON（显式不含个人贡献））与客机→主机 `codex.request`（空请求，仅触发主机广播当前快照，不携带任何写入/发现数据）。主机在状态变化/保存加载/连接建立时广播，客机在进入存档后等待并周期性只读请求；客机仅处理来自当前主机玩家/主机 peer 的同步消息，忽略其他来源，拒绝版本不符、会话不符、旧修订、重复乱序或非法编码快照且不改变已有状态；同步失败/未收到前图鉴显示等待主机同步状态，不伪造知识。
- **权限与边界**：客机无法通过 Host `IGeneticsHostEntityInspection` 读取材料详情（Host 对非主玩家返回 `Unauthorized`），不得绕过 Host 权限；Base 同步仅承载玩家知识/难度，不承载遗传材料生产写入，不修改 `RealRemoteWritesEnabled=false`、Host A3 事务账本、恢复日志或权限契约。Host 权威装置仍为 Core 遗传材料、库存与事务的唯一权威；Base 共享状态不成为第二权威来源。
- **验证门禁**：纯逻辑测试覆盖主机权威/客机只读、难度切换保知识、快照版本/会话/修订/损坏校验、存档重置与快照隔离、不泄露隐藏知识；真实双机握手/同步时序、重连、分屏、客机权限与存档落盘仍需 B10 实机验收，不得以自动化测试宣称联机功能已验收通过。

### B3 种质资源库共享、个人收藏与共享保护（自动化验收候选）

- **共享范围与权威**：种质资源库库存、记录位置/模板及共享保护状态为全农场共享玩法数据，由主机（主玩家）权威维护并持久化于 Host Core 检查点；仓储操作（存入/取出/记录合并/共享保护切换）仅主机经 Host 正式 `IGeneticsHostGeneBank` 受限接口执行，复用 Host 联合事务、恢复日志、保存门禁、权限与材料身份校验。Host `GetGeneBank`/`SubmitGeneBankOperation` 对客机/非主玩家/未授权/未初始化/不可用存档明确返回拒绝；`RealRemoteWritesEnabled=false` 保持，不开放远端遗传生产写入、并发写入或客机共享库存写入。
- **个人收藏与共享保护分离**：个人收藏为每位玩家独立的存档级偏好（主机 SMAPI 存档数据 `genetics-bank-favorites-v1` 按玩家 ID 隔离；客机本地按存档哈希+玩家 ID 隔离文件），不共享、不代表材料所有权或库存副本、不影响共享库存权威与保护状态；收藏失败/失效引用不影响材料；B3-R1 起仅在真实运行时从完整可信有效权威主机快照或已同步有效客机共享快照清理失效收藏，未初始化/不可用/损坏/来源无效/未同步绝不清理并走既有有界保存重试。共享保护为记录级权威状态：Host 明确禁止任意受保护记录合并（`host.bank.protected_merge_forbidden`），批量/一键合并不得仅靠界面跳过；受保护记录仅允许显式手动单项取出并需 `ManualOperation` 意图与绑定实际记录/材料/数量/目标前态/修订的确认令牌，非手动/批量请求拒绝（`host.bank.manual_operation_required`），部分取出后剩余记录保留保护；Base 界面以不同标记/操作区分收藏与保护。客机收藏本地隔离，不共享给主机或其他玩家。
- **客机只读共享展示**：客机可按只读权限查看主机共享种质库的经可见性过滤展示：主机经 Base 侧 SMAPI 只读消息（`StardewGenetics.Base/bank.sync` 与 `bank.request`，协议版本 1、会话 ID、递增修订、主机当前 `Difficulty` 与 CodexRevision、已按当前主机难度/知识过滤的 `GeneBankSharedRecord` 展示数据）同步；客机 `GeneBankGuestSession` 校验版本、会话绑定、严格递增修订、记录唯一性、载荷边界与最多 50,000 条（与 Host 对齐），并要求消息难度与 CodexRevision 精确匹配当前已同步 Codex 状态，拒绝非主机来源/错会话/旧修订/重复/损坏/超限/旧难度或旧知识快照；客机 Codex 状态或难度变化时清空旧共享快照并尽快重新请求权威快照；共享记录不包含原始未过滤材料/基因组/隐藏字段。客机仅可在只读共享视图与本地收藏间交互，存取/合并/保护操作在 Base 与 Host 两侧均被拒绝并显示明确只读原因；Base 同步消息只承载只读展示快照，不触发 Host 权威写入、不携带写入请求、不伪造已成功存取，不绕过 Host 写入门禁，不建设通用多人网络协议框架。
- **验证门禁**：纯逻辑覆盖主机/客机权限、只读快照过滤与隐藏字段防护、版本/会话/修订/重复/损坏/超限/难度与 CodexRevision 校验、个人收藏隔离/权威快照清理与共享保护状态；真实双机握手/同步时序、客机实际权限拒绝、分屏/重连与存档落盘集中至 B10 与玩家预览阶段验证，不得描述为实机验收通过。

### B5.1 科研数据 v2 同步与个人贡献边界（2026-12-18，开发完成、自动化验收通过、实机验收待完成；SpaceCore 联机未验证）

- **单人/主机先行**：B5.1 只落实单人/主机科研数据基础；农场共享知识、检测事实与科研难度继续由主机权威保存于 `genetics-codex-v2`（旧 `genetics-codex-v1` 仅作主机侧只读迁移源，客机不执行迁移）；个人贡献基础记录位于主机科研数据 `Contributions`，按稳定玩家 ID（`UniqueMultiplayerID` 十进制字符串）归属，仅存事件 ID/引用键/类型/游戏日，不含 XP/等级/职业，不复制知识/基因组；SpaceCore 经验、等级、职业按 D01 由 SpaceCore 权威管理：B5.1-R2 已真实注册技能/职业并从本机玩家 `professions` 读取职业状态（唯一接线效果为育种家传统育苗成本，默认中性 1.0），真实 XP 结算仍关闭、不写入 SpaceCore 经验；SpaceCore 自身 `skills` 存档数据与网络同步由 SpaceCore 管理，未实机验证。
- **只读同步边界**：`CodexSession.SyncProtocolVersion=2` 复用既有只读协议校验（主机玩家来源、协议版本、会话绑定、严格递增修订、合法 v2 编码、长度上限），拒绝旧协议版本 1、错会话、重复/乱序、非主机来源与损坏快照；`CodexSaveStateCodec.EncodeForGuestSnapshot` 编码时显式清空 `Contributions`，客机 `ApplyGuestSnapshot` 解码后再次清空个人贡献，确保客机内存状态仅含共享知识/难度、不接收或持久个人贡献；四档 `GeneticsVisibility` 可见性语义与图鉴/种质库/育种过滤保持不变，不泄露隐藏遗传信息或贡献引用。
- **写入与延期边界**：`CodexSession.RecordContribution` 仅主机可写状态可记录（应用后递增修订），只读主机状态返回 `DeniedUnavailable`，客机返回 `DeniedGuestReadOnly`；客机不调用 `ReadSaveData`/`WriteSaveData`、不写共享知识或贡献、不能自报贡献/主动检测/写 XP（D02 延期独立专项）；不新增贡献同步消息，不修改 Host A3 权限/事务/远程写入契约，`RealRemoteWritesEnabled=false` 保持；既有 Base 只读协议（`bank.sync`/`breeding.sync`）继续以已同步 Codex 状态难度/CodexRevision 校验。**B5.2-R**：主机事件订阅/知识获取队列仅在主机可写状态处理并由既有 `codex.sync` 只读协议同步；客机不订阅写入、不接收个人贡献，未新增消息类型/字段/跨键事务或实机结论；独立检测玩法延期（不新增客机检测/贡献入口）。
- **验证门禁**：纯逻辑测试覆盖客机贡献写入拒绝、只读主机拒绝、主客快照 v2 协议/版本/会话/修订校验、客机快照不含贡献、四档可见性与既有图鉴过滤；B5.1-R1 补充覆盖贡献数量/JSON 总长度容量边界在主机可写状态内返回 `CapacityExceeded` 且不修改状态/修订，不改变共享快照与客机只读边界，未新增同步消息；B5.1-R2 仅完成本地 SpaceCore 1.28.4 真实技能/职业注册与职业状态读取（开发完成、自动化验收通过、实机验收待完成），未新增 Base 同步消息、未开放客机 XP 写入或经验结算；真实双机/分屏/重连、客机权限与存档读回集中 B10 实机；SpaceCore 角色经验/职业选择/分屏/双机同步及其 `skills` 存档未实测，不得描述为已验证。

## 客户端视图

主机按认证玩家实际许可范围构建不透明资源视图。只发布所需材料身份/数量及允许展示的信息；不发送完整 Core 快照、Host 密钥、内部准备候选或不经筛选的回执事件。差量支持增、改、删，要求精确基础视图修订；拒绝不同握手/会话/范围、旧快照及乱序差量。完整快照用于初次同步或版本缺口及重连；权限变化即换范围并重建缓存。

Core 修订和物理/授权视图修订须分离：目前整批移动不推进 Core 修订，故复用 `InventoryRevisionTracker` 的观察版本语义或等价会话内视图修订（以实际权限范围与观察变化推进），在同一范围内保证单调，不能把全部扫描固定为 0 或只看 Core Revision。客机缓存未就绪、不一致或超期时受管理动作继续拒绝，发起有界刷新；消息处理需限制载荷、队列及速率，较大视图按授权范围分页/必要时分块，先核验完整性后一次替换，不应用半快照。原版游戏实体同步与遗传视图同步独立核验，不通过视图修改权威库存。

## 可靠事件

提交回执作为事件发件箱，独立订阅者游标按修订号和事件序号处理，失败停止。宿主通过回调保存确认游标，绑定同一存档；恢复从最后确认之后继续。至少一次投递，处理器按事务 ID 和事件序号去重，尤其在副作用完成但游标未保存时。回执清理及公共分发器集成须核查，不能假定已完成。A6 的 `IGeneticsHostApi.GetEvents` 仅提供当前存档内存订阅：只投递实时成功提交事务的领域事件，订阅者异常隔离、不能修改内部状态；事件不持久化、不提供恢复/重放或重复通知保证，订阅者须按事务/事件身份去重并在需要时重新查询；Host 资源注册完成与会话状态变化为独立进程内生命周期通知。A3 可先在现有提交结果后投影授权视图；不为网络同步重建通用事件系统。

## 验收

按 [ROADMAP.md](ROADMAP.md) 推进并执行 [TESTING.md](TESTING.md) 的 A3 测试矩阵；Core 协议测试不证明真实 SMAPI 联机、远端物理库存或无 Mod 客机的安全性。A 阶段已完成，Core/Host 进入开发/基础架构冻结及公共 API 软冻结；Base B0.1–B0.3 及 B0.3-R1 定向收敛已建立独立工程、最小运行基础、官方最小遗传内容框架及 StardewUI Continued 最小只读 UI（自动化候选，真实游戏、Content Patcher 与 StardewUI Continued 加载待验证），B0.4 已完成初版玩法需求、官方基础拓展包定位与玩法驱动路线调整（仅文档，玩法未实现、未来物种不在初版范围）；B0.3 只读浏览器仅在本地读取冻结目录，不建立新多人消息协议、不产生网络写入或 Host 权威事务，B0.3-R1 已通过 SMAPI `PerScreen` 隔离每屏菜单控制器以避免跨屏幕关闭/释放/阻止菜单；B2 增加 Base 侧图鉴/难度只读主机同步（自动化候选，真实双机/分屏/权限待 B10 验证）；B3 增加主机权威种质库库存/共享保护、Base 侧过滤只读共享展示与个人收藏隔离，B3-R1 增加受保护合并禁止/手动取出意图、权威快照收藏维护及客机 50,000 条上限/难度与 CodexRevision 匹配校验（自动化候选，真实双机/存档/权限待 B10 验证）；Core/Host 不新增 UI/技能/配置框架依赖（架构与框架选型见 ARCHITECTURE.md），真实远端写入仍保持关闭。

### B4 育种工作台多人边界（自动化验收候选）

- **主机权威**：Host `IGeneticsHostBreeding.GetBreeding`/`SubmitBreedingOperation` 仅主机主玩家可用；客机/未知世界/写入门禁关闭/未授权明确拒绝；所有正式育苗/取苗/移栽/自交/杂交/领取/恢复继续经 Host 权威联合事务与保存门禁；`RealRemoteWritesEnabled=false` 保持，不新增通用网络协议。
- **客机只读摘要**：Base 客机通过既有主机权威只读同步模式接收 `StardewGenetics.Base/breeding.sync`（`BreedingGuestSyncMessage`：版本、会话、递增修订、科研难度、CodexRevision 与最多 64 条批次摘要：批次 ID/模式/状态/提交完成日/尝试数/产出数），不包含亲本、产物基因型或隐藏遗传字段；客机校验来源主机、协议版本、会话绑定、递增修订、难度与当前同步 CodexRevision 精确匹配并拒绝伪造/过期/超限消息，客机只能只读查看状态与主机操作限制提示，不能创建批次、占用亲本、消耗材料或领取产物；Base 消息不触发权威写入。
- **验证边界**：真实双机联机、重连、分屏与存档读回集中至 B10 与玩家预览阶段验证，不能将自动化握手/过滤测试描述为实机联机验收通过。

### B5.2-R 知识获取与可见性多人回归（2026-12-18，开发完成、自动化验收通过、实机验收待完成；未实机）

- 负责人确认独立检测玩法延期，遗传信息获取与展示统一由现有难度契约控制；B5.2-R 未修改 `RealRemoteWritesEnabled=false`、Host 权限/事务/网络契约、客机只读协议 v2、种质库/育种共享快照校验或客机只读限制。
- 主机事件订阅与 `CodexKnowledgeEvents` 仅在主机可写状态（`CodexSessionRole.Host` 且 `CanWriteSharedState`）处理；客机/只读状态直接忽略，不产生共享知识写入或本地存档写入；新增知识经既有 `codex.sync` 只读快照同步，快照仍清空 `Contributions` 且协议/会话/修订/难度/CodexRevision 校验不变。
- 自动化回归覆盖客机事件处理拒绝、观察/难度修改拒绝、快照共享知识同步且不含贡献/不泄露隐藏字段；未验证真实双机、分屏、重连或保存读回，继续保留 B10/专项实机门禁，不以自动化结果宣称联机实机通过。

### B5.3 科研贡献/实践/结算多人边界（2026-12-18，开发完成、自动化验收通过、实机验收待完成；未实机）

- **权限与门禁不变**：Host 权威、客机只读、`RealRemoteWritesEnabled=false`、既有 `codex.sync`/`bank.sync`/`breeding.sync` 协议与校验均未修改；客机不订阅/不处理进度结算（`CodexRuntime.OnKnowledgeEvent`/`ProcessPendingKnowledgeEvents` 仅主机可写状态），`CodexSession.TryApplyProgression`/`MarkResearchSettlementOutcome`/`PruneProgression` 对客机返回 `DeniedGuestReadOnly`、只读主机返回 `DeniedUnavailable`。
- **归属规则**：进度结算读取 Host 已提交事件载荷与本地主机提交上下文；载荷存在 `player:<id>` 容器时要求唯一且等于候选玩家，冲突/多玩家/不匹配返回无归属并不发奖/不计实践；无显式容器时仅接受主机本地提交上下文候选，客机/未知/缺失上下文不推断、不默认给其他玩家；不向全员重复发放。自动化和批量按已提交实际成功成果计数，语义与手动一致；失败/回滚不产生事件，归属不明不结算。客机主动贡献与客机经验结算继续按 D02/X01 延期独立专项，不开放远端写入。
- **隐私与概览**：`CodexSaveStateCodec.EncodeForGuestSnapshot`/`ApplyGuestSnapshot` 清空 `Contributions/ResearchAwards/PracticeStates/RecentPracticeEvents`，主机快照不含个人 AwardId/FactKey/事件键；`ProgressionOverviewBuilder` 在客机视图隐藏个人成果/近期贡献并提示私有数据不同步，仅显示本地 SpaceCore 档案进度与共享技术/计划状态；四档难度下均不输出稳定事实键/内部标识/固定奖励表；科研成果归农场事实一次、贡献归实际发现者，新玩家加入不重置首次成果，个人等级/职业/实践累计独立（自动化验证；真实双机/重连/分屏/SpaceCore 技能同步待实机）。
- **验证边界**：`B53ProgressionTests` 覆盖客机 ApplyGuestSnapshot 清空新字段、客机/只读写入拒绝、未知/冲突归属拒绝、跨玩家不重复事实、客机概览不泄露私有数据与源码门禁；未执行真实双机/专线/分屏/保存读回，保留 B10 与专项实机门禁，不将自动化结果表述为联机实机通过。

### B4-R 沉浸感玩法多人边界（2026-12-18；B4-R1 同步已确认设计，未实现）

> 本节记录 B4-R 新玩法（B18–B46）的多人边界调查与 **B4-R1（2026-12-18）已确认设计 D02/D04/D06/D07**；不修改既有 A1–A7 权限/事务/网络契约，不新增 Base 远端写入；`RealRemoteWritesEnabled=false` 保持。D02：多人数据模型先行，B5 完成单人/主机完整科研闭环，农场共享知识/检测记录/种质库，个人独立技能/职业/经验/贡献/收藏，共享知识不共享经验，主机确认新知识，客机不得自行声明贡献，信息受难度/知识/个人能力约束；客机信息同步仅按现有安全能力接入，**客机主动检测与经验结算延期独立专项**；D06：成果归农场、贡献归个人（见下方归属表）；D04：X03-A 已确认缺陷但当前阻塞，X03-B 在 B8 前按原版兼容任务交互与 Base 专有委托逻辑混合模式实施；D07：配置优先、最终资产/CP 支持第三方 NPC 偏好/委托/品鉴/加工/来源/本地化，校验/冲突诊断/本地化回退明确，内容缺失不得静默删除材料/历史。需求状态见 [REQUIREMENTS.md](REQUIREMENTS.md)，数据归属见 [PERSISTENCE.md](PERSISTENCE.md)。

#### 既有原则（保持不变）

- Host 是 Core 遗传数据、受保护游戏实体、库存与联合事务的唯一权威；客机只提交意图、维护只读授权视图，不本地先扣料/生成/提交遗传材料变更；`RealRemoteWritesEnabled=false` 下不签发真实写入授权。
- 现有 Base 侧同步均为只读展示协议：`codex.sync/request`（图鉴知识/难度）、`bank.sync/request`（过滤后种质库快照）、`breeding.sync/request`（批次摘要），主机权威、客机只读、版本/会话/递增修订/难度/CodexRevision 校验；客机不写共享状态，个人收藏/偏好本地隔离。
- 新玩法涉及受保护材料/实体/经济变化时，必须复用 Host 正式公共操作/权威事务与权限，不得以 Base 自有消息/本地文件绕过；只读投影不能修改权威库存。

#### 新玩法权限与现状映射（规划边界，未实现）

| 玩法域 | 权威/共享（B4-R1 已确认归属） | 客机当前权限与缺口 | 阶段实现/剩余细节 |
|---|---|---|---|
| 普通农场主自然感知、自动始祖、自然授粉/克隆 | Host 主机权威生命周期；结果经宿主视图/同步可见 | 主机自动正常；客机 `OnSaveLoaded` 关闭 Core 会话，`InspectEntity` 对非主玩家 `Unauthorized`，`TryRegisterRemoteFounders` 因 `RealRemoteWritesEnabled=false` 不能登记始祖；客机只读共享图鉴/库摘要 | D02：客机信息同步仅按现有安全能力接入；不开放远端材料写入/始祖登记；双机实机待 B10 |
| 图鉴知识、既有检测基础记录、科研难度 | 知识与难度农场共享（主机权威）；贡献/技能/等级/经验/职业个人（SpaceCore 权威，D01/D02/D05） | 客机只读接收知识/难度快照，不能提交贡献或改难度；B5.1-R2 已真实注册技能/职业并仅读取本地玩家职业状态，真实 XP 结算仍关闭；B5.2-R 主机正常玩法知识获取/等价继承经既有只读协议同步，客机不写共享状态；SpaceCore `skills` 经验同步未实机 | D02：B5 单人/主机完整闭环，主机确认新知识，客机不得自行声明贡献；独立检测玩法延期、客机主动贡献/经验结算延期独立专项；SpaceCore 技能页/职业选择/经验保存/分屏/双机边界保留 B10 实机验证 |
| 种质资源库、保护与收藏 | 库存/保护/种质库 Host 权威农场共享；收藏个人（主机存档/客机本地）；项目支持个人/共享，候选标记跟随项目（D06） | 客机只读过滤共享快照，写入/合并/保护拒绝；个人收藏本地；无项目/候选同步 | B5.4 设计项目/候选同步与共享写入权限/冲突；项目不赋予材料私人产权；不新增远端写入 |
| 传统育种工作台与实验植株批次 | Host 权威共享批次/占用/材料；结果只读摘要同步 | 客机只读接收批次摘要，不能育苗/取苗/移栽/开批/领取/提交 | 客机参与育种/排队范围随阶段确定；项目/候选共享按 D06；主机权威不变 |
| 登记、采用、品种历史、世界反馈 | 农场共享世界状态，主机权威 `genetics-*` 规划键（D06） | 尚无实现/同步；客机如注册编辑器仅本地/待协议 | D06：品种稳定身份与名称分离，记录登记者、可证实的育种贡献者及所属农场，允许多贡献者、不计算复杂比例；登记/历史/采用/商业解锁归农场；具体客机写入/重名/改名随 B8/B9 设计；内容缺失不得静默删历史（D07） |
| NPC 偏好、隐性需求、显性委托、品鉴 | 偏好/需求等配置为官方内容资产（最终资产/CP，D07）；正式委托归农场共享（D06）；发现/委托/品鉴的归属与可见范围按 D06/阶段细化 | 尚无实现/同步；原版礼物消耗仅主机主玩家路径已接入（`NPC.receiveGift`/`consume.gift`）；X03-A 原版任务/特别订单扣除已确认缺陷且阻塞 | D04/D06/D07：X03-B B8 前混合委托，隐性需求不建任务，交付不重复结算；客机能否检测/品鉴/提交委托与交付方式待阶段权限设计与实机；X03-A 需 Host 订单容器/托管专项设计 |
| 商业关系、长期采购、直接供应 | 主机权威农场共享；配置官方 JSON/最终资产（D06/D07） | 尚无实现；Host 生产商店/出货远端路径仍阻塞（`RealRemoteWritesEnabled=false`） | D06：金钱遵循原版钱包设置，采用及商业解锁归农场，经验/荣誉归实际贡献者，居民关系遵循原版个人机制；客机能否出售/采购或只读及授权经营 P2 范围随 B9 确定 |
| 事业档案、品种历史查看、收藏/候选 | 档案为派生聚合视图；个人贡献/技能/收藏个人；共享事实农场权威（D06） | 尚无实现；可先主机本地聚合 | 个人/农场档案分别聚合，不重复持久化事实；交付不重复结算；客机本地缓存/只读同步与可见范围随阶段确定 |

#### 科研贡献与检测的多人边界（B4-R1 已确认 D02/D06）

1. **知识共享与个人成长分离（D02）**：农场共享知识、检测记录与种质库；个人独立技能、职业、经验、贡献与收藏。共享知识不共享经验；主机确认新知识，客机不得自行声明贡献；信息仍受难度、知识与个人能力约束。
2. **实施节奏**：B5.1 多人数据模型先行；B5 完成单人/主机完整科研闭环（检测/知识/贡献/SpaceCore 经验/防刷/迁移）；客机信息同步仅按现有安全能力接入；客机主动检测与经验结算延期，作为独立专项，不开放远端写入。具体远端只读视图/写入权限与同步协议细节后续设计并经实机与授权。
3. **SpaceCore 多人边界（D01/D02）**：SpaceCore 为 Base 必需依赖并在 B5.1-R2 真实接入（最低 1.28.4，Base 通过可配置路径引用且不分发程序集），由 SpaceCore 权威管理经验/等级/职业；Base 集中适配、不重复保存 XP、不建备用技能系统；B5.1-R2 仅注册技能/职业并读取本地玩家职业状态，真实 XP 结算关闭，不写任何玩家经验；SpaceCore 自身负责其 `skills` 存档数据与网络消息，Base 不新增 XP 同步协议；不得让客机直接写其他玩家经验，真实分屏/双机角色技能/职业选择/经验同步待 B10 实机验证。
4. **多人事业归属（D06）**：成果归农场、贡献归个人。种质库、知识、登记品种、历史、采用、商业关系、正式委托农场共享；技能、科研/育种贡献、收藏与界面偏好个人独立。育种项目支持个人/共享，候选标记跟随项目归属，项目不赋予材料私人产权。品种稳定身份与名称分离，记录登记者、可证实的育种贡献者及所属农场，允许多贡献者，不计算复杂贡献比例。金钱遵循原版钱包设置；经验/荣誉归实际贡献者；采用及商业解锁归农场；居民关系遵循原版个人机制；交付不得重复结算。个人/农场事业档案为聚合视图不重复持久化事实。不建复杂产权/角色权限系统，具体写入权限随阶段确定，主机权威及远端门禁不变。
5. **原版任务与 Base 委托**：X03-A 已确认普通交付任务/特别订单受保护材料扣除绕过 Host 且现有契约缺少订单容器/托管与任务状态协调，报告阻塞（见 REQUIREMENTS X03-A）；X03-B 在 B8 前按 D04 混合模式设计实施，正式委托归农场共享、交付不重复结算，不开放远端写入。

#### 实际未决项（实现细节/权限/实机，不擅自冻结）

1. 客机主动检测/贡献/经验结算独立专项的协议、权限与主客数据模型实现细节（D02 已确认不作为 B5 完整闭环阻塞，不开放远端写入）；B5.1-R2 已确认真实 SpaceCore 1.28.4 经验增加 API 无幂等/查询契约，B5.3 仍按至多一次设计目标与实机保存时序核验，不宣称保证成立。
2. 项目/候选个人/共享的具体写入权限、客机编辑同步/冲突处理与离线/重连行为（D06 已确认支持个人/共享、候选跟随项目）。
3. 品种登记/命名/重名/改名/结构版本变更及可证实贡献者在多人的具体实现与客机写入权限（D06 已确认身份/名称分离、登记/历史/采用/商业解锁农场共享、贡献个人、多贡献者）。
4. 委托交付（遗传材料/加工品/金币）与奖励（经验/好感/材料/承载物）的具体权限/客机交付方式与副作用权威（D06 已确认成果归农场、贡献归个人、交付不重复；X03-A/X03-B 设计见 D04）。
5. 隐性需求发现、品鉴记录、采用/历史/商业记录具体可见范围与客机同步细节（D06 已确认共享/个人归属原则）。
6. X02 命名初始群体/来源映射在多人下的权威/同步/存档/指纹/保存边界（D03 原则批准，B8 前专项）；**X02 状态更新（2026-12-19）**：命名初始群体仅本地主机可选，未改远端协议/权限，来源映射仍未实现（见文末 X02 节）；X03-A 订单容器/托管契约与 X03-B 委托设计（D04）。
7. 长期多人性能/数据增长（项目、候选、历史、贡献、采用、品鉴）与重连/重载一致性验收阈值（X04 优先 Base 有界分批/缓存）。

#### 验证与门禁

- 上述新玩法均未实现（D01–D08 为已确认设计原则，不代表实现完成）；B4-R1 未修改任何多人协议/网络代码，未开放真实远端写入；既有 A3 真实双机、分屏、存档读回门禁保持；新增 Base 只读同步若在后续阶段实现，须沿用主机权威、版本/会话/递增修订/难度/CodexRevision 校验与只读客机约束，真实双机验收集中 B10。B4-R/B4-R1 文档结论不构成多人联机验收或写入门禁开放；`RealRemoteWritesEnabled=false` 保持。

### B5.3-R1 通用玩法策略多人边界（2026-12-18，未开放远端写入）

- **Host 权威身份与拒绝伪造**：`HostGameplayPolicyContext.PlayerId` 由 Host 从真实玩家（`Game1.player.UniqueMultiplayerID`）与真实槽位/材料/设备/日期构建，不接受 `HostBreedingRequest`/预览请求携带玩家身份、职业、等级或基础费用；Base 职业策略回调先核对 `context.PlayerId` 与本机权威玩家一致再读取本地 SpaceCore 真实职业状态，不信任请求声明；伪造 `FeePerItem`（`host.gameplay_policy.fee_mismatch`）、期望费用/消耗/产出与权威计算不符（`host.breeding.preview_changed`）、非法策略/冲突/溢出均拒绝且不改余数/资源/金币。
- **权限与客机**：`StartupApi.PreviewGameplayOperation`/`SubmitBreedingOperation` 对客机返回 `Unauthorized`（`host.main_player_required`）、未初始化/无存档/未知角色拒绝、未授权所有者返回 `Unauthorized`；`GetBreeding` 客机拒绝；Base 工作台客机保持只读摘要且不调用预览/提交；余数作为 Host/Core 权威检查点状态仅由主机保存，客机不写本地科研/玩法权威副本；同存档重复 RequestId 按规范内容指纹幂等返回 `Reused`，不同内容冲突拒绝；自动化/批量/机器触发仍要求真实主机玩家归属（`InterceptManagedMachineConsumption` 仅主机本地玩家），未知/非本机归属拒绝且不派发。
- **远端门禁与验证**：未修改 Host 网络协议/远端写服务，`RealRemoteWritesEnabled=false` 保持、不扩展 X01（客机主动贡献/权威策略执行/经验结算仍延期）；不新增跨存档网络日志或通用同步框架；`B5R1GameplayPolicyTests` 覆盖 StartupApi 预览/提交客机与未授权拒绝、重复请求幂等/冲突、真实上下文玩家校验与策略组合；真实双机、分屏、客机只读重连与真实 SpaceCore 职业同步未实机验证，保留 B10/专项门禁。

### B6.0 基因工程多人、权限与第三方边界（2026-12-18，仅文档；未改网络/权限）

- **写入门禁保持**：工程预览/提交/完成/领取/查询与承载物受管操作在实现时必须沿用 Host 主机权威：仅主玩家本地真实 `Game1.player` 且主屏/世界/存档会话可用；`StartupApi` 校验已安装所有者/未初始化/无存档/角色；客机拒绝写入与权威预览，仅沿用现有只读 `codex.sync`/`bank.sync`/`breeding.sync`（视需要增加只读工程队列/档案投影时仍须遵循版本/会话/递增修订/当前难度与 CodexRevision 校验，不新增强制同步协议）。`SmapiNetworkAdapter.RealRemoteWritesEnabled` 保持 `const false`；`RealExperienceSettlementEnabled=false` 保持；不扩展 X01、不开放客机主动贡献/工程提交/经验结算、不签发远端写入授权。真实双机/分屏/重连/保存重放仍留 B10/专项。
- **归属与自动化**：工程请求玩家/操作者取 Host 真实提交上下文，不接受请求声明或客户端自报身份；自动化/批量/机器路径仅接受主机本地真实玩家归属，载荷存在明确 `player:<id>` 容器时须唯一一致，缺失/冲突/未知归属不默认派给任何人、不扣料/不建任务/不完成/不发放；客机或只读来源拒绝。重复请求需按持久任务状态+请求指纹/回执幂等或冲突拒绝，不能只依赖会话内存缓存；跨读档/重启不承诺未经验证的幂等/至多一次。
- **第三方与无 Base**：Core/Host 不依赖 Base/StardewUI/SpaceCore；第三方可不安装 Base 直接使用 Core/Host 合法工程能力，并可按启动窗口/所有者命名空间/冻结规则注册内容与策略；不得绕过合法性/权限/事务直接修改 Core/Host 持久状态、背包/金币或任务，不成为第二权威。Base 四页工作台/解锁/职业只是官方使用者：客机只读显示共享队列/档案时按既有可见性与只读过滤，不显示隐藏基因型/位点/连锁/溯源/私有信息，不调用提交/领取。真实第三方加载/权限拒绝留 B6.2/B6.5 与 B10/专项。
- **容器与地图边界**：承载物复用受管材料身份/数量守恒/槽位/恢复；当前 Host 只完整权威扫描主玩家背包、种质库/育种等虚拟槽与特定受保护路径，普通箱子未完整纳入 Host 事务（`SmapiContainerHook` 只阻止销毁/倾倒含受管物品的箱子/机器，`SmapiInventoryScanner` 仅背包）。D12.2 普通箱承接承载物须在 B6.1/B6.2 明确可验证箱内身份/堆叠/保护/转移/恢复并在无法安全接管时拒绝；不支持的第三方/特殊容器保持不支持并明确拒绝，不把销毁保护或只读观察表述为完整容器事务。旧 `QuestContainerMenu`/订单容器等 X03-A 未闭合路径不在 B6 擅自开放。
- **调查项与验证**：当前无工程任务/公共接口/承载物数据模型/多端同步改动；B6.0 只归档 D12.7 边界与待批契约（见 [BASE_DESIGN.md](BASE_DESIGN.md) 28、[API.md](API.md) B6.0、[PERSISTENCE.md](PERSISTENCE.md) B6.0）。未 build/test、未实机；工程权限/客机拒绝/未知归属/第三方无 Base 测试列 [TESTING.md](TESTING.md) B6.0/G 节 B6.2/B6.3/B6.5；真实多人/分屏/保存崩溃窗口/真实 SpaceCore 职业同步保留 B10/专项。

### B6.1 Core 承载物/工程溯源同步与 E5/E6 多人边界（2026-12-18，Core 自动化验收候选；未改网络/权限/Host）

- **本轮范围**：仅 Core 新增单等位基因承载物模型/纯规划/应用/溯源与可选快照字段，未修改网络协议、Host 同步/授权、客机读写边界或 `RealRemoteWritesEnabled=false`；未新增工程任务/队列/托管槽/共享快照；Host 工程权威操作/任务三态/客机只读工程队列与档案投影留 B6.2/B6.4。Core 承载物恢复/绑定校验为单机/主机权威候选状态基础，不替代 Host 远端权限或库存证明；`InheritanceCarrierBindingCodec` 只定义版本化引用/数量/载荷解析，不开放远端写入、不改变旧 `MaterialBindingCodec` v1 或远端事务观察范围。
- **E5 容器/普通箱与自动化**：Core 提供承载物等价/拆分/合并/消耗与绑定原语，但普通箱、种质库、背包的物理扫描/存取/堆叠保护/恢复仍须 B6.2 Host 阶段实现并闭环；当前 Host 只完整权威扫描主玩家背包等既有范围，普通箱缺口未闭环，特殊容器与第三方自动化暂缓并明确拒绝；不得把 Core 原语或销毁保护描述为已支持普通箱事务，也不得在 B6.2 前默认把未知/冲突自动化归属归给玩家。
- **E6 世界时间与多人同步**：Core 仅记录调用方提供的 `GeneticTime`（时钟一致/非递减），不实现游戏时钟/跨日/暂停/睡眠/晕倒/离线/multiplayer 主机时间同步；E6 规定的 24 游戏小时=一日、睡眠/晕倒计入、暂停/离线不推进、读档恢复、向上取整 10 游戏分钟及跨日/凌晨/时间异常/多人同步调查与实机核验留 B6.2，不得直接做 `DaysPlayed*10000+timeOfDay` 时长算术或反向重构育种时钟。真实多人/分屏/保存崩溃窗口/重连/性能仍留 B6.5、B10 与专项实机，不宣称自动化已替代。

### B6.2 即时工程权限、容器与多人边界（2026-12-19，自动化验收候选；未实机验证）

- **写入门禁**：`IGeneticsHostEngineering` 预览/执行仅在 Host 初始化、存档可用、主玩家本地真 `Game1.player`、世界对角为 SinglePlayer/Host 时可用；客机在 `StartupApi` 即返回 `Unauthorized/host.main_player_required`（预览亦拒绝），未安装所有者/未初始化/无存档/写门禁关闭分别明确拒绝；执行要求 `canWrite` 与 `HostSaveSession.CanBeginTransaction`，提交仍只走主机 `HostJointTransactionExecutor`。`RealRemoteWritesEnabled` 保持 `const false`，`GetStatus().RemoteWritesEnabled=false`；不开客机主动工程请求/贡献/经验/远端物理写入，不扩展 X01。
- **身份/归属/容器**：玩家操作者/金币/库存只取主机真实玩家；`HostEngineeringSlotRef` 只接受 `"player"`（当前主机玩家，或精确匹配当前玩家内部容器 ID，其他 `player:<id>` 拒绝）、`"gene-bank"`、当前玩家可合法访问（同地图邻近或打开对应箱子菜单）且为玩家普通箱（非冰箱/全局共享/特殊/迷你出货等）的规范箱子地址；拒绝第三方自动化/机器/商店/库存别名/跨玩家容器；不自动扫描全农场箱子；不信任请求声明所有者/结果/费用/数量。
- **持久幂等/并发**：请求 ID 与规范化载荷指纹绑定 Core 事务回执（随检查点保存）实现跨重载幂等重放/冲突拒绝；同存档串行事务门禁与修订 CAS 防止并发双扣/双产物；不依赖 UI 禁用或仅内存缓存；复用的 `HostJointRecoveryJournal` 在不确定/未收敛时冻结写入，加载核对工程资源证据与受管库存。
- **第三方/Base**：Core/Host 不依赖 Base/StardewUI/SpaceCore；第三方可在启动窗以自身命名空间注册承载物定义/物种能力/显式跨物种规则、工程费用基础规则/解锁规则/已有 GoldFee 等策略；Base 后续通过同一 Host 工程 API 提供 UI/解锁/职业策略；无 Base 的第三方不自动获得官方默认内容/工作台/职业。Base 本轮仅最小测试契约接入，不新增网络协议/客机写路径。
- **未验证**：真实双机/分屏/客机拒绝、重连、保存崩溃窗口与真实远端 NetFields 同步保持 B10/专项实机门禁；不以自动化替代。

### B6.3 工程解锁/职业/种质库载体与普通箱载体转移多人边界（2026-12-19，自动化验收候选；未实机验证）

- **权限**：工程解锁与基因工程师策略只按 Host 上下文中的真实玩家身份读取 Base 唯一 SpaceCore 适配边界；Base 职业回调仅在 `Context.IsWorldReady`、`Game1.player.UniqueMultiplayerID==context.PlayerId`、SpaceCore 已注册时生效，其他玩家/客机上下文返回未激活或未解锁。`IGeneticsHostGeneBank.QueryGeneBankCarriers` 与既有种质库读取相同：仅已安装所有者、Host/单机主玩家、初始化且存档可用时返回 `Available`；客机返回 `Unauthorized`（`host.main_player_required`），未初始化/无存档/未支持有明确状态；不提供客机/远端写入或私有载体查询旁路。
- **载体批次与容器**：载体整叠/拆分/合并仅由主机真实玩家在 `Context.IsMainPlayer`、`ReferenceEquals(player,Game1.player)`、存档可写事务门禁内执行；白名单仅当前主机玩家容器（数字槽/`cursor`）与合法普通箱（`playerChest`、非冰箱、非全局共享、`SpecialChestType` None/BigChest、对应菜单或相邻合法访问）；远程/其他玩家容器、冰箱、全局共享、主/迷你出货箱、商店/祝尼魔/机器/特殊容器与第三方自动化均拒绝或不在白名单；普通遗传材料既有路径/权限语义不变。未支持的原版/自动化路径继续明确拒绝，不宣称已覆盖第三方自动化。
- **网络/门禁**：不新增网络协议、跨端同步、远端写入授权或远端载体转移；`RealRemoteWritesEnabled=false`、`RealExperienceSettlementEnabled=false`、`DailyPracticeSummaryEnabled=false` 保持；公开查询只读且无副作用。自动化仅覆盖 StartupApi 授权/角色状态、纯规则与模拟持久恢复，真实双机/分屏/客机/普通箱菜单/重连/保存崩溃窗口未实机验证并保留 B10/专项门禁；详见 [TESTING.md](TESTING.md) B6.3。

### B6.5 工程只读投影与客机载体展示多人边界（2026-12-19，自动化验收候选；未实机验证）

- **Host 权限**：`QueryPlayerCarriers` 仅安装所有者+初始化+主机/单机主玩家+可用存档可读；客机 `Unauthorized`（`host.main_player_required`）、未安装所有者/未初始化/无存档/未支持安全拒绝；仅投影当前主机玩家自己的背包，不接受其他玩家/容器参数，不提供跨玩家旁路。`PreviewEngineering` 仍仅主机本地，`PredictedPhenotype` 遵循 `Visibility`（NoAlleleDetails/SpeciesOnly 返回 Restricted 且无 Effects）；不新增写入或远端执行授权。
- **Base 客机只读**：工程工作台客机保持只读空视图，不调用玩家载体投影/执行；Base 种质库界面客机仅接收主机过滤后的只读共享展示，`IsCarrier`/`CarrierSummary` 为可选增量字段（Base 私有同步协议版本仍 1，旧消息缺省 false/空），不授予写入/合并/取出权限；客机本地仍不能读取 Host 绑定或权威载体载荷。公共 Host 网络协议/`RealRemoteWritesEnabled=false` 不变。
- **未验证**：真实双机/分屏/客机投影权限/载体共享展示/重连/保存崩溃窗口未实机验证，保留 B10/专项门禁；自动化边界见 [TESTING.md](TESTING.md) B6.5。

### B7.0 多用途评价、品鉴与加工表型多人边界（2026-12-19，仅设计归档；未实现；候选建议已被 B7-T01–B7-T10 与 B7.1 覆盖，保留追溯）

- **原则与现状**：沿用 D02/D06 单人/主机先行与农场共享/个人独立边界；B7.0 未改 Host/Base 网络协议、权限、事务或存档格式，未开放远端写入，`RealRemoteWritesEnabled=false`、`RealExperienceSettlementEnabled=false`、`DailyPracticeSummaryEnabled=false` 保持。客机仍不能调用 Host `InspectEntity` 读取主玩家材料/权威表型（返回 `Unauthorized`），不能提交原版机器受管输入/加工事务；现有 Base 客机只读同步（`codex.sync`/`bank.sync`/`breeding.sync`）仅用于共享只读展示。B7 不新增通用同步框架或远端写授权。
- **用途评价与配置**：推荐 Base 评价/加工/经济规则为官方内容资产（`EvaluationContent`，主机/客户端加载同一最终内容包与官方规则；不写入共享存档状态）。单人/主机本地可完整计算；客机若后续获得经批准的评价展示，只能基于已同步的只读共享知识/可见表型/只读展示快照计算，遵守四档可见性与知识过滤，不得读取 Host 私有材料或本地覆盖影响 NPC/B9 共享评价；客机本地“玩家显式配置”不得覆盖主机权威共享/NPC/商业规则（语义待 29.6 批准）。评价缓存不跨玩家/存档共享，难度/知识/配置/存档切换失效。B7 不开放客户端自主声明评价结果/贡献/交易价格。
- **自主品鉴**：推荐 B7.2 仅单人/主机本地玩家主动品鉴原材料；客机可只读查看主机同步的共享品鉴归档摘要（若确定为农场共享），不本地写共享记录、不能绕过 Host 消耗/权限；客机主动品鉴、个人品鉴归属/同步与远端写入留在后续独立专项/批准范围，不默认开放。品鉴不触发 SpaceCore 经验/贡献结算，客机不接收或写入贡献/XP；普通非遗传物品维持原版本地行为。品鉴记录独立 Base 存档键（建议 `genetics-tasting-v1`）由主机权威保存，客机不读写；如实现只读同步，沿用主机来源、版本、会话、递增修订、当前难度/CodexRevision 匹配与载荷/条数上限校验，失败忽略/等待，不伪造成功。
- **加工品与自动化**：加工产品不是遗传材料，不进 Host 材料身份/事务/客机授权库存视图；推荐方案 A 的载荷随物品 `modData` 由原版 Item 同步/保存（客机收到物品时只携带其自包含载荷，不获得 Core 材料身份/表型查询权限），主机权威的加工输入/输出事务仍仅限主机本地玩家；客机操作机器处理已标记物品、Automate/原版 AutoLoader/第三方自动化/远端输入输出不得绕过 Host 边界，未安全适配路径保持普通物品原版/已标记物品 fail-closed。客机不能自行生成/修改加工载荷或价格收益，不开放远端加工生产写入或交易定价权；B9 商店/采购/出货的远端权威仍按 B9 与现有门禁另行设计，`RealRemoteWritesEnabled=false` 不在 B7 解除。
- **安全/验收**：B7.0 无新增网络/权限实现或测试；B7.1–B7.5 的客机写路径、只读同步、重连/分屏/双机、保存读回与自动化路径需逐阶段批准并在 B10/专项实机验证，不以自动化/纯逻辑测试宣称联机验收通过；真实双机、客机权限拒绝、未知归属/伪造载荷、X03 原版任务/特别订单消耗缺陷（本轮不动）与 X02 仍按原排期/门禁保留（[BASE_DESIGN.md](BASE_DESIGN.md) 29、[REQUIREMENTS.md](REQUIREMENTS.md) B47–B53）。

### B7 最终多人决策与 B7.1 评价只读边界（2026-12-19，B7-T01–B7-T10 覆盖 B7.0 候选；B7.1 无新协议/权限改动）

- **B7-T07 权威与个人偏好**：涉及游戏结果的规则由 **Host 权威决定**；UI 展示与品鉴反馈开关属于玩家个人偏好。规则优先级玩家显式配置 > 特定物种/机器 > 物品/加工类别 > Base 默认；同层冲突确定性处理并诊断；规则变更重算当前用途评价并使缓存失效；已完成加工产品保留历史加工表型，已有品鉴记录不因单纯评价规则变化清空。**本轮不新增完整多人配置同步协议**；无法确认权威规则时，不得将客机本地评价作为权威结果。B7.1 的 Base `EvaluationService` 以 `EvaluationAuthority` 区分 `LocalAuthoritative`/`HostAuthoritative` 与 `GuestUnverified`：客机未确认权威（`GuestUnverified`）或权威输入不可用时一律返回 `MissingTrustedInput`，不生成虚假/本地权威评分；`AllowPlayerExplicitRules=false` 时可抑制本地显式规则层，避免客机本地覆盖影响共享/NPC/商业规则；评价缓存包含权威/存档范围并在存档切换时清空，不跨玩家/存档共享。B7.1 全部评价入口为 Base internal 只读逻辑，不开放客机写入、不新增网络消息/协议/权限/能力位，`RealRemoteWritesEnabled=false` 保持。
- **B7-T02/T03 原版食用品鉴与个人记录**：取消独立品鉴快捷键/动作，改为正常食用遗传食物成功后记录；个人品鉴记录与农场共享科研知识分离，由 **Host 权威管理持久化并按玩家身份区分**，独立 `genetics-tasting-v1` 契约（默认每位玩家最多 16384 条、支持配置并设安全硬上限；仅保存必要堆叠等价指纹、首次品鉴日期及感官知识）。**B7 仅实现单人及主机本地玩家记录写入，远端客机写入留待多人专项**；客机不读写主机个人记录/不进入共享科研知识，若后续提供只读展示须沿用现有来源/版本/会话/修订/难度校验与可见性过滤。容量不足不阻止正常食用、不删旧记录、不反复弹无法持久化新记录；拆分/重收/转移/出售回购/读档不重置等价类别首次品鉴；不发放额外科研 XP/不写贡献/SpaceCore，普通非遗传物品维持原版行为；B7.1 仅同步契约，未实现食用钩子/记录/同步。
- **B7-T04/T08 加工品与自动化**：加工产品采用物品自携带版本化 `modData` + Base 规则 + Host 最小通用受保护物品事务协作（Host 不解释感官性状、不建独立加工 DB、不将加工品注册为遗传材料/不进入客机授权材料视图）；Host 协作与加工品流转仅在 B7.3-B 按批准范围实现。第三方机器规则配置不代表自动获得安全加工事务能力；Automate 仅要求非冲突兼容：不开发专用适配器、不调用 Automate API、不新增依赖、不主动接入遗传材料自动化加工或加工品自动化提取，普通物品自动化保持正常，不丢遗传数据/不错堆/不复制/不破坏数量守恒，必要仅最小安全防护、不设 Automate 集成专项；其他未验证自动化/第三方机器/客机路径继续 fail-closed，`RealRemoteWritesEnabled=false` 不解除。
- **B7-T09/T10 阶段与验证**：B7.2 原版食用品鉴/个人记录/堆叠等价去重；B7.3-A 加工表型转换/数据模型/序列化；B7.3-B Host 保护机制/加工事务/产品流转；B7.3-C 实际经济效果/加工品品鉴；B7.4 UI；B7.5 集成回归收敛。B7.1 已完成评价引擎与 `EvaluationContent` 自动化验收候选（Production 1082/1082、Base 239/239、构建与 `git diff --check` 通过）；B7.2 与 B7.2-R1 后续已完成自动化验收候选（Production 1085/1085、Base 284/284），见下节，B7.3-A 纯逻辑后续完成并保留，B7.3-B/C 按 B7.3-S 暂缓且未实现，B7.4 继续开发（排除加工产品专属界面及交互），B7.5 按缩减范围验收；真实客机权限拒绝/双机/分屏/重连/保存读回仍为**未验证**，不将自动化通过表述为联机验收通过；X02/X03 仍在 B7 后 B8 前，三项门禁保持 false。

### B7.2 原版食用品鉴与个人记录多人边界（2026-12-19，B7.2-R1 后自动化验收候选；B7.3-A/B/C 未实现）

- **写入权威**：Base `TastingRuntime` 仅在 `Context.IsMainPlayer && Context.ScreenId==0 && player.IsLocalPlayer && ReferenceEquals(player,Game1.player)` 且 Host 状态 `IsInitialized && IsSaveSessionAvailable`、角色为 `SinglePlayer`/`Host` 时观测并写入 `genetics-tasting-v1`；`TastingAuthority.CanWriteHostRecord` 纯逻辑拒绝客机、非主玩家、非本地玩家与未确认角色。拆分屏非主机屏不创建食用快照。主机存档由游戏主机权威管理（农场共享感官知识与按稳定玩家 ID 隔离的个人记录），不向客机复制个人数据。**R1 事件关联**：`OnEatingCompleted` 经 `TastingEatingAuthority.IsObservedFarmer` 仅接受当前世界就绪的主机本地 `Game1.player` 的 `doneEating`，其他本地/远端 Farmer 的完成事件直接忽略、不取消主机玩家待完成快照；`ConfirmConsumption` 绑定当前尝试快照引用与载荷稳定指纹，防旧调用/旧快照错配；`OnEatingCallReturned` 对非观测目标清理自身调用状态并标记完成。上述为单进程事件隔离与纯逻辑测试，不新增多人同步消息/协议。
- **客机路径**：客机在 `SaveLoaded` 只加载只读 `Guest` 会话（不读取/写入 `genetics-tasting-v1`），`SmapiTastingHook` 前缀因 `CanObserveEating=false` 不建立快照、不显示品鉴反馈、不修改任何状态；Base 不改变现有 Host 对客机受管遗传材料的消耗/库存安全策略（本阶段未开放客机考核消耗权限），普通原版食物保持原版。**不新增任何多人同步消息/协议**，客机不写入新权威记录、不能伪造品鉴/共享知识；后续只读展示与客机写入留待多人专项/B10。
- **安全与未验证**：自动化覆盖客机只读拒绝、未确认权威/角色矩阵、跨存档隔离、共享知识去重与容量/损坏不覆盖、R1 非目标 `doneEating` 忽略与快照引用/载荷绑定、4096/16384/32768 压力与多玩家共享知识（Base Tests 284/284、Production 1085/1085，详见 [TESTING.md](TESTING.md) B7.2/B7.2-R1）；真实双机、分屏玩家身份/SMAPI 事件时序、运行期 `Harmony.GetPatchInfo`/克隆探针、客机实际食用体验、重连与存档读回未实机验证，不将自动化/纯逻辑测试表述为联机验收通过；`RealRemoteWritesEnabled=false`、`RealExperienceSettlementEnabled=false`、`DailyPracticeSummaryEnabled=false` 保持。


### B7.3-A 加工数据契约/转换/规则引擎多人边界（2026-12-19，纯逻辑自动化验收候选；B7.3-B/C 未实现）

- **无新增同步协议/写入权限**：B7.3-A 全部为 Base internal 纯逻辑（数据契约、规则校验/解析、转换、双指纹、堆叠等价纯判定、评价适配），不新增网络消息、客机写入、权限/能力位、存档键或同步协议；`RealRemoteWritesEnabled=false` 保持。
- **权威规则边界**：T05/T07 要求主机权威规则决定真实加工结果，客机不能自行决定加工加成；本阶段加工规则集来自 Base 最终内容资产并按存档/规则集指纹管理，加工产品 `SaveId` 必须与当前存档匹配且完整性校验通过才可评价/加成/堆叠（`ProcessingStackPolicy.CanUseGeneticBonus` 要求明确当前存档上下文）；`ProcessingEvaluationAdapter` 对客机未确认权威（`GuestUnverified`）、跨存档或隔离产品返回 `MissingTrustedInput`，Hardcore 投影不泄露分值/等级/诊断/来源；`BuildSubject` 不携带来源摘要，避免堆叠等价产品因来源不同评价不同。
- **后续阶段**：真实机器输入输出/库存堆叠/收取/商店/销毁的 Host 受保护事务协作、客机权限与跨端一致性须在 B7.3-B 单独评估并获批（不新增完整多人配置同步协议；未知权威规则不得产生客机权威评价或加工加成）；加工产品品鉴多人/客机路径留 B7.3-C；真实双机/分屏/存档读回/B10 平衡未实机验证。B5.4 保持未完成，X02/X03 仍在 B7 后 B8 前。**B7.3-S 已暂缓上述 B7.3-B/C 运行时与权限扩展，B7.4 不新增加工品多人路径，见文末 B7.3-S。**

### B7.3-S 加工系统暂缓后的多人边界（2026-12-19，仅文档；无协议/权限/同步变更）

- **无多人/权限/协议变更**：本轮仅文档修改；未新增网络消息、同步协议、客机写入权限、物品授权视图、能力位或存档键。B7.1 评价只读边界、B7.2 `genetics-tasting-v1` 主机权威/单人及主机本地写入/客机只读降级与现有 Host 远端写入门禁全部保持原状，既有双机/分屏/重连/存档读回未实机验证边界不因本轮变化。
- **暂缓的多人加工路径**：加工产品真实 modData 同步、Host 通用受保护物品机制、受保护物品提供者注册接口、加工品真实堆叠/拆分/流通保护、联合加工事务扩展、加工品实际经济效果/时间/额外产量、加工品食用品鉴与加工产品专属 UI 按 B7.3-S 暂缓且未实现；B7.3-B/C 不得标记完成，不新增客机加工权限或跨端加工一致性承诺。B7.3-A 纯逻辑保留为 Base internal 本地契约/规则/转换/堆叠判定与评价适配，不新增网络同步/客机写入；`EvaluationContent.ProcessingMappings` 仍为 Base 最终内容配置，不建立新同步协议。
- **B7.4/B7.5 边界**：B7.4 继续开发但排除加工产品专属界面及交互，不依赖 B7.3-B/C 运行时，不新增加工品多人路径或远端写入；既有原材料评价/品鉴只读展示继续遵守可见性与客机只读边界。B7.5 随后已按缩减后的实际开发范围完成开发收敛与自动化验收封板（见 B7.5 节），不将真实加工产品机制/加工品多人路径作为完成前置。
- **授权与恢复**：B7.3-B-T01–T03 已批准架构方案仅作历史设计记录保留并冻结实施授权；T04 尚未确认、不得记为已批准；未来恢复 B7.3-B 须重新核查设计/代码基线并重新进行权限/同步/恢复等审批；X02/X03 仍在 B7 后 B8 前，B5.4 仍未完成，Automate 仅非冲突兼容。
- **验证与门禁**：Production Tests 1085/1085、Base Tests 340/340 为沿用 `eb97d64` 的上一轮验证基线（本轮仅文档，未重新运行测试/构建）；实际执行只读边界扫描、`git diff --check` 与 diff 范围核查。`RealRemoteWritesEnabled=false`、`RealExperienceSettlementEnabled=false`、`DailyPracticeSummaryEnabled=false` 与版本 `0.3.0-alpha` 保持；未修改 master、未查询 GitHub Actions、未发布、未进入 B7.4 实现。权威状态见 [REQUIREMENTS.md](REQUIREMENTS.md) B7.3-S、[ROADMAP.md](ROADMAP.md) B7 最终决策与阶段计划与 [BASE_DESIGN.md](BASE_DESIGN.md) 32.9。

### B7.4 多人/权限边界（2026-12-19，自动化验收候选；无同步协议/权限/写入变更）

- **无协议/权限变更**：未修改 `CodexSyncMessage`、`GeneBankGuestSyncMessage`、`BreedingGuestSyncMessage`、同步版本/容量/字段或任何客机写入/远端写入门禁；`RealRemoteWritesEnabled=false`、`RealExperienceSettlementEnabled=false`、`DailyPracticeSummaryEnabled=false` 与版本 `0.3.0-alpha` 保持。客机只读 Codex/GeneBank 共享快照内容与协议不变。
- **客机与主持人评价行为**：客机评价权威未确认（`GuestUnverified`）时按 B7.1 返回 `MissingTrustedInput`，不生成本地权威等级/分值；客机 GeneBank 共享记录不含新增结构化评价摘要，因此 Guest 视图禁用用途筛选/排序但保留只读浏览、比较与收藏；宿主/单人局按当前难度投影展示。品鉴知识查询仅使用本地主机权威品鉴状态（客机味鉴会话只读无权威记录），不新增跨端同步；育种预测在客机沿用既有受限/只读策略，受限难度不返回候选/用途分布；工程预览仅本地主机可请求，原 Host 权限/费用/确认规则不变。
- **隔离与失效**：评价缓存按存档范围/规则指纹隔离并在存档切换/返回标题清理；主持人难度切换后投影重建，不跨难度复用隐藏字段；历史合法品鉴知识保留且不会因低难度查看转化；合法多人/分屏真实行为仍待 B10/专项实机验证（自动化仅覆盖纯逻辑/ViewModel 权限降级与泄露防护）。详见 [REQUIREMENTS.md](REQUIREMENTS.md) B7.4、[PERSISTENCE.md](PERSISTENCE.md) 与 [TESTING.md](TESTING.md) B7.4。

### B7.5 集成封板多人/权限边界（2026-12-19；无同步协议/权限/写入变更）

- **无协议/权限/远端写入变更**：B7.5 未修改 `CodexSyncMessage`/`GeneBankGuestSyncMessage`/`BreedingGuestSyncMessage`、同步版本/字段/容量、共享快照或任何客机/远端写入门禁；`RealRemoteWritesEnabled=false` 保持，未新增多人同步字段或共享快照扩展，未开放真实远端品鉴写入。核心玩家/客机权威边界未改：未确认权威的客机评价输入不可用（`MissingTrustedInput`），客机 `GeneBank` 不提供用途筛选/排序但保留只读浏览/比较/收藏；主机/单人局按当前难度投影展示；客机品鉴会话只读不写权威记录；工程预览/编辑仍仅本地主机经 Host 权限与事务执行。
- **缓存与隔离复核**：评价缓存键含权威与存档范围并在存档切换/返回标题清空，难度切换重新投影且不跨权限复用隐藏字段；规则指纹变化/不可用恢复可信均正确清空预测缓存（本轮 P1 修复）；Codex/GeneBank/Engineering 懒缓存按存档/难度/规则/刷新失效；合法历史品鉴知识保留且不因低难度查看转化。唯一多人风险仍为未实机验证项（真实双机/分屏/客机同步/保存读回/远端门禁），见 [TESTING.md](TESTING.md) B7.5 清单；状态与限制见 [REQUIREMENTS.md](REQUIREMENTS.md) B7.5。

### X02 多命名始祖群多人边界（2026-12-19；无权限/协议/写入变更）

- **无同步协议与权限变更**：未修改 `HostRemoteFieldProtocol`/`RemoteFieldRequest`、`field.founder.register` 请求结构/摘要/授权、其他远端字段/存储/拆分/消耗协议、Host 网络会话握手、能力位或 `RealRemoteWritesEnabled=false`。客机始祖登记仍只触发既有默认群体行为，不新增客机选择群体字段，不扩大任何远端或客机写入权限；真实双机/分屏未实机验证。
- **本地主机权威路径**：仅本地主机主玩家经既有 `IGeneticsHostApi.SubmitOperation(HostOperationRequest)` 的 `RegisterInventoryFounder` 可携带可选 `FounderPopulation`（非新增操作/接口签名）；`StartupApi` 校验角色/存档/写入能力并拒绝空白或非始祖操作的群体字段，请求幂等键包含群体名；`ModEntry`/`SmapiFounderBootstrap` 在写入前验证该物种命名群体存在，未知返回 `Rejected`/`founder-population-unknown`，合法选择经既有 `CoreTransactions`/联合事务提交并沿用恢复/保存门禁。请求/群体名不写入存档或材料身份，不构成永久标签。
- **边界与后续**：仅具备命名群体选择基础设施；商店/NPC/科研奖励/任务/节日/渠道映射、客机主动选择与真实联机验收未实现，留待 B8 及专项审批；X03 声明式来源映射层未改协议/权限/远端写入（见文末 X03 节），`RealRemoteWritesEnabled=false` 保持。验证记录见 [TESTING.md](TESTING.md) X02 与 X03。

### X03 来源上下文与声明式映射多人边界（2026-12-19；无权限/协议/写入变更）

- **无同步协议、能力权限或远端写入变更**：未修改 `HostRemoteFieldProtocol`/`RemoteFieldRequest`、`field.founder.register` 请求结构/摘要/授权、远端字段/存储/拆分/消耗协议、Host 网络会话握手、客机只读快照或 `RealRemoteWritesEnabled=false`；未新增客机来源上下文字段或远端映射解析。来源上下文 `FounderSourceType`/`FounderSourceId` 仅为本地主机经 `IGeneticsHostApi.SubmitOperation(HostOperationRequest)` 的 `RegisterInventoryFounder` 可选输入，`StartupApi` 仍要求主机/单人、存档可用与写入能力；客机/未授权调用继续按既有 `Unauthorized`/`Unavailable` 拒绝。自动库存初始化与远端始祖登记继续使用无来源默认路径，不猜测/注入来源。
- **主机本地权威与配置边界**：Host 注册的 `IGeneticsHostFounderSources` 解析器（Base 默认实现）只在本地主机首次初始化时调用，来源解析结果仅临时传入既有 `FounderPopulation`/`CoreTransactions`/联合事务路径，不写材料标签/存档/客机快照；映射资产由 Base 最终资产持有并支持第三方内容包，配置校验/失效日志仅本地记录。跨存档切换会清 Host 内存请求幂等结果但保留解析器注册；映射配置变化不改变既有已提交回执/冻结候选恢复结果，也不会把配置变化误判为调用方请求语义变化。
- **边界与后续**：仅交付来源上下文/映射解析层；实际商店/野外/赠礼/科研奖励/任务/节日渠道识别、客机主动来源指定、真实双机/分屏与远端写入验收均未实现/未实机，留待 B8 与专项审批；`RealRemoteWritesEnabled=false` 保持。验证记录见 [TESTING.md](TESTING.md) X03。

### B8.2 野生自然采集多人边界（2026-12-19；无权限/协议/远端写入变更）

- **主机本地权威与边界**：`SmapiWildForagePickupHook` 单一 `GameLocation.checkAction` 前缀仅对主机主玩家（`Context.IsMainPlayer` 且 `who==Game1.player`、本地当前永久世界地点、无活动菜单/事件/其他同格交互）接管符合条件自然采集物；未映射/非自然/玩家种植采集类作物保持原版；非主玩家/远端不接管并保留原版路径，不实现远端真实写入，不新增网络协议/同步字段/客机请求或权限，`RealRemoteWritesEnabled=false` 保持。R1-B 进一步收紧同格玩家/后置地图 Action/家具/座位/树/带作物耕地/灌木帐篷及特殊领取行为物品，均保留原版；R1-A 实体状态证明仅使用主机本地加载世界观察，不新增跨端实体标识或网络字段；R1-C 批次抽样域变化不影响同步协议。物理事务仍走 `HostSaveSession`/`HostJointTransactionExecutor`/`HostJointRecoveryJournal` 主机本地主线程串行门禁；失败阻断会话直至重载证明。真实双机/分屏/客机与多端存档未实机验证。验证记录见 [TESTING.md](TESTING.md) B8.2（Production 1169/1169）。

### B8.3 特殊订单奖励与邮件附件多人边界（2026-12-19；无权限/协议/远端写入变更）

- **主机本地权威与边界**：`SmapiSpecialOrderRewardHook` 的 `SpecialOrder.Update` 前缀仅在 `Context.IsWorldReady`、`Context.IsMainPlayer`、`Game1.player` 且订单 `Complete`/领取表含主机主玩家时接管单一映射种子 `ObjectReward`；`SmapiMailAttachmentHook` 的 `GameLocation.mailbox` 前缀仅在主机主玩家、无活动菜单、本地当前地点一致且邮箱首条为符合条件的单指令种子邮件时接管。非主玩家/客机/远端不接管，保留原版路径；不实现远端真实写入，不新增网络协议、同步消息、字段、客机请求或权限，`RealRemoteWritesEnabled=false` 保持。读取与修改的 `SpecialOrder.unclaimedRewards`、`Game1.player.mailbox`、`Game1.player.mailReceived` 均为主机主玩家通过既有 NetFields/原版 API 操作，与单人/主机原版行为一致（未新增同步字段或跨端标识）；通信/客机可见结果沿用原版 NetField 同步，客机不触发 Host 本地遗传事务。
- **事务/恢复与状态归属**：物理事务继续走 `HostSaveSession`/`HostJointTransactionExecutor`/`SmapiJointPlayerInventory`/`HostJointRecoveryJournal` 主机本地主线程串行门禁；领取状态修改作为 `HostSlotMutation` 与库存写入同事务、失败逆序补偿，补偿失败/不可证明/Core 提交故障阻断会话直至重载证明。最终确认与回滚证明只读取主机本地 Team 特殊订单/玩家邮件状态并用材料创建时间推导邮件事务日（允许未来重新投递，不将历史领取状态永久约束未来）；R1-A 收紧未持久化/回滚前态必须证明原订单实例存在+完成+仍待领取、原邮件为唯一未读首条，缺失回调/无效载荷/资格缺失/客机上下文 fail-closed；R1-B 中 `SpecialOrder.Update` 前缀仅在主机本地针对当前映射种子订单实例返回 `false`（含 30 ticks 节流与 `donateMutex` 更新/释放），不阻断其他订单，不修改其他玩家 `unclaimedRewards` 键，远端玩家仍由各自客户端原版 Update 处理本地奖励；无远端真实写入。无新增持久化/恢复日志 Entry 字段或多人同步字段。
- **验证与未实机**：Production Tests **1185/1185**、Base Tests **396/396**、Core/Host Release Rebuild 0 警告/0 错误、Base/Solution 0 错误并保留既有 2 个 SpaceCore MSB3277 警告、隔离打包与 `git diff --check` 通过。真实双机/分屏、客机同步/UI、多人团队订单领取并行、真实保存读回与崩溃窗口均未实机验证；不将自动化模拟结果表述为多人实机验收。验证记录见 [TESTING.md](TESTING.md) B8.3。

## Alpha R05 单人运行收敛与多人暂缓边界（续）（2026-12-20，自动化验收候选；待实机复验；未提交）

- **当前运行模式**：Alpha R05 当前仅支持单人游戏。单人模式只使用当前本地玩家与当前存档上下文（Host `HostAlphaRuntime.IsSinglePlayerContext` 校验世界就绪/主屏/主玩家/本地玩家/非多人/玩家引用/玩家 ID/存档 ID；Base `AlphaRuntimePolicy` 校验本地上下文与单人 Host 状态），不依赖多人网络握手、远端事务协调器、客机同步或远端授权；单人存档加载关闭/不打开多人网络会话，保留既有 `HostSaveSession` 事务/恢复/保存门禁。
- **多人只读与同步暂停**：多人角色（Host/Guest）、本地多人或分屏下，Host `GetStatus().CanWrite=false` 且 `HostAlphaRuntime` 返回 `host.alpha.single_player_only`/对应原因；Base 各运行时界面显示 `runtime.alpha.single-player-only` 或 `workbench/bank/engineering/variety.readonly.multiplayer`，拒绝 `BreedingRuntime.Submit`/`TryHandleUproot`、`GeneBankRuntime.Submit`、`EngineeringRuntime.Preview/Execute`、`VarietyRuntime` 登记/改名/注销/候选资格、`TastingRuntime` 记录与 `CodexRuntime` 难度/知识写入；同步发送/请求/消息接收与客机快照应用暂停（`CodexSession.RuntimeWriteSuspended`/运行时早退）。多人加载仍可保留只读安全适配与既有公共只读查询，不破坏既有存档读取；单转多运行切换通知 `Frozen` 并立即进入只读，单人保存/冻结/恢复门禁不被绕过。
- **暂缓非永久取消**：保留既有 A3/A4/A6 多人基础设施、协议/会话/协调器/远端执行适配/只读同步/恢复与保存冻结实现及全部安全回归测试，不删除、不破坏性重构、不改变默认关闭门禁；本轮不宣称多人玩法完成或实机验收。`RealRemoteWritesEnabled=false` 保持。
- **恢复多人前置条件**：① 完成代码与资源审查/用户明确授权独立多人专项；② 具备稳定真实双机/分屏环境并执行完整实机验收（Host/Guest 身份与会话、握手/租期/限速/去重、库存/田间/容器/商店事务、失败回滚与恢复、保存/重载持久化、迟到与断线证据）；③ 逐项复核并仅在明确配置下开启 `RealRemoteWritesEnabled` 及对应写入门禁，保持 fail-closed 默认值；④ 验证单人上下文门禁不误伤或绕过多人授权、多人暂停状态下所有写入/同步/恢复/保存路径均已覆盖；⑤ 保持既有测试不弱化并补齐真实场景回归；未满足前继续保持 Alpha 单人唯一支持与多人只读暂停。
- **验证与未验证**：Production `AlphaR05SinglePlayerRuntimeTests`/Base `AlphaR05SinglePlayerBaseTests` 覆盖单人上下文、多人只读/暂停、运行时接线与既有门禁保持；Production **1242/1242**、Base **485/485**、构建与开发包校验通过（详见 [TESTING.md](TESTING.md) Alpha R05 续）。真实多人主机/客机加载、运行中单人切多人、只读提示与恢复流程**未实机验证**。

## Alpha R05-R1 多人边界补充（2026-12-20，自动化验收候选；未实机）

- **单人路径与有符号玩家 ID**：本轮修复 `HostAlphaRuntime`/`HostBreedingService`/`HostBreedingPlanner`/`HostGameplayPolicies`/`HostEngineeringPlanner`/`HostEngineeringService`/`HostEngineeringIntentValidation` 与 Base `GameplayProfessionPolicies` 对负 `UniqueMultiplayerID` 的拒绝；`Farmer.UniqueMultiplayerID` 为有符号随机 `long`，负值必须是合法本地身份。单人 `ModEntry.OnSaveLoaded` 仍关闭网络、不创建远端协调器/客机同步，仅注册本地 `SinglePlayerContextActive()` external gate；`HostBreedingService` 及联合库存/日志路径不引用网络或远端授权组件，育种/自交/杂交/领取只依赖本地玩家、存档会话与 Host 事务/恢复门禁。
- **多人限制不变**：支持有符号 ID 不等于开放多人写入；多人主机/客机/本地分屏仍由 Host `host.alpha.single_player_only` 与 Base `runtime.alpha.single-player-only`/各界只读状态明确拒绝写入与同步，`RealRemoteWritesEnabled=false`、`RealExperienceSettlementEnabled=false`、`DailyPracticeSummaryEnabled=false` 保持；既有 A3/A4/A6 多人基础设施、只读客机快照协议与安全回归保留，不新增协议字段/客机入口/远端写权限；真实双机/分屏/重连/保存窗口未实机验证，不宣称联机安全验收通过。
