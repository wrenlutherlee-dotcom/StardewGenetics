# 原版种植调用链 / Vanilla planting call chain

## 已核实的原版行为

当前 Host 适配目标为 Stardew Valley 1.6。玩家普通种子使用 Object.placementAction：它解析 who.ActiveObject.ItemId，检查 canPlantThisSeedHere，再调用 HoeDirt.plant；成功后由更高层输入处理消费当前手持物品。适配器直接调用 HoeDirt.plant，因此不能依赖该输入层消费逻辑。

普通种子种植分支的关键顺序：

1. 读取 HoeDirt.Location 与当前季节。
2. 将传入 ID 交给 Crop.ResolveSeedId，再通过 Crop.TryGetData 解析作物数据。
3. 检查 IndoorPot、地图种植规则 CheckItemPlantRules 和 CanPlantSeedsHere。
4. 检查季节限制。
5. 创建 Crop 并赋给 HoeDirt.crop。
6. 更新种植统计、成长速度及稻田水域缓存；必要时更新邻接地块。

HoeDirt.canPlantThisSeedHere 不是权威提交判定：它使用 Game1.currentLocation 和玩家位置等上下文，不能单独证明指定目标地块可以种植。提交阶段必须调用目标地块实例的 plant。

HoeDirt.plant 本身不会扣减玩家背包种子。原版玩家交互在成功后另行扣减当前手持堆叠。因此本模组事务必须自行精确扣减预检锁定的背包槽位，不能再调用原版手持扣减路径。种子与植株物种映射也应使用 ItemId，而不是 ParentSheetIndex，以支持非数字的自定义种子 ID。

## Host 适配边界

SmapiVanillaPlantingAdapter 目前只负责：

- 在调用前重新验证同一玩家、当前地图、同一 HoeDirt 实例、种子引用和预检指纹。
- 使用原版种子对象的 ItemId 调用目标 HoeDirt.plant，保留 Crop.ResolveSeedId 对原版及自定义作物种子 ID 的解析。
- 返回真实创建的 Crop 引用。
- 捕获并补偿可逆的地块状态、稻田缓存及 SeedsSown 统计变化。

该适配器不扣种子、不登记遗传身份、不触发 Core 提交，也不注册玩家种植事件。它必须由后续联合事务调用，不能直接作为独立玩法入口。

## 已知补偿边界

声音等瞬时表现无法撤销；地块状态、Crop 引用、稻田缓存、种植统计可进行精确恢复。若补偿时地块、Crop 或种子引用已发生变化，适配器拒绝盲目覆盖并要求上层进入恢复隔离。完整实体变更仍须在联合事务中验证最终背包与田间作物投影。
