# Explicit copy positions / 显式副本位置

Optional CopyIndices maps each stored allele to its zero-based homolog index. Dense lists infer indices only when their count equals the chromosome count. Sparse maps must be sorted, unique, in range and aligned with allele lists. Unknown positions are not inferred. Operation snapshots copy the new map.

可选 CopyIndices 将每个已保存等位基因映射至零基同源副本索引。仅当列表长度等于染色体副本数时推断连续索引。稀疏映射须有序、唯一、范围合法且与等位基因列表对齐。未知位置不推断。操作快照复制新映射。

This is a transitional contract, not a complete sparse engine. Fusion, segregation, chromosome editing, phase evaluation, serialization and legacy adapters must be audited before sparse records are enabled in gameplay. Local cut/delete/insert remain pending. Tests added but not executed.

这是过渡契约而非完整稀疏引擎。启用稀疏材料玩法前必须审核融合、分离、染色体编辑、相位判定、序列化及旧适配器。局部剪切/删除/插入仍待实现。新增测试未执行。
