# Lineage persistence / 家系持久化

Version 1 snapshots export nodes sorted by ID. Restore accepts only an empty service and validates version, registered species, unique IDs, parent references, operation arity, known generations and acyclic ancestry before importing. Duplicate self-parent references are allowed for self-fertilization. Failed validation leaves the service empty.

版本 1 快照按 ID 导出节点。仅允许恢复至空服务；导入前验证版本、注册物种、唯一 ID、亲本引用、操作亲本数量、已知世代及无环祖先关系。自交允许重复亲本引用。校验失败保持服务为空。

Host serialization and atomic disk storage are not implemented. Family transition policy provenance, record-reference cross-validation and lifecycle integration remain pending. Tests not executed.

宿主序列化及磁盘原子存储尚未实现。家系转换策略来源、记录引用交叉验证及生命周期接入仍待处理。未执行测试。
