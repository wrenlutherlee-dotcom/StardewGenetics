# Save-bound session / 存档绑定会话

The host uses an in-memory transaction store restored from SMAPI save data (genetics-checkpoint). Saving captures state and receipts together; returning to title discards unsaved session state. The previous development external checkpoints are not imported or deleted. The installation secret remains separate. SMAPI save data and vanilla inventory crash/backup atomicity are not established by this change. Verify actual save, rollback, backup restore, missing secret and save failure behavior before enabling gameplay writes. No inventory or public save API is enabled.

宿主从 SMAPI 存档数据 genetics-checkpoint 恢复内存事务存储，Saving 捕获状态及回执，返回标题丢弃未保存会话。旧开发外部检查点不导入也不删除。安装密钥仍独立保存。本次修改不证明 SMAPI 存档数据与原版库存具有崩溃或备份原子性。开放玩法写入前必须实测保存、回档、备份恢复、密钥丢失及保存失败行为。未开放库存或存档级公共 API。
