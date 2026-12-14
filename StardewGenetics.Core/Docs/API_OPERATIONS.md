# Scoped calculation API / 作用域计算接口

IGeneticsOperations exposes journaled engineering and direct reproduction calculations. OperationSession binds a save, trusted owner, host authorization callback and rule revision. Owner-prefixed request IDs isolate journals. Closing revokes issued capabilities. Results are calculations, not inventory or transaction receipts.

IGeneticsOperations 提供日志化工程及直接生殖计算。OperationSession 绑定存档、可信所有者、宿主授权回调及规则修订。所有者前缀隔离请求日志。关闭会话撤销已发出能力。结果仅为计算，不是库存或事务凭证。

Calculation writes journals; it is not a pure preview or permission to commit. Host must authenticate owners, verify actual material ownership and inventory, enforce quotas and use trusted transaction plans. No arbitrary resolver or transaction callback is exposed. Pollination, recipe preparation, commit capability and stable error contracts remain pending. Tests added but not executed.

计算会写入日志，并非纯预览或提交授权。宿主必须确认所有者身份、验证实际材料归属及库存、限制调用量并使用可信事务计划。不公开任意解析器或事务回调。授粉、配方准备、提交能力及稳定错误契约待完成。已添加测试但未执行。
