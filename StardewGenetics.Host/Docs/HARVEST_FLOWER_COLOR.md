# Genetic flower harvest / 遗传花色收获

## Scope / 范围

**English**

Flower harvest is now connected to the production Host harvest transaction for the currently supported route: the main player harvesting an ordinary, mature field crop through Grab, with a valid mapped harvest item and exactly one deterministic output. The Host selects the flower route from the live Crop's `programColored` flag; it does not accept a client-supplied color. Ordinary crops continue through `HarvestPreparation.Prepare`.

The Core harvest candidate copies the plant's final genetic record into a new somatic output batch. `HarvestFlowerColorPlanning` evaluates the candidate output's flower-color phenotype, binds one exact RGB value to the output inventory change, and validates that same effect before transaction fulfillment. Missing, ambiguous or invalid color planning rejects the managed harvest. This is somatic inheritance, not sexual reproduction: offspring seeds remain a separate pollination/reproduction operation.

The Host output factory creates a real `ColoredObject` using the planned RGB and the vanilla-calculated quality, binds the new genetic material identity before insertion, and writes only to the exact reserved empty player slot. It refuses stack merging. The Host transaction validates the planned flower effect and uses the same Crop lifecycle/output transaction and recovery journal as ordinary harvests. Recovery does not reroll color or create a second output.

**中文**

花朵收获现已接入生产 Host 收获事务，但目前仅支持以下路径：主机玩家通过 Grab 收获普通田间成熟作物，物种与收获物映射有效，且原版确定性产量恰好为一件。Host 根据实时 Crop 的 `programColored` 标记选择花色路径，不接受客户端传入的颜色。普通作物仍使用 `HarvestPreparation.Prepare`。

Core 收获候选会将植株最终遗传记录复制为新的体细胞产物批次。`HarvestFlowerColorPlanning` 对候选产物计算花色性状表达，将唯一、精确的 RGB 写入产物库存变更，并在事务兑现前验证相同效果。花色规划缺失、歧义或无效时，受管理收获会被拒绝。这是体细胞遗传继承，不是有性繁殖；子代种子仍由独立的授粉/繁殖事务产生。

Host 产物工厂会使用规划得到的 RGB 和原版计算品质创建真实的 `ColoredObject`，在插入前绑定新的遗传材料身份，并且只写入预留的精确空背包槽，不合并已有堆叠。Host 事务会验证预期花色效果，并与普通收获共用 Crop 生命周期/产物联合事务及恢复日志。恢复过程不会重新抽取花色，也不会重复创建产物。

## Transaction and recovery / 事务与恢复

- The flower and ordinary routes share the same plant-material + maturity-cycle identity, so one crop cannot be harvested twice in one cycle by switching routes.
- The Core inventory projection records the planned RGB effect; the Host factory applies that exact RGB to the physical output object.
- The physical output is inserted only after the Crop lifecycle mutation succeeds. If output insertion or verification fails, the ordered batch compensates in reverse order. Uncertain or externally modified state remains quarantined.
- The Host recovery journal and Crop-side marker reconcile the physical Crop state with the committed Core checkpoint and combined player/field inventory. A flower effect is recomputed from the persisted candidate and frozen rules; it is never randomly regenerated.
- The current production route still rejects multi-yield results before mutation. Vanilla's first output has calculated crop quality while additional debris outputs use default quality; supporting them requires a multi-slot, multi-quality transaction. Special by-products, forage crops, forced Scythe harvests, Junimo harvests, garden pots, giant crops and external direct-call paths remain unsupported and fail closed.

- 花卉与普通作物共用“植株材料 ID + 成熟周期”事务身份，不能通过切换收获路径在同一周期重复收获。
- Core 库存投影记录计划 RGB，Host 工厂将同一 RGB 应用到真实产物对象。
- 只有 Crop 生命周期变更成功后才插入实体产物。插入或验证失败时，有序批次按逆序补偿；状态不确定或实体被外部修改时继续隔离。
- Host 恢复日志和 Crop 侧标记会将实体 Crop 状态与已提交 Core 检查点、玩家/田间联合库存进行对账。花色效果根据持久化候选及冻结规则重新验证，不会随机重抽。
- 当前生产路径仍会在任何实体变更前拒绝多产量结果。原版首件使用计算品质，额外碎片产物使用默认品质；支持该行为需要多槽、多品质事务。特殊副产物、采集作物、强制镰刀收获、Junimo 收获、花盆、巨型作物及其他模组直接调用路径仍不支持，并继续 fail-closed。

## Verification status / 验证状态

- Core flower-color planning and simulated inventory/recovery tests exist.
- The production Host path now calls `PrepareFlower`, validates the planned effect, creates a genetically bound colored output item, and commits it through the recoverable Crop/output transaction.
- GitHub Actions at the current development HEAD verify the independent Core production test suite and independent Host build. These checks do not prove live SMAPI behavior, cross-process save recovery, visual appearance in game, multiplayer behavior or final in-game acceptance.
- Final live-game verification remains part of the comprehensive lifecycle acceptance test.

- Core 花色规划及模拟库存/恢复测试已存在。
- 生产 Host 路径现已调用 `PrepareFlower`、验证规划效果、创建带遗传绑定的着色产物，并通过可恢复 Crop/产物事务提交。
- 当前开发 HEAD 的 GitHub Actions 已验证独立 Core 生产测试套件和独立 Host 构建。这些检查不能证明真实 SMAPI 行为、跨进程存档恢复、游戏内视觉效果、多人联机或最终实机验收。
- 游戏内验证仍统一纳入生命周期综合验收。
