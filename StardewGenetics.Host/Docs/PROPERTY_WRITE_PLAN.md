# Property write planning / 属性写入规划

PropertyWritePlanning combines absolute numeric and discrete targets with current observed properties. Every observed property must have a matching target, including unchanged properties. The plan snapshots values and checks subject, revision and complete before-values immediately before writes. Discrete values use set equality. This detects changes since observation, not all external mod interference: the host must supply reliable baselines, resolve actual targets, serialize writes and implement atomic application or recovery. No game writes are performed.

PropertyWritePlanning 将绝对数值及离散目标与当前观察属性组合。每个观察属性必须有对应目标，包括未变化属性。计划保存值快照，在写入前校验对象、版本及完整旧值。离散值按集合比较。这仅检测观察后的变化，并非解决所有其他模组干扰：宿主仍须提供可靠基准、解析实际目标、串行化写入并实现原子应用或恢复。本工具不执行游戏写入。
