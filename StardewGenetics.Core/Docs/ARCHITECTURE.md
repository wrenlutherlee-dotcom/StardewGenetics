# Architecture

## Responsibility boundaries

| Layer | Responsibilities | Status |
|---|---|---|
| Core | Genetic definitions, calculations, lineage, material lifecycle, persistence, transactions, extension contracts | Implemented Alpha |
| Host | SMAPI lifecycle, object bindings, physical inventory, authenticated multiplayer, save coordination | Partial prototype |
| Base | Species and trait content, workstations, research, germplasm bank, cultivar registration, UI and balance | Pending migration |
| Extensions | Additional content and code handlers through supported registration and host contracts | Contracts implemented; discovery pending |

Core has no Stardew Valley dependency. Runtime/GeneticsCore composes the authoritative services. Legacy reference sources are excluded by default and retained for regression tests.

## Modules

Contracts and Definitions define identity, schema, chromosomes, loci and material validation. Reproduction handles segregation, fusion, pollination and development. Expression handles mutation, interaction, dosage and phenotype aggregation. Engineering handles genetic operations, carriers and resource recipes. Lineage and History maintain ancestry, generations, lifecycle and batch origins. Persistence, Operations and Transactions manage snapshots, calculation journals, fulfillment and revisioned commits. Integration defines inventory plans, forward recovery, host protocol and client synchronization. Api exposes scoped query, registry, operations, resources and events. Content loading and localization separate stable identifiers from display text.

## Harvest output planning / 收获产物规划

Core's `HarvestPreparation.PrepareMany` prepares a single harvest transaction containing multiple independently identified output batches. Each physical output slot maps to one unique material ID and preserves its own quantity and vanilla quality through `InventorySlotChange.OutputQuality`. This is required because vanilla's first crop output may retain calculated quality while additional harvest outputs use default quality. Output batches inherit the same somatic genetic record but remain separate material identities; the Core plan never merges them based on item ID alone.

Flower-color planning can bind and revalidate the same authoritative phenotype for every output batch through `HarvestFlowerColorPlanning.BindMany/ValidateMany`. `JointInventoryTransaction` requires an effect validator and a flower-color effect on every newly created output slot for flower harvest intents.

The Core contract and Host multi-slot physical adapter are implemented. SaveLoaded can roll back a strict partial output set only when the pre-intent checkpoint, unchanged source Crop/maturity cycle, absence of mutation markers, and every written output's item ID, quality, Core binding and physical fingerprint are proven. It can also forward-recover a fully applied harvest when every planned output is present and a durable Host journal proof matches the Crop lifecycle mutation. Before either the in-world Crop marker is written or the Crop is changed, Host persists the complete Crop before-state, location/tile and regrowth mode into the joint recovery journal. The in-world marker is then a cross-check and can be cleaned after Core commit without losing the recovery evidence. Regrowing crops retain the exact Crop identity and validate the target regrowth fields; non-regrowing crops persist removal evidence on HoeDirt before deletion. Host verifies the candidate lifecycle against the combined inventory, marks the durable intent applied, and commits the Core candidate into a recovery session. Unknown, mixed, changed-Crop or mismatched-item states remain quarantined. The bounded journal now reconciles sequential intents at exact save boundaries and can discard an unpersisted tail only when both the loaded checkpoint and combined physical inventory match that boundary; any retained prefix is revalidated before acceptance. The journal proof also closes the post-Core-commit/pre-checkpoint marker-cleanup gap for the active harvest intent. Multi-intent forward recovery for physical states that do not match a clean boundary, and disk-level failure injection, remain open. This is staged recovery, not proof of disk durability. The live `Crop.harvest` route still rejects multi-yield pending broader process-interruption and lifecycle validation.

Core 的 `HarvestPreparation.PrepareMany` 可为一次收获准备包含多个独立产物批次的事务。每个实体产物槽对应唯一材料 ID，并通过 `InventorySlotChange.OutputQuality` 保留各自数量和原版品质。这是必要的，因为原版首件作物产物可能保留计算品质，而额外收获产物使用默认品质。各产物批次继承相同的体细胞遗传记录，但保持独立材料身份；Core 不会仅凭物品 ID 将其合并。

花色规划可通过 `HarvestFlowerColorPlanning.BindMany/ValidateMany` 为每个产物批次绑定并重新验证同一权威性状表达。`JointInventoryTransaction` 要求提供效果验证器，并要求花朵收获意图中的每个新产物槽都携带花色效果。

Core 契约及 Host 多槽实体适配器均已实现。SaveLoaded 可在严格验证事务前检查点、原始 Crop/成熟周期未变、无 Crop 变更标记，以及已写入产物物品 ID、品质、Core 绑定和实体指纹后，逆序回滚部分产物。对于全部产物已写入且 Crop 生命周期已变更的状态，现可在每件计划产物均存在且匹配、Host 联合恢复日志中的 Crop 变更证明与实体状态完全匹配时执行前向恢复。Host 会在写入游戏内标记或修改 Crop 之前，将完整 Crop 前态、地图位置/坐标及再生模式持久化到联合恢复日志；游戏内标记作为交叉验证，可在 Core 提交后清理而不丢失恢复证据。再生作物验证同一 Crop 身份和目标再生字段；非再生作物在删除前将凭证写入 HoeDirt。未知、混合、Crop 已变化或物品不匹配的状态继续隔离。联合日志现可在精确存档边界协调顺序事务；只有加载后的检查点与联合实体库存同时匹配该边界时，才丢弃未持久化尾链，并在接受保留前缀前重新验证完整检查点和库存。日志证明也关闭了当前收获事务在 Core 提交后、检查点保存前清理实体标记造成的恢复缺口。实体状态不符合干净边界时的多笔事务前向恢复，以及磁盘级故障注入仍待实现。这是前向恢复暂存，不代表磁盘持久性已得到证明。游戏内 `Crop.harvest` 仍拒绝多产量，等待更完整的进程中断与生命周期验证。


## Host multi-output mutation / Host 多产物实体变更

Host harvest preflight now reserves one distinct empty player slot per vanilla output item. The reservation evidence includes every output address and is revalidated against the same player, Crop, maturity cycle, item quality and empty slots immediately before mutation. The first item retains vanilla-calculated quality; each additional vanilla debris item is created as a separate default-quality stack. Each output is created and bound to its own Core material ID. Single-output plans also persist the vanilla output quality.

The physical mutation batch writes every reserved output slot first and applies the Crop lifecycle change last. This keeps the original Crop intact during partial output writes. Synchronous failures are compensated in reverse order, with identity-fingerprint checks. On SaveLoaded, `SmapiHarvestPartialOutputRecovery` removes only exact partial outputs while the source Crop is unchanged; the journal remains until the complete before-projection is verified, so rollback can resume after interruption. For a fully applied transaction, `SmapiHarvestForwardRecovery` verifies the complete after-projection, every output's planned material/item/quantity/quality/flower RGB and reconstructed fingerprint, the candidate Core lifecycle, and the durable Crop mutation marker. Regrowing markers remain on Crop; non-regrowing removal markers are persisted to HoeDirt before vanilla removal. The candidate Core state is committed into a recovery session and gameplay writes are frozen until the next save stages the candidate checkpoint; the journal and marker then support subsequent checkpoint confirmation. The journal retains a bounded ordered history of completed intents. On load, Host can identify an exact persisted prefix and discard its unpersisted tail only when the loaded combined inventory matches the projected boundary and no in-world harvest marker remains; it then revalidates the retained prefix against the checkpoint. Multi-intent forward recovery for mixed physical state and disk-level failure injection remain fail-closed. The live game entry point remains gated to single-yield.

Host 收获预检现会为原版收获产生的每件物品预留一个不同的玩家空槽。预留证据包含全部产物地址，并在实体修改前重新核验同一玩家、Crop、成熟周期、物品品质及所有空槽。首件保留原版计算品质，后续原版额外产物分别创建为默认品质的独立堆叠。单产物计划也会持久化原版产物品质。每件产物均创建并绑定独立的 Core 材料 ID。

实体变更批次先逐个写入预留产物槽，最后修改 Crop 生命周期，因此部分产物写入期间原始 Crop 保持不变。同步失败时通过物品身份指纹校验并按逆序补偿。SaveLoaded 的 `SmapiHarvestPartialOutputRecovery` 会在原始 Crop 未变化时只移除精确匹配的部分产物；完整提交前投影验证前保留日志，因此中断后可续做。对于完整应用状态，`SmapiHarvestForwardRecovery` 会验证完整提交后投影、每件产物的计划材料/物品/数量/品质/花色 RGB 与重建指纹、候选 Core 生命周期，以及持久化 Crop 变更标记。再生标记保存在 Crop；非再生移除标记会在调用原版移除前写入 HoeDirt。随后将 Core 候选提交到恢复会话，并冻结玩法写入，直到下一次游戏保存暂存候选检查点；日志与标记保留以供后续检查点确认。联合日志保留有界的已完成事务历史。读档时，Host 可定位精确的已持久化前缀；只有加载后的联合库存与该边界投影一致且不存在游戏内收获标记时，才丢弃未持久化尾链，并重新验证保留前缀。实体混合状态下的多笔事务前向恢复和磁盘级故障注入仍 fail-closed。游戏入口继续限制为单产量。

## Runtime flow

Register definitions → freeze rules → create or restore save → authenticate caller → authorize operation and material → calculate and journal → prepare fulfillment → validate physical inventory → recoverable joint commit → publish events.

Only trusted host code may access mutable candidate state. Production host must serialize writes, persist recovery intents and random secret, authenticate peers, validate physical inventory and recheck resources at fulfillment. The player inventory adapter separates validated bound-material scanning from mapped-unbound discovery. Founder registration now has a Core inventory plan and a Host joint-transaction prototype that binds an existing mapped Item in place, preserving the original object and its properties. Host defines canonical crop-slot addresses and strict bound-crop observations, now included in the read-only combined inventory scan. Host also has a guarded Crop.modData binding adapter and a physical planting mutation factory that composes vanilla Crop creation, candidate identity binding and exact seed decrement with reverse-order compensation. The factory is wired into HostJointTransactionExecutor through a transaction-specific adapter factory that rechecks the physical guard before mutation and rescans the candidate combined inventory afterward. Host now patches vanilla Object.placementAction for explicitly mapped ordinary seeds and routes the host player's attempt through SmapiPlantingTransaction; the intercepted vanilla method returns false so the vanilla input layer doesn't decrement the seed a second time. This is code integration only; local game and save-recovery acceptance remain pending. Tracked founder creation accepts a trusted candidate predicate; the Host uses it for mapped colored items after selecting an initial-population genotype with an exact RGB phenotype match. On save load, Host now reconciles only exact checkpoint-and-inventory after-evidence or exact before-evidence for an unpersisted pending tail; mixed or unknown states are quarantined. Recovery address validation also cross-checks physical slot occupancy against the combined genetic inventory scan, so an occupied but unbound item or Crop cannot masquerade as an empty slot. The joint transaction executor now uses a testable execution gate, and player slot writes use a reverse-order compensation batch; injected tests cover executor uncertainty, exceptions, in-place binding preservation, partial writes and compensation failure. SMAPI Saving/Saved callbacks now route through a testable lifecycle gate: only a Saved paired with successful checkpoint staging releases the session; staging failure, missing Saved or repeated Saving keeps it fail-closed. This does not simulate SMAPI serialization or prove disk durability. Founder bootstrap is wired to the host player's save-load and inventory-change events; live SMAPI save-failure injection and in-game acceptance remain pending. Planting now has a dedicated recoverable inventory adapter for a joint seed-stack/crop-slot plan; it verifies the durable journal intent and baseline, runs a Host-supplied physical mutation delegate, then verifies the complete combined inventory against the Core projection. The joint transaction executor supports a transaction-specific adapter factory. The physical delegate is wired through the transaction-specific adapter factory; the executor verifies the physical guard before mutation and rescans the candidate combined inventory afterward. Host now patches the vanilla `Object.placementAction` entry for explicitly mapped ordinary seeds and routes the host player's attempt through `SmapiPlantingTransaction`; the intercepted vanilla method returns false so the vanilla input layer doesn't decrement the seed a second time. Unsupported host/farmhand paths fail closed. This is code integration, not live-game or multiplayer acceptance. The Host recovery journal isolates its filesystem boundary and durably flushes same-directory temporary files before replacement; this protects journal evidence but does not make the game save and inventory atomic. Reliable events are at-least-once.

## Boundaries

Core does not own game UI, recipes as game assets, shops, weather, bee behavior, NPC preferences or research progression. Genetic effect handlers bridge evaluated traits to game-specific behavior. Content packs declare supported genetic data; custom game behavior still requires code. See IMPLEMENTATION_BOUNDARY.md, JOINT_INVENTORY_RECOVERY.md and MULTIPLAYER_PROTOCOL.md for details.

# 核心架构

## 职责划分

| 层 | 职责 | 状态 |
|---|---|---|
| Core | 遗传定义、运算、家系、材料生命周期、持久化、事务及拓展契约 | Alpha 已实现 |
| Host | SMAPI 生命周期、物品绑定、真实库存、联机身份认证、存档协调 | 部分原型 |
| Base | 物种与性状内容、工作台、科研、种质库、品系登记、界面及平衡 | 待迁移 |
| Extensions | 通过注册及宿主契约增加内容和代码处理器 | 契约已有，发现机制待实现 |

Core 不依赖 Stardew Valley。Runtime/GeneticsCore 负责组装权威服务。旧参考源码默认不参与生产编译，仅保留回归用途。

## 模块

Contracts、Definitions 定义身份、规则、染色体、位点及校验；Reproduction 负责分离、融合、授粉与发育；Expression 负责突变、互作、剂量与性状聚合；Engineering 负责遗传操作、承载物及资源配方；Lineage、History 负责祖先、世代、生命周期与批次来源；Persistence、Operations、Transactions 负责快照、计算日志、兑现及版本化事务；Integration 定义库存计划、前向恢复、宿主协议及客户端同步；Api 提供五组受限能力。内容加载与本地化分离稳定标识和展示文本。

## 运行流程

注册定义 → 冻结规则 → 创建或恢复存档 → 认证调用者 → 操作及材料授权 → 遗传计算与日志 → 准备兑现 → 验证真实库存 → 可恢复联合提交 → 发布事件。

仅可信宿主可访问可变候选状态。生产宿主须串行化写入、持久化恢复意图及随机密钥、认证联机身份、核验真实库存并在兑现时复查资源。玩家背包适配器将已绑定材料验证与映射未绑定候选发现分离。始祖登记现具有 Core 库存计划及 Host 联合事务原型，可原位绑定已有映射 Item 并保留原对象属性。存档加载时，Host 现只协调检查点与库存均精确匹配的提交后证据，或未持久化日志尾项的精确提交前证据；混合或未知状态进入隔离。 恢复地址验证还会将实体槽位占用状态与遗传库存联合扫描结果交叉核对，避免非空但未绑定的物品或 Crop 被误认为空槽。联合事务执行器现使用可测试的执行门禁，玩家槽位写入使用逆序补偿批次；注入测试覆盖执行器不确定状态、异常、原位绑定保留、部分写入及补偿失败。SMAPI Saving/Saved 回调现经过可测试的生命周期门禁：只有与成功检查点暂存配对的 Saved 才能解除会话冻结；暂存失败、Saved 缺失或重复 Saving 均保持 fail-closed。这不模拟 SMAPI 序列化，也不证明磁盘持久性。始祖登记现已接入主机玩家的存档加载和背包变化事件；真实 SMAPI 保存失败注入及实机验收仍待完成。种植现具有专用可恢复库存适配器，用于种子堆叠槽/作物槽联合计划；它核验持久恢复日志意图及基线，执行 Host 提供的实体变更委托，再将完整联合库存与 Core 投影核对。联合事务执行器支持按事务提供适配器工厂。实体变更委托现已通过按事务提供的适配器工厂接入执行器；执行器在实体修改前核验物理门禁，修改后重新扫描候选联合库存。Host 现通过 Harmony 接管具有显式映射的普通种子 `Object.placementAction` 入口，并将主机玩家的操作路由至 `SmapiPlantingTransaction`；被接管的原版方法返回 false，避免原版输入层重复扣减种子。当前不支持的 Host/农场工人端路径 fail-closed。这是代码接入，不代表实机或多人联机验收。Host 恢复日志已隔离文件系统边界，并在替换前持久刷新同目录临时文件；这只能保护日志证据，不能使游戏存档与库存原子化。可靠事件采用至少一次投递。

## 边界

核心不负责游戏界面、游戏资产配方、商店、天气、蜜蜂行为、NPC 喜好或科研成长。遗传效果处理器连接性状与游戏行为。内容包声明受支持的遗传数据，自定义游戏行为仍需代码。详细机制见 IMPLEMENTATION_BOUNDARY.md、JOINT_INVENTORY_RECOVERY.md、MULTIPLAYER_PROTOCOL.md。
