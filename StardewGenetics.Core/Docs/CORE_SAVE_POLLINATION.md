# Unified pollination state / 统一授粉状态

CoreSaveSnapshot now optionally includes PollinationSnapshot. A host supplies a factory for a fresh configured PollinationService when creating or restoring CoreSaveState. A saved pollination section cannot be silently dropped if the factory is missing. Pending pollen lineage is cross-validated, and protected loading checks missing pollen and recipient definitions. The factory must return a new isolated instance, not a live service.

CoreSaveSnapshot 新增可选授粉快照。宿主创建或恢复 CoreSaveState 时提供全新且已配置的 PollinationService 工厂。存在授粉快照但缺少工厂时拒绝恢复，不静默丢弃。待受精花粉家系参与交叉校验，保护加载检查花粉及受体定义缺失。工厂必须返回独立新实例，不得返回正在运行的服务。

Missing reproduction rules still cause restore rejection with raw data preserved, rather than a specialized missing-rule diagnosis. Fertilization transaction and journal integration remain pending. Added a no-silent-drop regression test; not executed.

缺失生殖规则仍拒绝恢复并保留原文，暂不提供专门的缺失规则诊断。受精事务与运算日志仍待接入。新增防静默丢弃回归测试，未执行。
