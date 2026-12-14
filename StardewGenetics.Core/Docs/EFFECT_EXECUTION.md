# Effect execution contracts / 性状效果执行契约

EffectExecution validates numeric or discrete values, bounds, allowed values and trigger IDs before calling a reusable handler. Duplicate IDs are rejected. Missing handlers skip execution and warn once per effect per runtime; genetic records are not changed. Handler exceptions return failure. Freeze closes execution definitions and handler registration. Multiple trait rules can contribute to the same effect; a conceptual multi-effect trait currently uses multiple contribution rules.

EffectExecution 在调用可复用执行器前验证数值或离散值、范围、允许值及触发 ID。拒绝重复 ID。缺失执行器时跳过执行，每个运行时每种效果警告一次，不修改遗传记录。执行器异常返回失败。冻结关闭执行定义及执行器注册。多个性状规则可贡献同一效果；概念上的多效果性状目前使用多条贡献规则。

Core owns genetic effects (mutation, recombination, fertility); Base and extensions own game effects. This is a trusted host planning API, not game execution. JSON registration, dependency grants, structured extra parameters, effect-definition cross-validation and host authority enforcement remain pending. Tests added but not executed.

Core 负责遗传效果（突变、重组、生育能力）；Base 及拓展负责游戏效果。此处为可信宿主计划接口，不是游戏执行。JSON 注册、依赖授权、结构化额外参数、效果定义交叉验证及主机权威执行仍待完成。已添加测试但未执行。
