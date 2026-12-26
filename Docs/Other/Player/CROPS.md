# Supported crops / 作物参考

**Alpha.4 (`1.0.0-alpha.4`)**

Compatible unconfigured modded crops are assigned a separate species using the configurable default crop template at game startup. Explicit genetics mappings take priority. Existing unbound mapped plants are registered at save load, daily rollover or before harvest using their species' current default founder rules; existing valid bindings are kept, and this does not claim to restore an original genotype. Exotic or ambiguous crop mappings and experimental seedlings may still require a dedicated content pack.

兼容的未配置模组常规作物在游戏启动时使用可配置的默认遗传模板，分别获得独立物种；显式遗传配置优先。已存在且未绑定的普通植株会在读档、每日开始或收获前按所属物种的当前默认始祖规则补登记；已有合法绑定保留，此过程不宣称恢复原基因型。特殊或映射冲突的作物及实验植株可能仍需专用内容包。

The 46 official cultivated crop profiles below are derived from `StardewGenetics.Base/assets/genetics.json` (species, Stardew item mappings and initial ploidy). Founder populations can have different initial genotypes; there is no single fixed genotype for every seed. See the in-game codex for the actual visible information, which depends on research difficulty. An effect defined in a crop's genetic data does not necessarily have a physical gameplay implementation.

下表直接依据 Base 正式资产的物种、显式映射与初始倍性。始祖群可能有不同基因型，不能把一条模板基因型当成所有种子的固定值；实际按图鉴和科研难度显示。遗传数据中存在某项效果定义，不意味着游戏中已实际兑现该效果。

| Crop | 作物 | Seed-role IDs (including seedlings) | Harvest ID | Initial ploidy |
|---|---|---|---|---|
| Parsnip | 防风草 | (O)472, (O)StardewGenetics.Base_Seedling_parsnip | (O)24 | 2 |
| Green Bean | 青豆 | (O)473, (O)StardewGenetics.Base_Seedling_green_bean | (O)188 | 2 |
| Cauliflower | 花椰菜 | (O)474, (O)StardewGenetics.Base_Seedling_cauliflower | (O)190 | 2 |
| Potato | 土豆 | (O)475, (O)StardewGenetics.Base_Seedling_potato | (O)192 | 2 |
| Garlic | 大蒜 | (O)476, (O)StardewGenetics.Base_Seedling_garlic | (O)248 | 2 |
| Unmilled Rice | 未碾米 | (O)273, (O)StardewGenetics.Base_Seedling_rice | (O)271 | 2 |
| Taro Root | 芋头 | (O)831, (O)StardewGenetics.Base_Seedling_taro | (O)830 | 2 |
| Kale | 甘蓝菜 | (O)477, (O)StardewGenetics.Base_Seedling_kale | (O)250 | 2 |
| Rhubarb | 大黄 | (O)478, (O)StardewGenetics.Base_Seedling_rhubarb | (O)252 | 2 |
| Strawberry | 草莓 | (O)745, (O)StardewGenetics.Base_Seedling_strawberry | (O)400 | 4 |
| Melon | 甜瓜 | (O)479, (O)StardewGenetics.Base_Seedling_melon | (O)254 | 2 |
| Tomato | 西红柿 | (O)480, (O)StardewGenetics.Base_Seedling_tomato | (O)256 | 2 |
| Blueberry | 蓝莓 | (O)481, (O)StardewGenetics.Base_Seedling_blueberry | (O)258 | 2 |
| Hot Pepper | 辣椒 | (O)482, (O)StardewGenetics.Base_Seedling_hot_pepper | (O)260 | 2 |
| Wheat | 小麦 | (O)483, (O)StardewGenetics.Base_Seedling_wheat | (O)262 | 2 |
| Radish | 萝卜 | (O)484, (O)StardewGenetics.Base_Seedling_radish | (O)264 | 2 |
| Red Cabbage | 红叶卷心菜 | (O)485, (O)StardewGenetics.Base_Seedling_red_cabbage | (O)266 | 2 |
| Starfruit | 杨桃 | (O)486, (O)StardewGenetics.Base_Seedling_starfruit | (O)268 | 2 |
| Pineapple | 菠萝 | (O)833, (O)StardewGenetics.Base_Seedling_pineapple | (O)832 | 2 |
| Coffee Bean | 咖啡豆 | (O)433, (O)StardewGenetics.Base_Seedling_coffee_bean | (O)433 | 2 |
| Cactus Fruit | 仙人掌果 | (O)802, (O)StardewGenetics.Base_Seedling_cactus_fruit | (O)90 | 2 |
| Corn | 玉米 | (O)487, (O)StardewGenetics.Base_Seedling_corn | (O)270 | 2 |
| Hops | 啤酒花 | (O)302, (O)StardewGenetics.Base_Seedling_hops | (O)304 | 2 |
| Grape | 葡萄 | (O)301, (O)StardewGenetics.Base_Seedling_grape | (O)398 | 3 |
| Amaranth | 苋菜 | (O)299, (O)StardewGenetics.Base_Seedling_amaranth | (O)300 | 2 |
| Eggplant | 茄子 | (O)488, (O)StardewGenetics.Base_Seedling_eggplant | (O)272 | 2 |
| Artichoke | 洋蓟 | (O)489, (O)StardewGenetics.Base_Seedling_artichoke | (O)274 | 2 |
| Pumpkin | 南瓜 | (O)490, (O)StardewGenetics.Base_Seedling_pumpkin | (O)276 | 2 |
| Bok Choy | 小白菜 | (O)491, (O)StardewGenetics.Base_Seedling_bok_choy | (O)278 | 2 |
| Yam | 山药 | (O)492, (O)StardewGenetics.Base_Seedling_yam | (O)280 | 2 |
| Cranberries | 蔓越莓 | (O)493, (O)StardewGenetics.Base_Seedling_cranberry | (O)282 | 2 |
| Beet | 甜菜 | (O)494, (O)StardewGenetics.Base_Seedling_beet | (O)284 | 2 |
| Ancient Fruit | 远古水果 | (O)499, (O)StardewGenetics.Base_Seedling_ancient_fruit | (O)454 | 2 |
| Tulip | 郁金香 | (O)427, (O)StardewGenetics.Base_Seedling_tulip | (O)591 | 2 |
| Blue Jazz | 蓝爵 | (O)429, (O)StardewGenetics.Base_Seedling_blue_jazz | (O)597 | 2 |
| Poppy | 虞美人 | (O)453, (O)StardewGenetics.Base_Seedling_poppy | (O)376 | 2 |
| Summer Spangle | 夏季亮片 | (O)455, (O)StardewGenetics.Base_Seedling_summer_spangle | (O)593 | 2 |
| Sunflower | 向日葵 | (O)431, (O)StardewGenetics.Base_Seedling_sunflower | (O)421 | 2 |
| Fairy Rose | 玫瑰仙子 | (O)425, (O)StardewGenetics.Base_Seedling_fairy_rose | (O)595 | 2 |
| Sweet Gem Berry | 宝石甜莓 | (O)347, (O)StardewGenetics.Base_Seedling_sweet_gem_berry | (O)417 | 2 |
| Fiber | 纤维 | (O)885, (O)StardewGenetics.Base_Seedling_fiber | (O)771 | 2 |
| Qi Fruit | 齐瓜 | (O)890, (O)StardewGenetics.Base_Seedling_qi_fruit | (O)889 | 2 |
| Carrot | 胡萝卜 | (O)CarrotSeeds, (O)StardewGenetics.Base_Seedling_carrot | (O)Carrot | 2 |
| Summer Squash | 夏季南瓜 | (O)SummerSquashSeeds, (O)StardewGenetics.Base_Seedling_summer_squash | (O)SummerSquash | 2 |
| Broccoli | 西兰花 | (O)BroccoliSeeds, (O)StardewGenetics.Base_Seedling_broccoli | (O)Broccoli | 2 |
| Powdermelon | 霜瓜 | (O)PowdermelonSeeds, (O)StardewGenetics.Base_Seedling_powdermelon | (O)Powdermelon | 2 |

Ordinary wild forage, seasonal wild seeds (495–498) and mixed seeds (770) remain unmanaged. The separately defined 14 wild species are reserved, not additional supported crop profiles. Existing bound wild material is retained. Giant crops from managed plants are blocked for safety.

普通野外采集、四季野种（495–498）及混合种子（770）保持原版未管理行为；14 种野生模板属于预留，不计入正式 46 种作物。已有野生遗传材料继续兼容；受管理植株组成巨型作物的路径暂时阻止。
