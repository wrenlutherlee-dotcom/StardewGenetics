# Lifecycle persistence / 生命周期持久化

LifecycleSnapshot v1 exports tracked materials, event IDs (including suppressed history), lifecycle history, genetic changes and sequence. Restore requires an empty service and registered custom states/transitions. It validates references, ordering, timestamps and genetic snapshots before committing. Failed validation leaves the service empty.

LifecycleSnapshot v1 导出材料、事件 ID（含未显示的历史事件）、生命周期历史、遗传变化及序号。恢复要求空服务及预先注册的自定义状态/转换。提交前校验引用、顺序、时间及遗传快照。校验失败保持空服务。

This is an in-memory snapshot boundary, not a disk writer. Full event replay consistency, JSON round-trip, cross-service lineage validation, pruning and atomic save integration remain pending. Event IDs are retained without pruning. Tests not executed.

这是内存快照边界而非磁盘写入器。完整事件重放一致性、JSON 往返、跨服务家系校验、裁剪及原子存档接入仍待完成。事件 ID 暂不裁剪。未运行测试。
