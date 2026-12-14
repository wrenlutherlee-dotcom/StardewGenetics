# Joint recovery tests / 联合恢复测试

Core fault injection covers inventory rejection, core commit rejection, unknown inventory receipt, coordinator reconstruction and duplicate submission. These coordinator test doubles retain state in memory; they do not simulate actual process termination, disk corruption or SMAPI save behavior.

Host journal persistence now uses an injectable file-system boundary. Production uses a same-directory temporary file, `Flush(true)`, and replacement. Tests inject failures after temporary-file flush, during replacement and during journal deletion, then reconstruct the journal to verify that uncertain evidence is preserved and never treated as a clean state. A physical temporary-directory test verifies journal reopen across instances. Additional Host tests capture a pre-transaction checkpoint fingerprint, then verify that a later loaded checkpoint plus matching after-inventory can confirm commit, while an exact pre-transaction checkpoint plus matching before-inventory can discard only the pending journal tail. A multi-intent test verifies rollback truncates only the unpersisted tail and preserves/re-confirms the earlier committed chain. Slot addresses must also be validated against the currently loaded inventory. Mismatched checkpoint, inventory or slot-address evidence is rejected.

The Host transaction boundary now has a pure fault-injection seam used by production slot writes and the joint transaction executor. Tests verify in-place binding preserves the original item reference and unrelated ModData; a later slot failure rolls back earlier bindings and restores replaced slot references in reverse order; a conflicting binding or failed compensation returns RecoveryRequired. Executor-gate tests cover uncertain coordinator results, thrown commit failures, checkpoint mismatch after commit, unconfirmed journal blocking, re-entry and session-unavailable behavior.

These tests exercise deterministic Host logic but do not instantiate StardewValley Item/Farmer objects or simulate the actual SMAPI serializer, operating-system process termination, directory metadata durability on every filesystem, or every crash point in the live game. Real SMAPI save-failure injection and in-game acceptance remain explicit integration gates.

Core 故障注入覆盖库存拒绝、核心提交拒绝、未知库存回执、协调器重建及重复提交。协调器测试替身在内存中保留状态，不模拟真实进程终止、磁盘损坏或 SMAPI 存档行为。

Host 恢复日志现使用可注入文件系统边界。生产实现采用同目录临时文件、`Flush(true)` 和文件替换。测试分别在临时文件持久刷新后、文件替换期间及日志删除期间注入失败，并重新构造日志对象，验证不确定证据会被保留，绝不会被误判为干净状态。另有真实临时目录测试验证不同实例间的日志重新打开。新增 Host 测试记录事务前检查点指纹，并验证后续加载的检查点与提交后库存一致时可确认提交；事务前检查点与提交前库存一致时可丢弃未持久化的日志尾项。多事务测试验证回滚只截去未持久化尾项，并保留、重新确认此前已提交的事务链。槽位地址还必须通过当前加载背包的有效范围验证。检查点、库存或槽位地址证据不匹配时必须拒绝协调。

Host 事务边界现增加纯故障注入接口，并由生产槽位写入和联合事务执行门禁实际调用。测试验证原位绑定保留原 Item 引用及其他 ModData；后续槽位失败时按逆序撤销此前绑定并恢复已替换槽位引用；绑定冲突或补偿失败返回 RecoveryRequired。执行门禁测试覆盖协调器不确定结果、核心提交异常、提交后检查点不匹配、未确认日志阻止后续事务、重入和会话不可用。

这些测试验证确定性的 Host 逻辑，但不实例化真实 StardewValley Item/Farmer，也不模拟真实 SMAPI 序列化器、操作系统进程终止、所有文件系统上的目录元数据持久性或实机每个崩溃点。真实 SMAPI 保存失败注入和游戏内验收仍是明确门禁。


## Save callback lifecycle / 保存回调生命周期

The production Host now routes Saving/Saved through `HostSaveLifecycle`. Tests cover successful stage followed by Saved, staging exceptions, a missing Saved callback followed by another Saving, an unpaired/late Saved, duplicate Saved and explicit failure. The invariant is fail-closed: only one successfully staged save paired with its completion callback can release the save gate. This is a deterministic state-machine test; it does not execute SMAPI's real save pipeline or prove disk durability.

生产 Host 现通过 `HostSaveLifecycle` 路由 Saving/Saved。测试覆盖成功暂存后收到 Saved、暂存异常、缺失 Saved 后再次 Saving、无配对/迟到 Saved、重复 Saved 及显式失败。核心不变量是 fail-closed：只有成功暂存且收到对应完成回调，才能解除保存门禁。这是确定性状态机测试，不执行 SMAPI 真实保存流程，也不证明磁盘持久性。
