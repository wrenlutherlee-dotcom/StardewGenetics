# Core scope / 核心边界

Core owns genetic definitions, chromosome structure, segregation and recombination, gametes, sexual/asexual reproduction, pollination compatibility and fixed outcomes, viability, mutation, phenotype evaluation, engineering primitives, lineage/generation/parentage, validation and versioned persistence. Game integration and stable query/operation/registration/event contracts are planned. Base owns all gameplay in the existing roadmap through 1.0, including facilities, research, UI, germplasm bank, cultivar registration and quests. Experimental owns research beyond that roadmap.

Reuse SMAPI custom assets, vanilla data and Content Patcher where suitable; do not duplicate general content loading, machine timing or UI frameworks. Core must not depend on Base. Prefer declarative rules and bounded extension points; do not invent a scripting language. Preserve unknown data and old schema identities. No silent reset of genomes.

核心负责遗传定义、染色体、分离重组、配子、有性无性生殖、授粉兼容性及固定结果、存活判定、突变、性状表达、基因工程原子操作、家系世代亲本、验证及版本化持久化。游戏适配和稳定查询、操作、注册、事件契约待实现。Base 承担现有路线图至 1.0 的全部玩法；Experimental 负责路线图之外的探索。

优先复用 SMAPI 自定义资产、原版数据和 Content Patcher，不重复建设通用加载、机器计时、UI 框架。核心不得依赖 Base。声明式配置与有限扩展点优先，不设计通用脚本语言。保留未知数据与旧规则指纹，禁止静默重置基因组。

## Stages / 阶段

1. Extract existing pure engine and regression tests / 提取现有纯引擎与回归测试。
2. Separate hard-coded trait/species policies and lineage presentation; validate configurable rules / 分离硬编码性状、物种策略及家系表现，验证配置。
3. Define stable public contracts and asset schemas, then SMAPI integration / 定义稳定接口及资产规范，再接入 SMAPI。
4. Migrate Base only after author review and compatibility verification / 作者审核与兼容性验证后才迁移 Base。

No new genetic behavior is approved by this document. / 本文不授权改变既有遗传行为。
