# Sparse fusion / 稀疏配子融合

Optional AllowSparseOffspring permits known-position incomplete gametes to form incomplete individuals. The second parent's copy positions are offset by the first parent's chromosome count. Missing copies remain missing; no implicit repair. Unknown phase remains rejected. Default false preserves strict fusion behavior. Whole chromosome complement remains supported by existing chromosome count addition.

可选 AllowSparseOffspring 允许位置明确的不完整配子形成不完整个体。第二亲本副本位置按第一亲本染色体数量偏移。缺失副本仍然缺失，不隐式修复。未知相位仍拒绝。默认关闭，保留严格融合行为。整条染色体互补继续由现有染色体计数相加支持。

MaterialValidation accepts explicit sparse individual positions. StructureAssessment reports missing copies; development rules can classify locus_copy_missing as lethal or sterile. Segregation currently rejects sparse individuals explicitly, even if development rules permit fertility. Sparse recombination, mode-specific fertility and engineering repair remain pending. No compile/test execution.

MaterialValidation 接受明确稀疏位置的个体。StructureAssessment 报告缺失副本；发育规则可将 locus_copy_missing 设为致死或不育。当前分离显式拒绝稀疏个体，即使发育规则允许生殖。稀疏重组、分模式生殖资格及工程修复待处理。未执行编译测试。
