# Initial material / 初始遗传材料

InitialMaterialFactory creates an individual directly from a registered species and schema. It preserves phased template order, explicitly records chromosome counts, attaches the definition fingerprint and validates the result in strict mode. Noncontiguous chromosome numbers and registered positive ploidies do not require the legacy adapter.

InitialMaterialFactory 直接根据注册物种和结构创建个体。保留模板相位顺序，显式记录染色体数量，附加定义指纹并严格校验结果。非连续染色体编号及注册的正整数倍性不依赖旧适配器。

Creation is deterministic and does not imply viability, lineage assignment, unique individual identity, mutation or resource consumption. These belong to later lifecycle services. No default kernel switch or build verification.

创建过程确定性执行，不代表存活资格、家系分配、唯一身份、突变或资源消耗。这些由后续生命周期服务负责。未切换默认内核或执行编译验证。
