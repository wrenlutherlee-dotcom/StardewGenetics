# Plant binding / 植株绑定

SmapiPlantBinding resolves a crop in a specified location and tile through HoeDirt.crop, reads the same save-scoped material reference used for items, and requires an explicit stardew/plant mapping keyed by the raw Crop.netSeedIndex value. This key convention is specific to the crop adapter; it is not a qualified item ID. PlantBinding validates active single-individual identity and species. Missing entities and unbound crops are not automatically initialized or marked dead. No fruit trees, indoor pots, crop writes or event hooks are included. Host compilation requires a local game installation.

SmapiPlantBinding 通过指定地图及坐标的 HoeDirt.crop 定位植株，读取与物品相同的存档级材料引用，并要求以 Crop.netSeedIndex 原始值为键的 stardew/plant 显式映射。该键是作物适配器约定，并非限定物品 ID。PlantBinding 验证活跃单个个体身份及物种。缺失实体和未绑定植株不会自动初始化或标记死亡。本轮不包含果树、花盆、植株写入或事件钩子。宿主编译需要本地游戏环境。
