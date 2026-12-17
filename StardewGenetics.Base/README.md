# Stardew Genetics Base

官方玩法层及独立 SMAPI 模组。当前处于 B0.2 遗传资源与内容框架自动化验收候选阶段：包含工程、manifest、ModEntry、Host 公共 API 接入与启动窗口参与、生命周期检查、最小官方遗传内容资产 `assets/genetics.json`、正式最终资产提供与冻结后目录校验、README 与独立测试；不包含完整官方默认遗传资源库、最终玩法平衡、玩法持久化或具体玩法，也未引入 StardewUI Continued、SpaceCore、Content Patcher、GMCM 或 Automate 依赖。

- **依赖方向**：Base → Core 公共契约、Base → Host 公共契约、SMAPI。Host 与 Core 不依赖 Base；仅使用 Core 的调用方不需要安装 Host 或 Base。
- **SMAPI 依赖**：`manifest.json` 仅声明 `StardewGenetics.Host`（必需），不声明 Core Mod ID、第三方框架或更新键；官方内容通过 SMAPI 正式内容管线提供，不强制要求 Content Patcher。
- **程序集分发**：Base 输出包含 `StardewGenetics.Base.dll`、`StardewGenetics.Base.deps.json`、`manifest.json` 与 `assets/genetics.json`；项目引用 Host/Core 使用 `Private=false`，不复制 `StardewGenetics.Host.dll` 或 `StardewGenetics.Core.dll`，运行时复用 Host 模组已加载的 Core/Host 程序集，避免重复程序集与类型身份冲突。
- **官方内容资产**：`assets/genetics.json` 使用现有 `GeneticContentPack` 格式，当前仅包含框架验证用最小官方样本（防风草、土豆及临时绑定/表达/发育/繁殖参数，非最终玩法平衡）；`BaseOfficialContent` 解析并校验所有者，`Entry` 订阅 `AssetRequested` 在 Host 请求 `StardewGenetics.Host/GeneticsContent` 时以 `AssetLoadPriority.Medium` 提供初始内容；领域校验、注册与冻结仍由 Host/Core 统一完成。
- **初始化与生命周期**：`GameLaunched` 通过 `IModRegistry.GetApi<IGeneticsHostApi>("StardewGenetics.Host")` 获取 Host 公共 API，校验 API 版本（当前 Alpha 精确匹配 `GeneticsApiVersion.Current`）与必需能力位，调用 `RegisterStartup` 参与冻结前启动窗口并等待 `RegistrationCompleted`；冻结后通过 `GetQuery().GetCatalog()` 校验官方内容。Host 在存在 Content Patcher 时等待其公开就绪信号后读取最终资产、注册并冻结。`SaveLoaded`/`SaveSessionChanged` 仅在 Host 已初始化且存档会话可用时标记 Base 存档级基础就绪；`ReturnedToTitle` 释放该会话标记但不取消事件订阅。API 不可用、版本/能力不兼容、启动注册失败或官方目录缺失时记录错误并停止后续 Base 初始化，不修改 Host/Core 状态，不执行游戏实体或遗传材料写入。
- **构建**：`dotnet build StardewGenetics.Base/StardewGenetics.Base.csproj -c Release -t:Rebuild -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false`；独立测试 `dotnet test StardewGenetics.Base/Tests/StardewGenetics.Base.Tests.csproj -c Release -p:IncludeLegacyReference=false`。
- **验证状态**：B0.2 自动化验收候选已完成（Production Tests 907/907、Base Tests 26/26、Core/Host/Base 与解决方案 Release Rebuild 0 警告/0 错误；测试工程保留 3 个既有 warning）；真实游戏加载（无 Base、含 Base、缺少 Host、退出重进）与真实 Content Patcher 最终资产验证尚未执行，必须在隔离本地环境验证。Base 涉及的 UI/技能/配置等其他第三方框架实际集成属于后续 B0 阶段，不代表已完成。

[架构](../Docs/ARCHITECTURE.md) · [需求](../Docs/REQUIREMENTS.md) · [测试与构建](../Docs/TESTING.md) · [公共 API](../Docs/API.md)
