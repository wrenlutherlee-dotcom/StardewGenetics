# Joint recovery tests / 联合恢复测试

Fault injection covers inventory rejection, core commit rejection, unknown inventory receipt, coordinator reconstruction and duplicate submission. The test doubles retain their state in memory; these tests do not simulate actual process termination, disk corruption or SMAPI save behavior.

故障注入覆盖库存拒绝、核心提交拒绝、未知库存回执、协调器重建及重复提交。测试替身在内存中保留状态，不模拟真实进程终止、磁盘损坏或 SMAPI 存档行为。
