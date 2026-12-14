# Reciprocal recombination / 互惠交换重组

SegregationOptions.RecombinationPer100 defaults to zero. Adjacent active loci use min(0.5, distance / 100 * rate). Shuffled homologs are paired without replacement; each pair swaps reciprocal suffixes at selected boundaries before segregation. Odd unpaired homologs remain unchanged. Gene interactions may modify or block the segregation/recombination_rate target. Complete separation conserves allele counts per locus even when recombination is enabled.

SegregationOptions.RecombinationPer100 默认零。相邻启用位点按 min(0.5, distance / 100 * rate) 计算交换概率。随机同源副本无放回配对，在选定边界互惠交换后续片段，再分离。奇数未配对副本保持不变。基因互作可修正或阻断 segregation/recombination_rate。启用重组时完全分离仍保持各位点等位基因数量守恒。

This is a simplified reciprocal homolog model, not a complete meiotic chromatid simulation. Engineering separation remains non-recombining by default. The new kernel is not yet proven equivalent to the old kernel; no default switch or build verification.

这是简化互惠同源交换模型，并非完整减数分裂染色单体模拟。工程分离默认不交换。新旧内核尚未证明等价；未切换默认实现或执行编译验证。
