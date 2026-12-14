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

HoeDirt.plant 本身不会扣减玩家背包种子。原版输入链通过 `Utility.tryToPlaceItem` 调用 `Object.placementAction`，并且只在该方法返回 true 时调用 `Farmer.reduceActiveItemByOne`。因此遗传输入钩子在接管后必须跳过原版 `placementAction` 并将其结果设为 false：原版输入链仍将这次放置视为已处理，但不会再次扣种子；联合事务负责精确扣减预检锁定的背包槽位。种子与植株物种映射使用 ItemId，而不是 ParentSheetIndex，以支持非数字的自定义种子 ID。

## Host 适配边界

SmapiVanillaPlantingAdapter 目前只负责：

- 在调用前重新验证同一玩家、当前地图、同一 HoeDirt 实例、种子引用和预检指纹。
- 使用原版种子对象的 ItemId 调用目标 HoeDirt.plant，保留 Crop.ResolveSeedId 对原版及自定义作物种子 ID 的解析。
- 返回真实创建的 Crop 引用。
- 捕获并补偿可逆的地块状态、稻田缓存及 SeedsSown 统计变化。

该适配器不单独扣种子、不登记遗传身份、不触发 Core 提交。它由 `SmapiPlantingPhysicalMutationFactory` 组合进联合事务，不能直接作为独立玩法入口。



## 玩家输入接入 / Player input integration

Host 现通过 Harmony 前缀拦截 `StardewValley.Object.placementAction(GameLocation,int,int,Farmer)`。该入口的 `x/y` 是像素坐标，钩子按 64 像素换算为目标瓦片。只有类别为普通种子（-74）且存在显式 `seed` 物种映射的物品会被接管；未映射种子继续走原版逻辑。

受管理种子一旦进入钩子，即使 Host 会话不可用、种子未绑定、位置不支持或事务被拒绝，也会阻止原版 `placementAction`，避免生成没有遗传身份的作物。主机本地玩家路径会重新验证当前地图、精确背包槽、种子绑定、土壤及联合库存，准备 Core 候选后调用 `HostJointTransactionExecutor.ExecutePlanting`。农场工人端目前 fail-closed，不允许绕过主机事务。

钩子将原版 `placementAction` 的返回值固定为 false。这样 `Utility.tryToPlaceItem` 不会执行其后续 `reduceActiveItemByOne`；但输入处理仍会结束本次放置尝试。实体事务已自行完成精确扣种子，因此不会发生双重扣减。若事务失败，种子与地块应保持原状；若补偿无法证明成功，Host 写入被冻结并要求恢复。

恢复流程现使用与种植事务相同范围的联合库存，扫描主玩家背包及已加载 HoeDirt 作物；提交后证据必须同时匹配种子堆叠槽和新 Crop 槽。作物地址还必须解析到当前已加载地图中仍存在的 HoeDirt 瓦片。生产回归测试覆盖规范作物地址及前置/后置库存证据。当前分支最新 HEAD 的 Core Tests 和 Full Game Build 必须以对应 Actions 结果为准。真实游戏输入、季节/地图限制、其他种植模组兼容及多人联机仍未验收。

## 已知补偿边界

声音等瞬时表现无法撤销；地块状态、Crop 引用、稻田缓存、种植统计可进行精确恢复。若补偿时地块、Crop 或种子引用已发生变化，适配器拒绝盲目覆盖并要求上层进入恢复隔离。完整实体变更仍须在联合事务中验证最终背包与田间作物投影。
