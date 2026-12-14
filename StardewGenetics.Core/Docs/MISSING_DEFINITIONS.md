# Missing definition protection / 缺失定义保护

ProtectedSaveLoader retains the original serialized save and reports missing or changed definitions. No writable core state is returned unless full restore succeeds. Reinstall the pack or restore compatible definitions and retry the same raw save. Invalid data and wrong save IDs also retain the original. Preview regeneration remains a separate explicit recovery policy.

ProtectedSaveLoader 保留原始序列化存档并报告缺失或变化的定义。完整恢复成功前不返回可写核心状态。重新安装内容包或恢复兼容定义后可重试原始存档。无效数据及错误存档 ID 同样保留原文。预览版重新生成仍是独立的显式恢复策略。

Conservative whole-core suspension is intentional for this prototype; selective quarantine and continued operation of unaffected species are not implemented. Missing definitions do not prove the remaining data is valid. Host must use this loader and prevent overwriting protected saves. Tests added but not executed.

原型采用保守的整个核心暂停策略；尚未实现按物种隔离及无关物种继续运行。缺失定义不证明其余数据有效。宿主必须使用该加载器并禁止覆盖受保护存档。已添加测试但未执行。
