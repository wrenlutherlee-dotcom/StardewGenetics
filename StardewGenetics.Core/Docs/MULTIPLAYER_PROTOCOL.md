# Multiplayer protocol / 多人联机协议

The Alpha host gate checks protocol, save identity and runtime revision, authenticates requests through a host-supplied authorization callback, scopes request IDs to trusted peer identity, checks revisions and reuses committed receipts. The host executor must validate payloads, ownership and actual resources, and commit with the supplied ID and fingerprint. All calls must be serialized by the host. Payload text is hashed verbatim. This is not a network transport, client synchronization, rate limiter or SMAPI implementation. Recovery blocks new requests.

Alpha 宿主入口检查协议、存档身份及运行时修订号，通过宿主授权回调验证请求，按可信玩家身份隔离请求 ID，检查版本并复用已提交回执。宿主执行器必须校验载荷、所有权及真实资源，并使用提供的 ID 和指纹提交。所有调用由宿主串行执行。载荷文本按原文计算哈希。尚不包含网络传输、客户端同步、限流或 SMAPI 实现。恢复期间阻止新请求。
