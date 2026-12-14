# Joint recovery tests / 联合恢复测试

Core fault injection covers inventory rejection, core commit rejection, unknown inventory receipt, coordinator reconstruction and duplicate submission. These coordinator test doubles retain state in memory; they do not simulate actual process termination, disk corruption or SMAPI save behavior.

Host journal persistence now uses an injectable file-system boundary. Production uses a same-directory temporary file, `Flush(true)`, and replacement. Tests inject failures after temporary-file flush, during replacement and during journal deletion, then reconstruct the journal to verify that uncertain evidence is preserved and never treated as a clean state. A physical temporary-directory test verifies journal reopen across instances. Additional Host tests capture a pre-transaction checkpoint fingerprint, then verify that a later loaded checkpoint plus matching after-inventory can confirm commit, while an exact pre-transaction checkpoint plus matching before-inventory can discard only the pending journal tail. A multi-intent test verifies rollback truncates only the unpersisted tail and preserves/re-confirms the earlier committed chain. Slot addresses must also be validated against the currently loaded inventory. Mismatched checkpoint, inventory or slot-address evidence is rejected.

These tests cover the recovery-journal file boundary only. These tests exercise the deterministic reconciliation logic using loaded-save evidence, but do not simulate the actual SMAPI serializer, operating-system process termination, directory metadata durability on every filesystem, or every crash point in the live game. Real save-failure and transaction-executor fault injection plus in-game acceptance remain explicit integration gates.

Core 故障注入覆盖库存拒绝、核心提交拒绝、未知库存回执、协调器重建及重复提交。协调器测试替身在内存中保留状态，不模拟真实进程终止、磁盘损坏或 SMAPI 存档行为。

Host 恢复日志现使用可注入文件系统边界。生产实现采用同目录临时文件、`Flush(true)` 和文件替换。测试分别在临时文件持久刷新后、文件替换期间及日志删除期间注入失败，并重新构造日志对象，验证不确定证据会被保留，绝不会被误判为干净状态。另有真实临时目录测试验证不同实例间的日志重新打开。新增 Host 测试记录事务前检查点指纹，并验证后续加载的检查点与提交后库存一致时可确认提交；事务前检查点与提交前库存一致时可丢弃未持久化的日志尾项。多事务测试验证回滚只截去未持久化尾项，并保留、重新确认此前已提交的事务链。槽位地址还必须通过当前加载背包的有效范围验证。检查点、库存或槽位地址证据不匹配时必须拒绝协调。

这些测试覆盖基于已加载存档证据的确定性协调逻辑，但不模拟真实 SMAPI 序列化器、操作系统进程终止、所有文件系统上的目录元数据持久性，也没有覆盖实机中的每个崩溃点。真实保存失败与事务执行器故障注入，以及游戏内验收，仍是明确的集成门禁。
