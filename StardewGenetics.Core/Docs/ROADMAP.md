# Development roadmap

## A — Independent core (implemented, final verification pending)

Genetic contracts and definitions; segregation, reproduction, development, mutation and phenotype; engineering and resource plans; lineage and batch history; persistence, journals, fulfillment, transactions and recovery contracts; multiplayer protocol and synchronization; content registration and scoped API. Production build excludes legacy engine. Core Tests #634 passed on latest HEAD `90a027e`; Core compiled without the legacy implementation and all 176 production tests passed. Full Game Build #178 passed on the same HEAD, including the independent Host build. Three legacy-adapter suites have standalone equivalents in Production/; eight legacy-only suites remain reference-only. New production-local tests are discovered automatically.

## B — SMAPI host (partial implementation; game acceptance pending)

Development host previously built successfully (Full Game Build #87 at c9ca8ef8). Content startup, save checkpoints, read-only bindings and limited growth/flower hooks exist; authoritative physical inventory writes and planting/harvest transactions remain pending. Founder bootstrap now has a Core inventory plan and a Host prototype that registers weighted initial founders and binds existing mapped items in place through the joint transaction path. Automatic gameplay invocation remains gated on durable cross-session recovery and Host transaction/SMAPI-save fault-injection coverage. Recovery-journal file write, replacement and deletion failures now have injectable tests. A read-only player-inventory discovery pass now identifies mapped unbound candidates after validating existing bindings, rejecting unknown species, missing fingerprints, invalid quantities and duplicate addresses. It does not initialize or bind them. Core exposes idempotent tracked-founder registration in isolated candidate save states (Core Tests #598 passed). Core now creates a validated founder-registration inventory plan, and Host has an explicit transactional bootstrap prototype. It derives stable identities and request-scoped randomness, registers founders in isolated Core candidates, and binds the identity to the existing Item in place. The service is deliberately not called automatically: durable cross-session checkpoint confirmation and Host transaction/SMAPI-save fault-injection tests are still missing. Journal filesystem failures now have focused Host-level fault-injection coverage.

Implement startup registration/content discovery, save lifecycle, stable item/individual binding, host-only random secret and checkpoints, actual inventory validation and durable recovery, authenticated multiplayer transport and scoped API delivery. Verify unload/reconnect/split-screen behavior. No release until real game integration is tested.

## C — Base migration

Migrate existing crop, flower and fungi content and gameplay through the public contracts. Implement genetic color expression, asexual fungi rules, workstations, germplasm bank, research, difficulty, lineage UI and cultivar registration. Reuse vanilla/Content Patcher assets where appropriate; keep gameplay outside Core.

## D — Alpha integration and release gate

Run real game and multiplayer tests, fault recovery, performance and content pack examples; review public API and documentation; user approves final integration and merge. Preview saves need not be compatible with the new Alpha. Future stable version requires explicit compatibility policy. Experimental features beyond Base scope remain separate.

# 开发计划

## A — 独立核心（已有实现，待最终验证）

遗传契约与定义、分离、生殖、发育、突变与性状、工程及资源计划、家系及批次历史、持久化、日志、兑现、事务及恢复契约、联机协议与同步、内容注册及受限 API。生产构建默认排除旧引擎。Core Tests #634 已在最新 HEAD `90a027e` 通过；Core 在不引用旧版实现的情况下完成编译，176 项生产测试全部通过。同一 HEAD 的 Full Game Build #178 也已通过，包含独立 Host 构建。三个旧适配器测试已在 Production/ 建立新版等价测试；八个纯旧版测试仍保留参考。新增生产目录测试自动发现。

## B — SMAPI 宿主（部分实现，待实机验收）

开发宿主此前构建通过（c9ca8ef8 的 Full Game Build #87）。已有内容启动、存档检查点、只读绑定和有限生长/花色 Hook；权威库存写入与种植收获事务仍待接入。始祖登记现已有 Core 库存计划和 Host 原型，可按初始群体权重登记始祖，并通过联合事务原位绑定已有映射物品。自动玩法调用仍受跨会话持久恢复及 Host 事务/SMAPI 保存故障注入测试门禁限制。恢复日志文件写入、替换和删除失败现已具备注入测试。玩家库存现可在验证既有绑定后只读发现已映射的未绑定候选，并拒绝未知物种、缺少实体指纹、无效数量及重复槽位；不会初始化或绑定材料。Core 已提供候选存档状态中的幂等始祖登记（Core Tests #598 已通过）。Core 现可生成经过验证的始祖登记库存计划；Host 已有显式联合事务接入原型。它派生稳定身份与请求级随机源，在隔离 Core 候选状态中登记始祖，并原位绑定原始 Item。该服务暂不自动调用：跨会话持久检查点确认及 Host 事务/SMAPI 保存故障注入测试仍未完成。恢复日志文件系统故障现已具备专门的 Host 注入测试。

实现启动注册与内容发现、存档生命周期、稳定物品/个体绑定、主机随机密钥与检查点、真实库存验证与持久恢复、联机身份认证和传输、受限 API 发放。验证卸载、重连及分屏。实际游戏集成测试前不发布。

## C — Base 迁移

通过公共契约迁移现有作物、花卉、菌类及玩法。实现遗传花色、菌类无性繁殖规则、工作台、种质库、科研、难度、家系界面及品系登记。适当复用原版和 Content Patcher 资产，玩法不进入 Core。

## D — Alpha 集成及发布门槛

实际游戏与联机测试、故障恢复、性能及内容包示例，审核公共 API 和文档，由用户最终确认集成及合并。新 Alpha 不要求兼容预览存档；未来稳定版须明确兼容策略。超出 Base 范围的实验功能独立维护。

## Current Host transaction gate / 当前 Host 事务门禁

Save-bound sessions reject new joint transactions during checkpoint staging and after uncertain transaction or staging failure. This is a defensive implementation, not completion of the transaction loop. Journal confirmation, cross-session recovery, durable inventory/checkpoint reconciliation, Host transaction/SMAPI-save fault injection and gameplay caller integration remain pending. The journal file-system boundary now has injected write/replace/delete failure tests and a physical reopen test. Latest edits require CI verification and in-game save-failure acceptance.

存档会话在检查点暂存期间及事务不确定或暂存失败后拒绝新联合事务。这属于防御性实现，不是事务闭环完成。日志确认、跨会话恢复、库存与检查点持久化协调、Host 事务/SMAPI 保存故障注入及玩法调用接入均尚未完成。恢复日志文件系统边界现已具备写入/替换/删除故障注入测试和真实文件重新打开测试。最新修改仍需 CI 验证及游戏内保存失败验收。
