# Extension data / 拓展数据

Opaque string payloads are keyed by owner ID and key, with independent format version and optimistic revision. Writes require expected revision; downgrade is rejected. Unregistered owners are retained across unified save export/restore. Payload interpretation and migration belong to the extension. No automatic deletion.

不透明字符串载荷按所有者 ID 和键隔离，具有独立格式版本及乐观修订号。写入要求预期修订号，拒绝降级。未注册所有者的数据随统一存档保留。载荷解释与迁移由拓展负责。不自动删除。

Host must enforce owner authorization, payload size limits, serialized access and atomic save. This does not preserve missing species definitions or genetic records whose definitions are unavailable. No automatic migration callbacks. Tests added, not executed.

宿主必须执行所有者授权、载荷大小限制、串行访问及原子存档。本模块不解决缺失物种定义或无法解析的遗传记录。无自动迁移回调。已添加测试但未执行。
