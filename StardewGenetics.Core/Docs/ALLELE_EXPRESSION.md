# Allele expression / 等位基因表达

AlleleExpression reports counts, dominance rank, missing copies and dosage fractions. Dominance selects all present alleles tied for highest rank. Codominance and dosage expose all present alleles; dosage denominator can be present copies or actual chromosome copies. DosageTraits computes configurable numeric effects: dominant ties average configured values, dosage/codominance use weighted values. Incomplete dominance can be modeled by weighted allele values; explicit nonlinear genotype rules remain available through TraitExpression.

AlleleExpression 返回副本数、显性等级、缺失数及剂量比例。显性模式选择所有并列最高等级的已存在等位基因。共显性和剂量模式暴露全部已存在等位基因；分母可选现存副本或实际染色体副本。DosageTraits 计算可配置数值效果：显性并列取配置值平均，剂量/共显性按比例加权。不完全显性可用加权值模拟，非线性基因型仍可通过 TraitExpression 配置。

This is a generic expression primitive, not a full replacement for old crop traits. Codominant discrete effects, effect aggregation, species-specific rules, interaction integration and unified public query remain pending. Tests not executed.

这是通用表达基础，不是旧作物性状的完整替代。共显性离散效果、效果聚合、物种专属规则、互作接入及统一查询仍待处理。未执行测试。
