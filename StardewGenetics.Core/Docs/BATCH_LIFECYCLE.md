# Batch lifecycle / 批次生命周期

LifecycleService supports splitting, whole-batch merging and partial consumption with distinct material and event IDs. Splits preserve genetics and lineage. Merges use MaterialMergeService, preserve old batches as consumed records and require matching active/stored states. Terminal records retain historical quantity, not available stock. All checks precede mutations; use a candidate CoreSaveState transaction for rollback and persistence. History detail records source/target IDs; Off history omits these entries. No game inventory operations or public API exposure yet.

LifecycleService 支持拆分、整批合并及部分消耗，使用独立材料和事件 ID。拆分保留遗传与家系；合并使用 MaterialMergeService，旧批次保留为已消耗记录，要求相同活动或存储状态。终止记录数量为历史数量而非可用库存。修改前完成校验；通过候选 CoreSaveState 事务实现回滚及持久化。历史详情记录来源和目标 ID；Off 级别不保留这些记录。尚未接入游戏库存或公共 API。
