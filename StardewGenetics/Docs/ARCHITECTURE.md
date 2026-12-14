# StardewGenetics 项目架构

本文依据 0.8.1 的解决方案、源码和配置整理。具体判定见 [遗传规则](GENETICS.md)，构建风险和待办见 [开发进度](ROADMAP.md)。下文描述源码中的调用关系，未验证游戏启动。

## 0.8.1 操作与预览

- BreedingSlots 以解锁容量和实际索引建立快照。育种、工程、田间取苗共用 CropBinding.Deliver，按扣料后可用空间预留整批产物，沿用 canStackWith，在副本上检查合堆余量，最后提交。工程另由 EngineeringPlan.TryCosts 校验材料。
- [预测](../Core/GeneticsService.Prediction.cs)只处理基因组和配置快照。工作台按需启动可取消的后台任务，返回计数，由 GeneticDisplay 在主线程按权限生成分页文本。实际繁殖不使用预测结果。
- 图鉴进入时重建页签与内容，使用 GuideIndex 限定页码。配子提示按染色体编号读取实际条数与各位点保存的等位基因列表。
- HUD 通过 Plant 查询耕地或花盆。DescribePlant 用本地化收获物名展示作物种类，按家系与完整基因组匹配个人登记名，只解码母株已有字段，跳过初始化、成熟与授粉流程。

## 难度与权限

启动和重新读档时，ModEntry.LoadRules 从文件重新建立配置。先由 ModConfig.ApplyTo 合入原有玩家参数，再由 EffectiveSettings.Load 解析并校验四个预设。仅 Custom 合并 CustomOverrides，Information、UnlockLevels 按键覆盖。倍率都基于本次加载的基础值，不写回成新的基础概率。核心与工作台只消费已解析规则。切换难度不重建模板或更换遗传引擎。

ModConfig.Visible 汇总信息策略、等级、鉴定标记和个人显示偏好。GeneticDisplay 统一生成作物、配子和预测文本。工作台、图鉴、家系、科研发现和操作回执另在各自入口过滤。未接入鉴定的样本按未知处理。调试命令仍可读原始数据。

ResearchProgress 保留原发现集合，用 SettledScore 和 EarnedExperience 保存已结算基础分与实际累计经验。旧档首次绑定以原分值为基线，新奖励按差值结算并保留小数。Technologies 保存满足过的操作门槛，职业、实习次数、工程总开关和当前信息权限单独检查。基因组的可选 BirthWindow 仅记录成种时与旧版 ±1 规则不同的倍性判定，旧记录默认 ±1。没有把难度名、经验倍率、信息权限或费用加入 SchemaId。

## 项目与依赖

`StardewGenetics.slnx` 包含两个面向 .NET 6 的 C# 项目，均启用可空引用类型和隐式 using。

| 路径 | 职责与依赖 |
| --- | --- |
| `StardewGenetics.csproj` | 生成 `StardewGenetics.dll`，引用 `Pathoschild.Stardew.ModBuildConfig` 4.4.0。启用 SMAPI 随附的 Harmony，复制 genetics.json 和 difficulty.json 到构建及发布目录。入口与核心编译在同一程序集。 |
| `manifest.json` | 声明模组 ID `StardewGenetics.Core`、入口 DLL、最低 SMAPI 4.0.0，未声明其他模组依赖。 |
| `ModEntry.cs` | SMAPI 入口，负责读取配置、构造服务、记录日志。 |
| [ModConfig.cs](../ModConfig.cs) | 合并 config.json 中的独立开关和平衡参数，补齐模板新增的配置项。 |
| [Game/GeneticDisplay.cs](../Game/GeneticDisplay.cs) | 复用遗传服务生成物品提示和二倍体图鉴文字，无游戏依赖。 |
| [Game/CropBinding.Tooltips.cs](../Game/CropBinding.Tooltips.cs) | 在原版悬浮框测量前追加文字，图鉴入口位于科研中心。 |
| [Game/CropBinding.cs](../Game/CropBinding.cs) | 注册背包事件、种植、成熟、收获和堆叠补丁，以及只读控制台命令 sg_inspect。 |
| [Game/CropBinding.SeedMaker.cs](../Game/CropBinding.SeedMaker.cs) | 接入制种委托、机器产物和直接投料路径，保留机器处理参数。 |
| [Game/SeedProduction.cs](../Game/SeedProduction.cs) | 校验收获来源、解析制种亲本并识别不同 ID 的制种机，无游戏依赖。 |
| [Game/CropBinding.Breeding.cs](../Game/CropBinding.Breeding.cs) | 注册配子、基因承载物和异常种子，核对收获物和配子并提交背包变更。 |
| [Game/BreedingSlots.cs](../Game/BreedingSlots.cs) | 按背包数量计算扣料与产物位置，不依赖游戏程序集。 |
| [Persistence/GameteBinding.cs](../Persistence/GameteBinding.cs) | 保存配子来源、结构指纹、倍性、副本与修改标记，恢复时校验结构。 |
| [Persistence/GenomeBinding.cs](../Persistence/GenomeBinding.cs) | 负责版本化编码、恢复和种植、堆叠、收获缓存校验，不引用游戏 API。 |
| `genetics.json` | 提供默认模板、作物模板、位点和基础突变表。 |
| `difficulty.json`、`DifficultyProfile.cs` | 四个预设、覆盖格式、校验和运行期规则快照。 |
| `ModConfig.cs` | 玩家偏好、预设选择、旧配置迁移和统一信息授权。 |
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

### 染色体与连锁

- `GeneticsService.Chromosomes` 缓存每个模板的固定地址，按编号分组分离，汇总组合后的实际条数。预览列举可能来源，不消耗随机数。游戏权限和材料扣减仍由游戏层处理。
- 位点列表的同一索引对应同源副本。基因组及配子的 `Chromosomes` 是与默认数量不同的编号到实际条数的稀疏表，0 表示整号缺失。空表代表标准套数。保留原 JSON 版本，旧数据缺少该字段时按 ID 确定性对齐并迁移环境和花色。旧档无法恢复历史相位。
- `ChromosomeOrder` 对等长的同号列表整体排序。不等长工程片段保留输入顺序。家系不参与遗传比较。
- `GeneEditingService.Chromosomes` 接收整条选择，高级入口仍使用 GeneCopy。InteractionRule 按实际位置及等位基因判断，科研按规则 ID 去重。

### 游戏绑定与存档边界

悬浮补丁只读物品 modData，替换当前绘制调用的文本，不修改物品描述。性状按该物品的基因组计算，额外产量显示固定件数及小数概率，不触发随机判定。图鉴对当前十二个位点枚举无序二倍体组合，用独立模板副本计算结果。图鉴是通用示例，调试命令 sg_inspect 仍可读取完整数据。

- GeneticsService 按来源限制有性入口，PropagateAsexually 复用单副本突变。独立无性产物直接以物品 ID 为来源，制种机探测不抽取变异。
- CropBinding.Environment 在播种预览和提交时仅扩展原版季节列表判断。换季读取母株，日更新按植株 modData 的 DrySince 计算缺水额度，不写地块湿度。花色分别绑定田间植株和彩色产物。
- 普通作物 SourceId 使用 Data/Crops 的种子键，即不含物品类型前缀的 ItemId。混合种子在游戏解析出实际作物后初始化。耕地与花盆的种植调用保留输入物品，验证来源及可种植状态。旧作物首次日更新或收获时补齐缺失数据。
- 物品和在地作物均以 modData 的 `StardewGenetics.Core/Genome` 存放版本 2 的 JSON。保存结构指纹、来源、倍性、异常判定和位点到副本 ID 的映射。解析时从服务快照恢复定义。无法验证的数据不自动重建，种植时拒绝，旧作物收获时保留原文并告警。
- 主机在日更新或快速成熟后生成 `StardewGenetics.Core/PendingHarvest`。收获时可补算，并在原版复制产物后、堆叠前写入。未收获成功保留缓存，再生阶段清空本轮缓存，母株不变。主机和客户端并发及非标准收获路径仍需实机验证。
- `StardewGenetics.Core/Origin` 区分跟随模板的 initial 与保留个体数据的 fixed。种植、组合和收获时传递标记。GenomeBinding.SyncTemplate 处理初始物品同步，独立于仅迁移结构的 Upgrade。旧物品无标记时对比完整模板。
- 跟随模板的物品与固定品系分堆，避免后续同步覆盖个体。只在原版 canStackWith 通过后附加遗传约束。原版 getOne 复制物品附加数据。
- [CropItemTemplates](../Game/CropItemTemplates.cs) 按 Data/Crops 的收获物反查种子模板，多个来源沿用制种机的首个匹配规则。种子身份优先。堆叠比较只读模板，读档、掉落拾取、背包或箱子收到物品、合堆目标实际增量时补齐无记录的普通作物。已有来源或损坏记录禁止回退到默认模板。作物表失效或遗传配置刷新时重建索引。
- [商店绑定](../Game/CropBinding.Shop.cs) 对原版 ShopMenu 货架隐藏遗传提示，按成交后手持数量的增量调用 [ShopVariants](../Game/ShopVariants.cs)。仅新生成的商品逐件判定，回购、存储和已有来源跳过。按有效位点及突变方向权重替换一个副本，结果固定并记录为商店变异。商店概率独立于遗传指纹和成熟事件。
- 非商店掉落和奖励在拾取、领取菜单或入库时为无记录的普通种子按堆抽取一次，复用相同的变异方向选择。成功与未命中都写入基因组。读档补录和已有堆数量增长不触发抽取。混合种子在成功种植后按实际作物判定。
- Harmony 针对本机游戏程序集的种植和产物复制调用点。游戏升级后需复查补丁匹配和收获路径，不能匹配时撤销本模组补丁并报告错误。

### 育种入口与物品

[工作台注册](../Game/CropBinding.Station.cs)负责可放置设备、配方及纹理。[工作台菜单](../Game/CropBinding.Menu.cs)由两台实体设备或科研中心快捷键按职责打开，育种台选择育苗材料与实验植株，工程台处理提取、组合、亲本完整分离和配子工程。F7 打开科研中心，F8 打开种质资源库。提取要求物品 ID 匹配来源作物的收获物，并通过基因组和生存校验。配子共用一个物品 ID，以 `StardewGenetics.Core/Gamete` 保存配子 JSON，均衡及空配子沿用版本 1，不均衡配子专用版本 2。结构有效的异常配子可保存，组合时重新判断资格。规范化后的配子数据相同才允许原版堆叠。

工作台重新核对背包引用、数量和权限。单次与批量育种共用提交路径，逐次生成并按物品 ID 与规范化遗传数据归组。[BreedingSlots](../Game/BreedingSlots.cs) 预留可合堆容量、空格及本次用尽的材料格。育苗在提交前核验收获物与整批费用。整批放得下才写家系、扣料、扣费、发放和记录科研发现。提交后按原格物品引用、剩余数量和权限刷新选材，不复用回填产物。组合成功后按子代来源生成原版种子，无法萌发的子代使用独立异常种子物品。两者沿用 GenomeBinding。组合预览和实际抽取共用 CombinationRisk，提示根据已保存的异常标记及当前生存条件解释原因，不重新抽取。

亲本完整分离与[基因工程](../Game/CropBinding.Engineering.cs)分别按科研等级与职业核验，EnableGeneEngineering 仅对配子工程调试放行。[EngineeringPlan](../Game/EngineeringPlan.cs)汇总同堆成本并预留输出位置。专用承载物没有配子数据，只用于工程耗材。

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

### 本地化与游戏内设置

[L.cs](../L.cs) 在显示时查找 SMAPI 翻译。英文为默认语言，中文资源也嵌入程序集供无游戏环境的测试使用。家系操作、职业、科研步骤及物品标识保持稳定。更换语言时刷新提示缓存和物品、设备、配方数据。

[ConfigMenu.cs](../ConfigMenu.cs) 在 GameLaunched 时通过可选 GMCM 接口注册常用设置。回调访问当前存档加载后的配置实例。保存时写入玩家配置，重新解析按键并清理提示缓存，不重建遗传服务或重抽成熟、授粉结果。

### 传统繁殖和授粉

[TryBreed](../Core/GeneticsService.Reproduction.cs) 只接收两个亲本，复用现有随机源、配子与萌发规则。工作台、田间和自交制种共用五种结果。权限、扣料、落物、家系与经验留在玩法层。

[实验植株](../Game/CropBinding.Seedlings.cs) 使用单一物品 ID 和现有基因组、家系及保护字段。主机本地取苗在入包成功后移除原株。客机请求携带植株标识与地图坐标，主机核验该玩家的距离、科研、苗龄和空格。主机在同一游戏线程暂存仅原请求者可领取的植株并移除原株，再用既有背包交接日志完成发放。跨会话保留待交付记录，客机有空格时自动领取。移栽以来源种子 ID 执行原版种植检查，Crop.modData 的 Experimental 标记保存实验身份和移栽时的职业加成，田间授粉只读取有效自然繁殖方式、环境和遗传条件，施肥重算不重复扣天数。

[授粉适配](../Game/CropBinding.Pollination.cs) 在主机遍历耕地与花盆，按 [作物设置](../PollinationRule.cs) 查找附近供粉株。Crop.modData 的 `StardewGenetics.Core/Pollination` 存储[版本 1 周期记录](../Persistence/Pollination.cs)，包括方式、双亲家系、结果和已编码子代。缺字段即新周期，损坏或未来版本不重抽。母株、成熟收获缓存与授粉结果各自独立。成功收获时才登记子代并交付。

### 制种与机器兼容

- 原版和复用 OutputSeedMaker 的机器默认克隆，保留按作物配置自交。预览跳过抽取，同一产物引用用弱表去重。MachineDataUtility.GetOutputItem 在规则确定产物后绑定遗传数据，覆盖独立输出方法；直接投料路径只处理非预览、原本为空的机器新生成的 heldObject。
- CanApplyOutput 只在可验证的收获物上对本次制种匹配移除 seedmaker_banned 排除条件，不改共享配方。成品在进入背包前标为 fixed，沿用 GenomeBinding 的指纹升级、可萌发检查和堆叠规则。
- 自定义机器按制种委托、机器标识和投入产出对应关系判断。AdditionalSeedMakerIds 可补充非标准机器 ID。完全绕过上述调用的自定义生产系统需要单独适配。

### 性状接入与兼容性

- 首次种植绑定完成后应用生长缩短。HoeDirt.applySpeedIncreases 处理施肥后再按原始天数计算目标，只减去剩余差额，保留首阶段至少一天及成熟占位阶段。读档不额外执行缩减。
- Crop.harvest 每次调用独立记录首件常规产物。在原版确认收获成功后处理额外产量和再生间隔。奖励复制首件品质、写入母株数据，玩家收获时掉落到作物处，祝尼魔收获时送入小屋。原版产物在入包或掉落前按母株品质保底提升，已有较高品质不降低。
- [原产物性状](../Game/CropBinding.ProductTraits.cs) 挂接原版售价、体力及生命恢复，按来源和收获 ID 过滤，再读取实际产物的基因组。只有原版正值生效。
- GenomeBinding 和 GameteBinding 按格式版本及实际位点、副本恢复当前定义。旧指纹无需预先登记。运行时数据统一携带当前指纹，核心仍校验输入属于当前规则。收藏与家系快照按需读取，原文和节点编号保持不变。
- 仅为明确识别的再生位点引入前的基因组按倍性补齐 r。其他缺失位点保持原样，配子不补位点。跟随模板的物品再由 SyncTemplate 按当前品种更新。

- ApplyMaturityMutation 返回新的常规收获物，调用方必须接收返回值。CreateHarvest 处理整批产物，额外产物排在常规产物后。GetExpressionMultiplier 读取母株基因组。
- IsAbnormalSeed 保存组合时的异常结果。单倍体强制标记异常，允许由 GenomeBinding 保存，ValidateGenome 仍拒绝单倍体亲本。GetSeedStatus 查询时另行检查生存条件，不重抽随机数。
- 版本 2 将平衡参数排除在结构指纹之外。背包加载、入包及主机处理作物和成熟缓存时逐条升级。sg_inspect 只读并报告具体解码错误。

## 科研成长

[ResearchProgress](../Game/ResearchProgress.cs) 独立于游戏 API，按唯一发现、实验和职业推导经验及权限。遗传核心仅提供稳定性和性状等判定。[科研入口](../Game/CropBinding.Research.cs) 通过玩家 modData 的 `StardewGenetics.Core/Research1` 保存记录，按个人旧收藏补录。打开科研中心时汇总农场成员已鉴定的二倍体位点组合，个人经验和权限独立。

实体设备及科研中心快捷键入口复用菜单的布局和选择校验，按入口限制分页。物品入包记录接触，登记完成观察与鉴定，育种和工程在成功写入产物后记录教程步骤。界面更新不触发奖励。

[特殊发现分类](../Game/GeneticDiscovery.cs) 复用已有配子合法性和组合判定，按实际提取及组合结果归类。仅在全部产物写入后保存至个人科研档案的 Discoveries；旧档无该字段时按空记录处理。

[工作台配方同步](../Game/CropBinding.Station.cs) 在读档、每日开始和科研记录更新后按玩家等级核对配方。两张工程配方不走默认授予。旧档低于门槛时将原制作次数暂存到玩家 modData，解锁时恢复，保留已有设备和材料。

## 家系与来源

普通种子和成熟作物首次获得时就写入家系引用。同一模板的普通商店、掉落和奖励材料共享 F0 初始节点。连续购买时只读计算货架原型的预期编号，成交后只为实际获得的品系建档。变异商品与野生变异另建 F0，商店名称不参与编号。旧物品保留已有引用，缺少编号时依据明确的初始标记补档，无法确认历史的标记为未知。悬浮提示只读校验对应节点，混合、未知和断链均不推断世代。

[FamilyTree](../Persistence/FamilyTree.cs) 使用扁平节点和双亲引用。农场 modData 在 `StardewGenetics.Core/Family1/` 下按 SHA-256 标识存储不可变样本快照，物品和作物仅携带 `StardewGenetics.Core/Family1` 引用。首次日期不参与身份判定。打开[家系页](../Game/CropBinding.FamilyMenu.cs)时建立反向索引，按层遍历并合并重复祖先。

[家系绑定](../Game/CropBinding.Family.cs) 接入种植、收获、提取、组合、改名和工程产物，仅克隆制种直接传递来源，自交记录两个相同亲本。收藏使用可选 Family 字段，旧档保留原文。遗传核心、指纹与经验去重均独立于家系。

[堆叠](../Game/CropBinding.Stacking.cs) 在原版允许的基础上校验遗传身份和物品属性。`FamilyProtected` 仅允许双方均受保护且同家系时合堆。InventoryMenu.leftClick 与 rightClick 仅在当前调用内标记手持物和被点击物，结束时恢复上下文。跨家系手动合并仍校验完整遗传结构、品质、名称、收获标记和保护。自动合堆要求相同来源与模板状态，工作台提前计算产物家系键，提交时才归档。世代由节点记录，家系键沿用操作、数据、标签与亲本，不引入新的逐件世代。普通堆实际转入后才更新目标的 `Family1`，保留原堆余量的引用。`mixed` 和 `unknown` 为混合和未知来源的保留值，不创建共同祖先，代次向后传递为空。种植、收获和制种传递保护标记。部分直接修改数量的原版菜单保留同来源限制。第三方直接改数量的路径不保证追溯准确。

## 品系收藏与委托

[工作台记录页](../Game/CropBinding.Journal.cs) 负责物品复核、背包扣料和金币发放。[BreedingJournal](../Persistence/BreedingJournal.cs) 在玩家 `modData` 的 `StardewGenetics.Core/Journal1` 中保存首次登记的名称、日期、基因组及已完成委托 ID。收藏复用 GenomeBinding 判等，展示和委托使用当前性状参数。

[BreedingOrder](../Persistence/BreedingOrder.cs) 解析独立的 [breeding-orders.json](../breeding-orders.json)。默认表嵌入程序集，模组目录缺失时生成，读档重新加载。工作台按世界日期筛选，交付时复核季节、作物与全部条件。个人完成记录沿用 Journal1 的 Completed，一次性使用原 Id，季节和每周委托追加周期标识。无法读取的记录保留原文。

## 单元测试

[GeneticsServiceTests.cs](../../StardewGenetics.Tests/GeneticsServiceTests.cs) 使用 xUnit，包含默认 JSON、初始化、配置隔离、基因型等价、完全分离、配子动态判定与编辑、组合来源、萌发窗口和成熟突变等测试。默认文件使用 System.Text.Json 忽略属性名大小写读取，未走 SMAPI 游戏入口。[绑定测试](../../StardewGenetics.Tests/GenomeBindingTests.cs) 验证存档表示、异常拦截、来源、堆叠和收获缓存。[性状测试](../../StardewGenetics.Tests/CropTraitTests.cs) 覆盖天数、剂量、额外产量及再生位点兼容。最近执行结果见[验证基线](ROADMAP.md#验证基线)。

## v0.8.2 种质资源库（开发分支）

- `GeneBank` 保存每次存入的快照、数量、收藏及存入顺序。快照包括物品 ID、品质和完整 modData。原版染色对象附带颜色与图层标记，普通对象维持原快照格式。旧 `Locked` 字段继续读写，仅在主机确认交接日志无未决事务时清除当前库存中的旧标记。历史日志中的前态、后态和槽位证据保持原文；育种日志的家系保护继续生效。
- `GeneBankView` 将独立库存投影为按作物、可见基因型及可见详细字段分组的列表。品质用于计数和临时筛选。界面仅使用已授权的遗传字段，因此研究未解锁时相应材料可显示在同一行，搜索也仅匹配有权查看的基因型。底层身份仍是独立库存记录。
- `CropBinding.GeneBankMenu` 使用原版 InventoryMenu 绘制并命中背包；鼠标事件映射到事务槽位，物品在库和背包之间直接转移。菜单不会持有物品。可用槽位不足时，扣除已交付的数量。
- `GeneBankCapacity` 与游戏物品适配层按品质升序、同品质足量单条优先并结合存入顺序规划可交付数量。默认只占用空格并保留完整快照。背包已满且存在兼容堆叠时，玩家可确认混合继续取出。混合复用手动堆叠的遗传及物品限制。预演只改副本，事务在确认后按实时状态重算，并记录槽位前后快照及实际库存扣减。
- `CropBinding.GeneBankNetwork` 和 `CropBinding.GeneBankHandoff` 负责主机授权、背包所有者交接、回执去重和异常隔离。`GeneBankTransferJournal` 校验库存身份、槽位证据与快照数量守恒，并继续读取历史交接。农场 modData 随游戏存档保存。客机取苗的待交付记录标明领取者，不进入共享库存视图，普通取出与收藏操作无法使用这些记录。新版交接在客机背包变更的同一流程中记录持久回执。重连后可凭已同步回执和背包后态补写库存后态，或在客机停止交接且背包仍为前态时取消。同一会话内若能证明交接从未执行，原槽被其他物品占用也可取消。旧日志无持久回执，继续按旧证据核对。交接超时后客户端只查询原请求状态。证据不全时保留日志。
- 支持可等价恢复的原版普通对象与染色对象。完整游戏编译、联机和界面验收以当前提交的 Actions 和实机结果为准。
