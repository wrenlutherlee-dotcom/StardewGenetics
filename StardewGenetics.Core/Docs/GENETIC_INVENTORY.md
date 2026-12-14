# Genetic inventory adapter / 遗传库存适配

The adapter contract identifies a genetic batch by adapter, container and slot. A snapshot has a revision; plans compare old slot values and revision before projecting changes. One material ID may occupy only one slot within a snapshot; splitting requires a new core batch ID. Lifecycle matching checks referenced material quantities and active/stored state. Unlisted materials are not assumed lost. The host implements actual inventory capacity, access, item compatibility, atomic application and durable idempotence. This contract does not yet coordinate core and external inventory commits, nor detect duplicates across separate adapters.

适配契约以适配器、容器和槽位定位遗传批次。快照携带修订号；计划比较旧槽位和修订号后生成候选变化。同一快照中一个材料 ID 只能占一个槽位，拆分须创建新的核心批次 ID。生命周期匹配检查引用材料数量及活动/存储状态，不将未列出的材料视为丢失。宿主负责真实容量、权限、物品兼容性、原子应用及持久幂等。尚未协调核心与外部库存联合提交，也未检测跨适配器重复。
