# Kernel boundary / 遗传内核边界

ReproductionPipeline and PollinationService depend on IGeneticKernel rather than GeneticKernelAdapter. The legacy adapter implements the interface; ContractGeneticKernel uses the new chromosome segregation service and copies genetic content without inheriting birth markers. Hosts choose the implementation explicitly.

ReproductionPipeline 与 PollinationService 依赖 IGeneticKernel 而非旧适配器。旧适配器实现该接口；ContractGeneticKernel 使用新染色体分离服务，克隆遗传内容而不继承出生标记。宿主显式选择实现。

The new implementation does not yet perform crossover/recombination. It is not a feature-equivalent replacement for the legacy kernel. Clone provenance and heritable abnormality policies remain to be unified. No default implementation switch, legacy removal or build verification in this change.

新实现尚未进行交换重组，不是旧内核的功能等价替代。克隆来源及可遗传异常策略仍待统一。本次未切换默认实现、删除旧代码或执行编译验证。
