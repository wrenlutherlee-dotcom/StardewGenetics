# Effective reproduction settings / 有效生殖配置

FreezeRules captures natural segregation options for each registered species and birth mutation triggers for each registered reproduction rule before closing registries. Invalid natural segregation options abort before freezing. Frozen runtime kernels and offspring development read captured values rather than mutable host delegates. Before freeze the existing dynamic behavior remains available for Alpha tests.

FreezeRules 在关闭注册表前捕获每个已注册物种的自然分离参数及每条生殖规则的出生突变触发器。无效自然分离配置在冻结前拒绝。冻结后的运行时遗传内核及子代发育读取快照，不再读取可变宿主委托。冻结前保留 Alpha 测试所用动态行为。

This snapshot covers reproduction settings only. It does not yet hash every registry or isolate engineering randomness. Tests added; CI pending.

此快照仅覆盖生殖配置，尚未对全部注册表计算哈希或隔离工程随机数。新增测试，等待 CI。
