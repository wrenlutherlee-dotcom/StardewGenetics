# Genetic operations / 遗传操作

The registry validates input count, material kind and registered genetic definitions, snapshots inputs and outputs, and invokes registered handlers. Initial operations are copy, grant source exemption and revoke source exemption. Copy does not implicitly grant exemption in this prototype; the legacy engine does, so Base policy must be reviewed before migration. Host controls authorization, carriers, costs and consumption.

注册器验证输入数量、材料类别及遗传定义，对输入输出制作快照并调用注册处理器。初始操作为复制、解除来源限制及恢复限制。此原型复制不自动解除来源限制，旧引擎则会，迁移 Base 前需审核策略。宿主负责授权、承载物、费用和消耗。

Legacy GeneEditingService and chromosome operations remain available as reference, not wired to this registry. Cut/delete/insert/induce and phase-preserving separation require adapter work. Complete segregation must be an individual-to-gametes operation, not gamete splitting, per intended gameplay. Custom handlers are trusted code; no sandbox, exception normalization, transaction, permission enforcement or JSON operation loader yet. Build/tests not verified.

旧 GeneEditingService 及染色体操作仍作为参考，尚未接入注册器。剪切、删除、插入、诱导及保持相位的分离仍需适配。按目标玩法，完全分离应是个体到配子的操作，不是配子拆分。自定义处理器为可信代码；尚无沙箱、异常标准化、事务、权限强制及 JSON 操作加载。编译测试未验证。
