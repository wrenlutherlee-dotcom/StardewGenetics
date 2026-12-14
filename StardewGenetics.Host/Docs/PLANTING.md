# Planting preparation / 种植准备

PlantingPreparation validates explicit seed and plant mappings for the same species and prepares a joint candidate over inventory and plant slots. A single seed retains its material ID; a stacked seed is split into a new one-unit batch. Genome, lineage and generation are unchanged. The host must supply actual plant slot observations, verify physical planting eligibility, and commit through a recoverable adapter. No SMAPI crop hooks, mutation or harvest are enabled.

PlantingPreparation 校验同物种的种子与植株角色映射，并在库存与植株槽位联合视图中准备候选事务。单粒种子保留身份，堆叠种子拆出独立单份批次；基因组、家系与世代不变。宿主须提供实际植株槽位观察、验证种植条件并通过可恢复适配器提交。尚未接入 SMAPI 作物钩子、突变或收获。
