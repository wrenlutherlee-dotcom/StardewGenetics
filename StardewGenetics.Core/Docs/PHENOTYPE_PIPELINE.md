# Phenotype pipeline / 性状计算管线

PhenotypeService combines all matching conditional and dosage contributions, applies an explicitly registered effect aggregation, then numeric gene interactions at stage phenotype, then final bounds. Numeric strategies: sum, product, minimum, maximum, priority (descending priority, ordinal ID tie-break). DiscreteSet preserves distinct simultaneous discrete values. Blocked numeric effects have no numeric value. Contributors and applied interaction IDs are returned. Both rule types optionally restrict species. Legacy TraitExpression.Evaluate retains highest-priority behavior.

PhenotypeService 汇总所有匹配条件及剂量贡献，按显式注册的效果聚合策略计算，再执行 phenotype 阶段数值互作，最后应用上下限。数值策略：求和、乘积、最小、最大、优先级（降序，同级按 ID）。DiscreteSet 保留不同的同时表达离散值。被阻断数值效果不返回数值。返回贡献及互作规则 ID。两类规则均可限定物种。旧 TraitExpression.Evaluate 保留最高优先级行为。

Unknown effects, mixed value types and duplicate contributing IDs fail explicitly. Discrete interactions, environment conditions, no-contribution defaults and unified registration/fingerprint remain pending. No compile/test execution.

未知效果、混合值类型及重复贡献 ID 显式失败。离散互作、环境条件、无贡献默认值及统一注册/指纹待完善。未执行编译测试。
