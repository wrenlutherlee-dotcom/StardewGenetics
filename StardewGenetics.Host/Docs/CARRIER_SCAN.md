# Carrier-aware inventory scan / 载体感知库存扫描

Registered generic carrier observations now validate the carrier definition even when empty. Loaded carriers resolve the authoritative material binding and validate its kind, structure and capacity through CarrierService, without a species restriction. Empty carriers are excluded from genetic batch snapshots; their physical presence remains in observation revisions. This does not establish unique physical carrier identity or authorize loading/unloading. The host must still verify actual item mappings and resource quantities at commit. No gameplay writes.

已注册通用载体即使为空也校验承载物定义。已装载载体解析权威遗传材料绑定，并通过 CarrierService 校验类型、结构及容量，不限制物种。空载体不进入遗传批次快照，但仍参与物理库存观察版本比较。此机制尚不建立实体载体唯一身份，也不授权装卸。提交时宿主仍须核验实际物品映射及资源数量。未开放玩法写入。
