# Effect action validation / 效果动作验证

EffectActionRegistry is a host-side frozen allowlist for action IDs, target roles, triggers and JSON payload validators. It validates the entire phenotype intent batch against a supplied current revision; any invalid action rejects the batch. Only trusted host-generated plans may enter this boundary. The host must resolve actual target identity and role, obtain the current revision under its write gate, and revalidate before application. ValidatedEffectBatch is not an authorization token or a durable receipt. No game writes, action conflict resolution or exactly-once execution are implemented here.

EffectActionRegistry 是宿主侧冻结的动作白名单，定义动作 ID、目标角色、触发器与 JSON 参数校验器。按提供的当前版本验证整个性状意图集合，任一动作非法则拒绝整个集合。仅允许可信宿主生成的计划进入此边界。宿主须解析实际目标身份及角色，在写入锁内获取当前版本并在应用前重新验证。ValidatedEffectBatch 不是授权令牌或持久凭证。本轮不实现游戏写入、动作冲突解决或恰好一次执行。
