# Core transaction boundary / 核心事务边界

Prepare restores an isolated candidate, applies a trusted host callback, exports and validates the next revision. Commit uses an atomic compare-and-swap store contract for snapshot and receipt. Repeated ID/fingerprint returns the existing receipt; stale revisions conflict. In-memory reference store serializes snapshots to avoid mutable aliases.

Prepare 恢复独立候选状态，执行可信宿主回调，导出并校验下一修订。Commit 使用原子比较交换存储契约同时保存快照与凭证。相同 ID/指纹复用凭证，过期修订冲突。内存参考存储通过序列化避免可变引用共享。

Not a distributed inventory transaction: durable storage, receipt persistence, trusted prepared-plan ownership, inventory compensation, random calculation retention after rejected candidates and event dispatch remain pending. Callbacks must not mutate external state. Full snapshot copying is a correctness-first prototype, not a performance target. Tests added but not executed.

并非跨库存分布式事务：持久存储、凭证持久化、可信计划所有权、库存补偿、拒绝候选后的随机计算保留及事件分发仍待完成。回调不得修改外部状态。完整快照复制是正确性优先的原型，并非性能目标。已添加测试但未执行。
