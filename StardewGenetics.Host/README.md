# Development host / 开发宿主

Separate SMAPI 4 / .NET 6 project referencing the production core. Reuses the existing ModBuildConfig version. Unique development ID avoids replacing the preview manifest; startup refuses coexistence with the preview ID. Automatic deployment and zip creation are disabled. This first slice only initializes/freeze rules and observes host save lifecycle. No public API, content discovery, save writes, inventory edits or network actions are enabled. Build locally with Stardew Valley and SMAPI installed: `dotnet build StardewGenetics.Host/StardewGenetics.Host.csproj -c Release` from repository root. Existing CI does not compile this project. Do not distribute as a playable mod.

独立 SMAPI 4 / .NET 6 工程，引用生产核心，复用现有 ModBuildConfig 版本。开发 ID 不替换预览版，检测到预览版时禁用宿主。关闭自动部署和打包。首阶段仅初始化并冻结规则、观察主机存档生命周期，不开放 API、内容发现、存档写入、库存修改或网络操作。需安装游戏与 SMAPI 后本地构建；现有 CI 不编译本工程。不可作为可玩模组发布。
