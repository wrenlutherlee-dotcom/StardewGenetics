# Maturity mutation preparation / 成熟突变准备

MaturityPreparation uses a stable material ID and host-assigned maturity cycle as transaction identity. It derives deterministic random draws from the host secret, save and request fingerprint, applies registered mutation rules, records genetic changes and commits a receipt even for no mutation. The host must authenticate actual plant identity, maturity transition, cycle and environment, and persist the cycle across reloads. This helper prepares only; no crop hook or visual phenotype update is enabled. Repeated regrowth can use distinct cycles only if the content policy permits.

MaturityPreparation 使用材料 ID 与宿主分配的成熟周期作为稳定事务身份，通过宿主秘密、存档及请求指纹派生确定性随机源，执行注册突变规则并记录遗传变化，无突变也须提交凭证。宿主须核验实际植株身份、成熟转换、周期及环境，并跨存档重载保存周期。本工具仅准备事务，尚未接入作物钩子或可视性状更新。再生作物仅在内容策略允许时使用不同成熟周期。
