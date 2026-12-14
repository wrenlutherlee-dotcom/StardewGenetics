# Vanilla container discovery / 原版容器发现

The development discovery helper enumerates online farmers and objects in Game1.locations, exposing ordinary chest lists and occupied held-object slots. Special/shared chests, nested interiors not present in that list, offline farmers, shipping bins, debris and modded containers are not covered. Discovery is read-only and not yet invoked by gameplay events. Duplicate container addresses fail discovery. Physical observation fingerprints include qualified item ID, object quality and sorted modData; they do not capture every item-specific field. No global uniqueness or transaction authorization is implied. Local SMAPI compilation is required to verify the game API members.

开发发现器枚举在线玩家及 Game1.locations 中的对象，提供普通箱子物品列表和已占用机器产物槽。特殊/共享箱子、未包含在该列表中的室内地图、离线玩家、出货箱、掉落物及模组容器尚未覆盖。发现过程只读，尚未接入玩法事件；重复容器地址使发现失败。物品观察指纹包含限定物品 ID、对象品质和排序后的 modData，但不覆盖所有物品专有字段。不代表全局唯一性或事务授权。游戏 API 成员须本地 SMAPI 编译确认。
