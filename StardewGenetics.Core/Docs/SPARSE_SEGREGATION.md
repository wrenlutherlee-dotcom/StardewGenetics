# Sparse segregation / 稀疏遗传分离

Explicit copy positions are expanded into nullable homolog slots before recombination. Reciprocal exchange moves missing slots along with alleles. Segregation remaps each surviving allele to its product-local homolog index; empty loci are omitted and sparse positions retained. Complete separation conserves alleles and missing slots; partial separation returns residual material. Unknown phase is rejected.

明确副本位置在重组前展开为可空同源副本槽。互惠交换同时移动缺失槽与等位基因。分离后将保留的等位基因映射至产物局部副本位置；全空位点省略，稀疏位置保留。完全分离保持等位基因与缺失槽守恒；不完全分离返回残留材料。未知相位拒绝处理。

The new kernel supports this path; the legacy adapter remains restricted. Fertility and fusion policies still apply independently. Tests are added but not executed; no SDK verification.

新内核支持此路径；旧适配器仍受限制。生殖资格及融合策略独立生效。已补充测试但未运行，尚无 SDK 验证。
