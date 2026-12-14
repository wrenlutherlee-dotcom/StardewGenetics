# Definition-aware validation / 定义感知校验

MaterialValidation checks the contract, registered species/schema association, chromosome and locus IDs, allele membership and individual copy counts. Incomplete or unbalanced gametes remain representable. Required loci, viability, fertility, and engineering authorization are separate future checks. Missing chromosome entries currently mean nominal ploidy. Strict requires a matching fingerprint; Compatible and Ignore accept absent or differing fingerprints while retaining definition checks. Compatible currently performs no migration or semantic equivalence claim. This differs from the copied legacy binding policy.

MaterialValidation 校验数据契约、物种与结构关联、染色体和位点 ID、等位基因合法性及个体副本数。不完整或不均衡配子仍可表达。必需位点、存活、生殖资格与工程权限另行判断。缺省染色体副本数暂按名义倍性处理。Strict 要求指纹一致；Compatible 与 Ignore 允许缺失或不同指纹，但保留定义校验。Compatible 暂无迁移或语义等价保证，与旧绑定策略存在差异。

DefinitionFingerprint uses versioned canonical JSON and SHA-256 over registered schema and initial template. It excludes presentation text and preserves allele copy order. It is NOT a complete semantic rule fingerprint: reproduction, mutation, trait, interaction and viability definitions must be added before a stable algorithm is published. New contracts remain separate from the copied engine. Build/tests not verified.

DefinitionFingerprint 对注册结构及初始模板使用版本化规范 JSON 和 SHA-256，排除显示文本，保留等位基因副本顺序。它并非完整语义指纹；正式稳定算法需纳入生殖、突变、性状、互作和存活定义。新契约仍未接管旧引擎。编译和测试未验证。
