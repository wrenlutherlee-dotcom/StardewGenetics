# Numeric effect projection / 数值效果投影

NumericEffectProjection computes absolute targets from unmodified host baselines and current modifiers. Additive modifiers are summed before multiplicative modifiers; the highest-priority override replaces both. Conflicting equal-priority overrides reject the entire projection. Values are clamped to declared bounds; duplicate property/source pairs and invalid values are rejected. Empty modifiers restore the baseline. The host must maintain a reliable unmodified baseline, handle other mods' changes, map validated actions to modifiers, and apply absolute targets safely. This is for persistent numeric properties, not one-shot rewards, discrete colors or game writes.

NumericEffectProjection 从宿主提供的未修正基准和当前修正计算绝对目标值。先加法聚合再乘法聚合；最高优先级覆盖替代两者，同优先级不同覆盖值拒绝整个投影。结果限制在声明范围内，拒绝重复属性/来源组合及非法值。无修正时恢复基准。宿主须维护可靠原始基准、处理其他模组变化、将已验证动作映射为修正并安全应用绝对值。本工具适用于持续性数值属性，不处理一次性奖励、离散颜色或游戏写入。
