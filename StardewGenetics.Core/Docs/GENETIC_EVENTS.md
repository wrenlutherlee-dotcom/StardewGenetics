# Committed genetic events / 已提交遗传事件

Trusted hosts supply event drafts during transaction preparation. Commit receipts contain ordered events identified by transaction ID and index, with committed revision. Dispatcher only accepts newly committed results, isolates subscriber exceptions and returns delivery failures. Event type constants cover common genetic operations; extension types may use namespaced IDs.

可信宿主在事务准备时提供事件草稿。提交凭证携带有序事件，使用事务 ID 与索引作为身份并记录提交修订号。分发器仅处理新提交结果，隔离订阅异常并返回投递失败。常见遗传操作提供事件类型常量，拓展可使用命名空间 ID。

This is explicit host-driven dispatch, not automatic domain event generation or exactly-once delivery. Repeated calls with the same Committed result can redeliver. Durable receipt/outbox storage, subscriber cursors, retry and payload schemas remain pending. Hosts must include event semantics in request fingerprints. Tests added but not executed.

这是宿主显式驱动分发，不是自动领域事件生成或恰好一次投递。重复传入同一 Committed 结果仍可能重复投递。持久凭证/发件箱、订阅游标、重试及载荷契约待完成。宿主须将事件语义纳入请求指纹。已添加测试但未执行。
