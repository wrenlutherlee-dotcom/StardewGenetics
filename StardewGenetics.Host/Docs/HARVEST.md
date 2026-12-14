# Harvest preparation / 收获准备

HarvestPreparation creates a joint candidate for somatic harvest material. Products inherit the current plant genome, annotations and lineage, with a fresh batch ID. Regrowing plants retain their ID; non-regrowing plants become consumed. Stable plant ID and host-assigned harvest cycle identify the transaction. The host must validate maturity, cycle persistence, yield, regrowth policy, actual object mappings and writable output slots. This helper does not produce sexual offspring, spores or seeds, apply visual phenotype effects, or write game objects. One output batch per request; mixed-quality outputs need a later multi-output plan.

HarvestPreparation 为体细胞收获材料创建联合候选事务。产物继承当前植株基因组、注解与家系，并获得新批次 ID。再生植株保留身份，非再生植株进入已消耗状态。植株 ID 与宿主分配的收获周期确定事务身份。宿主须核验成熟、周期持久化、产量、再生策略、实际物品映射及可写输出槽位。本工具不生成有性后代、孢子或种子，不应用可视性状，也不写入游戏实体。每次仅一个输出批次；不同品质产物需要后续多输出规划。
