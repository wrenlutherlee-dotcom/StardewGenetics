# Genetic annotations / 遗传附加信息

Records now carry observed abnormalities, permission IDs, modification history and optional origin references. Recorded random outcomes can be serialized without rerolling. Structural abnormalities, viability and fertility evaluation remain separate. The permission registry recognizes source-restriction exemption and permits registration of additional IDs; registration alone grants no algorithmic effect. Set requires caller authorization, which is not yet implemented. Permissions are gamete-only in this prototype and are not inherited automatically.

遗传记录新增已发生异常、权限 ID、操作历史及可选来源引用。随机结果可序列化而不重新抽取。结构异常、存活和生殖能力另行判定。权限注册支持解除来源限制及额外 ID，但注册本身不产生算法效果。Set 依赖调用者授权，目前尚未实现授权层。本原型权限仅用于配子，不自动遗传。

No fusion or offspring identity resolution is implemented here. The reference adapter does not yet round-trip annotations. Origin references require a future stable record identity and lineage service. No production persistence codec or immutable annotation snapshot is implemented. Build/tests not verified.

本次未实现融合及后代身份解析。参考适配器尚不能往返转换附加信息。来源引用仍需稳定记录身份和家系服务。尚无正式持久化编码器及附加信息不可变快照。编译测试未验证。
