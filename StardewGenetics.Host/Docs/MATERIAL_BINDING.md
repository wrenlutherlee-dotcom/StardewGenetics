# Material binding / 材料绑定

Item modData key StardewGenetics.Host/material contains a versioned JSON reference (Version, SaveId, MaterialId), not a genome. The authoritative lifecycle record determines genetics and quantity. Missing, malformed, foreign-save, inactive, mismatched quantity/species/kind are distinct results. Unbound does not mean safe to regenerate a previously tracked item. Resolution alone cannot detect two physical stacks sharing one ID or establish ownership; inventory scanning and transactions must do that. A guarded identity writer and detached output factory exist; transaction and event integration remain disabled.

物品 modData 键 StardewGenetics.Host/material 保存版本化 JSON 引用（Version、SaveId、MaterialId），而非基因组。权威生命周期记录决定遗传信息与数量。未绑定、损坏、跨存档、缺失、非活动、数量/物种/类型不匹配分别识别。未绑定不意味着可安全重新生成曾登记物品。单次解析不能识别两个实体堆叠共用 ID，也不能证明所有权，须由库存扫描及事务处理。已有受保护身份写入及独立产物构造，尚未启用事务与事件接入。
