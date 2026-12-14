# Sparse locus editing / 稀疏位点编辑

Cut extracts one allele fragment retaining its original homolog index and source identity. Delete removes the selected allele without shifting other copies. Insert fills an empty homolog slot using an explicitly selected, source-exempt donor of the same schema. Dense lists are restored when all slots are filled. No implicit universal permission is granted.

剪切提取一个等位基因片段，保留原同源副本索引及来源身份。删除不移动其他副本。插入使用同结构且具来源豁免的供体填补指定空位。填满后恢复连续列表。不自动授予万能权限。

Cut returns only the selected fragment; source consumption is a recipe policy, not a conservation guarantee across separate requests. Insert returns the repaired target only; donor consumption is host policy. The fragment retains the source chromosome counts as positional context, not a claim of intact chromosomes. Abnormality recalculation, fragment-specific capacity, transaction, provenance and build verification remain pending.

剪切仅返回选中片段；源材料消耗由配方决定，不保证跨请求守恒。插入仅返回修复目标；供体消耗由宿主决定。片段保留源染色体计数作为位置上下文，不代表染色体完整。异常重算、片段容量、事务、来源追踪及编译验证待补。
