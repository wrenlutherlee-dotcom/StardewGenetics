# Rule compatibility / 规则兼容

The existing SchemaId is a legacy partial fingerprint, not a stable schema identity or complete rule fingerprint. Do not change its algorithm. GenomeBinding and GameteBinding now accept an optional RuleCompatibility policy. Strict requires exact legacy ID; Compatible (default) preserves existing rebind behavior and requires a nonempty legacy ID; Ignore accepts missing or mismatched IDs and disables fingerprint-triggered regrowth migration. All policies still validate decoded structures and rebind allele IDs to current definitions. Legacy format migration is retained. Encoding continues to write the current legacy ID. In-memory engine validation still requires the current ID: use the binding boundary to import historical data.

现有 SchemaId 是历史部分规则指纹，不是稳定结构身份或完整规则指纹。保留其算法。两个持久化绑定类新增可选策略：Strict 要求一致；Compatible（默认）保留旧重绑定行为且要求非空标识；Ignore 允许缺失或不一致，并禁用指纹触发的再生位点补齐。所有策略仍校验实际结构并按当前定义恢复等位基因。保留旧格式迁移，编码仍写当前旧式 ID。内存引擎仍要求当前 ID，历史数据通过绑定边界导入。

Future contract: separate stable SpeciesId, SchemaId, SchemaVersion, optional RuleFingerprint and DataVersion. A full fingerprint must cover semantic rule content, not display text; canonical ordering and versioning require tests. Optional fingerprint emission, custom policies, and explicit migration registry are not implemented in this step.

未来契约：分离物种 ID、稳定结构 ID、结构版本、可选规则指纹与数据格式版本。完整指纹覆盖规则语义而非显示文本，规范化排序及版本化需要测试。本阶段未实现可选指纹写出、自定义策略注册及显式迁移注册表。
