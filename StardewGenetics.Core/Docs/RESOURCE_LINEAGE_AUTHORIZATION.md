# Related resource authorization / 关联资源授权

Lineage reads now authorize each returned direct parent ID, and material reads authorize the referenced lineage node. Unauthorized linked records reject the whole query. Existing snapshots remain defensive. This does not redact arbitrary extension payloads, history detail strings or annotation references; hosts must authorize those payloads as a whole.

家系读取逐一授权返回的直接亲本 ID，材料读取授权其关联家系节点。关联记录无权读取时拒绝整个查询，保留防御性快照。此机制不自动脱敏任意拓展载荷、历史详情字符串或遗传注解引用，宿主仍需整体授权这些内容。
