# Development assessment / 发育判定

Species-specific rules separate structural abnormality, viability and fertility. Nonreference ploidy is reported but not automatically lethal. Configurable ploidy ranges, chromosome deficits/excess, required loci and abnormality type lists control viability/fertility. Missing rules fail closed. Random birth outcomes are explicitly recorded once, including a completion marker for successful rolls. Evaluate never rolls randomness.

物种规则独立判断结构异常、存活和生殖能力。非参考倍性仅标记异常，不自动致死。可配置倍性范围、染色体缺失/额外数量、必需位点及异常类型限制。缺失规则时不通过判定。随机出生结果显式记录一次，成功抽取也记录完成标记。Evaluate 不抽取随机数。

Prototype decisions: required loci are lethal when absent; fertility requires viability; random failure is lethal only if configured in the lethal type list. The completion marker currently uses modification history as a temporary representation, not a final lifecycle contract. No automatic integration with fusion, extraction, cloning, lineage or fingerprint yet. Gene interactions and custom evaluators remain pending. Build/tests not verified.

原型决定：缺失必需位点致死；生殖能力要求可存活；随机发育失败仅在致死类型列表配置后致死。完成标记暂借用操作历史，并非最终生命周期契约。尚未自动接入融合、配子提取、克隆、家系或指纹。基因互作与自定义判定待实现。编译测试未验证。
