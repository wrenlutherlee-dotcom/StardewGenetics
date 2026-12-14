# Material authorization / 材料授权

OperationSession and GeneticsApiSession accept a host material authorization callback. Each structurally valid engineering input and reproduction parent record is checked before calculation, including retries. Denied requests do not enter the journal. The optional callback preserves trusted offline test callers; a production host must supply it and compare full records against authoritative ownership and inventory. This is not an inventory reservation, fulfillment authorization or authenticated parent-instance check.

操作会话及 API 会话新增宿主材料授权回调。工程输入和生殖亲本通过结构校验后、计算前逐一授权，重试亦检查。拒绝请求不进入日志。可选回调保留可信离线测试调用；生产宿主必须提供回调并依据权威库存、所有权核对完整记录。此机制不等于库存预留、兑现授权或亲本实例身份认证。
