# Material binding / 材料绑定

Item modData key StardewGenetics.Host/material contains a versioned JSON reference (Version, SaveId, MaterialId), not a genome. The authoritative lifecycle record determines genetics and quantity. Missing, malformed, foreign-save, inactive, mismatched quantity/species/kind are distinct results. Unbound does not mean safe to regenerate a previously tracked item. Resolution alone cannot detect two physical stacks sharing one ID or establish ownership; inventory scanning and transactions must do that. A guarded identity writer and detached output factory exist; transaction and event integration remain disabled.

物品 modData 键 StardewGenetics.Host/material 保存版本化 JSON 引用（Version、SaveId、MaterialId），而非基因组。权威生命周期记录决定遗传信息与数量。未绑定、损坏、跨存档、缺失、非活动、数量/物种/类型不匹配分别识别。未绑定不意味着可安全重新生成曾登记物品。单次解析不能识别两个实体堆叠共用 ID，也不能证明所有权，须由库存扫描及事务处理。已有受保护身份写入及独立产物构造，尚未启用事务与事件接入。


## Initial founder registration / 初始始祖登记

Core's initial material factory can now select a founder from the registered initial population, attach a new lineage node, and register the material lifecycle record in an isolated candidate save state. Repeating the same material/node/family/quantity request returns the existing record rather than drawing a new genotype. Conflicting reuse is rejected. The caller must discard the candidate on any failure and commit the resulting checkpoint together with the physical item binding; this helper alone does not mutate SMAPI items or enable automatic inventory scanning.

Core 初始材料工厂现可从已注册初始群体中选择始祖，在隔离的候选存档状态中建立家系节点并登记材料生命周期。对相同材料、节点、家系及数量重复请求会返回既有记录，不重新抽取基因型；冲突复用将被拒绝。调用方必须在任一步失败时丢弃候选状态，并将最终检查点与实体物品绑定共同提交。该能力本身不修改 SMAPI 物品，也不启用自动库存扫描。
