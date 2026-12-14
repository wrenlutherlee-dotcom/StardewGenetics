# Founder bootstrap / 初始遗传材料登记

## Current implementation

The Core exposes `FounderInventoryPlan.Register` to represent an existing, explicitly species-mapped, unbound physical item as a new genetic inventory entry. `PhysicalInventoryGuard` requires the exact observed address, positive stack quantity and physical fingerprint. Unknown species, generic carriers, already-bound items and unbound items without mappings are not founder candidates.

The Host prototype `SmapiFounderBootstrap.RegisterMappedPlayerItems` performs the following in an isolated candidate save state:

1. Re-scan and validate all existing player-inventory bindings.
2. Discover mapped unbound items and recheck the exact slot, stack and fingerprint.
3. Derive stable material, lineage, event and transaction IDs from the installation secret and physical identity.
4. Derive a request-scoped deterministic random source and select the species initial population. For mapped `ColoredObject` items, first condition the population on the item's exact observed RGB through `FlowerFounderSelection`; items with no exact match are skipped, never assigned a nearest-color genotype.
5. Register the founder, lineage root and lifecycle record in the Core candidate.
6. Prepare an inventory plan and physical guard.
7. Bind the identity into the existing item's ModData in place, preserving the original Item instance, stack, quality, color and other ModData.
8. Verify the resulting inventory against the candidate Core state before the joint transaction commits.

If a binding write fails, the adapter removes only the exact binding it just added and verifies the original physical fingerprint. It never reconstructs or replaces the existing item during founder registration.

Founder discovery is intentionally narrower than generic item discovery: an unbound candidate must be an actual seed object (category `-74`) and have both an `item` mapping and a `seed` mapping for the same Stardew qualified item ID and species. Harvested produce with only an `item`/`harvest` mapping is not promoted to a founder. Generic carriers and conflicting/missing mappings are excluded. The transaction baseline is the combined main-player backpack plus loaded field-crop snapshot, not a backpack-only projection; this keeps the founder transaction consistent with the production adapter's physical re-read.

## Deliberate integration gate

The bootstrap is now invoked after `SaveLoaded` on the next update tick, to initialize already-carried seeds, and after the main player's `InventoryChanged` event, to handle newly added or quantity-changed seed stacks (including shop purchases and picked-up drops). It only observes the host's local player backpack; chests, other players' inventories, farmhand-side inventory events and unloaded containers are not covered. A validation issue pauses further founder registration for the current save session; an uncertain transaction blocks Host writes and requires recovery. The Host still reconciles a pending transaction on a later save load only when the loaded embedded checkpoint and physical inventory independently prove the same committed state, or prove that the pending tail was not persisted. Mixed or unknown states remain quarantined; no physical inventory replay or reversal is attempted. The executor uses an injected execution gate, and slot mutations run through a reverse-order compensation batch. This is code integration plus deterministic Host logic coverage, not proof of every SMAPI crash boundary or game-save durability. In-game acceptance and save-failure testing remain release gates.

Flower-specific founder selection is now wired into this explicit bootstrap prototype: a mapped `ColoredObject` is eligible only when `FlowerFounderSelection` finds an exact RGB match in that species' declared initial population. The selected genotype is then registered through the same isolated Core candidate and joint inventory transaction. Nonmatching colors are skipped; no nearest-color fallback or color-to-genotype guess is allowed. This does not migrate already-planted mature crops.

## 当前实现

Core 新增 `FounderInventoryPlan.Register`，将已有、明确映射物种且尚未绑定的实体物品表示为新的遗传库存条目。`PhysicalInventoryGuard` 要求槽位、堆叠数量和实体指纹完全匹配。未知物种、通用承载物、已绑定物品及缺少映射的普通物品均不能成为始祖候选。

Host 原型 `SmapiFounderBootstrap.RegisterMappedPlayerItems` 在隔离候选存档状态中执行：

1. 重新扫描并验证玩家背包内所有已有绑定。
2. 发现已映射的未绑定物品，并复核槽位、堆叠数量和实体指纹。
3. 使用安装级密钥和实体身份派生稳定的材料、家系、事件及事务 ID。
4. 派生请求级确定性随机源，按物种初始群体权重选择基因型。对于带颜色的 `ColoredObject`，先通过 `FlowerFounderSelection` 按物品实际 RGB 精确筛选物种初始群体；没有精确匹配时跳过，不允许分配最近颜色的基因型。
5. 在 Core 候选状态中登记始祖、家系根节点和材料生命周期记录。
6. 准备库存计划与实体库存保护条件。
7. 直接向原物品 ModData 写入身份，保留原始 Item 实例、堆叠、品质、颜色及其他 ModData。
8. 在联合事务提交前，使用候选 Core 状态重新验证实际库存。

绑定写入失败时，适配器只移除本次精确写入的身份，并验证原实体指纹恢复。始祖登记不会重建或替换已有物品。

始祖发现范围严格小于通用物品发现：未绑定候选必须是真正的种子物品（类别 `-74`），并且同一星露谷限定物品 ID 与物种必须同时具有一致的 `item` 和 `seed` 映射。只有 `item`/`harvest` 映射的收获物不会被提升为始祖。通用承载物以及缺失/冲突映射均会被排除。事务基线使用主玩家背包与已加载田间作物组成的联合快照，而不是仅使用背包快照，以便与生产适配器的实体重新扫描保持一致。

## 有意保留的接入门禁

始祖登记现会在 `SaveLoaded` 后的下一次 UpdateTicked 调用，以初始化玩家原有背包种子；也会在主玩家的 `InventoryChanged` 事件后调用，以处理新加入或数量变化的种子堆叠（包括商店购买和拾取掉落物）。它只观察主机本地玩家背包；箱子、其他玩家库存、农场工人端库存事件及未加载容器均不在覆盖范围内。发现库存验证问题时，本存档会话暂停后续始祖登记；事务结果不确定时则冻结 Host 写入并要求恢复。Host 仍只会在后续加载时依据内嵌检查点与实体库存独立证明提交后状态，或证明待处理日志尾项未持久化时，执行保守协调。混合/未知状态进入隔离，不重放或逆转实体库存。执行器使用注入式执行门禁，槽位变更通过逆序补偿批次执行。这是代码接入及确定性 Host 逻辑覆盖，不代表真实 SMAPI 崩溃边界或游戏存档持久性已验证。实机验收和保存故障测试仍是发布门禁。

花卉始祖筛选现已接入显式 Host 原型：已映射的 `ColoredObject` 只有在 `FlowerFounderSelection` 从该物种声明的初始群体中找到 RGB 完全一致的候选时才允许登记。选中的基因型随后仍通过隔离 Core 候选状态及联合库存事务登记。颜色不匹配则跳过，不使用最近颜色回退，也不允许随意从颜色猜测基因型。本次不迁移已经种植的成熟植株。
