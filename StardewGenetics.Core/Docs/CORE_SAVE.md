# Unified core save / 统一核心存档

CoreSaveSnapshot v1 groups lineage and lifecycle snapshots under a host save ID and revision. Restore constructs fresh candidate services, validates each snapshot and all current/historical lineage references, and returns a new state only on success. Unknown or mixed references without a node are permitted; known references require a matching node. CoreSaveCodec provides JSON serialization and envelope decoding; decoding alone does not validate contents.

CoreSaveSnapshot v1 将家系和生命周期快照归入宿主存档 ID 与修订号。恢复构造独立候选服务，校验各快照及当前/历史家系引用，成功才返回新状态。未知或混合来源允许无节点，已知家系必须匹配节点。CoreSaveCodec 提供 JSON 编解码；解码不等于内容校验。

Host must serialize access, register custom lifecycle states before restore, atomically write and replace state, enforce revision ordering and preserve failed raw saves. Pollination, operation journals, batch provenance and extension state are not included yet. No disk IO or SMAPI dependency. Round-trip test added but not executed.

宿主负责串行访问、恢复前注册自定义状态、原子写入及替换状态、修订顺序和失败原始存档保留。授粉、运算日志、批次来源及拓展状态暂未纳入。不依赖磁盘 IO 或 SMAPI。已添加往返测试但未运行。
