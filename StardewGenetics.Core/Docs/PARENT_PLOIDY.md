# Parent-relative ploidy / 相对亲本倍性

Optional ParentPloidyPolicy on reproduction definitions sets independent lower/upper deviations and a reference strategy (first, second, minimum, maximum, mean, both, either). Missing policy preserves previous behavior. A configured policy defaults to both parents and ±1. The mean is not rounded. The policy is a birth viability constraint, not fusion rejection; a failed window is recorded as a persistent birth abnormality and causes nonviability in subsequent assessments. Fixed species limits still apply.

生殖定义可选 ParentPloidyPolicy，分别配置上下浮动及参考策略（第一亲本、第二亲本、最小、最大、平均、同时满足、任一满足）。未配置保持原行为；启用后默认同时满足双亲且上下浮动一级。平均值不取整。该策略属于出生存活限制而非融合拒绝；超出窗口记录持久出生异常，后续评估仍判定不可存活。物种固定范围仍生效。

Pollination records donor ploidy at transfer and uses recipient ploidy at fertilization. Clonal reproduction uses the same parent twice for reference. No persistent pollination storage or integration test execution yet.

授粉在传递时记录供体倍性，受精时读取受体倍性。克隆以同一亲本作为双参考。尚无授粉持久存储，未运行集成测试。
