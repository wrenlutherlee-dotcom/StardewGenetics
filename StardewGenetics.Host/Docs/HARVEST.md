# Harvest preparation / 收获准备

## Core contract

HarvestPreparation creates a joint candidate for somatic harvest material. Products inherit the current plant genome, annotations and lineage, with a fresh batch ID. Regrowing plants retain their ID; non-regrowing plants become consumed. Stable plant ID and host-assigned harvest cycle identify the transaction. The host must validate maturity, cycle persistence, yield, regrowth policy, actual object mappings and writable output slots. This helper does not produce sexual offspring, spores or seeds, apply visual phenotype effects, or write game objects. One output batch per request. Vanilla ordinary harvests place the first item with the calculated crop quality into inventory, then recreate additional units at default quality for debris. The first Host route therefore accepts only a calculated yield of exactly one; multi-yield outcomes are rejected before mutation until a multi-slot/multi-quality transaction can preserve both groups.

HarvestPreparation 为体细胞收获材料创建联合候选事务。产物继承当前植株基因组、注解与家系，并获得新批次 ID。再生植株保留身份，非再生植株进入已消耗状态。植株 ID 与宿主分配的收获周期确定事务身份。宿主须核验成熟、周期持久化、产量、再生策略、实际物品映射及可写输出槽位。本工具不生成有性后代、孢子或种子，不应用可视性状，也不写入游戏实体。每次仅一个输出批次。原版普通收获会先将一件带计算品质的物品放入背包，随后重新创建默认品质的额外产物并生成碎片。因此首条 Host 路径目前只接受计算产量恰好为 1 的收获；多产量结果会在实体修改前拒绝，直到多槽/多品质事务能够同时保留这两组产物。

## Vanilla call chain (Stardew Valley 1.6) / 原版调用链

The player-facing field interaction is HoeDirt.performUseAction(tileLocation):

1. It reads the current crop, computes the vanilla harvestable condition (final growth phase and either !fullyGrown or dayOfCurrentPhase <= 0), and resolves Crop.GetHarvestMethod(). The special scythe tool can override the data harvest method to Scythe.
2. For HarvestMethod.Grab, it calls crop.harvest(tileX, tileY, this).
3. Only when Crop.harvest returns true, HoeDirt.performUseAction performs the IslandLocation nut-drop side effect, calls destroyCrop(showAnimation: false), and returns true.
4. If Crop.harvest returns false, HoeDirt.performUseAction leaves the Crop reference in the dirt and returns the precomputed harvestable state. This is the normal regrowing-crop path.

Crop.harvest does not itself clear the HoeDirt.crop reference for ordinary crops. It creates/adds output before returning. For ordinary non-forage crops it checks the final phase and harvestable countdown, resolves CropData, computes quality from farming level and fertilizer, computes quantity from HarvestMinStack/HarvestMaxStack/farming-level increase/ExtraHarvestChance, and creates the harvest item. The Grab path adds one item to the farmer inventory and sends additional yield to item debris. Special products (including hay from crop 262 and mixed seeds from crop 771) have separate debris/hut output paths. For a non-regrowing crop (RegrowDays <= 0) it returns true; for a regrowing crop it sets fullyGrown = true, sets dayOfCurrentPhase = RegrowDays, updates draw math when needed, and returns false.

HoeDirt.readyForHarvest() uses the same final-phase / fully-grown countdown rule and additionally rejects dead crops; forage crops have their own exclusions. Crop.harvest also has separate branches for forage crops, forced scythe harvest, Junimo harvesters, and special crop IDs. Crop.newDay independently handles giant-crop conversion and wild-seed crop replacement; those are not ordinary harvest events.

玩家对田间作物的交互入口是 HoeDirt.performUseAction(tileLocation):

1. 读取当前 crop，按原版条件判断是否可收获（最后生长阶段，并且 !fullyGrown 或 dayOfCurrentPhase <= 0），然后读取 Crop.GetHarvestMethod()。特定镰刀工具可以将数据定义的收获方式覆盖为 Scythe。
2. 对于 HarvestMethod.Grab，调用 crop.harvest(tileX, tileY, this)。
3. 只有 Crop.harvest 返回 true 时，HoeDirt.performUseAction 才会执行海岛坚果掉落副作用、调用 destroyCrop(showAnimation: false)，并返回 true。
4. 如果 Crop.harvest 返回 false，HoeDirt.performUseAction 保留土壤中的 Crop 引用，并返回此前计算的可收获状态。这是再生作物的正常路径。

普通作物的 Crop.harvest 本身不会清除 HoeDirt.crop 引用。它会在返回前创建/添加产物。对于普通非采集作物，它检查最后生长阶段及成熟倒计时，读取 CropData，根据耕种等级和肥料计算品质，根据 HarvestMinStack/HarvestMaxStack/耕种等级增量/ExtraHarvestChance 计算数量，并创建收获物。Grab 路径先将一个物品加入玩家背包，其余产量生成物品碎片。特殊副产物（包括作物 262 的干草、作物 771 的混合种子）走独立的碎片/Junimo 仓库路径。非再生作物（RegrowDays <= 0）返回 true；再生作物则设置 fullyGrown = true、将 dayOfCurrentPhase 设置为 RegrowDays，必要时更新绘制数据，然后返回 false。

HoeDirt.readyForHarvest() 使用相同的最后阶段/fullyGrown 倒计时条件，并额外排除死亡作物；采集类作物另有排除条件。Crop.harvest 还包含采集作物、强制镰刀收获、Junimo 收获及特殊作物 ID 的独立分支。Crop.newDay 另行处理巨型作物转换和野生种子作物替换；这些都不属于普通收获事件。

## Host transaction boundary / Host 事务边界

The existing Host Harmony prefix on Crop.harvest currently blocks every bound Crop. This is intentional until the physical output and Crop lifecycle can be committed together. A postfix is not sufficient: vanilla has already inserted the first output and may have spawned additional debris before the lifecycle change is known. A prefix must own the supported harvest route and return the same boolean contract expected by HoeDirt.performUseAction.

The first safe route should be deliberately narrow: main-player, ordinary field HoeDirt, HarvestMethod.Grab, no Junimo harvester, no forced scythe harvest, valid mapped seed and harvest item, a live mature Crop, and a single supported output batch. Unsupported forage/wild-seed, Scythe, Junimo, giant-crop, garden-pot, special-byproduct, and external direct-call paths remain fail-closed until separately designed. The output must be placed in a proven empty player inventory slot, not merged into an existing stack, because every harvest batch receives a distinct genetic identity.

The physical batch must apply in a recovery-safe order:

- Non-regrowing: remove the exact Crop from its exact HoeDirt slot, then create and bind the exact harvest Item in the reserved player slot.
- Regrowing: first write a versioned harvest-cycle marker and the vanilla regrowth fields to the exact Crop, then create and bind the output Item. The marker is required because the current joint inventory projection does not represent a Crop's regrowth countdown; inventory-only recovery could otherwise mistake an output-only partial write for a complete regrowth harvest.
- Rollback runs in reverse order and restores only the same Crop reference, original regrowth fields/ModData, and exact player slot. Any uncertain or mixed state remains quarantined.

For a committed non-regrowing harvest, the Core plan marks the plant core.consumed, removes its field slot, and creates a new harvest batch. For a regrowing harvest, it keeps the same active plant identity and creates a new harvest batch. The return value to the original caller must preserve vanilla semantics: true for non-regrowing (the subsequent vanilla destroyCrop sees the already-empty slot), false for regrowing (the Crop remains in place).

The flower route must use HarvestPreparation.PrepareFlower and HarvestFlowerColorPlanning; the Host must validate the exact RGB effect and create the actual colored output item with that RGB. It must not trust the Crop's old vanilla tint as the genetic output color. The ordinary route uses HarvestPreparation.Prepare. Both routes share the plant material + maturity cycle identity, so one crop cannot be harvested twice in the same cycle.

现有 Host 对 Crop.harvest 的 Harmony 前置钩子会阻止所有已绑定 Crop。这是有意的保护：在产物写入和 Crop 生命周期能够一起提交之前，不能开放原版收获。仅使用后置钩子不够，因为原版可能已经把首个产物放入背包，并生成额外物品碎片，然后才确定植株生命周期变化。前置钩子必须接管受支持的收获路径，并返回 HoeDirt.performUseAction 所期待的相同布尔语义。

第一条安全路径应刻意保持狭窄：主机玩家、普通田间 HoeDirt、HarvestMethod.Grab、无 Junimo 收获者、非强制镰刀收获、有效种子/收获物映射、存活且成熟的 Crop，以及单一受支持产物批次。采集/野生种子、Scythe、Junimo、巨型作物、花盆、特殊副产物及其他模组直接调用路径，在单独设计前继续 fail-closed。产物必须放入已证明为空的玩家背包槽位，而不能合并进已有堆叠，因为每个收获批次都有独立遗传身份。

实体批次必须采用适合故障恢复的顺序：

- 非再生作物：先从精确 HoeDirt 槽移除精确 Crop，再在预留玩家槽位创建并绑定精确收获 Item。
- 再生作物：先向精确 Crop 写入带版本的收获周期标记和原版再生字段，再创建并绑定产物 Item。该标记不可省略，因为当前联合库存投影不包含 Crop 的再生倒计时；仅靠库存恢复可能把“只写入产物”的部分操作误判为完整再生收获。
- 回滚按逆序执行，只恢复同一个 Crop 引用、原始再生字段/ModData 和精确玩家槽位。任何不确定或混合状态都必须继续隔离。

非再生收获提交后，Core 计划将植株标记为 core.consumed、移除田间槽，并创建新的收获批次。再生收获则保留同一个活跃植株身份，并创建新的收获批次。返回给原版调用方的布尔值必须保持原版语义：非再生返回 true（后续原版 destroyCrop 会看到空槽），再生返回 false（Crop 保留在原位）。

花卉路径必须使用 HarvestPreparation.PrepareFlower 和 HarvestFlowerColorPlanning；Host 必须验证精确 RGB 效果，并使用该 RGB 创建实际着色的产物 Item。不能信任 Crop 原有的原版 tint 作为遗传收获花色。普通路径使用 HarvestPreparation.Prepare。两条路径共享植株材料 ID + 成熟周期身份，防止同一植株在同一周期重复收获。

## Current implementation status / 当前实现状态

- Core harvest preparation and flower-color planning exist and have simulated inventory tests.
- The production `Crop.harvest` Harmony prefix is now routed through `SmapiHarvestTransaction`. It prepares the Core harvest candidate, binds the crop/output joint inventory plan, and executes the recoverable Crop/output batch through `HostJointTransactionExecutor`. The vanilla return contract is preserved: committed non-regrowing harvest returns true; committed regrowing harvest returns false. Unsupported or failed managed harvests remain blocked rather than falling back to vanilla.
- The production route is intentionally limited to ordinary main-player field Grab harvests whose deterministic vanilla yield is exactly one. Multi-yield outcomes are rejected before any Core or physical mutation because vanilla assigns calculated quality to the first item but default quality to additional debris items; a multi-slot/multi-quality plan is still required.
- Host maturity assigns a persistent maturity cycle and commits maturity mutation before harvest.
- A read-only Host harvest preflight now validates the exact live HoeDirt/Crop, active plant binding, mapped harvest object, current maturity-cycle marker, vanilla Grab route, supported crop scope, the plant's presence in the combined inventory scan, and an empty player output slot absent from that scan. It captures a stable fingerprint and can revalidate the same proof before writes.
- `SmapiVanillaHarvestCalculator` reproduces the Stardew Valley 1.6 ordinary Grab quality and yield roll order using the same `Utility.CreateRandom(tileX * 7, tileY * 11, DaysPlayed, uniqueGameId)` seed. It includes fertilizer/farming quality chances and min/max clamps, farming-level stack increases, the capped extra-harvest loop, and team luck/daily-luck doubling. The read-only proof stores quantity, first-item quality and item max stack; its fingerprint includes player, soil, day and crop inputs so the roll is revalidated before mutation. The genetic output factory applies the calculated quality to ordinary and genetically colored items.
- Source inspection found an important vanilla detail: the first inventory item keeps the calculated crop quality, but `Crop.harvest` recreates the item without that quality before spawning extra yield debris, so additional units use default quality. The first Host route now accepts only a calculated yield of exactly one. Any multi-yield outcome is rejected before mutation; it is not merged into a false same-quality stack, truncated, or spilled. A later multi-slot transaction must represent the quality-bearing first item and default-quality extras separately.
- The game-independent HarvestSlotGuard and production tests cover incomplete route/physical evidence, aliased addresses, changed crop fingerprint, cycle and reserved output slot.
- A versioned `HarvestCropMutationMarkerCodec` now defines the persistent Crop-side recovery evidence. Its marker binds the save, transaction, plant material and maturity cycle; it stores the exact pre-harvest Crop fields and non-marker ModData, plus the intended regrowth state and an explicit `prepared` / `applied` phase. Invalid versions, duplicate ModData keys, reserved-key recursion, mismatched identity and unknown phases are rejected.
- 新增版本化 `HarvestCropMutationMarkerCodec`，定义 Crop 侧持久化恢复证据。标记绑定存档、事务、植株材料及成熟周期；保存收获前 Crop 字段与非标记 ModData 的精确快照、目标再生状态，以及明确的 `prepared` / `applied` 阶段。无效版本、重复 ModData 键、保留键递归、身份不匹配和未知阶段均会被拒绝。
- Production tests now cover marker round-tripping, save/plant/cycle/transaction binding, pre-state drift, target-state verification, invalid versions, duplicate keys, reserved marker keys and malformed payloads.
- `SmapiHarvestCropMutationAttempt` now owns the first physical Crop mutation stage. For regrowing crops it captures the exact pre-state, writes the `prepared` marker before vanilla regrowth fields, verifies the unchanged Crop reference and target phase/countdown, then changes the marker to `applied`. For non-regrowing crops it invokes the guarded vanilla `destroyCrop(false)` path. Both routes retain an exact same-Crop compensation attempt; uncertain or externally modified state is not overwritten.
- `HostHarvestPhysicalMutationBatch` defines the required ordered batch: apply Crop lifecycle first, then output insertion; on failure compensate output first and Crop second. Production tests inject rejection and exceptions at both stages and verify reverse-order rollback and recovery-required behavior.
- `SmapiHarvestOutputAttempt` now creates a new item from the authoritative candidate material, applies the planned flower RGB when present, binds its genetic identity before insertion, and writes only to the exact pre-reserved empty player slot. It refuses stack merging and its rollback removes only the same item instance when its fingerprint is unchanged.
- `HostHarvestInventoryAdapter` and its factory now validate the exact plant/output slot plan, physical inventory guard, current crop proof, candidate material and vanilla item mappings. The adapter persists the journal's Applying/Applied transitions, rescans the combined player/field inventory against the projected result, and exposes post-commit Crop-marker cleanup through `IHostPostCommitAction`.
- `HostJointTransactionExecutor` now invokes post-commit finalization only after the Core/joint journal reports Committed. A failed cleanup converts the result to RecoveryRequired and blocks the session; it never silently discards the marker.
- The ordered Crop/output batch, `SmapiHarvestTransaction` preparation coordinator and `Crop.harvest` Prefix are now wired into the Host save lifecycle. The Prefix preserves the vanilla boolean contract and fails closed for every unsupported/failed managed harvest. Only deterministic single-yield outcomes are currently enabled; multi-yield outcomes are rejected before mutation until the first-item-quality/default-quality-extra split is represented by a multi-slot plan.
- `HarvestCropMutationRecovery` now classifies persisted marker states without touching game objects. It accepts only the exact save/transaction/plant/cycle identity, unchanged non-marker ModData, and Crop fields individually matching the recorded before/target states. A committed checkpoint requires the exact applied target; an uncommitted checkpoint permits only a safe rollback from a before/partially-applied/target field combination. Pure decision tests cover both directions and reject drift.
- `SmapiHarvestMarkerRecovery` scans loaded field Crops on save load and requires a unique marker matching the pending harvest journal, active plant binding and maturity-cycle identity. It removes the marker only after a committed checkpoint plus after-inventory evidence, or restores the exact pre-harvest regrowth fields only after a before-checkpoint plus before-inventory proof. Orphaned, duplicated, malformed, mismatched or externally modified markers keep the save closed. `ModEntry.OnSaveLoaded` runs this reconciliation before confirming/removing the joint journal.
- The calculator, production coordinator and single-yield `Crop.harvest` route compile in CI, but the live game path and cross-load recovery have not been tested in-game. Next implement multi-slot/multi-quality output (first item at calculated quality, extras at default quality), then review side effects and unsupported crop cases before the final comprehensive lifecycle test.

- Core 收获准备和花色规划已实现，并有模拟库存测试。
- 生产用 `Crop.harvest` Harmony 前置钩子现已接入 `SmapiHarvestTransaction`：准备 Core 收获候选、绑定 Crop/产物联合库存计划，并通过 `HostJointTransactionExecutor` 执行可恢复的 Crop/产物批次。保持原版返回契约：非再生收获提交后返回 true，再生收获提交后返回 false。受管理收获不支持或事务失败时继续阻止原版回退路径。
- 当前生产入口刻意限制为主机玩家普通田间 Grab 且原版确定性产量恰好为 1。多产量结果会在 Core 或实体变更前拒绝，因为原版首件使用计算品质、额外碎片使用默认品质；多槽/多品质计划仍待开发。
- Host 成熟路径已分配持久化成熟周期，并在收获前提交成熟突变。
- Host 现已实现只读收获预检：验证精确实时 HoeDirt/Crop、活跃植株绑定、收获物映射、当前成熟周期标记、原版 Grab 路径、受支持作物范围、联合库存扫描中的植株身份，以及未出现在扫描中的空玩家输出槽，并捕获可在写入前重新验证的稳定指纹。
- 新增 `SmapiVanillaHarvestCalculator`，按 Stardew Valley 1.6 原版普通 Grab 收获的随机数调用顺序，使用相同的 `Utility.CreateRandom(tileX * 7, tileY * 11, DaysPlayed, uniqueGameId)` 种子计算品质与数量。覆盖肥料/耕种等级品质概率及上下限、耕种等级额外堆叠、封顶的额外收获概率循环，以及团队幸运值/每日幸运值翻倍。只读预检保存数量、首件品质和物品最大堆叠数；指纹纳入玩家、土壤、日期和作物输入，实体修改前重新核验。遗传产物工厂现会将计算品质应用于普通物品和基因着色物品。
- 源码核查发现一个重要原版细节：首件进入背包时保留计算所得作物品质，但 `Crop.harvest` 随后会在生成额外产物碎片前重新创建物品且不再设置品质，因此额外产物使用默认品质。当前首条 Host 路径只接受计算产量恰好为 1 的收获；任何多产量结果都会在实体修改前拒绝，不会错误合并成同品质堆叠、截断数量或掉落。后续多槽事务必须分别表示带计算品质的首件与默认品质的额外产物。
- 与游戏无关的 HarvestSlotGuard 及生产测试覆盖不完整路径/实体证据、地址别名、Crop 指纹变化、成熟周期变化和预留输出槽变化。
- 新增 `SmapiHarvestCropMutationAttempt`，负责首阶段真实 Crop 变更。再生作物先捕获精确前态并写入 `prepared` 标记，再修改原版再生字段，验证同一 Crop 引用、目标阶段和倒计时后将标记更新为 `applied`。非再生作物通过受保护的原版 `destroyCrop(false)` 路径移除。两条路径均保留仅针对同一 Crop 的精确补偿；状态不确定或已被外部修改时不会强行覆盖。
- 新增 `HostHarvestPhysicalMutationBatch`，规定实体批次顺序：先修改 Crop 生命周期，再插入产物；失败时先回滚产物，再回滚 Crop。生产测试通过拒绝和异常注入验证逆序补偿及必须恢复隔离的情况。
- 新增 `SmapiHarvestOutputAttempt`：根据权威候选材料创建新物品，有花色规划时应用对应 RGB，在插入前绑定遗传身份，并且只写入预留的精确空背包槽。拒绝堆叠合并；回滚仅在物品引用相同且指纹未变化时移除该物品。
- 新增 `HostHarvestInventoryAdapter` 及工厂：验证精确植株/产物槽计划、实体库存守卫、当前 Crop 证明、候选材料和原版物品映射。适配器持久化日志 Applying/Applied 阶段，重新扫描玩家/田间联合库存并与投影结果比对；通过 `IHostPostCommitAction` 暴露提交后的 Crop 标记清理。
- `HostJointTransactionExecutor` 现在只在 Core/联合日志返回 Committed 后执行实体收尾。标记清理失败会转为 RecoveryRequired 并封锁会话，不会静默丢弃恢复凭证。
- Crop/产物有序批次、`SmapiHarvestTransaction` 准备协调器及 `Crop.harvest` 前置钩子现已接入 Host 存档生命周期。前置钩子保持原版布尔返回契约，所有不支持或失败的受管理收获均 fail-closed。当前只开放确定性单产量结果；多产量在变更前拒绝，直到多槽计划能够表达首件计算品质与额外产物默认品质的拆分。
- 新增 `HarvestCropMutationRecovery` 纯决策器，不接触游戏实体，只根据存档/事务/植株/周期身份、未标记 ModData 完整性及 Crop 前态/目标态分类。已提交检查点必须对应精确的 applied 目标态；未提交检查点只允许从前态、部分写入态或完整目标字段安全回滚。纯决策测试覆盖两种方向并拒绝外部漂移。
- 新增 `SmapiHarvestMarkerRecovery`：读档时扫描已加载田间 Crop，要求残留标记唯一，并与待处理收获日志、活跃植株绑定及成熟周期身份一致。只有检查点已提交且库存证明为后态时才清理标记；只有检查点未提交且库存证明为前态时才恢复原版再生字段。孤立、重复、损坏、身份不匹配或被外部修改的标记都会阻止存档开放。`ModEntry.OnSaveLoaded` 会在确认/删除联合日志前执行该对账。
- 收获计算器、生产事务协调器及单件收获 `Crop.harvest` 路径已通过 CI 编译，但尚未进行游戏内收获或跨读档实测。下一步实现多槽/多品质产物（首件保留计算品质，额外产物使用默认品质），再审查副作用与不支持的作物类型，最后统一进行生命周期综合实机测试。

## Multi-yield activation / 多产量开放

The ordinary field Grab coordinator now accepts multiple deterministic output units, using the existing PrepareMany, per-slot quality/color planning, physical batch and recovery gates. Each unit currently requires a distinct empty backpack slot; vanilla debris overflow is not implemented. Unsupported partial crash states remain quarantined. Special byproducts, scythe, Junimo and forage routes remain excluded. Activation requires CI and final live acceptance.

普通田间 Grab 收获协调器现允许确定性多产量，复用 PrepareMany、逐槽品质及花色规划、实体批次和恢复门禁。每件产物目前需要独立空背包槽，尚不支持原版溢出掉落。无法证明的部分中断状态继续隔离。特殊副产物、镰刀、Junimo 及采集收获仍未开放。本次开放仍需 CI 和最终实机验收。
