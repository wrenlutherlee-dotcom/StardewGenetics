# Core API

Core 提供与游戏无关的遗传能力。跨模块契约以仓库级 [公共 API](../../Docs/API.md) 为准；本文件说明能力边界，不复制接口签名。

- **Genetics**：材料/基因组校验、遗传等价、发育评估及性状表达查询。
- **Registry**：启动阶段注册物种、遗传结构、位点、等位基因、规则、性状和受支持扩展定义；完成后冻结。
- **Operations**：执行有身份、指纹和修订约束的遗传计算；计算不等于实体兑现、库存扣料或事务提交。
- **Resources**：查询已登记材料、生命周期、家系节点、祖先关系及授权扩展数据。
- **Events**：发布已提交领域事件，并按订阅者授权范围投递。

Core 不依赖 Stardew Valley、SMAPI、Harmony 或 Host；不公开可变运行时、候选状态、任意事务回调或绕过授权的修改入口。材料身份、家系身份和基因型等价不可互相替代。A4 新增内部宿主事务组合件 `ClonalProductionPreparation` 与 `GeneticsCore.CreateClonalOutcome`（仅接受已注册 Clonal 规则），属于 Core/Host 集成契约而非稳定公开查询 API。API 当前为 Alpha，具体签名与能力以源码为准。

定义见 [DATA_MODEL](../../Docs/DATA_MODEL.md)，规则见 [GENETICS](../../Docs/GENETICS.md)，扩展见 [EXTENSIONS](../../Docs/EXTENSIONS.md)。
