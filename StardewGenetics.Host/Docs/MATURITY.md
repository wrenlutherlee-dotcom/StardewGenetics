# Maturity mutation / 成熟突变

## Core contract

MaturityPreparation uses a stable material ID and host-assigned maturity cycle as transaction identity. It derives deterministic random draws from the host secret, save and request fingerprint, applies registered mutation rules, records genetic changes and commits a receipt even for no mutation. The host must authenticate actual plant identity, maturity transition, cycle and environment, and persist the cycle across reloads. This helper prepares only; no crop hook or visual phenotype update is enabled. Repeated regrowth can use distinct cycles only if the content policy permits.

## Host integration

The development Host now observes the postfix of vanilla HoeDirt.dayUpdate(). It compares the exact Crop reference and harvestable-phase predicate before and after the original update; only a false-to-true transition is treated as a maturity event. The predicate mirrors vanilla harvestability: a live crop, a valid phase list, the final phase, and either fullyGrown is false or dayOfCurrentPhase <= 0. This distinction matters because non-regrowing crops remain harvestable while dayOfCurrentPhase increases, whereas regrowing crops become harvestable again when their regrowth countdown reaches zero. A crop that was already mature before the update is not replayed as a new event.

For a bound crop, Host resolves the authoritative active individual, verifies its species mapping, and reads a versioned maturity-cycle marker from Crop.modData. The first observed maturity uses cycle 0; each later transition on the same regrowing Crop increments the cycle. MaturityPreparation receives the frozen effective rule fingerprint, trigger stardew.maturity, the save-bound GeneticTime and environment factor 1.0. A deterministic CalculationRandom is derived from the installation secret. The prepared Core transaction is committed to the save session, then the exact cycle marker is written and read back from the Crop. A matching existing receipt is treated as an idempotent retry and repairs a missing marker.

After a successful maturity commit, the Host refreshes the crop's genetic flower color so a maturity mutation is reflected visually. Any managed maturity event that cannot be resolved, committed or marked verified freezes further Host transactions for the session. The cycle marker and Core receipt are serialized through the existing crop modData and save checkpoint paths.

The current maturity integration does not yet handle custom environmental factors, non-field crop containers, crop transformations such as giant-crop conversion, or arbitrary external mods that bypass HoeDirt.dayUpdate. Normal harvest remains blocked for bound crops until the harvest transaction is implemented. Regrowth cycle advancement is inferred from a later transition back into the harvestable phase; harvest integration must preserve the cycle marker and will become the authoritative transition boundary.

## 成熟突变（中文）

### Core 契约

MaturityPreparation 使用稳定材料 ID 和宿主分配的成熟周期作为事务身份。它通过宿主秘密、存档及请求指纹派生确定性随机源，执行已注册的突变规则、记录遗传变化，并且即使没有发生突变也提交凭证。宿主必须验证真实植株身份、成熟转换、周期及环境，并跨存档重载保存周期。该工具只负责准备事务；本身不启用作物钩子或可视性状更新。再生作物只有在内容策略允许时才能使用不同周期。

### Host 接入

开发 Host 现在观察原版 HoeDirt.dayUpdate() 的后置阶段。它比较原版更新前后的精确 Crop 引用和可收获阶段条件；只有从未成熟变为成熟的转换才会被视为成熟事件。判定与原版可收获条件一致：作物存活、阶段列表有效、当前阶段为最后阶段，并且 fullyGrown 为 false 或 dayOfCurrentPhase <= 0。这个区别很重要：非再生作物即使 dayOfCurrentPhase 继续增加仍保持可收获；再生作物则要等再生倒计时归零后才重新可收获。更新前已经成熟的作物不会被重复登记为新事件。

对于已绑定作物，Host 会解析权威活跃个体、验证物种映射，并从 Crop.modData 读取带版本的成熟周期标记。同一植株首次观察到成熟时使用周期 0；此后同一再生 Crop 每次再次进入成熟状态都会递增周期。MaturityPreparation 使用冻结的有效规则指纹、stardew.maturity 触发器、存档范围 GeneticTime，以及当前环境系数 1.0。确定性 CalculationRandom 由安装级秘密派生。准备好的 Core 事务提交到存档会话，然后将精确周期标记写入 Crop 并回读验证。若发现匹配的既有凭证，则将其视为幂等重试并修复缺失的周期标记。

成熟事务成功后，Host 会刷新作物的遗传花色，使成熟突变能够反映到外观上。任何已绑定成熟事件若无法解析、提交或验证周期标记，都会冻结本次会话后续 Host 事务。周期标记和 Core 凭证通过现有 Crop modData 与存档检查点路径序列化。

当前成熟接入尚未处理自定义环境系数、非田间作物容器、巨型作物转换等作物变形，以及绕过 HoeDirt.dayUpdate 的其他模组操作。已绑定作物的普通收获仍会被阻止，直到收获事务完成。再生周期递增目前通过植株再次进入可收获阶段的转换推断；收获接入必须保留周期标记，并将成为更权威的周期转换边界。
