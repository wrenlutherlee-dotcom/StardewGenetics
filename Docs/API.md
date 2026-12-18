# 公共 API（Alpha）

当前公共 API 版本为 `0.2.0-alpha`（`GeneticsApiVersion.Current` / Host API `ApiVersion`）。版本号只标识本轮候选契约，不等同于存档格式版本（`CoreSaveSnapshot.Version=1`、`TransactionCheckpoint.Version=1`）或遗传规则指纹（`sg-effective-v2:...`）。A6 完成候选公共契约收敛，A7 完成集中审查与最终收敛，保持 `0.2.0-alpha` 并建立 Core/Host 冻结候选基线；正式冻结与长期兼容承诺须经用户综合实机验收确认。

IStardewGeneticsApi 包含五组能力：
- Genetics：IGeneticsQuery 提供材料校验、结构合法性、发育评估、位点表达、表型计算、遗传等价、能力/定义目录、亲本兼容性、显式随机模拟、纯繁殖概率预测与独立稳定性门槛查询；所有返回集合为只读快照，不暴露可变组合根。
- Registry：IGeneticsRegistry 仅启动注册，所有者命名空间加点号前缀，core 保留。注册范围含结构、物种、映射、繁殖/发育、突变及稳定性门槛、互作、性状/剂量/效应、载体、配方，以及扩展生命周期状态/转换和物种特定遗传策略；重复、缺失引用、非法定义或冻结后注册均拒绝。缺失标识/目标等无效定义统一返回 `InvalidOrDuplicate` 而非抛出空引用异常；跨所有者命名空间返回 `ForeignNamespace`。物种策略须在冻结前注册。内容及本地化分离稳定标识与展示文字；注册内容错误附带所有者、阶段、索引、错误码及可用时的资源标识。
- Operations：IGeneticsOperations 日志化工程及生殖计算，可选批次能力；计算写计算日志，不等于纯预览、交付、扣料、提交游戏实体或持久化授权。请求 ID 按所有者隔离，相同指纹重试复用结果，不同指纹冲突。
- Resources：IGeneticsResources 提供已登记材料不可变快照、材料生命周期历史、遗传变化历史、生命周期状态/转换定义、家系节点、祖先及所有者扩展数据；祖先逐节点授权，任一拒绝则拒绝查询。引用标识符亦纳入权限策略；A7 补齐遗传变化历史的供体材料与前后记录家系引用授权检查。
- Events：按准确事件类型过滤，投递时检查授权；仅投递已提交事务事件，订阅者异常不影响已提交事务。Core 领域事件与可靠游标投递仍为可复用能力；Host 公共事件通知为当前存档内存订阅，不持久化、不保证跨读档/重启重放；恢复过程中的历史重放不自动触发实时通知。

## 查询与纯预测

- `IGeneticsQuery.Capabilities` 返回 API 版本、能力位、规则冻结状态及有效规则指纹（仅冻结后可用）。
- `GetCatalog()` 返回已注册结构、物种、映射、繁殖/发育、突变/稳定性门槛、互作、性状/剂量/效应、载体、操作签名、配方、权限、内置材料角色、物种策略描述符及生命周期定义快照。
- B1 起 Host 在 `StartupApi.Complete` 的冻结前阶段注册两个内置游戏效果契约（`StardewGenetics.Host.effect.growth_speed` 数值初速乘数、`StardewGenetics.Host.effect.flower_color` 离散 RGB 花色）及纯计划处理器；内容包可在 `TraitRule.EffectId` 引用这些效果 ID（Base 官方资源使用它们，第三方内容可同样复用），Host 仅负责游戏效果适配契约/意图计划，不内置官方物种、性状数值或平衡。该实现不修改 `IGeneticsHostApi`/Core 公共方法签名或版本 `0.2.0-alpha`；其他效果定义由内容包声明并仅参与 Core 表型计算，等待后续 Host/Base 玩法接入执行。B1-R1 的自然授粉沿用现有 `SelfFertilization`/`CrossFertilization` 规则契约，由 Host 纯选择器在规则间选择（不改 Core 授粉/受精 API、凭证或恢复）；Core `PlantingPreparation` 构造函数现要求传入已注册 `DevelopmentRules` 并在候选事务中复用发育评估拒绝非存活种子，不改变 `IGenetics*` 公共方法签名、遗传规则或版本。B1-R2 仅为 Host 内部 Harmony 巨型作物形成门禁（`SmapiGiantCropHook`/`HostGiantCropGate`，不改变公共 API、核心规则或存档格式），受遗传管理的候选 Crop 阻止原版巨型化，未受管理候选保持原版行为。
- `AssessStructure`、`EvaluateExpression` 复用不可变输入；`EvaluatePhenotype` 保持个体材料要求。
- `CheckReproduction` 区分亲本兼容性、传递方式要求（`TransferRequired`）与不育阻断；不消耗随机状态。
- `SimulateReproduction` 必须由调用方提供显式 `Random`，模拟已确认传递后的遗传结果；不读写计算日志、存档或正式材料身份，不改变亲本。
- `PredictReproduction` 为纯概率预测：在单配子、无重组/非整倍体/丢失、无随机发育失败/触发式突变、无自定义物种策略且组合数不超上限时精确枚举配子组合（支持自交、同物种杂交、不同合法倍性、奇数倍确定性分离方向及无性克隆预览）；结果条目按遗传等价归并并给出概率，概率质量之和为 1。含未支持随机规则返回 `Unsupported` 及稳定限制代码，未知规则返回 `Unsupported` 与 `core.prediction.unknown_rule`；组合数超限返回 `LimitExceeded` 与总组合数，不返回截断或伪造的概率分布。空配子沿用既有 `NoGamete`/`EmptyOffspring` 失败语义，不新增状态码。`maxCombinations` 默认 `GeneticsApiVersion.DefaultMaxPredictionCombinations`（4096），上限 100000。
- `EvaluateStability` 复用 `MutationService.TryEvaluateStabilityChance`，返回规则是否配置及稳定性门槛概率；不消耗随机状态或写日志。
- 困难/硬核模式等信息展示限制由 Base 决定，不在 Core 查询层实现 UI 难度限制。

## 领域操作与事务边界

- 纯规则计算：`IGeneticsQuery`（含预测/模拟/稳定性/兼容性），不创建正式记录、不消耗生产随机、不写日志。
- 日志化计算：`IGeneticsOperations.CalculateEngineering` / `CalculateReproduction`，写计算日志并受请求指纹、修订与授权约束；`ExecuteBatch` 仅在可信宿主提供批次能力时提交拆分/合并/消耗；不能代替游戏实体交付或扣料。
- 领域操作准备：Core 公共准备服务与契约（`InitialMaterialFactory` 始祖构建、`PollinationService`/`PollinationPreparation`/`PollinationFertilizationPreparation`、`ReproductionPipeline`/`OffspringRegistration`、`MutationService`/工程操作、`LifecycleService`、`ClonalProductionPreparation`/`BatchJointPreparation`/`HarvestPreparation`/`MaterialDestructionPreparation` 等）在隔离候选中准备材料、批次、家系与库存计划，只供可信 Host 使用。
- 正式领域状态提交与游戏实体事务：由 Host `HostJointTransactionExecutor` 及既有联合事务/恢复协议完成；Host 公共 `IGeneticsHostApi.SubmitOperation` 仅暴露宿主验证并执行的受限操作（当前：映射背包始祖登记、遗传材料堆叠拆分/合并），返回稳定状态及错误代码；不暴露内部事务执行器、恢复日志、可写存储或原始状态修改接口。Base 与第三方扩展不得直接修改 Core 状态或绕过 Host 事务；Base 为独立 SMAPI 模组并通过正式公共 API 使用 Core/Host，第三方模组可不安装 Base 直接使用 Core/Host 公共能力。
- 持久化及恢复：由 Host 检查点、联合日志和保存冻结门禁负责；扩展数据/规则变更与存档兼容边界见 PERSISTENCE.md、EXTENSIONS.md。
- 多人联机权限：Host `GetStatus()` 返回初始化、存档会话、`Role`（Unknown/SinglePlayer/Host/Guest）、`CanWrite` 与 `RemoteWritesEnabled`（保持 `false`）；客机操作请求被拒绝为 `Unauthorized`，只读授权视图不授予写入。

## 会话

可信 Host 创建 GeneticsCore，认证所有者并分配不重叠命名空间，发放 RegistrationSession，加载声明式内容和受支持处理器，关闭注册并冻结规则。注册会话不是安全沙箱。运行期 Registry 关闭。每存档创建 GeneticsApiSession 及独立事件分发器，认证后发放 ForOwner(owner)，串行调用；替换存档重建会话。关闭撤销存档级操作、资源及订阅，纯遗传查询仍可用。

Host 通过 `IGeneticsHostApi` 提供 API 获取入口：`GetStatus`、`RegisterStartup`、`GetQuery`、`GetResources`、`GetMappings`、`GetEvents`、`SubmitOperation`，以及既有只读授权视图/刷新/变化通知和 `RegistrationCompleted`、`SaveSessionChanged` 生命周期通知；这些入口供 Base 及第三方扩展使用，Host 不反向依赖 Base，第三方无需安装 Base 即可使用 Core/Host 公共能力。Host API 须在主线程/主屏/世界就绪条件下访问游戏实体；主玩家获得只读资源与事件入口，客机保持只读授权视图。事件通知仅在成功提交后发布，订阅者异常隔离，不代表持久化或跨重连保证。Base 独立 SMAPI 模组已在 B0.1–B0.3 建立最小运行基础、官方遗传内容资产框架及 StardewUI Continued 最小只读 UI，并在 B1 将 `assets/genetics.json` 替换为 46 种原版常规作物正式遗传资源库（3 套结构规范、九大类性状、229 条游戏映射、138 条繁殖规则、草莓四倍体/葡萄三倍体进阶作物与初版遗传平衡配置；B1-R1 增加同物种异交规则与自然授粉规则选择、非存活种植门禁；B1-R2 增加 Host 巨型作物临时安全门禁（受管理候选阻止原版巨型化，未管理候选保持原版，完整巨型作物遗传支持留待未来独立拓展）；自动化候选，真实游戏/Content Patcher/StardewUI Continued 加载及效果待 B10 集中验证）：`Entry` 通过 `AssetRequested` 提供正式最终资产 `StardewGenetics.Host/GeneticsContent`（公共常量 `StardewGenetics.Host.GeneticsContentAsset.Name`，类型 `Dictionary<string, GeneticContentPack>`）的 `StardewGenetics.Base` 初始内容；`GameLaunched` 通过 `IModRegistry.GetApi<IGeneticsHostApi>("StardewGenetics.Host")` 获取 API，按 `GeneticsApiVersion.Current` 精确匹配 Alpha 版本并检查现有能力位，调用 `RegisterStartup` 参与冻结前启动窗口并等待 `RegistrationCompleted`，随后通过 `GetQuery().GetCatalog()` 校验官方目录；存档会话状态单独跟踪。Host 在存在 Content Patcher 时通过 SMAPI `GetApi` 代理读取最小公开接口契约 `IContentPatcherAPI.IsConditionsApiReady`，未就绪、API 暂不可用或读取失败时在有界等待内重试，超时安全拒绝且不冻结未经确认的最终资产；无 Content Patcher 时直接继续。启动时先按所有者执行注册回调并冻结规则，再完成 Host 运行时初始化（运行时指纹与游戏补丁安装）；只有全部成功后才发布查询并将 `IsInitialized` 置为真、发布一次 `RegistrationCompleted`，冻结后运行时初始化或补丁安装失败会清理状态、回滚已安装补丁且不留下虚假就绪或完成通知。`GetStatus().IsInitialized` 表示 Host 运行时就绪而非仅规则冻结。B0.3 的最小只读遗传资源浏览器（`sg-genetics-browser`）仅调用 `IGeneticsHostApi.GetQuery().GetCatalog()` 读取冻结快照，不调用受限操作、不修改材料/库存/遗传状态，不改变上述既有 API 契约；浏览器菜单控制器按 SMAPI 屏幕隔离，不跨屏幕关闭或阻止菜单；B2 起该浏览器改为默认关闭（`EnableDeveloperDiagnostics=false`）的开发诊断入口，不与正式玩家图鉴混用。B2 Base 已实现正式玩家图鉴/材料详情/悬停摘要、四档科研难度可见性基础、本地偏好/官方 JSON/存档状态三类配置、SMAPI 存档数据图鉴持久化与主机权威只读客机快照（B2 历史为 `genetics-codex-v1`；B5.1 起迁移至 `genetics-codex-v2`，旧键保留为只读迁移源）；不调用 `SubmitOperation` 或 `IGeneticsOperations`，不写受保护游戏实体/遗传材料；Host 仅新增只读 `IGeneticsHostEntityInspection` 兼容扩展（见上文 B2 节）。

## 权威提交

Host 提供已提交计算服务、已提交资源读取器、材料授权、操作/资源/事件策略及可选批次能力。AuthoritativeMaterialAuthorization 比较完整登记记录并委托所有权判断。Host 核验真实资源、调用量及库存，使用可信事务计划。ScopedFulfillmentSession 仅可信宿主使用；不得公开任意解析器、事务回调、原始运行时或候选状态。运行时修订号包含代码组件版本及规则/内容指纹。有效规则指纹在配置稳定性门槛、扩展生命周期定义或物种策略时纳入对应声明/描述符，未配置时保持既有指纹格式。

```csharp
var errors = api.Genetics.Validate(record);
if (errors.Count == 0)
{
    var effects = api.Genetics.EvaluatePhenotype(record);
    var prediction = api.Genetics.PredictReproduction(ruleId, first, second);
    var stability = api.Genetics.EvaluateStability(record, "mature");
    var result = api.Operations.CalculateEngineering(
        "request-001", new OperationRequest(BasicOperations.Copy, new[] { record }));
}
```

## B0.4 玩法能力差距核查（评估项，不构成新 API 承诺）

B0.4 确认 Base 初版玩法需求（见 BASE_DESIGN.md）后，对现有公共 API 与 Core/Host 自有能力做了只读核查。以下为**待后续阶段专项评估的能力缺口**，本轮不修改公共 API、不虚构接口、不提前扩展 Core/Host：

- **Host 受限操作覆盖不足**：`IGeneticsHostApi.SubmitOperation` 当前仅公开 `RegisterInventoryFounder`、`SplitInventoryMaterial`、`MergeInventoryMaterial` 三类 `HostOperationKind`。初版玩法还涉及受保护遗传材料与联合状态变更，包括但不限于：种质资源库存入/取出与批量转移、传统育种工作台人工自交/杂交/批量选育产生种子或子代、遗传工程配子提取/编辑/组合/配子培育、控制台/设备保留实验植株、与 Base 玩法记录联动的材料消耗/生成以及加工/制作相关材料结算。它们必须在对应阶段（B3/B4/B6/B7 等）按 Host 权威事务模型专项评估后以兼容方式扩展公共操作或将已有正式入口纳入 Base 可用范围，不能由 Base 直接修改受保护实体、Core 状态或绕过 Host。B3 已按该模型新增独立 `IGeneticsHostGeneBank` 受限接口（见 B3 节），其余操作仍待 B4/B6/B7 等阶段评估。
- **材料身份与事件可见性**：Base 需要将物品实例/槽位与 Host/Core 正式材料 ID、家系/世代及提交结果关联（用于种质库、检测知识、家系、品种登记和委托验收）。当前公共 API 提供 `GetResources(ownerId)` 按材料 ID 查询、`GetEvents` 已提交事件及只读授权视图，但未提供通用的运行时物品↔材料映射/列举入口；需在具体玩法阶段评估是否通过新受限查询/事件/操作结果返回稳定的必要标识，且仍遵守信息可见性与所有者授权。
- **种质资源库与新设备/存储**：Host 当前权威库存/持久地址覆盖玩家背包、容器、机器输出、花盆及祝尼魔箱等既有入口；B3 已采用 Host Core 检查点扩展记录与联合库存虚拟槽方案并新增 `IGeneticsHostGeneBank` 受限操作（详见 B3 节），不建立 Base 独立遗传库存副本或通用新设备存储框架；后续设备/存储需求按真实玩法评估复用既有事务/恢复边界。
- **子代预测**：`IGeneticsQuery.PredictReproduction` 仅在受限规则下做精确枚举（无随机发育失败/触发式突变、无自定义物种策略、无重组/异常倍性/丢失等条件；默认组合上限 4096，上限 100000），不支持时返回 `Unsupported`/`LimitExceeded` 而非近似分布。初版要求的连锁/染色体分析、倍性预测、成活/育性预测、目标性状组合概率与降级展示需在 B2/B4 评估如何基于现有查询组合、由 Base 组织受控预览、还是在 Core 冻结前提下按真实玩法需要专项扩展核心能力；不得在 Base 侧复制另一套遗传算法。
- **遗传工程与承载物**：Core 已具备工程操作注册、染色体/等位基因编辑、片段分离、诱导、复制、来源限制转换、承载物服务（`CarrierService`/`GeneticCarrier`，承载定义含 `MaxPloidy`/允许材料类型）及操作配方契约；公共 `IGeneticsOperations.CalculateEngineering`/`CalculateReproduction`/`ExecuteBatch` 为日志化计算/批次契约，不等于实际材料扣料或游戏实体交付。旧版“基因承载物耗材、空万能配子、原初配子”等概念与当前 Core 承载物/工程契约并非一一对应，须在 B6 前逐项对齐语义并评估 Host 权威执行入口，不简化为直接编辑完整作物基因型。
- **知识获取/检测基础/持久化**：Core/Host 提供只读资源/家系/遗传变化查询与事件；B5.2-R 通过既有 `IGeneticsHostApi.GetEvents(ownerId)` 只读事件订阅与 `GetResources(ownerId)` 材料解析接入正常玩法知识获取（不新增公共 API/检测费用事务/存档字段），Base 可保存自身玩法知识、既有检测基础记录、品种登记、偏好发现等数据；材料掌握结论与遗传身份绑定正式材料 ID/规范化结构，等价无性继承/有性不继承、农场共享与个人贡献结算边界保持。独立遗传检测玩法延期，不再作为当前版本交付要求；Host 未提供通用 Base 持久化/扩展数据写入 API，不建设通用框架。
- **加工与游戏效果**：Base 可直接使用原版游戏 API/Harmony 负责自身玩法效果（品鉴、加工价值、NPC 偏好、经济等），但涉及遗传材料消耗、加工设备输入输出、种子制造机/存储实体等受保护路径须与 Host 现有补丁明确职责边界并通过 Host 权威入口，避免重复接管或绕过事务/保存门禁；加工产品不继承遗传身份，不纳入可繁殖遗传材料体系。
- **技能与第三方 UI/内容框架**：SpaceCore 已于 B5.1-R2 在 Base 层真实接入科研技能/职业（`spacechase0.SpaceCore` 最低 1.28.4，仅 Base 声明必需依赖与编译期引用；Core/Host 与公共 API 不依赖），StardewUI Continued 正式界面与 Content Patcher 扩展按各玩法阶段实施；它们不进入 Core/Host 公共 API。现有 `GeneticsContentAsset` 最终资产契约可供 Base 与第三方内容使用。

## B2 只读实体检查兼容性扩展（保持 `0.2.0-alpha`）

- **必要性与范围**：B2 需要从真实游戏 Item/Crop 安全解析对应已提交遗传材料以展示悬停/详情并触发自动发现；既有 `IGeneticsHostApi` 仅提供按所有者/材料 ID 的 `GetResources` 与只读授权视图，若由 Base 直接读取 Host ModData/存档会绕过实体匹配与权限规则。因此在 Host 增加最小只读公共接口 `IGeneticsHostEntityInspection`（实现于 `StartupApi`），新增能力位 `HostApiCapabilities.EntityInspection`，不修改既有 `IGeneticsHostApi` 方法签名、不新增写入/事务/持久化入口、不改变 `RealRemoteWritesEnabled=false` 与 API 版本。
- **接口**：`HostMaterialEntityLookup InspectEntity(string ownerId, object? entity)`，`entity` 为由 Host 适配层识别的真实游戏物品（`StardewValley.Item`）或植株（`StardewValley.Crop`）；其他对象返回 `UnsupportedEntity`。返回 `HostMaterialEntityLookup`（状态、可选材料 ID/物种 ID/对象 ID/角色/实体类别及仅 `Available` 携带的只读 `TrackedMaterial` 快照）。
- **查询权限与失效规则**：调用方必须是已安装模组所有者 ID（由 Host `ModRegistry` 校验）且 Host 已初始化；Host 仅主玩家/主屏/世界就绪/存档会话可用时执行（客机返回 `Unauthorized`，未就绪返回 `Unavailable`）。实体匹配校验绑定格式/存档身份、材料存在与活动状态（`core.active`/`core.stored`）、数量与物品堆叠一致、物种/角色显式映射及植株存活/加载位置归属；不按物品类型猜测身份。只读材料索引按 Core 提交代次缓存（提交或保存加载/关闭时失效），不修改实体、Core 或持久化文件；任何异常/非法输入安全返回不可用/无效状态。
- **Base 使用边界**：Base `CodexRuntime` 仅通过该接口与既有只读查询获取材料，经 Base 内部 `GeneticsVisibility` 按存档科研难度过滤后构建悬停/详情/图鉴；普通无绑定物品返回 `Unbound` 并保持原版提示不变；Guest 无法通过该接口读取主机材料，仅可读主机同步的共享图鉴快照（Base 侧 SMAPI 消息协议，不改变公共 API）。真实游戏实体匹配与钩子兼容仍待 B10 实机验证；自动化覆盖纯逻辑状态矩阵与 `StartupApi` 权限/失败安全。

## B3 种质资源库兼容扩展（保持 `0.2.0-alpha`）

- **必要性与范围**：B3 需要将合法遗传材料安全存入/取出/合并/保护并保留原版属性，同时保证 Host 对材料身份、库存一致性、事务、持久化恢复与联机权限的权威。新增兼容能力位 `HostApiCapabilities.GeneBank` 与独立公共接口 `IGeneticsHostGeneBank`（由 `StartupApi` 实现），不修改 `IGeneticsHostApi` 既有方法签名、不改变公共 API 版本 `0.2.0-alpha` 或 `RealRemoteWritesEnabled=false`。
- **只读快照**：`HostGeneBankSnapshot GetGeneBank(string ownerId)` 仅对已安装所有者、Host 已初始化、主玩家、主屏世界与当前存档会话可用时返回 `Available`（`CoreRevision`、`BankRevision`、只读 `HostGeneBankRecord` 列表：稳定记录/材料 ID、数量、QualifiedItemId、显示名、品质、可选 RGBA 花色（`HostGeneBankColor(Red,Green,Blue,Alpha=255)`）、共享保护标记及只读 `HostMaterialEntityLookup` 材料快照）；未授权/客机/未初始化/无存档/损坏返回明确 `HostGeneBankReadStatus` 与稳定错误码，不修改实体、Core 或持久化文件。权限与角色校验由 `StartupApi` 执行，实际快照由 `HostGeneBankService` 从已提交 Core 检查点扩展记录联合校验后构建。
- **受限写入请求**：`HostGeneBankOperationResult SubmitGeneBankOperation(string ownerId, HostGeneBankRequest? request)` 仅主机主玩家可提交；`HostGeneBankAction` 支持 `DepositInventory`、`WithdrawToInventory`、`MergeRecords`、`SetProtection`。请求只包含 `RequestId`、动作、`ExpectedCoreRevision`/`ExpectedBankRevision`、来源槽（存入）、记录 ID/目标记录 ID、目标槽（-1 自动或显式）、数量、预期材料 ID/数量、预期目标材料/数量、保护值、`ConfirmationToken` 与 `ManualOperation`（默认 false；受保护手动取出须显式 true）；不得提交任意 Core 快照、伪造物品属性、指定内部事务修改或直接覆盖原始存档。Host 重新校验真实库存槽位、物品绑定/模板/映射、材料与记录状态/数量/修订、目标空槽或兼容堆叠、原版最大堆叠、保护与权威遗传合并规则；整叠转移保留材料身份，部分转移/合并复用 Core 拆分/合并，完整材料属性模板（品质/RGBA 花色/非遗传 ModData）保存于权威记录，空槽创建复用生产槽写入准备/补偿规则。受保护记录不可合并（`host.bank.protected_merge_forbidden`）；受保护记录仅允许显式手动取出并需 `ManualOperation=true` 与绑定前态确认令牌，非手动请求拒绝（`host.bank.manual_operation_required`）。
- **确认、幂等与结果**：受保护记录手动取出或不同家系/世代合并需要 `ConfirmationToken`（受保护合并直接拒绝，不发放确认令牌）；Host 基于实际记录/材料/数量/目标槽/前态指纹/保护与混合标记及修订计算规范化令牌，首次返回 `HostOperationStatus.ConfirmationRequired`（不缓存），重试须携带同一实际意图令牌；状态变化导致令牌失效返回 `ConfirmationRequired`/拒绝，不能一次确认后续无关合并。`RequestId` 相同且规范化请求内容（含 `ManualOperation`）相同已完成操作返回 `Reused`，不同内容返回 `Rejected/host.request.conflict`；未初始化/客机/无存档/写门禁关闭/恢复门禁分别返回明确 `HostOperationStatus`；提交后校验 Core 修订、扩展记录与联合库存投影一致，否则进入既有恢复冻结并返回 `RecoveryRequired`。`AffectedRecordIds`、`TargetSlot`、确认标记与稳定错误码用于 Base 反馈；保护切换回执严格校验载荷、事件与指纹；不暴露内部事务/恢复日志或写存储。
- **只读检查修订**：`IGeneticsHostEntityInspection` 增加带默认实现的只读 `long InspectionRevision`（`StartupApi` 委托 Host 材料提交代次，异常安全返回 0），用于 Base 悬停缓存失效；不授予写入或跨玩家读取。
- **Base 使用边界**：Base 仅经 `IGeneticsHostEntityInspection` 解析背包物品、只读查询/银行快照、`GetEvents`/`GetResources` 只读事件与材料解析构建界面/知识获取与受限请求，不读取 Host 存档原始文件/不直接修改受保护实体或 Core；共用 `GeneticsVisibility` 与 B2/B5.2-R 展示过滤，不将隐藏信息放入搜索/筛选/分组/比较/预测；查看种质库仅在实际打开/刷新视图时按 B2/B5.2-R 规则记录可观察知识，难度切换/后台共享快照不自动观察，不新增独立检测玩法。Base 个人收藏不进入 Host 遗传权威；客机不提交 Host 写入，仅接收主机经 Base 只读共享消息发送的已过滤种质库展示快照（并非 Host 写操作或成功存取证明）。事务/恢复/存储边界详见 [PERSISTENCE](PERSISTENCE.md)，联机见 [MULTIPLAYER](MULTIPLAYER.md)。真实游戏/UI/多人验收仍待 B10。

## 错误、兼容性与扩展边界

复用现有结果/错误枚举（RegistrationStatus、MaterialError、ContractError、ReproductionError、FusionStatus、ReproductionStatus、CalculationStatus、TransactionStatus、JointCommitStatus 及 HostOperationStatus），不按接口建立独立错误体系（B3 种质库复用 `HostOperationStatus` 并新增 `ConfirmationRequired`，只读快照使用 `HostGeneBankReadStatus`）。非法输入返回既有错误或明确的 `Unsupported/LimitExceeded/Rejected/Unavailable/Unauthorized/Uninitialized`；空输入按方法契约抛参数异常或返回拒绝，不静默接受。API 版本、存档格式版本、内容/结构指纹与有效规则指纹分别管理；当前不承诺长期二进制兼容，不实现旧 0.8.x API 或存档兼容层。预测结果与随机模拟只表达当前规则快照，不缓存或跨规则变更复用。

冻结前核查 C31/C32/H51–H53：物种、繁殖、材料、纯预测、性状、家系、事件及宿主授权操作见 REQUIREMENTS.md。A7 完成候选公共契约集中审查：确认查询/预测无生产副作用、返回只读快照、注册/冻结/恢复时序、错误码语义与 Host 权限边界；建立冻结候选基线，不宣称正式冻结或长期二进制兼容。当前公共 API 保持软冻结候选 `0.2.0-alpha`；未来机器、物种及 Base 玩法 API 按真实需求设计，不宣称已实现，运行期定义注册仍冻结。Content Patcher 最终资产映射在 B0.2 已实现正式最终资产 `StardewGenetics.Host/GeneticsContent` 的 SMAPI 内容管线读取、`GeneticContentPack` 映射、Base 官方最小内容资产提供与 `EditData` 兼容（H53 自动化已验证；真实 Content Patcher/游戏加载待实机）；Base 独立工程、B0.2 内容框架与 B0.3 最小 UI 已通过自动化验证 Host API 获取、启动窗口参与、版本/能力检查、冻结后官方目录校验及只读目录展示模型转换；B0.3-R1 收敛 Host 启动发布一致性、Base 生命周期/失败清理、Content Patcher 就绪门控与 UI 分屏状态隔离（不改变 IGeneticsHostApi 公共契约、Core/Host 公共 API 或持久化格式），真实游戏加载、真实 Content Patcher、真实 StardewUI Continued UI 与分屏仍待实机验证。公共新增仅兼容扩展 `GeneticsContentAsset.Name` 常量；B0.3 不修改 IGeneticsHostApi/Core 公共 API，不修改 Core 生产源码（B0.3-R1 仅修复 Host 启动/补丁安装失败安全边界）。Base UI 已接入 StardewUI Continued（Nexus Mods ID 43861，实际安装版本 0.6.4-unofficial-mushymato.1，Mod ID `focustense.StardewUI`，官方 `IViewEngine` 接口契约获取 API，不引用或分发 StardewUI 程序集），不构成 Core/Host 强制依赖；SpaceCore 1.28.4 已于 B5.1-R2 在 Base 层真实接入（Base manifest 必需依赖最低 1.28.4，`SpaceCorePath` 可配置构建期引用、`Private=false`、不适配到 Core/Host 契约、不分发 DLL），GMCM 1.16.0 已评估未接入，Automate 后续按需研究。Core 不依赖 SMAPI/Harmony/Content Patcher/StardewUI/SpaceCore/GMCM/Base。

## B4 传统育种与实验植株兼容扩展（保持 `0.2.0-alpha`）

- **公共扩展**：新增 `HostApiCapabilities.Breeding` 与独立 `IGeneticsHostBreeding`（`StartupApi` 实现）；不修改 `IGeneticsHostApi` 既有签名，公共 API 版本保持 `0.2.0-alpha`，`RealRemoteWritesEnabled=false` 保持。
  - `HostBreedingSnapshot GetBreeding(string ownerId)`：按已安装所有者/初始化/主玩家/世界/存档会话校验返回权威只读快照（`CoreRevision`、`BreedingRevision`、当前游戏日、批次列表；状态含进行中/可领取/已领取/失败；亲本/试次/产物附只读材料快照，客机/未授权/无存档/损坏返回明确状态且不修改实体/Core/文件）。
  - `HostBreedingOperationResult SubmitBreedingOperation(string ownerId, HostBreedingRequest? request)`：仅主机主玩家可提交 `Nursery`/`StartSelfBatch`/`StartCrossBatch`/`ClaimBatch`/`UprootPlant`；请求仅含请求 ID、动作、预期 Core/育种修订、来源/第二槽、数量与预期数量/材料 ID、预期金币、批次 ID、位置/坐标/花盆、育苗费、耗时、移栽减免天数、规则 ID；由 Host 重新验证真实背包/地块/材料/映射/金币/空间/修订/兼容性与规则，不接受调用方提交遗传记录/概率/模板或事务细节。请求 ID + 规范化内容（含全部字段）幂等 `Reused`/冲突拒绝；提交后联合复核 Core 修订、扩展记录与库存投影，不匹配/异常返回 `RecoveryRequired` 并冻结写入。
  - 说明：育苗费、批次耗时/尝试上限、预测样本/组合上限、移栽减免天数等初版平衡参数由 Base 官方 `assets/breeding.json` 提供并在请求中传值，Host 仅校验安全范围（费用 0..1,000,000、耗时 1..30、移栽减免 0..7、尝试 1..100、批次模板/标识不变量）；异步恢复/持久化细节由 Host 内部维护，不暴露给调用方。
- **预测与查询边界**：Base `BreedingPredictionEngine` 仅调用 Core `IGeneticsQuery.PredictReproduction`（默认保留 4096 组合上限，合法上限 100,000，仅在完整有效分布时标记精确）与 `IGeneticsQuery.SimulateReproduction`（默认 2048 / 高精度 8192 样本，独立随机源，不消耗生产随机、不产生材料/事件/库存/存档副作用）；重组/异常分离/随机发育/突变等返回 `Unsupported`/`LimitExceeded` 时降级为统计估计或受限摘要，不将截断结果当完整概率、不将非精确当作繁殖不可能；第三方自定义物种策略降级不模拟。预测分母区分全部尝试与存活子代，目标组合按同一子代联合统计；B5.2-R 起 `BreedingPredictionPolicy` 按现有四档 `GeneticsVisibility` 决定预测能力与展示权限，`BreedingPredictionPresentation` 过滤原始统计行/字段，休闲/普通不再要求不存在的检测入口或永久 Mastered 结论（普通仍隐藏染色体/连锁等既有限制），困难仅保留合法兼容性与可见亲本表型摘要，硬核不提供分布仅保留操作必要反馈/已允许观察；预测不写入 `Detections`/`Genotypes`/`Contributions`，不自动标记材料掌握，不修改 Core 遗传规则。
- **Base 接口边界**：Base 仅通过 Host `IGeneticsHostBreeding`、`IGeneticsHostEntityInspection`、`IGeneticsHostGeneBank`、`IGeneticsQuery` 与 `GetResources` 组织工作台；`assets/breeding.json` 为官方配置最终资产（`StardewGenetics.Base/BreedingContent`，Content Patcher 可编辑），本地仅保存快捷键/提示等 `config.json` 偏好；育种权威批次/材料/恢复证据在 Host，不在 Base 建立第二权威副本。

## B4-R 契约边界结论（2026-12-18，历史记录）与 B4-R1 同步（2026-12-18）

- B4-R 与 B4-R1 均未新增/修改 Core 或 Host 公共接口、能力位、错误码或存档格式；公共 API 版本保持 `0.2.0-alpha`，未改变 Core/Host 冻结与 `0.2.0-alpha` 软冻结，`RealRemoteWritesEnabled=false` 保持。B4-R1 的 C-01 修复仅在 Base 内实现（`FinalContentAssets.cs`/`WorkbenchContent.cs`/`ModEntry.cs`/`BreedingRuntime.cs`），X03-A 调查后未修改 Host。
- 可复用的既有正式契约：`IGeneticsQuery`（`Validate/AssessStructure/EvaluatePhenotype/Equivalent/CheckReproduction/SimulateReproduction/PredictReproduction/EvaluateStability/GetCatalog`，纯查询无副作用）、`IGeneticsResources`（主机经 `GetResources` 只读材料/历史/家系/扩展数据）、`IGeneticsHostApi`（状态/权限/只读映射/事件/受限 `SubmitOperation`/只读授权视图）、`IGeneticsHostEntityInspection`（主玩家只读实体解析，返回只读 `TrackedMaterial`）、`IGeneticsHostGeneBank`（主机权威种质库快照/受限操作）、`IGeneticsHostBreeding`（主机权威育种快照/受限操作）；Base 可拥有独立玩法持久化数据（见 PERSISTENCE），但不得成为 Core/Host 第二权威，不得绕过 Host 事务/权限。
- **B4-R1 已确认设计对 API/契约边界的影响（D01–D08）**：
  - **D01 SpaceCore**：Base 将 SpaceCore 作为必需依赖并由 B5.1-R2 真实接入（最低 1.28.4，仅 Base manifest/csproj 声明与可配置本地路径引用，按真实 1.28.4 程序集证据核验）；Core/Host 不依赖 SpaceCore；SpaceCore 权威管理经验/等级/职业，Base 管理遗传知识/贡献/规则（检测基础能力保留，独立检测玩法延期）且不重复保存 XP；集中适配在 Base 唯一适配边界、不自行分发程序集、不建备用技能系统；既有架构测试/打包约束已同步且公共 API 仍不暴露 SpaceCore 依赖。
  - **D02 X01**：B5 完成单人/主机完整科研闭环；农场共享知识/检测记录/种质库，个人独立技能/职业/经验/贡献/收藏；共享知识不共享经验，主机确认新知识，客机不得自行声明贡献；信息受难度/知识/个人能力约束；客机信息同步仅按现有安全能力接入；客机主动检测与经验结算延期独立专项，不开放远端写入。未来 Host 自身范围只读/主机验证结算扩展须另行批准，不预先承诺 API。
  - **D03 X02**：原则批准同物种多命名初始群体/来源分离（Core 管理可选群体及生成规则，Host 验证群体选择及身份事务，Base 管理渠道映射，第三方可扩展；未配置保持默认；仅新始祖受影响、非性状）；B8 前专项设计/实施、不阻塞 B5，本轮不修改 Core/Host/公共契约。
  - **D04 X03**：拆分为 X03-A 原版任务/特别订单消耗安全与 X03-B Base 遗传委托。X03-A 已用 Stardew Valley 1.6.15 程序集证据确认 `ItemDeliveryQuest.OnItemOfferedToNpc`/`Inventory.Reduce`、`DeliverObjective.OnItemDelivered`/`SpecialOrder.donatedItems`、`QuestContainerMenu` 直接槽位操作及 `removeFirstOfThisItemFromInventory` 等路径绕过 Host；现有 Host 消耗契约（固定 reason、精确物理槽/既有容器联合事务与恢复白名单）无订单容器/托管与任务状态协调能力，按任务要求停止 X03-A、未修改 Host。安全闭环需新增受批准的 Host 订单容器/托管与消耗/恢复契约（设计建议见 REQUIREMENTS X03-A），并在真实游戏验证；X03-B B8 前按原版兼容任务交互+Base 专有委托逻辑混合模式实施，不建通用任务引擎。
  - **D05/D06 X05 与多人事业**：D05 版本化科研数据迁移、图鉴统一展示知识不重复事实、知识/检测农场共享、贡献个人独立、SpaceCore 管理技能、基础经验+突破首次额外经验、防刷、满级仍记贡献、迁移保留有效发现/检测/不重置材料/不伪造历史贡献或不补发无法证明 XP、幂等/失败保留原文（具体 schema/键名/跨 SpaceCore 恢复 B5.1 调查，不预先承诺无法验证的原子性）；D06 成果归农场、贡献归个人、项目个人/共享、候选跟随项目、品种身份/名称分离与可证实多贡献者、交付不重复结算、档案聚合；均属 Base 数据/玩法边界，不改公共 API。
  - **D07 X06**：配置优先、API 补充、自动适配优先、显式覆盖兜底；最终资产/Content Patcher 支持第三方 NPC 偏好/委托/品鉴/加工/来源映射/本地化；Core 资源注册支持物种/基因/性状及未来群体；标准第三方作物自动生成实验植株/育苗映射为后续增强、不阻塞 B5，特殊物种显式覆盖、不安全适配仅禁用对应能力、不硬编码大型模组、不建通用插件框架；版本/命名空间/引用校验/冲突诊断/本地化回退明确，内容缺失不得静默删除材料/历史；公共 API 不新增通用插件/任务框架。
  - **D08 平衡**：机制先确定、数值逐步收敛；配置优先与有界上限，不绕过身份/事务/安全；公共 API 不固化具体数值。
- **X04 批量只读检查**：优先 Base 有界迭代/缓存/分批/分页（复用 `InspectionRevision` 与现有缓存失效）；B5 实测证明必要时再评估能力位保护的 Host 批量只读扩展，非 B5 阻塞。
- **C-01 状态（Base 内修复，无 API 变更）**：B4-R1 已修复工作台最终资产读取不一致，`WorkbenchContent` 通过 `BaseFinalContentProvider` 消费最终 `StardewGenetics.Host/GeneticsContent` 与 `StardewGenetics.Base/BreedingContent`，与 `BreedingRuntime` 共享配置并支持失效刷新/诊断/安全回退；Base Tests 8 项自动化模拟覆盖，真实 CP/SMAPI 时序与游戏内 `Data/Crops`/`Data/CraftingRecipes` 待 B10/专项实机。详见 ARCHITECTURE.md 与 REQUIREMENTS.md。
- 上述未批准缺口不修改 Core/Host/公共 API；B4-R/B4-R1 未改变 Base 对 Host 的依赖方向、第三方可不安装 Base 使用 Core/Host 的边界及无 Base 运行要求。

## B5.1 科研基础设施边界（2026-12-18；B5.1-R2 SpaceCore 真实接入；阶段验收有条件通过：开发完成、自动化验收通过、实机验收待完成；无 Core/Host 公共 API 变更）

- **公共 API 与依赖方向不变**：Core/Host 源码、公共接口、能力位、错误码、存档格式与 `GeneticsApiVersion.Current`（`0.2.0-alpha`）均未修改，`RealRemoteWritesEnabled=false` 保持；B5.1-R2 起 Base manifest 必需依赖为 `StardewGenetics.Host`、`focustense.StardewUI` 与 `spacechase0.SpaceCore`（最低 `1.28.4`）；仅 Base 通过可配置 `SpaceCorePath`（默认 `$(GamePath)\Mods\SpaceCore`）与 `<Private>false</Private>` 引用真实 `SpaceCore.dll`，不提交机器绝对路径/第三方 DLL，不自行分发程序集，Core/Host 与公共 API 不依赖。SpaceCore 1.28.4 本地 `<GamePath>\Mods\SpaceCore` 实际程序集/反编译证据与唯一适配边界见 [ARCHITECTURE.md](ARCHITECTURE.md)、[PERSISTENCE.md](PERSISTENCE.md)、[TESTING.md](TESTING.md)。
- **Base 私有契约（非 Core/Host 公共 API）**：科研数据使用 `genetics-codex-v2`（`CodexSaveState` v2：共享知识/难度 + 最小个人贡献引用记录），旧 `genetics-codex-v1` 仅作为主机侧只读迁移源保留；`ContributionLedger`/`ContributionRecord` 提供稳定 `EventId` 去重、玩家归属与引用键，不含 XP/等级/职业/基因组副本；容量边界返回 `ContributionOutcome.LimitReached`/`CapacityExceeded`（`CodexMutationResult.CapacityExceeded`）且不修改原状态，`CodexSaveStateCodec.TryEncode` 提供 `Ok/Invalid/SizeLimitExceeded`；`CodexSession` 只读同步协议版本为 2，主机快照编码清空个人贡献，客机 `RecordContribution` 返回 `DeniedGuestReadOnly`；贡献仅主机可写状态可记录，四档 `GeneticsVisibility` 与既有图鉴/悬停/预测/种质库/育种过滤兼容保持。B5.2-R 新增内部 `CodexKnowledgeEvents`（经 Host 只读事件订阅/资源解析复用既有观察与克隆/等价继承）与 `BreedingPredictionPolicy`/`BreedingPredictionPresentation`（难度策略与结果展示过滤分离），不新增 Core/Host 公共 API、存档字段、检测费用事务或生产检测入口；独立检测玩法延期，不开放真实 XP/新贡献入口/研究员检测费用优惠。`Gameplay/GeneticsSkillConfig.cs`（配置/校验）与 `Gameplay/GeneticsSkillRegistration.cs`（纯计划/预检/稳定整数 ID 契约/门禁/图标布局/效果计算）为 Base 内部契约；唯一第三方适配边界 `Gameplay/SpaceCoreGeneticsSkillAdapter.cs` 仅在完整预检后注册一次 `StardewGenetics.Base.genetics` 技能、默认曲线、5/10 级职业分支与图标/本地化，重载/失败不重复注册；唯一已接线的职业效果为育种家传统育苗成本倍率（默认中性 1.0，作用于现有工作台预览与 `FeePerItem`，中性时不改变费用；其余五项效果延期，研究员检测费用优惠不在当前版本实现）。以上均为 Base 内部实现契约，第三方与 Core/Host 调用方不依赖。后续登记项：① SpaceCore 满级经验可能进入原版 `MasteryExp` 结算，列入 B5.3 平衡与防刷调查；② 职业调整后的费用请求（当前为育种家传统育苗折扣，经 `HostBreedingRequest.FeePerItem` 传入）目前 Host 仅按范围/金币/库存/联合事务校验，其权威折扣验证列入后续经济系统安全审查（不得允许客户端/Base 任意下调费用或绕过金币事务）。
- **经验结算关闭**：SpaceCore 1.28.4 的 `Skills.AddExperience`/`AddExperienceForCustomSkill` 已通过真实程序集反编译确认是 void、直接改内存、无幂等键/结果查询/范围校验，主机在 `OnSaving` 才写自身 `skills` SMAPI 数据；因此不开放真实 XP 结算、Base 代码不调用任何 XP 写入 API（仅注册技能/读取职业状态）；采用已批准至多一次策略（歧义不自动重试、极端异常允许少量经验丢失、不得为恢复重复发放），跨存档/崩溃窗口与无法证明保证成立时不宣称保证，具体 B5.3 实现与限制见 [PERSISTENCE.md](PERSISTENCE.md) B5.1 节。X03 专项（X03.1 设计、X03.2 普通任务、X03.3 订单托管转移返还、X03.4 完成奖励恢复、X03-R 审查实机）排入 B7 后 B8 前，另行批准，不永久拒绝遗传材料提交。


## B5.2-R 遗传知识获取与可见性 API 使用边界（2026-12-18，开发完成、自动化验收通过、实机验收待完成；未改公共 API）

- **公共 API 零变更**：`GeneticsApiVersion.Current` 保持 `0.2.0-alpha`，Core/Host 公共接口、结构化契约、Host 事务/恢复/网络与存档格式均未修改；Base 新增能力均在 Base 内部实现。
- **只读事件与资源复用**：Base `CodexRuntime` 仅使用现有 `IGeneticsHostApi.GetEvents(BaseOfficialContent.OwnerId)` 订阅 `core.planting`/`core.maturity`/`core.harvest`/`core.propagation.clonal`/`core.batch.split`/`core.batch.merge`/`core.gene_bank.deposit`/`core.gene_bank.withdraw`/`core.gene_bank.merge`/`core.breeding.nursery`，并使用 `GetResources(BaseOfficialContent.OwnerId).FindMaterial(materialId)` 读取已提交材料；事件仅入有界队列并在主线程处理，不授予写入权限、不绕过 Host 材料/事务/恢复边界；`IGeneticsHostEntityInspection` 仍仅用于玩家背包/作物/种质库只读检查。
- **Base 内部契约**：`CodexKnowledgeEvents`（事件载荷解析、等价/克隆继承、有性排除，不调用 `RecordDetection`/`RecordContribution`）、`BreedingPredictionPolicy`/`BreedingPredictionPresentation`（按现有四档 `GeneticsVisibility` 评估预测能力并裁剪结果行/字段，`BreedingPredictionEngine` 保持纯 Core 查询计算）、`GeneBankRuntime` 视图观察开关（仅实际打开/刷新种质库时观察）。这些均为 Base 内部实现，第三方与 Core/Host 不依赖。
- **独立检测延期**：不新增 Host 检测费用扣费/检测操作/检测知识联合事务 API，不新增检测存档字段，不实现研究员检测费用优惠/真实 XP/新贡献生产入口；保留 `ContributionKind.Detection` 等未来扩展基础与既有只读事件能力。
- **验证**：Production Tests 985/985、Base Tests 159/159（含 `B5R2KnowledgeAndPredictionTests` 9 项与权限/隐藏信息/存档回归）、Core/Host Release Rebuild 0/0、Base/Solution 0 错误与各 2 个既有 SpaceCore MSB3277 警告、打包布局与 `git diff --check` 通过；真实游戏/双机/存档实机门禁保留 B10 与专项。

## B5.3 科研贡献/技能成长/职业体系 API 使用边界（2026-12-18，开发完成、自动化验收通过、实机验收待完成；未改公共 API；真实 XP 默认关闭）

- **公共 API 零变更与未扩权**：`GeneticsApiVersion.Current` 仍为 `0.2.0-alpha`；Core/Host 公共接口、能力位、Host 事务/恢复/网络、Host `FeePerItem` 校验契约、`RealRemoteWritesEnabled=false` 均未修改；Base 新增能力全为 Base 私有契约。育种家费用折扣因 Host 无法权威校验任意 `FeePerItem`（需扩 Host 契约/费用政策）报告阻塞，不通过绕过或信任客户端费用实现，生产 `TraditionalBreedingCostMultiplier` 保持中性 1.0；人工杂交费用现行 Host 无独立入口；繁育专家产出/资源倍率缺 Host 权威操作契约亦未接线。
- **Base 私有契约**：`assets/breeding.json` 的 `Progression`/`ProgressionConfig`（科研/实践/技术配置与校验）；`ProgressionState`（`ResearchKind/ResearchRewardState/PracticeKind`、记录、`ResearchIdentity` 稳定 ID、`PracticeAccumulator`）；`ProgressionEngine`/`ProgressionSettlementCoordinator`/`ProgressionEventReader`（纯计划、登记后单次网关协调、Host 事件载荷归属/事实/实践解析）；`ISkillExperienceGateway`/`SkillProgressSnapshot`/`ProgressionOverviewBuilder`（网关与概览）。`CodexSaveStateCodec` v2 只读兼容扩展 `ResearchAwards/PracticeStates/RecentPracticeEvents`；`CodexSession.TryApplyProgression`/`MarkResearchSettlementOutcome`/`PruneProgression` 仅主机可写状态。唯一第三方调用边界仍为 `SpaceCoreGeneticsSkillAdapter`：新增受控 `TryAddExperienceOnce`（单次 `AddCustomSkillExperience`、不读/比总经验、不重试、不直接改 SpaceCore 存档）与只读 `ReadProgress`/`GetActiveProfessionKeys`；其他生产源码不直接调用 SpaceCore 经验 API。
- **配置/职业/技术边界**：科研基础值、实践 5/1/2、阈值 50/150 与倍率 100/50/10（整数百分比、固定精度 1/100、单次向下取整）、每日基础上限、技术等级均 Base 可配置并校验；默认关闭真实结算。研究员科研 +25%（仅科研）、选育专家批次容量 +50%（上限 100）生效；其余四职业效果按阻塞/B6/未来阶段标记未生效，不虚构入口。工作台/人工杂交配方门控以 SpaceCore 等级读取 + 原版 `craftingRecipes` 实现（SpaceCore 1.28.4 无原生等级配方接口），经验关闭安全 0 级、启用后目标 1 级，旧配方不撤销；F9 种质库公共设施不限使用；4/7/9 不填；未来委托/工程/稳定品种仅保留最小事实契约，不新增检测/任务/工程公共 API。
- **验证**：`B53ProgressionTests` 15 项与全量回归覆盖稳定事实 ID/全农场去重、实践阈值/固定精度/批量等价/配置变更/日期/容量/重载、登记失败与网关异常/不确定不重试、关闭门禁与不补发、v2 兼容扩展/损坏拒绝/迁移/客机快照去重、职业实际/阻塞/计划标记、零级成长与旧配方保护、四档概览防泄露/本地化/接线；Production 985/985、Base 174/174、Core/Host Rebuild 0 警告/0 错误、Base/Solution 0 错误与既有 2 个 MSB3277 警告、打包与 `git diff --check` 通过；真实游戏/StardewUI/保存时序/双机与 B10 平衡未实机验证，不宣称严格至多一次。
