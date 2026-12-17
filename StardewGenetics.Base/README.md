# Stardew Genetics Base

官方玩法层及独立 SMAPI 模组。当前处于 B0.1 运行基础阶段：只包含工程、manifest、ModEntry、Host 公共 API 接入与生命周期检查；不包含官方默认遗传资源、玩法持久化或具体玩法，也未接入 StardewUI Continued、SpaceCore、Content Patcher、GMCM 或 Automate。

- **依赖方向**：Base → Core 公共契约、Base → Host 公共契约、SMAPI。Host 与 Core 不依赖 Base；仅使用 Core 的调用方不需要安装 Host 或 Base。
- **SMAPI 依赖**：`manifest.json` 仅声明 `StardewGenetics.Host`（必需），不声明 Core Mod ID、第三方框架或更新键。
- **程序集分发**：Base 输出包含 `StardewGenetics.Base.dll`、`StardewGenetics.Base.deps.json` 与 `manifest.json`；项目引用 Host/Core 使用 `Private=false`，不复制 `StardewGenetics.Host.dll` 或 `StardewGenetics.Core.dll`，运行时复用 Host 模组已加载的 Core/Host 程序集，避免重复程序集与类型身份冲突。
- **初始化与生命周期**：`Entry` 仅订阅 `GameLaunched`、`SaveLoaded`、`ReturnedToTitle`；`GameLaunched` 通过 `IModRegistry.GetApi<IGeneticsHostApi>("StardewGenetics.Host")` 获取 Host 公共 API，校验 API 版本（当前 Alpha 采用与 `GeneticsApiVersion.Current` 精确匹配）与必需能力位；Host 初始化在首次更新 tick 完成，Base 等待 `RegistrationCompleted` 确认；`SaveLoaded` 仅在 Host 已初始化且存档会话可用时标记 Base 存档级基础就绪；`ReturnedToTitle` 释放该会话标记但不取消事件订阅。API 不可用、版本/能力不兼容或状态读取异常时记录错误并停止后续 Base 初始化，不修改 Host/Core 状态，不执行游戏实体或遗传材料写入。
- **构建**：`dotnet build StardewGenetics.Base/StardewGenetics.Base.csproj -c Release -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false`；独立测试 `dotnet test StardewGenetics.Base/Tests/StardewGenetics.Base.Tests.csproj -c Release -p:IncludeLegacyReference=false`。
- **验证状态**：B0.1 自动化验收候选已完成；真实游戏加载（无 Base、含 Base、缺少 Host、退出重进）尚未执行，必须在包含 Host 目录的本地环境验证。Base 涉及的第三方框架实际集成属于后续 B0 阶段，不代表已完成。

[架构](../Docs/ARCHITECTURE.md) · [需求](../Docs/REQUIREMENTS.md) · [测试与构建](../Docs/TESTING.md) · [公共 API](../Docs/API.md)
