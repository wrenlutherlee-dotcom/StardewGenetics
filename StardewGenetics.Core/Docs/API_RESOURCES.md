# Scoped resource queries / 作用域资源查询

IGeneticsResources exposes tracked material snapshots, lifecycle history, lineage nodes, ancestors and owner-local extension data. ResourceSession binds a save and host authorization callback. Ancestor queries check each returned node; a denied ancestor rejects the query. Closing revokes all issued capabilities.

IGeneticsResources 提供已追踪材料快照、生命周期历史、家系节点、祖先及所有者专属拓展数据。ResourceSession 绑定存档及宿主授权回调。祖先查询逐节点检查权限，任一祖先被拒绝则拒绝整个查询。关闭会话撤销全部已发出能力。

Read-only first stage. Genetic change history, paged search, batch split/merge, extension data writes through transactions and reference-level redaction remain pending. Returned material and lineage references may expose identifiers; host policy must account for this. No germplasm bank or gameplay inventory is implemented here. Tests added but not executed.

仅为只读第一阶段。遗传变化历史、分页检索、批次拆分合并、事务化拓展数据写入及引用级脱敏仍待完成。返回的材料及家系引用可能暴露标识符，宿主权限策略须考虑此点。此处不实现种质库或游戏库存。已添加测试但未执行。
