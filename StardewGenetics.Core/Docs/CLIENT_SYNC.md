# Client synchronization / 客户端同步

The host constructs authorized resource views for each scope. Differences contain upserts and removals and require an exact base revision. A client cache rejects mismatched scope, handshake, stale snapshots and out-of-order deltas; reconnect can replace the cache with a complete view. Scope must change when authorization changes without a core revision change; the host must clear/recreate the client cache and authenticate all messages. Resource payloads are opaque and must be filtered by the host. No transport, chunking, size limits or automatic projection is implemented here.

宿主按授权范围构建资源视图。差量包含新增更新及删除，要求基础版本精确匹配。客户端缓存拒绝范围或握手不一致、旧快照及乱序差量；重连可替换为完整视图。权限变化而核心版本不变时必须更换范围，宿主须清空或重建客户端缓存并验证所有消息。资源载荷不透明，由宿主过滤。尚未实现传输、分块、大小限制及自动投影。
