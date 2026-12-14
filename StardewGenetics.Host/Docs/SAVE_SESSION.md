# Save-bound session / 存档绑定会话

The host uses an in-memory transaction store restored preferentially from the main farmer's embedded modData checkpoint (StardewGenetics.Host/CheckpointV1). The previous SMAPI save data (genetics-checkpoint) is read only when the embedded key is absent. Saving captures state and receipts together; returning to title discards unsaved session state. The previous development external checkpoints are not imported or deleted. The installation secret remains separate. SMAPI save data and vanilla inventory crash/backup atomicity are not established by this change. Verify actual save, rollback, backup restore, missing secret and save failure behavior before enabling gameplay writes. No inventory or public save API is enabled.

宿主优先从主机玩家 modData 内嵌检查点 StardewGenetics.Host/CheckpointV1 恢复内存事务存储，仅在内嵌键不存在时读取旧 SMAPI 存档数据 genetics-checkpoint。Saving 捕获状态及回执，返回标题丢弃未保存会话。旧开发外部检查点不导入也不删除。安装密钥仍独立保存。本次修改不证明 SMAPI 存档数据与原版库存具有崩溃或备份原子性。开放玩法写入前必须实测保存、回档、备份恢复、密钥丢失及保存失败行为。未开放库存或存档级公共 API。

## Joint transaction prototype / 联合事务原型

The internal HostJointTransactionExecutor connects the save session, candidate lifecycle, physical player inventory adapter and core coordinator. It allows only a single outstanding transaction, retains the external journal after core completion and blocks further writes. No gameplay event calls it yet. Cross-session reconciliation and durable checkpoint verification remain prerequisites for activation; a successful core commit does not establish a successful game save.

内部 HostJointTransactionExecutor 已连接存档会话、候选生命周期、实体背包适配器和核心协调器。仅允许一笔未清理事务，核心完成后保留外部日志并阻止后续写入。尚无玩法事件调用；跨会话协调和持久检查点验证仍是启用前置条件，核心提交成功不代表游戏存档成功。

## Save lifecycle guard (development-only) / 保存生命周期门禁（仅开发）

The Host save session now freezes joint transaction entry while a SMAPI Saving callback stages the checkpoint, releases the staging gate on Saved, and permanently disables further session transactions after a staging failure or uncertain joint transaction. Saved is not a durable transaction confirmation. The journal is not deleted or replayed automatically. There is still no gameplay transaction caller, validated cross-session recovery, or proof that vanilla inventory and SMAPI checkpoint persist atomically. Real inventory operations remain disabled.

现在 Host 存档会话在 SMAPI Saving 回调暂存检查点时冻结联合事务入口，Saved 仅解除保存阶段门禁；暂存失败或出现不确定的联合事务后，本会话禁止继续发起遗传事务。Saved 不代表持久事务确认。不自动删除或重放外部日志。尚无玩法事务调用者、经过验证的跨会话恢复，也未证明原版库存与 SMAPI 检查点原子保存。实际库存玩法写入仍未开放。

## Journal regression tests / 日志回归测试

The independent production test project compiles the actual game-independent Host journal source. Tests exercise persisted transitions, reload, duplicate begin, explicit confirmation, incomplete intents, wrong save identity and interrupted replacement. These tests do not establish vanilla save atomicity; the confirmation callback is simulated. Gameplay writes remain disabled.

独立生产测试工程直接编译不依赖游戏的 Host 日志源码，覆盖持久状态转换、重新加载、重复发起、显式确认、未完成意图、错误存档身份及中断替换。确认回调为测试模拟，不证明原版存档原子性；玩法写入仍未开放。

## Checkpoint evidence / 检查点证据

The journal can now compare a decoded checkpoint with its completed intent, including save identity, exact candidate snapshot, revision, receipt fingerprint and event payloads. This is a read-only evidence check, not permission to delete the journal or replay inventory. Physical inventory persistence must be established independently.

日志现在可以将解码后的检查点与已完成意图比较，核验存档身份、候选快照、版本、回执指纹及事件内容。这是只读证据检查，不授权删除日志或重放库存。实体库存持久化仍须独立验证。

## Reload recovery gate / 重新加载恢复门禁

SaveLoaded inspects the per-save journal under joint-recovery (SHA-256 of save identity as filename). Only Clear permits opening a writable session. Matching checkpoint, preceding revision, uncertain evidence and invalid evidence all suspend genetics writes and preserve the journal and existing checkpoint. Crop hooks also respect the session transaction gate. This is detection and containment, not automatic reconciliation; the executor is not yet wired to gameplay.

SaveLoaded 检查 joint-recovery 下按存档身份 SHA-256 命名的日志。仅无日志状态允许开启可写会话；检查点匹配、前置版本、证据不确定或无效均暂停遗传写入并保留日志及原检查点。作物钩子也遵循会话事务门禁。本阶段仅检测和隔离，不自动协调；执行器尚未接入玩法。

## Inventory recovery evidence / 库存恢复证据

Reload now scans the main player's genetic inventory against the restored checkpoint when checkpoint evidence is matching or preceding. A valid scan is compared against affected slots in the journal and classified as before, after, mixed/different or invalid. This is diagnostic only: unbound items, exact physical fingerprints, flower color and other containers are not established by this comparison. A failed scan is invalid evidence, not an empty inventory. No journal is cleared or inventory replayed.

重新加载时，检查点匹配或处于前置版本的情况下，按恢复的检查点扫描主机玩家遗传库存。有效扫描与日志受影响槽位比较，分类为前置、后置、混合或不同、无效。仅用于诊断：不证明未绑定物品、精确实体指纹、花色及其他容器一致性。扫描失败视为无效证据，而非空库存。不清除日志或重放库存。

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
