# StardewGenetics 项目架构

本文依据 0.1.0 的解决方案、源码和配置整理。具体判定见 [遗传规则](GENETICS.md)，构建风险和待办见 [开发进度](ROADMAP.md)。下文描述源码中的调用关系，未验证游戏启动。

## 项目与依赖

`StardewGenetics.slnx` 包含两个面向 .NET 6 的 C# 项目，均启用可空引用类型和隐式 using。

| 路径 | 职责与依赖 |
| --- | --- |
| `StardewGenetics.csproj` | 生成 `StardewGenetics.dll`，引用 `Pathoschild.Stardew.ModBuildConfig` 4.4.0。启用 SMAPI 随附的 Harmony，复制 genetics.json 到构建及发布目录。入口与核心编译在同一程序集。 |
| `manifest.json` | 声明模组 ID `StardewGenetics.Core`、入口 DLL、最低 SMAPI 4.0.0，未声明其他模组依赖。 |
| `ModEntry.cs` | SMAPI 入口，负责读取配置、构造服务、记录日志。 |
| [ModConfig.cs](../ModConfig.cs) | 合并 config.json 中的独立开关和平衡参数，补齐模板新增的配置项。 |
| [Game/GeneticDisplay.cs](../Game/GeneticDisplay.cs) | 复用遗传服务生成物品提示和二倍体图鉴文字，无游戏依赖。 |
| [Game/CropBinding.Tooltips.cs](../Game/CropBinding.Tooltips.cs) | 在原版悬浮框测量前追加文字，通过 F9 和 sg_guide 打开图鉴。 |
| [Game/CropBinding.cs](../Game/CropBinding.cs) | 注册背包事件、种植、成熟、收获和堆叠补丁，以及只读控制台命令 sg_inspect。 |
| [Game/CropBinding.SeedMaker.cs](../Game/CropBinding.SeedMaker.cs) | 接入制种委托、机器产物和直接投料路径，保留机器处理参数。 |
| [Game/SeedProduction.cs](../Game/SeedProduction.cs) | 校验收获来源、复制可种植基因组并识别不同 ID 的制种机，无游戏依赖。 |
| [Game/CropBinding.Breeding.cs](../Game/CropBinding.Breeding.cs) | 注册配子、基因承载物和异常种子，核对收获物和配子并提交背包变更。 |
| [Game/BreedingSlots.cs](../Game/BreedingSlots.cs) | 按背包数量计算扣料与产物位置，不依赖游戏程序集。 |
| [Persistence/GameteBinding.cs](../Persistence/GameteBinding.cs) | 保存配子来源、结构指纹、倍性、副本与修改标记，恢复时校验结构。 |
| [Persistence/GenomeBinding.cs](../Persistence/GenomeBinding.cs) | 负责版本化编码、恢复和种植、堆叠、收获缓存校验，不引用游戏 API。 |
| `genetics.json` | 提供默认模板、作物模板、位点及突变表。 |
| `Core/GeneticsService.cs` | 校验配置、计算指纹、创建和校验遗传数据、提取和组合配子、判断萌发。依赖数据模型和 .NET 标准库。 |
| [Core/GeneticsService.Harvest.cs](../Core/GeneticsService.Harvest.cs) | 同一遗传服务的收获与表达逻辑。游戏绑定缓存每轮的常规产物。 |
| [Core/GeneticsService.Traits.cs](../Core/GeneticsService.Traits.cs) | 从母株计算实际缩短比例与期望额外产量，提供天数及阶段缩减算法。 |
| `Core/GeneEditingService.cs` | 与 [工程操作](../Core/GeneEditingService.Operations.cs) 共同处理配子编辑。TryEngineer 按位点与副本序号选择材料，在独立列表上生成万能配子。 |
| `../StardewGenetics.Tests/` | 通过项目引用依赖主项目。测试工程将主项目的 JSON 链接到输出目录，按 `PreserveNewest` 复制。 |

### 初始化与调用边界

1. SMAPI 调用 `ModEntry.Entry`，读取 genetics.json 模板并通过 ReadConfig 加载 config.json。首次从模板补齐缺失的平衡项，保留已有值（包括零），校验通过后才回写新增配置。显示和权限开关留在游戏层。
2. `GeneticsService` 接受可选的 `Random`，先校验配置，复制可变集合形成独立快照，再计算 `SchemaId`。
3. 成功时入口公开 `Genetics` 并记录指纹。异常时记录错误并重新抛出。入口注册 CropBinding。SaveLoaded 重新加载设置，按种子 ID 合并 InitialCrops，重建服务、存档绑定、图鉴和提示缓存，事件和补丁只注册一次。

依赖方向为游戏入口 → 遗传服务 → 数据模型。核心源码没有引用 SMAPI 或 StardewValley。按项目约束，游戏交互应留在核心之外。测试直接构造服务，构建时仍依赖主项目。

### 游戏绑定与存档边界

悬浮补丁只读物品 modData，替换当前绘制调用的文本，不修改物品描述。性状按该物品的基因组计算，额外产量显示固定件数及小数概率，不触发随机判定。图鉴对当前八个位点枚举无序二倍体组合，用独立模板副本计算结果。图鉴是通用示例，调试命令 sg_inspect 仍可读取完整数据。

- SourceId 使用 Data/Crops 的种子键，即不含物品类型前缀的 ItemId。混合种子在游戏解析出实际作物后初始化。耕地与花盆的种植调用保留输入物品，验证来源及可种植状态。旧作物首次日更新或收获时补齐缺失数据。
- 物品和在地作物均以 modData 的 `StardewGenetics.Core/Genome` 存放版本 2 的 JSON。保存结构指纹、来源、倍性、异常判定和位点到副本 ID 的映射。解析时从服务快照恢复定义。无法验证的数据不自动重建，种植时拒绝，旧作物收获时保留原文并告警。
- 主机在日更新或快速成熟后生成 `StardewGenetics.Core/PendingHarvest`。收获时可补算，并在原版复制产物后、堆叠前写入。未收获成功保留缓存，再生阶段清空本轮缓存，母株不变。主机和客户端并发及非标准收获路径仍需实机验证。
- `StardewGenetics.Core/Origin` 区分跟随模板的 initial 与保留个体数据的 fixed。种植、组合和收获时传递标记。GenomeBinding.SyncTemplate 处理初始物品同步，独立于仅迁移结构的 Upgrade。旧物品无标记时对比完整模板，已知旧结构须与移除新增变体后的指纹一致。
- 跟随模板的物品与固定品系分堆，避免后续同步覆盖个体。只在原版 canStackWith 通过后附加遗传约束。刚购买、尚未绑定的常规种子按初始模板参与比较。原版 getOne 复制物品附加数据。
- Harmony 针对本机游戏程序集的种植和产物复制调用点。游戏升级后需复查补丁匹配和收获路径，不能匹配时撤销本模组补丁并报告错误。

### 育种入口与物品

[工作台注册](../Game/CropBinding.Station.cs)负责可放置设备、配方及纹理。[工作台菜单](../Game/CropBinding.Menu.cs)由设备、F8 或 `sg_breed` 打开，按当前分页和已选配子判断材料资格。提取要求物品 ID 匹配来源作物的收获物，并通过基因组和生存校验。配子共用一个物品 ID，以 `StardewGenetics.Core/Gamete` 保存配子 JSON，均衡及空配子沿用版本 1，不均衡配子专用版本 2。结构有效的异常配子可保存，组合时重新判断资格。规范化后的配子数据相同才允许原版堆叠。

操作时重新核对背包引用与数量。先预留空格或本次用尽的格子，再生成产物并扣料。组合成功后按子代来源生成原版种子，无法萌发的子代使用独立异常种子物品。两者沿用 GenomeBinding。亲本完整分离和[基因工程](../Game/CropBinding.Engineering.cs)共用 EnableGeneEngineering 开关。[EngineeringPlan](../Game/EngineeringPlan.cs)汇总同堆成本并预留输出位置。专用承载物没有配子数据，只用于工程耗材。

## 数据模型

下列类型均位于 `StardewGenetics.Core.Data`。配置用字符串 ID 描述副本，运行时列表保存对象引用。

| 源文件 | 类型与职责 |
| --- | --- |
| `Core/GeneticsConfig.cs` | `GeneticsConfig` 聚合 `Global`、按作物 ID 索引的 `Crops` 和按位点 ID 索引的 `Loci`。`GenomeDefinition` 保存名称、倍性、生存必需位点和各位点的初始等位基因 ID 列表。 |
| `Core/Data/GeneLocus.cs` | `GeneLocus` 定义位点 ID、位点条件概率、允许的等位基因和突变规则。 |
| `Core/Data/AlleleDefinition.cs` | `AlleleDefinition` 保存 ID、名称、描述、显性等级。 |
| `Core/Data/MutationRule.cs` | `MutationRule` 保存来源 ID、目标 ID 和方向权重。 |
| `Core/Data/GenomeData.cs`、`Genotype.cs` | `GenomeData` 保存规则指纹、来源、倍性、组合时的异常结果和位点到 `Genotype` 的映射。每个基因型记录位点 ID 及副本列表。 |
| `Core/Data/GameteData.cs` | `GameteData` 保存相同的三项元数据，按位点直接存放副本列表，另含修改记录。IsSourceUnrestricted 从标记读取，IsEmpty 和 IsBalanced 依实际副本计算，记录倍性允许在不均衡时继承亲代。 |
| `Core/Data/Data.cs` | GameteExtractionMode 描述提取方式，GameteModification 记录处理，SeedStatus 区分正常、异常和未知来源。 |
| `Core/Data/PloidyDefinition.cs` | 数据模型中独立的个体倍性校验，最低为 2。配子允许单倍。 |

### 对象共享与比较

- 配置快照、克隆、配子分离和组合使用独立的可变列表，共享只读等位基因定义。GenomeData.Clone 同时复制元数据和基因型。
- IsSameGenotype 按指纹、倍性、位点和等位基因 ID 的副本数量比较，忽略排列。来源及游戏品质等条件由调用方另行判断。
- SetGene 和 AddGene 直接更新字典，运行遗传操作前由服务统一校验。ValidateGamete 判断自然窗口。互补预览和提交共用 TryGetCombinedPloidy，按双方位点并集检查实际总副本数。组合成功后调用 GetSeedStatus 判断能否种植。
- 基因工程只处理配子。调用方将编辑中间态保存在独立列表，TryApplyEdit 通过校验后一次提交。游戏层负责成熟、消耗、解锁和物品保存。

### 制种与机器兼容

- 原版和复用 OutputSeedMaker 的升级机器直接生成对应种子。MachineDataUtility.GetOutputItem 在规则确定产物后绑定遗传数据，覆盖独立输出方法；直接投料路径只处理非预览、原本为空的机器新生成的 heldObject。
- CanApplyOutput 只在可验证的收获物上对本次制种匹配移除 seedmaker_banned 排除条件，不改共享配方。成品在进入背包前标为 fixed，沿用 GenomeBinding 的指纹升级、可萌发检查和堆叠规则。
- 自定义机器按制种委托、机器标识和投入产出对应关系判断。AdditionalSeedMakerIds 可补充非标准机器 ID。完全绕过上述调用的自定义生产系统需要单独适配。

### 性状接入与兼容性

- 首次种植绑定完成后应用生长缩短。HoeDirt.applySpeedIncreases 处理施肥后再按原始天数计算目标，只减去剩余差额，保留首阶段至少一天及成熟占位阶段。读档不额外执行缩减。
- Crop.harvest 每次调用独立记录首件常规产物。在原版确认收获成功后处理额外产量和再生间隔。奖励复制首件品质、写入母株数据，玩家收获时掉落到作物处，祝尼魔收获时送入小屋。原版产物在入包或掉落前按母株品质保底提升，已有较高品质不降低。
- [原产物性状](../Game/CropBinding.ProductTraits.cs) 挂接原版售价、体力及生命恢复，按来源和收获 ID 过滤，再读取实际产物的基因组。只有原版正值生效。
- 八位点扩容仍保留四位点及更早版本的结构投影。读取匹配的旧个体及配子时只升级指纹，不补齐新性状。跟随初始模板的物品再由 SyncTemplate 按当前品种更新。
- 新增 RegrowthRate 改变规则指纹。仅当旧指纹与去掉该位点后的指纹完全相同时，读取旧个体按倍性补齐 r。不会给旧草莓免费加速，也不覆盖新规则下刻意删除的位点。效果基础值与上限不参与指纹。

- ApplyMaturityMutation 返回新的常规收获物，调用方必须接收返回值。CreateHarvest 处理整批产物，额外产物排在常规产物后。GetExpressionMultiplier 读取母株基因组。
- IsAbnormalSeed 保存组合时的异常结果。单倍体强制标记异常，允许由 GenomeBinding 保存，ValidateGenome 仍拒绝单倍体亲本。GetSeedStatus 查询时另行检查生存条件，不重抽随机数。
- 版本 2 将平衡参数排除在结构指纹之外。GenomeBinding 通过当前配置重算版本 1 指纹，或映射再生位点引入前后的两个历史默认指纹，核验对应结构后再恢复副本。背包加载、入包及主机处理作物和成熟缓存时逐条升级。sg_inspect 只读并报告具体解码错误。

## 单元测试

[GeneticsServiceTests.cs](../../StardewGenetics.Tests/GeneticsServiceTests.cs) 使用 xUnit，包含默认 JSON、初始化、配置隔离、基因型等价、完全分离、配子动态判定与编辑、组合来源、萌发窗口和成熟突变等测试。默认文件使用 System.Text.Json 忽略属性名大小写读取，未走 SMAPI 游戏入口。[绑定测试](../../StardewGenetics.Tests/GenomeBindingTests.cs) 验证存档表示、异常拦截、来源、堆叠和收获缓存。[性状测试](../../StardewGenetics.Tests/CropTraitTests.cs) 覆盖天数、剂量、额外产量及再生位点兼容。最近执行结果见[验证基线](ROADMAP.md#验证基线)。
