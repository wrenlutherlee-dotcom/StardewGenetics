# Development roadmap

## A — Independent core (implemented, final verification pending)

Genetic contracts and definitions; segregation, reproduction, development, mutation and phenotype; engineering and resource plans; lineage and batch history; persistence, journals, fulfillment, transactions and recovery contracts; multiplayer protocol and synchronization; content registration and scoped API. Production build excludes legacy engine. Core Tests #598 passed with 110 of 121 top-level suites included; Full Game Build #142 is pending for the latest Host/Core head. Three legacy-adapter suites now have standalone equivalents in Production/ (new CI pending); eight legacy-only suites remain reference-only. New production-local tests are discovered automatically.

## B — SMAPI host (partial implementation; game acceptance pending)

Development host previously built successfully (Full Game Build #87 at c9ca8ef8). Content startup, save checkpoints, read-only bindings and limited growth/flower hooks exist; authoritative physical inventory writes and planting/harvest transactions remain pending. A read-only player-inventory discovery pass now identifies mapped unbound candidates after validating existing bindings; it does not initialize or bind them. Core now exposes an idempotent tracked-founder registration primitive for isolated candidate save states, verified by Core Tests #598; Host item discovery and physical binding are still pending.

Implement startup registration/content discovery, save lifecycle, stable item/individual binding, host-only random secret and checkpoints, actual inventory validation and durable recovery, authenticated multiplayer transport and scoped API delivery. Verify unload/reconnect/split-screen behavior. No release until real game integration is tested.

## C — Base migration

Migrate existing crop, flower and fungi content and gameplay through the public contracts. Implement genetic color expression, asexual fungi rules, workstations, germplasm bank, research, difficulty, lineage UI and cultivar registration. Reuse vanilla/Content Patcher assets where appropriate; keep gameplay outside Core.

## D — Alpha integration and release gate

Run real game and multiplayer tests, fault recovery, performance and content pack examples; review public API and documentation; user approves final integration and merge. Preview saves need not be compatible with the new Alpha. Future stable version requires explicit compatibility policy. Experimental features beyond Base scope remain separate.

# 开发计划

## A — 独立核心（已有实现，待最终验证）

遗传契约与定义、分离、生殖、发育、突变与性状、工程及资源计划、家系及批次历史、持久化、日志、兑现、事务及恢复契约、联机协议与同步、内容注册及受限 API。生产构建默认排除旧引擎。Core Tests #598 已通过，纳入 121 个顶层测试文件中的 110 个；最新 Host/Core HEAD 的 Full Game Build #142 待完成。另三个旧适配器测试已在 Production/ 建立新版等价测试（新 CI 待确认），八个纯旧版测试保留参考。新增生产目录测试自动发现。

## B — SMAPI 宿主（部分实现，待实机验收）

开发宿主此前构建通过（c9ca8ef8 的 Full Game Build #87）。已有内容启动、存档检查点、只读绑定和有限生长/花色 Hook；权威库存写入与种植收获事务仍待接入。玩家库存现可在验证既有绑定后只读发现已映射的未绑定候选，但不会初始化或绑定材料。

实现启动注册与内容发现、存档生命周期、稳定物品/个体绑定、主机随机密钥与检查点、真实库存验证与持久恢复、联机身份认证和传输、受限 API 发放。验证卸载、重连及分屏。实际游戏集成测试前不发布。

## C — Base 迁移

通过公共契约迁移现有作物、花卉、菌类及玩法。实现遗传花色、菌类无性繁殖规则、工作台、种质库、科研、难度、家系界面及品系登记。适当复用原版和 Content Patcher 资产，玩法不进入 Core。

## D — Alpha 集成及发布门槛

实际游戏与联机测试、故障恢复、性能及内容包示例，审核公共 API 和文档，由用户最终确认集成及合并。新 Alpha 不要求兼容预览存档；未来稳定版须明确兼容策略。超出 Base 范围的实验功能独立维护。

## Current Host transaction gate / 当前 Host 事务门禁

Save-bound sessions reject new joint transactions during checkpoint staging and after uncertain transaction or staging failure. This is a defensive implementation, not completion of the transaction loop. Journal confirmation, cross-session recovery, durable inventory/checkpoint reconciliation, automated Host tests and gameplay caller integration remain pending. Latest edits require CI verification and in-game save-failure acceptance.

存档会话在检查点暂存期间及事务不确定或暂存失败后拒绝新联合事务。这属于防御性实现，不是事务闭环完成。日志确认、跨会话恢复、库存与检查点持久化协调、Host 自动化测试、玩法调用接入均尚未完成。最新修改仍需 CI 验证及游戏内保存失败验收。
