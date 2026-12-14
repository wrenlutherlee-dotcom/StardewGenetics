# Inventory observation revisions / 库存观察版本

InventoryRevisionTracker compares container IDs and sorted observations, including unbound occupied slots, quantity, raw binding and optional physical fingerprint. Failed scans invalidate earlier revisions; recovery advances the revision. The SMAPI list adapter currently supplies QualifiedItemId only, not full item quality/modData identity. This is an observation revision, not a mutation counter: changes between scans may be missed. Host must rescan immediately before committing and verify actual physical slots, ownership and full item state. Tracker is session-local and must not be reused across saves. No gameplay writes enabled.

InventoryRevisionTracker 比较容器 ID 和排序后的观察结果，包括未绑定占用槽位、数量、原始绑定及可选物品指纹。扫描失败使旧版本失效，恢复时推进版本。SMAPI 列表适配器目前仅提供 QualifiedItemId，未覆盖品质及完整 modData。此为观察版本而非变更计数器，可能漏掉两次扫描之间的变化。宿主提交前须重新扫描并核验真实槽位、所有权及完整物品状态。追踪器仅限当前会话，不跨存档复用。未开放玩法写入。
