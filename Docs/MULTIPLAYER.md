# 多人联机与同步契约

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
- `Observed` 仅表示一次只读主机观察，不是成功写入/远端实体已同步。与 probe 共用连接内请求 ID 和队列：重复待处理观察不重复入队，完成后的重复只读请求返回 Unavailable（不把旧视图作为新观察），异操作冲突。观察失败/超限返回 Unavailable。客机只接受对应连接及请求，复用 GeneticClientCache 全量替换；新握手、断开失效。暂无主动业务差量、真实 UI 或业务级幂等，不得把观察修订当作事务回执，不修改游戏物品。
- 源码核查（公开 1.6 反编译仓库固定提交 `5225ef409e42a6159a82cf81200bf6eb315c9961`，非本机游戏 DLL）：[Game1.getOnlineFarmers](https://github.com/Dannode36/StardewValleyDecompiled/blob/5225ef409e42a6159a82cf81200bf6eb315c9961/Stardew%20Valley/StardewValley/Game1.cs#L10499-L10503) 包含主机；[Farmer.Items / netItems](https://github.com/Dannode36/StardewValleyDecompiled/blob/5225ef409e42a6159a82cf81200bf6eb315c9961/Stardew%20Valley/StardewValley/Farmer.cs#L1634-L1635) 为实际 Inventory，[Inventory](https://github.com/Dannode36/StardewValleyDecompiled/blob/5225ef409e42a6159a82cf81200bf6eb315c9961/Stardew%20Valley/StardewValley.Inventories/Inventory.cs#L13-L60) 基于包含空槽的 NetObjectList，支持索引读写。但 [broadcastFarmerDeltas](https://github.com/Dannode36/StardewValleyDecompiled/blob/5225ef409e42a6159a82cf81200bf6eb315c9961/Stardew%20Valley/StardewValley/Multiplayer.cs#L272-L285) 的常规广播限定本地玩家 root，[GameServer](https://github.com/Dannode36/StardewValleyDecompiled/blob/5225ef409e42a6159a82cf81200bf6eb315c9961/Stardew%20Valley/StardewValley.Network/GameServer.cs#L679-L727) 处理并转发客机 delta；不能据此保证主机远端修改会回传、后达的旧状态不覆盖或持久化正确。与 SMAPI 公共连接 API 契约一致：连接身份不等于物理写权限。
- 所有远端事务写入口（拆分、合并、整批/部分转移及后续业务）仍拒绝；不放宽 Game1.player / ReferenceEquals、本地事务与保存恢复门禁，不构造虚假 Core 事务。未来须证明可靠远端写入、冲突控制及保存/恢复，再复用 A2 真实执行链和实际回执；内存替身不足以通过此门禁。需求与验证状态见 REQUIREMENTS.md / TESTING.md。

## A3.3 协同事务最小闭环（Host 授权、所属客机受控执行、Host 独立验证）

- 采用 Host 权威协调、所属客机受控执行、Host 独立验证。Host 签发受控授权 `HostInventoryAuthorization`（事务标识、目标玩家、涉及槽位、操作前预期状态、允许操作、操作后预期状态），事务标识复用 `GeneticHostProtocol` 的 `peer:…:requestId` 方案并直接作为 Core 回执键，不新建平行身份系统。A3.3 当前白名单仅 `inventory.split`（A3.4 普通田间操作白名单见下节），且签发时强制 `BatchInventoryPlan.FindSplitSource` 规范拆分，复用 `InventoryScan`、`PhysicalInventoryGuard`、`InventoryTransactionValidation` 核验材料身份、数量与槽位前态；原位减量槽位的后态期望继承前态物理指纹与稳定属性指纹，新拆分材料物理指纹留待执行产生，但 Host 必须根据真实来源物品生成不含遗传身份绑定的稳定属性指纹约束（原版类型、品质、花色及允许继承的非遗传 ModData），遗传规则、材料身份、数量及最终裁决权保留在 Host。
- 传输：封包 Kind `authorization`（Host→客机，Status Authorized）、`execution`（客机→Host，Status Executed/NotExecuted/Indeterminate）、拆分意图 `request`（客机→Host，Operation `inventory.split`，严格 `RemoteSplitRequest` 载荷）及历史结果查询 `query`（客机→Host，Status 空，Operation `inventory.split`，同一规范化 `RemoteSplitRequest` 载荷）；`query` 在封包解码、会话队列与 Host 业务入口均保持独立查询语义，不是新事务申请，不触发候选准备或授权签发。载荷经严格规范化编解码（排序、字段、指纹、绑定、容量上限、行动者/请求/事务标识一致性），沿用 A3.1 会话/连接/租期/保存门禁。`RemoteSplitRequest` 的规范化内容计算 SHA-256 并在 Host 首次授权时与 Actor、RequestId、TransactionId 共同绑定；同一 RequestId 仅当行动者、请求、事务标识与内容摘要全部一致时才复用既有授权/裁决，不同来源槽、目标槽、数量、绑定或指纹一律拒绝，连接级去重缓存因断线重连清空不能绕过 Host 事务层去重。会话对拆分申请按请求标识及载荷哈希去重并缓存回执，但已完成申请的重复发送按查询语义重新交由协调器裁决，不得让缓存授权覆盖最新 Pending/Rejected/Committed/Quarantined 状态；`query` 封包不进入新申请授权校验，查询未命中仅返回拒绝且不进入观察/Core 候选/材料派生/授权签发，命中时只返回当前可安全关联裁决（Active/Executed/Pending 归一为 Pending，不返回授权载荷），且仍校验行动者、RequestId、规范化摘要、墓碑与非所属玩家；执行报告不再按载荷冲突丢弃：相同证据保持幂等，经真实发送者/行动者/操作/事务身份核验的不同证据全部进入协调器安全裁决流程，由协调器隔离或保持终态并复用回执。主机侧裁决回执新增 Committed/Pending/Quarantined/Indeterminate 对应信号。
- 客机 `HostNetworkClient` 仅接受本玩家、与包内请求标识/操作/事务标识一致且为唯一规范拆分形态的授权；执行前经注入的只读槽位观察核对实际前态，过期、重复、非法或状态不匹配的授权拒绝执行并如实报告。相同事务内容只执行一次并在同一 Host 存档会话内跨连接重连保留有界报告；冲突内容不执行。`HostNetworkClient.QuerySplit` 构造独立 `Kind="query"` 封包，重连清空连接级请求缓存不会改变其历史查询语义；申请（`RequestSplit`）与查询（`QuerySplit`）在解码与业务入口明确区分。同一 Host 会话重新认证后，客机按当前连接代际重传既有未确认执行证据（固定绑定在既有有界去重记录中），不重新执行、不重新生成候选、不重新签发失效授权；Host 会话令牌变化时清除旧缓存，旧连接或旧 Host 会话授权不得重新执行。客机本地单调时钟从挑战接收起维护安全有效窗口，不比较 Host 绝对单调时钟值；Host 仍以自身时钟权威判定挑战与事务租期，因此时钟偏移或重连不扩大 Host 授予的业务权限。执行器输出 Applied、明确 NotExecuted 或 Uncertain；补偿结果无法证明时必须报告不确定，不得虚报未执行。A3.3-B 已提供真实客机适配 `SmapiRemoteSplitExecutor`，但生产写入门禁 `RealRemoteWritesEnabled=false` 下仍不接入执行委托（execute 为 null），任何授权只报告未执行，绝不修改真实库存。
- Host 裁决器 `HostRemoteTransactionCoordinator` 不凭客机自报成功认定完成：客机执行成功仅记录 Executed，Host 通过独立原始槽位观察（`SmapiRemoteSlotObservation.ReadHost`，不做生命周期解析，以兼容 Core 提交前的新拆分材料）核对操作后状态、材料身份、数量、物理指纹与重新计算的稳定属性指纹后才经同一 Core 事务存储提交（复用 `CoreTransactions` 回执去重）；客机报告指纹必须与 Host 独立观察一致，属性漂移、指纹缺失/非法或 Host 无法读取新物品属性均不提交（缺失/不可读保持待确认，可证篡改隔离）。区分客机执行成功、Host 验证成功与最终提交；观察不可用、断线、租期到期、结果丢失进入待确认（PendingConfirmation），冲突/不确定/不同证据、声称已执行但观察漂移、Core 修订漂移或 Core 提交冲突/异常进入隔离（Quarantined，经既有 `save.BlockTransactions` 阻断主机写入）。Uncertain 证据优先于普通租期判断：无论租期是否过期都必须保留并进入隔离，不解释为未执行；过期也不丢弃执行失败证据，后续只读复核可据此裁决；过期 Applied 证据仍必须先通过授权前后态一致性校验，非法内容隔离而非绕过。绝不盲目重新执行或补偿；待确认事务由周期只读观察复核（结果丢失可提交、明确未执行且观察前态一致才拒绝）。
- 超时与同步安全：执行证据缺失且仅观察到前态时，旧前态与任何固定超时都不能证明远端未执行（迟到原版库存同步仍可能到达），因此不再存在固定 3 秒宽限拒绝；待确认持续只读观察，直到迟到后态被 Host 完整观察到（提交）、明确未执行证据加前态观察（拒绝）或会话失效/重载。迟到证据不得重开终态；已拒绝终态收到可能已执行/不确定的新证据时升级为隔离而非提交。物理指纹与稳定属性指纹精确比较贯穿验证（授权前态继承至原位后态期望，新拆分材料继承来源稳定属性约束，客机报告结果与 Host 独立观察的绑定/数量/物理与稳定属性指纹完全一致），观察中同一物理绑定不得出现在多个槽位，授权槽位前后态数量守恒在签发与提交前双重断言。
- 资源占用、串行与异常规则（A3.3-B）：`Issue` 在当前会话/保存门禁可用且通过全部校验后，在同一主机线程原子加入 Authorized 条目；未终态条目（Authorized/Executed/PendingConfirmation）占用目标玩家的授权槽位与材料绑定，并启用简单保守的全局串行门禁，任何新授权都因既有未终态事务被拒绝，且通过 `HostSaveSession` 外部串行门禁阻止本地/种植/成熟/授粉/收获等事务推进 Core 修订。终态 Committed/Rejected/Quarantined 释放占用：Committed/Rejected 转入有界终态墓碑（合计上限 1024，保留规范化请求摘要及必要安全裁决状态，达上限拒绝新授权），相同请求保持幂等、不同内容拒绝；已拒绝事务裁剪前后收到合法所属玩家的 Applied/Uncertain 迟到证据保持一致隔离语义（幂等调用既有隔离门禁并进入 `HasUnresolvedTransaction` 保存边界），不重新生成 Core 候选或签发授权；已提交事务仍以 Core 回执保持历史提交事实与幂等，不撤销回执。终态裁剪不恢复旧请求执行权，也不能为已提交事务重新创建候选。`Expire`/`MarkDisconnected`/`Suspend` 只将未终态转待确认，不释放占用；观察异常或证据缺失保持待确认。占用由 ledger 状态派生，无独立锁对象或跨存档锁，协调器随主机会话/返回标题销毁，不存在永久锁死路径。隔离继续调用 `save.BlockTransactions`。
- 保存与持久化边界：SMAPI/Stardew 1.6 的 Saving 事件在 SaveGameMenu 开始保存时触发，没有取消原版保存的接口，处理器抛异常会被记录而保存继续，因此 Host 不通过抛异常假装阻止保存。保存开始时先无条件挂起网络（`SetSaving(true)`/会话 `Suspend`），把未终态远端事务转待确认并保留已收到证据；若存在未收敛（含已隔离）远端事务，则冻结当前 Host 会话、不暂存新检查点直到重新加载，`Saved` 不解除冻结。保存/会话门禁（`HostSaveSession.SessionUsable`）关闭期间不签发新授权、不提交 Core 事务；`SmapiNetworkAdapter.OnTick` 保存期间不推进租期、不复核待确认事务。门禁区分通信/证据接收就绪（会话仍活动且非保存挂起）与本地业务/新请求授权就绪：在途远端事务使本地事务门禁关闭但所属客机合法执行证据仍可送达协调器并在会话允许时提交既有核心候选；保存后冻结、隔离或恢复冻结期间仍可安全记录/隔离已知事务证据，但不恢复业务写权限、不签发新授权也不提交 Core。该冻结不能取消已经开始的游戏保存，也不能由主机单方面追回已投递给客机的授权；当前仍无可靠原版入口前置门禁，故真实写入前必须证明客机端授权失效、同步时序与保存持久化，保持门禁关闭。
- 幂等、裁剪与重连查询：ledger 容量区分未完成事务（64）与终态记录；已拒绝与已提交记录裁剪进入保留规范化请求摘要的有界终态墓碑（合计上限 1024，达上限拒绝新授权），已提交仍经 Core 回执保持幂等，裁剪后相同内容不重发、不同内容拒绝且不能重新签发。回执查询与证据裁决严格绑定当前行动者、请求标识、规范化请求摘要、事务标识与操作，非所属玩家不能借 Core 回执查询其他事务结果。合法所属客机重连后可用独立 `query` 封包按原请求身份查询当前裁决（Committed/Pending/Rejected/Quarantined；进行中状态归一为 Pending，不返回授权载荷），Host 不重新生成候选或执行，查询未命中返回拒绝；在途远端事务关闭本地业务授权门禁或保存/隔离冻结期间，只要通信门禁允许，合法历史查询仍可取得既有状态且不恢复授权或 Core 提交；同一 Host 存档会话重新认证后客机可按当前连接代际重传有界未确认执行证据，Host 对过期 Uncertain 仍执行隔离语义；Host 会话改变、旧连接或过期挑战包不迁移执行权。客机侧保留有界的请求/执行结果去重记录。待确认周期复核按 1 秒最小间隔节流。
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
- 软件收尾缺陷已修复：`HostRemoteTransactionCoordinator.Field.cs` 的 `IssueField`/`IssueManaged` 在 `driver.ApplyHostField()` 返回 `RecoveryRequired` 时，将包含授权（事务标识/请求摘要/操作/行动者）、候选与驱动的事务条目写入既有 `fieldLedger`，再经 `QuarantineField` 清除 Core 候选、置为 `Quarantined` 并调用既有隔离门禁。复用原有账本、墓碑/隔离与保存门禁，不新增独立恢复日志或平行事务框架。历史查询、重复请求（不重签授权/不创建候选）、`HasUnresolvedTransaction` 保存未收敛识别、重复/迟到 NotExecuted/Uncertain 证据幂等与 Host 保存冻结均已由 2 项定向测试验证；Production Tests 744/744 通过，Host Release Rebuild 25 既有警告/0 错误。
- 实机待证（保持门禁）：`IssueField` 在签发授权前执行 Host `ApplyGround` 清空 Debris.item；所属客机 `ExecuteGroundPickup` 仍须通过 `LocateGround` 找到原始掉落实体并移入背包。若原版同步先于授权抵达，客机可能报告 NotExecuted；Host 若已失去原始 Debris 对象也可能无法证明补偿。内存双端替身不能证明真实消息/实体同步顺序。双机可用后测试授权先到/实体更新先到、延迟与乱序、掉落消失、补偿和重载；保持真实门禁关闭，不凭假设改写原版网络权威。

## A3.5 现有 A2 容器、商店/出货与消耗路径（软件实现，真实写入门禁保持关闭）

- 范围与统一原则：复用 A3.3/A3.4 的同一 `HostRemoteTransactionCoordinator` 账本/隔离/墓碑/历史查询/请求摘要/串行/保存挂起冻结机制；新增 `IRemoteManagedAuthorization` 让字段与 A3.5 操作共享同一 `fieldLedger`，不按容器或业务操作建立独立事务框架。新增 `RemoteStorageRequest`/`HostStorageAuthorization` 严格规范化 JSON 编解码与 SHA-256 摘要，`HostNetworkWire`/`HostNetworkSession`/`HostNetworkClient` 复用 `request`/`query`/`authorization`/`execution` 封包语义、每请求去重、连接代际、重连重传与独立历史查询；`HostRemoteStorageService` 仅接受认证行动者，不接受客机提供的材料身份、金额、候选或输出身份，Host 生成材料/金额/候选并独立观察验证后才提交 Core。
- 操作白名单：`storage.container.transfer`（所属客机背包槽↔普通箱子/大箱子，Mode deposit/withdraw，整批、部分拆分、显式合并）、`storage.shipping.deposit`/`storage.shipping.withdraw`（主出货箱仅允许撤回最后一件完整堆叠到空槽；迷你出货箱按原版共享/独立钱包解析真实列表；Mode main/mini）、`storage.shop.sell`/`storage.shop.buy`（Mode buyback 临时回购库存、resale 真实次日转售库存、sell 另有 retire 直接终止；Host 世界提供权威报价，金额作为可逆副作用进入同一驱动计划）、`consume.food`（食用 1 件，Core 消耗 reason=food）、`consume.gift`（普通 NPC 赠礼 1 件，Host 观察目标位置/CanReceiveGifts/Eligibility，Core reason=gift）、`consume.drop`（纯物理地面转移；整批保留原身份/不提交 Core，部分转移复用 Core 拆分，材料保持 `core.active`，不误判为终止）、`consume.destroy`（仅整堆明确销毁，复用 `MaterialDestructionPreparation` 产生 `core.destroyed`）。另有 Host-only `storage.shipping.settle`（夜间前将主/迷你出货箱已绑定材料按原版 reason=shipping 联合消耗并置换等量未绑定结算载荷）与 `storage.shop.retire`（菜单关闭/断线终止未买回临时回购材料，reason=buyback-expired），均经同一 `ExecuteHostOnlyManaged` 账本与隔离门禁。未新增并行金币、钱包或商店系统。
- Host 权威与安全裁决：Host 观察真实玩家槽位、容器完整槽位列表、位置/瓦片、访问权限、原版互斥锁（箱子/大箱子/迷你出货箱需要 mutex 持有）、容量、共享/独立钱包所有者、库存材料绑定/数量/物理指纹/稳定属性指纹，校验请求前态与唯一材料身份；复用 `BatchJointPreparation.Prepare/PrepareConsumption`、`MaterialDestructionPreparation`、`InventoryScan`、`PhysicalInventoryGuard`、`InventoryTransactionValidation` 准备和验证 Core 候选；所属客机 `HostRemoteStorageExecution` 仅按 `HostStorageAuthorization` 精确修改自身槽位（移除/减量/原位移交/新建/合并）并在成功时通过受控接口兑现一次原版食用/赠礼副作用；Host 驱动负责容器/库存/地面/金额变更与可证明逆序补偿。整批移动与地面丢弃为物理-only，不造虚假 Core 事务；明确 NotExecuted 且 Host 独立观察前态未变时回滚可证明的 Host 变更并拒绝，补偿不可证明、`Uncertain`、冲突/迟到证据、Core 修订漂移或提交失败进入隔离并调用既有保存门禁；过期/断线只进入待确认并由只读观察复核，不盲目重试。保存开始冻结 Host 会话时，共享账本中的隔离/未收敛条目同样参与 `HasUnresolvedTransaction`。
- 生产阻塞与门禁：远端普通/大箱子与出货箱的原版互斥锁/容器访问权无法由主机对客机本地 `ItemGrabMenu`/持锁声明独立证明；`Farmer.CursorSlotItem` 不在主机可观察的远端同步背包观察范围（游标路径保持拒绝）；客机本地 `ShopMenu`/临时回购菜单、独立/共享钱包扣款与收益统计、NPC 好感度/食用效果等原版经济/世界副作用无法由主机独立验证或安全重放，且无真实 NetFields/保存重载证据证明远端库存/商店/出货一致落盘。因此生产适配使用 `BlockedRemoteStorageWorld`：`ModEntry` 在 `RealRemoteWritesEnabled=false` 时对非查询新请求返回 `Unavailable`，仅允许只读历史查询（当前无既有条目返回拒绝），`SmapiNetworkAdapter` 的客机存储执行委托保持 null，绝不打开真实写入或调试绕过；不提供生产金币/钱包/商店替代系统。直接玩家赠送、特殊任务交付、特殊容器、机器、第三方模组操作及 Base 玩法不在本阶段范围。
- 验证状态：纯逻辑与内存替身（`HostRemoteStorageTransactionTests` 29 项）覆盖容器访问/非所属玩家/互斥锁/位置、槽位/材料/数量/物理指纹漂移、同容器竞争、重复请求与不同载荷重放/历史查询、满包/目标占用、部分拆分与显式合并、重复金额与重复副作用、断线/过期/迟到/冲突证据、明确未执行回滚与 uncertain 隔离、Core 提交失败、保存冻结与阻塞生产世界；Production Tests 744/744 通过，Host Release Rebuild 25 既有警告/0 错误。以上不证明真实 SMAPI 双机、真实原版互斥锁/菜单/钱包/副作用或保存持久化，`RealRemoteWritesEnabled=false` 保持关闭，真实双机/保存重放门禁保留。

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

## 客户端视图

主机按认证玩家实际许可范围构建不透明资源视图。只发布所需材料身份/数量及允许展示的信息；不发送完整 Core 快照、Host 密钥、内部准备候选或不经筛选的回执事件。差量支持增、改、删，要求精确基础视图修订；拒绝不同握手/会话/范围、旧快照及乱序差量。完整快照用于初次同步或版本缺口及重连；权限变化即换范围并重建缓存。

Core 修订和物理/授权视图修订须分离：目前整批移动不推进 Core 修订，故复用 `InventoryRevisionTracker` 的观察版本语义或等价会话内视图修订（以实际权限范围与观察变化推进），在同一范围内保证单调，不能把全部扫描固定为 0 或只看 Core Revision。客机缓存未就绪、不一致或超期时受管理动作继续拒绝，发起有界刷新；消息处理需限制载荷、队列及速率，较大视图按授权范围分页/必要时分块，先核验完整性后一次替换，不应用半快照。原版游戏实体同步与遗传视图同步独立核验，不通过视图修改权威库存。

## 可靠事件

提交回执作为事件发件箱，独立订阅者游标按修订号和事件序号处理，失败停止。宿主通过回调保存确认游标，绑定同一存档；恢复从最后确认之后继续。至少一次投递，处理器按事务 ID 和事件序号去重，尤其在副作用完成但游标未保存时。回执清理及公共分发器集成须核查，不能假定已完成。A3 可先在现有提交结果后投影授权视图；不为网络同步重建通用事件系统。

## 验收

按 [ROADMAP.md](ROADMAP.md) 推进并执行 [TESTING.md](TESTING.md) 的 A3 测试矩阵；Core 协议测试不证明真实 SMAPI 联机、远端物理库存或无 Mod 客机的安全性。当前冻结范围以 REQUIREMENTS.md 为准，不提前进入 Base/未来物种、不引入额外依赖。
