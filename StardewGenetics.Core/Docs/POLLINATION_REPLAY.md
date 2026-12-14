# Pollination replay / 授粉重放

When CalculationRandom is configured, pollen transfer and fertilization use separate request domains. Transfer fingerprints include recipient, eligible donors, weights, times and frozen rule revision; donor IDs are sorted and duplicates rejected. Fertilization fingerprints include saved pollen, recipient, time, donor ploidy and resolver revision. Custom resolvers require an explicit revision. Without replay configuration the Alpha fallback remains unchanged. Host must freeze rules before deterministic pollination and supply stable request identities and persistent secret. This does not persist failed transfer receipts or atomically commit game inventory.

配置 CalculationRandom 后，花粉传递和受精使用独立请求领域。传递指纹包含受体、合格供体、权重、时间和冻结规则修订号；按供体 ID 排序并拒绝重复。受精指纹包含已保存花粉、受体、时间、供体倍性及解析器修订号。自定义解析器须提供修订号。未配置重放时保留 Alpha 备用行为。宿主须先冻结规则并提供稳定请求身份及持久秘密。本机制尚不保存失败传递回执，也不原子提交游戏库存。
