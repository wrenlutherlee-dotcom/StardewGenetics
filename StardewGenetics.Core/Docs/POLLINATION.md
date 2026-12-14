# Pollination prototype / 授粉原型

The service filters candidates through registered reproduction eligibility and fertility, selects by positive finite weights, extracts pollen at transfer time, and stores the actual gamete with donor, recipient and expiry. Fertilization extracts only the recipient gamete and consumes the transfer after an attempt. Host supplies time, candidate weights and IDs.

服务按已注册生殖资格与可育规则筛选供体，以有限正权重选择，在传递时提取花粉，并记录实际配子、供受体及期限。受精只提取受体配子，尝试融合后消耗记录。时间、候选权重及 ID 由宿主提供。

Current limitations: in-memory single-threaded prototype; no save/load, immutable transfer snapshot, recipient revision check, transaction or custom selection registry. The earlier boolean transfer pipeline remains separate and must be retired before release. Kernel exceptions and persistent consumed IDs need further handling. Build/tests not verified.

当前限制：内存单线程原型，尚无存读档、不可变传递快照、受体版本校验、事务及自定义选择注册。此前布尔授粉流程仍独立存在，正式版前须淘汰。引擎异常及已消耗 ID 的持久化仍待处理。编译测试未验证。
