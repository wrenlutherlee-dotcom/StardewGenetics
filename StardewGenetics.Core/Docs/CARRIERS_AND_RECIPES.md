# Carriers and operation recipes / 承载物与操作配方

An empty carrier has no genetic record, species or schema. Registered carrier definitions constrain material kind and maximum nominal/copy count. Loading and transfer return new snapshots. Recipes bind a registered operation ID to genetic inputs, consumption flags, abstract resource requirements and expected output count. Preparation checks available resources and returns a consumption plan; it never changes inventory.

空承载物不具有遗传记录、物种或结构。承载物定义约束材料类别及最大名义倍性/副本数。装载与转移返回新快照。配方将遗传操作 ID 与遗传输入、消耗标志、抽象资源需求和预期输出数量绑定。准备阶段检查可用资源并返回消耗计划，不修改库存。

Prototype limitations: no physical item IDs, automatic carrier allocation, transaction commit, reservation, replay protection, operation parameter binding, mixed-kind operation handler, output carrier constraints or JSON loader yet. Recipe registration does not yet cross-check operation existence. Host must revalidate resources and identities before atomic commit. Random operation results must not be repeatedly previewed for free. Build/tests not verified.

原型限制：尚无实体物品 ID、自动承载物分配、事务提交、资源预留、防重放、操作参数绑定、混合输入类型处理器、输出承载约束及 JSON 加载。配方注册尚未交叉验证操作存在性。宿主须在原子提交前重新校验资源和身份。随机操作不能免费反复预览刷结果。编译测试未验证。
