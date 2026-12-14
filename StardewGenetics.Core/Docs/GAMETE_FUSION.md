# Gamete fusion prototype / 配子融合原型

Same-schema fusion validates both gametes, source permissions and offspring identity. One unrestricted gamete adopts the restricted partner's species. Two unrestricted gametes of different species, or explicitly permitted cross-species ordinary gametes, require an identity resolver. The target must be a registered species of the same schema. Permissions do not transfer to offspring.

同结构融合校验双方配子、来源权限和后代身份。一个万能配子与普通配子融合时采用普通配子的物种。不同物种的两个万能配子或显式授权的普通跨物种配子需要身份解析器。目标必须是同结构的已注册物种。权限不遗传。

This deterministic prototype sums nominal ploidy and chromosome counts and concatenates phased allele copies. It accepts missing loci for later viability evaluation, rejects mismatched nonempty locus copy totals, and excludes empty carriers. It is not equivalent to all legacy fusion algorithms: complementary edited gametes with inferred ploidy, phase reconstruction of incomplete gametes, random seed abnormalities, lineage, mutation and viability remain unresolved. No random draw or fertility decision occurs here. Build/tests not verified.

本确定性原型累加名义倍性和染色体副本并拼接等位基因相位。缺失位点留给存活判定，非空位点副本总数不匹配则拒绝，暂不支持空载体。并不等价于旧融合算法的全部行为：工程互补配子的倍性推断、不完整配子的相位重建、随机异常成种、家系、突变与存活仍待解决。本层不抽取随机数或判定生殖能力。编译测试未验证。
