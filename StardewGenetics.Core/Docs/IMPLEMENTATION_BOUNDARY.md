# Implementation boundary / 实现边界

The authoritative runtime is GeneticsCore and its contract-based services. The copied Core/ legacy engine, legacy persistence bindings and GeneticKernelAdapter remain reference/test assets during Alpha. The adapter is now obsolete for new integrations. Do not register it as a production kernel.

| Responsibility | Authoritative implementation |
|---|---|
| Definitions and identity | Contracts, Definitions |
| Segregation and reproduction | ContractGeneticKernel, ChromosomeSegregation, ReproductionPipeline |
| Mutation and expression | Expression |
| Engineering | Engineering |
| Lineage and material history | Lineage, History, Materials |
| Save state | CoreSaveState and transaction stores |

This is a boundary classification, not a completed dependency migration. Before excluding legacy sources from the production assembly, inspect all references (including tests and shared localization), migrate useful regression cases, and verify the build. Original preview project is unchanged.

权威运行时为 GeneticsCore 及基于新契约的服务。复制的 Core/ 旧引擎、旧持久化绑定和 GeneticKernelAdapter 在 Alpha 阶段暂作参考及测试资产。过渡适配器已标记过时，新集成不得将其作为生产内核。

定义与身份归 Contracts、Definitions；染色体分离及生殖归 ContractGeneticKernel、ChromosomeSegregation、ReproductionPipeline；突变与表达归 Expression；工程归 Engineering；家系及材料历史归 Lineage、History、Materials；存档归 CoreSaveState 与事务存储。

本次仅划定实现边界，尚未完成依赖迁移。将旧源码排除出生产程序集前，须检查全部引用（包括测试及共享本地化），迁移有效回归用例并验证构建。原预览项目不变。
