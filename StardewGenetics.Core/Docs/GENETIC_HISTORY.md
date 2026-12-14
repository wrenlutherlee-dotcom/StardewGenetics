# Genetic change history / 遗传变化历史

ChangeGenetics records actual structural changes on an existing active/stored material, preserving its MaterialId. Before/after snapshots, donor material IDs, operation ID, time and shared lifecycle sequence are retained unless history is Off. Identical structural records are rejected. Donor references must exist; donor consumption is separate. Entire tracked batch changes together.

ChangeGenetics 记录存在或存储材料的实际遗传结构变化，保持 MaterialId。除 Off 外保留前后快照、供体材料 ID、操作 ID、时间及共享生命周期序号。相同结构不重复记录。供体引用必须存在；供体消耗独立处理。当前整批材料同时变化。

Caller must provide the actual operation result and correct lineage reference. No automatic mutation/engineering hooks, partial batch edits, persistence, pruning, annotation-only events or cross-service transaction yet. Structural comparison is representation-sensitive. Tests not executed.

调用方必须提供真实操作结果及正确家系引用。尚无自动突变/工程钩子、部分批次编辑、持久化、清理、纯注解事件或跨服务事务。结构比较受数据表示方式影响。未执行测试。
