# Stardew Genetics Core — extraction prototype

Independent .NET 6 library, not an installable SMAPI mod. Baseline: 8cf5810a0f209eb4c5ceb2991107ec58deaa9a28.
Existing mod and tests remain unchanged. Copied algorithms and serialization retain legacy names and behavior. The copied Chinese resource is temporary compatibility support for lineage display; not a new UI framework. The test fixture is existing Base content, not built-in core definitions.

Build: `dotnet build StardewGenetics.Core.csproj`
Test: `dotnet test Tests/StardewGenetics.Core.Tests.csproj`

Status: initial extraction, not a stable API or release. Existing hard-coded trait identifiers, species restrictions, legacy lineage operation names and difficulty policy coupling require staged review. No new game behavior is enabled.

# 遗传核心 — 提取原型

独立 .NET 6 类库，不是可安装的 SMAPI 模组。保留原项目与测试，复用算法及存档格式。中文资源仅为旧家系显示兼容；测试配置仅为基础包样例，不是核心内置内容。当前尚未完成稳定 API、游戏适配与高度配置化，不能作为正式版本发布。
