# StardewGenetics 项目架构

本文依据 0.1.0 的解决方案、源码和配置整理。具体判定见 [遗传规则](GENETICS.md)，构建风险和待办见 [开发进度](ROADMAP.md)。下文描述源码中的调用关系，未验证游戏启动。

## 项目与依赖

`StardewGenetics.slnx` 包含两个面向 .NET 6 的 C# 项目，均启用可空引用类型和隐式 using。

| 路径 | 职责与依赖 |
| --- | --- |
| `StardewGenetics.csproj` | 生成 `StardewGenetics.dll`，引用 `Pathoschild.Stardew.ModBuildConfig` 4.4.0。入口与核心编译在同一程序集。 |
| `manifest.json` | 声明模组 ID `StardewGenetics.Core`、入口 DLL、最低 SMAPI 4.0.0，未声明其他模组依赖。 |
| `ModEntry.cs` | SMAPI 入口，负责读取配置、构造服务、记录日志。 |
| `genetics.json` | 提供默认模板、作物模板、位点及突变表。 |
| `Core/GeneticsService.cs` | 校验配置、计算指纹、创建和校验遗传数据、提取和组合配子、判断萌发。依赖数据模型和 .NET 标准库。 |
| [Core/GeneticsService.Harvest.cs](../Core/GeneticsService.Harvest.cs) | 同一遗传服务的收获与表达逻辑。游戏层每轮调用一次 CreateHarvest，负责防止重复事件。 |
| `Core/GeneEditingService.cs` | 依赖 GeneticsService，只对配子解除来源限制或提交经校验的编辑副本。 |
| `../StardewGenetics.Tests/` | 通过项目引用依赖主项目。测试工程将主项目的 JSON 链接到输出目录，按 `PreserveNewest` 复制。 |

### 初始化与调用边界

1. SMAPI 调用 `ModEntry.Entry`，由 `helper.Data.ReadJsonFile<GeneticsConfig>` 读取模组目录中的配置。读取结果为空时抛出异常。通过 SMAPI 的 ReadConfig 读取 AllowStabilityMutation，默认关闭。
2. `GeneticsService` 接受可选的 `Random`，先校验配置，复制可变集合形成独立快照，再计算 `SchemaId`。
3. 成功时入口公开 `Genetics` 并记录指纹。异常时记录错误并重新抛出。入口未注册作物事件，也未调用育种或突变方法。

依赖方向为游戏入口 → 遗传服务 → 数据模型。核心源码没有引用 SMAPI 或 StardewValley。按项目约束，游戏交互应留在核心之外。测试直接构造服务，构建时仍依赖主项目。

## 数据模型

下列类型均位于 `StardewGenetics.Core.Data`。配置用字符串 ID 描述副本，运行时列表保存对象引用。

| 源文件 | 类型与职责 |
| --- | --- |
| `Core/GeneticsConfig.cs` | `GeneticsConfig` 聚合 `Global`、按作物 ID 索引的 `Crops` 和按位点 ID 索引的 `Loci`。`GenomeDefinition` 保存名称、倍性、生存必需位点和各位点的初始等位基因 ID 列表。 |
| `Core/Data/GeneLocus.cs` | `GeneLocus` 定义位点 ID、位点条件概率、允许的等位基因和突变规则。 |
| `Core/Data/AlleleDefinition.cs` | `AlleleDefinition` 保存 ID、名称、描述、显性等级。 |
| `Core/Data/MutationRule.cs` | `MutationRule` 保存来源 ID、目标 ID 和方向权重。 |
| `Core/Data/GenomeData.cs`、`Genotype.cs` | `GenomeData` 保存规则指纹、来源、倍性、组合时的异常结果和位点到 `Genotype` 的映射。每个基因型记录位点 ID 及副本列表。 |
| `Core/Data/GameteData.cs` | `GameteData` 保存相同的三项元数据，按位点直接存放副本列表，另含修改记录。IsSourceUnrestricted 从标记读取，异常状态由服务按原始来源动态判断。 |
| `Core/Data/Data.cs` | GameteExtractionMode 描述提取方式，GameteModification 记录处理，SeedStatus 区分正常、异常和未知来源。 |
| `Core/Data/PloidyDefinition.cs` | 数据模型中独立的个体倍性校验，最低为 2。配子允许单倍。 |

### 对象共享与比较

- 配置快照、克隆、配子分离和组合使用独立的可变列表，共享只读等位基因定义。GenomeData.Clone 同时复制元数据和基因型。
- IsSameGenotype 按指纹、倍性、位点和等位基因 ID 的副本数量比较，忽略排列。来源及游戏品质等条件由调用方另行判断。
- SetGene 和 AddGene 直接更新字典，运行遗传操作前由服务统一校验。配子结构校验允许编辑异常倍性，组合校验再核对初代范围。组合成功后调用 GetSeedStatus 判断能否种植。
- 基因工程只处理配子。调用方将编辑中间态保存在独立列表，TryApplyEdit 通过校验后一次提交。游戏层负责成熟、消耗、解锁和物品保存。

### 收获接口与兼容性

- ApplyMaturityMutation 返回新的常规收获物，调用方必须接收返回值。CreateHarvest 处理整批产物，额外产物排在常规产物后。GetExpressionMultiplier 读取母株基因组。
- IsAbnormalSeed 保存组合时的随机异常结果。GetSeedStatus 查询时另行检查生存条件，不重抽随机数。
- 配置升级时移除独立的未减数概率，补齐每个位点的 mutationChance 与模板的 Stability 副本。方向 chance 改为相对权重。概率及稳定性开关参与指纹，旧指纹数据需迁移。

## 单元测试

[GeneticsServiceTests.cs](../../StardewGenetics.Tests/GeneticsServiceTests.cs) 使用 xUnit，包含默认 JSON、初始化、配置隔离、基因型等价、完全分离、配子动态判定与编辑、组合来源、萌发窗口和成熟突变等测试。默认文件使用 System.Text.Json 忽略属性名大小写读取，未走 SMAPI 游戏入口。最近执行结果见[验证基线](ROADMAP.md#验证基线)。
