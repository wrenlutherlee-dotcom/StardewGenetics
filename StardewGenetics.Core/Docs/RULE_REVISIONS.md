# Rule revisions / 规则修订

ContentFingerprint hashes parsed pack declarations with sorted object keys and pack IDs; array order is retained to preserve phase and rule order. Successful loading returns ContentRevision. Manifest versions are included conservatively. External translation files are not included. RuntimeRevision combines this with host-declared component IDs, versions and fingerprints.

ContentFingerprint 对解析后的内容包声明计算哈希，排序对象键及内容包 ID，保留数组顺序以保护相位和规则顺序。成功加载返回 ContentRevision。保守纳入清单版本，不纳入外部翻译文件。RuntimeRevision 再结合宿主声明的组件 ID、版本及指纹。

This is not a complete effective-rule fingerprint or global freeze. Host must include all code registrations, effective settings, bindings, handlers and adapters, and prevent changes after revision creation. Do not use this alone as proof of multiplayer compatibility. Existing material schema fingerprints remain separate. Tests added but not executed.

这不是完整有效规则指纹或全局冻结。宿主必须纳入所有代码注册、有效设置、绑定、执行器及适配器，并阻止生成修订号后的变更。不可仅凭此证明联机兼容。现有材料结构指纹保持独立。已添加测试但未执行。
