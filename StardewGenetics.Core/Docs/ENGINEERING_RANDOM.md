# Engineering random isolation / 工程随机数隔离

Journaled engineering allocates a calculation-local random source only for new requests. Built-in induction and segregation use that source instead of the shared registration-time fallback. Reused and conflicting requests do not allocate randomness. Direct registry execution retains its existing fallback for Alpha callers. The host random factory must return independent instances. This is not deterministic replay after a discarded transaction or process crash; durable results or host-derived seeds are still needed.

日志化工程仅为新请求分配计算级随机源。内置诱导和分离优先使用该随机源，不再共享注册时的备用随机实例。重复及冲突请求不分配随机源。Alpha 直接注册表调用仍保留备用行为。宿主随机工厂必须返回独立实例。本机制尚不能保证事务丢弃或进程崩溃后的确定性重放，仍需持久化结果或宿主派生种子。
