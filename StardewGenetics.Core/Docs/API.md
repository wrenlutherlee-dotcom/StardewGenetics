# Core API

Core 提供与游戏无关的遗传能力。跨模块契约以仓库级 [公共 API](../../Docs/API.md) 为准；本文件说明能力边界，不复制接口签名。

- **Genetics**：材料/基因组校验、结构合法性、位点表达、遗传等价、发育评估、表型表达、能力/定义目录、亲本兼容性、显式随机模拟、纯繁殖概率预测及独立稳定性门槛查询。查询不写日志、不消耗生产随机、不创建正式材料、不改变父本或存档；预测在受限规则下精确枚举，无法低成本精确计算或超组合上限时返回明确能力限制。
- **Registry**：启动阶段注册物种、遗传结构、位点、等位基因、规则、突变稳定性门槛、性状、效应、载体、配方、扩展生命周期状态/转换及物种特定遗传策略；完成后冻结。重复标识、缺失引用、非法定义及冻结后注册拒绝；扩展标识受所有者命名空间约束。
- **Operations**：执行有身份、指纹和修订约束的遗传计算及可选批次操作；计算不等于实体兑现、库存扣料或事务提交。Core 提供隔离候选准备服务供可信宿主使用。
- **Resources**：查询已登记材料、生命周期、遗传变化历史、生命周期定义、家系节点、祖先关系及授权扩展数据；返回不可变快照/只读集合。
- **Events**：发布已提交领域事件，并按订阅者授权范围投递；提供可靠游标投递工具。事件不持久化保证由宿主决定。

Core 不依赖 Stardew Valley、SMAPI、Harmony、Host、Base 或第三方游戏框架；不公开可变运行时、候选状态、任意事务回调或绕过授权的修改入口。材料身份、家系身份和基因型等价不可互相替代。Core 只提供通用遗传领域能力、合法性约束、资源注册契约及领域运行必需定义；官方默认作物遗传资源、默认基因/性状内容及玩法平衡目标归属 Base（见仓库级 ARCHITECTURE.md），现有内置项不含官方默认内容；B0.1–B0.3 已建立 Base 独立工程、最小官方样本资产 `StardewGenetics.Base/assets/genetics.json`（临时验证参数，非完整官方内容/最终平衡）与 StardewUI Continued 最小只读 UI 浏览器（真实游戏/Content Patcher/StardewUI Continued 加载待验证）；B0.3 未修改 Core 公共 API 或生产源码，Core 不依赖 StardewUI/SpaceCore/GMCM，只读浏览器仅消费既有 `GetCatalog()` 快照。A4 新增内部宿主事务组合件 `ClonalProductionPreparation` 与 `GeneticsCore.CreateClonalOutcome`（仅接受已注册 Clonal 规则），属于 Core/Host 集成契约而非稳定公开查询 API。A5 补充结构地址/模板校验、配子倍性/空载体规则、可选 `MutationStabilityRule` 稳定性门槛及物种限定、冻结前表达交叉引用校验、确定性候选/规则排序与稳定快照。A6 公开 `GeneticsApiVersion.Current=0.2.0-alpha`、`GeneticsCapabilities`/`GeneticsCatalog`、`AssessStructure`/`EvaluateExpression`、`CheckReproduction`/`SimulateReproduction`/`PredictReproduction`、`EvaluateStability`、Resources 的遗传变化与生命周期定义查询，以及 `RegisterSpeciesKernel`/`RegisterLifecycleState`/`RegisterLifecycleTransition`；`ReproductionPrediction` 明确区分 `Exact`、`Unsupported`、`LimitExceeded`。A7 完成公开契约集中审查与最小修复：未知规则预测返回 `Unsupported` 与 `core.prediction.unknown_rule`，缺失/空 Schema 等无效注册返回 `InvalidOrDuplicate`，`GetGeneticHistory` 对供体材料与前后记录家系引用执行授权；复核确认查询/模拟/预测/稳定性查询无生产副作用、返回只读快照、注册冻结与恢复边界一致。公共 API 保持 `0.2.0-alpha` 候选并建立 Core/Host 冻结候选基线，未冻结为最终版本，具体签名与能力以源码为准。

定义见 [DATA_MODEL](../../Docs/DATA_MODEL.md)，规则见 [GENETICS](../../Docs/GENETICS.md)，扩展见 [EXTENSIONS](../../Docs/EXTENSIONS.md)，需求状态见 [REQUIREMENTS](../../Docs/REQUIREMENTS.md)。

## B6.0 基因工程 API 边界（2026-12-18，仅文档；未改 Core 公共 API）

- 当前 Core 公开 API 仍为 `0.2.0-alpha`，未新增/修改接口；`IGeneticsOperations.CalculateEngineering` 仅计算日志/回执，不等于提取、扣料、费用、时间、任务或持久化授权；`CarrierService`/`GeneticCarrier`/`CarrierTransferPlan` 现有语义为整份 `GeneticRecord` 载体，**不是** D12.2 单等位基因遗传承载物模型。
- 已归档需求 D12.1–D12.7 与调查（[BASE_DESIGN.md](../../Docs/BASE_DESIGN.md) 2.7/28、[REQUIREMENTS.md](../../Docs/REQUIREMENTS.md) B6.0）要求 Core 负责单等位基因/空白承载物数据、来源/日期/溯源、定向提取与编辑合法性（替换/原子多位点/指定副本/Core 合法性下跨物种；结构/倍性编辑延期）、独立结果身份/血缘 `Engineering`/遗传变化历史；这些契约尚未设计/批准/实现，不能从旧 `GeneEditingService`/旧引擎或通用编辑原语推定已具备。任何 Core 公共扩展须另行批准并考虑存档/指纹/第三方兼容；`RealRemoteWritesEnabled=false` 与真实 XP 默认关闭保持。B6.0 未 build/test，详见 [TESTING.md](../../Docs/TESTING.md) B6.0。
