# Legacy build audit / 旧实现构建审核

An opt-in build boundary is available:
`dotnet build StardewGenetics.Core/StardewGenetics.Core.csproj -c Release -p:IncludeLegacyReference=false`

Default builds retain all legacy sources and existing regression tests. The opt-in build excludes the copied engine, data model, legacy bindings and adapter while retaining shared compatibility policy, assembly metadata, localization and lineage operation identifiers. This is an audit configuration, not yet a verified release configuration. Any unresolved reference must be investigated and migrated rather than hidden or removed from tests. A full dependency scan was not completed in this change.

新增可选构建边界，使用上述命令排除复制的旧引擎、数据模型、旧绑定和适配器，保留共享兼容策略、程序集元数据、本地化及家系操作标识。默认构建仍保留全部旧源码及回归测试。该配置仅用于依赖审核，尚未验证为发布配置。若存在未解析引用，必须分析迁移，不得通过删除测试掩盖。本次未完成全量依赖扫描。
