# Transaction checkpoint / 事务检查点

TransactionCheckpoint v1 combines a core snapshot with committed receipts and event payloads. The codec validates receipt identities, unique revisions, revision bounds and event indices. The in-memory store exports and restores checkpoints after host state validation. The host must atomically persist the entire checkpoint; export alone is not durable storage. Inventory atomicity, event delivery cursors, receipt pruning and disk crash recovery remain open.

TransactionCheckpoint v1 将核心快照与已提交回执及事件载荷统一保存。编码器验证回执身份、唯一修订号、修订范围和事件序号。内存存储支持导出并在宿主状态校验后恢复检查点。宿主必须原子持久化整个检查点；仅导出不等于持久化。库存原子性、事件投递游标、回执清理和磁盘崩溃恢复仍待实现。
