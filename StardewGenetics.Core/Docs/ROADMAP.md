# Development roadmap

## A — Independent core (implemented, final verification pending)

Genetic contracts and definitions; segregation, reproduction, development, mutation and phenotype; engineering and resource plans; lineage and batch history; persistence, journals, fulfillment, transactions and recovery contracts; multiplayer protocol and synchronization; content registration and scoped API. Production build excludes legacy engine. Core Tests #674 passed on latest PR HEAD `d14eac1`; Core compiled without the legacy implementation and all 197 production tests passed. Full Game Build #219 passed on the same HEAD, including the independent Host build. The phenotype-filtered founder changes are awaiting CI. Three legacy-adapter suites have standalone equivalents in Production/; eight legacy-only suites remain reference-only. New production-local tests are discovered automatically.

## B — SMAPI host (partial implementation; game acceptance pending)

Development host previously built successfully (Full Game Build #87 at c9ca8ef8). Content startup, save checkpoints, read-only bindings and limited growth/flower hooks exist; authoritative physical inventory writes and planting/harvest transactions remain pending. Founder bootstrap now has a Core inventory plan and a Host prototype that registers weighted initial founders and binds existing mapped items in place through the joint transaction path. Mapped colored items are conditioned on exact observed RGB through `FlowerFounderSelection`; nonmatching colors are skipped without nearest-color fallback. This path remains dormant and does not migrate existing planted crops. The Host now reconciles a pending transaction on save load only when the loaded checkpoint and inventory independently prove the same committed state, or prove the pending tail was not persisted; mixed/unknown states remain quarantined. Recovery-journal file write, replacement and deletion failures plus exact commit/rollback evidence have injectable tests. The production Host executor now uses an injected execution gate; physical slot writes use a reverse-order compensation batch. New tests cover executor uncertainty/exceptions/re-entry/checkpoint mismatch and in-place binding preservation, partial slot application and failed compensation. SMAPI Saving/Saved now routes through a tested lifecycle gate: successful checkpoint staging is required before a Saved callback can release the session; staging failure, missing Saved or repeated Saving remains fail-closed. This validates callback-state behavior only, not the actual SMAPI save pipeline or disk durability. Automatic founder bootstrap remains gated on real save-failure injection and in-game acceptance. Host defines canonical crop-slot addresses and bound-crop observations, wired into read-only crop scanning and the combined player/loaded-crop snapshot. A new planting preflight verifies an existing empty HoeDirt slot, active bound seed, explicit matching species mappings, and revalidates exact seed/soil evidence before future writes. This proves only the empty slot and seed identity, not vanilla plantability; `canPlantThisSeedHere` isn't target-tile evidence because it relies on `Game1.currentLocation` and player position. The future transaction must call `HoeDirt.plant` as the authoritative check and consume the physical seed only on success. Actual Crop creation, physical seed consumption, crop binding, and recoverable planting transaction remain pending. Host canonical crop-slot addresses and bound-individual observations are now included in the production read-only combined player/loaded-crop inventory snapshot. Empty planting slots remain non-material evidence and are checked separately by the planting preflight. A read-only player-inventory discovery pass now identifies mapped unbound candidates after validating existing bindings, rejecting unknown species, missing fingerprints, invalid quantities and duplicate addresses. It does not initialize or bind them. Core exposes idempotent tracked-founder registration in isolated candidate save states (Core Tests #598 passed). Core now creates a validated founder-registration inventory plan, and Host has an explicit transactional bootstrap prototype. It derives stable identities and request-scoped randomness, registers founders in isolated Core candidates, and binds the identity to the existing Item in place. The service is deliberately not called automatically. Conservative cross-session reconciliation now confirms only exact loaded checkpoint plus inventory evidence for commit, or exact before-evidence to discard an unpersisted journal tail; mixed/unknown states are quarantined. Journal filesystem and deterministic commit/rollback evidence tests exist. Host executor and slot rollback now have injected tests; live SMAPI save-failure injection and in-game acceptance remain.

Implement startup registration/content discovery, save lifecycle, stable item/individual binding, host-only random secret and checkpoints, actual inventory validation and durable recovery, authenticated multiplayer transport and scoped API delivery. Verify unload/reconnect/split-screen behavior. No release until real game integration is tested.

## C — Base migration

Migrate existing crop, flower and fungi content and gameplay through the public contracts. Implement genetic color expression, asexual fungi rules, workstations, germplasm bank, research, difficulty, lineage UI and cultivar registration. Reuse vanilla/Content Patcher assets where appropriate; keep gameplay outside Core.

## D — Alpha integration and release gate

Run real game and multiplayer tests, fault recovery, performance and content pack examples; review public API and documentation; user approves final integration and merge. Preview saves need not be compatible with the new Alpha. Future stable version requires explicit compatibility policy. Experimental features beyond Base scope remain separate.

# 开发计划

## A — 独立核心（已有实现，待最终验证）

遗传契约与定义、分离、生殖、发育、突变与性状、工程及资源计划、家系及批次历史、持久化、日志、兑现、事务及恢复契约、联机协议与同步、内容注册及受限 API。生产构建默认排除旧引擎。最新已验证 PR HEAD `d14eac1` 的 Core Tests #675 已通过；Core 在不引用旧版实现的情况下完成编译，197 项生产测试全部通过。同一 HEAD 的 Full Game Build #219 也已通过，包含独立 Host 构建。本轮花色约束始祖登记修改仍待 CI 验证。三个旧适配器测试已在 Production/ 建立新版等价测试；八个纯旧版测试仍保留参考。新增生产目录测试自动发现。

## B — SMAPI 宿主（部分实现，待实机验收）

开发宿主此前构建通过（c9ca8ef8 的 Full Game Build #87）。已有内容启动、存档检查点、只读绑定和有限生长/花色 Hook；权威库存写入与种植收获事务仍待接入。始祖登记现已有 Core 库存计划和 Host 原型，可按初始群体权重登记始祖，并通过联合事务原位绑定已有映射物品。`CreateTrackedFounder` 支持可信候选筛选器。显式 Host 原型读取已映射 `ColoredObject` 的实际 RGB，通过 `FlowerFounderSelection` 按表达花色精确约束初始群体抽样；无匹配时跳过。该入口仍保持休眠，不迁移已经种植的成熟植株。带颜色的已映射物品现通过 `FlowerFounderSelection` 按实际 RGB 精确筛选；颜色不匹配时跳过，不使用最近颜色回退。该入口仍保持休眠，也不迁移已种植的成熟植株。Host 现可在存档加载时，仅当加载的检查点与库存分别证明同一提交后状态，或证明待处理日志尾项未持久化时协调事务；混合/未知状态进入隔离。恢复日志文件写入、替换、删除失败及精确提交/回滚证据现已具备注入测试。生产 Host 执行器现使用注入式执行门禁，实体槽位写入使用逆序补偿批次。新增测试覆盖执行器不确定状态/异常/重入/检查点不匹配，以及原位绑定保留、部分槽位应用和补偿失败。SMAPI Saving/Saved 现经过已测试的生命周期门禁：必须成功暂存检查点，Saved 才能解除会话冻结；暂存失败、Saved 缺失或重复 Saving 均保持 fail-closed。这仅验证回调状态行为，不代表真实 SMAPI 保存流程或磁盘持久性已验证。自动始祖登记仍受真实保存失败注入及实机验收门禁限制。Host 现定义规范植株槽位地址及已绑定作物观察，并已接入只读作物扫描和玩家/已加载植株联合快照。新增种植预检可验证真实存在的空 HoeDirt 槽、活跃已绑定种子、显式匹配的物种映射，并在未来写入前重新验证种子/土壤精确证据。该预检只证明空槽和种子身份，不证明原版种植资格；`canPlantThisSeedHere` 依赖 `Game1.currentLocation` 和玩家位置，不能作为目标瓦片证据。未来事务必须调用 `HoeDirt.plant` 进行权威判定，且仅在成功后消耗实体种子。实际创建 Crop、消耗实体种子、写入作物绑定及可恢复种植事务仍待完成。Host 现定义基于地图唯一名称和瓦片坐标的规范植株槽位地址，并提供严格解析及已绑定个体观察构造；这些观察现已纳入生产只读玩家/已加载植株联合库存快照。空种植槽属于非材料证据，由种植预检单独验证。玩家库存现可在验证既有绑定后只读发现已映射的未绑定候选，并拒绝未知物种、缺少实体指纹、无效数量及重复槽位；不会初始化或绑定材料。Core 已提供候选存档状态中的幂等始祖登记（Core Tests #598 已通过）。Core 现可生成经过验证的始祖登记库存计划；Host 已有显式联合事务接入原型。它派生稳定身份与请求级随机源，在隔离 Core 候选状态中登记始祖，并原位绑定原始 Item。该服务暂不自动调用。跨会话保守协调现已实现：仅在加载的检查点与库存证据精确匹配提交后状态时确认提交，或在精确匹配提交前状态时丢弃未持久化日志尾项；混合/未知状态进入隔离。恢复日志文件系统及确定性提交/回滚证据测试已具备；Host 执行门禁与槽位回滚现已具备注入测试；真实 SMAPI 保存失败注入及实机验收仍待完成。

实现启动注册与内容发现、存档生命周期、稳定物品/个体绑定、主机随机密钥与检查点、真实库存验证与持久恢复、联机身份认证和传输、受限 API 发放。验证卸载、重连及分屏。实际游戏集成测试前不发布。

## C — Base 迁移

通过公共契约迁移现有作物、花卉、菌类及玩法。实现遗传花色、菌类无性繁殖规则、工作台、种质库、科研、难度、家系界面及品系登记。适当复用原版和 Content Patcher 资产，玩法不进入 Core。

## D — Alpha 集成及发布门槛

实际游戏与联机测试、故障恢复、性能及内容包示例，审核公共 API 和文档，由用户最终确认集成及合并。新 Alpha 不要求兼容预览存档；未来稳定版须明确兼容策略。超出 Base 范围的实验功能独立维护。

## Current Host transaction gate / 当前 Host 事务门禁

Save-bound sessions reject new joint transactions during checkpoint staging and after uncertain transaction or staging failure. This is a defensive implementation, not completion of the transaction loop. Cross-session reconciliation now confirms only exact loaded-save checkpoint plus inventory evidence for commit, or exact pre-transaction evidence to discard an unpersisted journal tail; mixed/unknown states are quarantined. The production Host executor now routes through a testable execution gate, and physical slot mutations through a reverse-order compensation batch; injected tests cover uncertainty, exceptions, re-entry, checkpoint mismatch, in-place binding and compensation failure. Live SMAPI save-failure injection and gameplay caller integration remain pending. The journal file-system boundary has injected write/replace/delete failures and a physical reopen test. Core Tests #693 and Full Game Build #237 passed on latest HEAD `8b65b41`: 209 production tests (including 11 new crop-slot identity tests) and the independent Host build both succeeded. The crop-slot scanner now contributes bound crops to the production read-only joint inventory snapshot. The planting preflight validates empty HoeDirt evidence but does not yet create crops or consume seeds. Real SMAPI save-failure injection, physical planting transaction, and in-game acceptance remain pending.

存档会话在检查点暂存期间及事务不确定或暂存失败后拒绝新联合事务。这属于防御性实现，不是事务闭环完成。跨会话协调现已实现：仅在加载存档的检查点与库存证据精确匹配提交后状态时确认提交，或在精确匹配事务前状态时丢弃未持久化日志尾项；混合/未知状态进入隔离。生产 Host 执行器现经过可测试执行门禁，实体槽位变更现经过逆序补偿批次；注入测试覆盖不确定状态、异常、重入、检查点不匹配、原位绑定及补偿失败。真实 SMAPI 保存失败注入及玩法调用接入仍待完成。恢复日志文件系统边界已具备写入/替换/删除故障注入和真实文件重新打开测试。最新 HEAD `8b65b41` 的 Core Tests #693 和 Full Game Build #237 均已通过：209 项生产测试（其中包含 11 项新增植株槽位身份测试）及独立 Host 构建全部成功。植株槽位扫描现已将已绑定作物纳入生产只读联合库存快照。种植预检可验证空 HoeDirt 证据，但尚未创建作物或消耗种子。真实 SMAPI 保存失败注入、实体种植事务及实机验收仍待完成。


## Host crop-slot observation / Host 田间植株观察

Host has a read-only scanner for ordinary HoeDirt crops in loaded locations. Each crop is represented as one individual observation at a canonical location/tile address, and bound crops are included in the production combined player/loaded-crop inventory snapshot. Species identity requires an explicit plant-role mapping. A separate planting preflight verifies an existing empty HoeDirt slot on the player's current loaded location, an active bound seed, matching seed/plant mappings, and exact seed/soil evidence; it revalidates the same live HoeDirt instance before any future mutation. Production tests cover the pure evidence guard, not live SMAPI map traversal. Unloaded building interiors, actual Crop creation, physical seed consumption, crop binding, maturity and harvest remain out of scope.

Host 现提供普通 HoeDirt 作物的只读扫描器，扫描已加载地图。每株作物按规范地图/瓦片地址表示为一个单体观察，已绑定作物现已纳入生产级玩家/已加载作物联合库存快照。物种身份要求显式植株角色映射。独立种植预检会验证玩家当前已加载地图中真实存在的空 HoeDirt 槽、活跃已绑定种子、匹配的种子/植株映射及精确种子/土壤证据；未来实体修改前会重新验证同一个实时 HoeDirt 实例。生产测试覆盖纯证据校验，不代表真实 SMAPI 地图遍历已验证。未加载的建筑内部地图、实际创建 Crop、实体种子消耗、作物绑定、成熟及收获仍未实现。


## Latest Host inventory milestone / 最新 Host 库存阶段

The production Host inventory adapter now reads one combined snapshot containing the main player's backpack and ordinary HoeDirt crops from Game1.locations plus the player's current location. Existing player-slot transactions re-read this combined snapshot, so bound crop material identities participate in duplicate-ID and lifecycle consistency checks even when the current plan only changes backpack slots. The physical write preparation remains strictly backpack-only: any plan targeting a crop address is rejected. Empty HoeDirt tiles are not material observations, unloaded locations and non-player containers are not covered, and the scan is not a world-wide ownership proof. This is read-side integration, not planting/removal/harvest write support.

生产 Host 库存适配器现读取统一快照，包含主玩家背包，以及 Game1.locations 和玩家当前地图中的普通 HoeDirt 作物。现有玩家槽位事务在写入前重新读取该联合快照，因此即使当前计划只修改背包，已绑定田间植株的材料身份也会参与重复 ID 和生命周期一致性校验。实体写入准备仍严格限制为玩家背包：任何指向田间植株地址的计划都会被拒绝。空 HoeDirt 瓦片不作为材料观察对象，未加载地图及非玩家容器不在覆盖范围内，该扫描也不能证明全世界所有权。这是读取侧集成，不代表种植/移除/收获写入已经支持。


## Latest planting preflight / 最新种植预检阶段

Host planting preflight now proves a real, loaded, empty HoeDirt slot instead of treating an absent inventory address as proof of an available tile. It verifies an active bound individual seed, explicit seed/plant mappings to the same species, seed identity, exact player-item fingerprint/quantity, and soil state/fertilizer/ModData. The proof is revalidated against the same live HoeDirt instance immediately before a future mutation. Production tests cover malformed evidence and stale-proof changes. This does not yet call HoeDirt.plant, consume the physical seed, attach the new crop binding, or execute a joint recoverable planting transaction.

Host 种植预检现会证明真实、已加载且为空的 HoeDirt 槽位，而不是把库存地址缺失直接视为瓦片可用。它验证活跃且已绑定的单体种子、指向同一物种的显式种子/植株映射、种子身份、玩家物品指纹/数量，以及土壤状态/肥料/ModData。未来执行实体修改前，证明会针对同一个实时 HoeDirt 实例重新验证。生产测试覆盖无效证据和过期证明变化。当前尚未调用 HoeDirt.plant、消耗实体种子、写入新作物绑定或执行可恢复联合种植事务。
