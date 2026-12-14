# Joint recovery tests / 联合恢复测试

Core fault injection covers inventory rejection, core commit rejection, unknown inventory receipt, coordinator reconstruction and duplicate submission. These coordinator test doubles retain state in memory; they do not simulate actual process termination, disk corruption or SMAPI save behavior.

Host journal persistence now uses an injectable file-system boundary. Production uses a same-directory temporary file, `Flush(true)`, and replacement. Tests inject failures after temporary-file flush, during replacement and during journal deletion, then reconstruct the journal to verify that uncertain evidence is preserved and never treated as a clean state. A physical temporary-directory test verifies journal reopen across instances.

These tests cover the recovery-journal file boundary only. They do not prove game-save durability, directory metadata durability on every filesystem, atomicity between the game save and player inventory, or automatic cross-session reconciliation. Those remain explicit integration gates.

Core 故障注入覆盖库存拒绝、核心提交拒绝、未知库存回执、协调器重建及重复提交。协调器测试替身在内存中保留状态，不模拟真实进程终止、磁盘损坏或 SMAPI 存档行为。

Host 恢复日志现使用可注入文件系统边界。生产实现采用同目录临时文件、`Flush(true)` 和文件替换。测试分别在临时文件持久刷新后、文件替换期间及日志删除期间注入失败，并重新构造日志对象，验证不确定证据会被保留，绝不会被误判为干净状态。另有真实临时目录测试验证不同实例间的日志重新打开。

这些测试只覆盖恢复日志文件边界，不证明游戏存档持久性、所有文件系统上的目录元数据持久性、游戏存档与玩家库存之间的原子性，也不代表自动跨会话恢复已经接入。上述内容仍是明确的集成门禁。
