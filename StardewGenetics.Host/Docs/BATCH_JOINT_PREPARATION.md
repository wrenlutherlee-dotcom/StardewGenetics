# Joint batch preparation / 批次联合准备

BatchJointPreparation creates matching core and genetic inventory candidates for split or full merge, validates both against the current lifecycle, and returns a JointInventoryIntent without committing. The fingerprint includes rules, slot plan, time and policy. The host must still authenticate the request, check physical guards and actual stack compatibility, and use a recoverable joint adapter. A null result includes stale, invalid and already committed requests; receipt lookup remains the host's responsibility.

BatchJointPreparation 为拆分或完整合并生成相匹配的核心与遗传库存候选状态，校验当前生命周期并返回 JointInventoryIntent，不提交。指纹包含规则、槽位计划、时间及策略。宿主仍须认证请求、检查实体前置条件与实际堆叠兼容性，并使用可恢复联合适配器。空结果包括过期、无效及已提交请求，凭证查询仍由宿主负责。
