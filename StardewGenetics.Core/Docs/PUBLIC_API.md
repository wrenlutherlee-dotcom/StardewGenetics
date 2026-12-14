# Alpha API boundary / Alpha API 边界

The first capability is IGeneticsQuery: material validation, development assessment, phenotype evaluation and genetic equivalence. It exposes no registry, save state or random operation. Collection results are copied into read-only views. GeneticsCore.Query supplies the capability; the host must expose the interface rather than the mutable composition root.

首个能力接口 IGeneticsQuery 提供材料校验、发育评估、性状计算及遗传等价判断。不暴露注册表、存档状态或随机操作。集合结果复制为只读视图。GeneticsCore.Query 提供该能力；宿主应公开接口而非可变组合根。

Planned capabilities: Registry, Operations, Resources, Events. Prediction, API negotiation, ownership, authorization, structured error contracts and version stability are not yet implemented. Alpha only; tests added but not executed.

后续能力：Registry、Operations、Resources、Events。生殖预测、API 版本协商、所有权、授权、结构化错误契约及版本稳定性尚未实现。仅 Alpha；已添加测试但未执行。
