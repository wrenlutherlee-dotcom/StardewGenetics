# Property application / 属性应用

PropertyApplication reads the authoritative target, checks the complete before-image, skips unchanged plans, invokes a compare-and-apply adapter and verifies the resulting values. Uncertain or partial writes return RecoveryRequired without automatic retry. The adapter must provide atomic compare-and-apply under a host write gate. This contract does not implement Stardew property access, rollback, durable recovery or integration with genetic inventory transactions. The host must authorize the subject and validate trusted action plans before invoking it.

PropertyApplication 读取权威目标、比较完整写入前状态、跳过无变化计划、调用比较后写入适配器并验证结果。不确定或部分写入返回 RecoveryRequired，不自动重试。适配器须在宿主写入锁内提供原子比较后写入。本契约尚未实现星露谷属性访问、回滚、持久恢复或与遗传库存事务的集成。调用前宿主须授权目标并验证可信动作计划。
