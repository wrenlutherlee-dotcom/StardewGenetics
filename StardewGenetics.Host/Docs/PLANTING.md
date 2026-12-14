# Planting preparation / 种植准备

`PlantingPreparation` validates explicit seed and plant mappings for the same species and prepares a joint Core candidate over the seed inventory slot and crop slot. A single seed retains its material ID; a stacked seed is split into a new one-unit batch. Genome, lineage and generation are unchanged.

The Host now has a live planting-slot preflight for ordinary field crops. It requires the main player, the player's current loaded location, an existing `HoeDirt` terrain feature at the canonical tile address, an empty crop field, an active bound individual seed, matching explicit seed/plant species mappings, and the exact seed/soil evidence required for a safe transaction. The proof captures the seed item fingerprint/quantity and soil state/fertilizer/ModData fingerprint, then revalidates the same player item and exact `HoeDirt` instance immediately before any future write. It deliberately doesn't use `canPlantThisSeedHere` as proof for the requested tile: that method relies on `Game1.currentLocation` and the player's position, not the target tile. The actual `HoeDirt.plant` call must be the authoritative planting check inside the future transaction, and the physical seed must not be consumed unless it succeeds. Pure evidence validation and stale-proof rejection have production tests.

This is still preflight only. It does not call `HoeDirt.plant`, consume or split the physical seed stack, attach the new material binding to the resulting Crop, or execute a recoverable joint transaction. No planting hook or automatic planting is enabled. Unloaded interiors, garden pots, fruit trees, mutation and harvest remain out of scope.

`PlantingPreparation` 会校验同物种的显式种子与植株映射，并为种子库存槽和作物槽准备联合 Core 候选事务。单粒种子保留材料 ID；堆叠种子拆分为新的单份批次。基因组、家系和世代保持不变。

Host 现具备普通田间作物的实时种植槽预检。它要求主玩家、玩家当前所在的已加载地图、规范瓦片地址上真实存在的 `HoeDirt` 地形对象、空作物槽、已绑定且处于活跃状态的单体种子，以及匹配的显式种子/植株物种映射。预检记录种子物品指纹/数量，以及土壤状态、肥料和 ModData 指纹；未来执行写入前会重新验证同一玩家物品和完全相同的 `HoeDirt` 实例。`canPlantThisSeedHere` 不会被用作目标瓦片的资格证明：该方法依赖 `Game1.currentLocation` 和玩家位置，无法证明指定目标瓦片可种植。真正的种植资格必须由事务中的 `HoeDirt.plant` 调用判定，并且只有成功创建作物后才能完成种子消耗。纯证据校验及过期证明拒绝已有生产测试。

目前仍然只是预检。尚未调用 `HoeDirt.plant`，尚未实际消耗或拆分种子堆叠，尚未将新材料绑定写入生成的 Crop，也尚未执行可恢复联合事务。没有启用种植钩子或自动种植。未加载的建筑内部地图、花盆、果树、突变和收获仍不在范围内。
