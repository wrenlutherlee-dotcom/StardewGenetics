# Carrier transfer planning / 载体转移规划

CarrierTransferPlan prepares a genetic-only move of one tracked material from a source slot to an unbound target slot, preserving its material ID and validating the target carrier definition. The projected genetic inventory must remain unique. Empty physical carriers are ordinary stackable resources, not genetic individuals. A missing genetic slot does NOT prove an empty physical carrier exists. The host must verify the target item, actual empty carrier quantity, ownership, source removal and physical resource changes before joint commit. This helper does not perform loading, unloading, consumption or physical writes; multi-unit batches require explicit splitting first.

CarrierTransferPlan 规划单份已登记材料从来源槽位转移至无遗传绑定的目标槽位，保留材料 ID 并校验目标载体定义。候选遗传库存必须保持身份唯一。空白实体载体作为普通可堆叠资源，不登记为遗传个体。缺少遗传槽位不代表实际存在空白载体；联合提交前宿主必须验证目标物品、空白载体数量、所有权、来源移除及实体资源变化。本工具不执行装卸、消耗或实体写入；多份批次须先显式拆分。
