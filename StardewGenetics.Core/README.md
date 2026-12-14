# Stardew Genetics Core

An independent, configurable .NET 6 genetics engine for Stardew Genetics. Alpha development library, not an installable SMAPI mod.

The production assembly excludes the legacy reference engine by default. Core owns genetic facts and calculations; the future SMAPI host owns game integration and authoritative inventory; Base owns gameplay, balancing and presentation. No Base crop definitions are required by Core.

## Build and verify

```sh
dotnet build StardewGenetics.Core.csproj -c Release
dotnet test Tests/Production/StardewGenetics.Production.Tests.csproj -c Release -p:IncludeLegacyReference=false
dotnet test Tests/StardewGenetics.Core.Tests.csproj -c Release -p:IncludeLegacyReference=true
```

Run configurations sequentially or in separate workspaces. The existing preview mod is unchanged. The Alpha API and save format are not compatibility promises.

## Documentation

- [Architecture](Docs/ARCHITECTURE.md)
- [Genetic rules](Docs/GENETICS.md)
- [Extension API](Docs/API.md)
- [Roadmap](Docs/ROADMAP.md)

Specialized documents in Docs retain implementation details and historical decisions; these four documents are the consolidated entry points.

# Stardew Genetics 遗传核心

独立、高度可配置的 .NET 6 遗传引擎。当前为 Alpha 开发类库，不是可安装的 SMAPI 模组。

生产程序集默认排除旧参考引擎。核心负责遗传事实与运算；未来 SMAPI 宿主负责游戏接入及权威库存；Base 负责玩法、平衡和展示。核心不要求内置 Base 作物定义。

构建与测试命令见上方。两种构建配置应顺序执行或使用独立工作目录。原预览模组未修改，Alpha API 与存档格式尚不承诺兼容。

## 文档入口

- [核心架构](Docs/ARCHITECTURE.md)
- [遗传规则](Docs/GENETICS.md)
- [拓展接口](Docs/API.md)
- [开发计划](Docs/ROADMAP.md)

Docs 中的专项文档保留实现细节和历史决策，上述四份文档为统一入口。
