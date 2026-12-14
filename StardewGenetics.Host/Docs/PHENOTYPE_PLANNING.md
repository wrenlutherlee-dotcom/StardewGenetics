# Phenotype effect planning / 性状效果规划

PhenotypeEffectPlanning evaluates an authoritative active single individual and delegates each effect to its registered execution contract and handler. Blocked, non-triggered and expression-only effects without execution contracts produce no intents. Missing handlers, invalid values or handler failures suppress the entire intent set. The host must validate action IDs, payloads, target role and current revision before applying effects. This is not a game effect executor.

PhenotypeEffectPlanning 对权威的活跃单个个体计算性状，并将各效果交给注册的执行契约与处理器。阻断、未触发及无执行契约的纯表达效果不产生意图。缺少处理器、非法值或处理器失败时禁止应用整个意图集合。宿主应用前仍须校验动作 ID、载荷、目标角色与当前版本。本工具不是游戏效果执行器。
