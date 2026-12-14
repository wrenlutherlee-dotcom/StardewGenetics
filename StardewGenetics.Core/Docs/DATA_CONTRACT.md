# Genetic data contract / 遗传数据契约

Contracts introduces a language-neutral candidate data model, separate from the copied engine models. Stable species and schema identities are distinct from an optional rule fingerprint. Material stores actual chromosome counts and allele IDs, preserving copy order. Record format version is independent from schema version. Lineage references do not embed ancestors. Basic validation is deliberately not fertility, viability or schema validation. Abnormal material may be structurally representable.

Contracts 引入独立于现有引擎模型的语言无关候选数据模型。稳定物种及结构身份与可选规则指纹分离。材料保存实际染色体数量及等位基因 ID，保留副本顺序。记录格式版本独立于结构版本。家系仅保存引用。基础校验不等同于生殖、存活或结构定义校验，异常材料允许表达。

This is an additive prototype, not yet the engine's storage format or public stable API. Read-only collection interfaces do not guarantee immutable backing collections; defensive snapshots and definition-aware validation are required before integration. Origin, operation metadata, seed outcome and engineering flags still require explicit contracts. Do not migrate Base until the engine uses these contracts end to end.

这是增量原型，尚未成为引擎存储格式或稳定公开 API。只读集合接口不保证底层不可变，接入前必须增加防御性快照及定义感知校验。遗传来源、操作元数据、成种结果和工程标记仍需明确契约。核心端到端接入前不迁移 Base。
