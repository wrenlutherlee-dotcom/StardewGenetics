# Committed calculations / 计算日志事务化

Optional CommittedCalculations restores the authoritative snapshot, calculates once on an isolated candidate, commits the journal with revision CAS, and returns new results only after commit. Repeated requests reuse persisted entries. Engineering and reproduction have separate transaction ID domains. Hosts must serialize calls, reserve the calculation transaction namespace, block writes during inventory recovery and supply deterministic request randomness if retries must preserve uncommitted outcomes. This does not consume resources or authorize material ownership. Existing transient calculation APIs remain available when the host does not opt in.

可选 CommittedCalculations 恢复权威快照，在隔离候选状态中计算一次，以版本比较交换提交日志，仅在提交成功后返回新结果。重复请求复用持久条目。工程与生殖使用独立事务 ID 域。宿主必须串行调用、保留计算事务命名空间、库存恢复期间禁止写入；若要求未提交结果重试一致，须提供确定性请求随机源。本机制不消耗资源，也不验证材料所有权。宿主未接入时仍保留临时计算方式。
