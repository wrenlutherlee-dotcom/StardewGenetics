# Reliable events / 可靠事件投递

Committed receipt events serve as the retained outbox. ReliableEventDelivery maintains independent subscriber cursors and processes events in revision/index order, stopping on failure. The host persists each acknowledged cursor snapshot through the callback. Restore resumes after the last acknowledged event. Delivery is at least once, not exactly once: handlers must deduplicate using transaction ID and event index, particularly if a crash occurs after a side effect but before cursor persistence. Cursor storage is host-provided and must be scoped to the same save; receipt pruning and integration with the public subscription dispatcher remain open.

已提交回执事件作为保留的事件发件箱。ReliableEventDelivery 维护独立订阅者游标，按修订号和事件序号处理，失败即停止。宿主通过回调持久化每次确认后的游标快照。恢复后从最后确认事件之后继续。采用至少一次投递而非恰好一次：处理器必须按事务 ID 和事件序号去重，尤其是副作用完成但游标尚未保存时发生崩溃的情况。游标存储由宿主提供且必须绑定同一存档；回执清理及公共订阅分发器集成仍待实现。
