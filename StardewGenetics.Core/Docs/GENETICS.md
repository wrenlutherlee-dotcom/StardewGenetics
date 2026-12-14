# Implemented genetic rules (Alpha)

- Identity: species and versioned schema are distinct. Rules may carry fingerprints; compatibility policy controls fingerprint checking, not structural validity.
- Genome: chromosomes have explicit numbers and loci have positions and allowed alleles. Ploidy, chromosome copy counts and sparse copy indices are represented independently. Definitions determine legal initial material.
- Segregation: homologs are shuffled and separated; odd-ploidy allocation, recombination, nondisjunction and loss are configurable within supported operation constraints. Complete separation preserves complementary material. Sparse phase is explicit.
- Reproduction: self, cross and clonal modes; direct and pollination transfer. Species compatibility, gamete permissions, fusion constraints and parental ploidy policy are separate. Universal permission does not bypass structural validation. Cross-species target resolution must be explicit when ambiguous.
- Development: viability and fertility are separate assessments, with configurable ploidy ranges, required loci, chromosome imbalance, abnormalities and random failure. No universal hard-coded crop viability policy is promised.
- Mutation and expression: trigger-based mutations, allele conditions, phase-aware interactions, dominance/codominance/dosage, numeric or discrete effects and configurable aggregation. Game effects require handlers.
- Engineering: copy, restriction changes, chromosome and locus editing, induced mutation, segregation and carrier/recipe planning. Core does not consume physical resources.
- Lineage: founders, sexual descendants, clonal descendants, mixed and unknown origins. Sexual generation advances; clonal generation is retained. Batch split/merge/consume is distinct from biological reproduction.
- Stacking: genotype equivalence is phase-aware. Merge policies can require exact record, same lineage or same genotype; differing ancestry can become mixed with unknown generation. Sale is not biological death.

These are engine capabilities, not a claim that every species uses every mechanism. Species-specific flower color, fungi reproduction, field triggers and crop effects require Base definitions and host integration. See specialized rule documents and source/tests for exact constraints.

# 当前遗传规则（Alpha）

- 身份：物种与版本化规则结构独立；规则指纹兼容策略不替代结构校验。
- 基因组：染色体具有明确编号，位点具有位置与合法等位基因集合。倍性、染色体副本数量及稀疏副本索引分别表达，初始材料由定义决定。
- 分离：同源染色体随机排列与分离，支持在操作约束内配置奇倍体分配、重组、不分离和丢失。完全分离保留互补材料，稀疏相位显式记录。
- 生殖：支持自交、异交、克隆及直接或授粉传递。物种兼容、配子权限、融合限制和亲本倍性策略分别判断。万能权限不绕过结构校验，跨物种目标不明确时须显式解析。
- 发育：存活与可育独立评估，可配置倍性范围、必需位点、染色体失衡、异常及随机失败，不承诺所有作物共用固定萌发规则。
- 突变与表达：触发式突变、等位基因条件、相位互作、显性/共显性/剂量、数值或离散效果及聚合。游戏效果须由处理器执行。
- 基因工程：复制、权限调整、染色体与位点编辑、诱导突变、分离、承载物及配方计划。核心不直接消耗真实资源。
- 家系：始祖、有性后代、克隆后代、混合及未知来源。有性世代推进，克隆保留世代。批次拆分、合并及消耗不同于生物繁殖。
- 堆叠：基因型等价考虑相位；可要求完整记录、同家系或同基因型。不同家系合并可形成混合来源、未知世代。出售不等于生物死亡。

上述是引擎能力，不代表所有物种启用全部机制。花色、菌类繁殖、田间触发及作物效果仍需 Base 定义和宿主接入。具体约束以专项规则文档、源码及测试为准。
