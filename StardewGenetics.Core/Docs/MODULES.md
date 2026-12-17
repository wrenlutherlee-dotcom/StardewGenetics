# Core 模块说明

Core 是独立遗传学引擎，不依赖游戏、SMAPI、Harmony、Host 或 Base。

| 模块 | 职责 |
|---|---|
| Contracts / Definitions | 身份、遗传结构、染色体、位点、等位基因、物种及规则定义与校验。 |
| Reproduction | 配子形成、染色体分离与重组、融合、子代形成、发育评估、克隆及授粉遗传结果。 |
| Expression | 基因表达、剂量、条件表达、互作、突变及表型聚合。 |
| Engineering | 对已登记遗传材料执行受约束的复制、编辑、分离及其他工程操作。 |
| Materials / Lineage / History | 材料身份、批次数量、生命周期、亲本、世代、家系及历史来源。 |
| Persistence | 存档快照、版本/规则指纹、计算日志、提交回执及恢复候选验证。 |
| Operations / Transactions | 计算请求幂等、候选状态准备、权威提交、材料授权及事务边界。 |
| Integration | 游戏无关的库存计划、联合事务契约、恢复证据及同步协议。 |
| API | 受限查询、注册、操作、资源与事件入口。 |

## 调用与维护约束

1. 定义和规则先注册、校验并冻结，再创建存档级运行时。
2. 存档运行时隔离家系、材料生命周期、授粉状态及计算日志；恢复构造独立候选并完整校验。
3. 遗传算法只产生可验证的计算结果和候选状态，不直接操作游戏实体或库存。
4. 材料授权与操作授权在提交路径再次核验；请求 ID、输入指纹和修订号约束幂等与并发冲突。
5. 已提交事件与事务回执关联；事件投递不能代替提交。
6. 同一遗传规则只能有一个权威实现；Host、Base 和扩展不得复制遗传算法。
7. 材料 ID、家系 ID、个体身份、批次身份和基因型等价表达不同语义。`ClonalProductionPreparation` 仅通过已注册 Clonal 规则消耗来源材料并登记独立克隆批次，不直接提交库存或实体。
8. 有性生殖、无性克隆、工程操作及自然授粉使用明确业务入口，共用底层定义与校验。
9. Core 负责遗传状态与提交证据；游戏实体恢复和物理库存证明由 Host 负责。
10. 新增模块前先检查现有职责能否承载；拆分类文件不意味着新增架构层。

权威规则、数据、持久化、扩展及多人协议分别见仓库级 [GENETICS](../../Docs/GENETICS.md)、[DATA_MODEL](../../Docs/DATA_MODEL.md)、[PERSISTENCE](../../Docs/PERSISTENCE.md)、[EXTENSIONS](../../Docs/EXTENSIONS.md)、[MULTIPLAYER](../../Docs/MULTIPLAYER.md)。需求状态只维护在 [REQUIREMENTS](../../Docs/REQUIREMENTS.md)。

## 当前公共查询能力边界

`IGeneticsQuery` 当前只提供材料校验、发育评估、表型效果计算和遗传等价；材料历史及家系/祖先查询位于 `IGeneticsResources`，事件订阅位于 `IGeneticsEvents`。当前尚无纯繁殖预测和独立稳定性评价查询 API。不得引用生产排除的旧 `GeneticsService.Prediction` 作为新 Core 能力。物种无关的材料角色已包含 seed、plant、harvest、gamete、spore 和 vegetative，但生殖执行策略仍由物种规则及 `IGeneticKernel` 提供；`ContractGeneticKernel.Extract` 委托 `ChromosomeSegregation.Split`，已支持 `RecombinationPer100`（生产自然生殖默认零率，冻结参数生效，A3.7 回归覆盖），算法存在与完整扩展/实机验收仍需区分。内容指纹与有效规则指纹共用内部规范化 JSON 递归写入；联机联合事务按权威事件/母株/周期/规范事务身份与事件负载指纹/受精回执/候选材料区分花朵主产物与子代种子，所有花朵输出仍由表型规划器验证颜色；候选子代与权威回执材料按身份、类别、倍性、染色体副本数、等位基因及 CopyIndices 精确一致（内部共享结构与精确比较，LifecycleService 原行为不变），母株与子代仅比较物种/结构兼容，不要求兼容规则指纹完全相同。

## 扩展边界

遗传材料生命周期、发育、生殖资格、授粉概率及遗传结果归 Core；空间环境、实际成熟时机与实体操作归 Host。不得强制所有物种遵循作物生命周期。扩展核查见 [REQUIREMENTS](../../Docs/REQUIREMENTS.md) C31/C32。
