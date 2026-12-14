# Discrete effect projection / 离散效果投影

DiscreteEffectProjection computes absolute single-value or set-valued properties from host baselines. Single properties require one allowed value and override modifiers. Sets support add/remove or override. Highest priority override replaces other modifiers; conflicting equal-priority overrides or simultaneous addition/removal of the same value reject the projection. Empty modifiers restore the baseline. Color mixing and codominant expression belong to content rules, not this projection. No game writes or baseline persistence are implemented.

DiscreteEffectProjection 从宿主基准计算单值或集合属性的绝对目标。单值属性要求一个合法值及覆盖修正；集合支持增加、移除或覆盖。最高优先级覆盖替代其他修正；同优先级覆盖冲突或同时增删同一值则拒绝整个投影。无修正时恢复基准。颜色混合及共显性表达由内容规则定义，不由投影器决定。尚未实现游戏写入或基准持久化。
