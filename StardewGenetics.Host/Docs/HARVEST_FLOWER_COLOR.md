# Genetic flower harvest

## English

Use `HarvestPreparation.PrepareFlower` for flower species whose harvest color is genetically expressed. Ordinary crops continue to use `Prepare`. The host must determine the required route from authoritative species bindings and content rules, never from a client request.

The prepared harvest copies the final individual genetic record into a new output batch. `HarvestFlowerColorPlanning` reads the prepared candidate state, evaluates the flower color trigger and binds one exact RGB value to the new inventory slot. Missing, ambiguous or invalid color rejects flower preparation. Seed offspring remain a separate reproduction operation.

The host must supply an authoritative effect validator to `JointInventoryTransaction` that calls `HarvestFlowerColorPlanning.Validate` for the expected flower output, rejects unexpected color actions and verifies the harvest route. Both Begin and Recover validate effects. A flower transaction requires exactly one color action. Ordinary and flower harvests share a cycle key; committed receipts prevent duplicate harvests across routes. The host must serialize writes and validate maturity and cycle identity.

Persist the complete joint intent before applying inventory changes. The physical adapter must atomically create the correct item, quantity, genetic identity and RGB color, and durably record the transaction application status. Recovery must not reroll color or create a second output. Keep the effective rules available during recovery; if validation cannot succeed, block writes pending recovery. The core inventory projection alone does not verify physical RGB.

Current scope: core planning, validation and simulated inventory recovery tests. Actual SMAPI inventory writes, persistent recovery storage, host route selection and in-game verification remain pending.

## 中文

对需要遗传表达花色的花卉，宿主使用 `HarvestPreparation.PrepareFlower`；普通作物继续使用 `Prepare`。宿主必须根据权威物种映射及内容规则确定收获入口，不得由客户端自行指定。

收获事务将最终个体遗传记录复制到新的产物批次。`HarvestFlowerColorPlanning` 从候选事务状态读取遗传记录，计算花色触发器并将唯一的 RGB 值绑定到新增库存槽位。花色缺失、冲突或无效时拒绝花卉收获。子代种子仍由独立繁殖操作生成。

宿主必须为 `JointInventoryTransaction` 提供权威效果验证器，对预期花卉产物调用 `HarvestFlowerColorPlanning.Validate`，拒绝非预期颜色动作并验证收获入口。Begin 与 Recover 均验证效果。花卉事务必须恰好包含一个颜色动作。普通与花卉收获共享周期键，已提交回执用于阻止跨入口重复收获。宿主必须串行执行写入并验证成熟状态及周期身份。

库存应用前持久化完整联合事务意图。实际库存适配器必须原子创建正确物品、数量、遗传身份及 RGB 花色，并持久记录事务应用状态。恢复时不得重新随机花色或重复创建产物。恢复期间应保留有效规则；无法验证时阻止写入直至恢复完成。核心库存投影本身不能验证实际物品 RGB。

当前范围：核心规划、验证及模拟库存恢复测试。实际 SMAPI 库存写入、持久恢复存储、宿主入口选择及游戏内验证仍待完成。
