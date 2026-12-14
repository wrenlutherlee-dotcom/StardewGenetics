# Material merge / 材料合并

GeneticEquivalence compares species, schema, kind, ploidy and sorted whole-homolog signatures including missing slots. Whole homolog permutations are equivalent; phase changes are not. Unknown phase is rejected. MaterialMergeService prepares a fresh untracked result, with exact lineage or mixed lineage and unknown generation. Permissions, abnormalities, modifications and rule fingerprint must agree. Additional custom constraints may restrict merging. No reproduction or generation advancement occurs.

GeneticEquivalence 比较物种、结构、类别、倍性及包含缺失位置的完整同源染色体签名。整体副本置换等价，连锁相位变化不等价。未知相位拒绝。MaterialMergeService 准备未登记结果，保留一致家系或标记混合家系及未知世代。权限、异常、修改记录和规则指纹必须一致。可附加自定义限制。不发生繁殖或世代增加。

ExactRecord ignores material identity and homolog numbering; SameLineage currently requires equal lineage references, not merely family ID. Origin is cleared in merged result; source IDs are returned for host provenance. No inventory/quantity changes, split implementation, lifecycle transaction or mixed lineage node registration yet. Tests not executed.

ExactRecord 忽略材料身份及同源副本编号；SameLineage 当前要求家系引用完全一致，而非仅家系 ID。合并结果清除 Origin，返回来源材料 ID 供宿主追溯。尚无背包/数量变化、拆分实现、生命周期事务或混合家系节点登记。未运行测试。
