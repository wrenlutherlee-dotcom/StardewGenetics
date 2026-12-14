# Physical inventory preconditions / 实体库存前置条件

PhysicalInventoryGuard compares a revision and exact observed slot records, including quantity, fingerprint, mapping and raw binding. Ordinary resource consumption requires an unbound item and sufficient quantity. Duplicate requirements and observations are rejected. Empty-slot assertions require a covered container, but the host must additionally verify the slot exists and is writable; container coverage alone does not prove slot capacity. Use fresh successful observations under serialized host access. This is a validation helper, not an atomic physical transaction or ownership check.

PhysicalInventoryGuard 比较版本与完整槽位观察记录，包括数量、指纹、映射及原始绑定。普通资源消耗要求未绑定物品且数量充足。拒绝重复前置条件及重复观察。空槽断言要求容器在覆盖范围内，但宿主还须确认槽位实际存在且可写，容器覆盖不代表槽位容量。须在宿主串行访问下使用最新成功观察结果。本工具仅校验，不执行原子实体事务或所有权认证。
