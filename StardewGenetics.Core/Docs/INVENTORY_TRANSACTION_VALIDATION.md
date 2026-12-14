# Joint candidate validation / 联合候选校验

InventoryTransactionValidation checks the transaction identity, save revision, inventory revision, original slot quantities and candidate lifecycle quantities before any external write. Removed batches must no longer be active or stored in this single-adapter view. Cross-adapter moves require a future combined view. This deliberately does not sequentially commit two independent stores or claim atomicity. A host must supply a genuine joint commit or a recoverable protocol.

InventoryTransactionValidation 在任何外部写入之前校验事务身份、存档版本、库存版本、原槽位数量及候选生命周期数量。单适配器视图中移除的批次不得继续处于活动或存储状态。跨适配器转移需要后续联合视图。此模块刻意不顺序提交两个独立存储，也不声称具备联合原子性。宿主必须提供真正的联合提交或可恢复协议。
