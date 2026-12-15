# Save-bound session / 存档绑定会话

The host uses an in-memory transaction store restored preferentially from the main farmer's embedded modData checkpoint (StardewGenetics.Host/CheckpointV1). The previous SMAPI save data (genetics-checkpoint) is read only when the embedded key is absent. Saving captures state and receipts together; returning to title discards unsaved session state. The previous development external checkpoints are not imported or deleted. The installation secret remains separate. SMAPI save data and vanilla inventory crash/backup atomicity are not established by this change. Verify actual save, rollback, backup restore, missing secret and save failure behavior before enabling gameplay writes. No inventory or public save API is enabled.

宿主优先从主机玩家 modData 内嵌检查点 StardewGenetics.Host/CheckpointV1 恢复内存事务存储，仅在内嵌键不存在时读取旧 SMAPI 存档数据 genetics-checkpoint。Saving 捕获状态及回执，返回标题丢弃未保存会话。旧开发外部检查点不导入也不删除。安装密钥仍独立保存。本次修改不证明 SMAPI 存档数据与原版库存具有崩溃或备份原子性。开放玩法写入前必须实测保存、回档、备份恢复、密钥丢失及保存失败行为。未开放库存或存档级公共 API。

## Joint transaction prototype / 联合事务原型

The internal HostJointTransactionExecutor connects the save session, candidate lifecycle, physical inventory adapter and Core coordinator. The main-player planting input hook now calls it for explicitly mapped ordinary seeds, using one joint plan for the seed stack and the new HoeDirt crop slot. It allows only one outstanding transaction, retains the external journal after Core completion and blocks further writes until the same executor proves the prior checkpoint. A successful Core commit does not establish a successful game save; live SMAPI save-failure and process-restart acceptance remain pending.

内部 HostJointTransactionExecutor 已连接存档会话、候选生命周期、实体库存适配器和 Core 协调器。主玩家种植输入钩子现会对明确映射的普通种子调用该执行器，使用一笔联合计划同时处理种子堆叠槽与新建 HoeDirt 作物槽。执行器仅允许一笔未清理事务，Core 完成后保留外部日志，并要求同一执行器证明前笔检查点后才允许继续。Core 提交成功不代表游戏存档成功；真实 SMAPI 保存故障及进程重启验收仍待完成。

## Save lifecycle guard (development-only) / 保存生命周期门禁（仅开发）

The Host save session freezes joint transaction entry while a SMAPI Saving callback stages the checkpoint, releases the staging gate on the paired Saved callback, and permanently disables further session transactions after a staging failure or uncertain joint transaction. Saved is not a durable transaction confirmation. The planting caller is code-wired, but a real SMAPI save failure, process termination, backup restore and reload cycle have not been validated. The Host attempts cross-session reconciliation only when the loaded checkpoint and the complete affected inventory projection independently match the journal; otherwise it preserves evidence and quarantines the session. Vanilla inventory and checkpoint disk atomicity remain unproven.

Host 存档会话在 SMAPI Saving 回调暂存检查点时冻结联合事务入口，仅配对的 Saved 回调才能解除保存阶段门禁；暂存失败或事务不确定后，本会话永久禁止继续发起遗传事务。Saved 不代表持久事务确认。种植调用入口已接入代码，但真实 SMAPI 保存失败、进程终止、备份恢复及重新加载循环尚未验收。Host 仅在加载检查点与完整受影响库存投影分别精确匹配恢复日志时尝试跨会话协调；否则保留证据并隔离会话。原版库存与检查点的磁盘原子性仍未得到证明。

## Journal regression tests / 日志回归测试

The independent production test project compiles the actual game-independent Host journal source. Tests exercise persisted transitions, reload, duplicate begin, explicit confirmation, incomplete intents, wrong save identity and interrupted replacement. These tests do not establish vanilla save atomicity; the confirmation callback is simulated. Gameplay writes remain disabled.

独立生产测试工程直接编译不依赖游戏的 Host 日志源码，覆盖持久状态转换、重新加载、重复发起、显式确认、未完成意图、错误存档身份及中断替换。确认回调为测试模拟，不证明原版存档原子性；玩法写入仍未开放。

## Checkpoint evidence / 检查点证据

The journal can now compare a decoded checkpoint with its completed intent, including save identity, exact candidate snapshot, revision, receipt fingerprint and event payloads. This is a read-only evidence check, not permission to delete the journal or replay inventory. Physical inventory persistence must be established independently.

日志现在可以将解码后的检查点与已完成意图比较，核验存档身份、候选快照、版本、回执指纹及事件内容。这是只读证据检查，不授权删除日志或重放库存。实体库存持久化仍须独立验证。

## Reload recovery gate / 重新加载恢复门禁

SaveLoaded inspects the per-save journal under joint-recovery (SHA-256 of save identity as filename). A clear journal permits opening a writable session. For a matching committed checkpoint, Host scans the combined player/crop inventory and clears the journal only after the exact post-state is confirmed. For a preceding checkpoint, it removes only the unpersisted journal tail after the exact pre-state is confirmed; any earlier committed history must then be independently confirmed. Uncertain, mixed or invalid evidence preserves the journal and blocks the session. This is conservative evidence-based reconciliation, not blind replay or rollback.

SaveLoaded 检查 joint-recovery 下按存档身份 SHA-256 命名的日志。无日志时可开启可写会话。对于匹配的已提交检查点，Host 扫描玩家/作物联合库存，只有精确确认后置状态后才清除日志。对于前置检查点，仅在精确确认前置状态后移除未持久化的日志尾项；若存在更早的已提交历史，还必须独立确认该历史。证据不确定、混合或无效时保留日志并冻结会话。这是基于证据的保守协调，不是盲目重放或回滚。

## Inventory recovery evidence / 库存恢复证据

Reload recovery scans a combined snapshot of the main player's backpack and bound ordinary HoeDirt crops in loaded locations, matching the inventory scope used by planting transactions. It compares every affected seed and crop slot in the journal and classifies the projection as before, after, mixed/different or invalid. Canonical crop addresses are accepted only when their location is currently loaded and the referenced tile is still HoeDirt; an absent or unloaded crop slot is not treated as proof of emptiness. A failed or incomplete scan is invalid evidence. No inventory is replayed; a journal is cleared only after checkpoint and complete inventory evidence pass the explicit recovery gate. The physical address validator also checks occupancy: an empty physical slot must have no binding and no observed genetic item, while an occupied slot must have a binding and appear in the combined scan. An unbound item or Crop is invalid evidence, never an empty slot.

重新加载恢复现扫描主机玩家背包及已加载地图中的已绑定普通 HoeDirt 作物，形成与种植事务相同范围的联合快照。它逐项比较日志中的种子槽与作物槽，并分类为前置、后置、混合/不同或无效。只有地图当前已加载且引用瓦片仍为 HoeDirt 时，规范作物地址才有效；缺失或未加载的作物槽不能被当作空槽证据。扫描失败或不完整均视为无效证据。不重放库存；只有检查点与完整库存证据通过显式恢复门禁后才允许清除日志。 实体地址验证还会核对物理占用状态：物理空槽必须没有绑定且未出现在遗传库存扫描中；非空槽必须具有绑定并出现在联合扫描中。未绑定物品或 Crop 均属于无效证据，绝不会被视为物理空槽。

## Recovery decision / 恢复决策

Reload diagnostics combine checkpoint and inventory evidence. Matching post-state awaits commit proof; matching pre-state awaits rollback proof; inconsistent or missing evidence is quarantined. Only an absent journal permits opening the session. The complete decision matrix is covered by independent regression tests. No automatic resolution is authorized by diagnostic evidence alone.

重新加载诊断合并检查点与库存证据。后置状态匹配等待提交证明，前置状态匹配等待回滚证明，证据缺失或不一致则隔离。仅无日志允许开启会话。独立回归测试覆盖完整决策矩阵。诊断证据本身不授权自动恢复。

## Embedded checkpoint staging / 内嵌检查点暂存

Saving stages the complete checkpoint in the main farmer's modData and verifies the staged value. The sidecar is no longer written or deleted. An existing invalid embedded checkpoint is never replaced by the legacy sidecar. This development format puts inventory and checkpoint into the same farmer serialization boundary, but actual disk atomicity, backup behavior, network replication cost and missing-key rollback ambiguity remain unverified. Journal recovery and gameplay writes remain gated.

Saving 将完整检查点暂存至主机玩家 modData 并核验暂存值。不再写入或删除旧独立文件。已有但无效的内嵌检查点绝不回退到旧文件。此开发格式使库存和检查点进入同一玩家序列化边界，但实际磁盘原子性、备份行为、网络同步开销及键缺失时的回档歧义尚未验证。恢复日志及玩法写入仍受门禁限制。

Checkpoint selection and staging now share a game-independent validator for format and save identity. Regression tests cover embedded precedence, corrupt or missing values, wrong save identity, legacy fallback, failed write and failed readback. Flower color hooks also honor the session write gate. These tests simulate storage, not game serialization or network replication.

检查点选择与暂存复用独立于游戏的格式及存档身份校验器。回归测试覆盖内嵌优先、损坏或缺失值、错误存档身份、旧数据回退、写入失败和回读失败。花色钩子也遵循会话写入门禁。测试模拟存储，不代表游戏序列化或网络同步验证。

## Chained journal prototype / 链式日志原型

The journal can append a new intent after verifying the preceding completed intent against the current checkpoint, preserving prior intents and checking their receipt identities, revisions and events. Duplicate transaction IDs and incomplete predecessors are rejected. The existing single-intent confirmation cannot delete a chain. This prototype is not yet connected to the executor; chain-wide physical inventory reconciliation, bounded serialization and durable confirmation remain required.

日志原型可在当前检查点核验前笔已完成意图后追加新意图，保留历史意图并核验回执身份、版本和事件。拒绝重复事务 ID 及未完成前置事务。原有单笔确认接口不能删除事务链。原型尚未接入执行器，仍需全链实体库存协调、有界序列化和持久确认。

History is now a flat collection limited to 128 intents including the active intent. Recursive prototype files are quarantined without modification. Inventory diagnostics project the first before and last after values across all affected slots and reject discontinuous slot transitions. Intermediate checkpoints are not classified as rollback proof for multi-intent journals. This remains diagnostic and does not establish physical persistence or enable the executor.

历史记录现为扁平集合，含当前意图最多 128 笔。旧递归原型文件隔离保留。库存诊断投影所有受影响槽位的首次前置值及末次后置值，拒绝不连续的槽位变化。多笔日志的中间检查点不视为回滚证明。仍仅用于诊断，不证明实体持久化，也不启用执行器。

## Same-session executor integration / 同会话执行器接入

The internal executor now uses a per-intent coordinator view over the retained journal. Only a completed intent produced by the same executor instance and matching the current checkpoint permits another transaction. RecoveryRequired or exceptions freeze the session. Existing journals on reload remain quarantined; no gameplay caller or automatic durable confirmation is enabled. The earlier single-intent restriction is superseded only within this internal prototype.

内部执行器现通过逐笔协调器视图访问保留的日志。仅同一执行器实例完成且匹配当前检查点的事务允许继续追加。恢复要求或异常冻结会话。重新加载时已有日志仍隔离；尚未启用玩法调用或自动持久确认。此前单笔限制仅在内部原型范围内解除。

## Blocked session checkpoint protection / 冻结会话检查点保护

A blocked session now rejects checkpoint staging, preserving the previous embedded value when a joint transaction is uncertain. Saved cannot reopen a blocked session. Independent tests compile the actual session implementation and exercise normal staging, uncertain transactions, failed saves and disposal. This does not cancel the vanilla save or guarantee that physical inventory was rolled back; the external journal remains necessary.

冻结会话现在拒绝暂存新检查点，联合事务不确定时保留原内嵌值。Saved 不会重新开放冻结会话。独立测试编译实际会话实现，覆盖正常暂存、不确定事务、保存失败和释放会话。此保护不取消原版保存，也不保证实体库存已回滚；仍需保留外部日志。

## Chain-wide durable confirmation / 整条事务链持久化确认

The journal now exposes an explicit chain-wide confirmation gate. It first validates the supplied final checkpoint against every retained intent and receipt, then passes the ordered complete intent chain to a caller-provided durable-evidence verifier. Only a positive verifier result permits journal deletion. This is deliberately not wired to SMAPI Saved, an in-memory checkpoint, or inventory counts; production activation still requires a verifier backed by independently reopened save and physical-inventory evidence.

日志现提供整条事务链的显式确认门禁。它先将传入的最终检查点与所有保留事务及回执逐项核验，再把按顺序排列的完整事务链交给调用方提供的持久化证据验证器。只有验证器明确通过才允许删除日志。该机制刻意不与 SMAPI Saved、内存检查点或库存数量绑定；生产启用仍要求验证器基于独立重新读取的存档和实体库存证据。


## Callback ordering and failure containment / 回调顺序与失败隔离

SMAPI `Saving` now routes through `HostSaveLifecycle.StageCheckpoint`: the session is frozen before checkpoint capture, and the checkpoint is marked staged only after the ModData write and read-back verification return successfully. Only a subsequent `Saved` callback paired with that successful staging releases the in-memory save gate. An unpaired or duplicate `Saved` callback cannot release it. A staging exception, explicit failure notification, or a second `Saving` before the prior `Saved` permanently blocks the current session; even a late `Saved` cannot reopen it. A missing `Saved` therefore fails closed rather than allowing another genetics write. The next save reload is required to establish a new session.

This is a testable callback-state contract, not a simulation of SMAPI's serializer or an operating-system crash. A successful `Saved` callback still does not prove atomic persistence with vanilla inventory or backup files. Real game save failure, process termination, backup restore and save/reload acceptance remain outstanding.

现在 SMAPI `Saving` 通过 `HostSaveLifecycle.StageCheckpoint` 执行：先冻结会话，再捕获检查点；只有 ModData 写入及回读验证均成功后，才标记为已暂存。只有与该次成功暂存配对的后续 `Saved` 回调才能解除内存保存门禁。无配对或重复的 `Saved` 不得解除门禁。暂存异常、显式失败通知，或上一次 `Saved` 尚未到达就再次触发 `Saving`，都会永久冻结当前会话；即使迟到的 `Saved` 到达也不能重新开放。缺失 `Saved` 时采取 fail-closed，禁止继续遗传写入；必须重新加载存档才能建立新会话。

这是一套可测试的回调状态契约，不是对 SMAPI 序列化器或操作系统崩溃的模拟。成功收到 `Saved` 仍不证明它与原版库存或备份文件原子持久化。真实游戏保存失败、进程终止、备份恢复及保存/重新加载验收仍待完成。

## Partial joint compensation prototype / 部分联合补偿原型

Read-only inventory and crop rollback candidates now have a callback-based batch execution prototype. It freezes the action list, requires authorization at preflight, before each write and before final verification, and quarantines interrupted writes or exceptions without deleting evidence. It does not clear journals or enable game recovery. Removed non-regrowing crops remain unsupported.

库存与作物只读回滚候选现具备回调式联合补偿执行原型，固定动作集合，在预检、每次写入前及最终复核前检查授权；写入中断或异常时隔离，不清理日志，不开放游戏恢复入口。已移除非再生植株仍不支持重建。

Partial rollback identification now binds the candidate to the journal fingerprint, checkpoint, save and transaction identity. This identity check is not physical recovery authorization.

部分回滚候选现绑定日志指纹、检查点、存档及事务身份。身份复核不能替代实体恢复授权。

The partial compensation prototype now checks journal/checkpoint identity before and after independent physical authorization, and again after final physical verification. It retains the journal and does not activate SaveLoaded recovery.

部分补偿原型现于独立实体授权前后复核日志及检查点身份，并在最终实体验证后再次复核。保留日志，不启用 SaveLoaded 恢复入口。

The SMAPI crop history adapter exposes read-only partial candidate identification using physical plot observations and historical markers. The compensation batch also rechecks authorization after each step revalidation and final proof, before writing or reporting success. Automatic recovery remains disabled.

SMAPI 作物历史适配器提供基于真实地块观察和历史标记的只读部分候选识别。补偿批次在逐项状态复核及最终证明后再次检查授权，才允许写入或报告成功。自动恢复仍未启用。
