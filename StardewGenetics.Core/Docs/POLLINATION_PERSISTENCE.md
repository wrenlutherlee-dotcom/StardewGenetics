# Pollination persistence / 授粉持久化

PollinationSnapshot v1 stores pending pollen snapshots and consumed/expired transfer IDs. Restore into an empty service validates species, rule, relationship, schema, time and unique IDs before committing. It never rerolls pollen. Export and returned transfer results are defensive snapshots. Expiration uses host time after restore.

PollinationSnapshot v1 保存待受精花粉快照及已消耗/过期传递 ID。恢复至空服务前校验物种、规则、亲本关系、结构、时间及唯一 ID。不重新抽取花粉。导出及传递结果使用防御性快照。恢复后由宿主时间处理过期。

This is standalone persistence; unified CoreSaveState integration, lineage cross-validation, transactional fertilization, consumed-ID pruning and rule revision checks remain pending. No build/test execution.

这是独立持久化；统一 CoreSaveState 接入、家系交叉校验、受精事务、已消耗 ID 裁剪及规则修订检查仍待完成。未执行编译测试。
