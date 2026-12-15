# Host integration requirements / 宿主集成要求

The pure core has no SMAPI dependency. IGeneticsLogger is an optional diagnostic sink with a no-op default; the host maps levels to IMonitor. SpeciesBindings maps adapter/object/role to registered species without creating game objects. TraitEffectHandlers plans typed action intents for host validation; it does not apply game effects. These registries are trusted-host APIs, not yet exposed to JSON or scoped extension registration.

纯核心不依赖 SMAPI。IGeneticsLogger 为可选诊断接口，默认空实现，宿主映射到 IMonitor。SpeciesBindings 将适配器、对象、角色映射到已注册物种，不创建游戏对象。TraitEffectHandlers 生成供宿主验证的效果执行意图，不直接应用游戏效果。当前为可信宿主接口，尚未开放给 JSON 或作用域拓展注册。

## Multiplayer release gate / 联机发布门槛

Host authority is mandatory for mutations, random reproduction, engineering, resource consumption and save commits. Clients submit authenticated requests; host validates actual inventory, save identity, revision and rule fingerprint. Require duplicate-request handling, conflict rejection, join/reconnect snapshots, ordered deltas, split-screen isolation and mismatched-content protection. No transport implementation yet. Multiplayer and split-screen integration tests are required before 1.0.

突变、随机生殖、工程、资源消耗和存档提交必须由主机权威执行。客户端提交经身份确认的请求；主机验证实际库存、存档身份、修订号及规则指纹。必须支持重复请求处理、冲突拒绝、加入及重连快照、有序增量、分屏隔离和内容不一致保护。当前尚未实现传输层。1.0 前必须完成联机及分屏集成测试。

Next: compile verification, content pack binding registration, actual SMAPI logging adapter, game effect execution and multiplayer protocol. Handler code is trusted, not sandboxed; host must validate intents and handle exceptions.

下一步：编译验证、内容包绑定注册、实际 SMAPI 日志适配、游戏效果执行及联机协议。处理器代码受信任而非沙箱执行；宿主必须验证意图并处理异常。

## Current authority guard / 当前权威保护

Destructive tool actions against bound field crops are rejected on non-authoritative peers or when the Host callback is unavailable. Unbound crops retain vanilla behavior. This is a temporary fail-closed guard, not multiplayer request transport. Multi-intent save-load rollback dispatch has passed Core Tests and Full Game Build at 969ee42fbad2256c1f911e6f6147d0244bb1d9bc; live acceptance remains pending.

非权威客户端或 Host 回调不可用时，已绑定田间植株的破坏性工具操作将被拒绝，未绑定作物保留原版行为。这是临时安全保护，不代表联机请求传输已实现。多事务读档回滚调度已在 969ee42fbad2256c1f911e6f6147d0244bb1d9bc 通过 Core Tests 和 Full Game Build，实机验收仍待完成。

## Natural pollination integration / 自然授粉接入

Core exposes recipient-scoped active pollen lookup without consuming pollen. Host has a read-only 3-by-3 mature field donor collector, including the recipient, with active material binding checks and duplicate identity rejection. Candidate weights are currently uniform; Core decides reproductive eligibility. This collector is not yet invoked by a production pollination transaction. Daily scheduling, bee effects, fertilization and seed delivery remain pending.

Core 提供按受体查询有效花粉的无消耗接口。Host 已实现包含受体自身的九格成熟田间植株只读采集，验证活跃材料绑定并拒绝重复身份。候选暂用等权重，生殖资格由 Core 判定。采集器尚未接入生产授粉事务；每日调度、蜂房效果、受精及种子交付仍待实现。
