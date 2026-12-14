# Maturity mutation preparation / 成熟突变准备

MaturityPreparation uses a stable material ID and host-assigned maturity cycle as transaction identity. It derives deterministic random draws from the host secret, save and request fingerprint, applies registered mutation rules, records genetic changes and commits a receipt even for no mutation. The host must authenticate actual plant identity, maturity transition, cycle and environment, and persist the cycle across reloads. This helper prepares only; no crop hook or visual phenotype update is enabled. Repeated regrowth can use distinct cycles only if the content policy permits.

The Host now observes `Crop.newDay(int,int,int,int,GameLocation)` after vanilla growth. It accepts only a live, bound Crop that is still the exact crop in the supplied HoeDirt tile and has reached the vanilla harvest-ready phase. The first maturity event uses cycle 0 and trigger `stardew.maturity`. A per-Crop ModData marker is written as Pending before Core preparation, preserving the original event timestamp for retries; after Core commit (or an exact reused receipt), the marker becomes Completed. Invalid marker identity, failed Core commit or failed marker verification blocks further Host writes for the save session. A successful maturity mutation refreshes flower color from the new genotype.

This first integration deliberately handles only the initial maturity cycle. Regrowth-cycle advancement, maturity effects beyond registered mutations, environment-factor calculation, save-failure injection and live-game acceptance remain pending. The marker and Core checkpoint are both persisted by the game save, but this is not proof of atomic disk durability.

MaturityPreparation 使用材料 ID 与宿主分配的成熟周期作为稳定事务身份，通过宿主秘密、存档及请求指纹派生确定性随机源，执行注册突变规则并记录遗传变化，无突变也须提交凭证。宿主须核验实际植株身份、成熟转换、周期及环境，并跨存档重载保存周期。本工具仅准备事务，尚未接入作物钩子或可视性状更新。再生作物仅在内容策略允许时使用不同成熟周期。

Host 现于原版 `Crop.newDay(int,int,int,int,GameLocation)` 完成后观察作物生长。仅接受仍存活、已绑定、仍是指定 HoeDirt 瓦片中同一 Crop 实例且达到原版可收获阶段的作物。首次成熟使用周期 0 和触发器 `stardew.maturity`。每株 Crop 的 ModData 标记会先写入 Pending，保留原始事件时间以供重试；Core 提交成功（或精确复用既有凭证）后再写入 Completed。标记身份无效、Core 提交失败或标记校验失败时，本存档会话后续 Host 写入会被冻结。成熟突变成功后，会按新基因型重新计算花色。

本次接入有意只处理首次成熟。再生成熟周期推进、注册突变以外的成熟效果、环境因子计算、保存故障注入及实机验收仍待完成。标记与 Core 检查点由游戏保存共同持久化，但这不代表磁盘原子持久性已经得到证明。
