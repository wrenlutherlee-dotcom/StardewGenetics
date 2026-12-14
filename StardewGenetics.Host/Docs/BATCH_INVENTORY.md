# Batch inventory planning / 批次库存规划

BatchInventoryPlan projects partial splitting and full merging with fresh output IDs, quantity conservation, slot uniqueness and maximum stack size for merging. It does not authorize genetic equivalence or mutate lifecycle state. Host must prepare matching LifecycleService operations in a candidate core transaction, validate the projected inventory against that candidate, and verify actual item compatibility, physical capacity, ownership and guards before joint commit. Partial merges require a separate split. No Harmony patches or physical writes enabled.

BatchInventoryPlan 规划部分拆分及完整合并，要求新批次 ID、数量守恒、槽位唯一，并校验合并堆叠上限。不负责遗传等价性授权，也不修改生命周期。宿主须在候选核心事务中准备对应 LifecycleService 操作，验证候选库存与候选核心一致，并在联合提交前检查实际物品兼容性、实体容量、所有权及前置条件。部分合并须先拆分。未启用 Harmony 补丁或实体写入。
