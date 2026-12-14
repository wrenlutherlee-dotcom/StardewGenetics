# Development roadmap

## A — Independent core (implemented, final verification pending)

Genetic contracts and definitions; segregation, reproduction, development, mutation and phenotype; engineering and resource plans; lineage and batch history; persistence, journals, fulfillment, transactions and recovery contracts; multiplayer protocol and synchronization; content registration and scoped API. Production build excludes legacy engine. Recent authorization and snapshot tests require final CI confirmation.

## B — SMAPI host (started; local build pending)

Development host project and read-only lifecycle entry added.

Implement startup registration/content discovery, save lifecycle, stable item/individual binding, host-only random secret and checkpoints, actual inventory validation and durable recovery, authenticated multiplayer transport and scoped API delivery. Verify unload/reconnect/split-screen behavior. No release until real game integration is tested.

## C — Base migration

Migrate existing crop, flower and fungi content and gameplay through the public contracts. Implement genetic color expression, asexual fungi rules, workstations, germplasm bank, research, difficulty, lineage UI and cultivar registration. Reuse vanilla/Content Patcher assets where appropriate; keep gameplay outside Core.

## D — Alpha integration and release gate

Run real game and multiplayer tests, fault recovery, performance and content pack examples; review public API and documentation; user approves final integration and merge. Preview saves need not be compatible with the new Alpha. Future stable version requires explicit compatibility policy. Experimental features beyond Base scope remain separate.

# 开发计划

## A — 独立核心（已有实现，待最终验证）

遗传契约与定义、分离、生殖、发育、突变与性状、工程及资源计划、家系及批次历史、持久化、日志、兑现、事务及恢复契约、联机协议与同步、内容注册及受限 API。生产构建默认排除旧引擎。近期权限及快照测试待最终 CI 确认。

## B — SMAPI 宿主（已开始，待本地编译）

已新增开发宿主工程及只读生命周期入口。

实现启动注册与内容发现、存档生命周期、稳定物品/个体绑定、主机随机密钥与检查点、真实库存验证与持久恢复、联机身份认证和传输、受限 API 发放。验证卸载、重连及分屏。实际游戏集成测试前不发布。

## C — Base 迁移

通过公共契约迁移现有作物、花卉、菌类及玩法。实现遗传花色、菌类无性繁殖规则、工作台、种质库、科研、难度、家系界面及品系登记。适当复用原版和 Content Patcher 资产，玩法不进入 Core。

## D — Alpha 集成及发布门槛

实际游戏与联机测试、故障恢复、性能及内容包示例，审核公共 API 和文档，由用户最终确认集成及合并。新 Alpha 不要求兼容预览存档；未来稳定版须明确兼容策略。超出 Base 范围的实验功能独立维护。
