# Gene interactions / 基因互作

Rules target a named stage and parameter. Allele-count conditions and same-homolog phase conditions are combined with AND. Matching rules apply in ascending priority and ordinal ID order; multiply/add modify a numeric value and block sets a sticky veto. Evaluation is nonrecursive and uses the original material. Phase matching requires complete aligned copy lists for the referenced loci.

规则针对命名阶段及参数。等位基因数量条件与同源染色体相位条件按 AND 组合。匹配规则按优先级升序及 ID 顺序执行；乘法、加法修改数值，禁止效果不可被后续规则解除。判定不递归，读取原始遗传材料。相位匹配要求相关位点具有完整且对齐的副本列表。

This is an independent evaluator, not yet connected to mutation, traits, viability, fertility, segregation or compatibility. Stage/target names are not yet registered or type-checked; environmental conditions, opposite-phase predicates, cross-parent interactions, probability clamping and fingerprint integration remain pending. Incomplete phase provenance cannot be recovered merely from equal copy counts; editing adapters must preserve alignment. Build/tests not verified.

这是独立判定器，尚未接入突变、性状、存活、生殖、分离或兼容性。阶段及目标名称尚未注册和类型校验；环境条件、反式相位、跨亲本互作、概率限幅及指纹集成待补。仅凭副本数量相等不能恢复丢失的相位，工程适配器必须保持对齐。编译测试未验证。
