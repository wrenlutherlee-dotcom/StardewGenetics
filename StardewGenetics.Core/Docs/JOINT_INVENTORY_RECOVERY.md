# Joint inventory recovery / 联合库存恢复

The optional coordinator persists a pending intent before applying inventory, checks a durable adapter receipt, commits the core candidate and clears the intent only after both sides confirm. On a later save load, the Host may confirm a completed commit only when the loaded embedded checkpoint exactly matches the journal's candidate/receipt chain and the loaded physical inventory matches the full after-projection. It may discard a pending tail only when the loaded checkpoint matches the exact pre-transaction checkpoint fingerprint and the affected physical slots match the current intent's before-projection. When earlier committed intents exist, rollback trims only the unpersisted tail and separately confirms the earlier chain. For harvests, SaveLoaded supports strict partial-output rollback and journal-proof-based forward-recovery staging. Partial rollback requires the exact pre-intent checkpoint, unchanged source Crop binding/maturity cycle, no Crop mutation marker, and exact item/material/quality/fingerprint evidence for every occupied output slot; proven outputs are removed in reverse order and the journal remains until the complete before-projection is confirmed. Before writing any in-world Crop marker or mutating the Crop, Host persists the complete Crop before-state, location/tile and regrowth mode into the joint recovery journal. Forward recovery requires the complete after-projection, exact output item/material/quality/fingerprint evidence, a valid candidate Core lifecycle, and a physical Crop state matching that journal proof. An in-world Crop/HoeDirt marker is an additional cross-check, not the sole recovery source; it can be removed after Core commit without losing the proof needed to recover before the next game checkpoint. Regrowing recovery validates the same Crop identity and target regrowth fields; non-regrowing recovery validates the HoeDirt location and removed Crop. Unknown, mixed, malformed, mismatched or changed-Crop states remain quarantined. The bounded journal now reconciles multiple sequential intents against exact save boundaries: it locates the persisted prefix from the saved checkpoint fingerprint or the committed candidate/receipt chain, projects the combined inventory at that boundary, and discards only the unpersisted tail when the loaded inventory exactly matches that projection and no in-world harvest marker remains. A retained prefix is revalidated against the loaded checkpoint and complete inventory projection before it is accepted. The current active harvest still uses its operation-specific partial-output rollback or forward-recovery proof. A net-zero inventory chain matching both endpoints is classified as ambiguous by the aggregate inventory inspector; this classification does not authorize commit confirmation. Exact boundary projection remains a separate check and does not prove Crop state. Multi-intent forward recovery when physical entities do not match a clean checkpoint boundary remains fail-closed. Replacement failure while trimming a multi-intent tail is fault-injected: the original journal is retained, the temporary file is treated as interrupted evidence, and a reopened journal refuses to proceed. This does not replace real process-termination or disk-level durability testing. This is staged recovery, not disk-durability proof. The host must serialize all writes, block gameplay during pending recovery, and provide durable intent storage. This remains a strict recovery implementation, not atomic visibility or multiplayer proof.

可选协调器先持久化待处理意图，再应用库存、检查持久适配器回执、提交核心候选状态，双方确认后才清除意图。Host 在后续存档加载时仅在内嵌检查点精确匹配日志候选状态/回执链，且实体库存匹配完整提交后投影时确认提交；只有检查点匹配事务前的精确指纹，且受影响槽位匹配提交前投影时才丢弃未持久化尾项。存在此前已提交事务时，只截去未持久化尾项，并再次独立确认此前事务链。对于收获事务，SaveLoaded 同时支持严格的部分产物回滚与基于日志证明的前向恢复暂存。部分回滚要求精确事务前检查点、源 Crop 绑定/成熟周期未变、无 Crop 变更标记，并验证每件已占用产物的物品/材料/品质/实体指纹；只逆序移除已证明产物，完整提交前投影确认前保留日志。在写入任何游戏内 Crop 标记或修改 Crop 之前，Host 会将完整 Crop 前态、地图位置/坐标及再生模式持久化到联合恢复日志。前向恢复要求完整提交后投影、精确产物物品/材料/品质/指纹、有效候选 Core 生命周期，以及与日志证明匹配的实体 Crop 状态。游戏内 Crop/HoeDirt 标记作为额外交叉验证，不再是唯一恢复来源；Core 提交后可以清理实体标记，而不会丢失下一次游戏检查点前所需的恢复证明。再生恢复验证同一 Crop 身份及目标再生字段；非再生恢复验证 HoeDirt 位置及 Crop 已移除。未知、混合、损坏、不匹配或 Crop 已变化的状态继续隔离。联合日志现可按精确存档边界协调多笔顺序事务：根据存档检查点指纹或已提交候选状态/回执链定位已持久化前缀，计算该边界对应的联合库存投影；只有加载后的库存与该投影完全一致且不存在游戏内收获标记时，才丢弃未持久化尾链。保留的前缀还必须重新通过当前检查点及完整库存投影验证。当前活动收获仍使用专用的部分产物回滚或前向恢复证明；若实体状态不符合干净的检查点边界，多笔事务前向恢复仍 fail-closed。联合库存首尾投影相同时，整体库存检查将其归为歧义状态，不授权提交确认；精确边界投影仍为独立检查，不能证明 Crop 状态。现已对多笔尾链裁剪时的日志替换失败进行故障注入：原日志保留，临时文件被视为中断证据，重新打开日志时拒绝继续。这不能替代真实进程终止及磁盘持久性测试。这是恢复暂存，不代表磁盘持久性已得到证明。宿主必须串行化所有写入并在恢复期间阻止玩法操作。这是严格恢复实现，不代表原子可见性或多人联机验证。


The read-only slot history inspector enumerates every matching transaction boundary per affected address, including repeated states and unchanged intervals. Empty matches mean unknown physical state; invalid snapshots, addresses or discontinuous plans reject the inspection. This evidence does not authorize recovery or prove Crop lifecycle consistency.

只读逐槽历史检查器枚举每个受影响地址匹配的全部事务边界，包括重复状态与未变化区间。空匹配表示未知实体状态；无效快照、地址或不连续计划拒绝检查。该证据不授权恢复，也不证明 Crop 生命周期一致性。

The history analyzer intersects slot boundary matches and distinguishes unique or multiple common boundaries, unknown or invalid evidence, and mixed states. Without a common boundary, a partial candidate requires every slot to match at least one of two adjacent boundaries, with exclusive before and after witnesses. Candidate indices are zero-based and do not authorize recovery.

历史分析器求各槽位匹配边界的交集，区分唯一或多重共同边界、未知或无效证据及混合状态。无共同边界时，部分应用候选要求所有槽位匹配同一对相邻边界之一，并同时存在仅匹配前态和仅匹配后态的证据。候选事务索引从零开始，不授权恢复。

The ordered entity evidence snapshot exposes transaction indices, IDs, expected Core revisions, apply states, completion flags and optional harvest mutation proofs from a single journal read. Missing proofs are not evidence of an unchanged Crop. Planting now records a pre-mutation proof of the empty crop address, expected plant material and object IDs, dirt state, fertilizer, paddy cache and seeds-sown statistic before vanilla planting. The proof is validated against the planting event and target slot and retained in history. Physical recovery verification remains pending.

有序实体证据快照从单次日志读取中提供事务索引、ID、Core 预期版本、应用状态、完成标记及可选收获变更证明。缺少证明不代表 Crop 未变化。种植现于原版种植前记录空地块地址、预期植株材料与物品 ID、土壤状态、肥料、水田缓存及种植统计，并与种植事件和目标槽核验后保留于历史。实体恢复核验仍待实现。

The planting entity inspector distinguishes matching empty dirt, unbound crop candidates, authoritative bound crop candidates and unknown/conflicting observations. It rejects missing or ambiguous loaded locations and harvest markers. Candidate observations do not prove creation by the transaction, full crop state, or global seeds-sown consistency; no automatic recovery is enabled.

种植实体检查器区分匹配空地块、未绑定植株候选、权威绑定植株候选及未知或冲突状态，拒绝缺失或歧义地图及收获标记。候选观察不能证明事务创建因果、完整植株状态或全局种植统计一致性；未启用自动恢复。

After successful physical planting and before the applied receipt, Host records the dirt fields, seeds-sown statistic, Crop growth fields and complete Crop ModData with the expected material binding. Missing or rejected after-state evidence cannot authorize a new recovery path. This is a selected-field snapshot, not complete game entity serialization.

实体种植成功后、应用回执之前，Host 记录土壤字段、种植统计、Crop 生长字段及包含预期材料绑定的完整 Crop ModData。缺失或拒绝的后态证明不能授权新恢复路径。这是选定字段快照，并非完整游戏实体序列化。

AfterSnapshotMatches requires authoritative binding and equality of recorded local dirt fields, growth fields and Crop ModData. A recorded after-state that differs from the live snapshot is unknown, not a bound candidate. Global seeds-sown is deliberately excluded from per-tile matching. No recovery authorization follows from this classification alone.

AfterSnapshotMatches 要求权威绑定及已记录局部土壤、生长字段和 Crop ModData 一致。存在后态记录但实体快照不一致时归为未知，而非已绑定候选。全局种植统计不参与单地块匹配。此分类本身不授权恢复。

Historical harvest inspection classifies matching before-state, removal candidate, regrowth after-state, ambiguous equal endpoints or unknown evidence. It requires the transaction's authoritative pre-state material lookup and validates the existing marker, location and maturity evidence. Removal is only a candidate; this read-only interface does not authorize recovery or reconcile multiple markers.

历史收获核验区分匹配前态、移除候选、再生后态、首尾相同的歧义及未知证据。要求对应事务前态的权威材料查询，并核验现有标记、位置及成熟周期证据。移除仅为候选；只读接口不授权恢复，也不协调多个标记。

Per-tile boundary analysis intersects the nearest preceding mutation's after evidence with the nearest following mutation's before evidence. Repeated empty states and intervals between mutations retain all matching boundaries. Missing or conflicting observations cannot establish a boundary; unrecorded natural growth is not inferred. Callers must supply all relevant tile mutations and independently validate their evidence. This is not yet integrated into SaveLoaded.

逐地块边界分析求最近前一变更的后态证据与最近后一变更的前态证据交集，保留重复空地块及变更间隔的全部匹配边界。缺失或冲突观察不能建立边界，不推断未记录的自然生长。调用方必须提供全部相关地块变更并独立核验证据。尚未接入 SaveLoaded。

Historical Core snapshots can be read at or after the exact loaded checkpoint boundary. Later snapshots are journal candidates, checked for save identity, revision and completed intermediate intents; they are not committed authority until independently restored and validated. Earlier snapshots cannot be reconstructed by this interface.

历史 Core 快照可从精确加载检查点边界向后读取。后续快照属于日志候选，核验存档身份、版本及中间事务完成状态；独立恢复和验证之前不属于已提交权威状态。此接口不反推更早快照。

Historical boundary reads use one journal view and publish no snapshot on rejection. The Host can independently restore a selected snapshot through the normal Core restore path and expose only a defensive material lookup, with a separate persisted-boundary flag. Successful candidate restoration is not proof of physical application or recovery authorization. Entity inspector integration remains pending.

历史边界读取使用同一日志视图，拒绝时不返回快照。Host 可通过常规 Core 恢复路径独立恢复选定快照，仅提供防御性材料查询，并单独标记已持久化边界。候选恢复成功不证明实体应用或授权恢复。实体检查器接入仍待完成。


### Joint history evidence collection / 联合历史证据采集

The Host can collect the persisted checkpoint boundary, independently restored Core candidates and inventory history from a single journal read. The joint analyzer intersects these candidates with per-plot crop boundaries and requires validated physical markers. A unique common boundary is diagnostic evidence, not permission to mutate entities or advance the persisted checkpoint. Physical crop collection and recovery dispatch remain pending.

Host 可通过一次日志读取采集已持久化检查点边界、独立恢复的 Core 候选及库存历史。联合分析器将这些候选与各地块 Crop 边界求交，并要求物理标记通过核验。唯一共同边界仅为诊断证据，不代表允许修改实体或推进持久化检查点。实际地块证据采集及恢复调度仍待接入。


### Restricted rollback authorization / 受限回滚授权

A unique joint boundary can produce a provisional rollback authorization only when it equals the persisted checkpoint and an unretained journal suffix exists. The authorization binds the save identity, checkpoint fingerprint, journal fingerprint and boundary. Revalidation repeats the evidence analysis with a caller-supplied fresh inventory snapshot. This is not a durable commit or permission to advance to an unpersisted candidate. Execution and fault-injection validation remain pending.

仅当唯一联合边界等于已持久化检查点且存在待截断日志后缀时，才可生成临时回滚授权。授权绑定存档身份、检查点指纹、日志指纹及边界。复核需要调用方提供新采集的库存快照，并重新执行证据分析。该授权不代表持久化提交，也不允许前滚至未持久化候选。实际执行及故障注入验证仍待完成。


The restricted execution helper now recaptures inventory, rereads the checkpoint, revalidates authorization and rejects all residual physical harvest markers before truncating an unapplied suffix. It does not mutate game entities or advance Core. Negative regression cases cover forged authorization and marker-blocked execution. Successful execution, storage fault injection and load-time dispatch remain unverified.

受限执行辅助入口现已重新采集库存、读取检查点、复核授权，并在截断未应用日志后缀前拒绝所有残留物理收获标记。该入口不修改游戏实体或推进 Core。新增伪造授权与标记阻断执行的负向回归测试；成功执行、存储故障注入及加载时调度仍待验证。


### Save-load dispatch / 存档加载调度

The Host save-load handler now routes multi-intent rollback through joint authorization and fresh checkpoint/inventory capture. It no longer trims a multi-intent suffix solely on inventory projection or falls back to single-intent recovery when joint proof fails. Zero-boundary deletion and nonzero-prefix retention, including injected persistence failures, passed CI before dispatch integration. Dispatch itself requires build verification and comprehensive game acceptance. Unsupported or ambiguous histories remain quarantined.

Host 存档加载入口现将多事务回滚交由联合授权及检查点、库存重新采集流程处理，不再仅凭库存投影截断多事务后缀，也不在联合证明失败后回退至单事务恢复。零边界删除、非零前缀保留及持久化故障注入测试在接入调度前已通过 CI。调度本身仍需构建验证与综合实机验收；不支持或存在歧义的历史继续隔离。
