# Host API

Host 是 Core 的 Stardew Valley / SMAPI 宿主适配层。跨层公共契约见仓库级 [API](../../Docs/API.md)。当前 Host API 版本为 `0.2.0-alpha`。

- **启动与注册**：加载受信任内容定义和宿主映射，创建 Core 运行时并冻结注册；内容入口包括 Host 自有 SMAPI 内容包 `genetics.json` 与 SMAPI 内容管线最终资产 `StardewGenetics.Host/GeneticsContent`（`Dictionary<string, GeneticContentPack>`，键为已安装所有者 ID；Base 通过 `AssetRequested` 提供 46 种原版常规作物正式官方内容，Content Patcher `EditData` 可修改同一资产，Host 以空字典 `AssetLoadPriority.Low` 兜底）；B1 起 `StartupApi.Complete` 在注册回调与冻结前通过 `HostEffectContracts` 注册 Host 内置游戏效果定义/执行契约/纯计划处理器（`StardewGenetics.Host.effect.growth_speed`、`flower_color`），不内置官方物种、性状数值或平衡；存在 Content Patcher 时先等待其公开 `IsConditionsApiReady` 状态（SMAPI `GetApi` 最小接口契约，不引用其程序集，超时 fail-closed）再读取最终资产、注册、冻结并发布 `RegistrationCompleted`；`RegisterStartup` 仅接受已安装模组所有者的启动回调，按所有者确定性排序执行，冻结后补注册拒绝且 `GetStatus().IsInitialized` 仅在规则冻结并发布查询后为真；冻结后遗传内容资产失效仅记录警告，不热更新或重复注册。
- **状态与权限**：`GetStatus()` 返回 API 版本、能力位、初始化状态、当前存档会话可用性、`CanWrite`、多人角色（Unknown/SinglePlayer/Host/Guest）及 `RemoteWritesEnabled`（保持 `false`）。未初始化/无存档/客机/只读环境下不授予写入；所有游戏实体入口约束在主线程、主屏与世界就绪。
- **查询与映射**：`GetQuery()` 提供 Core 只读查询（含能力/目录/预测/稳定性）；`GetResources(ownerId)` 为已安装所有者提供当前存档已提交材料的只读资源查询（材料、历史、家系、生命周期定义、扩展数据）；`GetMappings()` 返回已注册物种/物品角色映射快照。无存档或未授权返回 null。
- **存档会话**：按存档身份创建、恢复和关闭独立 Core 会话，管理保存门禁及恢复证据；`SaveSessionChanged` 通知存档会话进入 Available/Saving/Saved/Frozen/Unavailable 状态，不保证跨重启重放。
- **事件**：`GetEvents(ownerId)` 为已安装所有者返回当前存档事件订阅入口；仅投递成功提交事务的领域事件，订阅者异常不影响提交，不持久化、不提供跨读档重放，恢复/重放不自动触发实时通知。
- **材料绑定**：维护游戏 Item、Crop 与 Core 材料身份之间的版本化引用；遗传权威数据保存在 Core。
- **生命周期适配**：将原版种植、成熟、授粉、收获、再生、移除及库存变化转换为 Core 操作和宿主事务；主玩家事务成功提交后发布对应领域事件。B1-R1 起自然授粉由 Host 纯逻辑 `NaturalPollinationRuleSelector` 在物种已注册的自交/同物种异交授粉规则间按合法候选权重选择后复用既有 Core 传粉/受精凭证与事务；种植准备传入 Core `DevelopmentRules` 拒绝非存活种子（可存活但不育仍可种，拒绝在授权/扣种前发生）；不改公共 API 签名与联机权限。B1-R2 起 Host 在 `Crop.TryGrowGiantCrop` 前置按候选矩形内 Crop 遗传绑定实施临时巨型作物安全门禁：存在受管理 Crop 时阻止原版巨型化，未受管理候选保持原版机制，不修改遗传材料、核心规则、公共 API 或普通生命周期。
- **实体与库存**：观察物理容器、验证槽位和材料指纹、执行实体变更及补偿；内部事务执行器、恢复日志与可写存储不进入公共 API。
- **正式操作入口**：`SubmitOperation` 仅支持宿主当前能够验证并执行的受限操作：映射背包槽始祖登记、遗传材料堆叠拆分/合并。同存档内重复请求 ID 与相同内容返回 Reused，不同内容返回冲突拒绝；操作受初始化、存档可用性、多人角色与写入能力门禁约束，返回稳定 `HostOperationStatus` 与错误代码。未来育种设备/工程设备需先由 Host 实现权威事务再扩展操作类别，不提供空实现。
- **只读授权视图**：`GetAuthorizedInventoryView`（按 Core/Physical/View 修订返回所属玩家材料投影，未初始化/过期/无效返回 null）、`RequestAuthorizedInventoryViewRefresh` 与 `AuthorizedInventoryViewChanged`；这些入口不授予任何游戏写入或事务授权。
- **只读实体检查（B2 兼容性扩展）**：新增 `HostApiCapabilities.EntityInspection` 与独立公共接口 `IGeneticsHostEntityInspection`（`StartupApi` 同时实现），方法 `HostMaterialEntityLookup InspectEntity(string ownerId, object? entity)`：按已安装所有者/初始化状态校验，仅主玩家、主屏、世界就绪且当前存档会话可用时检查真实 `Item`/`Crop`；纯逻辑 `HostMaterialEntityLookupLogic` 校验绑定格式/存档身份、已提交材料存在与活动状态、数量一致及显式物种映射（不按物品类型猜测），真实 Crop 还核验已加载地块与当前作物引用；返回只读 `HostMaterialEntityLookup`（仅 `Available` 携带只读 `TrackedMaterial` 快照）。材料索引按 Core 提交代次缓存并在提交/保存加载/关闭时失效；客机/未授权/无效实体/异常返回 `Unauthorized`/`Unavailable`/`UnsupportedEntity` 等明确状态，不修改实体、库存、Core 或持久化文件，不触达跨玩家数据。`IGeneticsHostApi` 原方法签名与公共 API 版本 `0.2.0-alpha` 保持不变；Base 仅经此只读入口与自身可见性规则构建玩家悬停/详情，客机材料详情返回未授权并只读显示主机同步的共享图鉴。
- **多人权威**：由主机验证玩家请求、材料所有权、实体状态及提交结果，再同步授权视图；`RealRemoteWritesEnabled=false` 保持关闭，客机不获得写入授权。

Host 可以调用原版游戏 API，但不得重新实现遗传计算、表达或遗传兼容规则。Host 不负责官方玩法设计、经济平衡、NPC 任务及玩法 UI；官方默认遗传资源与玩法平衡归属 Base，Host 不反向依赖 Base，Base 为独立 SMAPI 模组并通过正式公共 API 使用 Core/Host。Base 可按自身玩法职责直接使用 SMAPI/游戏 API/Harmony 等已确认框架，但受保护游戏实体、遗传材料及联合状态修改必须经 Host 正式公共权威操作接口，不得绕过 Host 权威事务、材料身份、库存一致性、恢复及联机权限；B0.1–B0.3 已建立 Base 独立工程、官方内容资产框架与正式 `AssetRequested` 提供，并通过 `GameLaunched` 获取/校验 `IGeneticsHostApi`、调用 `RegisterStartup` 参与启动窗口、冻结后校验官方目录；B1 将资产替换为 46 种原版常规作物正式资源库（138 条繁殖规则，B1-R1 含同物种异交），已在 Base 使用 Host 内置效果契约与自然授粉规则选择；未调用遗传写操作，真实游戏加载与 Content Patcher 集成待验证；B0.3 起 Base 按授权接入 StardewUI Continued（Nexus Mods ID 43861）最小只读 UI/浏览器，但 Host/Core 不引用或依赖 StardewUI/SpaceCore/GMCM，也不随 Base 安装要求新增框架依赖。Host 启动及基础普通作物/自然授粉路径不依赖 Base；内容发现保留 Host 自有 SMAPI 内容包 `genetics.json`，并已实现正式最终资产 `StardewGenetics.Host/GeneticsContent` 的读取与 Content Patcher `EditData` 兼容（H53 自动化已验证，真实游戏/CP 加载待实机）。实体写入前必须验证会话、权限、精确实体引用、物理库存及事务意图。未绑定、损坏、跨存档或无法完整观察的实体不得被当作空槽或自动重建身份。未支持或证据不完整的入口必须安全拒绝。A7 完成候选 API 集中审查：确认 `GetStatus`/`GetQuery`/`GetResources`/`GetMappings`/`GetEvents`/`SubmitOperation` 权限与只读边界，保存加载失败关闭会话引用、`RecoveryRequired` 优先于普通拒绝并阻断后续写入；Host Release Build 0 警告/0 错误，冻结候选基线待用户综合实机验收确认。

接口签名与能力以当前源码为准。B2 只读实体检查扩展的权限、实体匹配、失效规则及 Base 使用边界见仓库级 [API](../../Docs/API.md) B2 节；事务、保存恢复和联机约束见 [PERSISTENCE](../../Docs/PERSISTENCE.md) 与 [MULTIPLAYER](../../Docs/MULTIPLAYER.md)。

## 扩展边界

未来实体、效果、容器、机器及扩展存档接口复用权威事务，不开放任意实体写入。当前公开 IGeneticsHostApi 的启动注册、只读查询/资源/映射、只读授权视图、事件订阅及受限宿主操作不等于完整写入 API；扩展见 [EXTENSIONS](../../Docs/EXTENSIONS.md)。
