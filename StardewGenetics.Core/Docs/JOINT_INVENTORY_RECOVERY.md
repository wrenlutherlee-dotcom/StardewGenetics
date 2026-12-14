# Joint inventory recovery / 联合库存恢复

The optional coordinator persists a pending intent before applying inventory, checks a durable adapter receipt, commits the core candidate and clears the intent only after both sides confirm. Recovery never guesses whether inventory was applied. Unknown or conflicting states require intervention. The host must serialize all writes, block gameplay during pending recovery, provide durable intent storage and an inventory adapter with atomic mutation plus receipt. Exceptions leave the intent for recovery. This is a forward recovery protocol, not atomic visibility, rollback or a concrete SMAPI implementation. Do not enable it with an adapter unable to meet these contracts.

可选协调器先持久化待处理意图，再应用库存、检查持久适配器回执、提交核心候选状态，双方确认后才清除意图。恢复不猜测库存是否已应用，未知或冲突状态需要干预。宿主必须串行化所有写入、恢复期间阻止玩法操作，并提供持久意图存储及库存变更与回执原子提交能力。异常保留意图供恢复。本机制是前向恢复协议，不是原子可见性、回滚或具体 SMAPI 实现。不满足契约的适配器不得启用。
