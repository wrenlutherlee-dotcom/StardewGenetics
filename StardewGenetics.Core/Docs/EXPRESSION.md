# Mutation and expression prototype / 突变与表达原型

Registered schema-scoped rules use allele-count conditions across loci. Trait effects are numeric or discrete; highest priority wins per effect, with ordinal rule ID tie-break. Dominance, recessiveness and dosage thresholds can be expressed explicitly, not inferred automatically. Mutation triggers are named by the host; each original copy mutates at most once per call, with summed probability capped at one and weighted target selection. Conditions read the original material. Environment multiplier is supplied by the host.

按结构注册规则，使用跨位点等位基因数量条件。性状效果可为数值或离散值；同效果取最高优先级，同级按规则 ID 排序。显隐性及剂量阈值可显式配置，不自动推导。突变触发器由宿主命名，每次调用每个原始副本最多突变一次，概率求和上限为一，按权重选择目标。条件读取原始材料。环境倍率由宿主提供。

Not yet integrated with reproduction, maturity or engineering; no trigger idempotence, phase-specific interactions, lethal interactions, expression aggregation, fingerprint integration or content pack loader. Mutation events are returned, not persisted automatically. Build/tests not verified.

尚未接入繁殖、成熟或工程流程；无触发幂等、相位互作、致死互作、效果聚合、指纹集成或内容包加载。突变事件仅返回，不自动持久化。编译测试未验证。
