# 玩家设置与遗传图鉴

## 难度与自定义规则

在 GMCM 选择难度，或编辑模组目录下的 `config.json`。保存后返回标题画面再读档。未设置难度时使用 Normal。旧档第一次使用新版前建议备份。联机建议全员采用相同配置。

基础参数来自 `genetics.json` 和原有玩家设置。`difficulty.json` 包含四套可修改预设。仅选择 Custom 时才从 CustomBase 指定的预设继承，再应用 CustomOverrides。Information 和 UnlockLevels 逐键合并。不要把修改后的倍率再乘回基础概率。下面是合并到个人配置的片段，保留你已有的其他设置。

```json
{
  "Difficulty": "Custom",
  "CustomBase": "Hardcore",
  "CustomOverrides": {
    "Information": {
      "Genotype": "Visible",
      "Ploidy": "Visible",
      "OffspringPrediction": "Hidden"
    },
    "ExperienceRate": 1.25,
    "BeneficialWeight": 1.5,
    "CarrierUnits": 1,
    "UnlockLevels": { "Extract": 4 }
  }
}
```

| 规则 | 含义 |
|---|---|
| MutationRate | 成熟时总突变概率倍率，0～10 |
| BeneficialWeight / HarmfulWeight | 有益、有害突变方向权重倍率，0～10。按显性等级判定，花色中性，稳定性以 S 为优 |
| AllowHarmful / AllowStabilityMutation | 是否允许有害方向、稳定性位点自然突变。未填稳定性开关时沿用个人设置 |
| AllowAbnormalGametes | 是否允许独立提取时抽中异常分离。遗留和工程异常材料保留 |
| OddSegregation | Random、Lower、Upper，正常奇倍体独立提取随机、向下或向上取整 |
| Compatibility | Standard 标准互补，Assisted 允许普通空配子辅助组合，Strict 限制亲本和配子匹配 |
| SourcePolicy | Standard 沿用来源和万能供体规则，SameSource 限同来源，包括工程新增 |
| SeedRisk / PloidyWindow | 随机异常率倍率 0～10，种子可偏离初代的倍数 0～10，均不绕过结构与生存检查 |
| ExperienceRate | 新科研成果倍率 0.81～10，经验上限 18750。下限为达到 15000 满级线预留空间 |
| UnlockLevels | 与 ResearchLevels 同名的功能及 0～10 等级。保留关键实验前的等级上限 |
| SelfCost / NurseryCostRate | 自交消耗 1～999 株，育苗单价倍率 0～10，按单株向上取整 |
| EngineeringEnabled / CarrierUnits | 是否开放工程，每个承载物槽消耗 1～10 件。源配子与新增供体不加倍。关闭工程免第二道工程突破 |
| FreeCopyAndInduction | 复制、诱导免承载物，仍检查权限 |
| TraitForecast | 开启后仅预测性状，仍需预测、兼容性和表型权限。关闭时按基因型和倍性权限附加位点与组合，染色体权限控制排列细节 |

Information 使用以下键。Phenotype 为表型，Genotype 为基因型，Ploidy 为倍性，GeneticStability 为稳定性，GameteComposition 为配子组成，MutationDetails 为突变详情，CompatibilityDetails 为兼容性，OffspringPrediction 为预测，Pedigree 为家系，Chromosomes 为染色体排列。

- Visible 直接可见，个人显示开关仍然有效。
- Hidden 隐藏。
- ResearchUnlocked 按对应技术等级开放。普通等级策略支持部分基因型检测。
- IdentificationRequired 需要科研门槛和具体样本鉴定。当前没有完整鉴定实验，实际按未知处理，登记不会自动公开数据。希望满级可以直接看到时请改用 ResearchUnlocked。

难度切换只影响后续操作与可见内容，不重抽已有种子、成熟缓存或授粉结果。旧科研成果首次结算保留原值，已满足的操作等级门槛保留，职业、实习次数、总开关和信息权限仍独立检查。切换难度与改动作物模板是两种操作。直接修改 InitialCrops 或删除旧位点仍可能影响旧档。

## 语言与游戏内配置

界面跟随游戏语言。简体中文读取 `i18n/zh.json`，英文及未提供翻译的语言使用 `i18n/default.json`。自定义品系名称、外部委托自定义文本、已保存的样本描述保留原文。

安装可选模组 **Generic Mod Config Menu** 后，在其设置中选择 Stardew Genetics。显示和快捷键等即时选项保存后生效。难度、基础预设与染色体规则需要重新读档。重置只影响面板内的项目，不清空自定义模板或逐作物配置。

| 设置 | 生效时机 |
|---|---|
| 取苗键、科研中心键、基因型和性状显示 | 保存后下次操作或查看 |
| 最低取苗天数、育苗费、自交消耗、移栽减免 | 下次取苗、育苗、自交或移栽 |
| 默认自然自交、异交、半径和授粉概率 | 下一次尚未判定的授粉；逐作物配置优先，已保存的授粉结果不重抽 |

未安装 GMCM 时可编辑 `config.json` 后重新读档。遗传规则、模板和科研等级表仍通过文件配置。

## 掉落和奖励种子

`config.json` 中的 `RewardSeedVariantChance` 默认是 `0.05`。打怪、锄地、宝箱、任务和其他非商店来源共用这个概率。新种子每堆抽一次，混合种子与混合花种在每次成功种植后按实际作物抽取。设为 0 可关闭，设为 1 可测试所有可用变异。已有基因和读档补录不重抽。商店和田间成熟概率独立设置。

## 商店变异

在 `config.json` 中编辑 `ShopVariantChances`。键使用商店 ID，`*` 适用于未单独配置的店铺。概率范围为 0～1，0 关闭该店变异，1 适合测试。旧配置会自动补入缺少的默认项。

```json
{
  "ShopVariantChances": {
    "Joja": 0.002,
    "SeedShop": 0.0033333333333333335,
    "Traveler": 0.25,
    "*": 0.0025
  }
}
```

Joja、皮埃尔、旅行商人和其他店铺平均每 500、300、4、400 件出现一件变异。每件独立抽取，没有保底。命中后按非零位点概率选择位点，再按方向权重和来源副本数选择一次替换，只保留可萌发结果。稳定性位点遵循 `AllowStabilityMutation`。没有有效方向时保留普通品。调整 `BaseMutationChance` 不会改变商店概率。

## 传统繁殖与权限

旧配置首次升级自动补写字段。以下为默认值，种子 ID 不含 (O) 前缀。

- `SelfCost` 为每次工作台自交消耗的同堆实验植株数量，默认 1，范围 1～999。异交需要同一来源的两个格子，各扣一件。
- `NurseryFee` 是每株育苗费，默认 20 金，有效范围 1～9999。仅接受成熟收获物，每件培育一株实验植株。兼作种子的产物必须有收获标记。田间取苗不收育苗费。科研等级满足育苗条件后，玩家可指向相邻、未成熟且未授粉的健康植株，按住左 Shift 并右键取苗，成功后移除原株。客机需预留一个空背包格，由主机校验请求。手持实验植株右键空耕地移栽。`SeedlingDays` 默认 1，传统育种职业额外省一天。田间不提供人工授粉快捷键。
- `Pollination` 控制自然授粉。Self 和 Cross 默认都开。Window 默认 1，表示成熟前一个阶段或再生剩一天即可参与。Chance 为尝试率 0.25，Radius 默认 1，中心加周围八格。CrossShare 为单株异交相对自交的权重参数，默认 0.5 时每个候选等权。HiveRadius 为 5 格，蜂房使 CrossShare 增加 HiveBonus 0.25，不叠加。两种半径上限 16。室外降雨倍率 Rain 为 0.6，非温室季节倍率 Seasons 默认都是 1。温室仅乘 Greenhouse 1.1。
- `CropPollination` 按作物替换整套规则，未填写的属性使用内置默认值。例如 `"CropPollination": {"745": {"Cross": false, "Chance": 0.4}}`。
- `ResearchLevels` 对应[默认等级表](WIKI.md#科研入门)。Nursery 和 Self 最高 4，Extract、Combine、Copy、Cut、Separate、Delete、Insert 最高 9，防止突破死锁。Split 为传统路线亲本完整分离，Separate 为工程配子完全分离。Universal 控制跨来源结合，Purify 控制直接纯化。显示开关不能提高权限。DeveloperMode 默认关闭，开启后允许 sg_inspect 查看调试数据。

## 田间繁殖方式 / Natural reproduction

在 config.json 合并以下示例，返回标题后重新读档。示例中的覆盖没有内置到作物模板。

```json
{
  "NaturalReproduction": "Both",
  "CropReproduction": { "472": "SelfOnly", "745": "CrossOnly", "Example.Seed": "Sterile" }
}
```

| 模式 | 自然自交 Self | 自然异交 Cross |
|---|---|---|
| Both | 是 | 是 |
| SelfOnly | 是 | 否 |
| CrossOnly | 否 | 是 |
| Sterile | 否 | 否 |

按种子 ID 精确匹配。缺省或未知作物选项回退全局，未知全局值按 Both 处理。原 Pollination 或 CropPollination 的 Self、Cross 仍可禁用对应方式。双方都得允许异交。工作台、基因工程和无性来源保持原规则。按住左 Shift 查看植株，无须新增按键配置。

Merge the example into config.json and reload the save. Per-seed overrides take priority over the global mode. Existing Self and Cross switches can still veto each method. Both plants must allow crossing. These settings only apply to field pollination.

## 试玩挑战：培育早熟草莓

在 `config.json` 中只修改下列同名字段，保留其他设置，重启游戏。以下是试玩建议，平衡性待实测。

```json
{
  "ShowPhenotype": true,
  "ShowGenotype": false,
  "EnableGeneEngineering": false,
  "BaseMutationChance": 0.25
}
```

默认草莓已有 Aa。在工作台将草莓育苗后自交或选择两个来源兼容的亲本，种下子代，在相同施肥条件下比较首次成熟时间。挑出早熟株，将收获物分批制种，再给种子改名。科研 4 级后打开基因型显示，检查是否选到了 AA，再比较不同品系的后代。克隆制种可保留收获物基因，不能阻止下一轮成熟突变。

新手可全程显示基因型。想尝试更多变异，可把基础突变概率调回 0.5。对 Ss 母株，这会把进入突变判定的概率从 12.5% 提到 25%，实际变化还取决于位点和方向。

## 用种子制造机扩繁

在 `genetics.json` 的 `asexualProducts` 填独立无性产物 ID，`asexualSources` 填有种植数据的无性作物种子 ID。均不带类型前缀。同一作物只选对应方式。无性来源优先于 Self，`cloneMutationChance` 默认 0.001，每批判定一次。修改后重启游戏。

SeedMakerMode 默认 Clone，按收获物实际遗传信息和原产量制种。SeedMakerModes 按种子 ID 覆盖。可选 Self 每批自交一次，未形成合子时回退混合种子。繁殖配置从版本 1 升级时，全局 Self 转为 Clone，默认半径 3 调为 1，保留逐作物设置。若原本主动设置了这两个全局值，可在升级后重新指定。

复用原版制种方法或明确产出对应种子的升级机器可自动识别。若模组用了独立机器 ID 和自定义随机产出方法，可在 `config.json` 的 `AdditionalSeedMakerIds` 数组里填入该机器的实际 ID，保存后重新读档。示例中的 ID 需要替换。

```json
{
  "AdditionalSeedMakerIds": ["(BC)ExampleMod.IridiumMachine"]
}
```

不要填写显示名称或其他加工机器。完全绕开游戏机器产物和投料接口的模组需要额外适配。使用 `sg_inspect` 对照投入前的收获物和取出的种子；自然突变在下一次作物成熟时仍可能发生。
启动一次新版模组，返回标题画面后编辑模组目录下的 `config.json`，保存并重新读档。首次补齐参数时沿用同目录 `genetics.json` 的值。已有的玩家设置优先。普通调参只需编辑 `config.json`，无需改模板或重建存档。

## 显示与权限

| 设置 | 初始值 | 作用 |
|---|---|---|
| UprootKey | MouseRight | 取苗键，可设 None 禁用。与科研键重复时优先保留科研键。 |
| UprootModifier | LeftShift | 取苗时需按住的修饰键。设为 None 时无需按住修饰键。 |
| UprootDays | 1 | 最低实际生长天数，至少一天，GMCM 范围 1～28 天。停长不计入，要求过高时可能在成熟前没有取苗窗口。 |
| ResearchCenterKey | F7 | 自由行动时打开科研中心。填写单个 SMAPI 按键名，例如 `F10`，保存并重新读档生效。无效名称实际回退至 F7。 |
| ShowPhenotype | true | 显示首次生长、适用时的再生缩短、额外产量和遗传稳定性 |
| ShowGenotype | true | 显示基因型、配子携带的副本，控制育种工作台中的基因字母 |
| EnableGeneEngineering | false | 仅调试放行配子工程操作。不解锁亲本完整分离、职业或配方。开启后在可自由活动时用 SMAPI 控制台命令 `sg_carrier` 领取一件测试用基因承载物 |
| AllowStabilityMutation | false | 是否允许稳定性位点参与自然突变 |

例如只看性状，把 ShowGenotype 改为 false，ShowPhenotype 保持 true。两个都关闭时不追加遗传提示。调试命令 `sg_inspect` 仍显示完整信息。

按科研中心快捷键（默认 F7），进入育种图鉴，点击位点标签切换，或用滚轮、左右键翻页。图鉴按当前配置显示农场已登记鉴定的二倍体位点组合。配子没有成株表现型。收获物提示使用自身携带的基因，可能与母株不同。稳定性是本轮不进入位点判定的概率，进入位点判定也可能没有实际突变。

## 基因承载物

达到科研 5 级时自动学习基因工程工作台和基因承载物配方。用精炼石英 × 1、史莱姆泥 × 5、树液 × 2 制作一个紫色基因承载物。正常游玩时选择职业后按等级解锁操作；亲本完整分离仅限传统育种 7 级。

## 染色体与互作

GMCM 或 `config.json` 可修改以下两项，保存后重新读档。首次生成配置从 `genetics.json` 读取默认值。

| 设置 | 默认 | 作用 |
|---|---|---|
| IgnoreCoordinates | false | 开启时跨来源允许同名位点坐标不同，仍保留连锁和染色体数检查。基础工程仍要求整条且编号相同 |
| MaxMissingChromosomes | 0 | 按目标作物统计可缺少的染色体副本总条数。不会抵消额外条数，也不会把已生成的异常物品转换成普通种子 |

`config.json` 的 ResearchLevels.AdvancedEngineering 默认 10。原操作等级及职业限制同时生效。

在 `genetics.json` 中配置全局 positions，作物可用同名字段覆盖个别地址。chromosomeCount 默认 2。例如以下两个位点在一号染色体，相距 200。位置不可重复。recombinationPer100 默认 0.1，设为 0 表示同号完全连锁。requireSameCopy 默认关闭，开启时内置抗旱协同要求正表达的速生副本与 D 在同一条上。

```json
{
  "chromosomeCount": 2,
  "positions": {
    "GrowthRate": { "chromosome": 1, "position": 100 },
    "Drought": { "chromosome": 1, "position": 300 }
  }
}
```

顶层 interactions 默认空表。以下示例在同一个体的不同染色体上发现 A 与 B 时，将产量加成乘以 0.9。按配置顺序先乘 factor 后加 add，受目标上限约束。target 选择有数值效果的位点。设 lethal 为 true 时改为致死判定，可以省略 target。不要重用已有科研记录的规则 ID。

```json
{
  "interactions": {
    "GrowthYield": {
      "first": "GrowthRate", "firstAllele": "A",
      "second": "Yield", "secondAllele": "B",
      "scope": "DifferentChromosomes",
      "target": "Yield", "factor": 0.9, "add": 0
    }
  }
}
```

scope 可选 SameLocus（同位点两份）、SameChromosome（同编号不同位点）、SameCopy（同编号同副本不同位点）及 DifferentChromosomes（不同编号）。改变布局会改变存量材料的连锁解释，建议先备份存档。

## 作物库和位点

参见 [46 种作物对照表](CROPS.md)。原版作物不一定有全部十二个位点。Cold、Heat、Drought 分别使用 C/c、T/t、D/d，FlowerColor 使用 F+、F-。初始模板的每个位点副本数必须符合倍性。反季生长与播种阈值分别使用 `genetics.json` 的 `survivalThreshold` 和 `plantingThreshold`，前者不得高于后者。抗旱与速生加成用 `droughtGrowthBonus`，填 0 关闭。以上比例均在 0～1 之间。

A、B、R、S 之外，可配置 Quality（Q、q、Q+）、Value（V、v、V+）、Nutrition（E、e、E+）、Healing（H、h、H+）。品质按档位填写，最多 3 档，售价、体力和生命加成按比例填写。

## 新增或修改作物初始基因

在 `config.json` 中找到 `InitialCrops`，用种子 ItemId 作为键。以下示例覆盖防风草，实际使用时保留其他设置和其他作物条目。

```json
{
  "InitialCrops": {
    "472": {
      "Name": "防风草",
      "Ploidy": 2,
      "Genes": {
        "GrowthRate": ["A+", "A"],
        "Yield": ["B", "b"],
        "RegrowthRate": ["r", "r"],
        "Stability": ["S", "s"]
      }
    }
  }
}
```

每个条目是完整模板，优先于 `genetics.json` 的同名作物，移除条目后恢复内置模板或全局回退。可以省略不需要的位点，省略项不从全局补齐。不要带 `(O)` 前缀。每个位点的副本数必须等于 Ploidy，至少二倍体，基因 ID 区分大小写。可用其他模组已注册的种子 ID。

读档或物品入包时同步跟随模板的种子和普通收获物。已标记的育种结果、改名物品、突变品、配子、异常种子和已种下的植株保留原基因。旧版没有来源标记，首次升级按旧默认或当前模板的完整基因型识别，恰好相同的旧育种品系也可能被识别为初始品系。升级前可为需要保留的旧种子改名并备份存档。

## 自定义育种委托

第一次运行后，打开模组目录的 `breeding-orders.json`。它独立于 `config.json` 和科研委托。返回标题画面，修改并保存文件，重新读档即可生效。文件是完整的 JSON 数组，追加委托时在相邻对象之间放逗号。以下示例单独使用会只保留一份委托。

```json
[
  {
    "Id": "winter_melon_weekly",
    "Source": "PowdermelonSeeds",
    "Client": "艾芙琳",
    "Crop": "霜瓜",
    "Gold": 1200,
    "Seasons": ["winter"],
    "Repeat": "Week",
    "Requirements": { "Quality": 1, "Nutrition": 0.4 }
  }
]
```

这份委托要求在冬季交付一件遗传品质保底至少银星、体力恢复加成至少 40% 的霜瓜，每周可交一次。

- `Id` 必须唯一，不能含 `@`。存档按编号和周期记录完成状态。修改同一委托请保留编号与周期，更换编号会视为新委托。
- `Source` 填种子 ID 字符串，不带 `(O)`，可查[作物表](CROPS.md)。模组作物需有游戏作物数据并能绑定收获物。`Client`、`Crop` 仅用于显示，`Gold` 是正整数。
- `Seasons` 可列出 `spring`、`summer`、`fall`、`winter` 中的一季或多季。省略或填 `[]` 表示全年。按交付当天的世界季节判定，库存也可用。
- `Repeat` 省略时为 `Once`（每人一次）。`Season` 为每年每个开放季节一次。`Week` 为每个开放季节的 1～7、8～14、15～21、22～28 日各一次。
- `Requirements` 至少填写一项，所有下限须同时满足。0 表示必须有正向效果。生长和再生比例上限为 0.8，稳定性上限为 1。

| 键名 | 填写方式 |
|---|---|
| GrowthRate、RegrowthRate | 首次生长、再生时间缩短比例。再生只用于可再生作物 |
| Yield | 平均额外产量，按件数填写，可用小数 |
| Quality | 遗传品质保底，1 银星、2 金星、3 铱星 |
| Value、Nutrition、Healing | 原产物售价、体力恢复、生命恢复的加成比例 |
| Stability | 遗传稳定性，例如 0.99 表示至少 99% |

填写 `[]` 可清空委托。单项错误或重复编号会跳过并在 SMAPI 日志提示。整份 JSON 无法解析时沿用上次有效表或内置默认值，不覆盖原文件。备份后可将文件移出模组目录，重新读档生成内置默认表 `breeding-orders.json`。自定义性状上限与作物位点可能影响目标可达性。

## 平衡参数

| 设置 | 本次随包默认值 | 含义 |
|---|---|---|
| AbnormalSegregationChance | 0.05 | 独立提取发生异常分离的概率 |
| AbnormalSeedChance | 0.05 | 普通配子组合直接产生异常种子的概率，生存条件另计 |
| BaseMutationChance | 0.5 | 有稳定位点时乘以 s 副本占比，得到整体触发概率 |
| MutationChances | 各位点 0.2 | 进入位点判定后，该位点的条件概率 |
| MutationWeights | 分位点和方向 | 同一位点内的相对权重，0 表示不选此方向 |
| ExtraDominantBonuses | 生长和再生 0.6，品质 0.85，其他普通性状 0.5 | 每个额外正显性副本的倍率加成，设为 0 恢复原剂量公式 |
| TraitEffects | 分位点 | BaseValue 是基础效果，MaxValue 是上限，时间按比例填写，产量按件数填写 |

概率填 0 到 1 之间的数，例如 5% 写 0.05。权重允许大于 1。修改方向权重时保留原键名和大小写，A→a 和 a→A 是两条不同方向。请保留文件中的其他设置。

这些设置不会改变版本 2 的结构指纹。已生成的异常结果和成熟缓存不会重抽。位点、等位基因、显性等级、突变方向、内置模板与全局生存条件仍在 `genetics.json` 中维护。旧指纹不阻止读档。请保留旧品系使用的位点和等位基因 ID，删除或改名会使携带这些 ID 的记录无法解析。可通过 `sg_inspect` 检查具体缺失的定义。

## 种质资源库（v0.8.2）

- `GeneBankAccess`：默认 `PlacedTerminal`，要求世界中存在已放置的资源库终端。`Free` 允许直接访问，`PhysicalOnly` 需要在终端附近通过实体交互打开。
- `GeneBankKey` 默认 `F8`，`None` 禁用。科研中心默认 `F7`。若快捷键冲突，请设置不同按键。
- `GeneBankDetailedClassification` 默认 `false`，可在 GMCM 中切换。简易模式按作物、基因型分组，详细模式再按家系与世代细分。未解锁的字段遵循难度、显示偏好和科研权限。
- 品质筛选每次打开默认为全部，在当前窗口临时生效。悬停库存行查看各品质数量。左键转移一叠，右键转移一个，按住 Shift 点击库存行可尽量取出。背包旁的「一键存入」存入全部合格材料。
- 「全部」包括收藏库存。「收藏」视图中存入会标记收藏，取出后重新存入「全部」会成为普通库存。将鼠标放在库存行上按 F 可切换收藏，多条记录的分组会先打开记录列表。
- 默认取出占用空格。满包时可确认混合兼容堆叠。取消混合后已取出的物品留在背包，尚未交付的数量留在库内。混合丢失的家系或世代信息无法通过拆堆恢复。
- 远程联机各端使用同一模组构建和玩法配置。主机授权库存写入，未决交接或损坏日志会暂停写入和旧锁迁移。保存原始存档和日志以供核对。分屏和断线重连仍待实机验收。
