# Integration review checkpoint / 集成审查检查点

The direct reproduction pipeline now has an optional journal adapter using canonical input snapshots, parent identities, transfer confirmation and resolver revision. It caches both formed and rejected outcomes. Pollination transfer/fertilization is not journaled yet; its state transition needs a separate atomic persistence design.

直接生殖流程新增可选日志适配器，使用规范输入快照、亲本身份、传递确认及解析器修订号。缓存形成及拒绝结果。授粉传递与受精尚未接入日志，其状态转换需要独立的原子持久化设计。

Before adding further features, verify the standalone project and tests with .NET 6 SDK:
```sh
dotnet build StardewGenetics.Core/StardewGenetics.Core.csproj
dotnet test StardewGenetics.Core/Tests/StardewGenetics.Core.Tests.csproj
```

新增功能前，先使用 .NET 6 SDK 执行上述独立核心编译及测试。

Review priorities / 审查优先级:

- P0: compile errors, copied legacy dependencies and tests, project inclusion boundaries. / 编译错误、复制的旧依赖与测试、项目包含边界。
- P0: sparse copy positions across all consumers; prevent silent phase loss. / 所有稀疏副本消费者，防止静默相位丢失。
- P0: journal restore payload validation and resource transaction boundaries. / 日志恢复载荷校验与资源事务边界。
- P1: unify legacy kernel and new contracts; avoid competing rule authorities. / 统一旧内核与新契约，避免双重规则来源。
- P1: lineage, mutation events, persistence and registry lifecycle. / 家系、突变事件、持久化与注册表生命周期。
- P2: public API, JSON packs and SMAPI adapter after core integration. / 核心整合后再处理公开 API、JSON 内容包和 SMAPI 适配。

No build/test result is available in the current environment. This checkpoint is not a release or a completed audit. / 当前环境无编译测试结果。本检查点不是发布版本，也不代表已完成审查。
