# Inventory scanning / 库存扫描

InventoryScan builds a read-only genetic inventory view from observed slots, rejects invalid addresses, malformed or inconsistent bindings, and duplicate resolved material IDs across supplied containers. Any issue blocks snapshot creation. SmapiInventoryScanner currently provides a player backpack observation only; it is not yet wired to gameplay events. No full-world coverage, ownership proof, physical inventory revision tracking or writes are implemented. A partial scan cannot prove global uniqueness; duplicates with inconsistent quantities are blocked as quantity errors. Do not use this view alone to authorize transactions.

InventoryScan 从观察槽位构建只读遗传库存视图，拒绝无效地址、损坏或不一致绑定，以及所提供容器间重复的已解析材料 ID。任一异常阻止生成快照。SmapiInventoryScanner 当前仅提供玩家背包观察，尚未接入游戏事件。未实现全世界覆盖、所有权证明、真实库存版本追踪或写入。局部扫描不能证明全局唯一性；数量不一致的重复引用会作为数量异常阻止快照。不得仅凭此视图授权事务。
