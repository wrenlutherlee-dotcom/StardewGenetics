# Founder bootstrap / 初始遗传材料登记

## Current implementation

The Core exposes `FounderInventoryPlan.Register` to represent an existing, explicitly species-mapped, unbound physical item as a new genetic inventory entry. `PhysicalInventoryGuard` requires the exact observed address, positive stack quantity and physical fingerprint. Unknown species, generic carriers, already-bound items and unbound items without mappings are not founder candidates.

The Host prototype `SmapiFounderBootstrap.RegisterMappedPlayerItems` performs the following in an isolated candidate save state:

1. Re-scan and validate all existing player-inventory bindings.
2. Discover mapped unbound items and recheck the exact slot, stack and fingerprint.
3. Derive stable material, lineage, event and transaction IDs from the installation secret and physical identity.
4. Derive a request-scoped deterministic random source and select the species initial population.
5. Register the founder, lineage root and lifecycle record in the Core candidate.
6. Prepare an inventory plan and physical guard.
7. Bind the identity into the existing item's ModData in place, preserving the original Item instance, stack, quality, color and other ModData.
8. Verify the resulting inventory against the candidate Core state before the joint transaction commits.

If a binding write fails, the adapter removes only the exact binding it just added and verifies the original physical fingerprint. It never reconstructs or replaces the existing item during founder registration.

## Deliberate integration gate

This service is not yet called automatically from save loading or gameplay events. The Host now reconciles a pending transaction on a later save load only when the loaded embedded checkpoint and physical inventory independently prove the same committed state, or prove that the pending tail was not persisted. Mixed or unknown states remain quarantined; no physical inventory replay or reversal is attempted. The executor now has an injected execution gate, and slot mutations run through a reverse-order compensation batch; tests cover uncertain results, exceptions, in-place binding preservation, partial application and compensation failure. This is deterministic Host logic coverage, not proof of every SMAPI crash boundary. Keep founder bootstrap dormant until live SMAPI save-failure injection and in-game acceptance are complete.

Flower-specific founder selection also remains separate: color-bearing `ColoredObject` items are skipped by the generic bootstrap. A mapped flower with an observed color must use `FlowerFounderSelection` to condition the initial population on exact RGB. The generic inventory bootstrap does not infer flower identity from color and must not be used as a substitute for mature-flower migration.

## 当前实现

Core 新增 `FounderInventoryPlan.Register`，将已有、明确映射物种且尚未绑定的实体物品表示为新的遗传库存条目。`PhysicalInventoryGuard` 要求槽位、堆叠数量和实体指纹完全匹配。未知物种、通用承载物、已绑定物品及缺少映射的普通物品均不能成为始祖候选。

Host 原型 `SmapiFounderBootstrap.RegisterMappedPlayerItems` 在隔离候选存档状态中执行：

1. 重新扫描并验证玩家背包内所有已有绑定。
2. 发现已映射的未绑定物品，并复核槽位、堆叠数量和实体指纹。
3. 使用安装级密钥和实体身份派生稳定的材料、家系、事件及事务 ID。
4. 派生请求级确定性随机源，按物种初始群体权重选择基因型。
5. 在 Core 候选状态中登记始祖、家系根节点和材料生命周期记录。
6. 准备库存计划与实体库存保护条件。
7. 直接向原物品 ModData 写入身份，保留原始 Item 实例、堆叠、品质、颜色及其他 ModData。
8. 在联合事务提交前，使用候选 Core 状态重新验证实际库存。

绑定写入失败时，适配器只移除本次精确写入的身份，并验证原实体指纹恢复。始祖登记不会重建或替换已有物品。

## 有意保留的接入门禁

当前服务尚未从存档加载或玩法事件自动调用。Host 已能基于加载的检查点与实体库存证据执行保守的跨会话协调；联合事务执行器现具有注入式执行门禁，槽位变更通过逆序补偿批次执行。测试覆盖不确定结果、异常、原位绑定保留、部分应用及补偿失败。这些测试验证确定性 Host 逻辑，不代表真实 SMAPI 崩溃边界全部通过。真实 SMAPI 保存失败注入及实机验收完成前，始祖登记入口继续保持休眠。

花朵始祖选择仍需单独处理：通用登记会跳过带颜色的 `ColoredObject`。具有已知颜色的花卉必须通过 `FlowerFounderSelection` 按精确 RGB 筛选初始群体。通用库存登记不会从颜色推断花卉身份，不能替代成熟花朵迁移。
