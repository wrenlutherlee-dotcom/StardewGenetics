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

- 采用 Host 权威协调、所属客机受控执行、Host 独立验证。Host 签发受控授权 `HostInventoryAuthorization`（事务标识、目标玩家、涉及槽位、操作前预期状态、允许操作、操作后预期状态），事务标识复用 `GeneticHostProtocol` 的 `peer:…:requestId` 方案并直接作为 Core 回执键，不新建平行身份系统。当前白名单仅 `inventory.split`，且签发时强制 `BatchInventoryPlan.FindSplitSource` 规范拆分，复用 `InventoryScan`、`PhysicalInventoryGuard`、`InventoryTransactionValidation` 核验材料身份、数量与槽位前态；原位减量槽位的后态期望继承前态物理指纹，新拆分材料后态指纹留待执行产生；遗传规则、材料身份、数量及最终裁决权保留在 Host。
- 传输：新封包 Kind `authorization`（Host→客机，Status Authorized）与 `execution`（客机→Host，Status Executed/NotExecuted），载荷经严格规范化编解码（排序、字段、指纹、绑定、容量上限），沿用 A3.1 会话/连接/租期/保存门禁。会话对执行报告按请求标识及载荷哈希去重：相同载荷复用回执，冲突载荷拒绝且不进入裁决器；主机侧裁决回执新增 Committed/Pending/Quarantined 状态。
- 客机 `HostNetworkClient` 仅接受本玩家、与包内请求标识一致且操作在白名单内的授权；执行前经注入的只读槽位观察核对实际前态，过期、重复、非法或状态不匹配的授权拒绝执行并如实报告；相同事务内容只执行一次并复用报告。执行器为受控委托（本阶段仅测试适配器提供），生产接线保持缺失：任何授权都只报告未执行，真实游戏库存写入门禁保持关闭。
- Host 裁决器 `HostRemoteTransactionCoordinator` 不凭客机自报成功认定完成：客机执行成功仅记录 Executed，Host 通过独立原始槽位观察（`SmapiRemoteSlotObservation.ReadHost`，不做生命周期解析，以兼容 Core 提交前的新拆分材料）核对操作后状态、材料身份与数量后才经同一 Core 事务存储提交（复用 `CoreTransactions` 回执去重）。区分客机执行成功、Host 验证成功与最终提交；观察不可用、断线、租期到期、结果丢失进入待确认（PendingConfirmation），冲突证据、声称已执行但观察漂移或 Core 提交冲突进入隔离（Quarantined，经既有 `save.BlockTransactions` 阻断主机写入）。绝不盲目重新执行或补偿；待确认事务由周期只读观察复核（结果丢失可提交、未执行可拒绝）。
- 定向审查修复后的裁决边界：执行证据缺失且仅观察到前态时，远端写入可能尚未同步，无法证明未执行，租期后 3 秒同步宽限内保持待确认，超过宽限仍观察前态才安全拒绝；有明确未执行证据且观察前态一致仍直接拒绝。物理指纹精确比较贯穿验证（授权前态继承至原位后态期望，客机报告结果与 Host 独立观察的绑定/数量/指纹完全一致），观察中同一物理绑定不得出现在多个槽位，授权槽位前后态数量守恒在签发与提交前双重断言。保存/会话门禁（`HostSaveSession.CanBeginTransaction`）关闭期间不签发新授权、不提交 Core 事务，`SmapiNetworkAdapter.OnTick` 保存期间不推进租期、不复核待确认事务。ledger 区分未完成事务容量（64）与终态去重记录：终态记录裁剪后已提交事务经 Core 回执仍幂等裁决，已拒绝重放保持拒绝。待确认周期复核按 1 秒最小间隔节流，避免每个游戏 Tick 重复扫描库存与计算物理指纹。
- 生产接线：`ModEntry` → `SmapiNetworkAdapter` → 裁决器/会话 → wire → 客机会话 → 受控执行委托 → 证据 → 裁决器验证 → Core 提交；客机只读槽位读取与主机原始观察均为生产代码。当前没有任何生产业务触发签发授权，且客机执行器缺失，故真实远端库存写入仍完全关闭；该闭环不修改既有单人及 Host 本地玩家库存事务，不绕过遗传材料身份与数量守恒。验证状态见 REQUIREMENTS.md / TESTING.md。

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
