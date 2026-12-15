# Current Host integration status / 当前 Host 集成状态

> This section supersedes older Host integration notes later in this document. Historical milestones below are retained for traceability and are not the current implementation status.
>
> 本节优先于本文后续较早的 Host 集成记录。后续历史阶段保留用于追溯，不代表当前实现状态。

- Planting, maturity, partial crop removal and the supported single-yield harvest path are code-wired in Host; all remain pending comprehensive in-game acceptance.
- Host multi-output preflight and physical mutation are implemented: one reserved empty player slot per vanilla output item, per-slot quality and unique Core material identity. Outputs are written before the Crop lifecycle change; synchronous failures are compensated in reverse order. SaveLoaded can roll back strict partial output sets with exact pre-intent, unchanged-Crop and item/material/quality/fingerprint evidence. Before writing any in-world Crop marker or mutating a Crop, Host persists the complete Crop before-state, location/tile and regrowth mode in the joint recovery journal. Fully applied harvests can be forward-recovered from the complete after-projection, exact outputs, candidate Core lifecycle and matching physical Crop state using that durable journal proof; the in-world marker is an additional cross-check and can be cleaned after Core commit without losing recovery evidence. Regrowing recovery validates the same Crop identity and target fields; non-regrowing recovery validates the HoeDirt location and removed Crop. Unknown or mismatched states remain quarantined. The bounded journal now reconciles sequential intents at exact save boundaries: it identifies the persisted prefix, verifies the combined inventory projection at that boundary, and discards only the unpersisted tail when no in-world harvest marker remains. The retained prefix is revalidated against the loaded checkpoint and complete inventory projection. Multi-intent forward recovery for mixed physical states and disk-level failure injection remain fail-closed. This is staged recovery, not disk-durability proof. The live entry point remains gated to single-yield.
- Ordinary and flower harvest use recoverable Core/Host transactions. Flower output applies the validated genetic RGB to a real `ColoredObject`. Non-regrowing and regrowing Crop lifecycle semantics are preserved.
- Vanilla ordinary Grab quality/yield calculation is reproduced read-only. Multi-yield is intentionally rejected before mutation because vanilla's first item uses calculated quality while extra debris outputs use default quality.
- Core prepares multiple independently identified output batches in one harvest intent. Host reserves and writes multiple physical output slots with per-output quality and unique Core material identity. Output-first ordering leaves the Crop unchanged during partial output writes. SaveLoaded now has both strict partial-output rollback and marker-proven forward-recovery staging for fully applied single-yield harvest transactions.
- `HostJointRecoveryJournal.InspectCurrentIntentChanges` provides per-slot Before/After/Mixed evidence. `HostPartialHarvestRecoveryPlanner` binds that evidence to the serialized harvest event and inventory plan, requires the exact source Crop and maturity cycle, and refuses non-partial or ambiguous states. `SmapiHarvestPartialOutputRecovery` verifies reconstructed item fingerprints and Core bindings before removal. The generic rollback batch is failure-injectable and can resume after an interrupted reverse-order removal.
- Next: extend recovery beyond clean checkpoint boundaries with operation-specific forward-recovery or rollback proofs for mixed physical states. Add process-interruption tests at journal proof persistence, entity mutation, Core commit, marker cleanup and game checkpoint boundaries. Keep the single-yield gate closed until the complete recovery chain is proven. Special by-products, alternate harvest methods, remaining crop-removal causes and additional crop containers follow as separate guarded scopes.
- Latest verified implementation commit `5c2274f4123f7f487e1fdec87a372da861921ce6`: Core Tests #1423 (push) and #1424 (PR) both passed 320/320; Full Game Build #656 passed, including the independent Host build.
- CI does not establish live SMAPI save durability, process-termination recovery, backup restoration, multiplayer support or in-game acceptance.

- Host 已接入种植、成熟、部分作物移除及受支持的单产量收获路径；均仍待完整实机验收。
- 普通与花朵收获均使用可恢复 Core/Host 事务。花朵产物会将验证后的遗传 RGB 应用到真实 `ColoredObject`。非再生与再生 Crop 生命周期语义均予以保持。
- 已只读复现原版普通 Grab 收获的品质/数量计算。多产量在实体变更前主动拒绝，因为原版首件使用计算品质，额外碎片产物使用默认品质。
- Core 现可在单笔收获意图中准备多个独立材料批次。每个实体槽保留各自数量和原版品质；花色规划会为每个产物绑定并验证精确性状表达。
- Host 多产物预检和实体变更已实现：每件原版产物预留独立玩家空槽，逐槽保留品质及唯一 Core 材料身份；先写入全部产物，最后变更 Crop。SaveLoaded 可通过严格检查点、源 Crop/成熟周期、物品 ID、数量、品质、Core 绑定及实体指纹验证回滚部分写入。Host 在写入游戏内 Crop 标记或修改 Crop 前，会将完整 Crop 前态、地图位置/坐标及再生模式持久化到联合恢复日志。完整应用后的前向恢复验证提交后投影、所有产物、候选 Core 生命周期及与日志证明匹配的 Crop 实体状态；游戏内标记仅作为额外交叉验证，Core 提交后可以清理而不丢失恢复证据。再生恢复验证同一 Crop 身份和目标字段；非再生恢复验证 HoeDirt 位置及 Crop 已移除。未知状态继续隔离。联合日志现可按精确存档边界协调多笔顺序事务：定位已持久化前缀，验证对应联合库存投影，并仅在没有游戏内收获标记时丢弃未持久化尾链；保留前缀须再次通过检查点与完整库存验证。实体混合状态下的多笔事务前向恢复和磁盘级故障注入仍待解决。该机制仍不证明磁盘持久性。最新已验证实现提交 `5c2274f4123f7f487e1fdec87a372da861921ce6`：Core Tests #1423（push）和 #1424（PR）均通过 320/320，Full Game Build #656 通过（含独立 Host 构建）。
- 下一步：扩展干净检查点边界以外的恢复能力，为实体混合状态增加按操作类型限定的前向恢复或回滚证明；为日志证明持久化、实体变更、Core 提交、标记清理和游戏检查点边界增加进程中断测试。完整恢复链验证前继续关闭单产量门禁。特殊副产物、其他收获方式、剩余作物移除原因和更多作物容器随后分别按受控范围接入。
- 最新已验证实现提交 `fd8f5b48269e741cf27e5aa67ffaac24cc6842ef`：Core Tests #1381（push）和 #1382（PR）均通过 318/318；Full Game Build #635 通过，包含独立 Host 构建。此前 Full Game Build #634 暴露新验证器的 SMAPI `ModDataDictionary.Pairs` 类型契约错误，已修复并重新构建通过.
- CI 不代表真实 SMAPI 存档持久性、进程终止恢复、备份恢复、多人联机或实机验收已通过。

---

# Development roadmap

## A — Independent core (implemented, final verification pending)

Genetic contracts and definitions; segregation, reproduction, development, mutation and phenotype; engineering and resource plans; lineage and batch history; persistence, journals, fulfillment, transactions and recovery contracts; multiplayer protocol and synchronization; content registration and scoped API. Production build excludes legacy engine. Core Tests #674 passed on latest PR HEAD `d14eac1`; Core compiled without the legacy implementation and all 197 production tests passed. Full Game Build #219 passed on the same HEAD, including the independent Host build. The phenotype-filtered founder changes are awaiting CI. Three legacy-adapter suites have standalone equivalents in Production/; eight legacy-only suites remain reference-only. New production-local tests are discovered automatically.

## B — SMAPI host (partial implementation; game acceptance pending)

Development host previously built successfully (Full Game Build #87 at c9ca8ef8). Content startup, save checkpoints, read-only bindings and limited growth/flower hooks exist; ordinary field-crop planting is code-wired through the joint transaction path. A first Host maturity path now detects false-to-true vanilla-harvestable transitions in HoeDirt.dayUpdate (including the distinct fullyGrown rule for regrowing crops), assigns a persistent per-Crop cycle, commits MaturityPreparation with deterministic randomness and refreshes genetic flower color. This is code-wired but awaits the final comprehensive in-game integration test. Normal harvest/product inheritance and authoritative inventory writes outside the host player's backpack remain pending. Bound ordinary field crops now also have a partial destructive-tool removal path using PlantRemovalPreparation and the recoverable joint transaction; normal harvest and seasonal cleanup remain pending. Founder bootstrap now has a Core inventory plan and a Host prototype that registers weighted initial founders and binds existing mapped items in place through the joint transaction path. Mapped colored items are conditioned on exact observed RGB through `FlowerFounderSelection`; nonmatching colors are skipped without nearest-color fallback. The bootstrap is now wired to the host player's SaveLoaded and InventoryChanged lifecycle; it does not migrate existing planted crops. The Host now reconciles a pending transaction on save load only when the loaded checkpoint and inventory independently prove the same committed state, or prove the pending tail was not persisted; mixed/unknown states remain quarantined. Recovery-journal file write, replacement and deletion failures plus exact commit/rollback evidence have injectable tests. The production Host executor now uses an injected execution gate; physical slot writes use a reverse-order compensation batch. New tests cover executor uncertainty/exceptions/re-entry/checkpoint mismatch and in-place binding preservation, partial slot application and failed compensation. SMAPI Saving/Saved now routes through a tested lifecycle gate: successful checkpoint staging is required before a Saved callback can release the session; staging failure, missing Saved or repeated Saving remains fail-closed. This validates callback-state behavior only, not the actual SMAPI save pipeline or disk durability. Automatic founder bootstrap remains gated on real save-failure injection and in-game acceptance. Host defines canonical crop-slot addresses and bound-crop observations, wired into read-only crop scanning and the combined player/loaded-crop snapshot. A new planting preflight verifies an existing empty HoeDirt slot, active bound seed, explicit matching species mappings, and revalidates exact seed/soil evidence before future writes. This proves only the empty slot and seed identity, not vanilla plantability; `canPlantThisSeedHere` isn't target-tile evidence because it relies on `Game1.currentLocation` and player position. The future transaction must call `HoeDirt.plant` as the authoritative check and consume the physical seed only on success. Host now has a recoverable `HostPlantingInventoryAdapter` for a joint plan spanning the player seed stack and a field-crop address. It checks the exact journal intent and baseline, invokes a host-supplied physical mutation delegate, then rescans the combined backpack/loaded-crop inventory and requires an exact Core projection before marking the journal applied. `HostJointTransactionExecutor` accepts a transaction-specific adapter factory, so planting can share the existing execution gate and `JointInventoryTransaction` protocol. Six production tests cover intent mismatch, baseline drift, physical failure, projection mismatch and duplicate application. The Host physical delegate now composes vanilla `HoeDirt.plant`, candidate Crop binding and exact seed decrement in a reverse-compensated batch. It validates the two-slot Core projection and protects unrelated Crop ModData during rollback. It is is wired into HostJointTransactionExecutor through a transaction-specific adapter factory. The executor performs a fresh physical-guard scan before mutation and a candidate-state combined-inventory rescan afterward. The Host now patches vanilla `Object.placementAction` for ordinary seeds with explicit seed-role mappings and routes host-player attempts through `SmapiPlantingTransaction` and `HostJointTransactionExecutor.ExecutePlanting`. The intercepted vanilla method returns false so the original placement helper does not decrement the seed again; the joint transaction consumes the exact validated inventory slot. Unsupported host/farmhand/session paths fail closed. This is code-wired input integration; live-game acceptance, failure injection and save/reload tests remain pending. Host canonical crop-slot addresses and bound-individual observations are now included in the production read-only combined player/loaded-crop inventory snapshot. Empty planting slots remain non-material evidence and are checked separately by the planting preflight. A read-only player-inventory discovery pass now identifies mapped unbound candidates after validating existing bindings, rejecting unknown species, missing fingerprints, invalid quantities and duplicate addresses. It does not initialize or bind them. Core exposes idempotent tracked-founder registration in isolated candidate save states (Core Tests #598 passed). Core now creates a validated founder-registration inventory plan, and Host has an explicit transactional bootstrap prototype. It derives stable identities and request-scoped randomness, registers founders in isolated Core candidates, and binds the identity to the existing Item in place. The bootstrap is now invoked from the host player's save-load and inventory-change lifecycle; real save-failure and in-game acceptance remain pending. Conservative cross-session reconciliation now confirms only exact loaded checkpoint plus inventory evidence for commit, or exact before-evidence to discard an unpersisted journal tail; mixed/unknown states are quarantined. Journal filesystem and deterministic commit/rollback evidence tests exist. Host executor and slot rollback now have injected tests; live SMAPI save-failure injection and in-game acceptance remain.

Implement startup registration/content discovery, save lifecycle, stable item/individual binding, host-only random secret and checkpoints, actual inventory validation and durable recovery, authenticated multiplayer transport and scoped API delivery. Verify unload/reconnect/split-screen behavior. No release until real game integration is tested.

## C — Base migration

Migrate existing crop, flower and fungi content and gameplay through the public contracts. Implement genetic color expression, asexual fungi rules, workstations, germplasm bank, research, difficulty, lineage UI and cultivar registration. Reuse vanilla/Content Patcher assets where appropriate; keep gameplay outside Core.

## D — Alpha integration and release gate

Run real game and multiplayer tests, fault recovery, performance and content pack examples; review public API and documentation; user approves final integration and merge. Preview saves need not be compatible with the new Alpha. Future stable version requires explicit compatibility policy. Experimental features beyond Base scope remain separate.

# 开发计划

## A — 独立核心（已有实现，待最终验证）

遗传契约与定义、分离、生殖、发育、突变与性状、工程及资源计划、家系及批次历史、持久化、日志、兑现、事务及恢复契约、联机协议与同步、内容注册及受限 API。生产构建默认排除旧引擎。最新已验证 PR HEAD `d14eac1` 的 Core Tests #675 已通过；Core 在不引用旧版实现的情况下完成编译，197 项生产测试全部通过。同一 HEAD 的 Full Game Build #219 也已通过，包含独立 Host 构建。当前代码已通过 Core Tests 与独立 Host 构建；自动始祖登记仍待真实保存故障及实机验收。三个旧适配器测试已在 Production/ 建立新版等价测试；八个纯旧版测试仍保留参考。新增生产目录测试自动发现。

## B — SMAPI 宿主（部分实现，待实机验收）

开发宿主此前构建通过（c9ca8ef8 的 Full Game Build #87）。已有内容启动、存档检查点、只读绑定和有限生长/花色 Hook；普通田间作物种植已通过联合事务路径接入代码。Host 现新增首版成熟路径：在 HoeDirt.dayUpdate 中按照原版 fullyGrown 规则检测从未成熟到可收获阶段的转换，为每个 Crop 分配持久化周期，使用确定性随机源提交 MaturityPreparation，并刷新遗传花色。该路径已接入代码，仍待最终综合实机集成测试。普通收获/产物遗传继承及主玩家背包以外的权威库存写入仍待开发。普通田间作物种植现已通过联合事务路径接入代码。已绑定普通田间作物的部分工具破坏路径也已通过 PlantRemovalPreparation 和可恢复联合事务接入；普通收获与季节清理仍待开发。始祖登记现已有 Core 库存计划和 Host 原型，可按初始群体权重登记始祖，并通过联合事务原位绑定已有映射物品。`CreateTrackedFounder` 支持可信候选筛选器。显式 Host 原型读取已映射 `ColoredObject` 的实际 RGB，通过 `FlowerFounderSelection` 按表达花色精确约束初始群体抽样；无匹配时跳过。该入口已接入主机玩家存档/背包事件，但不迁移已经种植的成熟植株。带颜色的已映射物品现通过 `FlowerFounderSelection` 按实际 RGB 精确筛选；颜色不匹配时跳过，不使用最近颜色回退。该入口已接入受控事件，也不迁移已种植的成熟植株。Host 现可在存档加载时，仅当加载的检查点与库存分别证明同一提交后状态，或证明待处理日志尾项未持久化时协调事务；混合/未知状态进入隔离。恢复日志文件写入、替换、删除失败及精确提交/回滚证据现已具备注入测试。生产 Host 执行器现使用注入式执行门禁，实体槽位写入使用逆序补偿批次。新增测试覆盖执行器不确定状态/异常/重入/检查点不匹配，以及原位绑定保留、部分槽位应用和补偿失败。SMAPI Saving/Saved 现经过已测试的生命周期门禁：必须成功暂存检查点，Saved 才能解除会话冻结；暂存失败、Saved 缺失或重复 Saving 均保持 fail-closed。这仅验证回调状态行为，不代表真实 SMAPI 保存流程或磁盘持久性已验证。自动始祖登记仍受真实保存失败注入及实机验收门禁限制。Host 现定义规范植株槽位地址及已绑定作物观察，并已接入只读作物扫描和玩家/已加载植株联合快照。新增种植预检可验证真实存在的空 HoeDirt 槽、活跃已绑定种子、显式匹配的物种映射，并在未来写入前重新验证种子/土壤精确证据。该预检只证明空槽和种子身份，不证明原版种植资格；`canPlantThisSeedHere` 依赖 `Game1.currentLocation` 和玩家位置，不能作为目标瓦片证据。未来事务必须调用 `HoeDirt.plant` 进行权威判定，且仅在成功后消耗实体种子。Host 现新增可恢复的 `HostPlantingInventoryAdapter`，用于跨玩家种子堆叠槽和田间作物地址执行联合计划。它会核对精确恢复日志意图及基线，调用 Host 实体变更委托，再重新扫描玩家背包/已加载作物联合库存；只有与 Core 投影完全一致才标记恢复日志已应用。`HostJointTransactionExecutor` 支持按事务提供适配器工厂，使种植事务可复用现有执行门禁和 `JointInventoryTransaction` 协议。新增 6 项生产测试覆盖意图不匹配、基线漂移、实体变更失败、投影不匹配及重复应用。Host 实体变更委托现已将原版 `HoeDirt.plant`、候选 Crop 绑定和精确种子扣减组合为支持逆序补偿的批次。它会先校验 Core 双槽投影，并在回滚时保护无关 Crop ModData。现已通过按事务提供的适配器工厂接入 HostJointTransactionExecutor。执行器在实体修改前重新核验物理门禁，修改后使用候选 Core 状态重新扫描联合库存。Host 现通过 Harmony 接管具有显式 seed 角色映射的普通种子 `Object.placementAction`，并将主机玩家的操作路由至 `SmapiPlantingTransaction` 和 `HostJointTransactionExecutor.ExecutePlanting`。被接管的原版方法返回 false，避免原版放置辅助流程再次扣减种子；联合事务只扣减精确验证的库存槽位。不支持的 Host/农场工人端/会话路径 fail-closed。这是代码接入，实机验收、故障注入及保存/重新加载测试仍待完成。Host 现已具备调用真实 `HoeDirt.plant`、捕获精确 Crop 并受保护补偿的适配器，以及验证候选 Core 单体并保留其他 ModData 的 Crop 绑定适配器。现由 SmapiPlantingPhysicalMutationFactory 按规定顺序组合：原版创建 Crop、候选 Core 身份绑定、最后精确扣减种子。工厂在实体修改前校验 Core 双槽投影，并使用逆序补偿。它尚未由实际玩法入口或生产联合事务执行器调用，实际种植仍未启用。Host 现定义基于地图唯一名称和瓦片坐标的规范植株槽位地址，并提供严格解析及已绑定个体观察构造；这些观察现已纳入生产只读玩家/已加载植株联合库存快照。空种植槽属于非材料证据，由种植预检单独验证。玩家库存现可在验证既有绑定后只读发现已映射的未绑定候选，并拒绝未知物种、缺少实体指纹、无效数量及重复槽位；不会初始化或绑定材料。Core 已提供候选存档状态中的幂等始祖登记（Core Tests #598 已通过）。Core 现可生成经过验证的始祖登记库存计划；Host 已有显式联合事务接入原型。它派生稳定身份与请求级随机源，在隔离 Core 候选状态中登记始祖，并原位绑定原始 Item。该服务暂不自动调用。跨会话保守协调现已实现：仅在加载的检查点与库存证据精确匹配提交后状态时确认提交，或在精确匹配提交前状态时丢弃未持久化日志尾项；混合/未知状态进入隔离。恢复日志文件系统及确定性提交/回滚证据测试已具备；Host 执行门禁与槽位回滚现已具备注入测试；真实 SMAPI 保存失败注入及实机验收仍待完成。

实现启动注册与内容发现、存档生命周期、稳定物品/个体绑定、主机随机密钥与检查点、真实库存验证与持久恢复、联机身份认证和传输、受限 API 发放。验证卸载、重连及分屏。实际游戏集成测试前不发布。

## C — Base 迁移

通过公共契约迁移现有作物、花卉、菌类及玩法。实现遗传花色、菌类无性繁殖规则、工作台、种质库、科研、难度、家系界面及品系登记。适当复用原版和 Content Patcher 资产，玩法不进入 Core。

## D — Alpha 集成及发布门槛

实际游戏与联机测试、故障恢复、性能及内容包示例，审核公共 API 和文档，由用户最终确认集成及合并。新 Alpha 不要求兼容预览存档；未来稳定版须明确兼容策略。超出 Base 范围的实验功能独立维护。

## Current Host transaction gate / 当前 Host 事务门禁

Save-bound sessions reject new joint transactions during checkpoint staging and after uncertain transaction or staging failure. This is a defensive implementation, not completion of the transaction loop. Cross-session reconciliation now confirms only exact loaded-save checkpoint plus inventory evidence for commit, or exact pre-transaction evidence to discard an unpersisted journal tail; mixed/unknown states are quarantined. The production Host executor now routes through a testable execution gate, and physical slot mutations through a reverse-order compensation batch; injected tests cover uncertainty, exceptions, re-entry, checkpoint mismatch, in-place binding and compensation failure. Live SMAPI save-failure injection and in-game acceptance remain pending; the ordinary field-crop planting input hook is now code-wired. The journal file-system boundary has injected write/replace/delete failures and a physical reopen test. On PR HEAD `58f4f86`, Core Tests #778 passed all 249 production tests and Full Game Build #315 passed, including the independent Host build. The crop-slot scanner contributes bound crops to the production read-only joint inventory snapshot. The physical planting delegate now calls `HoeDirt.plant`, binds the exact Crop, and consumes the exact seed slot under reverse compensation; a Harmony input hook routes mapped ordinary seeds through the joint transaction and suppresses vanilla's independent decrement. Real SMAPI save-failure injection and in-game acceptance remain pending.

存档会话在检查点暂存期间及事务不确定或暂存失败后拒绝新联合事务。这属于防御性实现，不是事务闭环完成。跨会话协调现已实现：仅在加载存档的检查点与库存证据精确匹配提交后状态时确认提交，或在精确匹配事务前状态时丢弃未持久化日志尾项；混合/未知状态进入隔离。生产 Host 执行器现经过可测试执行门禁，实体槽位变更现经过逆序补偿批次；注入测试覆盖不确定状态、异常、重入、检查点不匹配、原位绑定及补偿失败。真实 SMAPI 保存失败注入及实机验收仍待完成；普通田间作物种植输入钩子现已接入代码。恢复日志文件系统边界已具备写入/替换/删除故障注入和真实文件重新打开测试。当前 PR HEAD `58f4f86` 的 Core Tests #778 已通过全部 249 项生产测试，Full Game Build #315 也已通过，包含独立 Host 构建。植株槽位扫描现已将已绑定作物纳入生产只读联合库存快照。种植实体委托现会调用 `HoeDirt.plant`、绑定精确 Crop，并在逆序补偿保护下扣减精确种子槽；Harmony 输入钩子将映射普通种子接入联合事务，并阻止原版独立扣种子。真实 SMAPI 保存失败注入及实机验收仍待完成。


## Host destructive crop removal / Host 破坏性植株移除

The Host now intercepts selected destructive HoeDirt tool-action paths for mapped, bound ordinary field crops. It validates the exact loaded location, HoeDirt/Crop references, Core material and combined inventory snapshot, then commits the lifecycle transition and physical crop-slot removal through the recoverable joint transaction. Vanilla crop destruction is suppressed when the managed transaction is rejected or uncertain. This currently covers heavy-hitter destruction, non-50 null-tool damage removal and scythe cleanup of already-dead crops. Direct vanilla destroyCrop calls require an exact in-transaction authorization; vanilla Crop.harvest is blocked for all bound crops until harvest/product inheritance is transactional, and seasonal day-update removals are blocked rather than orphaning Core records. Giant crops, garden pots, fruit trees, farmhand actions and external mods that directly clear crop references remain pending. Final live-game acceptance is consolidated into the comprehensive integration test; no separate manual in-game test phase is planned.

Host 现已拦截部分针对已映射、已绑定普通田间作物的破坏性 HoeDirt 工具动作。它核验精确已加载地图、HoeDirt/Crop 引用、Core 材料及联合库存快照，再通过可恢复联合事务提交生命周期转换和物理作物槽移除。受管理事务被拒绝或结果不确定时，会阻止原版继续破坏。目前覆盖重击工具破坏、非 50 伤害值的空工具移除，以及镰刀清理已死亡作物。未携带精确事务授权的原版 destroyCrop 会被阻止；收获/产物联合事务接入前，所有已绑定作物的原版 Crop.harvest 均被阻止；季节日更新中的移除也会被拦截，避免 Core 记录成为孤儿。巨型作物、花盆、果树、农场工人操作和其他模组直接清空 Crop 引用仍待处理。实机验收统一纳入最终综合集成测试，不单独安排实机测试阶段。

## Host crop-slot observation / Host 田间植株观察

Host has a read-only scanner for ordinary HoeDirt crops in loaded locations. Each crop is represented as one individual observation at a canonical location/tile address, and bound crops are included in the production combined player/loaded-crop inventory snapshot. Species identity requires an explicit plant-role mapping. A planting preflight verifies an existing empty HoeDirt slot on the player's current loaded location, an active bound seed, matching seed/plant mappings, and exact seed/soil evidence. The production physical delegate now calls target `HoeDirt.plant`, binds the exact Crop and consumes the exact seed slot under reverse compensation. A Harmony input hook routes mapped ordinary seeds through the recoverable joint transaction and suppresses vanilla's second decrement. Production tests cover the pure evidence and input-routing policies, not live SMAPI map/input behavior. Unloaded building interiors, maturity and harvest remain out of scope.

Host 现提供普通 HoeDirt 作物的只读扫描器，扫描已加载地图。每株作物按规范地图/瓦片地址表示为一个单体观察，已绑定作物现已纳入生产级玩家/已加载作物联合库存快照。物种身份要求显式植株角色映射。种植预检验证玩家当前已加载地图中的空 HoeDirt 槽、活跃已绑定种子、匹配的种子/植株映射及精确种子/土壤证据；生产实体委托调用目标 `HoeDirt.plant`、绑定精确 Crop 并扣减精确种子槽，失败时逆序补偿。Harmony 输入钩子现将映射种子接入可恢复联合事务，并阻止原版重复扣种子。生产测试覆盖纯证据与输入路由策略，不代表真实 SMAPI 地图/输入行为已验证。未加载建筑内部、成熟及收获仍不在范围内。


## Latest Host inventory milestone / 最新 Host 库存阶段

The production Host inventory adapter now reads one combined snapshot containing the main player's backpack and ordinary HoeDirt crops from Game1.locations plus the player's current location. Existing player-slot transactions re-read this combined snapshot, so bound crop material identities participate in duplicate-ID and lifecycle consistency checks even when the current plan only changes backpack slots. The physical write preparation remains strictly backpack-only: any plan targeting a crop address is rejected. Empty HoeDirt tiles are not material observations, unloaded locations and non-player containers are not covered, and the scan is not a world-wide ownership proof. This is read-side integration, not planting/removal/harvest write support.

生产 Host 库存适配器现读取统一快照，包含主玩家背包，以及 Game1.locations 和玩家当前地图中的普通 HoeDirt 作物。现有玩家槽位事务在写入前重新读取该联合快照，因此即使当前计划只修改背包，已绑定田间植株的材料身份也会参与重复 ID 和生命周期一致性校验。实体写入准备仍严格限制为玩家背包：任何指向田间植株地址的计划都会被拒绝。空 HoeDirt 瓦片不作为材料观察对象，未加载地图及非玩家容器不在覆盖范围内，该扫描也不能证明全世界所有权。这是读取侧集成，不代表种植/移除/收获写入已经支持。


## Latest planting preflight / 最新种植预检阶段

Host planting preflight now proves a real, loaded, empty HoeDirt slot instead of treating an absent inventory address as proof of an available tile. It verifies an active bound individual seed, explicit seed/plant mappings to the same species, seed identity, exact player-item fingerprint/quantity, and soil state/fertilizer/ModData. The proof is revalidated against the same live HoeDirt instance immediately before mutation. The production delegate calls target `HoeDirt.plant`, binds the exact new Crop, and consumes the exact seed slot under reverse compensation. The input hook routes mapped ordinary seeds through the recoverable joint transaction and suppresses vanilla's independent decrement. Production tests cover malformed evidence, stale-proof changes and pure input-routing policy; live SMAPI input/map behavior remains to be tested.

Host 种植预检现会证明真实、已加载且为空的 HoeDirt 槽位，而不是把库存地址缺失直接视为瓦片可用。它验证活跃且已绑定的单体种子、指向同一物种的显式种子/植株映射、种子身份、玩家物品指纹/数量，以及土壤状态/肥料/ModData。实体修改前，证明会针对同一个实时 HoeDirt 实例重新验证。生产实体委托现会调用目标 `HoeDirt.plant`、绑定精确的新 Crop，并在逆序补偿保护下扣减精确种子槽。输入钩子将映射普通种子路由至可恢复联合事务，并阻止原版独立扣减。生产测试覆盖无效证据、过期证明变化及纯输入路由策略；真实 SMAPI 输入/地图行为仍待实机测试。


## Crop identity binding / 作物遗传身份绑定

The Host crop binding adapter writes only a reference to a candidate Core individual into the exact newly created Crop's ModData. It verifies the live location/tile/Crop reference, resolved seed ID, explicit plant-role species mapping, original ModData snapshot and candidate lifecycle record (active, quantity one, individual kind, matching species). The rollback handle removes only the binding it created and only while the same Crop and every unrelated ModData entry remain unchanged. The adapter is wired into the physical planting batch and recoverable joint transaction; the player input hook now routes explicitly mapped ordinary seeds through this path. Live-game acceptance remains pending.

Host 作物绑定适配器仅向刚创建的精确 Crop 的 ModData 写入候选 Core 单体身份引用。写入前核验实时地图/瓦片/Crop 引用、解析后的种子 ID、显式植株物种映射、原始 ModData 快照及候选生命周期记录（活跃、数量为一、单体类型、物种匹配）。回滚句柄仅在同一 Crop 仍位于原地且所有其他 ModData 条目均未变化时，移除本次创建的绑定。该适配器现已接入实体种植批次及可恢复联合事务；玩家输入钩子已将明确映射的普通种子路由至该路径。实机验收仍待完成。

## Current integration gate (2026-12-15)

The live Host planting path is code-wired for mapped ordinary seeds, but is not yet accepted in a local game. The current development focus is save/reload recovery parity: planting changes both a player seed slot and a field-crop slot, so recovery must inspect the same combined inventory projection used by the transaction.

Recovery first needed parity between the planting transaction's combined inventory projection and the SaveLoaded evidence scan. Host now scans the main-player backpack plus bound ordinary HoeDirt crops in loaded locations. Canonical crop addresses are accepted only when the location is loaded and the tile remains HoeDirt.

A second false-empty case was then identified: the genetic scanner intentionally omits unbound physical items and crops from the genetic inventory snapshot. Merely checking that the player slot or HoeDirt tile exists could therefore mistake an occupied-but-unbound entity for an empty slot. That could falsely confirm a rollback after Crop creation but failed binding, or falsely confirm seed consumption when an unbound item occupied the player slot. Host now validates physical occupancy, binding presence and snapshot observation together for every affected address. Empty slots must be physically empty and absent from the snapshot; occupied slots must have a binding and appear in the snapshot. Any mismatch is invalid evidence and remains quarantined.

Production tests cover the occupancy policy's valid empty/bound states and reject unbound, missing-observation and contradictory states. A journal-level regression now proves that an unbound physical Crop occupying the target tile cannot be used to confirm rollback of an empty crop slot; the recovery journal remains preserved. Existing planting adapter tests still prove that physical mutation exceptions and journal Applied-transition failures cannot replay planting after adapter recreation.

Validation:
- Core Tests #903 passed on pre-recovery-fix HEAD `06403e692a4aec073e276ec070064935911e4e26`.
- Core Tests #896 passed 267/267 production tests on code commit `eda66c7b2da47b82f71bb5f133a00b5bd295d81d`.
- Core Tests #1021 passed 279/279 production tests on current branch HEAD `89b5da819bb82bd6ba29dd52e96574048341b041`.
- Full Game Build #438 passed the independent Host build on that same HEAD.
- The maturity code, including the vanilla harvestability predicate correction, passed Core Tests #1015 (279/279) and Full Game Build #435 on code HEAD `943183fd7da91d009addda7eedd389573b0deab7`.
- No real SMAPI save-failure, process-termination, backup-restore or local gameplay acceptance has been performed.

Next:
1. Implement normal harvest/product inheritance as a recoverable transaction; retain the bound-crop harvest guard until this path is ready.
2. Make harvest the authoritative boundary for regrowth cycle advancement, and cover non-regrowing crop termination.
3. Complete remaining crop-removal causes and lifecycle consistency for supported crop containers.
4. Run one comprehensive in-game integration test after the lifecycle implementation is complete; do not split it into separate manual test phases.

The Host maturity path is code-wired but not yet accepted in-game. No new standalone unit-test suite was added during the crop-removal/maturity integration phases; existing CI production checks continue to run. Founder bootstrap, planting, partial destruction and maturity are code-wired but remain unaccepted in a real game. Vanilla harvest of bound crops is temporarily blocked until harvest inheritance is transactional. User approval is still required for master merge and release.

## 当前集成门禁（2026-12-15）

Host 普通种子种植路径已接入代码，但尚未通过本地游戏验收。当前重点转向保存/重新加载恢复证据的一致性：种植事务同时修改玩家种子槽和田间作物槽，因此恢复时必须检查与事务执行阶段相同范围的联合库存投影。

恢复流程首先需要统一种植事务与 SaveLoaded 的联合库存范围。Host 现扫描主玩家背包及已加载地图中的已绑定普通 HoeDirt 作物。规范作物地址只有在地图已加载且目标瓦片仍为 HoeDirt 时才有效。

随后又发现一种“假空槽”风险：遗传库存扫描器有意忽略未绑定的实体物品和作物。因此，仅检查玩家槽位或 HoeDirt 瓦片是否存在，可能把物理上非空但未绑定的实体误判为空槽。这可能在 Crop 已创建但绑定失败后错误确认回滚，也可能在玩家槽位仍有未绑定物品时错误确认种子已消耗。Host 现对每个受影响地址同时核验物理占用、绑定是否存在及联合快照是否观察到该实体。空槽必须物理为空且不出现在快照中；非空槽必须具有绑定并出现在快照中。任何不一致均属于无效证据，继续隔离。

新增生产测试覆盖有效空槽/已绑定实体状态，并拒绝未绑定、缺失观察及相互矛盾的证据。另新增日志级回归测试，证明目标瓦片上存在未绑定 Crop 时，不能将其作为空作物槽来确认回滚；恢复日志必须保留。既有种植适配器测试仍验证实体修改异常和恢复日志 Applied 转换失败后，适配器重建不得重复种植。

验证状态：
- Core Tests #903 在恢复修复前的 HEAD `06403e692a4aec073e276ec070064935911e4e26` 通过。
- Core Tests #896 在代码提交 `eda66c7b2da47b82f71bb5f133a00b5bd295d81d` 通过全部 267 项生产测试。
- Core Tests #1021 在当前分支 HEAD `89b5da819bb82bd6ba29dd52e96574048341b041` 通过全部 279/279 项生产测试。
- Full Game Build #438 在同一 HEAD 上通过独立 Host 构建。
- 包含原版可收获条件修正的成熟代码，已在代码 HEAD `943183fd7da91d009addda7eedd389573b0deab7` 通过 Core Tests #1015（279/279）及 Full Game Build #435。
- 尚未执行真实 SMAPI 保存失败、进程终止、备份恢复或本地游戏验收。

下一步：
1. 将普通收获/产物遗传继承实现为可恢复事务；新路径就绪前继续保留已绑定作物的收获保护。
2. 以收获作为再生周期递增的权威边界，并覆盖非再生作物的生命周期终止。
3. 补齐剩余植株移除原因及受支持作物容器的生命周期一致性。
4. 生命周期实现完成后，只进行一次综合实机集成测试，不拆分为多个独立实机测试阶段。

Host 成熟路径已接入代码，但尚未通过实机验收。植株移除和成熟接入阶段均未新增独立单元测试套件；现有 CI 生产检查仍照常运行。始祖初始化、种植、部分破坏及成熟路径均已接入代码，但尚未通过实机验收。收获遗传继承事务完成前，已绑定作物的原版收获会被临时阻止。合并 master 和正式发布仍由用户决定。


## Harvest integration research / 收获接入研究（2026-12-15）

The vanilla 1.6 call chain has been verified against the decompiled game source. Player Grab harvest starts at HoeDirt.performUseAction: it calls Crop.harvest; only a true result causes HoeDirt to call destroyCrop. Crop.harvest creates/adds output before returning. Non-regrowing crops return true; regrowing crops update fullyGrown/dayOfCurrentPhase and return false. This means a postfix cannot provide an atomic boundary: output may already exist before Core lifecycle state is committed. The Host must own a supported Crop.harvest prefix route and preserve the original bool contract.

A safe first route is limited to main-player ordinary field HoeDirt + HarvestMethod.Grab, with no Junimo, forced scythe, forage/wild-seed, special byproduct, garden-pot or giant-crop path. The exact output must be placed in a proven empty player slot and bound to a new Core harvest batch. Non-regrowing harvest removes the exact Crop and consumes its Core individual; regrowing harvest retains the same plant identity and advances its vanilla regrowth state.

A critical recovery gap was identified for regrowing crops: the current combined inventory snapshot records the same Crop identity before and after regrowth, so inventory-only recovery cannot prove the Crop's regrowth countdown changed. The physical transaction therefore needs a versioned Crop.modData harvest-cycle marker written before output insertion, and SaveLoaded recovery must validate that marker (and regrowth fields) before confirming commit; marker-present/output-missing must remain quarantined, not be mistaken for rollback. The existing bound-Crop harvest guard remains enabled.

No harvest Host route is enabled yet; the existing bound-Crop harvest guard remains active. Detailed call-chain, supported-scope and recovery-boundary findings are recorded in Host/Docs/HARVEST.md. A read-only Host preflight now validates the exact field Crop, active plant binding, mapped harvest object, maturity cycle, vanilla Grab route and a reserved empty player output slot; the proof can be revalidated before writes. Core Tests #1045 passed 295/295 production tests and Full Game Build #450 passed the independent Host build on code HEAD 8d087de34320ba1cba8febdc658e8e6e7c52d040. The preflight also requires the exact plant to appear in the joint inventory scan and the reserved output slot to be absent. Next: implement the recoverable physical adapter and failure-injection tests, then wire the supported Crop.harvest prefix. Only after that can bound-crop harvest be opened.

原版 1.6 调用链已根据反编译源码核实。玩家 Grab 收获从 HoeDirt.performUseAction 开始：它调用 Crop.harvest；只有返回 true 才会由 HoeDirt 调用 destroyCrop。Crop.harvest 在返回前就会创建/添加产物。非再生作物返回 true；再生作物修改 fullyGrown/dayOfCurrentPhase 后返回 false。因此后置钩子无法提供原子边界：Core 生命周期状态提交前，产物可能已经生成。Host 必须接管受支持的 Crop.harvest 前置路径，并保持原版布尔返回契约。

首条安全路径限定为主机玩家普通田间 HoeDirt + HarvestMethod.Grab，不包括 Junimo、强制镰刀、采集/野生种子、特殊副产物、花盆或巨型作物路径。精确产物必须放入已证明为空的玩家槽位，并绑定到新的 Core 收获批次。非再生收获移除精确 Crop 并消耗其 Core 单体；再生收获保留同一植株身份并推进原版再生状态。

发现一个关键恢复缺口：当前联合库存快照在再生前后记录的 Crop 身份相同，因此仅靠库存无法证明 Crop 的再生倒计时确实发生变化。实体事务必须先向 Crop.modData 写入带版本的收获周期标记，再插入产物；SaveLoaded 恢复必须验证该标记（及再生字段）后才能确认提交。标记存在但产物缺失时必须继续隔离，不能误判为回滚。已绑定 Crop 的收获保护继续保持启用。

当前尚未启用 Host 收获入口；已绑定 Crop 的收获保护仍保持启用。详细调用链、支持范围和恢复边界已记录在 Host/Docs/HARVEST.md。Host 现已实现只读预检，验证精确田间 Crop、活跃植株绑定、收获物映射、成熟周期、原版 Grab 路径及预留的空玩家输出槽，并支持写入前重新验证。代码 HEAD 8d087de34320ba1cba8febdc658e8e6e7c52d040 的 Core Tests #1045 通过全部 295/295 项生产测试，Full Game Build #450 通过独立 Host 构建。预检还要求精确植株必须出现在联合库存扫描中，预留输出槽必须不出现在扫描中。下一步：实现可恢复实体适配器及故障注入测试，然后接入受支持的 Crop.harvest 前置钩子。完成这些工作前，不开放已绑定作物收获。
