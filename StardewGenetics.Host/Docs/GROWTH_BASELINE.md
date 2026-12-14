# Growth baseline / 生长基准

Capture reads ordinary crop phase durations only at the start of growth, excluding the final maturity sentinel. The caller must establish that vanilla and other intended non-genetic speed adjustments have just completed and genetic effects have not yet been applied. Projection divides total duration by a positive speed multiplier, rounds to nearest day (ties away from zero), preserves zero phases and at least one day per positive phase, and allocates remaining days proportionally to baseline excess duration. A multiplier of one preserves the baseline. No hooks, persistent baseline storage or writes are enabled.

Capture 仅在生长起点读取普通作物阶段天数，排除最后成熟哨兵。调用者须确认原版及预期的非遗传速度修正刚完成且尚未应用遗传效果。投影将总天数除以正速度倍率，四舍五入至整数天，保留零天阶段及正天阶段至少一天，并按基准超出最低天数的比例分配剩余天数。倍率为一保持原基准。本轮未启用钩子、持久基准存储或写入。
