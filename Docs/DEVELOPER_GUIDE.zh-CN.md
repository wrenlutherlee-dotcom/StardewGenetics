# Stardew Genetics — 开发者指南（框架开发者预览）

> **Alpha.2 更新（2026-12-20）**：以下 B6.5 示例为历史基线，新增与调整的公共契约以 [API.md](API.md) 为准。
>
> 单人运行是唯一支持目标；多人/分屏写入和同步暂停，`RealRemoteWritesEnabled=false` 继续保持。单人科研经验结算 `RealExperienceSettlementEnabled=true`、每日实践汇总 `DailyPracticeSummaryEnabled=true`，两者不是远端写入门禁。普通野外采集、四季野种（495–498）及混合种子（770）不自动纳入当前遗传材料生产；46 种常规作物为正式范围，既有野生遗传绑定保留兼容。
>
> 通用 `RegisterGameplayUnlock` 只接受 Nursery、ArtificialHybridization、BatchClaim、UprootPlant、ExperimentalPlanting；Extraction、GeneEditing 必须使用工程专用 `RegisterEngineeringUnlock`。育苗与人工杂交预览和提交使用同一策略上下文构造方式（操作、变体、数量、基础消耗/产出、输出物品 ID 等），不把预览许可当成提交授权；提交仍独立校验。
>
> Windows 双击 `package.bat` 自动解析安装路径（显式参数、有效环境变量、有效本地缓存、Steam 库/常见安装位置及选中游戏的 Mods 目录）；检测不明确或无有效路径时提示手动输入。游戏目录须存在游戏和 SMAPI 程序集，SpaceCore 目录须存在 SpaceCore.dll。交互运行将已验证路径记忆至 Git 忽略的 `.packaging.local.json`。仍支持 `./scripts/package-dev.ps1 -GamePath "<GamePath>" -SpaceCorePath "<SpaceCorePath>"`，直接调用默认不交互；`-Interactive` 启用交互及记忆，`-ValidatePathsOnly` 仅解析路径不构建。游戏与第三方 DLL、本地缓存不随包分发。

[English](DEVELOPER_GUIDE.md) | [简体中文](DEVELOPER_GUIDE.zh-CN.md)

> **对应源码基线（Git SHA）：** `f218a78004fbb090f4664fec8eac0384635acc47`（`feature/core-extraction-opencode`，B6.4 基线；本指南包含其上的 B6.5 变更）
> **当前发行版本：** `1.0.0-alpha.4`（公共 API 仍为 `0.3.0-alpha`）
> **公共 API 版本：** `0.3.0-alpha`（`GeneticsApiVersion.Current`、`IGeneticsHostApi.ApiVersion`、`HostApiStatus.ApiVersion`）
> **状态：** Framework Developer Preview（框架开发者预览）——API、DTO、内容格式及存档格式可能变化，不承诺长期源码/二进制兼容。
> **指南历史基线日期：** 2026-12-19

本指南面向第三方 SMAPI 模组与内容包开发者，说明如何接入 Stardew Genetics Core/Host 框架。英文文档为主要对外版本，中文文档为保持相同章节、示例与技术语义的并行翻译。如现有文档与生产源码不一致，以当前分支实际生产源码及最新公共 API 文档为准。不要依据旧文档或冻结的 0.8.x 旧源码树推断计划中或历史能力。

---

## 1. 介绍（Introduction）

Stardew Genetics 是一个基于 C# 与 SMAPI、面向《星露谷物语》的遗传与育种框架。它将与游戏无关的遗传领域引擎（**Core**）与 SMAPI 游戏适配及权威事务层（**Host**）分离。可选的官方玩法拓展包（**Base**）作为独立 SMAPI 模组分发，使用的正是第三方模组可用的同一套 Core/Host 公共契约。

### 1.1 定位与设计目标

- **与游戏无关的遗传领域：** Core 负责遗传身份、基因组结构、染色体/位点/等位基因、倍性、配子形成与融合、染色体分离/重组、发育、突变、基因互作、性状/剂量表达、表型聚合、家系、生命周期/材料批次、遗传承载物及工程规划。Core 不引用 Stardew Valley、SMAPI、Harmony、Host、Base 或第三方玩法框架。
- **明确的权威分层：** Core 计算并校验遗传状态、准备候选状态；Host 校验真实游戏实体、库存、金币、存档状态与权限，并通过带有恢复证据的联合库存/Core 事务提交变更。Host 拥有受保护材料、绑定、种质资源库、育种批次、工程执行、玩法策略执行、持久化与多人联机权威。
- **确定性与 fail-closed 安全：** 规则在启动阶段注册、校验并冻结为有效规则指纹。未知规则、缺失定义、无效绑定、过期修订、无法证明的恢复状态及客机/远端写入一律拒绝，而不是猜测或自动修复。
- **数据驱动扩展 + 有限代码钩子：** 大多数内容为声明式（`genetics.json` 或最终 SMAPI 内容资产）。代码扩展限于启动注册（`IGeneticsRegistry`）、物种遗传核，以及类型化的玩法费用/消耗/产出/解锁策略。命名空间、重复检查与启动冻结边界对所有这些扩展同样适用。
- **不强制依赖 Base：** 第三方模组可以不安装 Base 直接使用 Core/Host。安装 Base 也不会让 Base 成为面向第三方的通用插件、持久化、网络或事务框架。

### 1.2 适用场景

本框架面向：

- 添加自定义物种、结构规范、位点/等位基因、性状、剂量效应、突变、互作、繁殖/发育规则及物品/作物映射。
- 基于 Host 权威 API 与只读快照构建自定义育种、繁殖、基因工程、存储或遗传信息检查玩法。
- 提供声明式遗传内容包，或通过 Content Patcher 编辑最终遗传内容资产。
- 为 Host 玩法操作注册自定义费用、材料消耗、产出数量与工程解锁策略。
- 基于冻结目录/查询快照与已提交资源构建只读查看器、类图鉴 UI 或分析工具。

本框架**不**面向：

- 直接写入存档、检查点、恢复日志、Host `ModData` 绑定或 Core 内部状态。
- 以平行事务或存储系统替换 Host 权威库存/材料事务层。
- 绕过 Host 校验直接修改受保护游戏实体/遗传材料。
- 将 Core 当作完整农场、NPC、经济、任务、UI 或多人联机玩法层。

### 1.3 目标开发者

本指南面向熟悉 C#、.NET/SMAPI 模组加载、manifest 与游戏内容资产的 SMAPI 模组开发者，以及只需要声明式 JSON 结构与启动/冻结语义的内容包作者。玩家安装与玩法文档位于 [Docs/Other](../Docs/Other) 与 [Base README](../StardewGenetics.Base/README.md)；本指南面向开发者。

### 1.4 框架不等同于完整 Base 玩法

Core/Host 提供的是**通用遗传规则、权威宿主集成与公共契约**，不是一款成品游戏：

- **Base** 是官方基础拓展包（官方 46 种原版作物、官方默认性状/平衡/内容、图鉴、种质库 UI、育种工作台、基因工程工作台 UI、SpaceCore 技能/职业集成、Base 自有进度/收藏持久化）。它是可选 SMAPI 模组，不属于 Core/Host。
- **不安装 Base 时**，不会自动获得任何官方物种、作物、物品、性状、载体、育种配方、工程费用/解锁或技能。Core/Host 仍可运行，但你的模组（或内容包/最终资产）必须自行提供所需全部定义与游戏资产。
- Base 默认玩法策略（费用、解锁、职业效果、育种参数、数值平衡）属于 **Base 内容**，不是框架强制规则。第三方可以通过同一套公共拓展点定义自己的合法规则。
- 当前预览限制（远端多人写入关闭、实机集成未验证、功能缺口）见第 12 节。

---

## 2. 架构（Architecture）

### 2.1 Core、Host、Base 与第三方的职责

| 层级 | 交付物 | 职责 | 依赖与边界 |
|---|---|---|---|
| **Core** | `StardewGenetics.Core.dll`（net6.0 类库，随 Host 目录一并分发） | 领域契约/DTO、定义与校验、繁殖/分离/融合、表达/突变/表型、遗传承载物与工程规划/应用、生命周期/家系/历史、持久化快照/事务、Core 公共 API 契约 | 不依赖 Stardew Valley、SMAPI、Harmony、Host、Base 或第三方玩法框架；不是独立 SMAPI 模组。`GeneticsCore` 是供可信 Host 集成的内部组合根，不是稳定的第三方玩法入口。 |
| **Host** | `StardewGenetics.Host` SMAPI 模组（`UniqueID` = `StardewGenetics.Host`，版本 `0.3.0-alpha`，`MinimumApiVersion` `4.0.0`） | 加载内容包/最终资产；拥有 SMAPI 生命周期钩子与游戏实体/库存绑定；权威联合事务与恢复；保存门禁；种质资源库、育种、工程、玩法策略；通过 `GetApi()` 返回公共 API 对象 | 依赖 Core。不得依赖 Base、SpaceCore、StardewUI、GMCM 或 Content Patcher 程序集。Content Patcher 仅为可选最终资产扩展与就绪探测路径（通过最小 SMAPI API 契约）。不内置官方默认内容或平衡。 |
| **Base**（可选） | `StardewGenetics.Base` SMAPI 模组（`UniqueID` = `StardewGenetics.Base`，版本 `0.3.0-alpha`） | 官方默认内容与玩法（图鉴、种质库 UI、育种工作台、工程工作台、基于 SpaceCore 的技能、Base 自有玩法持久化） | 依赖 Host、StardewUI Continued（`focustense.StardewUI` >= `0.6.4-unofficial-mushymato.1`）与 SpaceCore（`spacechase0.SpaceCore` >= `1.28.4`）。使用 Core/Host 公共 API。不是 Core、Host 或第三方模组的必需依赖。 |
| **第三方模组 / 内容包** | 你的 SMAPI 模组和/或内容包 | 提供自有定义、内容、游戏物品、玩法循环/UI、策略与持久化；使用公共 Core/Host 契约 | 使用 Host 时在 manifest 中声明对 `StardewGenetics.Host` 的依赖。不要把 `StardewGenetics.Core` 声明为 SMAPI 模组依赖；不要将 Host/Core DLL 复制进你的模组；不得绕过 Host 权威修改受保护实体/材料。 |

依赖方向：

```text
Third-party SMAPI mod / content pack ──▶ Host (SMAPI mod) ──▶ Core (net6.0 library)
Base (optional official expansion)  ──▶ Host (SMAPI mod) ──▶ Core (net6.0 library)
Base may also use its own approved gameplay frameworks (StardewUI Continued, SpaceCore, Content Patcher) directly.
Core never depends on Host, Base, SMAPI, game assemblies or third-party frameworks.
Host never depends on Base or SpaceCore and does not recognize Base profession IDs.
```

### 2.2 公共契约与内部实现

**正式第三方入口（应使用这些）：**

- **通过 SMAPI `GetApi` 获取的 Host 公共 API**，模组 ID 为 `StardewGenetics.Host`：
  - `IGeneticsHostApi`（状态、启动注册、查询、资源、映射、事件、受限操作、授权视图）
  - `IGeneticsHostEntityInspection`（只读真实 Item/Crop 绑定检查）
  - `IGeneticsHostGeneBank`（权威种质库快照、受限操作、载体查询）
  - `IGeneticsHostBreeding`（权威育种快照与受限操作）
  - `IGeneticsHostGameplayPolicies`（读取策略、启动窗口注册策略、预览报价）
  - `IGeneticsHostEngineering`（权威工程预览/执行、背包已装载载体只读投影与预览表型预测投影）
  - `IGeneticsHostPolicyRegistry`（仅在 `RegisterGameplayPolicies` 回调中传入）
- **内容注册入口：**
  - `ContentPackFor.UniqueID = "StardewGenetics.Host"` 且根目录含 `genetics.json` 的 SMAPI 内容包；或
  - 最终 SMAPI 资产 `StardewGenetics.Host/GeneticsContent`（常量 `GeneticsContentAsset.Name`），类型为 `Dictionary<string, StardewGenetics.Core.Content.GeneticContentPack>`；Base 与 Content Patcher `EditData` 均使用该资产；或
  - `IGeneticsHostApi.RegisterStartup(ownerId, callback)` 启动回调，在规则冻结前获得所有者作用域的 `IGeneticsRegistry`。
- **Core 数据/查询契约：** `StardewGenetics.Core.*` 命名空间中的公开类型（如 `GeneticRecord`、`GeneticMaterial`、`GeneticsCatalog`、`GeneticEvent`、DTO、枚举），通过 Host 暴露的查询/资源/事件/注册 API 引用。

**内部或仅宿主使用的实现（不要调用、反射依赖或作为公共契约）：**

- Host 内部执行器/服务/规划器/协议：`HostJointTransactionExecutor`、`HostJointRecoveryJournal`、`HostGeneBankService`、`HostBreedingService`、`HostEngineeringService`、`HostNetworkSession`、`HostRemoteTransactionCoordinator`、`SmapiNetworkAdapter`、`StartupApi` 的构造函数/内部成员等。
- Host 管理的 `ModData` 键（`StardewGenetics.Host/material`、`StardewGenetics.Host/inheritanceCarrier`）及内部绑定 JSON 格式。它们属于物理绑定实现，不是扩展契约。
- 存档/检查点数据（`StardewGenetics.Host/CheckpointV1`、`StardewGenetics.Host/SaveConfirmationV1`、`StardewGenetics.Host/GroundSaveOmissionsV1`、`genetics-checkpoint`）、存档目录旁 `StardewGenetics.Recovery/` 下的恢复日志文件（旧 `joint-recovery/` 文件在加载时复制迁移）、`host-secret.bin` 以及内部 `ExtensionDataStore` 键（`gene-bank-v1`、`breeding-v1`、`gameplay-policy-remainders-v1`）。不要自行读取、编辑或清理它们。
- 直接构造/修改 `GeneticsCore`，构造 `GeneticsApiSession`/`OperationSession`/`ResourceSession`/`EventSession`/`RegistrationSession`，或直接修改 `LifecycleService`/`LineageService`/`InitialMaterialFactory` 等可信宿主装配辅助类型。它们是供可信 Host 集成的公开类型，不是第三方 SMAPI 玩法入口。
- 旧 `StardewGenetics/` 工程（`UniqueID` 为 `StardewGenetics.Core`，版本 `0.8.2`）是已冻结的 0.8.x 参考，生产解决方案已排除。不要安装它。Host 检测到已加载 `StardewGenetics.Core` 模组时会禁用自身（`Legacy preview detected. Development host disabled.`）。

### 2.3 启动与初始化生命周期

1. SMAPI 调用 Host `Entry`：Host 创建唯一的公共 API 对象（`StartupApi`），并通过 `GetApi()` 返回。
2. 在早期更新帧中，若安装了 Content Patcher，Host 通过最小 SMAPI API 契约（`GetApi`，不引用 Content Patcher 程序集）读取其公开的 `IsConditionsApiReady` 属性；最多等待 300 个更新帧，超时 fail-closed；未安装 Content Patcher 时立即继续。
3. Host 读取自有 SMAPI 内容包（`genetics.json`）与最终资产 `StardewGenetics.Host/GeneticsContent`，经 `ContentPackLoader` 解析、校验并注册全部声明式内容。任何内容错误都会导致候选运行时不被发布。
4. Host 注册两个内置游戏效果契约（`StardewGenetics.Host.effect.growth_speed`、`StardewGenetics.Host.effect.flower_color`），然后按所有者 ID 确定性顺序执行 `RegisterStartup` 回调。
5. 在该窗口内，模组可调用 `IGeneticsHostGameplayPolicies.RegisterGameplayPolicies` 注册策略；Host 随后冻结策略注册。
6. Host 调用 `GeneticsCore.FreezeRules()`：所有注册器冻结、校验交叉引用并计算有效规则指纹。回调抛出的异常或冻结失败会中止 Host 启动。
7. Host 完成运行时初始化（运行时修订指纹、Harmony 补丁安装）。只有全部成功后，Host 才发布 `GetQuery()` 并触发一次 `RegistrationCompleted`，`GetStatus().IsInitialized` 变为 `true`。
8. 存档加载时，主玩家/Host 打开存档会话、检查点、恢复日志与事件/资源会话；`SaveSessionChanged` 报告 `Available` / `Saving` / `Saved` / `Frozen` / `Unavailable`。客机仅初始化只读运行时，不打开主机存档会话或事件会话。

第三方模组的实际时序建议：在 `GameLaunched` 获取 API 并按需调用 `RegisterStartup`；在启动回调内注册玩法策略；在请求注册前先订阅 `RegistrationCompleted`；仅在 `GetStatus().IsInitialized` 为真或 `RegistrationCompleted` 后使用 `GetQuery()`；仅在存档会话可用时访问存档级资源/事件/操作。

---

## 3. 安装（Installation）

### 3.1 游戏、SMAPI 与运行时要求（玩家）

- **本地已验证基线：** *Stardew Valley* `1.6.15`（`1.6.15.24356`）、SMAPI `4.5.2`、Windows。其他游戏/SMAPI 版本组合尚未验证。
- **声明的最低版本：** Host `manifest.json` 声明 `MinimumApiVersion` `4.0.0`，未声明 `MinimumGameVersion` 或模组依赖。Base 声明 `MinimumApiVersion` `4.0.0` 及下列三项必需依赖。由于 Host 使用 1.6 时代游戏 API，工程围绕 1.6.15 构建/测试，请将 1.6.15 + SMAPI 4.5.2 视为已验证基线，而不是对旧版本的保证。
- **Host 运行依赖：** 仅 SMAPI 与 Host 分发文件。Host **不**要求 Base、StardewUI Continued、SpaceCore、GMCM 或 Content Patcher。Content Patcher 为可选：安装时 Host 仅用于最终资产编辑兼容与就绪等待。
- **Host 分发目录（`StardewGenetics.Host/`）：** `manifest.json`、`StardewGenetics.Host.dll`、`StardewGenetics.Core.dll`、`StardewGenetics.Host.deps.json`。Core 作为类库随该目录分发，不是独立 SMAPI 模组，不要单独安装。
- **不要安装旧 0.8.x 模组：** `UniqueID` 为 `StardewGenetics.Core` 的旧模组（旧 `StardewGenetics/manifest.json` 工程）会导致 Host 在启动时禁用自身。
- **Base 运行要求（仅在使用 Base 时）：** 安装独立的 `StardewGenetics.Base/` 目录及其必需依赖：
  - `StardewGenetics.Host`（必需）
  - `focustense.StardewUI` — StardewUI Continued，最低版本 `0.6.4-unofficial-mushymato.1`（Nexus Mods 43861）
  - `spacechase0.SpaceCore` — 最低版本 `1.28.4`
  Base 不分发 Host、Core、StardewUI 或 SpaceCore 程序集。
- **统一开发安装包（维护者/测试者）：** `scripts/package-dev.ps1` 以 Release 重建解决方案并组装 `out/StardewGenetics.Dev/StardewGenetics.Host/` 与 `out/StardewGenetics.Dev/StardewGenetics.Base/` 及 zip 包。它不会自动部署到游戏目录，也不包含第三方 DLL。

### 3.2 开发环境与程序集引用

- **目标框架：** Core、Host 与 Base 均面向 `net6.0`。
- **本地已验证 SDK：** Core 与 Host 已在 Windows 上使用 **.NET SDK 8.0.428** 成功构建。仓库未提交 `global.json`，也未声明正式 SDK 支持矩阵；其他 SDK 版本的兼容性未经验证或承诺。请使用能够构建 `net6.0` 工程的 SDK（较新 SDK 可能对 `net6.0` 发出 `NETSDK1138` 生命周期结束警告，这不属于构建失败）。
- **构建用游戏/SMAPI 引用：** 工程使用 `Pathoschild.Stardew.ModBuildConfig` `4.4.0`，可自动发现游戏安装目录，或通过 `-p:GamePath="<Stardew Valley 路径>"` 指定。
- **引用已构建的 Host/Core 程序集时使用 `Private=false`：** 你的模组必须针对 Host 分发（或本地构建输出）中的 `StardewGenetics.Host.dll` 与 `StardewGenetics.Core.dll` 编译，但**不得**将它们复制进你的模组目录。运行期由 SMAPI 与 Host 一起加载这些程序集。
- **仓库使用的构建命令（参考）：**

```powershell
dotnet build StardewGenetics.Core/StardewGenetics.Core.csproj -c Release -p:IncludeLegacyReference=false
dotnet build StardewGenetics.Host/StardewGenetics.Host.csproj -c Release -t:Rebuild -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false
```

构建 Base 时还需本地存在 SpaceCore（`SpaceCorePath`，默认 `$(GamePath)\Mods\SpaceCore`）。

**第三方模组工程文件示例**（`Example.GeneticsAddon.csproj`）：

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net6.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <AssemblyName>Example.GeneticsAddon</AssemblyName>
    <RootNamespace>Example.GeneticsAddon</RootNamespace>
    <!-- Point this at the folder containing the built/installed Host and Core DLLs. -->
    <StardewGeneticsHostDir Condition="'$(StardewGeneticsHostDir)' == ''">..\StardewGenetics.Host</StardewGeneticsHostDir>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Pathoschild.Stardew.ModBuildConfig" Version="4.4.0" />
    <Reference Include="StardewGenetics.Host">
      <HintPath>$(StardewGeneticsHostDir)\StardewGenetics.Host.dll</HintPath>
      <Private>false</Private>
    </Reference>
    <Reference Include="StardewGenetics.Core">
      <HintPath>$(StardewGeneticsHostDir)\StardewGenetics.Core.dll</HintPath>
      <Private>false</Private>
    </Reference>
  </ItemGroup>
</Project>
```

### 3.3 manifest.json 依赖声明

**使用 Host API 的代码模组（`manifest.json`）：**

```json
{
  "Name": "Example Genetics Addon",
  "Author": "Example Author",
  "Version": "1.0.0",
  "Description": "Minimal third-party Stardew Genetics addon example.",
  "UniqueID": "Example.GeneticsAddon",
  "EntryDll": "Example.GeneticsAddon.dll",
  "MinimumApiVersion": "4.0.0",
  "Dependencies": [
    { "UniqueID": "StardewGenetics.Host", "IsRequired": true }
  ]
}
```

- `UniqueID` 是你的已安装所有者 ID。在 Host API 调用中作为 `ownerId`，以及所有注册定义的命名空间前缀（`<OwnerId>.<资源>`）必须一致使用。
- 不要把 `StardewGenetics.Core` 声明为 SMAPI 依赖（它是类库而非模组；使用该 ID 的旧模组会与 Host 冲突）。
- 除非你的模组实际使用，否则不要声明 Base、StardewUI Continued、SpaceCore 或 Content Patcher 依赖。本指南示例仅依赖 Host。

**内容包（包根目录放置 `manifest.json` + `genetics.json`）：**

```json
{
  "Name": "Example Genetics Content",
  "Author": "Example Author",
  "Version": "1.0.0",
  "Description": "Minimal Stardew Genetics content pack example.",
  "UniqueID": "Example.GeneticsContent",
  "ContentPackFor": {
    "UniqueID": "StardewGenetics.Host"
  }
}
```

- 内容包 `UniqueID` 必须等于 `genetics.json` 中的 `OwnerId`。
- Content Patcher 内容包属于独立包（`ContentPackFor.UniqueID = "Pathoschild.ContentPatcher"`），可用 `EditData` 编辑最终资产 `StardewGenetics.Host/GeneticsContent`。Host 不引用 Content Patcher 程序集、不解析其补丁，只消费最终 SMAPI 资产。

### 3.4 Core 与 Host 的安装关系

- **Core** 从不作为独立 SMAPI 模组安装，随 Host 分发。
- **Host** 是框架运行时模组。只要你的模组使用任何遗传 API 或希望使用 Host 管理的生命周期/内容，就应安装 Host。
- **Base** 是可选独立模组，依赖 Host 以及 StardewUI Continued 和 SpaceCore。第三方模组除非有意使用 Base 官方内容/玩法，否则不应要求 Base。仅安装 Host + 第三方模组属于受支持架构；不安装 Base 仅仅意味着不存在官方默认内容或 Base 玩法策略。
- **玩家运行时与开发 SDK 的区别：** 玩家需要 SMAPI、构建好的模组文件以及（可选的）Base 及其依赖；不需要 .NET SDK、源码树、ModBuildConfig、Content Patcher（除非其他模组需要）或 SpaceCore/StardewUI（除非安装 Base）。

---

## 4. 快速入门（Quick Start）

以下最小第三方模组仅依赖 Host，不请求任何 Base 内容，并安全处理 Host API 不可用、版本不匹配、能力缺失及启动注册失败。

### 4.1 `manifest.json`

```json
{
  "Name": "Example Genetics Addon",
  "Author": "Example Author",
  "Version": "1.0.0",
  "Description": "Minimal third-party Stardew Genetics addon example.",
  "UniqueID": "Example.GeneticsAddon",
  "EntryDll": "Example.GeneticsAddon.dll",
  "MinimumApiVersion": "4.0.0",
  "Dependencies": [
    { "UniqueID": "StardewGenetics.Host", "IsRequired": true }
  ]
}
```

### 4.2 `ModEntry.cs`

```csharp
using System;
using StardewGenetics.Core.Api;
using StardewGenetics.Host;
using StardewModdingAPI;
using StardewModdingAPI.Events;

namespace Example.GeneticsAddon;

public sealed class ModEntry : Mod
{
    private const string HostModId = "StardewGenetics.Host";
    private IGeneticsHostApi? _host;
    private IGeneticsQuery? _query;

    public override void Entry(IModHelper helper)
    {
        helper.Events.GameLoop.GameLaunched += OnGameLaunched;
    }

    private void OnGameLaunched(object? sender, GameLaunchedEventArgs e)
    {
        try
        {
            _host = Helper.ModRegistry.GetApi<IGeneticsHostApi>(HostModId);
            if (_host == null)
            {
                Monitor.Log("Stardew Genetics Host API is unavailable; addon disabled.", LogLevel.Warn);
                return;
            }
            HostApiStatus status = _host.GetStatus();
            if (!string.Equals(_host.ApiVersion, GeneticsApiVersion.Current, StringComparison.Ordinal) ||
                !string.Equals(status.ApiVersion, GeneticsApiVersion.Current, StringComparison.Ordinal))
            {
                Monitor.Log(
                    $"Incompatible Host API version: api='{_host.ApiVersion}', status='{status.ApiVersion}', expected='{GeneticsApiVersion.Current}'; addon disabled.",
                    LogLevel.Error);
                return;
            }
            const HostApiCapabilities required = HostApiCapabilities.Query |
                HostApiCapabilities.Definitions | HostApiCapabilities.StartupRegistration |
                HostApiCapabilities.Resources | HostApiCapabilities.EventSubscription;
            if ((status.Capabilities & required) != required)
            {
                Monitor.Log(
                    $"Host API is missing required capabilities: {required & ~status.Capabilities}.",
                    LogLevel.Error);
                return;
            }
            if (status.IsInitialized)
            {
                AttachQuery();
                return;
            }
            _host.RegistrationCompleted += OnRegistrationCompleted;
            if (!_host.RegisterStartup(ModManifest.UniqueID, registry =>
                {
                    // Register code-defined schemas/species/rules here (see Section 6),
                    // or ship a genetics.json content pack targeting StardewGenetics.Host.
                }))
            {
                _host.RegistrationCompleted -= OnRegistrationCompleted;
                Monitor.Log(
                    "Host rejected startup registration (window closed or owner not installed); addon disabled.",
                    LogLevel.Warn);
            }
        }
        catch (Exception ex)
        {
            Monitor.Log($"Failed to acquire Stardew Genetics Host API: {ex.Message}", LogLevel.Error);
        }
    }

    private void OnRegistrationCompleted()
    {
        _host!.RegistrationCompleted -= OnRegistrationCompleted;
        AttachQuery();
    }

    private void AttachQuery()
    {
        _query = _host!.GetQuery();
        if (_query == null)
        {
            Monitor.Log("Host reported registration completion but no query API is available; addon disabled.",
                LogLevel.Error);
            return;
        }
        GeneticsCapabilities capabilities = _query.Capabilities;
        if (!capabilities.RulesFrozen ||
            (capabilities.Features & GeneticsCapability.ReproductionPrediction) == 0)
        {
            Monitor.Log("Required genetics query capabilities are unavailable; addon disabled.", LogLevel.Warn);
            _query = null;
            return;
        }
        Monitor.Log(
            $"Stardew Genetics ready (API {capabilities.ApiVersion}, rules frozen: {capabilities.RulesFrozen}).",
            LogLevel.Info);
    }
}
```

### 4.3 快速入门示例说明了什么

1. **API 获取：** `Helper.ModRegistry.GetApi<IGeneticsHostApi>("StardewGenetics.Host")` 在 Host 缺失或未能发布 API 时返回 `null`。示例做了空检查并安全禁用自身。
2. **API 版本检查：** `GeneticsApiVersion.Current` 为 `0.3.0-alpha`。同时以区分大小写的精确比较检查 `IGeneticsHostApi.ApiVersion` 与 `HostApiStatus.ApiVersion`。版本不匹配时禁用接入，而不是调用可能不兼容的契约。
3. **Host 能力检测：** 从 `GetStatus().Capabilities` 检查所需 `HostApiCapabilities` 标志位。可选接口（`IGeneticsHostEntityInspection`、`IGeneticsHostGeneBank`、`IGeneticsHostBreeding`、`IGeneticsHostGameplayPolicies`、`IGeneticsHostEngineering`）同样应通过 `GetApi<T>("StardewGenetics.Host")` 获取，**并**用对应能力位 + 空检查限制使用。工程只读投影另声明 `EngineeringCarrierProjection`（`1<<13`）与 `EngineeringPhenotypePrediction`（`1<<14`）；缺少能力位或 `PredictedPhenotype` 为 null 时必须按未知/不支持处理，不得假定可用。
4. **初始化时机：** Host 在 `GameLaunched` 之后的早期更新帧初始化。如果 `status.IsInitialized` 已为 `true`，示例立即使用 `GetQuery()`。否则先订阅 `RegistrationCompleted`，**再**调用 `RegisterStartup`，因为完成通知只会在规则冻结与运行时初始化完成后触发一次。Host 已完成后再注册会返回 `false`。
5. **启动注册：** 回调在冻结前收到所有者作用域的 `IGeneticsRegistry`，是注册代码定义内容的位置（见第 6 节），并在 `RegistrationCompleted` 之前执行。所有者 ID 必须等于已安装 manifest 的 `UniqueID`，否则 `RegisterStartup` 返回 `false`。
6. **Core 查询能力检测：** 注册完成后，仅当 Host 启动失败或未完成时 `GetQuery()` 才为 `null`。`IGeneticsQuery.Capabilities` 报告 API 版本、`GeneticsCapability` 能力位、`RulesFrozen` 与有效规则指纹。使用前检查你依赖的具体能力位（示例中为 `ReproductionPrediction`）。
7. **安全失败处理：** Host 缺失、版本错误、能力缺失、启动注册被拒、查询缺失或异常都会记录日志并禁用接入，而不是崩溃或假定已安装 Base。示例不会从启动回调向外抛异常：从 `RegisterStartup` 回调逸出的异常会中止整个进程的 Host 初始化。

---

## 5. 遗传学模型（Genetic Model）

以下概念均为生产 Core 已实现的模型。旧设计文档中的规划概念不会在此描述为已实现。

### 5.1 染色体、位点与等位基因

- `SchemaReference(string Id, int Version)` 标识一个基因组结构版本。`IsValid` 要求 ID 非空且版本为正数。
- `GenomeSchema(SchemaReference Identity, IReadOnlyList<ChromosomeSpec> Chromosomes, IReadOnlyList<LocusSpec> Loci)`：
  - `ChromosomeSpec(int Number, int Length)`——染色体编号必须唯一且为正，长度必须为正。
  - `LocusSpec(string Id, int Chromosome, int Position, IReadOnlyList<AlleleSpec> Alleles)`——位点 ID 在结构内唯一，位置必须在 `[0, Length]` 内，且 `(Chromosome, Position)` 地址必须唯一。
  - `AlleleSpec(string Id, int Dominance)`——等位基因 ID 非空且在同一位点内唯一。`Dominance` 为整数；在显性表达模式下数值越大越显性。Core 定义中不存储显示名称/描述，它们属于内容/模组本地化。
- Core 没有单独的、可变的“基因”注册实体：结构规范以稳定 ID 定义位点与等位基因，性状/突变/互作/剂量规则引用这些位点与等位基因 ID。

### 5.2 遗传材料与记录

- `GeneticMaterial(GeneticIdentity Identity, GeneticMaterialKind Kind, int Ploidy, IReadOnlyDictionary<int, int> Chromosomes, IReadOnlyDictionary<string, IReadOnlyList<string>> Genes)` 及可选 `CopyIndices`：
  - `GeneticIdentity(string SpeciesId, SchemaReference Schema, string? RuleFingerprint = null)` 将材料绑定到物种、结构与可选历史规则指纹。
  - `Kind` 为 `Individual` 或 `Gamete`。材料类别本身不决定存活或育性。
  - `Ploidy` 为材料倍性（个体倍性必须 `>= 1`；配子倍性 `0` 仅在基因集为空时合法——纯化空配子是特殊情形）。
  - `Chromosomes` 将染色体编号映射到实际染色体副本数；在校验/分离路径中缺失项按 `Ploidy` 回退。
  - `Genes` 将位点 ID 映射到按顺序排列的等位基因 ID 列表，每个已存在等位基因副本一项。完整个体的副本数必须匹配该染色体的副本数。`CopyIndices` 保存与 `Genes` 对齐的稀疏副本位置；顺序保留连锁相位。结构评估/等价检查会检测未知相位（已存在位点缺失 `CopyIndices`）。
- `GeneticRecord(int DataVersion, GeneticMaterial Material, LineageReference? Lineage = null)` 以及 `MaterialId`、`Annotations`：
  - `DataVersion` 为持久化数据格式版本（当前记录为 `1`）。
  - `MaterialId` 在 Host/Core 生命周期登记材料时分配；它不是原始遗传值的一部分，也不能从基因型推断。
  - `Annotations` 包含 `Abnormalities`（`GeneticAbnormality(RuleId, Type, Origin)`）、配子 `Permissions`（例如 `core.ignore_species_restriction`）、`Modifications`（`GeneticModification(OperationId, SourceRecordId?)`）与 `Origin`（`GeneticOrigin(OperationId, ParentRecordIds)`）。
- 校验分层：`ContractValidation.Validate(record)` 检查基础形状；`IGeneticsQuery.Validate(record)` 检查定义、物种/结构一致性、倍性、染色体/位点/等位基因成员、副本数与副本位置以及规则指纹兼容性（默认 `RuleCompatibility.Compatible` 不要求严格指纹相等；严格兼容路径（如初始模板校验）会与当前 schema/物种指纹比较）。
- `AssessStructure` 返回派生 `StructureReport(Valid, Complete, PhaseKnown, Issues)`；结构问题为计算结果，不会写入 `Annotations.Abnormalities`。

### 5.3 基因型、等价、家系与材料身份

这些概念彼此不同：

| 概念 | 含义 | 当前实现 |
|---|---|---|
| **基因型 / 遗传等价** | 完整同源染色体内容（物种、结构、类别、倍性、染色体副本数、保留连锁相位的等位基因序列及缺失位置）。 | `IGeneticsQuery.Equivalent` / `GeneticEquivalence` 比较同源染色体签名，忽略副本编号但保留相位；未知相位不视为等价。它不等同于身份或家系相等。 |
| **材料身份** | 受管材料批次的 `MaterialId`，伴随生命周期状态、数量、时间戳与历史。 | `LifecycleService` / `TrackedMaterial`；`MaterialId` 独立于基因型与家系节点 ID。 |
| **批次来源** | 材料/载体批次由拆分/合并操作产生的来源记录。 | `BatchOrigin(MaterialId, BatchOriginKind.Split/Merge, Sequence, Sources)`，校验贡献数量为正及顺序。 |
| **家系** | 家族/节点/世代关系。 | `LineageReference(FamilyId, NodeId?, Generation?, LineageStatus)` 与 `LineageNode(Id, FamilyId, SpeciesId, LineageOperation, RuleId, Parents, Generation?, Status)`。 |
| **合并策略** | 合并两个批次所需的关系级别。 | `MergePolicy.ExactRecord`、`SameLineage`、`SameGenotype`；`MaterialMergeService.Prepare` 校验遗传等价、注释/权限/异常/修改/规则指纹一致、家系策略、可选混合家系 ID 与可选自定义约束。混合家系合并产生 `LineageStatus.Mixed`、世代为 null 且无单一 `Origin`。 |

家系规则：`LineageOperation` 为 `Initial`、`Sexual`、`Clonal`、`Mutation` 或 `Engineering`；始祖世代为 `0`；有性后代取已知双亲最大世代 + 1；克隆/突变/工程保留世代；未知/混合亲本产生未知世代；杂交家系按 `HybridFamilyPolicy` 新建家系或沿用第一亲本家系。祖先查询通过 `IGeneticsResources` 只读提供。

### 5.4 物种与倍性

- `SpeciesDefinition(string Id, SchemaReference Schema, int InitialPloidy, IReadOnlyDictionary<string, IReadOnlyList<string>> InitialGenes)` 及可选 `InitialPopulation`：
  - `InitialGenes` 为默认始祖模板：每个列出的位点必须恰好包含 `InitialPloidy` 个合法等位基因 ID。`InitialPopulation` 条目具有正相对 `Weight` 且位点集合/倍性合法；当前校验最多允许 10,000 条。
  - `InitialMaterialFactory`（可信宿主使用的 Core 辅助类型）按模板或加权初始群体创建始祖记录。初始群体不是遗传性状。同物种多命名初始群体/来源渠道属于延期设计，尚未实现。
- 倍性按材料显式记录，并支持每染色体副本数不同：
  - `SegregationOptions(SegregationMode Mode, OddSplit Odd = OddSplit.Random, double NondisjunctionChance = 0, double LossChance = 0, double RecombinationPer100 = 0)` 控制配子形成；`SegregationMode` 为 `SingleGamete`、`Complete` 或 `Partial`（生产默认单配子，且未配置/未由互作调整时不畸变、不丢失、不重组）。
  - `FusionPolicy(bool RequireEqualPloidy = false, bool RequireEqualChromosomeCopies = false, int MaxOffspringPloidy = int.MaxValue, bool AllowSparseOffspring = false)` 限制配子融合；默认允许不同亲本倍性组合。
  - `ParentPloidyPolicy(int Below = 1, int Above = 1, ParentPloidyReference Reference = ParentPloidyReference.Both)` 按亲本倍性限制子代倍性；参考类型为 `First`、`Second`、`Minimum`、`Maximum`、`Mean`、`Both`、`Either`。
  - `DevelopmentRule` 设置可存活/可育倍性范围、必需位点、致死/不育异常类型、允许缺失/额外染色体数及随机发育失败概率。`AssessDevelopment` 返回 `Valid`、`Viable`、`Fertile`、`Abnormalities` 与 `Reasons`。它描述遗传发育能力，而非游戏内实际存活状态（`TrackedMaterial.BiologicalStatus` 为 `Unknown`/`Alive`/`Dead`）。

### 5.5 性状、剂量、效应、互作与突变

- **效应（`EffectDefinition(Id, Aggregation, Minimum?, Maximum?)`）**：聚合方式为 `Sum`、`Product`、`Minimum`、`Maximum`、`Priority`、`DiscreteSet`。`DiscreteSet` 不能设置 min/max。Core 评估得到 `PhenotypeEffect(EffectId, NumericValue?, DiscreteValues, Blocked, Contributors, Interactions)`；不执行游戏效果。
- **条件性状（`TraitRule`）**：`Id`、`Schema`、`EffectId`、等位基因条件 `Conditions`（`AlleleCondition(LocusId, AlleleId, Minimum = 1, Maximum = null)` 按等位基因副本数计数）、`Priority`、`NumericValue`/`DiscreteValue` 二选一、可选 `SpeciesId`。每个 effect ID 选择优先级最高的匹配规则（评估排序中同优先级按规则 ID 排序）。冻结校验要求引用的效应已注册，且数值/离散类型与效应聚合方式匹配。
- **剂量性状（`DosageTraitRule`）**：按 `AlleleExpressionMode`（`Dominance`、`Codominance`、`Dosage`）与 `DosageBasis`（`PresentCopies`、`ChromosomeCopies`）评估位点表达等位基因，映射到等位基因值，加基线，并受可选 min/max 截断。`IGeneticsQuery.EvaluateExpression` 返回 `LocusExpression`/`AlleleDose` 明细。
- **基因互作（`GeneInteractionRule`）**：`StageId`、`TargetId`、等位基因 `Conditions`、同染色体 `PhaseConditions`（`PhaseCondition(PhaseAllele(LocusId, AlleleId)...)`）、`InteractionAction`（`Multiply`、`Add`、`Block`）、`Value`、`Priority`、可选 `SpeciesId`。互作在固定遗传快照上计算，不递归触发其他互作。
- **突变（`MutationDefinition`）**：`TriggerId`、`LocusId`、`From` -> `To` 等位基因、`Chance` 在 `[0, 1]`、等位基因 `Conditions`、可选 `SpeciesId`。每次触发评估中每个副本最多突变一次；条件读取突变前快照。
- **稳定性门槛（`MutationStabilityRule`）**：按 schema + trigger + species 配置，含 `StableAlleleId`、`UnstableAlleleId`、`BaseChance`、`MissingChance`（默认 `0.75`）与 `AllowStabilityMutation`。`IGeneticsQuery.EvaluateStability(record, triggerId)` 返回 `StabilityAssessment(TriggerId, RuleConfigured, StabilityGateChance)`，不消耗随机状态或写日志。
- **Host 执行的内置游戏效果：** Host 仅注册 `StardewGenetics.Host.effect.growth_speed`（数值优先效应，映射到作物生长速度）与 `StardewGenetics.Host.effect.flower_color`（离散 RGB 花色效应）。第三方性状可引用这些 effect ID，但其他 effect ID 仅进行计算，除非你的玩法层读取 `EvaluatePhenotype` 并应用效果且不绕过 Host 权威。

### 5.6 遗传承载物与工程模型

当前单等位基因工程模型位于 `StardewGenetics.Core.Inheritance`：

- **空白承载物：** 由 `InheritanceCarrierDefinition.BlankResourceId` 标识的普通耗材；没有受管材料 ID，不进 `LifecycleService`，在提取时消耗。
- **已装载载体：** `InheritanceCarrier(int DataVersion, InheritanceCarrierPayload? Payload = null)` 及可选 `MaterialId`。载荷字段为 `DefinitionId`、`ResourceId`、`SourceSpeciesId`、`SourceSchema`、`LocusId`、`SourceCopyPosition`、`AlleleId`、`SourceMaterialId`、`ExtractedAt`（`GeneticTime(ClockId, Tick)`）与 `TraceId`。当前 `DataVersion` 为 `1`。
- **载体规则：** `InheritanceCarrierValidation` 校验字段与定义/物种/schema/位点/等位基因引用；`InheritanceCarrierRules.Equivalent` 忽略材料 ID，要求全部载荷字段（定义、资源、物种、schema、位点、来源副本位置、等位基因、来源材料 ID、提取时间、TraceId）一致。已装载载体使用 `LifecycleService` 的载体批次状态（`TrackedCarrier`、`FindCarrier`、拆分/部分合并/消耗、种质库中的 `core.stored`），其 ID 与材料 ID 全局互斥。载体不是可种植个体、不是繁殖亲本，也不能作为提取来源或编辑目标再次使用。
- **注册契约：** `InheritanceCarrierDefinition(Id, ResourceId, BlankResourceId)`、`SpeciesInheritanceCapability(SpeciesId, ExtractionSourceRoles, EditableRoles)`、`CrossSpeciesInheritanceRule(Id, DonorSpeciesId, DonorLocusId, RecipientSpeciesId, RecipientLocusId, AlleleMapping?)`。除非显式兼容规则把供体等位基因映射到受体位点真实等位基因，否则跨物种等位基因转移被拒绝；`IgnoreSpeciesRestriction` 不能绕过工程校验。
- **旧载体类型：** `CarrierDefinition`/`CarrierService`/`GeneticCarrier` 及 `Carriers`/`Recipes` 内容类别仍作为旧整份 `GeneticRecord` 工程原语存在。它们**不是** B6.1 单等位基因载体模型，不得作为当前工程载体系统向用户宣传。

### 5.7 生命周期状态与历史

- 内置状态：`core.active`、`core.stored`、`core.transferred`、`core.sold`、`core.lost`、`core.unknown`（非终止）以及 `core.consumed`、`core.destroyed`、`core.dead`（终止）。Core 允许从任意非终止状态转换到任意已注册状态；扩展可按命名空间规则注册额外状态/转换。`LifecycleState(Id, Terminal)`。
- `TrackedMaterial(Record, State, Quantity, Level, CreatedAt, UpdatedAt)` 及 `BiologicalStatus`。`HistoryLevel` 为 `Off`、`Basic`、`Standard`、`Detailed` 或 `Protected`；`MaterialHistoryEntry` 保存事件序号/ID/状态/数量/详情；`GeneticChangeEntry` 保存前后遗传记录、供体材料 ID、操作 ID 与时间。
- 终止/历史数量只是历史记录，不是可用库存。只有在 active/stored 状态下 `TrackedMaterial.Quantity` 才是可用数量。死亡（`RecordDeath`）记录 `BiologicalStatus.Dead`，保留材料身份/数量；环境死亡不是遗传异常。

---

## 6. 遗传资源注册（Resource Registration）

### 6.1 注册契约与时机

资源通过两个共享同一注册器与校验的入口进入 Core：

1. **声明式内容**（无需自定义 C# 代码）：
   - **以 Host 为目标的 SMAPI 内容包**：`ContentPackFor.UniqueID = "StardewGenetics.Host"`，根目录含 `genetics.json`，内容包 `UniqueID` 必须等于 JSON 中的 `OwnerId`。
   - **最终 SMAPI 资产** `StardewGenetics.Host/GeneticsContent`（`GeneticsContentAsset.Name`），类型为 `Dictionary<string, GeneticContentPack>`，键为已安装所有者 ID。Base 通过 `AssetRequested` 提供官方内容包；Content Patcher 可 `EditData` 条目/字段；代码模组也可通过 `AssetRequested` 提供条目。Host 在冻结前读取自有内容包与最终资产。
2. **代码注册**：在 `IGeneticsHostApi.RegisterStartup(ownerId, callback)` 内注册：
   - Host 为每个已注册的已安装所有者创建所有者作用域 `IGeneticsRegistry`，在声明式内容注册与内置效果契约注册之后、策略冻结与规则冻结之前执行回调。
   - 回调仅在启动时执行一次。从回调逸出的异常会中止 Host 启动；如不希望影响整个 Host，请在回调内捕获并记录错误。

`GeneticContentPack` 字段（`FormatVersion = 1`）：`OwnerId`、`Version`（可解析的 `System.Version` 字符串）、`Dependencies`（所有者 ID，不重复、必须存在于已加载包中、不能有环）以及可选数组 `Schemas`、`Species`、`Effects`、`Development`、`Reproduction`、`Mutations`、可选 `MutationGates`、可选 `LifecycleStates`/`LifecycleTransitions`、`Interactions`、`Traits`、`Dosage`、`Carriers`、`Recipes`、可选 `InheritanceCarriers`、`InheritanceCapabilities`、`InheritanceCompatibility`、`Bindings`。JSON 属性名不区分大小写，枚举使用字符串名称（配置的转换器不接受整数枚举值）。DTO **不是**冻结 JSON Schema；不要依赖未知额外属性具有确定行为。

声明式阶段顺序：`Schemas → Species → Effects → Development → Reproduction → Mutations → MutationGates → LifecycleStates → LifecycleTransitions → Interactions → Traits → Dosage → Carriers → InheritanceCarriers → InheritanceCapabilities → InheritanceCompatibility → Bindings → Recipes`。任一阶段失败都会导致整个候选加载失败，并报告所有者、阶段、索引、错误码及（可用时）资源 ID。不存在部分注册或运行期热重载。

`IGeneticsRegistry` 注册契约（所有方法返回 `RegistrationStatus`）：

| 方法 | 注册内容 | 命名空间/校验要点 |
|---|---|---|
| `RegisterSchema(GenomeSchema)` | 基因组结构 | Schema ID 位于所有者命名空间；ID/版本唯一；染色体/位点/等位基因/地址合法。 |
| `RegisterSpecies(SpeciesDefinition)` | 物种 + 始祖模板/初始群体 | 物种 ID 位于所有者命名空间；schema 必须存在；模板等位基因/倍性合法；初始群体有界。 |
| `RegisterBinding(SpeciesBinding)` | 游戏对象/角色映射 | 身份键使用 `CarrierDefinitionId ?? SpeciesId`，必须位于所有者命名空间；`(AdapterId, ObjectId, Role)` 唯一；物种必须存在，或载流定义对旧载体映射有效。 |
| `RegisterReproduction(ReproductionDefinition)` | 自交/异交/克隆繁殖规则 | 规则 ID 与 `SpeciesId` 位于所有者命名空间；兼容物种必须存在；克隆规则要求 `Direct` 传递且无融合；非异交规则不能列兼容物种。 |
| `RegisterDevelopment(DevelopmentRule)` | 物种存活/育性/发育规则 | `SpeciesId` 位于所有者命名空间；物种/schema 存在；所需位点/等位基因合法。 |
| `RegisterMutation(MutationDefinition)` | 触发式突变规则 | 规则 ID 与引用 schema ID 位于所有者命名空间；等位基因/条件合法；ID 唯一。 |
| `RegisterMutationGate(MutationStabilityRule)` | 稳定性门槛 | 规则 ID 与 schema 位于所有者命名空间；按 schema+trigger+species 唯一；稳定/不稳定等位基因存在。 |
| `RegisterInteraction(GeneInteractionRule)` | 基因互作 | 规则 ID 与 schema 位于所有者命名空间；条件/同染色体相位条件合法。 |
| `RegisterTrait(TraitRule)` | 条件性状规则 | 规则 ID 与 schema 位于所有者命名空间；冻结时校验效应已注册且数值/离散类型匹配。 |
| `RegisterDosage(DosageTraitRule)` | 剂量性状规则 | 规则 ID 与 schema 位于所有者命名空间；位点/等位基因/模式/基准合法；冻结时校验效应已注册。 |
| `RegisterEffect(EffectDefinition)` | 表型效应定义 | 效应 ID 位于所有者命名空间；聚合方式与 min/max 合法；ID 唯一。 |
| `RegisterCarrier(CarrierDefinition)` | 旧整记录载体定义 | ID 位于所有者命名空间；旧 Core 工程原语。 |
| `RegisterRecipe(OperationRecipe)` | 旧操作配方 | ID 位于所有者命名空间；操作存在；输入数量/类型匹配操作签名；资源合法。 |
| `RegisterSpeciesKernel(SpeciesKernelRegistration)` | 物种特定配子/克隆核 | 核 ID 与物种 ID 位于所有者命名空间；每物种仅一个核；ID 唯一；物种存在。 |
| `RegisterLifecycleState(LifecycleState)` | 扩展生命周期状态 | 状态 ID 位于所有者命名空间；唯一；内置核心状态不可重复注册。 |
| `RegisterLifecycleTransition(LifecycleTransition)` | 生命周期转换 | 至少一端位于所有者命名空间；两端状态均已注册；起始状态非终止；唯一。 |
| `RegisterInheritanceCarrier(InheritanceCarrierDefinition)` | 单等位基因载体定义 | ID 位于所有者命名空间；资源/空白资源 ID 非空；唯一。 |
| `RegisterInheritanceCapability(SpeciesInheritanceCapability)` | 物种提取/可编辑角色契约 | 以 `SpeciesId` 作为作用域 ID，因此物种必须位于所有者命名空间；物种存在；每物种唯一；角色非空且不重复。 |
| `RegisterInheritanceCompatibility(CrossSpeciesInheritanceRule)` | 显式跨物种兼容规则 | 规则 ID 位于所有者命名空间；供体/受体物种存在且不同；位点/等位基因存在；映射键/值合法；按物种+位点对唯一。 |

`RegistrationStatus` 取值：`Registered`、`Closed`（会话关闭/已冻结）、`ForeignNamespace`（ID 或必需目标不在 `<ownerId>.` 下）、`InvalidOrDuplicate`（定义非法、引用缺失/失败或重复）。内容加载器中，底层注册器拒绝会以 `InvalidOrDuplicate` 报告，并附带所有者/阶段/索引/资源 ID。

### 6.2 标识与命名规范

- **Owner ID**（`ownerId`）：以点分隔的非空段组成，仅允许 `A-Z`、`a-z`、`0-9`、`_`、`-`；不能等于 `core` 或以 `core.` 开头（不区分大小写）。使用你的 SMAPI manifest `UniqueID`。
- **资源 ID：** 你注册的每个 ID 都必须以 `<ownerId>.` 开头（例如 `Example.GeneticsAddon.schema.basic`）。将 schema/species/carrier 作为受管目标引用的规则要求目标也位于同一所有者命名空间下。对于绑定，作用域身份为 `CarrierDefinitionId ?? SpeciesId`；这意味着你无法通过自己的注册回调为其他模组拥有的物种或载体定义添加映射（例如不能为 Base 物种注册绑定；请提供自己的物种/物品，或与所有者协调）。
- **全局/按注册器唯一性：** 同一注册器中重复 ID 拒绝；绑定键 `(AdapterId, ObjectId, Role)` 重复拒绝；性状与剂量规则不能为同一效应共享相同 contribution ID；稳定性门槛按 `(schema, trigger, species)` 唯一；跨物种兼容按 `(供体物种, 供体位点, 受体物种, 受体位点)` 唯一；每个物种只能有一个核和一个遗传能力契约。
- 显示/本地化文本不存储在 Core 定义中。请使用稳定 ID，并在你自己的资产/i18n 中本地化；Core 定义保持与语言无关。

### 6.3 冲突处理与冻结机制

- 声明式内容校验与代码回调失败均 fail-closed：候选运行时不发布，Host 记录内容错误并禁用自身，而不是带部分内容运行。
- `GeneticsCore.FreezeRules()` 之后所有注册器冻结；`RegistrationSession` 关闭，存档/运行期 `IGeneticsRegistry`（若存在）所有注册方法返回 `Closed`。冻结后注册全部被拒绝；不存在运行期修改或热重载。
- `GeneticsCore.FreezeRules` 校验无法在单条注册时完成的交叉引用（例如性状/剂量对已注册效应的引用及数值/离散类型匹配），并计算 `EffectiveRuleFingerprint`（`sg-effective-v2:...`）。可选继承定义、突变稳定性门槛、扩展生命周期定义与物种核仅在配置时纳入指纹；内容修订（`ContentRevision`）单独跟踪。
- 冻结后，`StardewGenetics.Host/GeneticsContent` 的变化或失效（例如 Content Patcher 条件变化）仅记录警告；冻结定义或运行中存档不会热更新。请以变更后的内容重启；若存档记录所需定义缺失或不兼容，恢复 fail-closed 并保留原始存档文本。
- `GetCatalog()` / `GetMappings()` / `IGeneticsQuery.GetCatalog()` 仅暴露冻结的只读快照，是运行期安全检查已注册定义的方式。

### 6.4 第三方必须自行提供的资源

不安装 Base 时，框架仅提供核心领域机制（材料角色、内置生命周期状态/转换、基础 Core 工程操作及内置 Host 效果契约）。你的模组/内容包必须自行提供：

- 自己的结构规范、物种定义、始祖模板/初始群体、效应、性状、剂量规则、突变/稳定性门槛、互作、发育与繁殖规则，以及你物种的绑定。
- 绑定中 `ObjectId` 引用的实际 Stardew 游戏内容/资产（例如 `Data/Objects`、`Data/Crops`、贴图、配方、商店条目、本地化）。绑定只声明映射，不创建物品或作物。不要抢占其他模组已有的 `(AdapterId, ObjectId, Role)` 映射。
- 若使用实验植株育种（`IGeneticsHostBreeding`）：物种必须有有性繁殖规则、`(O)...` 实验植株物品的 `seedling` 角色映射、与之匹配且 `ObjectId` 等于去掉 `(O)` 前缀的该实验植株 ID 的 `plant` 角色映射，以及 `ObjectId` 不同于实验植株物品 ID 的规范 `seed` 角色映射。否则 Host 育种会以 `seedling_required`/`unsupported_species` 等拒绝。
- 若使用工程（`IGeneticsHostEngineering`）：提供含真实空白/已装载载体资源 ID 与物品的 `InheritanceCarrierDefinition`、`SpeciesInheritanceCapability` 提取/可编辑角色契约、可选 `CrossSpeciesInheritanceRule`，以及（不安装 Base 时）通过 `RegisterGameplayPolicies` 注册基础费用规则（Extraction 的 `GoldFee`，GeneEditing 的 `GoldFee` 与可选 `ModificationSurcharge`）。没有费用基础规则时工程预览/执行会被阻塞（`host.gameplay_policy.base_missing` / `host.engineering.policy_unavailable`）。解锁规则可选；未注册解锁规则时默认解锁。
- 自己的玩法 UI、经济/平衡、任务、委托、本地化、物品、配方与玩法持久化。除非有意安装 Base，不要依赖 Base 默认内容或 Base 策略。
- 对于非内置表型效应：由你的玩法代码读取 `IGeneticsQuery.EvaluatePhenotype` 并将结果应用到自有实体/UI；涉及受保护实体时不得绕过 Host。

### 6.5 最小声明式内容包示例

`manifest.json`：

```json
{
  "Name": "Example Genetics Content",
  "Author": "Example Author",
  "Version": "1.0.0",
  "Description": "Minimal Stardew Genetics content pack example.",
  "UniqueID": "Example.GeneticsContent",
  "ContentPackFor": {
    "UniqueID": "StardewGenetics.Host"
  }
}
```

`genetics.json`（所有物品 ID 均为内容作者需自行提供的示例占位符；该包可通过结构校验，但实际玩法需要你创建对应 Stardew 物品/作物/资产）：

```json
{
  "FormatVersion": 1,
  "OwnerId": "Example.GeneticsContent",
  "Version": "1.0.0",
  "Dependencies": [],
  "Schemas": [
    {
      "Identity": { "Id": "Example.GeneticsContent.schema.basic", "Version": 1 },
      "Chromosomes": [
        { "Number": 1, "Length": 100 },
        { "Number": 2, "Length": 80 }
      ],
      "Loci": [
        {
          "Id": "Example.GeneticsContent.locus.color",
          "Chromosome": 1,
          "Position": 10,
          "Alleles": [
            { "Id": "Example.GeneticsContent.allele.red", "Dominance": 2 },
            { "Id": "Example.GeneticsContent.allele.white", "Dominance": 1 }
          ]
        },
        {
          "Id": "Example.GeneticsContent.locus.size",
          "Chromosome": 2,
          "Position": 20,
          "Alleles": [
            { "Id": "Example.GeneticsContent.allele.large", "Dominance": 1 },
            { "Id": "Example.GeneticsContent.allele.small", "Dominance": 1 }
          ]
        }
      ]
    }
  ],
  "Species": [
    {
      "Id": "Example.GeneticsContent.species.glowflower",
      "Schema": { "Id": "Example.GeneticsContent.schema.basic", "Version": 1 },
      "InitialPloidy": 2,
      "InitialGenes": {
        "Example.GeneticsContent.locus.color": [
          "Example.GeneticsContent.allele.red",
          "Example.GeneticsContent.allele.white"
        ],
        "Example.GeneticsContent.locus.size": [
          "Example.GeneticsContent.allele.large",
          "Example.GeneticsContent.allele.small"
        ]
      },
      "InitialPopulation": []
    }
  ],
  "Effects": [
    { "Id": "Example.GeneticsContent.effect.glow", "Aggregation": "DiscreteSet" },
    {
      "Id": "Example.GeneticsContent.effect.height",
      "Aggregation": "Sum",
      "Minimum": 0,
      "Maximum": 10
    }
  ],
  "Development": [
    {
      "SpeciesId": "Example.GeneticsContent.species.glowflower",
      "MinViablePloidy": 1,
      "MaxViablePloidy": 4,
      "MinFertilePloidy": 2,
      "MaxFertilePloidy": 2,
      "RequiredLoci": ["Example.GeneticsContent.locus.color"],
      "LethalAbnormalityTypes": [],
      "SterileAbnormalityTypes": []
    }
  ],
  "Reproduction": [
    {
      "Id": "Example.GeneticsContent.repro.self",
      "SpeciesId": "Example.GeneticsContent.species.glowflower",
      "Mode": "SelfFertilization",
      "Transfer": "Direct",
      "CompatibleSpecies": []
    },
    {
      "Id": "Example.GeneticsContent.repro.cross",
      "SpeciesId": "Example.GeneticsContent.species.glowflower",
      "Mode": "CrossFertilization",
      "Transfer": "Pollination",
      "CompatibleSpecies": ["Example.GeneticsContent.species.glowflower"]
    },
    {
      "Id": "Example.GeneticsContent.repro.clone",
      "SpeciesId": "Example.GeneticsContent.species.glowflower",
      "Mode": "Clonal",
      "Transfer": "Direct",
      "CompatibleSpecies": []
    }
  ],
  "Traits": [
    {
      "Id": "Example.GeneticsContent.trait.warm_glow",
      "Schema": { "Id": "Example.GeneticsContent.schema.basic", "Version": 1 },
      "EffectId": "Example.GeneticsContent.effect.glow",
      "Conditions": [
        {
          "LocusId": "Example.GeneticsContent.locus.color",
          "AlleleId": "Example.GeneticsContent.allele.red",
          "Minimum": 1,
          "Maximum": 2
        }
      ],
      "Priority": 10,
      "DiscreteValue": "warm"
    }
  ],
  "Dosage": [
    {
      "Id": "Example.GeneticsContent.dosage.height",
      "Schema": { "Id": "Example.GeneticsContent.schema.basic", "Version": 1 },
      "LocusId": "Example.GeneticsContent.locus.size",
      "EffectId": "Example.GeneticsContent.effect.height",
      "Mode": "Dosage",
      "Basis": "ChromosomeCopies",
      "AlleleValues": {
        "Example.GeneticsContent.allele.large": 3.0,
        "Example.GeneticsContent.allele.small": 1.0
      },
      "Baseline": 0.0,
      "Minimum": 0.0,
      "Maximum": 10.0,
      "Priority": 0
    }
  ],
  "Bindings": [
    {
      "AdapterId": "stardew",
      "ObjectId": "(O)Example.GeneticsContent_GlowSeed",
      "Role": "seed",
      "SpeciesId": "Example.GeneticsContent.species.glowflower"
    },
    {
      "AdapterId": "stardew",
      "ObjectId": "Example.GeneticsContent_GlowPlant",
      "Role": "plant",
      "SpeciesId": "Example.GeneticsContent.species.glowflower"
    },
    {
      "AdapterId": "stardew",
      "ObjectId": "(O)Example.GeneticsContent_GlowHarvest",
      "Role": "harvest",
      "SpeciesId": "Example.GeneticsContent.species.glowflower"
    },
    {
      "AdapterId": "stardew",
      "ObjectId": "(O)Example.GeneticsContent_GlowItem",
      "Role": "item",
      "SpeciesId": "Example.GeneticsContent.species.glowflower"
    }
  ],
  "InheritanceCarriers": [
    {
      "Id": "Example.GeneticsContent.carrier.allele",
      "ResourceId": "(O)Example.GeneticsContent_LoadedCarrier",
      "BlankResourceId": "(O)Example.GeneticsContent_BlankCarrier"
    }
  ],
  "InheritanceCapabilities": [
    {
      "SpeciesId": "Example.GeneticsContent.species.glowflower",
      "ExtractionSourceRoles": ["harvest", "seed"],
      "EditableRoles": ["seed"]
    }
  ]
}
```

### 6.6 最小代码注册示例

本示例使用代码模组所有者 `Example.GeneticsAddon`；请在 `RegisterStartup` 回调内调用 `SampleRegistration.Register(registry, ...)`（或直接调整其中的调用）。示例中的 ID、占位符与本地辅助方法 `Check` 均属于示例代码；它只调用真实存在的 `IGeneticsRegistry` 方法。

```csharp
using System;
using System.Collections.Generic;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.Inheritance;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Reproduction;

namespace Example.GeneticsAddon;

public static class SampleRegistration
{
    public const string OwnerId = "Example.GeneticsAddon";

    public static bool Register(IGeneticsRegistry registry, Action<string>? onFailure = null)
    {
        bool Check(RegistrationStatus status, string id)
        {
            if (status == RegistrationStatus.Registered) return true;
            onFailure?.Invoke($"{id}: {status}");
            return false;
        }

        var schemaRef = new SchemaReference("Example.GeneticsAddon.schema.basic", 1);
        if (!Check(registry.RegisterSchema(new GenomeSchema(
                schemaRef,
                new[] { new ChromosomeSpec(1, 100) },
                new[]
                {
                    new LocusSpec("Example.GeneticsAddon.locus.color", 1, 10, new[]
                    {
                        new AlleleSpec("Example.GeneticsAddon.allele.red", 2),
                        new AlleleSpec("Example.GeneticsAddon.allele.white", 1)
                    })
                })), "schema")) return false;

        if (!Check(registry.RegisterSpecies(new SpeciesDefinition(
                "Example.GeneticsAddon.species.glowflower",
                schemaRef,
                2,
                new Dictionary<string, IReadOnlyList<string>>
                {
                    ["Example.GeneticsAddon.locus.color"] = new[]
                    {
                        "Example.GeneticsAddon.allele.red",
                        "Example.GeneticsAddon.allele.white"
                    }
                })), "species")) return false;

        if (!Check(registry.RegisterEffect(new EffectDefinition(
                "Example.GeneticsAddon.effect.glow", EffectAggregation.DiscreteSet)), "effect")) return false;

        if (!Check(registry.RegisterTrait(new TraitRule(
                "Example.GeneticsAddon.trait.red_glow",
                schemaRef,
                "Example.GeneticsAddon.effect.glow",
                new[]
                {
                    new AlleleCondition(
                        "Example.GeneticsAddon.locus.color",
                        "Example.GeneticsAddon.allele.red", 1, 2)
                },
                10,
                DiscreteValue: "warm")), "trait")) return false;

        if (!Check(registry.RegisterDevelopment(new DevelopmentRule(
                "Example.GeneticsAddon.species.glowflower",
                1, 4, 2, 2,
                new[] { "Example.GeneticsAddon.locus.color" },
                Array.Empty<string>(),
                Array.Empty<string>())), "development")) return false;

        if (!Check(registry.RegisterReproduction(new ReproductionDefinition(
                "Example.GeneticsAddon.repro.self",
                "Example.GeneticsAddon.species.glowflower",
                ReproductionMode.SelfFertilization,
                TransferMode.Direct,
                Array.Empty<string>())), "reproduction")) return false;

        if (!Check(registry.RegisterBinding(new SpeciesBinding(
                "stardew",
                "(O)Example.GeneticsAddon_GlowSeed",
                MaterialRoles.Seed,
                "Example.GeneticsAddon.species.glowflower")), "binding")) return false;

        if (!Check(registry.RegisterInheritanceCarrier(new InheritanceCarrierDefinition(
                "Example.GeneticsAddon.carrier.allele",
                "(O)Example.GeneticsAddon_LoadedCarrier",
                "(O)Example.GeneticsAddon_BlankCarrier")), "inheritance carrier")) return false;

        if (!Check(registry.RegisterInheritanceCapability(new SpeciesInheritanceCapability(
                "Example.GeneticsAddon.species.glowflower",
                new[] { MaterialRoles.Harvest, MaterialRoles.Seed },
                new[] { MaterialRoles.Seed })), "inheritance capability")) return false;

        if (!Check(registry.RegisterSpeciesKernel(new SpeciesKernelRegistration(
                "Example.GeneticsAddon.kernel.default",
                "Example.GeneticsAddon.species.glowflower",
                "1.0.0",
                (random, context) => context.Default)), "species kernel")) return false;

        return true;
    }
}
```

---

## 7. 遗传操作（Genetic Operations）

操作分为四类。不要将 Core 计算或 Host 预览与权威提交写入混淆。

### 7.1 纯计算与只读查询（`IGeneticsQuery`）

`IGeneticsHostApi.GetQuery()` 在 Host 初始化后返回 `IGeneticsQuery`。所有方法均为只读，不写日志/存档/材料身份，不消耗生产随机状态，也不修改亲本或存档。

| 操作 | 用途 | 说明/限制 |
|---|---|---|
| `Validate(record)` | 返回 `IReadOnlyList<MaterialError>` | 校验契约、物种/结构、倍性、染色体、位点/等位基因、副本数/相位与指纹兼容性；不创建/登记材料。 |
| `AssessStructure(record)` | 返回 `StructureReport` | 派生结构有效性/完整性/相位问题；不写入异常记录。 |
| `AssessDevelopment(record)` | 返回 `DevelopmentAssessment` | 依据物种发育规则评估存活/育性/必需位点/异常/随机失败；不代表游戏内存活状态。 |
| `EvaluatePhenotype(record)` | 返回 `IReadOnlyList<PhenotypeEffect>` | 仅个体材料；评估性状/剂量/互作规则与效应聚合；不执行游戏效果。 |
| `EvaluateExpression(record, locusId, mode, basis)` | 返回 `LocusExpression` | 仅个体；`AlleleExpressionMode`（`Dominance`、`Codominance`、`Dosage`）与 `DosageBasis`（`PresentCopies`、`ChromosomeCopies`）。 |
| `Equivalent(first, second)` | `bool` | 完整同源染色体等价比较，忽略材料身份、保留相位；无效/未知相位返回 false。 |
| `Capabilities` | `GeneticsCapabilities` | API 版本、`GeneticsCapability` 能力位、`RulesFrozen`、有效规则指纹（冻结后非空）。 |
| `GetCatalog()` | `GeneticsCatalog` | 冻结只读快照：schema、物种、绑定、繁殖/发育、突变/门槛、互作、性状、剂量、效应、载体、操作签名、配方、权限、材料角色、物种核、生命周期定义以及继承载体/能力/兼容规则。 |
| `CheckReproduction(ruleId, first, second?)` | `ReproductionCompatibility` | 纯兼容性检查：规则/模式/传递方式/是否需要传递/是否克隆/错误/阻断状态；不消耗随机状态。 |
| `SimulateReproduction(ruleId, first, second?, random, resolveOffspring?)` | `ReproductionOutcome` | 调用方提供显式 `Random`；在兼容性之后模拟配子形成、融合与子代发育；不写日志/存档/材料 ID；不是概率分布。 |
| `PredictReproduction(ruleId, first, second?, resolveOffspring?, maxCombinations = 4096)` | `ReproductionPrediction` | 仅当无重组/非整倍体/丢失/随机发育失败/触发式突变/自定义物种核且组合数不超上限（默认 4096，硬上限 100000）时精确枚举；否则返回 `Unsupported` 或 `LimitExceeded`，不返回部分分布。需要时使用 `resolveOffspring` 解析跨物种目标。 |
| `EvaluateStability(record, triggerId)` | `StabilityAssessment` | 返回是否配置稳定性规则及门槛概率；不消耗随机状态或写日志。 |

纯预测不覆盖所有未来随机规则：重组、染色体不分离/丢失、随机发育失败、触发式突变、自定义物种核及未解析跨物种目标会返回明确的 `Unsupported`/`LimitExceeded`，而不是近似或截断分布。`SimulateReproduction` 是单次模拟，不是概率估计。

### 7.2 Host 只读预览与快照

- `GetStatus()`、`GetQuery()`、`GetMappings()`——初始化/版本/能力/存档角色状态与冻结查询/映射快照。
- `GetResources(ownerId)`——已提交材料/历史/遗传变化/批次来源/家系/生命周期定义/扩展数据只读查询；无存档或客机不可用。
- `GetEvents(ownerId)`——已提交事件订阅（按准确事件类型过滤、投递时授权、不持久化重放）。
- `InspectEntity(ownerId, entity)`——把真实 `Item`/`Crop` 只读解析为已提交材料绑定；不修改状态。
- `GetAuthorizedInventoryView()` / `RequestAuthorizedInventoryViewRefresh()`——客机侧自有材料只读投影/修订/刷新；不是事务回执或写入授权。
- `GetGeneBank(ownerId)`、`QueryGeneBankCarriers(ownerId, filter)`——只读种质库快照（无副作用）。
- `QueryPlayerCarriers(ownerId, filter)`（位于 `IGeneticsHostEngineering`）——当前主机玩家背包已装载载体的权威只读投影（`Resolved`/身份/数量/按 `HostEngineeringInfoVisibility` 过滤的可见载荷与来源字段）；无法确认的槽位不携带猜测载荷；无副作用或写入能力。Base 用它进行工作台匹配/筛选与种质库存入资格判定，而不是读取 ModData 绑定。
- `GetBreeding(ownerId)`——只读权威育种批次/亲本/尝试/产物。
- `GetGameplayPolicies(ownerId)`、`PreviewGameplayOperation(ownerId, request)`——已注册策略摘要及无副作用费用/消耗/产出报价。
- `PreviewEngineering(ownerId, request)`——权威无副作用工程预览，含金币报价、策略明细、解锁结果、按可见性过滤的预期结果、`PlanToken` 及可选 `PredictedPhenotype` 投影（`Known`/`Unknown`/`Restricted`）；不消耗资源、不创建身份、不推进修订、不占用槽位、不改变随机状态。`Known` 表示 Host 通过既有 `PhenotypeService` 对与执行相同的 Core 权威候选记录求值；`Restricted` 在隐藏档位不返回效应条目；`Unknown` 表示该操作无法提供权威表型（例如提取只产生承载物，其表型取决于受体）。投影仅代表确定性遗传表达，不保证随机突变或环境相关结果。

### 7.3 Core 日志化计算与批次原语（`IGeneticsOperations`）

`IGeneticsOperations` 是 Core 公共 API 表面的一部分，但当前预览**不通过 `IGeneticsHostApi` 暴露**。它供可信 Host 会话与宿主侧测试使用；第三方 SMAPI 模组必须使用 Host API，不要尝试构造 `OperationSession`/`GeneticsApiSession`。若你实现可信宿主集成，其语义为：

- `CalculateEngineering(requestId, OperationRequest)` / `CalculateReproduction(requestId, ruleId, first, second?)` 写入计算日志并返回 `CalculationReceipt<T>`（`Calculated`、`Reused`、`Conflict`、`InProgress`）。它们不扣库存、不交付游戏物品、不收费、不创建家系或提交持久事务；不是无副作用预览（会写计算日志），也不是权威写入。
- `ExecuteBatch(requestId, expectedRevision, BatchRequest)` 仅在 Host 提供 `BatchTransactionSession` 时执行 Core 侧 `Split`/`Merge`/`Consume` 批次状态转换，不修改游戏库存/实体。请求 ID 按所有者隔离；相同指纹返回 `Reused`，不同指纹 `Conflict`，被拒请求 `Rejected`。
- 内置 Core 操作 ID 可通过 `GetCatalog().Operations` 查看（例如 `BasicOperations.Copy` = `core.engineering.copy`、`Unrestrict`/`Restrict`、染色体/位点编辑及分离操作）。`CarrierService`/整记录载体与 `OperationRecipes` 是旧/通用 Core 原语，不是当前权威工程路径。

### 7.4 Host 权威操作（写入）

以下权威写入均要求本地主玩家（单人玩家或多人主机）、`GetStatus().IsInitialized == true`、已加载可用存档会话、世界/屏幕就绪且写入门禁开放（`CanWrite` / `CanBeginTransaction`）；客机及不可用/恢复状态一律拒绝。它们不接受调用方提交任意遗传记录、伪造 ID、物品模板或直接库存计划；Host 重新读取权威状态、校验修订/身份/数量并通过带恢复证据的联合事务提交。

| 操作 | 接口/方法 | 作用 | 关键限制/行为 |
|---|---|---|---|
| **始祖登记** | `IGeneticsHostApi.SubmitOperation(HostOperationRequest(RequestId, RegisterInventoryFounder, SourceSlot, -1, 1))` | 将主机玩家背包中符合映射的种子堆叠登记为受管始祖材料与家系始祖节点（按初始群体选择）。 | 仅玩家背包；`TargetSlot` 必须 `-1`，`Quantity` 为 `1`；已受管槽返回 `Reused`/`host.founder.already_bound`；校验主机/原版来源；会话内幂等缓存。 |
| **材料拆分** | `SubmitOperation(..., SplitInventoryMaterial, SourceSlot, TargetSlot, Quantity)` | 将受管材料/载体堆叠从来源背包槽拆分到空的目标背包槽，保留遗传内容/家系；部分数量生成新批次 ID。 | 两个槽均为玩家背包槽；来源必须为受管材料或载体；目标槽必须为空；数量合法且不超过来源（Host 批次路径也支持整堆移入空槽）；上下文使用 `MergePolicy.SameGenotype`。 |
| **材料合并** | `SubmitOperation(..., MergeInventoryMaterial, SourceSlot, TargetSlot, Quantity)` | 将来源堆叠部分/全部合并到非空兼容目标背包堆叠，使用 `SameGenotype` 策略；按 Core 合并规则保留/设置家系。 | 目标必须为非空兼容受管堆叠（类型/模板匹配）；来源/目标为同存档玩家背包；混合家系内部生成新混合家系 ID；执行等价与注释校验。 |
| **有性繁殖（权威）** | `IGeneticsHostBreeding.SubmitBreedingOperation(ownerId, HostBreedingRequest)`：`Nursery`、`StartSelfBatch`、`StartCrossBatch`、`ClaimBatch`、`UprootPlant` | `Nursery`：消耗已映射收获物与金币创建实验植株。`StartSelfBatch`/`StartCrossBatch`：占用实验植株亲本堆叠，以 Core 模拟与确定性种子计算尝试结果，经策略收费，并把批次/子代保存到 Host 虚拟槽。`ClaimBatch`：将可领取批次的亲本/产物交付到空背包槽。`UprootPlant`：把当前已加载位置的实验植株作物（玩家 1 格内、当前场景、盆/地块、生长阶段合法、未授粉/未占用）转为带移栽减免数据的实验植株物品。 | 仅主机；背包槽及（移栽时）当前已加载位置地块/盆；需要 `seedling`/`plant`/`seed` 映射与有性规则；限制：尝试 1..100、费用 0..1,000,000、耗时 1..30 日、移栽减免 0..7 日、当前批次 ≤64/历史 ≤8、最大天数 36500；确定性产物；会话内幂等缓存；`RecoveryRequired` 冻结写入。 |
| **种质资源库** | `IGeneticsHostGeneBank.SubmitGeneBankOperation(ownerId, HostGeneBankRequest)`：`DepositInventory`、`WithdrawToInventory`、`MergeRecords`、`SetProtection` | 从玩家背包槽整叠/部分存入权威种质库记录（普通材料或已装载载体）；取出到显式/自动玩家背包槽；合并两条整记录（兼容材料/载体/模板且同基因型；载体要求完整载荷等价）；保护是记录上的共享布尔标记。 | 仅主机；来源/目标槽为玩家背包或种质库记录；存入要求预期来源材料/数量；取出/混合要求预期目标/材料/数量及修订；受保护记录不可合并（`host.bank.protected_merge_forbidden`）；受保护手动取出需 `ManualOperation=true` + 确认令牌；混合家系合并需令牌；部分存入/取出通过 Core 拆分生成新 ID；模板保留 QualifiedItemId/品质/RGBA 花色/非遗传 ModData；普通材料模板须匹配已有 `item` 角色映射，载体须匹配载体定义/模板；请求幂等 + 修订校验。 |
| **基因工程（定向提取 / 精准编辑）** | `IGeneticsHostEngineering.PreviewEngineering(ownerId, request)` / `ExecuteEngineering(ownerId, request)` | `Extraction`：破坏性消耗 1 来源材料 + 1 空白承载物 + 金币，立即交付唯一已装载单等位基因载体。`GeneEditing`：消耗 1 目标材料 + 每个替换对应的已装载载体 + 金币，立即交付唯一新身份材料，并记录 `Engineering` 家系/溯源；支持原子多位点/指定副本替换及显式跨物种兼容规则。 | 仅主机；容器仅 `"player"`（主机当前玩家背包）、`"gene-bank"` 或显式选择可访问普通箱 `"chest:<location>:<x>,<y>"`；其他玩家/冰箱/出货箱/商店/机器/特殊容器拒绝；预览无副作用并在 `Visibility` 下返回 `PlanToken`/预期结果及可选 `PredictedPhenotype`；执行重新规划并要求匹配 `ExpectedCoreRevision`、`ExpectedGoldCost`/`ExpectedPlanToken`（如提供）；相同 `RequestId` + 规范化指纹持久回执重放为 `Reused`，不同载荷冲突；无异步任务/队列/时间；失败/不确定返回 `RecoveryRequired` 并冻结写入。 |
| **玩法策略预览** | `IGeneticsHostGameplayPolicies.PreviewGameplayOperation(ownerId, HostGameplayPreviewRequest)` | 基于真实玩家槽位与当前策略/余数状态，为 Nursery/ArtificialHybridization 计算权威报价（通过该请求路径预览 ClonalProduction 会被判为无效/不支持）。 | 仅主机；无副作用；返回 `HostGameplayQuoteResult`（`Blocked`/`InvalidRequest`/`Unauthorized`/`Unavailable`）；执行时仍会重新读取状态并校验预期字段。 |

### 7.5 纯查询示例

```csharp
using System;
using System.Collections.Generic;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.Reproduction;

public static class QuerySample
{
    public static void Run(IGeneticsQuery query, GeneticRecord record, GeneticRecord other, string ruleId)
    {
        IReadOnlyList<MaterialError> errors = query.Validate(record);
        StructureReport structure = query.AssessStructure(record);
        DevelopmentAssessment development = query.AssessDevelopment(record);
        IReadOnlyList<PhenotypeEffect> effects = query.EvaluatePhenotype(record);
        LocusExpression expression = query.EvaluateExpression(record, "Example.GeneticsContent.locus.color",
            AlleleExpressionMode.Dominance, DosageBasis.ChromosomeCopies);
        bool equivalent = query.Equivalent(record, other);
        GeneticsCapabilities capabilities = query.Capabilities;
        GeneticsCatalog catalog = query.GetCatalog();
        var first = new ReproductionParent("individual-1", record);
        ReproductionCompatibility compatibility = query.CheckReproduction(ruleId, first);
        ReproductionOutcome simulated = query.SimulateReproduction(ruleId, first, null, new Random(1234));
        ReproductionPrediction prediction = query.PredictReproduction(ruleId, first, null, null, 4096);
        StabilityAssessment stability = query.EvaluateStability(record, "mature");
    }
}
```

### 7.6 权威工程预览/执行示例

```csharp
using StardewGenetics.Host;

public static class EngineeringSample
{
    public static void Run(IGeneticsHostEngineering engineering, string ownerId, long coreRevision)
    {
        var request = new HostEngineeringRequest(
            "extract-request-001",
            HostEngineeringOperation.Extraction,
            ExpectedCoreRevision: coreRevision,
            Source: new HostEngineeringSlotRef("player", "0"),
            Role: "harvest",
            LocusId: "Example.GeneticsContent.locus.color",
            CopyPosition: 0,
            CarrierDefinitionId: "Example.GeneticsContent.carrier.allele",
            BlankCarrier: new HostEngineeringSlotRef("player", "1"),
            Output: new HostEngineeringSlotRef("player", ""),
            Visibility: HostEngineeringInfoVisibility.Full);
        HostEngineeringPreviewResult preview = engineering.PreviewEngineering(ownerId, request);
        if (preview.Status != HostEngineeringPreviewStatus.Available) return;
        HostEngineeringPhenotypePrediction? phenotype = preview.PredictedPhenotype;
        HostEngineeringCarrierQueryResult carriers = engineering.QueryPlayerCarriers(ownerId,
            new HostEngineeringCarrierFilter(HostEngineeringInfoVisibility.Full));
        request = request with
        {
            ExpectedGoldCost = preview.GoldCost,
            ExpectedPlanToken = preview.PlanToken
        };
        HostEngineeringOperationResult result = engineering.ExecuteEngineering(ownerId, request);
    }
}
```

### 7.7 杂交、无性繁殖与自然生命周期

- **有性杂交：** 纯兼容性/预测/模拟通过 `IGeneticsQuery`；权威自交/杂交批次通过 `IGeneticsHostBreeding`（`StartSelfBatch`/`StartCrossBatch`，再 `ClaimBatch`）。跨物种有性兼容要求繁殖规则显式包含 `CompatibleSpecies` 且结构兼容；Base 不开放跨物种自然授粉。
- **无性（克隆）繁殖：** 纯 `CheckReproduction`/`SimulateReproduction`/`PredictReproduction` 支持已注册 `Clonal` 规则（单亲，复制遗传内容且不继承出生标记）。当前 Host 权威无性繁殖仅内部用于原版种子制造机路径（`core.propagation.clonal`）；**没有通用的公共 Host“创建克隆”操作**供任意第三方设备使用。需要自定义克隆的第三方模组不得绕过 Host；请等待获批的 Host 契约，或仅使用纯预览/模拟并观察 Host 管理的克隆事件。
- **自然生长/成熟/授粉/收获/移除：** Host 通过 SMAPI/Harmony 钩子为绑定/已映射物种管理这些流程（种植、生长速度、花色、成熟突变/稳定性、按已注册自交/同物种异交授粉规则进行的自然授粉、收获、种子制造机克隆产出、植株移除/死亡）。第三方通过 `GetEvents`/`GetResources` 与查询 API 观察已提交结果；不得重复接管这些钩子或直接修改受管作物/材料。候选矩形内存在受遗传管理的 Crop 时 Host 会阻止原版巨型作物形成（临时安全门禁；完整巨型作物遗传尚未实现）。Base 内置玩法 UI/操作是这些 Host 路径的 Base 侧消费者。
- **禁止绕过 Host：** 不要写入 `StardewGenetics.Host/material` 或 `StardewGenetics.Host/inheritanceCarrier` ModData；不要编辑检查点/恢复文件；不要在 SMAPI 模组中直接修改 `GeneticsCore`/`LifecycleService`/`LineageService`；不要创建带伪造绑定的物品；不要用 Harmony 复制 Host 管理的种植/收获/机器/容器变更；不要自行发送 Host 内部网络消息。Host 会校验绑定、数量、修订与恢复状态；绕过它会导致事务拒绝、库存/身份损坏、历史丢失、存档损坏/冻结或联机分歧。

---

## 8. 数据管理（Data Management）

### 8.1 遗传材料身份与数量守恒

- **身份由宿主管理：** Host/Core 分配稳定材料 ID（以及已装载载体 ID、家系节点/家系 ID、种质库记录 ID、育种批次 ID）。第三方可从 API/快照/事件读取 ID，并在自有数据中保存引用，但不能通过 Host 公共操作自行选择或伪造材料身份。构造带任意 `MaterialId` 的 `GeneticRecord` 不会使其成为权威状态；Host/AuthoritativeMaterialAuthorization 会核验已提交记录、完整内容指纹、活动/存储状态及归属。
- **一个材料 ID 对应一个受管批次：** `LifecycleService` 跟踪每个批次的 ID、状态与数量。拆分堆叠/批次会创建新批次 ID 并减少来源；数量总和守恒。合并校验等价/合并策略，并以新批次替换输入（或按操作消耗/转移），记录 `BatchOrigin` 贡献；终止旧记录保留历史数量但不是可用库存。消耗/销毁/移除将受管数量转入终止状态与历史，绝不复制存活批次。
- **已装载载体遵循同样的守恒：** 载体批次使用 `TrackedCarrier`，其 ID 与材料 ID 全局互斥；只有完整载荷等价的载体可合并；拆分/部分合并保持数量守恒；空白承载物是无受管 ID 的普通耗材，不能与已装载载体混淆。已装载载体不能种植、繁殖、再次提取或作为编辑目标；它们在基因编辑中被消耗。
- **重试/预览不产生复制：** `PreviewReproduction`、`PreviewEngineering`、`PreviewGameplayOperation`、`GetBreeding`、`GetGeneBank` 与 `SimulateReproduction` 不创建权威状态/ID/资源。Host 权威写入使用事务与回执；相同 `RequestId` + 相同规范化载荷不得重复扣费/消耗/创建；不同载荷复用同一 `RequestId` 返回 `Rejected`（`host.request.conflict` 或等价错误）。
- **批次/种质库/育种虚拟槽：** 种质库记录与育种批次使用 Host 虚拟库存地址（`stardew.inventory/gene-bank/<recordId>`、`stardew.inventory/breeding/<materialId>`），位于同一 Host 联合事务/恢复系统内。第三方不得自行构造或编辑这些地址，请使用 Host API。

### 8.2 库存绑定与种质资源库

- **绑定：** Host 使用版本化、按存档隔离且保存在 ModData 中的绑定（`StardewGenetics.Host/material`、`StardewGenetics.Host/inheritanceCarrier`）把物理 `Item`/`Crop` 关联到受管材料/载体 ID。Host 校验 SaveId、材料/载体存在性、状态（`core.active`/`core.stored`）、物品数量等于受管数量、物品/作物映射与物理指纹。使用 `IGeneticsHostEntityInspection.InspectEntity(ownerId, itemOrCrop)` 安全读取绑定；`HostMaterialLookupStatus` 取值为 `Available`、`UnsupportedEntity`、`Unbound`、`InvalidBinding`、`ForeignSave`、`MissingMaterial`、`InactiveMaterial`、`QuantityMismatch`、`MappingMismatch`、`Unauthorized`、`Unavailable`。只有 `Available`（`Resolved == true`）携带只读 `TrackedMaterial`。
- **库存/种质库事务：** 通过 Host API 存入/取出/合并/拆分时，材料身份、数量、物品模板（种质库模板保留 QualifiedItemId、品质、完整 RGBA 花色与非遗传 ModData）以及生命周期状态（`core.active` ↔ `core.stored`）的变更，与玩家背包物理写入处于同一个 Core 候选与联合事务中。种质库权威记录保存在 Host 自有的 Core 扩展键 `StardewGenetics.Host/gene-bank-v1`；每条记录与 `core.stored` 材料或已装载载体一一对应；损坏/未知载荷被拒绝并保留原文，不会静默重置。
- **保护与确认：** `Protected` 是种质库记录上的共享标记。受保护记录不可合并。受保护记录手动取出需要 `ManualOperation = true` 以及绑定记录、材料、数量、目标槽、前态指纹、保护/混合标记与修订的 `ConfirmationToken`。混合家系记录合并也需要令牌（`HostGeneBankConfirmationFlags.MixedLineage`）。首次不带令牌的请求返回 `HostOperationStatus.ConfirmationRequired` 与令牌；随后携带令牌重新提交同一意图。任何状态/数量/修订变化都会使令牌失效（`host.bank.confirmation_stale`）；不得复用旧令牌或将其缓存用于其他操作。无需确认却携带意外令牌会被拒绝（`host.bank.confirmation_unexpected`）。
- **种质库载体查询：** `QueryGeneBankCarriers(ownerId, HostGeneBankCarrierFilter)` 仅返回 `Carrier=true` 且与 `core.stored` 载体状态一致的记录。`HostEngineeringInfoVisibility` 控制暴露字段：`Full` 暴露全部；`NoChromosomeStructure` 隐藏 `SourceCopyPosition`；`NoAlleleDetails` 进一步隐藏 `LocusId`/`AlleleId`；`SpeciesOnly` 仅返回基础记录信息与 `SpeciesId`。用隐藏字段筛选返回 `InvalidRequest`（`host.bank.filter_restricted`）；null/非法筛选返回 `InvalidRequest`（`host.bank.invalid_request`）。不要通过筛选或计数旁路推断隐藏字段。Base 种质库界面消费该查询与 `QueryPlayerCarriers` 以展示载体记录并启用现有手动整叠/单个存入（拆分）、整叠/1 个/按数量取出（拆分）与一键等价合并流程；客机接收过滤后的只读展示字段（`IsCarrier`/`CarrierSummary` 为既有 Base 私有同步协议 v1 的可选增量字段）。
- **背包载体查询：** `IGeneticsHostEngineering.QueryPlayerCarriers(ownerId, HostEngineeringCarrierFilter?)` 仅查询当前主机玩家背包，返回 `HostEngineeringCarrierQueryResult(Status, ErrorCode?, CoreRevision, Entries?)`。Host 以真实物品/绑定对照已提交 Core 生命周期载体记录校验；已解析条目暴露可见载荷/来源/数量字段，陈旧/伪造/缺失/失活/数量或资源不符/双绑定条目返回 `Resolved=false` 且无身份/载荷。隐藏字段筛选返回 `InvalidRequest`（`host.engineering.filter_restricted`），非法/null 筛选返回 `InvalidRequest`（`host.engineering.invalid_request`）；不要通过计数/顺序/错误推断隐藏数据。不可解析或不可用的投影必须按未知处理；不要直接读取 `StardewGenetics.Host/inheritanceCarrier` ModData。

### 8.3 操作失败、重复请求、过期预览与恢复

| 情形 | 典型 Host 结果/错误码 | 建议处理 |
|---|---|---|
| 未初始化/无存档/世界或屏幕未就绪 | `Uninitialized`、`Unavailable`、`host.api.uninitialized`、`host.save.unavailable`、`host.world.unavailable` | 等待 `RegistrationCompleted`/`SaveSessionChanged(Available)` 与主屏世界就绪；状态合法后再试。 |
| 客机或非主玩家调用 | `Unauthorized`、`host.main_player_required`、读取状态 `Unauthorized` | 不要从客机重试写入；使用客机只读视图/查询，并自行实现主机权威的玩法同步（Host API 不提供该同步）。 |
| 存档保存中/冻结/恢复门禁关闭 | `Unavailable`、`host.transaction_gate_closed`、`RecoveryRequired`、`host.transaction.recovery_required` | 停止发起写入。遇到 `RecoveryRequired` 或 `SaveSessionChanged(Frozen)` 时不要手动修改文件/日志修复；记录日志并要求玩家排查后重新加载，保留证据。 |
| 相同 `RequestId`、不同载荷 | `Rejected`、`host.request.conflict` | 为变更后的意图生成新的 `RequestId`；不要用修改字段/预期值的请求复用旧 ID。 |
| 相同 `RequestId`、相同载荷 | `Reused`（支持时带原结果） | 视作成功/幂等重放；自己的玩法状态不要重复结算副作用。 |
| 修订过期/来源目标记录变化/预览过期 | `host.bank.stale`、`host.bank.source_changed`、`host.bank.target_changed`、`host.bank.record_changed`、`host.breeding.stale`、`host.breeding.source_changed`、`host.breeding.preview_changed`、`host.engineering.stale_revision`、`source_changed`、`target_changed`、`plan_changed`、`preview_stale` | 重新读取权威快照（含当前修订），必要时重新预览，使用当前预期字段/ID/令牌重建请求，并使用**新** `RequestId` 提交。 |
| 需要确认/令牌过期 | `ConfirmationRequired`（含令牌）、`host.bank.confirmation_stale`、`host.bank.manual_operation_required` | 对受保护/混合家系操作，携带有效 `ManualOperation`/令牌重新提交同一意图；令牌过期则从新快照重新获取。 |
| 请求/容器/容量非法 | `InvalidRequest`、`host.request.invalid`、`host.invalid_request`、`host.bank.invalid_request`、`host.engineering.container_unsupported`/`container_forbidden`/`container_unavailable`/`no_output_space`、`host.breeding.no_space`/`unsupported_item`/`seedling_required` | 修正调用参数/容器/映射/容量；不要伪造 ID 或绕过白名单。 |
| 资源/金币/策略阻断 | `host.breeding.insufficient_resources`、`insufficient_money`、`host.engineering.gold_insufficient`、`locked`、`host.gameplay_policy.base_missing`/`policy_unavailable`/`overflow` | 刷新预览/快照，修复前置条件/解锁/基础费用规则或补足资金/物品；重新预览而不是沿用旧报价。 |

**幂等作用域：** Host API 请求结果缓存有界（最多 1024 条），在存档会话关闭/重载或返回标题时清空；工程还额外通过确定性事务 ID 从持久 Core 事务回执重放结果。除工程外，不要依赖跨存档重载的 `Reused`；重载/恢复后应重新读取状态/修订，必要时提交新请求。`RequestId` 应在会话内对同一逻辑操作保持稳定、对不同操作唯一，且绝不用修改后的内容复用。

**事务与保存生命周期：** Host 使用统一联合事务流程：校验授权/状态 → 准备 Core 候选与材料/载体计划 → 验证真实实体/库存 → 写入/校验恢复证据 → 应用物理实体变更（失败逆序补偿）→ 提交 Core 候选/回执 → 提交后复核 Core/种质库/库存状态 → 保存边界确认。`SaveSessionChanged` 报告 `Unavailable`（无可用会话）、`Available`（正常读写可能，受门禁约束）、`Saving`（开始保存；阻止新事务）、`Saved`（保存回调完成；验证后可能恢复常规门禁）、`Frozen`（保存/恢复失败或存在未收敛远端状态；写入阻断直至重新加载）。该通知重启后不重放；加载后请始终检查 `GetStatus()` 与快照。

### 8.4 持久化职责

| 所有者 | 框架负责持久化的数据 | 说明 |
|---|---|---|
| **Core/Host 框架** | Core 存档快照（`CoreSaveSnapshot` v1）：家系节点/家庭、受管材料/载体与生命周期状态/数量、材料/遗传变化历史、批次来源、操作/繁殖计算日志、授粉状态、履约回执、工程溯源、扩展数据条目、已提交事务回执/检查点（内嵌于主机玩家 `modData` 键 `StardewGenetics.Host/CheckpointV1` 或回退到 SMAPI 存档数据 `genetics-checkpoint`）；存档目录旁 `StardewGenetics.Recovery/` 下的联合恢复日志（旧 `StardewGenetics.Host/joint-recovery/` 文件在加载时复制迁移）；Host 目录下的 `host-secret.bin` 身份密钥；Host 扩展键 `StardewGenetics.Host/gene-bank-v1`、`breeding-v1`、`gameplay-policy-remainders-v1`。 | Host 负责原子提交、恢复证据、校验与保存门禁。不要直接读取/写入/删除这些数据；精确文件格式属于内部实现且可能变化。Core `IGeneticsResources.ReadExtensionData(key)` 仅对调用者既有所有者作用域扩展条目提供只读视图；Host 不提供公共扩展数据写入 API。 |
| **Base**（若安装） | SMAPI 存档数据 `genetics-codex-v2`（`genetics-codex-v1` 作为只读迁移源保留）、`genetics-bank-favorites-v1`/客机收藏文件、`config.json` 偏好。 | Base 私有玩法/知识持久化，不是 Core/Host 权威遗传状态。第三方不得依赖 Base 键。 |
| **第三方模组** | 你的全部玩法/UI/配置/进度数据，由你自行版本化与校验（SMAPI `ReadConfig`/`WriteConfig`、`Data.ReadSaveData`/`WriteSaveData` 或自有文件）。 | 不得将权威遗传记录/材料数量/种质库/批次复制为第二份可写权威数据。保存稳定引用（`MaterialId`、家系节点/家系 ID、种质库 `RecordId`、`BatchId`）并重新查询 Host。若玩法涉及共享/联机，自行实现版本迁移、损坏 fail-closed 处理、主机权威与客机只读权限。 |

### 8.5 种质库示例

```csharp
using StardewGenetics.Host;

public static class GeneBankSample
{
    public static void Run(IGeneticsHostGeneBank bank, string ownerId)
    {
        HostGeneBankSnapshot snapshot = bank.GetGeneBank(ownerId);
        if (snapshot.Status != HostGeneBankReadStatus.Available || snapshot.Records == null) return;
        var request = new HostGeneBankRequest(
            "deposit-request-001",
            HostGeneBankAction.DepositInventory,
            ExpectedCoreRevision: snapshot.CoreRevision,
            ExpectedBankRevision: snapshot.BankRevision,
            SourceSlot: 0,
            Quantity: 1,
            ExpectedMaterialId: "material-id-from-your-snapshot",
            ExpectedQuantity: 1);
        HostGeneBankOperationResult result = bank.SubmitGeneBankOperation(ownerId, request);
        if (result.Status == HostOperationStatus.ConfirmationRequired)
        {
            request = request with { ConfirmationToken = result.ConfirmationToken };
            result = bank.SubmitGeneBankOperation(ownerId, request);
        }
        HostGeneBankCarrierQueryResult carriers = bank.QueryGeneBankCarriers(ownerId,
            new HostGeneBankCarrierFilter(
                Visibility: HostEngineeringInfoVisibility.NoAlleleDetails,
                SpeciesId: "Example.GeneticsContent.species.glowflower"));
    }
}
```

注意：示例中的存入请求实际应使用来自 `GetGeneBank`/你的快照的真实来源材料/数量；此处字符串仅作最小示例占位符。

---

## 9. 拓展机制（Extension Points）

### 9.1 实际开放的拓展面

| 拓展面 | 使用方式 | 可扩展内容 | 约束 |
|---|---|---|---|
| **声明式内容包/最终资产** | 以 Host 为目标的 SMAPI 内容包 + `genetics.json`，或在最终资产 `StardewGenetics.Host/GeneticsContent` 中提供条目（Content Patcher `EditData` 或 `AssetRequested`） | 结构规范、物种、效应、发育、繁殖、突变、稳定性门槛、生命周期状态/转换、互作、性状、剂量、旧载体/配方、单等位基因继承载体/能力/兼容规则、绑定 | 仅启动阶段；所有者 ID = 已安装模组/内容包 ID；命名空间/重复/引用校验；冻结；无热重载；任一错误导致整体加载失败。 |
| **启动代码注册** | `IGeneticsHostApi.RegisterStartup(ownerId, Action<IGeneticsRegistry>)` | 同上定义，外加仅代码可用的物种核（`RegisterSpeciesKernel`）；可与声明式内容任意组合 | 已安装所有者；冻结前回调，按所有者排序；异常中止 Host 启动；无运行期注册。 |
| **物种遗传核** | `RegisterSpeciesKernel(new SpeciesKernelRegistration(Id, SpeciesId, Version, Create))`；`Create(Random random, GeneticKernelContext context) => IGeneticKernel?` | 为一个物种自定义配子形成（`Extract`）或克隆复制（`CloneGeneticContent`）；context 提供 `SpeciesId`、`Schema`、`Species`、`Segregation` 与 `Default` 核 | 核 ID 与物种 ID 位于所有者命名空间；每物种仅一个核；默认行为可复用 `context.Default`；返回 `null` 表示当前请求无可用核；版本进入目录/指纹；自定义核物种的纯预测降级为 `Unsupported`。 |
| **玩法策略** | 启动窗口内调用 `IGeneticsHostGameplayPolicies.RegisterGameplayPolicies(ownerId, Action<IGeneticsHostPolicyRegistry>)`（建议放在 `RegisterStartup` 回调内以获得确定时序） | 基础规则（`RegisterBaseRule`：受信任玩法操作的基础金币/消耗/产出/附加费用）；调整策略（`RegisterGoldFeePolicy`、`RegisterMaterialConsumptionPolicy`、`RegisterOutputQuantityPolicy`），接收只读 Host 上下文；工程解锁规则（`RegisterEngineeringUnlock`） | 所有者命名空间 `<ownerId>.`；含解锁规则总注册数 ≤128；合法范围/操作-类别矩阵；随 Host 一起冻结；回调必须纯计算并返回有界调整；异常/非法结果阻断事务并记日志；不可直接修改状态。 |
| **Host 内置游戏效果** | 在 `TraitRule.EffectId` / `DosageTraitRule.EffectId` 引用 `StardewGenetics.Host.effect.growth_speed` 或 `StardewGenetics.Host.effect.flower_color` | 驱动作物生长速度（数值，Host 执行契约限制 0.5..2.0）或花色（`#RRGGBB` 离散颜色）的性状/剂量 | Host 在冻结前注册效应定义/契约；其他效应仅计算，除非你自行实现玩法执行。 |
| **Host 权威玩法 API** | `IGeneticsHostBreeding`、`IGeneticsHostGeneBank`、`IGeneticsHostEngineering`、`IGeneticsHostEntityInspection`、`IGeneticsHostApi.SubmitOperation` | 为你自己的玩法/UI/经济提供权威育种、存储、工程、检查及受限材料操作 | 仅主玩家/主机；白名单容器/槽位；Host 校验状态/修订/物品；无任意修改；你的玩法数据仍归你管理。 |
| **Base 官方内容**（可选，非必需） | 如需官方内容可安装 Base；Base 本身也使用相同内容资产 + 启动回调 + 策略 API | 官方默认作物/性状/载体/费用/解锁/技能/UI | Base 默认值不是框架规则。除非有意依赖，否则不要让模组依赖 Base；不装 Base 时自行提供内容/规则/费用/解锁。 |

### 9.2 玩法策略注册示例

以下示例为所有者 `Example.GeneticsAddon` 注册：Extraction 的 GoldFee 基础规则、Extraction 的 0.9× GoldFee 调整策略，以及从游戏第 1 天起解锁 Extraction 的解锁规则。它在启动注册窗口内调用。`RegisterGameplayPolicies` 在回调未抛异常时返回 `true`；**你仍必须逐个检查注册状态**，因为单条注册可能因 `Closed`、`ForeignNamespace`、`InvalidOrDuplicate`、`LimitReached` 或 `Unauthorized` 失败。

```csharp
using StardewGenetics.Host;

public static class PolicySample
{
    public static bool RegisterPolicies(IGeneticsHostGameplayPolicies policies, string ownerId,
        System.Action<string> log)
    {
        return policies.RegisterGameplayPolicies(ownerId, registry =>
        {
            HostGameplayPolicyRegistrationStatus baseStatus = registry.RegisterBaseRule(
                new HostGameplayBaseRuleDefinition(
                    "Example.GeneticsAddon.fee.extraction",
                    HostGameplayPolicyKind.GoldFee,
                    new HostGameplayPolicyScope(HostGameplayOperationKind.Extraction,
                        SpeciesId: "Example.GeneticsAddon.species.glowflower"),
                    200,
                    "Example extraction base fee"));
            if (baseStatus != HostGameplayPolicyRegistrationStatus.Registered)
                log($"Base rule registration failed: {baseStatus}");
            HostGameplayPolicyRegistrationStatus policyStatus = registry.RegisterGoldFeePolicy(
                new HostGameplayPolicyDefinition(
                    "Example.GeneticsAddon.policy.extraction_discount",
                    HostGameplayPolicyKind.GoldFee,
                    new HostGameplayPolicyScope(HostGameplayOperationKind.Extraction,
                        SpeciesId: "Example.GeneticsAddon.species.glowflower"),
                    "Example extraction discount"),
                context => context.Operation == HostGameplayOperationKind.Extraction
                    ? new HostGameplayPolicyAdjustment(0.9m, true, "Example discount")
                    : new HostGameplayPolicyAdjustment(1m, false));
            if (policyStatus != HostGameplayPolicyRegistrationStatus.Registered)
                log($"Policy registration failed: {policyStatus}");
            HostGameplayPolicyRegistrationStatus unlockStatus = registry.RegisterEngineeringUnlock(
                new HostEngineeringUnlockDefinition(
                    "Example.GeneticsAddon.unlock.extraction",
                    new HostGameplayPolicyScope(HostGameplayOperationKind.Extraction,
                        SpeciesId: "Example.GeneticsAddon.species.glowflower"),
                    "Example extraction unlock"),
                context => context.GameDay >= 1);
            if (unlockStatus != HostGameplayPolicyRegistrationStatus.Registered)
                log($"Unlock registration failed: {unlockStatus}");
        });
    }
}
```

策略操作/类别支持矩阵（当前预览）：

| 操作 | 基础规则类别 | 调整策略类别 | 解锁规则 |
|---|---|---|---|
| `Nursery` | GoldFee、MaterialConsumption、OutputQuantity | GoldFee、MaterialConsumption、OutputQuantity | 否 |
| `ArtificialHybridization` | GoldFee | GoldFee | 否 |
| `ClonalProduction` | 无（Host 读取原版机器基础值；不接受外部基础规则） | 仅 OutputQuantity | 否 |
| `Extraction` | GoldFee | GoldFee | 是 |
| `GeneEditing` | GoldFee、ModificationSurcharge | GoldFee | 是 |

策略约束：校验策略 ID/名称/描述与范围（ID ≤200 字符且位于所有者命名空间，Name ≤200，Description ≤1000，条件字符串 ≤256）；倍率范围：GoldFee `0..10`、MaterialConsumption `0.01..4`、OutputQuantity `1..10`，综合倍率 ≤1,000,000，消耗综合倍率 ≥0.01；基础金币 0..1,000,000，非金币基础单位 1..1000（金币可为 0）；禁止负数/零消耗倍率；不提供脚本引擎、不提供任意事务修改、调用间不得共享可变状态。金币总额半值远离零一次取整；材料/产出使用确定性 10^-12 精度余数，由 Host 保存在 `StardewGenetics.Host/gameplay-policy-remainders-v1`（≤256 条，非零余数永不自动逐出，容量满拒绝）。策略异常/非法值/溢出会阻断相关操作并记录日志。

### 9.3 Base 默认玩法策略不属于框架强制规则

- Base 提供官方默认物种/内容、育种参数、提取/编辑费用、空白载体配方、解锁等级、职业效果与 UI。这些属于 Base 资产/配置与 Base 私有实现，不是 Core/Host 常量。
- 不安装 Base 的第三方模组若希望使用 `IGeneticsHostEngineering` 或基于策略的育种费用，必须注册自己的基础规则；未注册 Extraction/GeneEditing 基础规则时，工程预览/执行会以 `host.gameplay_policy.base_missing` 被阻塞（策略引擎不可用时为 `host.engineering.policy_unavailable`）。未注册任何基础规则时 Host 育种保留旧费用语义（`FeePerItem`，详见 Host API 文档）；注册了基础规则后 `FeePerItem` 必须匹配权威基础值，否则拒绝（`host.gameplay_policy.fee_mismatch`）。
- 第三方可以定义不同的费用、解锁条件、育种参数、内容与玩法循环；Host 只执行公共契约、范围上限与一致性约束。不要在共享框架契约中硬编码 Base ID/数值。

---

## 10. 多人联机（Multiplayer）

### 10.1 Host 权威架构

- **主玩家（主机）** 是 Core 遗传状态、受保护物理库存/作物/材料、种质库、育种批次、工程、玩法策略及提交的唯一权威。Host 针对真实状态校验每个请求，并通过联合事务/恢复系统提交。
- **客机** 在当前预览中不提交任何权威写入。来自客机的 Host 公共 API 调用返回明确的未授权/不可用结果，客机 `Role` 为 `HostMultiplayerRole.Guest`。客机运行相同的冻结内容/规则用于本地查询/目录，仅在支持范围内接收只读投影。
- **`RealRemoteWritesEnabled` 在 `SmapiNetworkAdapter` 中是编译期 `false`**。所有远端事务写入路径（库存拆分/种植/收获/移除/地面拾取/销毁、容器/商店/出货/消耗）在生产中均关闭；客机执行器为 `null`；只允许只读查询/视图。不要尝试通过反射/配置开启它，也不要假定远端写入可用。

### 10.2 角色与能力矩阵

| 调用方/状态 | `Role` | `IsSaveSessionAvailable` | `CanWrite` | `RemoteWritesEnabled` | 可用行为 |
|---|---|---|---|---|---|
| 未进入世界/非主屏幕 | `Unknown` | `false` | `false` | `false` | 实体/存档操作不可用；仍可读取 API 状态。 |
| 单人玩家（主玩家，屏幕 0） | `SinglePlayer` | 存档可用时为 `true` | 世界就绪、存档门禁开放且未阻断时为 `true` | `false` | 在存档/写入门禁约束下使用完整 Host 权威读/预览/写 API。 |
| 多人主机/主玩家 | `Host` | 存档可用时为 `true` | 同上（本地主机玩家） | `false` | 本地主玩家可使用完整 Host 权威 API；客机请求不获写入授权。 |
| 多人客机 | `Guest` | `false`（无本地主机存档会话） | `false` | `false` | 初始化后 `GetQuery()`/`GetMappings()` 只读可用；握手/视图有效时 `GetAuthorizedInventoryView()` 可读自有材料快照；刷新请求 + 变化通知；所有写入/实体检查/资源/事件/种质库/育种/工程/玩法预览按文档返回未授权/不可用/null。 |

### 10.3 客机只读能力

- `IGeneticsHostApi.GetAuthorizedInventoryView()` 返回 `HostAuthorizedInventoryView(CoreRevision, PhysicalRevision, ViewRevision, Materials)`，每个 `HostAuthorizedMaterial(Index, MaterialId, Quantity, Fingerprint)` 仅表示客机自身授权背包材料投影。它不包含基因组/完整核心状态，不是事务回执，也不超出 Host 授权范围证明所有权。
- `RequestAuthorizedInventoryViewRefresh()` 请求 Host 进行有界刷新；刷新受速率/上下文限制。`AuthorizedInventoryViewChanged` 在视图变化/清空/过期时触发；始终重新读取 `GetAuthorizedInventoryView()` 并处理 `null`/过期修订；不要高频轮询。
- 客机只读视图在保存/重载/连接变化/会话不匹配时失效；缓存不跨会话迁移。
- 当前预览不向客机授予 Host 事件订阅（`GetEvents`）、资源（`GetResources`）、实体检查（`InspectEntity`）、种质库、育种、工程及玩法预览/执行权限。

### 10.4 多人限制与不作承诺

- 完整多人联机支持**尚未实现或验证**。真实双机玩法、远端库存/田间同步、保存/重载收敛、分屏遗传、第三方集成及主机迁移/重连场景均未在真实硬件上验证。
- Base 拥有自己的 Base 私有只读客机同步（通过 Base SMAPI 消息同步图鉴/种质库展示快照）；这**不属于** Host 公共 API，不授予写入权限，也不代表多人联机完整或已验证。第三方代码不要依赖 Base 内部实现。
- 若你的第三方玩法包含多人共享状态，其版本、主机权威、客机只读处理、冲突/失败行为与验证均由你自行负责；绝不能让客机本地写入共享权威数据并假定 Host 会接受。

---

## 11. API 参考（API Reference）

详细理由与历史契约说明见 [Docs/API.md](API.md)、[Core API](../StardewGenetics.Core/Docs/API.md)、[Core Modules](../StardewGenetics.Core/Docs/MODULES.md)、[Host API](../StardewGenetics.Host/Docs/API.md) 与 [Host Modules](../StardewGenetics.Host/Docs/MODULES.md)。本节是当前公共接口的开发者索引；如有疑问，以基线提交源码为准。

### 11.1 约定、版本与共享枚举

- `GeneticsApiVersion.Current = "0.3.0-alpha"`；`GeneticsApiVersion.DefaultMaxPredictionCombinations = 4096`。
- Host `ApiVersion` 与 `HostApiStatus.ApiVersion` 均暴露 `GeneticsApiVersion.Current`。当前 Core/Host/Base 工程版本与 Host/Base manifest 版本均为 `1.0.0-alpha.4`；Core 程序集没有独立 SMAPI ID。
- 请在 SMAPI 主线程调用游戏实体/Host API。`ownerId` 必须是已安装模组/内容包 ID。Request ID 必须非空、在校验处 ≤200 字符、去除首尾空白且不含控制字符；仅在同一会话内对相同规范化载荷复用。
- 有效规则指纹（`sg-effective-v2:...`）随定义/规则（以及配置时的可选继承定义、突变门槛、扩展生命周期定义、物种核）变化；缺少/不兼容定义的历史记录恢复 fail-closed。
- **Core `GeneticsCapability` 能力位：** `None = 0`、`MaterialValidation = 1<<0`、`StructureAssessment = 1<<1`、`DevelopmentAssessment = 1<<2`、`PhenotypeEvaluation = 1<<3`、`LocusExpression = 1<<4`、`GeneticEquivalence = 1<<5`、`DefinitionCatalog = 1<<6`、`ReproductionCompatibility = 1<<7`、`ReproductionSimulation = 1<<8`、`ReproductionPrediction = 1<<9`、`StabilityEvaluation = 1<<10`、`InheritanceEngineering = 1<<11`。当前查询实现声明全部标志；请检查 `Capabilities.RulesFrozen` 与你使用的具体能力位。
- **Host `HostApiCapabilities` 能力位：** `None = 0`、`Query = 1<<0`、`Definitions = 1<<1`、`StartupRegistration = 1<<2`、`AuthorizedInventoryView = 1<<3`、`EventSubscription = 1<<4`、`SaveStatus = 1<<5`、`HostOperations = 1<<6`、`Resources = 1<<7`、`EntityInspection = 1<<8`、`GeneBank = 1<<9`、`Breeding = 1<<10`、`GameplayPolicies = 1<<11`、`Engineering = 1<<12`、`EngineeringCarrierProjection = 1<<13`、`EngineeringPhenotypePrediction = 1<<14`。当前 `StartupApi.SupportedCapabilities` 包含全部这些位；为了前向/后向兼容，仍应检查 `GetStatus().Capabilities` 与接口获取结果。Base `RequiredCapabilities` 在既有必需位之外同时要求 B6.5 两个工程投影能力位。
- **Host 枚举：** `HostMultiplayerRole { Unknown, SinglePlayer, Host, Guest }`；`HostSaveSessionState { Unavailable, Available, Saving, Saved, Frozen }`；`HostOperationKind { RegisterInventoryFounder, SplitInventoryMaterial, MergeInventoryMaterial }`；`HostOperationStatus { Completed, Reused, Rejected, Unavailable, Uninitialized, Unauthorized, Unsupported, InvalidRequest, RecoveryRequired, ConfirmationRequired }`；`HostMaterialEntityKind { Unknown, Item, Plant }`；`HostMaterialLookupStatus { Available, UnsupportedEntity, Unbound, InvalidBinding, ForeignSave, MissingMaterial, InactiveMaterial, QuantityMismatch, MappingMismatch, Unauthorized, Unavailable }`；`GeneticsCapability` 与上述 Host 能力位。
- **Core 状态枚举：** `RegistrationStatus { Registered, Closed, ForeignNamespace, InvalidOrDuplicate }`；`TransactionStatus { Prepared, Committed, Reused, Conflict, Rejected }`；`CalculationStatus { Calculated, Reused, Conflict, InProgress }`；以及 Core 中声明的 `MaterialError`、`ContractError`、`ReproductionError`、`ReproductionStatus`、`FusionStatus`。

### 11.2 Core 公共接口

Core 接口位于 `StardewGenetics.Core.Api`（程序集 `StardewGenetics.Core.dll`）。SMAPI 第三方模组通常通过 `IGeneticsHostApi.GetQuery()` 获取 `IGeneticsQuery`、通过 `GetResources(ownerId)` 获取 `IGeneticsResources`、通过 `GetEvents(ownerId)` 获取 `IGeneticsEvents`，并仅在 `RegisterStartup` 回调内获取 `IGeneticsRegistry`。`IStardewGeneticsApi` 与 `IGeneticsOperations` 是可信宿主装配的 Core API 表面；在此列出以保持契约完整，`IGeneticsHostApi` 不直接返回它们。

#### `IStardewGeneticsApi`（`StardewGenetics.Core.Api`）

| 成员 | 签名 | 说明 |
|---|---|---|
| 版本 | `string ApiVersion { get; }` | 返回 `GeneticsApiVersion.Current`（`0.3.0-alpha`）。 |
| 查询 | `IGeneticsQuery Genetics { get; }` | 纯查询/预测表面。 |
| 注册 | `IGeneticsRegistry Registry { get; }` | 启动外为空/关闭；`GeneticsApiSession` 作用域运行期使用 `ClosedRegistry`。 |
| 操作 | `IGeneticsOperations Operations { get; }` | 供可信宿主会话使用的日志化计算/批次原语。 |
| 资源 | `IGeneticsResources Resources { get; }` | 已提交资源只读查询。 |
| 事件 | `IGeneticsEvents Events { get; }` | 已提交事件订阅。 |

`GeneticsApiSession`（可信宿主装配辅助）暴露 `ForOwner(owner)` 与 `Close()`，不是第三方入口。`GeneticsCore` 是源码标注为 Alpha/内部、非稳定公共 API 的组合根。

#### `IGeneticsQuery`（`StardewGenetics.Core.Api`）

| 方法 | 签名 | 能力位 | 前置条件/副作用/错误/限制 |
|---|---|---|---|
| Validate | `IReadOnlyList<MaterialError> Validate(GeneticRecord record)` | `MaterialValidation` | 纯查询；返回校验错误（`InvalidContract`、`InvalidPloidy`、`UnknownSpecies`、`UnknownSchema`、`SpeciesSchemaMismatch`、`UnknownChromosome`、`UnknownLocus`、`UnknownAllele`、`CopyCountMismatch`、`FingerprintMismatch`）；对常规无效内容不抛异常。 |
| AssessStructure | `StructureReport AssessStructure(GeneticRecord record)` | `StructureAssessment` | 纯查询；返回 `Valid/Complete/PhaseKnown/Issues`。 |
| AssessDevelopment | `DevelopmentAssessment AssessDevelopment(GeneticRecord record)` | `DevelopmentAssessment` | 纯查询；返回 `Valid/Viable/Fertile/Abnormalities/Reasons`；需要个体且物种已注册发育规则，否则返回未解析/false 评估。 |
| EvaluatePhenotype | `IReadOnlyList<PhenotypeEffect> EvaluatePhenotype(GeneticRecord record)` | `PhenotypeEvaluation` | 纯查询；仅个体；评估性状/剂量/互作与效应聚合；底层服务对非法输入抛 `ArgumentException`，目录/查询路径先做校验；不执行游戏效果。 |
| EvaluateExpression | `LocusExpression EvaluateExpression(GeneticRecord record, string locusId, AlleleExpressionMode mode = AlleleExpressionMode.Dominance, DosageBasis basis = DosageBasis.ChromosomeCopies)` | `LocusExpression` | 纯查询；仅个体；需要已注册 schema/位点；非法输入抛 `ArgumentException`；默认显性/染色体副本基准。 |
| Equivalent | `bool Equivalent(GeneticRecord first, GeneticRecord second)` | `GeneticEquivalence` | 纯查询；无效或未知相位记录返回 `false`；比较忽略材料身份/家系/除校验要求外的注释。 |
| Capabilities | `GeneticsCapabilities Capabilities { get; }` | 全部（快照） | 返回 `ApiVersion`、`Features`、`RulesFrozen`、`EffectiveRuleFingerprint`（冻结前为 null）。 |
| GetCatalog | `GeneticsCatalog GetCatalog()` | `DefinitionCatalog` | 全部已注册定义/规则/操作/角色/核/生命周期/继承数据的冻结只读快照；包含 `RulesFrozen` 与 `EffectiveRuleFingerprint`。 |
| CheckReproduction | `ReproductionCompatibility CheckReproduction(string ruleId, ReproductionParent first, ReproductionParent? second = null)` | `ReproductionCompatibility` | 纯查询；检查规则存在/物种/亲本数量/自交与异交个体关系/schema/兼容物种/存活/育性；返回错误/阻断状态 `Rejected`/`ParentInfertile` 等；不消耗随机状态。 |
| SimulateReproduction | `ReproductionOutcome SimulateReproduction(string ruleId, ReproductionParent first, ReproductionParent? second, Random random, Func<GeneticRecord, GeneticRecord, string?>? resolveOffspring = null)` | `ReproductionSimulation` | 调用方提供 `Random`；返回 `ReproductionOutcome(Status, Offspring?, Assessment?, Fusion?, Errors?)`；不写日志/存档/材料 ID；不是精确概率分布；空参数/缺失可能抛异常。 |
| PredictReproduction | `ReproductionPrediction PredictReproduction(string ruleId, ReproductionParent first, ReproductionParent? second = null, Func<GeneticRecord, GeneticRecord, string?>? resolveOffspring = null, int maxCombinations = GeneticsApiVersion.DefaultMaxPredictionCombinations)` | `ReproductionPrediction` | 在受支持时进行纯精确枚举；`maxCombinations` 必须 >0，硬上限 `100000`；`Capability` 为 `Exact`/`Unsupported`/`LimitExceeded`；`Exact` 条目按遗传等价归并、概率质量之和为 1；非精确不返回部分分布。未知规则返回 `Unsupported` + `core.prediction.unknown_rule`；非法参数可能抛异常。 |
| EvaluateStability | `StabilityAssessment EvaluateStability(GeneticRecord record, string triggerId)` | `StabilityEvaluation` | 纯查询；返回 `(TriggerId, RuleConfigured, StabilityGateChance)`；不消耗随机状态或写日志。 |

#### `IGeneticsRegistry`（`StardewGenetics.Core.Api`）

全部 19 个方法均返回 `RegistrationStatus`：`RegisterSchema(GenomeSchema)`、`RegisterSpecies(SpeciesDefinition)`、`RegisterBinding(SpeciesBinding)`、`RegisterReproduction(ReproductionDefinition)`、`RegisterDevelopment(DevelopmentRule)`、`RegisterMutation(MutationDefinition)`、`RegisterMutationGate(MutationStabilityRule)`、`RegisterInteraction(GeneInteractionRule)`、`RegisterTrait(TraitRule)`、`RegisterDosage(DosageTraitRule)`、`RegisterEffect(EffectDefinition)`、`RegisterCarrier(CarrierDefinition)`、`RegisterRecipe(OperationRecipe)`、`RegisterSpeciesKernel(SpeciesKernelRegistration)`、`RegisterLifecycleState(LifecycleState)`、`RegisterLifecycleTransition(LifecycleTransition)`、`RegisterInheritanceCarrier(InheritanceCarrierDefinition)`、`RegisterInheritanceCapability(SpeciesInheritanceCapability)`、`RegisterInheritanceCompatibility(CrossSpeciesInheritanceRule)`。注册规则、命名空间校验、状态与示例见第 6 节。`RegistrationSession`/`ScopedRegistry`/`ClosedRegistry` 是宿主侧会话辅助，不是第三方入口。

#### `IGeneticsOperations`（`StardewGenetics.Core.Api`）

| 方法 | 签名 | 说明/副作用/限制 |
|---|---|---|
| ExecuteBatch | `TransactionResult ExecuteBatch(string requestId, long expectedRevision, BatchRequest request)` | 需要宿主提供 `BatchTransactionSession`；请求动作为 `Split`/`Merge`/`Consume`；`BatchRequest(BatchAction Action, string SourceId, int Quantity, GeneticTime Time, string? SecondId = null, string? OutputId = null, MergePolicy Policy = MergePolicy.SameGenotype, string? MixedFamilyId = null)`；仅提交 Core 批次状态，不修改游戏库存/实体；请求 ID 按所有者隔离；相同指纹返回 `Reused`，不同返回 `Conflict`，非法/关闭返回 `Rejected`/关闭会话抛异常；Host 公共 API 不暴露此入口。 |
| CalculateEngineering | `CalculationReceipt<OperationResult> CalculateEngineering(string requestId, OperationRequest request)` | 可信宿主操作；校验输入/材料与授权；写计算日志并返回条目（`Calculated`/`Reused`/`Conflict`/`InProgress`）；`OperationRequest(string OperationId, IReadOnlyList<GeneticRecord> Inputs, IReadOnlyDictionary<string,string>? Parameters = null)`；不扣料/不交付/不创建权威材料。 |
| CalculateReproduction | `CalculationReceipt<ReproductionOutcome> CalculateReproduction(string requestId, string ruleId, ReproductionParent first, ReproductionParent? second = null)` | 可信宿主操作；校验亲本/材料；写计算日志；相同回执状态；不提交资源/身份。 |

#### `IGeneticsResources`（`StardewGenetics.Core.Api`）

所有方法只读，调用时通过 Host 已提交读取器查询最新已提交快照，返回不可变/只读副本；对引用的家系/供体 ID 执行授权检查，会话关闭时可能抛 `UnauthorizedAccessException` 或 `InvalidOperationException`。

| 方法 | 签名 | 返回值/说明 |
|---|---|---|
| FindBatchOrigin | `BatchOrigin? FindBatchOrigin(string materialId)` | 拆分/合并来源贡献，或 null。 |
| FindMaterial | `TrackedMaterial? FindMaterial(string materialId)` | 当前已提交受管材料快照（记录/状态/数量/历史级别/时间戳/生物状态），或 null；校验家系引用。 |
| GetHistory | `IReadOnlyList<MaterialHistoryEntry> GetHistory(string materialId)` | 该材料 ID 的生命周期历史条目。 |
| GetGeneticHistory | `IReadOnlyList<GeneticChangeEntry> GetGeneticHistory(string materialId)` | 前后遗传快照/供体/时间；授权校验供体材料 ID 与前后记录中的家系引用。 |
| FindLineage | `LineageNode? FindLineage(string nodeId)` | 家系节点或 null；返回父节点数组快照。 |
| GetAncestors | `IReadOnlyList<LineageNode> GetAncestors(string nodeId)` | 全部祖先；任一祖先未授权则拒绝整个查询。 |
| GetLifecycleStates | `IReadOnlyList<LifecycleState> GetLifecycleStates()` | 当前存档生命周期状态定义快照。 |
| GetLifecycleTransitions | `IReadOnlyList<LifecycleTransition> GetLifecycleTransitions()` | 当前存档生命周期转换定义快照。 |
| ReadExtensionData | `ExtensionData? ReadExtensionData(string key)` | 仅读取调用者所有者已有扩展条目 `(OwnerId, Key)`：`ExtensionData(OwnerId, Key, Version, Revision, Payload)`；无写入 API。 |

#### `IGeneticsEvents`（`StardewGenetics.Core.Api`）

| 方法 | 签名 | 说明 |
|---|---|---|
| Subscribe | `bool Subscribe(string subscriptionId, string eventType, Action<GeneticEvent> handler)` | 会话关闭/空 ID/null 处理器/重复订阅 ID 时返回 false；订阅 ID 按所有者隔离；按准确事件类型匹配；投递时检查授权；Host 隔离订阅者异常；`GeneticEvent(TransactionId, Index, Revision, Type, SubjectId, Payload)`；事件类型包括 `GeneticEventTypes` 常量与 Host 事件字符串，如 `core.gene_bank.deposit`/`withdraw`/`merge`、`core.breeding.nursery`/`start`、`core.engineering.extract`/`edit`。 |
| Unsubscribe | `bool Unsubscribe(string subscriptionId)` | 移除订阅，不存在/关闭返回 false。事件不持久化，不跨重载或重连重放。 |

### 11.3 Host 公共接口与 DTO

`StartupApi`（内部构造函数，由 `ModEntry.GetApi()` 返回）实现全部五个 Host 扩展接口及 `IGeneticsHostApi`。通过 `Helper.ModRegistry.GetApi<T>("StardewGenetics.Host")` 获取，并用 `HostApiCapabilities` 标志位 + 空检查限制使用。

#### `IGeneticsHostApi`（`StardewGenetics.Host`）

| 成员 | 签名 | 前置条件/副作用/错误/限制 | 能力位 |
|---|---|---|---|
| ApiVersion | `string ApiVersion { get; }` | 返回 `0.3.0-alpha`；精确比较。 | — |
| GetStatus | `HostApiStatus GetStatus()` | 纯查询；返回 `HostApiStatus(ApiVersion, Capabilities, IsInitialized, IsSaveSessionAvailable, CanWrite, Role, RemoteWritesEnabled)`；`RemoteWritesEnabled` 始终 `false`。 | `SaveStatus` |
| RegisterStartup | `bool RegisterStartup(string ownerId, Action<IGeneticsRegistry> register)` | 必须在完成/冻结前；owner 为已安装模组 ID；重复 owner、窗口关闭或空回调返回 `false`；回调按 owner 排序执行一次；回调异常中止 Host 启动。 | `StartupRegistration` |
| GetQuery | `IGeneticsQuery? GetQuery()` | 初始化前或启动失败时为 `null`；只读。 | `Query` |
| GetResources | `IGeneticsResources? GetResources(string ownerId)` | 需已初始化 + 已安装 owner + 主机存档会话；否则/客机返回 null；按存档变化失效的只读作用域视图。 | `Resources` |
| GetMappings | `IReadOnlyList<SpeciesBinding>? GetMappings()` | 返回冻结目录绑定快照，初始化前为 null；包含物种绑定与旧载体绑定。 | `Definitions` |
| GetEvents | `IGeneticsEvents? GetEvents(string ownerId)` | 需已初始化 + 已安装 owner + 主机事件会话（存档已加载）；否则/客机为 null；存档关闭时失效。 | `EventSubscription` |
| SubmitOperation | `HostOperationResult SubmitOperation(HostOperationRequest request)` | `HostOperationRequest(string RequestId, HostOperationKind Kind, int SourceSlot, int TargetSlot = -1, int Quantity = 1)`；仅主机主玩家；始祖/拆分/合并见第 7.4 节；返回 `HostOperationResult(HostOperationStatus Status, string? ErrorCode = null)`；异常会冻结事务并返回 `RecoveryRequired`（`host.operation.failed`）。 | `HostOperations` |
| GetAuthorizedInventoryView | `HostAuthorizedInventoryView? GetAuthorizedInventoryView()` | 仅客机自有材料只读视图；非客机/未就绪/视图无效或过期时为 null。 | `AuthorizedInventoryView` |
| RequestAuthorizedInventoryViewRefresh | `bool RequestAuthorizedInventoryViewRefresh()` | 仅客机有界刷新请求；上下文未就绪/限流/不支持时返回 false。 | `AuthorizedInventoryView` |
| AuthorizedInventoryViewChanged | `event Action? AuthorizedInventoryViewChanged` | 客机视图变化/清空/过期通知；不持久化重放。 | `AuthorizedInventoryView` |
| RegistrationCompleted | `event Action? RegistrationCompleted` | 在注册、策略冻结、规则冻结与运行时初始化全部完成后触发一次；已触发不重放；隔离订阅者异常。 | `StartupRegistration` |
| SaveSessionChanged | `event Action<HostSaveSessionState>? SaveSessionChanged` | 状态变化 `Unavailable/Available/Saving/Saved/Frozen`；不重放；隔离订阅者异常；客机没有主机存档会话，只可能在清理/重置时收到 `Unavailable` 通知，不会收到主机 `Available`/`Saving`/`Saved` 会话。 | `SaveStatus` |

相关 DTO：上述 `HostApiStatus`、`HostOperationRequest`/`HostOperationResult`；`HostAuthorizedInventoryView(long CoreRevision, long PhysicalRevision, long ViewRevision, IReadOnlyList<HostAuthorizedMaterial> Materials)`；`HostAuthorizedMaterial(int Index, string MaterialId, int Quantity, string Fingerprint)`。

#### `IGeneticsHostEntityInspection`（`StardewGenetics.Host`）

| 成员 | 签名 | 说明 |
|---|---|---|
| InspectEntity | `HostMaterialEntityLookup InspectEntity(string ownerId, object? entity)` | 只读；需已安装 owner、Host 已初始化、主玩家、主屏幕、世界就绪、存档会话可用；接受真实 `StardewValley.Item` 或 `StardewValley.Crop`；校验绑定 SaveId/格式、材料存在性/状态（`core.active`/`core.stored`）、物品数量等于堆叠/受管数量、显式映射、植株位置/当前引用；返回 `HostMaterialEntityLookup(Status, MaterialId?, SpeciesId?, ObjectId?, Role?, EntityKind, TrackedMaterial? Material)`，其中 `Resolved == (Status == Available && Material != null && MaterialId 非空)`。不修改状态，不读取跨玩家数据。 |
| InspectionRevision | `long InspectionRevision => 0`（接口默认成员；`StartupApi` 实现） | 在材料提交/存档加载/关闭时递增；用于使缓存失效；`StartupApi` 异常时返回 0。 |

`HostMaterialLookupStatus`：`Available`、`UnsupportedEntity`、`Unbound`、`InvalidBinding`、`ForeignSave`、`MissingMaterial`、`InactiveMaterial`、`QuantityMismatch`、`MappingMismatch`、`Unauthorized`、`Unavailable`。

#### `IGeneticsHostMaterialEligibility`（`StardewGenetics.Host`）

| 成员 | 签名 | 说明 |
|---|---|---|
| QueryMaterialEligibility | `HostMaterialEligibility QueryMaterialEligibility(string ownerId, object? entity, HostMaterialUse use)` | Alpha R03-R1 只读统一材料资格查询；复用 Host 实体解析、冻结目录映射与既有育种/种质库/工程规则；`HostMaterialUse` 为 `BreedingNursery`/`BreedingParent`/`GeneBankDeposit`/`EngineeringExtraction`/`EngineeringGeneEditing`；返回 `HostMaterialEligibility(Status, Relevant, Eligible, ReasonCode, ProvenRoles, OperationRole, Lookup)`。不修改实体/库存/遗传状态/经验/事务，不签发授权；不暴露原始回执或事务日志；仅主玩家本地实体可查。 |
| QueryGeneBankMaterialEligibility | `HostMaterialEligibility QueryGeneBankMaterialEligibility(string ownerId, string recordId, HostMaterialUse use)` | 只读评估当前存档种质库记录对指定用途的相关性与资格；按提交代次缓存只读结果；记录缺失/非法/客机/未就绪安全拒绝。 |

`HostMaterialEligibility` 的 `ProvenRoles` 由显式映射与已提交收获来源证明共同确定（`seed`+`harvest` 兼用物品仅在存在有效收获证明时包含 `harvest`；拆分继承来源，合并要求全部贡献来源均已证明，缺失/循环/超界拒绝）；`ReasonCode` 为稳定原因码（`host.material.*`/`host.breeding.*`/`host.bank.*`/`host.engineering.*`），Base 仅映射为既有本地化显示键。能力位 `HostApiCapabilities.MaterialEligibility`。

#### `IGeneticsHostGeneBank`（`StardewGenetics.Host`）

| 成员 | 签名 | 前置条件/副作用/错误/限制 |
|---|---|---|
| GetGeneBank | `HostGeneBankSnapshot GetGeneBank(string ownerId)` | 只读；已安装 owner、已初始化、主机/主玩家、主屏/世界、存档会话可用；返回 `HostGeneBankSnapshot(HostGeneBankReadStatus Status, string? ErrorCode, long CoreRevision, long BankRevision, IReadOnlyList<HostGeneBankRecord>? Records)`；状态 `Available/Unavailable/Uninitialized/Unauthorized/Corrupt/InvalidRequest`；记录字段 `RecordId, MaterialId, Quantity, QualifiedItemId, DisplayName, Quality, HostGeneBankColor? Color, Protected, HostMaterialEntityLookup Lookup, bool IsCarrier`（`Color` 为 RGBA 字节，Alpha 默认 255；`IsCarrier` 为 init 属性默认 false）。无副作用。 |
| SubmitGeneBankOperation | `HostGeneBankOperationResult SubmitGeneBankOperation(string ownerId, HostGeneBankRequest? request)` | 仅主机主玩家/本地写入门禁；动作 `DepositInventory`、`WithdrawToInventory`、`MergeRecords`、`SetProtection`；请求字段 `RequestId, Action, ExpectedCoreRevision, ExpectedBankRevision, SourceSlot=-1, RecordId=null, TargetRecordId=null, TargetSlot=-1, Quantity=1, ExpectedMaterialId=null, ExpectedQuantity=0, ExpectedTargetMaterialId=null, ExpectedTargetQuantity=0, ProtectionValue=null, ConfirmationToken=null, ManualOperation=false`；结果 `HostGeneBankOperationResult(HostOperationStatus Status, string? ErrorCode, IReadOnlyList<string>? AffectedRecordIds, HostGeneBankConfirmationFlags Confirmations, string? ConfirmationToken, int TargetSlot=-1)`；同 `RequestId` + 规范化载荷在会话内幂等（`Reused`），不同载荷冲突；受保护手动取出/混合家系合并返回 `ConfirmationRequired` + 令牌；受保护合并拒绝；提交后不匹配/异常 => `RecoveryRequired`；无直接记录编辑。 |
| QueryGeneBankCarriers | `HostGeneBankCarrierQueryResult QueryGeneBankCarriers(string ownerId, HostGeneBankCarrierFilter? filter)` | 只读；仅主机/主玩家；筛选条件 `HostGeneBankCarrierFilter(HostEngineeringInfoVisibility Visibility = Full, string? SpeciesId = null, string? LocusId = null, string? AlleleId = null, string? DefinitionId = null)`；结果 `HostGeneBankCarrierQueryResult(HostGeneBankReadStatus Status, string? ErrorCode, long CoreRevision, long BankRevision, IReadOnlyList<HostGeneBankCarrierEntry>? Entries)`；条目 `HostGeneBankCarrierEntry(RecordId, MaterialId, Quantity, QualifiedItemId, Protected, Visibility, SpeciesId, DefinitionId?, ResourceId?, LocusId?, int? SourceCopyPosition?, AlleleId?, SourceMaterialId?, TraceId?, ExtractedAtClockId?, long? ExtractedAtTick?)`；可见性过滤见第 8.2 节；null/非法/隐藏字段筛选 => `InvalidRequest`；损坏/材料不匹配 => `Corrupt`。 |

`HostOperationStatus.ConfirmationRequired` 随 `ConfirmationToken` 与 `Confirmations` 标志（`ProtectedRecord`、`MixedLineage`）返回。`HostGeneBankConfirmationFlags` 为 `[Flags]`：`None = 0`、`ProtectedRecord = 1`、`MixedLineage = 2`。

#### `IGeneticsHostBreeding`（`StardewGenetics.Host`）

| 成员 | 签名 | 前置条件/副作用/错误/限制 |
|---|---|---|
| GetBreeding | `HostBreedingSnapshot GetBreeding(string ownerId)` | 只读；已安装 owner、已初始化、主机/主玩家、屏幕/世界、存档可用；返回 `HostBreedingSnapshot(HostBreedingReadStatus Status, string? ErrorCode, long CoreRevision, long BreedingRevision, long CurrentDay, IReadOnlyList<HostBreedingBatchView>? Batches)`；状态 `Available/Unavailable/Uninitialized/Unauthorized/Corrupt`；批次视图字段 `BatchId, Kind ("Self"/"Cross"), RuleId, SpeciesId, HostBreedingBatchStatus Status (InProgress/Ready/Claimed/Failed), SubmittedDay, ReadyDay, Attempts, OutputCount, Parents (HostBreedingParentView: Index, MaterialId, QualifiedItemId, DisplayName, Quality, Color, Lookup), AttemptResults (HostBreedingAttemptView: Index, Status, FusionStatus, Viable, Fertile, Ploidy, OutputMaterialId), Outputs (HostBreedingOutputView: Index, AttemptIndex, MaterialId, QualifiedItemId, DisplayName, Lookup)`。无副作用。 |
| SubmitBreedingOperation | `HostBreedingOperationResult SubmitBreedingOperation(string ownerId, HostBreedingRequest? request)` | 仅主机主玩家/本地写入门禁；动作 `Nursery`、`StartSelfBatch`、`StartCrossBatch`、`ClaimBatch`、`UprootPlant`；`HostBreedingRequest` 位置构造字段 `RequestId, Action, ExpectedCoreRevision, ExpectedBreedingRevision, SourceSlot=-1, SecondSlot=-1, Quantity=1, ExpectedSourceQuantity=0, ExpectedSecondQuantity=0, ExpectedMaterialId=null, ExpectedSecondMaterialId=null, ExpectedMoney=null, BatchId=null, LocationName=null, TileX=-1, TileY=-1, Pot=false, FeePerItem=0, DurationDays=1, TransplantReductionDays=1, RuleId=null`，另有 init 属性 `ExpectedGoldCost`、`ExpectedMaterialConsumption`、`ExpectedOutputQuantity`；结果 `HostBreedingOperationResult(HostOperationStatus Status, string? ErrorCode, string? BatchId, int CreatedCount, int OutputCount, int FailedCount, int MoneySpent, int TargetSlot, IReadOnlyList<string>? OutputMaterialIds)`；限制/错误见第 7.4 节与故障排查；相同请求 ID + 规范化载荷（含可选预期字段）在会话内幂等，不同载荷冲突；`RecoveryRequired` 冻结写入。 |

#### `IGeneticsHostGameplayPolicies` 与 `IGeneticsHostPolicyRegistry`（`StardewGenetics.Host`）

| 成员 | 签名 | 说明 |
|---|---|---|
| GetGameplayPolicies | `HostGameplayPolicySnapshot? GetGameplayPolicies(string ownerId)` | 需要已安装 owner；返回冻结快照 `HostGameplayPolicySnapshot(bool Frozen, IReadOnlyList<HostGameplayBaseRuleDefinition> BaseRules, IReadOnlyList<HostGameplayPolicyDefinition> Policies)` 及 init `EngineeringUnlocks` 列表；owner 未安装/空白时返回 null。只读；冻结前后均可读取（`Frozen` 报告状态）。 |
| RegisterGameplayPolicies | `bool RegisterGameplayPolicies(string ownerId, Action<IGeneticsHostPolicyRegistry> register)` | 仅 Host 冻结策略前的启动初始化窗口；要求 owner 合法且已安装；窗口关闭/回调异常返回 false；回调收到所有者作用域注册器；必须逐个检查 `HostGameplayPolicyRegistrationStatus`。 |
| PreviewGameplayOperation | `HostGameplayQuoteResult PreviewGameplayOperation(string ownerId, HostGameplayPreviewRequest? request)` | 主机主玩家、已初始化、屏幕/世界就绪、存档可用；请求 `HostGameplayPreviewRequest(HostGameplayOperationKind Operation, int SourceSlot, int SecondSlot = -1, int Quantity = 1, bool Cross = false)`；返回 `HostGameplayQuoteResult(HostGameplayQuoteStatus Status, string? ErrorCode, HostGameplayQuote? Quote, long CoreRevision, long BreedingRevision)`；状态 `Available/Unavailable/Unauthorized/Uninitialized/InvalidRequest/Blocked`；报价包含操作/数量/金币基础+最终+倍率/材料消耗基础+最终+倍率/产出基础+最终+倍率与 `Policies` 明细；无副作用；`ClonalProduction` 预览返回 `InvalidRequest` `host.gameplay_policy.invalid_context`；数量 1..100，来源槽/操作合法。 |
| RegisterBaseRule | `HostGameplayPolicyRegistrationStatus RegisterBaseRule(HostGameplayBaseRuleDefinition rule)` | `HostGameplayBaseRuleDefinition(string Id, HostGameplayPolicyKind Kind, HostGameplayPolicyScope Scope, int BaseValue, string Name, int Version = 1, string? Description = null)`；仅允许矩阵内操作/类别组合；基础金币 0..1,000,000，非金币单位 1..1000；无求值委托；ID 位于 owner 命名空间；总注册数 ≤128；冻结后返回 `Closed`。 |
| RegisterGoldFeePolicy / RegisterMaterialConsumptionPolicy / RegisterOutputQuantityPolicy | `HostGameplayPolicyRegistrationStatus RegisterGoldFeePolicy(HostGameplayPolicyDefinition policy, Func<HostGameplayPolicyContext, HostGameplayPolicyAdjustment> evaluate)`（其余类别方法签名形状相同） | `HostGameplayPolicyDefinition(string Id, HostGameplayPolicyKind Kind, HostGameplayPolicyScope Scope, string Name, int Version = 1, string? Description = null)`；Kind 必须与调用方法匹配；求值委托收到 `HostGameplayPolicyContext(PlayerId, SaveId, Operation, Quantity, SpeciesId?, MaterialId?, ItemId?, EquipmentId?, GameDay, TimeOfDay, Season?, Variant?, BaseConsumptionQuantity, BaseOutputQuantity, OutputItemId?)` 及 init `EffectiveModificationCount`；返回 `HostGameplayPolicyAdjustment(decimal Multiplier, bool Active = true, string? Note = null)`；生效倍率受范围/矩阵约束；未生效时必须为 1；冻结/关闭等状态返回对应注册状态。`HostGameplayPolicyScope(Operation, SpeciesId?, ItemId?, Variant?)` 校验非控制字符、去空白、≤256；`Variant` 用于人工繁殖模式（如 `"self"`/`"cross"`）。 |
| RegisterEngineeringUnlock | `HostGameplayPolicyRegistrationStatus RegisterEngineeringUnlock(HostEngineeringUnlockDefinition definition, Func<HostEngineeringUnlockContext, bool> evaluate)` | `HostEngineeringUnlockDefinition(Id, Scope（仅 Extraction/GeneEditing，Variant 为 null）, Name, Version = 1, Description?)`；`HostEngineeringUnlockContext(PlayerId, SaveId, Operation, SpeciesId?, MaterialId?, ItemId?, CarrierDefinitionId?, EquipmentId?, GameDay, TimeOfDay, Season?)`；求值异常 fail-closed（阻断）；ID 位于 owner 命名空间/唯一/总注册数 ≤128；冻结后 `Closed`。 |

相关类型：`HostGameplayOperationKind { Nursery, ArtificialHybridization, ClonalProduction, Extraction, GeneEditing }`；`HostGameplayPolicyKind { GoldFee, MaterialConsumption, OutputQuantity, ModificationSurcharge }`；注册状态 `{ Registered, Closed, Unauthorized, ForeignNamespace, InvalidOrDuplicate, LimitReached }`；报价状态 `{ Available, Unavailable, Unauthorized, Uninitialized, InvalidRequest, Blocked }`；`HostGameplayPolicyLine(PolicyId, OwnerId, Kind, Name, Description, Version, Multiplier, Active, Effective, Note)`；`HostGameplayQuote(Operation, Quantity, GoldBasePerUnit, GoldBaseCost, GoldCost, GoldMultiplier, MaterialConsumptionBase?, MaterialConsumption?, MaterialConsumptionMultiplier, OutputQuantityBase?, OutputQuantity?, OutputQuantityMultiplier, Policies)`。`ModificationSurcharge` 仅可在 GeneEditing 的 `RegisterBaseRule` 中使用，提供每个有效替换的附加费用基础值，不是普通调整策略。

#### `IGeneticsHostEngineering`（`StardewGenetics.Host`）

| 成员 | 签名 | 前置条件/副作用/错误/限制 |
|---|---|---|
| PreviewEngineering | `HostEngineeringPreviewResult PreviewEngineering(string ownerId, HostEngineeringRequest? request)` | 主机主玩家、已安装 owner、已初始化、世界/存档可用（预览需 `SessionUsable`，不要求完整写入门禁）；无副作用；返回 `HostEngineeringPreviewResult(Status, ErrorCode, Operation?, CoreRevision, SourceMaterialCost, BlankCarrierCost, LoadedCarrierCost, GoldBaseCost, ModificationSurcharge, GoldCost, GoldMultiplier, Policies?, TargetSlot?, Unlocked, FailedUnlocks?, ExpectedResult?, PlanToken?)` 及 init 属性 `PredictedPhenotype?`（`HostEngineeringPhenotypePrediction(Status, ReasonCode?, Effects?)`；`Status { Known, Unknown, Restricted }`，效应仅暴露 `EffectId`、前后 `HostEngineeringPhenotypeValue(NumericValue?, DiscreteValues?, Blocked)` 与 `Changed`）。`HostEngineeringPreviewStatus { Available, Unavailable, Unauthorized, Uninitialized, InvalidRequest, Blocked }`；预期结果按 `Visibility` 过滤（`HostEngineeringInfoVisibility { Full, NoChromosomeStructure, NoAlleleDetails, SpeciesOnly }`）；Full/NoChromosomeStructure 预测为 `Known`，NoAlleleDetails/SpeciesOnly 为 `Restricted`（无 Effects），提取为 `Unknown`（`extraction_requires_recipient`），评估不可用为 `Unknown`（`prediction_unavailable`）。仅代表确定性遗传表达，不保证随机/环境结果。阻断原因包括 `host.engineering.locked` + `FailedUnlocks`、`gold_insufficient`、`carrier_insufficient`、`blank_carrier_insufficient`、`no_output_space`、策略错误、Core 继承错误。 |
| ExecuteEngineering | `HostEngineeringOperationResult ExecuteEngineering(string ownerId, HostEngineeringRequest? request)` | 主机主玩家 + 写入门禁；重新规划/校验权威状态、修订、金币/预期费用、计划令牌、库存/容器；在单个联合事务中即时提交（无异步任务/队列/存储时间）；结果 `HostEngineeringOperationResult(Status, ErrorCode?, TransactionId?, ResultId?, ResultKind?, ResultSpeciesId?, ResultItemId?, TraceId?, GoldSpent, TargetSlot?, PlanToken?)`；`Status` 使用 `HostOperationStatus`（`Completed`、`Reused`、`Rejected`、`Unavailable`、`Uninitialized`、`Unauthorized`、`Unsupported`、`InvalidRequest`、`RecoveryRequired`）；相同 `RequestId` + 规范化指纹持久回执重放为 `Reused`；不同载荷 `host.request.conflict`；预期修订过期 `host.engineering.stale_revision`；费用/计划变化 `host.engineering.plan_changed`/`preview_stale`；容器/角色/容量/金币/解锁/策略错误见列表；异常/不匹配返回 `RecoveryRequired` 并冻结写入。 |
| QueryPlayerCarriers | `HostEngineeringCarrierQueryResult QueryPlayerCarriers(string ownerId, HostEngineeringCarrierFilter? filter)` | 只读查询当前主机玩家背包已装载载体投影；接口默认实现为旧实现方返回 `Unavailable`（`host.engineering.carrier_query.unsupported`）。要求已安装 owner、Host 已初始化、主机/主玩家、存档可用；状态 `HostEngineeringCarrierQueryStatus { Available, Unavailable, Uninitialized, Unauthorized, Corrupt, InvalidRequest }`；筛选 `HostEngineeringCarrierFilter(Visibility = Full, SpeciesId?, LocusId?, AlleleId?, DefinitionId?)`；条目 `HostEngineeringCarrierEntry(SlotIndex, Resolved, CarrierMaterialId?, Quantity, QualifiedItemId, Visibility, SpeciesId?, DefinitionId?, ResourceId?, LocusId?, int? SourceCopyPosition?, AlleleId?, SourceMaterialId?, TraceId?, ExtractedAtClockId?, long? ExtractedAtTick?)`；隐藏/非法筛选 => `InvalidRequest`（`host.engineering.filter_restricted`/`host.engineering.invalid_request`）；未解析条目无身份/载荷；无副作用或写入能力。 |

请求类型：`HostEngineeringSlotRef(string Container, string Slot = "")`——容器仅接受 `"player"`、`"gene-bank"` 或规范 `"chest:<location>:<x>,<y>"`；Slot 为背包/箱子数字索引（字符串）或种质库记录 ID；输出空 Slot 表示自动选择/新建记录。`HostEngineeringReplacement(string LocusId, int CopyPosition, HostEngineeringSlotRef Carrier)`；`HostEngineeringRequest(string RequestId, HostEngineeringOperation Operation, long ExpectedCoreRevision, HostEngineeringSlotRef Source, string Role, string? LocusId = null, int CopyPosition = -1, string? CarrierDefinitionId = null, IReadOnlyList<HostEngineeringReplacement>? Replacements = null, HostEngineeringSlotRef? BlankCarrier = null, HostEngineeringSlotRef? Output = null, HostEngineeringInfoVisibility Visibility = Full, int? ExpectedGoldCost = null, string? ExpectedPlanToken = null)`。`HostEngineeringOperation { Extraction, GeneEditing }`。Extraction 要求 `LocusId`、`CopyPosition >= 0`、`CarrierDefinitionId`，不得有 Replacements；`BlankCarrier` 可选（省略时依次在玩家、来源容器中自动查找空白载体；种质库中空白载体不允许）。GeneEditing 要求非空 `Replacements`，禁止 `LocusId`/`CopyPosition`/`CarrierDefinitionId`/`BlankCarrier`；目标角色必须可编辑；植株被拒绝（`PlantNotAllowed`）；输出可为 `"player"`/`"gene-bank"`/可访问普通箱；自动输出顺序为：先释放的来源/目标/载体/空白槽位，其次玩家背包，否则 `no_output_space`。可见性不改变执行结果或存储数据；隐藏预览字段为 null。

`HostEngineeringResultPreview(string Kind, string SpeciesId, int? Ploidy = null, string? DefinitionId = null, string? ResourceId = null, IReadOnlyList<HostEngineeringChangePreview>? Changes = null, string? LocusId = null, string? AlleleId = null)`；`HostEngineeringChangePreview(string LocusId, int CopyPosition, string BeforeAllele, string AfterAllele)`；`HostEngineeringPhenotypeValue(double? NumericValue, IReadOnlyList<string>? DiscreteValues, bool Blocked)`；`HostEngineeringPhenotypeEffect(string EffectId, HostEngineeringPhenotypeValue? Before, HostEngineeringPhenotypeValue? After, bool Changed)`；`HostEngineeringPhenotypePrediction(HostEngineeringPhenotypePredictionStatus Status, string? ReasonCode = null, IReadOnlyList<HostEngineeringPhenotypeEffect>? Effects = null)`；`HostEngineeringCarrierQueryResult(HostEngineeringCarrierQueryStatus Status, string? ErrorCode = null, long CoreRevision = 0, IReadOnlyList<HostEngineeringCarrierEntry>? Entries = null)`；`HostEngineeringUnlockDefinition(string Id, HostGameplayPolicyScope Scope, string Name, int Version = 1, string? Description = null)`；`HostEngineeringUnlockContext(long PlayerId, string SaveId, HostEngineeringOperation Operation, string? SpeciesId, string? MaterialId, string? ItemId, string? CarrierDefinitionId, string? EquipmentId, long GameDay, int TimeOfDay, string? Season)`。

#### 公共内容资产常量

`StardewGenetics.Host.GeneticsContentAsset.Name = "StardewGenetics.Host/GeneticsContent"`——SMAPI 最终资产名；类型为 `Dictionary<string, StardewGenetics.Core.Content.GeneticContentPack>`。

### 11.4 错误码与限制摘要

完整列表与说明见 [Host API](../StardewGenetics.Host/Docs/API.md) 与 [Docs/API.md](API.md)。常见稳定错误码：

| 领域 | 代表性错误码/状态 |
|---|---|
| 所有权/初始化/写入门禁 | `host.owner.unauthorized`、`host.api.uninitialized`、`host.save.unavailable`、`host.world.unavailable`、`host.main_player_required`、`host.transaction_gate_closed`、`host.write.unavailable`、`host.request.invalid`、`host.request.conflict`、`host.operation.failed`、`host.operation.unsupported`、`host.transaction.recovery_required` |
| Host 始祖/批次操作 | `host.founder.invalid_request`、`host.founder.unavailable`、`host.founder.already_bound`、`host.founder.not_eligible`、`host.inventory.invalid_request`、`host.inventory.unavailable`、`host.batch.rejected` |
| 种质资源库 | `host.bank.unavailable`、`host.bank.payload_invalid`、`host.bank.invariant_failed`、`host.bank.stale`、`host.bank.invalid_request`、`host.bank.filter_restricted`、`host.bank.source_changed`、`host.bank.target_changed`、`host.bank.record_missing`、`host.bank.record_changed`、`host.bank.unsupported_item`、`host.bank.invalid_quantity`、`host.bank.duplicate_record`、`host.bank.target_unavailable`、`host.bank.no_space`、`host.bank.merge_incompatible`、`host.bank.merge_overflow`、`host.bank.protected_merge_forbidden`、`host.bank.manual_operation_required`、`host.bank.confirmation_required`、`host.bank.confirmation_stale`、`host.bank.confirmation_unexpected`、`host.bank.plan_invalid`、`host.bank.transaction_rejected`、`host.bank.post_commit_mismatch`、`host.bank.inventory_unavailable`、`host.bank.corrupt` |
| 育种 | `host.breeding.unavailable`、`host.breeding.corrupt`、`host.breeding.invalid_request`、`host.breeding.stale`、`host.breeding.source_changed`、`host.breeding.unsupported_item`、`host.breeding.seedling_required`、`host.breeding.harvest_not_viable`、`host.breeding.insufficient_individuals`、`host.breeding.rule_missing`、`host.breeding.incompatible`、`host.breeding.incompatible_parents`、`host.breeding.parent_infertile`、`host.breeding.parent_not_viable`、`host.breeding.preview_changed`、`host.breeding.insufficient_resources`、`host.breeding.insufficient_money`、`host.breeding.invalid_quantity`、`host.breeding.no_space`、`host.breeding.crop_unavailable`、`host.breeding.too_far`、`host.breeding.crop_busy`、`host.breeding.crop_unsupported`、`host.breeding.unsupported_species`、`host.breeding.growth_too_early`、`host.breeding.crop_pollinated`、`host.breeding.template_mapping`、`host.breeding.plan_invalid`、`host.breeding.transaction_rejected`、`host.breeding.post_commit_mismatch` |
| 玩法策略 | `host.gameplay_policy.invalid_context`、`base_conflict`、`base_missing`、`policy_invalid`、`too_many_policies`、`overflow`、`remainder_capacity`、`corrupt`、`capacity`、`fee_mismatch`、`unlock_invalid`（均以 `host.gameplay_policy.` 为前缀） |
| 基因工程 | `host.engineering.invalid_request`、`invalid_state`、`inventory_invalid`、`source_changed`、`target_changed`、`role_invalid`、`carrier_changed`、`carrier_insufficient`、`blank_carrier_insufficient`、`invalid_stack_binding`、`container_unsupported`、`container_forbidden`、`container_unavailable`、`target_invalid`、`no_output_space`、`gold_insufficient`、`locked`、`policy_unavailable`、`plan_changed`、`preview_stale`、`stale_revision`、`transaction_rejected`、`internal`、`post_commit_mismatch`、`filter_restricted`、`carrier_unavailable`、`carrier_query.unsupported`（均以 `host.engineering.` 为前缀），以及 `host.request.conflict` |
| Core 继承工程 | `core.inheritance.invalid_request`、`rules_not_frozen`、`invalid_plan`、`stale_plan`、`missing_material`、`forged_material`、`invalid_material`、`inactive_material`、`unsupported_source`、`unsupported_target`、`source_role_not_allowed`、`target_role_not_allowed`、`plant_not_allowed`、`unknown_definition`、`missing_dependency`、`unknown_locus`、`invalid_selection`、`phase_unknown`、`structure_change_forbidden`、`unknown_allele`、`cross_species_forbidden`、`cross_species_allele_forbidden`、`carrier_not_material`、`material_not_carrier`、`missing_carrier`、`invalid_carrier`、`inactive_carrier`、`carrier_mismatch`、`carrier_insufficient`、`duplicate_target`、`no_change`、`duplicate_identity`、`duplicate_trace`、`duplicate_event`、`invalid_time`、`lineage_invalid`、`invalid_result`、`state_conflict`、`insufficient_material`（均以 `core.inheritance.` 为前缀） |
| Core 预测/合并/操作 | `core.prediction.unknown_rule`、`core.prediction.parent_infertile`、`core.prediction.incompatible_parents`；`core.merge.structure`、`core.merge.annotations`、`core.merge.lineage`、`core.merge.origin`、`core.merge.custom`、`core.merge.mixed_id`；`core.operation.unknown`、`core.operation.invalid_input`、`core.operation.invalid_output`、`core.operation.failed`；`core.recipe.unknown`、`core.recipe.invalid_inputs`、`core.recipe.insufficient_resources`、`core.recipe.output_count`、`core.recipe.invalid_output` |

---

## 12. 已知限制（Known Limitations）

### 12.1 开发者预览状态

- 当前为 **Framework Developer Preview**（发行版本 `1.0.0-alpha.4`；公共 API `0.3.0-alpha`）。API、DTO、枚举值、JSON 内容形状、存档/检查点形状、错误码与行为可能变化，不承诺长期兼容；B6.5 将 Core/Host/Base 版本统一为 `0.3.0-alpha`，属于源码级基线，不承诺与旧构建的二进制兼容。
- 公共 API 软冻结文档描述的是兼容意图，不是源码/二进制稳定承诺；外部自行实现 `IGeneticsRegistry`、`IGeneticsHostGeneBank` 或 `IGeneticsHostPolicyRegistry` 等接口的代码在未来新增成员时需要重新编译。请消费 Host 提供的实现，而不是自行实现 Host 接口。
- 现有文档可能包含历史声明；本指南与基线源码保持一致。旧文档与源码冲突时以源码为准。

### 12.2 多人联机

- 远端多人写入**尚未开放**：`RealRemoteWritesEnabled = false`；客机只读；不授予客机执行写入的授权；远端写入入口拒绝生产写入。完整多人联机尚未支持或未在真实机器上验证。
- 真实双人联机、分屏、客机同步、保存/重载收敛、重连与第三方兼容均未验证。Base 可选只读图鉴/种质库同步属于 Base 私有实现，不是 Host 公共 API。

### 12.3 实机验证状态

- 自动化测试、纯逻辑规划器、内存存储与隔离构建不等于实机验收。真实《星露谷物语》加载、Content Patcher 就绪/时序、StardewUI Continued 渲染/输入、Harmony 补丁交互、真实存档读回与崩溃窗口恢复、性能、长期存档及多人联机在基线记录中仍未验证。请将实机行为视为预览/未验证，并在游戏中自行测试你的模组。
- 已知具体玩法限制：受遗传管理的作物会被阻止原版巨型作物形成（临时安全门禁；完整巨型作物遗传尚未实现）；种子制造机特殊产出克隆/来源识别存在已知缺口；Host 仅执行 `growth_speed`/`flower_color` 两个内置效果，其他效应仅计算；Base 独立检测玩法延期；Base 真实 XP 结算关闭/未开放；Base 玩法平衡/功能并非最终版本。
- B6.5 工程范围限制：工程仍仅支持即时预览/执行（异步任务/队列/工程时钟/并行工作台槽位/耗时容量职业效果/档案页按 B6.2 决策暂缓）；提取保持单目标限制；工作台输出为容器级选择（自动/背包/种质库），不含普通箱或指定槽位 UI；`PredictedPhenotype` 只覆盖 Core 确定性表型表达，不保证随机突变或环境相关结果；`QueryPlayerCarriers` 为背包只读投影，未解析/陈旧/伪造载体保持未知或不可用，须由 Host 预览/执行校验。B6.5 真实游戏、UI 渲染/输入、存读档、双机联机、SpaceCore 实机职业、第三方加载与 B10 平衡仍未验证。

### 12.4 旧版本存档迁移状态

- **没有 0.8.x 兼容或迁移层。** 旧 `StardewGenetics/`（`UniqueID` 为 `StardewGenetics.Core`）为冻结参考；加载该 ID 的旧模组时 Host 会禁用自身。
- 当前 Core 存档格式（`CoreSaveSnapshot.Version = 1`）与事务检查点格式（`Version = 1`）使用可选增量字段（载体、工程溯源、扩展数据），缺失时保持旧 JSON 形状；但定义缺失/变化或未知/损坏数据会 fail-closed 并保留原始存档文本；不存在自动通用迁移框架或运行期热重载。第三方数据迁移由你自行负责。
- Base 的 `genetics-codex-v1` → `genetics-codex-v2` 迁移属于 Base 私有实现，与 Core/Host 存档无关；不要依赖 Base 键。

### 12.5 当前公共 API 不支持的容器与操作

- **容器：** Host 公共写 API 仅支持本地主机主玩家背包槽、Host 种质资源库、工程显式可访问普通箱（`chest:<location>:<x>,<y>`）、通过玩家背包与已加载地块/盆进行的育种亲本/产出流程，以及 Host 管理的生命周期路径。其他玩家库存、冰箱、主/迷你出货箱、商店、机器、祝尼魔箱、特殊/自动化容器、全局共享存储、游标槽及第三方自动化均未作为公共写容器开放，并在工程/种质库/载体转移白名单中被拒绝。
- **操作：** 没有供第三方任意修改物品/实体的通用公共 Host API；没有通用公共克隆设备生产、种植/收获/移除或机器产出创建操作；Host API 不暴露 Core 批次/事务会话；除已列内容类别外没有通用载体/配方自定义注册；无运行期注册/重载；无公共扩展数据写入 API；无异步工程任务/队列/时间 API（工程仅为即时同步预览/执行：Extraction/GeneEditing）；不支持结构/倍性工程（仅支持 Core 合法性下的等位基因提取与精准等位基因替换）；不允许直接编辑植株（`PlantNotAllowed`）；没有显式 `CrossSpeciesInheritanceRule` 不开放跨物种等位基因转移；没有显式 `CompatibleSpecies` 与兼容结构不开放跨物种有性繁殖；不提供第三方通用 Host 持久化/同步 API。
- **旧 `Carriers`/`Recipes`/`CarrierService`** 不是当前单等位基因工程模型；不得用其替代 `InheritanceCarrierDefinition`/`IGeneticsHostEngineering`。

### 12.6 内容与策略约束

- `GeneticContentPack` 不是冻结 JSON Schema；未知额外 JSON 属性与未来字段不构成兼容契约。整包错误 fail-closed；内容在启动时冻结；冻结后内容资产失效仅警告。第三方内容不能在他人命名空间注册定义，不能通过自己的回调绑定其他所有者的物种/载体，也不能重新定义内置生命周期/效应 ID。
- 玩法策略限于类型化倍率与解锁谓词；没有脚本引擎、不能直接修改状态、总注册数最多 128、范围有界且使用确定性 10^-12 余数（最多 256 条，非零余数永不自动逐出；容量溢出拒绝）。没有 Base 或自己注册的基础规则时，工程会因缺少基础费用被阻塞（`base_missing`），育种费用行为仅保留旧语义。
- Base 默认内容/策略为可选内容，不是强制框架规则；第三方代码不要假定已安装 Base，也不要依赖 Base ID、Base 配置字段或 Base UI 内部实现。

---

## 13. 故障排查（Troubleshooting）

| 症状/日志 | 可能原因 | 处理方式 |
|---|---|---|
| `GetApi<IGeneticsHostApi>("StardewGenetics.Host")` 返回 `null`；日志 "Host API is unavailable" | Host 模组缺失/被禁用、manifest 依赖缺失、Host 启动失败，或加载了旧 `StardewGenetics.Core` 模组 | 确认已安装 `StardewGenetics.Host/`，manifest 声明对 `StardewGenetics.Host` 的必需依赖，移除任何旧 `StardewGenetics.Core` 模组。检查 SMAPI 日志中的 `Legacy preview detected`、`Genetics host initialization failed`、`Content error` 或 Content Patcher 超时（`Genetics host initialization aborted: Content Patcher did not report ready...`）。修复/移除出错内容包或 CP 就绪问题；Host 被阻断时不要继续使用。 |
| 版本不匹配（`Host API version '...' does not match expected '0.3.0-alpha'`） | Host 构建版本错误，或模组检查了不同 API 版本 | 使 Host 分发与编译期 Core/Host 契约处于同一 `0.3.0-alpha` 基线；同时把 `api.ApiVersion` 与 `GetStatus().ApiVersion` 与 `GeneticsApiVersion.Current` 精确比较。不匹配后不要调用 API；更新模组或 Host。 |
| `Host API is missing required capabilities: ...` 或 `GetApi<IGeneticsHostEngineering>` 返回 `null` | Host 构建缺少可选能力位/接口，或未在转换前检查能力位 | 检查 `GetStatus().Capabilities` 标志位（`EntityInspection`、`GeneBank`、`Breeding`、`GameplayPolicies`、`Engineering`、`EngineeringCarrierProjection`、`EngineeringPhenotypePrediction`）并对 `GetApi<T>` 做空检查；降级/禁用对应功能。当前基线 `StartupApi` 实现全部六个接口并声明全部能力位，但其他/未来版本可能不同；B6.5 只读投影缺少能力位/方法或 `PredictedPhenotype` 为 null 时必须按未知/不支持处理，不得猜测。 |
| `RegisterStartup` 返回 `false` | Host 已完成初始化/冻结、同一 owner 重复注册、owner ID 未安装/与 manifest UniqueID 不符、回调为 null | 在 Host 首次完成前的 `GameLaunched` 调用 `RegisterStartup`（或 `status.IsInitialized == false` 时）；传入已安装的 `ModManifest.UniqueID`；仅注册一次。若 `status.IsInitialized` 已为 true，直接使用 `GetQuery()`。 |
| 注册返回 `ForeignNamespace` | 资源 ID 或必需目标（schema/species/carrier/species kernel）未以 `<ownerId>.` 开头；owner ID 为 `core`/`core.*` 或含非法字符 | 将所有 ID 改为 `<YourManifestUniqueID>.<名称>`，仅使用以点分隔的 `A-Za-z0-9_-` 段，并仅为你自己的物种/载体注册绑定/规则。 |
| 注册返回 `InvalidOrDuplicate`；内容错误 `OwnerId / Stage / Index / Code / ResourceId` | 重复 ID/键、缺失引用的 schema/物种/效应/等位基因/操作、模板/倍性/位点/副本地址非法、生命周期转换非法、稳定性门槛/能力/兼容重复、缺少 `genetics.json`/OwnerId 不匹配/FormatVersion!=1/Version 不可解析/依赖环 | 阅读每条内容错误日志并修复重复/缺失/非法定义；确保 `OwnerId == manifest UniqueID`、`FormatVersion = 1`、`Version` 合法、依赖存在且无环。不存在部分启动：内容有效前 Host 保持 fail-closed。 |
| 注册返回 `Closed`；"startup registration window is closed" | 在冻结/中止后或启动窗口外尝试注册 | 将注册移入 `RegisterStartup` 回调；不存在运行期注册/热重载。 |
| 注册回调执行后 Host 启动失败；SMAPI 日志显示启动期间异常 | `RegisterStartup` 回调抛出异常（或策略冻结失败） | 从回调逸出的异常会中止 Host 启动。请在回调内捕获异常、检查 `RegistrationStatus`/策略状态、记录失败并安全降级；不要抛出。 |
| `GetQuery()` 返回 `null` 或 `GetResources`/`GetEvents` 返回 `null` | Host 未初始化/启动失败；无存档；调用方为客机；owner 未安装；会话关闭 | 等待 `RegistrationCompleted`/`SaveSessionChanged(Available)`；由已加载存档的主机主玩家调用；检查 `GetStatus().IsInitialized` 与 `IsSaveSessionAvailable`；仅对已安装 `ownerId` 使用 `GetResources`/`GetEvents`。初始化后 `GetQuery()` 应可用（客机运行时初始化后也可用），但存档/资源/事件 API 仍限定主机/存档。 |
| `InspectEntity` 返回 `Unauthorized` / `Unavailable` / `Unbound` / `InvalidBinding` / `QuantityMismatch` / `MappingMismatch` | 客机或非主玩家；未初始化/世界未就绪/存档阻断；传入非 Item/Crop 对象；无绑定或绑定过期/损坏；物品数量与受管材料不一致；缺少显式映射 | 在主玩家、主屏幕、世界就绪、存档可用时调用；传入真实 `StardewValley.Item` 或 `Crop`；非 `Available` 一律视为只读拒绝；不要修改 ModData 或猜测映射；通过正规 Host 操作修正物品数量/内容映射。 |
| 事务返回 `Unavailable`/`Unauthorized`/`InvalidRequest` | 客机/非主玩家；存档保存中/冻结/不可用；世界/屏幕未就绪；请求/槽位/容器非法；owner 未安装 | 检查 `GetStatus()`、`SaveSessionChanged`、角色、请求字段/owner ID/容器白名单；等待写入门禁；不要从客机重试写入。 |
| `RecoveryRequired` / `host.transaction.recovery_required` / 存档冻结 | Host 事务不确定、恢复/证据不匹配、写入异常、保存暂存失败或存在未收敛远端事务 | 立即停止所有写入。Host 已冻结事务；不要删除/编辑 `StardewGenetics.Recovery` 或旧 `joint-recovery` 文件、检查点、modData 或存档文件。要求玩家备份存档并重新加载；检查 SMAPI 日志。仅在干净重载且会话/门禁有效后重试。 |
| 相同 `RequestId` 返回 `Rejected` `host.request.conflict` | 复用请求 ID 但规范化载荷变化（含预期字段/计划令牌/确认字段） | 为变更请求使用新的唯一 `RequestId`；仅对完全相同载荷的幂等重放保留同一 ID。 |
| `host.bank.stale` / `host.breeding.stale` / `host.breeding.preview_changed` / `host.engineering.plan_changed` / `preview_stale` / `stale_revision` / `source_changed` / `target_changed` / `record_changed` | Core/种质库/育种修订变化、来源槽/物品/记录变化、预览报价变化或预期费用/材料/产出变化 | 重新读取权威快照，重新预览，使用最新 `ExpectedCoreRevision`/`Expected*Revision`/预期字段/令牌和新 `RequestId` 重建请求。 |
| 种质库返回 `ConfirmationRequired` / `host.bank.confirmation_stale` / `manual_operation_required` / `protected_merge_forbidden` | 受保护记录需要显式手动取出 + 令牌；混合家系合并需要令牌；受保护记录不可合并；状态变化导致令牌失效 | 向玩家展示实际记录/数量确认；以 `ManualOperation = true` 与返回的 `ConfirmationToken` 重新提交同一意图。令牌过期则从新快照重新开始；不得跨操作或状态变化缓存/复用令牌。受保护合并不被允许。 |
| 工程被阻断：`host.gameplay_policy.base_missing`、`host.engineering.policy_unavailable`、`host.engineering.locked`、`gold_insufficient`、`carrier_insufficient`、`blank_carrier_insufficient`、`no_output_space`、`container_unsupported` / `container_forbidden` / `container_unavailable`、`role_invalid` | 未注册基础 GoldFee/ModificationSurcharge 规则（未安装 Base 时常见）、解锁规则返回 false、金币/材料/载体/空间不足、容器不在 player/gene-bank/可访问普通箱范围、角色不匹配，或目标为植株/不可编辑角色 | 在启动策略回调注册基础规则与可选解锁；提供空白/已装载载体与真实物品；使用允许容器；准备足够金币/空间；确保来源/目标角色映射与物种能力允许操作。任何变化后重新预览。 |
| 育种被拒：`seedling_required`、`unsupported_item`、`unsupported_species`、`rule_missing`、`incompatible_parents`、`parent_infertile`、`parent_not_viable`、`insufficient_individuals`、`insufficient_resources`、`insufficient_money`、`no_space`、`crop_unavailable`/`too_far`/`crop_busy`/`crop_pollinated`/`growth_too_early` | 缺少 `seedling`/匹配 `plant`/`seed` 映射或有性规则；土壤/角色/材料错误；无兼容/可育/存活亲本；堆叠数量不足（同槽杂交需 ≥2）；费用/资源/金币不足；容器/槽位已满；移栽目标不在当前已加载位置/1 格内/过早/占用/已授粉；策略预览不匹配 | 修复内容映射/规则，使用正确实验植株物品/槽位，满足亲本/堆叠/费用条件，重新读取快照并重新预览；移栽仅限当前场景玩家 1 格内、非占用/未授粉且生长足够的已加载盆/地块作物。 |
| 策略注册失败（`Closed`/`Unauthorized`/`ForeignNamespace`/`InvalidOrDuplicate`/`LimitReached`） | 冻结后注册、owner 未安装、ID 不在 `<ownerId>.`、操作/类别/范围/Variant 不支持、基础值/倍率/名称/描述越界、重复 ID、总注册数 >128 | 在 `RegisterStartup` 回调中注册；遵守操作/类别矩阵；修正 ID/范围；总数 ≤128；逐个检查状态（外层返回 `true` 仅表示回调未抛异常）。 |
| Host 因旧模组被禁用/旧存档无法加载 | 加载了旧 `StardewGenetics.Core` 模组；存档所需定义/规则缺失或变化；检查点/扩展载荷损坏 | 移除旧模组；恢复匹配的内容/模组版本，或让 Host 保留原存档并 fail-closed；不要编辑存档/检查点文件。使用备份并携带详细信息报告不兼容。若日志出现 legacy preview detected，Host 是刻意禁用自身。 |
| 构建时报 Stardew Valley/SMAPI 引用错误或缺少 SpaceCore | GamePath 未识别、缺少 ModBuildConfig 引用，或构建 Base 时本地没有 SpaceCore | 使用 ModBuildConfig `4.4.0`；自动检测失败时传 `-p:GamePath="<Stardew Valley 路径>"`；构建 Base 时将 `SpaceCorePath` 指向本地 SpaceCore 目录。第三方模组引用 Host/Core 使用 `Private=false`，除非必要不要构建 Base。 |

---

## 14. 反馈与贡献（Feedback and Contributions）

- **仓库：** <https://github.com/wrenlutherlee-dotcom/StardewGenetics>
- **预览基线分支：** `feature/core-extraction-opencode`（当前指南基线提交 `3e47ae6cbd97d7b276268ce3bb32c9d5100a06b8`）
- **反馈/缺陷报告：** 在 <https://github.com/wrenlutherlee-dotcom/StardewGenetics/issues> 提交 GitHub Issue，附上环境（游戏与 SMAPI 版本、Host/Base 版本、构建时 .NET SDK、已安装内容包、最小复现步骤及相关 SMAPI 日志行）。对于存档/恢复问题，不要在未脱敏的情况下上传私人存档；请提供错误码与日志。
- **贡献：** 向合适的开发分支提交 Pull Request（预览工作不要直接针对 `master`）。遵循仓库的 [AGENTS.md](../AGENTS.md)、[TESTING.md](TESTING.md) 与模块文档：
  - 保持 Core 独立于游戏/SMAPI/Host/Base/第三方框架。
  - 保持 Host 独立于 Base/SpaceCore，不复制遗传算法，不引入平行事务/恢复框架。
  - 尽可能保持公共契约兼容；记录 API/行为变更并补充 xUnit 测试；执行仓库的验证与 `git diff --check`。
  - 真实游戏、多人联机与保存/重载验证结论必须有实际证据；自动化测试不能替代实机验收。
- **现有权威文档：** [Docs/API.md](API.md)、[Docs/ARCHITECTURE.md](ARCHITECTURE.md)、[Docs/EXTENSIONS.md](EXTENSIONS.md)、[Docs/DATA_MODEL.md](DATA_MODEL.md)、[Docs/MULTIPLAYER.md](MULTIPLAYER.md)、[Docs/PERSISTENCE.md](PERSISTENCE.md)、[Docs/GENETICS.md](GENETICS.md)、[Docs/TESTING.md](TESTING.md)、[Core API](../StardewGenetics.Core/Docs/API.md)、[Core Modules](../StardewGenetics.Core/Docs/MODULES.md)、[Host API](../StardewGenetics.Host/Docs/API.md)、[Host Modules](../StardewGenetics.Host/Docs/MODULES.md)、[Base README](../StardewGenetics.Base/README.md)。
