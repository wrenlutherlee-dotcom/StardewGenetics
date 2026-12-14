# Registered fusion policy / 注册融合策略

ReproductionDefinition optionally declares FusionPolicy. Both direct reproduction and pollination fertilization pass the registered policy to GameteFusion. Clonal rules cannot declare a fusion policy; nonpositive offspring limits are rejected at registration. Missing policy preserves existing defaults.

ReproductionDefinition 可声明 FusionPolicy。直接生殖和授粉受精均将注册策略传给 GameteFusion。克隆规则不能声明融合策略；非正数子代上限在注册时拒绝。未配置时保持原默认行为。

Added an integration test for both paths. Manual engineering fusion remains a separate caller-selected policy. Parent-relative limits, persistence and sparse fusion remain pending. No build/test execution.

新增两条路径的集成测试。人工工程融合仍由调用方选择策略。相对亲本限制、持久化及稀疏融合待处理。未执行编译测试。
