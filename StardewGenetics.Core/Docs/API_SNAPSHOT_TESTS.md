# API snapshot tests / API 快照测试

Regression coverage checks that mutable caller inputs cannot change tracked material, returned gene lists and product collections reject mutation, and replayed calculations retain their original result. The production smoke project now also includes the recent material, fulfillment and lineage authorization tests. This is targeted coverage, not proof of immutability of every public type.

新增回归测试验证调用者可变输入不会污染已登记材料，返回的基因列表和产物集合拒绝修改，计算重试保留原始结果。独立生产测试同时纳入近期材料、兑现和家系授权测试。此为专项覆盖，不代表全部公共类型均已证明不可变。
