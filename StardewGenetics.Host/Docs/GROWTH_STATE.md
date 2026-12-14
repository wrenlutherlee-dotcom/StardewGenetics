# Growth state / 生长状态

GrowthBaselineState stores the original non-genetic phases and last applied phases with save and material identity. Recalculation requires exact agreement with the last applied vector; unknown external changes are rejected. SmapiGrowthState writes only initial growth phases, verifies the result, saves the state in crop modData and attempts compensation on failure. The caller must authenticate the plant, run on the host game thread immediately after vanilla speed calculation for first capture, and stop on reconciliation errors. No event hook or automatic rebasing is installed. The maturity sentinel is untouched.

GrowthBaselineState 按存档及材料身份保存非遗传基准与上次应用阶段。重算要求当前阶段与上次应用完全一致，拒绝未知外部修改。SmapiGrowthState 仅写入初始生长阶段，验证结果并在 crop modData 保存状态，失败时尝试补偿。调用者必须核验植株身份，在宿主游戏线程执行，首次捕获须紧随原版速度计算，并在对账异常时停止。尚未安装事件钩子或自动重建基准，不修改成熟哨兵。
