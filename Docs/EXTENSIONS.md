# 内容注册与扩展

> **Alpha.5-B-R1 自动模板配子物品扩展（2026-12-27，自动化候选；待实机验收）**：全局默认模板自动适配的第三方常规作物不再复用种子/收获物物品 ID 作为配子；Host 为每个合法物种/种子确定性生成独立物品 `StardewGenetics.Host_Gamete_<SHA-256(owner + U+001F + 完整种子 ID) 前 32 位 hex>`，正式映射 `(O)<该 ID>`。Host 在 `Data/Objects` 资产编辑中登记对应的非种子 Basic 技术物品（Category 0、Price 0、Edibility -300、不可赠予），并随 Host 包分发自有配子贴图资产 `assets/sprites/auto_gamete.png`（资产名 `Mods/StardewGenetics.Host/Sprites/auto_gamete`）；不覆盖其他模组已有物品。候选筛选与实际注册共用规则，显式映射优先，46 种官方作物专属配子物品 ID 不变。该 ID 只由所有者和完整种子 ID 派生，不依赖显示名/顺序；内容包不应自行硬编码自动物品 ID 作为跨版本存档契约。未发布的中间 R1 草案若把 Gamete 绑定到原种子 ID，当前映射不再承认该 `gamete` 角色，不自动转换/迁移；材料按映射校验 fail-closed，须保留中间测试存档备份。Normal 只展示实际基因/等位基因的无相位多重集合，不返回/展示染色体结构、CopyIndices 或由等位基因排列顺序泄露的连锁相位；内部真实坐标仅用于 Host 操作。旧空白载体配方按方案 B 停止向未学习者发放，保留已学配方与定义，不参与当前工程。

> **Alpha.2 第三方常规作物默认模板**：可直接编辑 Base 的 `assets/default_crop_templates.json`（默认 `{"StardewGenetics.Base":"StardewGenetics.Base.species.crop.parsnip"}`），或通过 CP `EditData` 修改最终资产 `StardewGenetics.Host/DefaultCropTemplates`（`Dictionary<string,string>`）。仅允许一个已加载所有者配置其命名空间内、具有发育/普通自交与同物种异交/克隆规则的模板；空字典或空值关闭自动适配，非法配置不覆盖显式物种。单人启动时 Host 在所有显式包与代码回调之后读取 `Data/Crops`/`Data/Objects`，对合法普通种子、唯一种子/收获物关系且未被任何显式角色占用的作物注册独立物种（所有者命名空间 + 按完整种子 ID 的 SHA-256 派生稳定标识），复制模板初始基因型、普通加权群体、发育及同物种繁殖规则，复用共享结构性状/突变与种子/收获工程能力；不复制命名始祖来源群体、跨物种兼容或实验植株。玩家/内容包的精确遗传配置仍以 `StardewGenetics.Host/GeneticsContent` 的显式定义/映射优先。默认模板选择、作物映射及性状属启动规则，修改后须重启，不热重载；既有材料依赖原稳定物种及结构 ID，移除作物模组/修改所有者或显式替换物种 ID 前应备份，无法恢复的材料不得静默删除。已种植且未绑定作物保持原版，不虚构历史；不自动管理野生采集、四季野种/混合种子、非普通种子、映射歧义或实验植株。待真实 CP/第三方作物与存档验证。

> **Alpha.4 当前基线（2026-12-26）**：发行候选版本 `1.0.0-alpha.4`，公共 API `0.3.0-alpha`。当前为开发候选，最终构建、打包与实机验收待完成；以分支实际源码为准。以下已有阶段报告中的提交状态、测试数字、门禁和值均为各阶段历史证据，不作为当前验收或现行配置。当前维护以缺陷修复、性能、平衡和兼容性为主；真实游戏及本轮构建验收不能由历史测试替代。
>
> 单人运行是唯一支持目标；多人/分屏写入和同步暂停，`RealRemoteWritesEnabled=false` 继续保持。单人科研经验结算 `RealExperienceSettlementEnabled=true`、每日实践汇总 `DailyPracticeSummaryEnabled=true`，两者不是远端写入门禁。普通野外采集、四季野种（495–498）及混合种子（770）不自动纳入当前遗传材料生产；46 种原版常规作物为正式官方预配置范围；合法未映射的常规第三方作物使用启动期默认模板适配，既有野生遗传绑定保留兼容。 当前权限、功能范围与技术路线见 [需求与状态](REQUIREMENTS.md)。

> **Alpha.2 功能范围收敛与长期功能闭合（2026-12-20，仅文档收敛；基线提交 `b7002c6`；版本 `1.0.0-alpha.2`）：**
> - **正式开放范围**：Alpha.2 正式开放的官方遗传物种范围为 **46 种原版常规作物**；14 种野生植物遗传模板及 16 条 `stardew.wild` 来源映射属于**预留能力**，不代表当前版本开放野外采集遗传玩法。
> - **采集物约定**：普通野外采集与地图自然刷新来源**不生成遗传材料**，保持原版采集行为；四季野种 495–498 及混合种子 770 保持原版未管理行为，野生种子种植路径保持原版。野生种质、采集物遗传及驯化玩法暂缓开发。
> - **旧存档兼容**：已有遗传绑定的野生材料继续兼容；保留既有模板、绑定与来源映射，不进行破坏性迁移、删除、解绑或重写。
> - **历史标注与再开放门禁**：保留 B8.2、B8.4 的历史实现记录，但明确相关普通野外采集运行时入口已于 Alpha.2 关闭；未来不得未经用户明确授权重新开放该入口。
> - **版本定位**：`1.0.0-alpha.2` 为长期功能闭合版本；后续以缺陷修复、性能优化、数值平衡和兼容性维护为主，不默认扩展新功能。

> **B8.5 边界（2026-12-19，文档/规划；无生产/资产/契约变更）：** 既有 4 个来源渠道类型（`stardew.shop`/`wild`/`quest`/`mail`）与 X03 精确→通用→默认解析/默认回退不变，不新增来源类型或映射；剩余渠道调查结论与待批准真实缺口（博物馆奖励、浣熊收集包、PrizeTicket、随机掉落/特殊货币商店等）见文末 B8.5 与 [REQUIREMENTS.md](REQUIREMENTS.md) B8.5-A。首发唯一完整支持单人游戏，多人联机/分屏暂不支持并开发冻结（既有基础设施/只读同步/安全测试保留，不新增客机/网络/同步/远端事务/多人 UI，三项门禁 false；第三方/客机/自动化未验证路径继续 fail-closed；仅明确授权后另开独立多人专项）。首发必需 `yield_bonus`/`regrowth_speed`/`market_value_multiplier` 列入 B10 功能冻结前交付计划（B8.5 时点未实现；不改变 B9 已批准范围；B7.3-B/C 继续暂缓）；**`market_value_multiplier` 已于 B9.4 通过 Host `IGeneticsHostMarketPricing` 所有者命名空间策略注册实际接入（第三方内容可声明自有命名空间效果 ID，见 [API.md](API.md) B9.4；`yield_bonus`/`regrowth_speed` 仍未实现）**。详见 [MULTIPLAYER.md](MULTIPLAYER.md) 与 [REQUIREMENTS.md](REQUIREMENTS.md) B8.5、B9.4。

## 分层
Core 提供定义注册、校验和扩展数据契约；Host 负责 SMAPI 内容发现、可信所有者身份及游戏效果适配；Base 正式定位为官方基础拓展包（Official Base Expansion）及独立 SMAPI 模组，是 Core/Host 的使用者而非通用玩法框架；Extensions 与其他遗传学玩法拓展包原则上处于同一架构层级，可不安装 Base 直接使用 Core/Host 正式公共能力。Base 不承担向第三方提供通用玩法框架、通用持久化框架、通用网络协议、通用事务引擎或插件系统的义务。果树及可种采集物当前仅要求扩展接口。

## 内容包
SMAPI manifest 使用独立 UniqueID，ContentPackFor.UniqueID 指向 StardewGenetics.Host，同目录放置 genetics.json。OwnerId 必须与 manifest UniqueID 一致，宿主独立提供可信身份。FormatVersion 为 1，Version 为数字 System.Version 字符串，Dependencies 为遗传包所有者 ID 而非任意 SMAPI 模组。

可选数组：Schemas、Species、Effects、Development、Reproduction、Mutations、MutationGates（可选自然突变稳定性门槛，未填写时不序列化并保持既有内容/有效规则指纹）、LifecycleStates/LifecycleTransitions（可选，未填写时不序列化并保持既有内容/有效规则指纹）、Interactions、Traits、Dosage、Carriers、Recipes，以及 B6.1 新增可选 `InheritanceCarriers`（单等位基因承载物定义）、`InheritanceCapabilities`（物种提取/编辑能力契约）、`InheritanceCompatibility`（显式跨物种单等位基因兼容规则；未填写时均不序列化并保持既有内容/有效规则指纹）。JSON 属性名不区分大小写，枚举支持名称。依赖拓扑排序，按定义类别跨包注册（Schemas→Species→Effects→Development→Reproduction→Mutations→MutationGates→LifecycleStates→LifecycleTransitions→Interactions→Traits→Dosage→Carriers→InheritanceCarriers→InheritanceCapabilities→InheritanceCompatibility→Bindings→Recipes）。错误包含所有者、类别、索引、错误码及可用时的资源 ID。缺文件或无效包阻止启动；失败不返回部分注册候选运行时。重复标识、缺失引用、非法模板/地址、冻结后修改及未授权跨命名空间引用均拒绝（生命周期转换至少一端须属调用者），且按所有者与类别确定性排序报告。

```json
{"FormatVersion":1,"OwnerId":"Author.Plants","Version":"1.0.0","Dependencies":[]}
```

现有 DTO 不等于冻结 JSON Schema。依赖版本范围、本地化资产、未知属性拒绝、跨包引用强制校验、嵌套异常校验、自定义代码注入及热重载须按源码核查，不默认承诺支持。

### 最终遗传内容资产（B0.2，自动化已验证；真实 Content Patcher/游戏加载待实机）

- 正式最终资产名为 `StardewGenetics.Host/GeneticsContent`（公共常量 `StardewGenetics.Host.GeneticsContentAsset.Name`），内容类型为 `Dictionary<string, GeneticContentPack>`：键为所有者 ID，必须与条目 `OwnerId` 一致且对应已安装模组/内容包 UniqueID；值完全复用现有 `GeneticContentPack` 格式。Host 通过 `SmapiContentDiscovery`/`helper.GameContent.Load` 读取最终资产并交给同一 `ContentPackLoader` 解析、领域校验、注册、指纹与冻结，不建立第二套资源模型，不引用 Content Patcher 程序集，不解析其补丁格式。
- 官方初始内容由 Base 在 `Entry` 注册 `AssetRequested` 提供（`assets/genetics.json` → `StardewGenetics.Base` 条目；B1 起为正式官方资源库：46 种原版常规作物、3 套结构规范、九大类性状、229 条游戏映射、初始群体/突变/稳定性/互作/发育/138 条繁殖规则（含 B1-R1 同物种异交）与草莓/葡萄进阶配置；候选数值非最终玩法平衡）；Host 提供空字典 `AssetLoadPriority.Low` 兜底。无 Base/无 Content Patcher 时 Host 仍可运行且不自动获得官方默认内容；不安装 Base 的第三方可独立提供合法内容。Host 在 `StartupApi.Complete` 冻结前注册内置游戏效果契约 `StardewGenetics.Host.effect.growth_speed` 与 `StardewGenetics.Host.effect.flower_color`，第三方内容可在 `TraitRule.EffectId` 引用；其余效果仅声明式计算，需后续 Host/Base 玩法接入执行。B1-R2 起 Host 巨型作物形成门禁按 Crop 遗传绑定工作：候选范围内存在受遗传管理的 Crop 时阻止原版巨型化，未受管理候选保持原版巨型作物机制；该临时安全策略不修改内容格式、遗传规则或公共 API，完整巨型作物遗传支持留待未来独立拓展。
- Content Patcher 内容包（`ContentPackFor: Pathoschild.ContentPatcher`）可通过 `EditData` 修改同一资产：`Entries` 增加或替换所有者条目，`Fields` 修改条目字段；多个 CP 包的合法编辑按 CP/SMAPI 的编辑顺序与 `Priority` 合成为最终资产后由 Host 消费。`Load` 动作的加载器冲突仍遵循 SMAPI/Content Patcher 规则，不引入全局最后写入者胜出；推荐第三方扩展使用 `EditData`。Host 自有 SMAPI 内容包 `genetics.json` 入口与 `IGeneticsHostApi.RegisterStartup` 代码回调入口继续保留，不要求 Content Patcher 或 Base。
- 冲突与失败：最终资产键重复、键与 `OwnerId` 不一致、所有者未安装、重复资源标识、映射键冲突、缺失引用、非法定义或解析失败由 Host/`ContentPackLoader` 报告并整体拒绝候选运行时，不产生部分注册；CP 自身转换失败或条件不匹配由 CP 日志报告，Host 仅消费最终资产。错误日志保留所有者、阶段、索引、错误码及资源 ID。
- 启动与时序：Base `GameLaunched` 通过 Host API `RegisterStartup` 参与冻结前启动窗口；存在 Content Patcher 时 Host 通过 SMAPI `GetApi` 代理获取最小公开接口契约 `IContentPatcherAPI.IsConditionsApiReady`，未就绪、API 暂不可用或读取失败时在有界等待内重试（不缓存暂时失败、不依赖任意固定帧延迟或 mod 顺序），超时安全拒绝且不冻结未经确认的最终资产；无 Content Patcher 时按现有流程启动。Host 随后读取最终资产、完成全部内容注册、执行回调、冻结规则，并在运行时指纹构建及游戏补丁安装全部完成后才发布查询与一次 `RegistrationCompleted`；冻结后运行时初始化或补丁安装失败会清理状态、回滚已安装补丁且不留下虚假成功。Base 在冻结后通过正式查询目录校验官方内容并单独跟踪存档会话就绪，不把存档可用性作为启动注册前置。
- 冻结后变化：Content Patcher 条件/日期变化导致的资产失效仅触发 Host 警告，不热更新已冻结规则、不重复注册、不静默修改既有材料或重写存档；跨游戏重启内容变化遵循既有定义/指纹与 fail-closed 存档恢复边界，不提供动态遗传规则热重载或自动迁移。

## 启动注册与冻结契约

- 注册阶段：由可信宿主在启动时创建 `RegistrationSession`，按所有者命名空间发放 `IGeneticsRegistry`（core 保留）；内容包（Host 自有 SMAPI 内容包 `genetics.json` 与最终资产 `StardewGenetics.Host/GeneticsContent` 条目）与代码扩展共享同一注册面。声明式内容加载按上述类别阶段执行，失败时不发布候选运行时；代码扩展通过 Host `RegisterStartup` 或宿主 `RegistrationSession` 在冻结前注册；Base 官方内容经最终资产进入同一注册面，Host 冻结后补注册拒绝。
- 资源校验阶段：定义注册时校验身份/引用/结构/模板/重复项；跨资源表达引用在冻结前校验（如性状/剂量引用的效应及类型）。非法或缺失引用被拒绝，不静默丢弃或部分注册。
- 注册完成及冻结阶段：`FreezeRules` 冻结全部注册器并计算有效规则指纹；冻结后所有注册（含生命周期定义与物种策略）失败，运行期不提供修改已冻结规则或热重载能力。定义/规则变更必须通过启动内容版本变更并处理存档兼容，不在运行中替换。规则冻结与 Host 运行时就绪分离：仅规则冻结成功且 Host 运行时初始化（运行时指纹与游戏补丁安装）完成才发布查询及 `RegistrationCompleted`，失败状态不发布查询、不发送完成通知。
- 扩展生命周期定义：`RegisterLifecycleState`/`RegisterLifecycleTransition` 注册所有者命名空间内的新状态及转换（转换至少一端须属调用者），核心级定义应用到该 Core 创建/恢复的每个存档；未注册扩展定义的旧存档在新 Core 中拒绝恢复，恢复时保留原文。未知状态/转换或终止状态出发的转换被拒绝。
- 物种策略：确实需要自定义代码的物种可在启动期通过 `RegisterSpeciesKernel` 注册每物种唯一策略（ID 与物种均须所有者命名空间）。策略工厂接收 `GeneticKernelContext`（物种、结构、分离参数及默认 `IGeneticKernel`），可复用默认分离/克隆算法；数据驱动的结构、倍性、发育、繁殖、突变、稳定性门槛、互作/表达与生命周期定义优先用声明规则表达。每个物种仅一个策略，重复/非法/冻结后注册拒绝；策略 ID/版本进入有效规则指纹与目录描述符，代码版本由宿主运行时修订另行标识。
- 资源变更与存档兼容：缺定义、无效数据、错误存档 ID 或缺少已配置扩展生命周期定义时保留原存档并拒绝恢复；不按物种选择性恢复或静默重置。兼容指纹策略不替代语义等价校验。未配置新门槛/生命周期/策略时既有内容与有效规则指纹格式保持不变。A7 复核确认缺失/空 Schema 等无效声明注册按 `InvalidOrDuplicate` 拒绝而非抛出异常，扩展生命周期定义、物种策略及存档恢复边界保持既有契约；当前 Core/Host 进入开发/基础架构冻结及公共 API 软冻结；Base B0.1–B0.3 及 B0.3-R1 定向收敛已建立独立工程、最小运行基础、最终遗传内容资产兼容及 StardewUI Continued 最小只读 UI/本地化，B1 已替换为 46 种原版常规作物正式官方资源库、九大类性状、草莓/葡萄进阶配置与 Host 内置游戏效果契约引用（自动化验收候选，真实游戏、Content Patcher 与 StardewUI Continued 加载及效果待 B10 集中验证），B0.3/B1 时 SpaceCore/GMCM/Automate 未接入（SpaceCore 已由 B5.1-R2 作为 Base 必需依赖接入，见 B5.1 节），Core/Host 不因 Base 的 UI/技能依赖新增第三方框架依赖，正式冻结仍待用户综合实机验收确认（见 ARCHITECTURE.md、ROADMAP.md）。

## 扩展存档
不透明字符串按所有者 ID 和键隔离，独立格式版本及乐观修订号。Core 的 ExtensionDataStore 负责键隔离、版本号与 expectedRevision 冲突检查及快照导出/恢复；它本身是内存数据结构，不负责调用者认证、载荷大小限制或磁盘原子写入。解释和迁移由扩展负责；不默认提供自动迁移回调。

若由宿主对外开放扩展数据读写，Host 必须负责所有者认证、授权、串行访问、载荷大小限制，并将快照纳入存档检查点及原子持久化。当前 IGeneticsHostApi 提供启动注册、只读 Query、只读 Resources/Mappings、事件订阅、受限宿主操作及客机只读授权视图/刷新通知（不授予写入），尚未提供独立的 Host 扩展数据写入 API；不得把 Core 存储结构描述为已经完成游戏侧持久化集成。此契约不替代缺失遗传定义保护。

## 定义校验与缺失保护
校验物种与结构关联、染色体及位点 ID、等位基因成员、重复位点坐标、模板标识和个体/配子倍性及副本数；配子倍性与基因内容必须一致，不完整或不均衡配子可表达。性状/剂量表达须在冻结前引用已注册效应并匹配离散或数值类型；突变与互作可声明可选物种限定。必需位点、存活、生殖资格及工程权限另行判定。缺省染色体副本数的名义倍性回退及 Strict/Compatible/Ignore 指纹策略须结合现行规则核查；兼容模式不等于语义等价或自动迁移。结构及初始模板指纹使用版本化规范 JSON 和 SHA-256，排除显示文本、保留副本顺序；完整语义指纹还须覆盖生殖、突变、性状、互作和存活规则。

缺失或变化定义、无效数据、错误存档 ID 时保留原始存档，完整恢复成功前不返回可写状态。恢复兼容定义后重试原文。Host 禁止覆盖受保护存档；不要求按物种选择性恢复。测试存档重新生成仅允许显式授权。

实现状态统一在 REQUIREMENTS.md 核查。

## 第三方框架与内容映射边界
- SMAPI 与 Harmony 不进入 Core；Host 与 Base 可按职责使用 SMAPI/Harmony（Host 负责基础遗传材料、游戏实体及权威事务相关适配，Base 负责自身玩法相关适配），须明确职责边界，避免重复接管、相互覆盖或绕过 Host 权威入口；具体补丁冲突、执行顺序及兼容性在后续开发中验证。Host 通过 SMAPI 读取游戏最终资产并执行游戏适配，不自行解析 Content Patcher 补丁格式。Content Patcher 最终资产映射（H53）已在 B0.2 以正式资产 `StardewGenetics.Host/GeneticsContent`、`EditData` 兼容与 `IsConditionsApiReady` 就绪门控实现自动化候选；B0.3-R1 改为通过 SMAPI `GetApi` 代理的最小公开接口契约读取就绪状态（不反射、不缓存暂时失败），未就绪/API 不可用/读取失败等待至超时安全拒绝；`SmapiContentDiscovery` 保留 Host 自有内容包 `genetics.json` 入口并新增最终资产读取；不允许 Content Patcher 依赖侵入 Core，不重复建设资产加载框架，真实游戏/CP 时序待实机验证。
- Base UI 框架已确认选用 StardewUI Continued（Nexus Mods ID 43861，使用层级 Base），B0.3 本地只读核查实际版本 `0.6.4-unofficial-mushymato.1`、Mod ID `focustense.StardewUI`、程序集 `StardewUI.dll`（与原版 StardewUI 共用 Mod ID，需通过最低版本 `0.6.4-unofficial-mushymato.1` 区分；Continued 无独立 NuGet 包）。Base 通过复制自上游 MIT 许可源码的 `StardewUI.Framework.IViewEngine` 官方接口契约与 `Helper.ModRegistry.GetApi<IViewEngine>("focustense.StardewUI")` 集成，manifest 声明必需依赖并声明最低版本，不引用或分发 StardewUI 程序集；`assets/views/GeneticsBrowser.sml` 使用 StarML 声明式布局、INPC 数据绑定、重复列表、click 事件与 scrollable，`i18n/default.json`/`i18n/zh.json` 提供英文与简体中文文本，`sg-genetics-browser` 开发命令打开仅经 `IGeneticsHostApi.GetQuery().GetCatalog()` 冻结快照转换的只读浏览器（不修改材料/权威状态、不产生网络写入），缺失 API/未冻结/查询失败/空目录有明确状态；B0.3-R1 通过 SMAPI `PerScreen` 按屏幕隔离菜单控制器（关闭/返回标题只处理当前屏幕），API 不可用/异常时记录实际加载 StardewUI 模组名称与版本并明确要求 StardewUI Continued（Nexus 43861，最低 0.6.4-unofficial-mushymato.1），仅要求最低版本而不盲目拒绝未来兼容版本。真实游戏加载、渲染/输入/缩放、主机/客机/分屏与第三方资源实机展示仍待验证；B0.3 浏览器不是正式图鉴玩法。SpaceCore 1.28.4 已在 B5.1-R2 真实接入 Base：Base manifest 声明必需依赖 `spacechase0.SpaceCore` 最低 `1.28.4`（本地 `<GamePath>\Mods\SpaceCore` 实际安装 manifest/DLL/反编译证据），csproj 通过可配置 `SpaceCorePath`（默认 `$(GamePath)\Mods\SpaceCore`）构建期引用 `<Private>false</Private>` 的 `SpaceCore.dll`，不提交机器绝对路径、不自行分发或静默下载程序集，缺失构建路径明确报错、运行时缺依赖由 SMAPI 拒绝；适配与真实技能/职业注册仅位于唯一 Base 边界 `Gameplay/SpaceCoreGeneticsSkillAdapter.cs`，既有架构/打包测试已更新为 Base 必需依赖、Core/Host 独立、适配边界集中与包不含第三方程序集。SpaceCore 权威管理经验/等级/职业，Base 不重复保存 XP，真实 XP 结算仍关闭；GMCM 1.16.0 已完成可选 API、快捷键/重置/保存与本地化评估，当前无 Base 玩家配置需求，未接入且未建立空菜单。Automate 后续按需研究且不得绕过 Host 材料身份及权威事务。GMCM/Automate 不是 Base 当前依赖，SpaceCore 仅为 Base 必需依赖、不是 Core/Host 依赖；第三方类型不得进入 Core 或公共 Core 契约。
- Base 通过正式公共 API 使用 Core/Host（只读查询/资源/映射/事件及受限宿主操作），不直接访问 Core 内部状态、Host 内部事务执行器/恢复日志/可写存储，不自行复制遗传算法或多人权威逻辑；Base 可按职责直接接入自身负责的游戏玩法机制（SMAPI、游戏 API、Harmony、Content Patcher、StardewUI Continued、SpaceCore 等），但受保护游戏实体、遗传材料及联合状态修改不得绕过 Host 权威事务/身份/库存/恢复/联机权限。Content Patcher 数据驱动内容与自定义代码扩展分别经声明注册和启动回调/宿主 API 接入，定义与游戏资产分别注册。Base 可拥有独立玩法持久化数据（见 PERSISTENCE.md），但不得成为 Core 遗传领域状态或 Host 权威事务状态的第二权威来源。
- 第三方独立使用：Core 与 Host 应能够作为独立遗传学框架被第三方模组使用；第三方模组可不安装 Base，直接使用 Core/Host 正式公共能力提供自己的遗传资源内容、作物/物种扩展、育种玩法、遗传工程设备、UI、经济及任务系统，并遵守资源注册、内容冻结、公共 API、Host 权威操作及多人联机契约。Base 正式定位为官方基础拓展包（Official Base Expansion），与其他玩法拓展包处于同一架构层级，不承担向第三方提供通用玩法/持久化/网络/事务/插件框架的义务；不得将 Base 设为 Core/Host 正常运行的强制依赖；不安装 Base 不自动拥有官方默认遗传资源或玩法内容；仅使用 Core 独立领域能力的调用方不应被强制要求依赖 Host 或 Base。Base 使用的 UI、技能/职业等框架不得成为 Core/Host 强制依赖；B0.1–B0.3 已通过静态架构测试验证 Base 对 Core/Host 的正式契约引用、依赖方向、不复制 Host/Core/StardewUI 程序集及官方内容归属 Base，并自动化验证 Host 公共 API 获取、版本/能力检查、最终资产映射/内容注册、冻结后目录校验、UI 只读目录转换/本地化/访问门禁；Base manifest 必需依赖 StardewUI Continued、Host 与 SpaceCore（B5.1-R2 起 SpaceCore 最低 1.28.4），但 Core/Host 不新增任何 UI/技能/配置框架依赖，无 Base 时 Host 提供空资产兜底且可使用第三方自有内容包/最终资产条目/启动回调；B0.4 仅文档确认第三方内容与扩展边界，不新增依赖或公共 API；真实游戏加载、真实 Content Patcher、真实 StardewUI Continued UI、缺失依赖、完整安装可行性及第三方实机兼容仍待后续 B0.5 与实机验证，当前不得描述为已完成验证。
- 第三方玩法数据与兼容（B0.4 确认范围）：支持第三方配置物种、NPC 偏好、商店、获取来源、加工设备/产品规则、任务、经济规则及其他已开放玩法数据；NPC 偏好必须数据驱动，支持玩家自定义及 Content Patcher 扩展，允许配置 NPC 唯一标识、适用物种和物品类别、目标性状及偏好范围、偏好权重、好感修正、本地化反馈及发现条件；未配置 NPC 保持原有逻辑。支持配置能力不等于承诺提供所有第三方 NPC 的完整默认配置；不强制依赖 SVE、RSV、East Scarp 或 AI 对话模组，不因兼容性承诺提前增加未经确认的依赖。框架策略：SMAPI 必需；StardewUI Continued 为 Base UI 必需；SpaceCore 为 Base 科研技能与职业必需依赖（B5.1-R2 已接入，最低 1.28.4，Core/Host 不依赖、Base 不分发其程序集）；Content Patcher 为可选内容扩展（最终资产映射已有自动化候选）；GMCM 为可选配置界面（当前无玩家需求未接入）；Automate 随实际自动化玩法需求调查。复杂染色体结构工程、倍性编辑等暂缓内容不作为初版扩展承诺（B6.0 D12.3 已确认在 Core 合法性规则下支持跨物种等位基因编辑，取代此前“跨物种遗传工程暂缓”的旧范围）；第三方与 Base 共同遵守 Host 权威事务、材料身份、启动冻结与有效规则指纹约束。
- 扩展事件订阅仅在成功提交后获得通知，订阅者异常隔离且不能修改内部遗传状态；事件不持久化、不保证跨读档/重启重放，订阅者须自行按事务/事件身份去重并在需要时重新查询状态。

## 长期扩展边界
B0.4 确认开发从框架驱动转向玩法驱动：第三方玩法数据开放随实际玩法按需扩展，不提前建设通用玩法/持久化/联机/UI 基础设施；Base 初版不提供通用插件系统或通用玩法框架。初版暂缓复杂染色体结构工程与倍性编辑、复杂多原料性状组合、自定义烹饪配方、独立酿造系统、复杂动态市场、品种认证/市场声誉/育种竞赛/知识产权、独立通用任务引擎及动态新物种/新作物解锁（B6.0 D12.3 已确认在 Core 合法性规则下支持跨物种等位基因编辑，取代旧“跨物种遗传工程暂缓”；单等位基因载体/编辑/任务扩展边界见下 B6.0 节）；野生种质、采集物遗传及驯化、果树、林木、高级菌类、鱼类、动物、NPC 生育等长期扩展不属于当前冻结门禁；Alpha.2 正式开放范围仅 46 种常规作物，14 种野生植物模板与 16 条 `stardew.wild` 映射仅作为预留能力，普通野外采集运行时入口已于 Alpha.2 关闭，已有绑定野生材料兼容保留且不进行破坏性迁移，未来未经用户明确授权不得重新开放该入口。B5.2-R（2026-12-18）起独立遗传检测玩法延期，不再作为当前版本扩展/交付要求；遗传信息获取与展示统一由现有四档 `GeneticsVisibility` 契约控制，保留已有知识/观察/继承/贡献/检测基础能力与公共扩展边界，不新增检测插件接口、检测费用事务或存档字段；正常玩法知识获取经既有 Host 只读事件/资源公开 API 供 Base 使用，第三方仍可按同一公开契约扩展。
统一注册体系扩充基因、性状及物种库，不重复造轮子。Host 通过 SMAPI 读取最终资产（含 Content Patcher 修改结果）并映射到现有 `GeneticContentPack`，不自行解析其补丁格式；游戏资产与遗传定义分别注册。未来果树、普通树木、菌类、采集物、鱼类、动物、NPC 按实际生命周期适配，复用遗传与事务能力；普通作物、花卉、果树、普通树木、蘑菇、采集物、鱼类、动物及第三方新增物种仅作为扩展能力验证场景，本轮不实现具体物种游戏接入/内容/玩法；鱼类可按实际需求支持野生始祖、个体材料及鱼塘繁育，不强制复用 Crop 生命周期，不预先承诺原版鱼塘计数与个体身份的映射方案。机器复用宿主输入输出事务；Base 长期玩法方向见 BASE_DESIGN.md，官方默认遗传资源及玩法平衡归属 Base。第三方框架依赖及扩展分发策略见 ARCHITECTURE.md，不进入 Core。动态新物种须专项解决启动冻结、定义版本、资产、存档及联机，不得直接解除冻结。当前只核查必要契约，不提前建立通用机器、脚本或 UI 框架；Base B0.1–B0.3 已建立独立工程、最小运行基础、官方最小内容资产框架及 StardewUI Continued 最小 UI/只读浏览器（自动化验收候选，真实游戏、Content Patcher 与 StardewUI Continued 加载待验证），现状与目标差异见 ARCHITECTURE.md。

### B4-R/B4-R1 第三方玩法数据边界补充（2026-12-18；B4-R1 同步 D03/D04/D07）

- **已确认原则（D07，配置优先、API 补充、自动适配优先、显式覆盖兜底）**：通过最终资产及 Content Patcher 支持第三方 NPC 偏好、委托、品鉴、加工、来源映射、本地化等；Core 资源注册支持物种、基因、性状及未来群体；版本、命名空间、引用校验、冲突诊断、本地化回退须明确；内容缺失不得静默删除材料或历史；自动适配为后续增强、不阻塞 B5，不建设通用插件框架，不硬编码特定大型模组。
- **第三方 NPC 偏好/需求/委托数据**：未来 Base 官方玩法数据资产应允许玩家与第三方通过最终资产/Content Patcher 配置 NPC 唯一标识、适用物种/物品类别、目标性状与偏好区间、权重、好感修正、本地化反馈、发现条件及可选需求/委托来源；未配置 NPC 保持原版逻辑；不强制依赖 SVE/RSV/East Scarp 或 AI 对话模组，也不把第三方类型写入 Core 契约。当前尚未实现 NPC 配置资产、版本/引用校验、冲突诊断与本地化方案（B29/B30/B31）；Base 现有 `i18n/default.json`/`zh.json` 为静态文本，第三方物种在正式 UI 中缺翻译时 `GeneticsBrowserText.DisplaySpeciesName` 回退通用“Unknown species”，效果名回退短标识（B45），需在 B8 前按 D07 明确数据驱动本地化/回退约定，避免暴露内部 ID 或显示错乱；内容缺失不得静默删除材料/历史。
- **第三方物种与实验植株**：Host `HostBreedingBindingIndex` 以内容包声明的 `seedling` 角色物品与植株映射为实验植株能力依据；Base `WorkbenchContent` 当前只为官方 `BaseOfficialContent.SpeciesSlugs` 的 46 物种自动生成 `Data/Objects`/`Data/Crops` 实验植株内容。第三方物种可由自己的内容包提供实验植株物品/作物与 `seedling` 映射后参与 Host 育种；按 D07，标准第三方作物尽可能自动生成实验植株/育苗映射为**后续增强**（不阻塞 B5），特殊物种显式覆盖，不安全适配仅禁用对应能力，不硬编码特定大型模组；当前不自动为任意第三方物种生成内容，不改变 Core/Host 依赖方向。
- **第三方品鉴/加工/来源映射**：按 D07 通过最终资产/Content Patcher 扩展，支持范围/校验/回退约定，不强制安装额外内容模组；具体字段/版本与自动适配范围在 B7/B8/后续阶段设计；不得让 Base 内容缺失导致材料/历史被删除或暴露隐藏遗传信息。
- **外部种质来源（D03 原则批准，B8 前专项，不阻塞 B5）**：区分物种、同物种多命名初始群体与获取来源；仅新始祖生成受群体影响，已有材料及后代不按渠道重生成，群体不是遗传性状。Core 管理可选群体及生成规则，Host 验证群体选择及身份事务，Base 管理渠道映射，第三方可扩展；未配置群体保持既有默认行为与默认初始群体/指纹；来源差异配置属 Base 官方玩法 JSON/Content Patcher 资产。指纹、存档兼容、旧档回退、多人一致性、商店/渠道来源识别与防刷取需 B8 前专项设计与验证；不得绕过 Host 伪造始祖基因型；本轮不实现、不修改 Core/Host。**X02 状态更新（2026-12-19）**：同物种命名初始群体内容格式与第三方注册已自动化验收候选完成（见文末 X02 节），X03 已补充声明式来源映射内容包与解析层（见文末 X03 节，官方默认空映射），实际商店/奖励渠道玩法仍未实现。
- **C-01（已在 B4-R1 修复，自动化验收候选）**：工作台内容不再运行时读取磁盘 `assets/genetics.json`/Entry `breedingConfig`，统一通过 `BaseFinalContentProvider` 消费最终 `StardewGenetics.Host/GeneticsContent` 与 `StardewGenetics.Base/BreedingContent`，含递归保护、非法引用/缺失/冲突诊断、失效刷新与安全回退；Base Tests 8 项自动化模拟覆盖默认/最终种子映射与工作台配方编辑/合法第三方所有者覆盖/非法引用/重复加载与失效刷新/时序与递归；真实 Content Patcher/SMAPI 最终资产时序、第三方编辑实际生效与游戏内 `Data/Crops`/`Data/CraftingRecipes` 仍待 B10/专项实机验证。详见 ARCHITECTURE.md 与 REQUIREMENTS.md。
- **原版任务/委托扩展边界（D04）**：X03-A 原版普通交付任务/特别订单消耗安全已确认缺陷（Stardew Valley 1.6.15 程序集证据：`ItemDeliveryQuest`/`DeliverObjective`/`QuestContainerMenu`/`LostItemQuest` 等绕过 Host），现有 Host 契约无订单容器/托管与任务状态协调能力，按任务要求停止并提交设计建议，未修改 Host；X03-B Base 遗传委托在 B8 前采用原版兼容任务交互+Base 专有委托逻辑混合模式，优先复用原版任务/特别订单、长期/无期限才用最小 Base 状态、隐性需求不必创建任务、不建通用任务引擎；第三方/Base 委托不得绕过 Host 消耗/事务/权限。
- **无 Base 的 Core/Host 独立使用**：以上 NPC/物种/来源/任务扩展均不得使 Core/Host 反向依赖 Base 或第三方 NPC 模组；不安装 Base 的第三方仍可经正式最终资产/内容包提供物种/规则/映射并自行实现玩法；Base 的第三方兼容配置能力属于官方玩法数据，不建设通用插件/任务/持久化框架。真实 Content Patcher/第三方兼容实机验证仍集中 B10。

### B5.1 科研基础设施依赖与扩展边界补充（2026-12-18；B5.1-R2 SpaceCore 已真实接入）

- **SpaceCore 依赖/构建/分发策略（B5.1-R2 已接入）**：B5.1-R2 起 Base manifest 声明三项必需依赖：`StardewGenetics.Host`、`focustense.StardewUI`（最低 `0.6.4-unofficial-mushymato.1`）与 `spacechase0.SpaceCore`（最低 `1.28.4`，依据本地真实安装 1.28.4 manifest/程序集/反编译证据）。csproj 通过可配置 `SpaceCorePath`（默认 `$(GamePath)\Mods\SpaceCore`）引用 `<Private>false</Private>`/`<SpecificVersion>false</SpecificVersion>` 的 `SpaceCore.dll`，缺失路径由 `ValidateSpaceCoreReference` 明确报错；不提交机器绝对路径、不自行分发/下载 SpaceCore DLL，不复制到 Base 输出或包，Core/Host 与不安装 Base 的第三方仍完全不依赖 SpaceCore/Base；运行时缺依赖/版本不满足由 SMAPI 拒绝。技能注册、经验/等级/职业适配集中在唯一 Base 边界 `Gameplay/SpaceCoreGeneticsSkillAdapter.cs`（仅在使用时调用 SpaceCore 公共类型；纯配置/计划/预检/ID 契约/效果/图标布局在 `GeneticsSkillConfig.cs`/`GeneticsSkillRegistration.cs`）；真实 XP 结算仍关闭。`BaseArchitectureTests` 与 Production 边界测试已更新为 Base 必需依赖、Core/Host 独立、适配边界集中、受控引用与包不含第三方程序集，并保留其他有效约束。SpaceCore 1.28.4 程序集引用较新 BCL（`System.Reflection.Metadata`/`System.Collections.Immutable` 8.0.0.0）在 net6.0 Base 编译产生 2 个 MSB3277 统一警告（Base 不调用相关 API、不复制这些程序集），作为依赖环境警告记录。SpaceCore 技能页/UI/存档/分屏/联机实机待验收。
- **包与第三方程序集**：`scripts/package-dev.ps1` 保持严格打包白名单并纳入 `assets/sprites/genetics_skill.png/json`、校验 Base manifest 的三项必需依赖（SpaceCore 最低 1.28.4），禁止文件列表包含 `SpaceCore.dll`、`ContentPatcher.dll`、`GenericModConfigMenu.dll` 等第三方程序集；Base 不引用或分发 StardewUI、Content Patcher、GMCM、Automate 程序集，`SpaceCore.dll` 仅构建期按可配置路径引用且 `Private=false`；Host/Core 不反向依赖 Base 或第三方框架；既有 StardewUI Continued 复制官方 `IViewEngine` 契约源码方式不变。
- **第三方内容与延期项**：本轮不新增硬编码第三方模组适配，第三方作物/内容继续优先最终 SMAPI/Content Patcher 资产与明确所有者/命名空间/诊断（D07）；X02 来源化始祖、X06 自动适配、X04 Host 批量只读扩展继续延期，不作为 B5.1 开工/完成门槛。科研数据 v2/迁移/贡献与容量基础、技能配置/注册适配/本地化/图标与真实注册为 Base 内部玩法数据/资源（见 [PERSISTENCE.md](PERSISTENCE.md)），不开放新公共扩展 API；唯一已接线职业效果为育种家传统育苗成本（默认中性 1.0，见 B5.1 说明），其余效果延期。

### B5.3 科研成长配置、职业/技术扩展边界（2026-12-18，真实 XP 默认关闭；无新增第三方依赖或公共扩展 API）

- **配置优先（D07/D08）**：科研基础经验、实践基础/递减阈值/倍率/每日上限、真实经验与每日汇总开关、技术目标等级均位于 Base 官方最终内容 `StardewGenetics.Base/BreedingContent`（`assets/breeding.json` 的 `Progression`），仍可由 Content Patcher 编辑最终资产并支持失效刷新/非法回退默认值；不新增独立配置依赖、GUI 配置框架或通用成长框架。研究员/选育专家加成及旧职业方向倍率位于 Base 内部 `GeneticsSkillConfig.Effects`（严格校验范围，非资产可写）。默认 `RealExperienceSettlementEnabled=true`、`DailyPracticeSummaryEnabled=true`（Alpha R5-R2 恢复单人真实经验结算与每日实践汇总；多人远端写入仍以 `RealRemoteWritesEnabled=false` 冻结），第三方或整合包在多人/远端场景启用真实 XP 前仍须完成 B10/专项实机保存与联机验收。
- **扩展事实契约**：`ProgressionEngine` 接受内部 `ResearchFact(ResearchKind, FactKey, BaseExperienceOverride?)`；Commission 50–500、GeneEngineering 50–200 等仅保留最小契约并按配置范围校验，事件读取器不会从普通组合/注册/检测缺失合成它们；跨物种 250、稳定品种 300、等位基因 20 同。未来 B6/B8/B9 接入时必须复用稳定领域语义、实际发现者归属、全农场永久去重与单次网关，不新增重复经验/知识存储或直接调用 SpaceCore；不引入独立检测、通用任务引擎、独立经验事务或远端写入。
- **SpaceCore/配方边界**：SpaceCore 1.28.4 经反编译确认仅提供技能/职业/经验/自定义配方（无等级门槛原生配方注册）；Base 复用 SpaceCore 权威等级读取与原版 `player.craftingRecipes` 配方门控，工作台/人工杂交默认经验关闭时安全 0 级、启用后按配置（默认 1 级）解锁，零级普通科研可达 1 级；配方仅在允许时增补，不删除旧存档已学配方/设备/材料；种质库 F9 公共设施保持不限使用。其余技术等级仅配置/概览标记，不提前建设科技树、科研点数、等待队列或 B6。第三方不安装 Base 仍可独立使用 Core/Host；Base 不成为通用成长/技能框架，唯一第三方经验调用边界仍为 `SpaceCoreGeneticsSkillAdapter`。

### B5.3-R1 通用玩法策略第三方扩展边界（2026-12-18；Host 不依赖 Base/SpaceCore；不提供通用规则引擎）

- **无 Base 独立使用与第三方注册**：`IGeneticsHostGameplayPolicies` 仅使用 Host 自有公共契约（不引用 Base 类型/职业 ID/SpaceCore）；不安装 Base 的第三方可通过 `GetApi<IGeneticsHostGameplayPolicies>("StardewGenetics.Host")` 在启动窗口调用 `RegisterGameplayPolicies(ownerId, ...)`，以自身命名空间注册三类类型化调整策略（金币/材料/产出）及（玩法归属模组）基础规则；Host 自动冻结、稳定排序组合、校验范围/冲突/异常/溢出并记录日志；未注册任何基础规则/策略时所有既有育种/育苗/无性繁殖行为保持旧语义，旧 `HostBreedingRequest` 兼容且不强制第三方安装 Base。第三方策略仅返回 `HostGameplayPolicyAdjustment(decimal Multiplier, bool Active=true, string? Note=null)`，只能读取不可变 `HostGameplayPolicyContext`，不能注入脚本、任意事务修改或直接写背包/金币/遗传材料/存档；恶意同进程模组不被视为可被 Host 沙箱隔离。
- **操作/类别支持矩阵**：Nursery 支持 GoldFee/MaterialConsumption/OutputQuantity；ArtificialHybridization 支持 GoldFee；ClonalProduction 支持 OutputQuantity（原版机器基础产出/消耗由 Host 权威读取，禁止外部基础规则，仅接受调整策略）；范围可附物种/物品与人工繁殖模式条件；同类有效策略稳定乘法组合（输入最多 4 位小数、金币 0..10、消耗 0.01..4、产出 1..10、综合上限 1e6、消耗综合不低于 0.01），最终金币总额半值远离零一次取整，材料/产出固定 10^-12 精度余数；基础规则冲突（>1 匹配）直接拒绝而非优先级选取；无匹配策略保持基础规则；未注册基础规则但存在匹配策略时拒绝（`base_missing`）。
- **余数与恢复边界**：Host 扩展键 `gameplay-policy-remainders-v1` 由 Host 管理，按玩家/操作/资源或产物/策略组合与版本/基础值隔离，≤256 条、零清理、非零不逐出、容量满拒绝；跨天/存档读回保留、职业暂失冻结/恢复、配置或版本变化不继承；与金币/材料/产出在同一 Core 候选内提交，复用既有联合事务/恢复日志/保存门禁，不新建并行事务引擎；预览/失败/取消无副作用；无公共写 API 暴露扩展载荷。第三方内容/物种映射、CP 资产与物品 ID 等仍按 D07/既有最终资产机制；Base 官方规则/策略作为 Base 私有实现，不成为第三方通用框架依赖。
- **验证与门禁**：`B5R1GameplayPolicyTests` 覆盖无 Base/第三方命名空间组合、注册冲突/冻结/容量/失败关闭、策略异常/非法值/溢出/冲突日志、余数与恢复边界、旧接口防绕过、StartupApi 权限/客机/幂等；Production 996/996、Base 181/181、构建/打包/`git diff --check` 通过；真实第三方模组加载、真实游戏 Save/Load 时序、双机/分屏、SpaceCore 职业状态与 StardewUI 未实机验证，保留 B10/专项门禁；`RealRemoteWritesEnabled=false` 保持、不扩展 X01、基因工程师 B6 与遗传学家 B8/B9 等延期。

### B5.3-R2 定向收敛第三方与余数管理边界（2026-12-18；不改 Host 公共 API，仅 Core 兼容新增专用库存守卫）

- **余数生命周期与诊断**：Host 扩展 `gameplay-policy-remainders-v1` 的 256 条上限、规范编码与键隔离保持；活跃组合匹配的余数按原语义累计，当前未匹配/职业暂失/模组暂卸载/配置或版本变化仅视为可恢复冻结并保留（同一策略组合/版本/配置恢复时续用），现有契约不能证明永久失效，故绝不自动清理非零余额，无生效策略分支也不再删除当前基础组合键下非零条目（仅匹配评估归零可删除）。容量满继续 `host.gameplay_policy.remainder_capacity` 拒绝并在 Host 日志输出容量/目标/冻结条目诊断，不新增玩家 UI 或公共写 API；主动废弃余额的授权/范围/确认/不可恢复语义及维护入口未获确认，持续作为未决阻塞，第三方不得绕过事务或独立写盘清空扩展状态。
- **Core 受控克隆守卫收窄**：更正 R1 边界：`PhysicalInventoryGuard.ForPlan` 已恢复严格等量，普通库存计划/无关第三方调用/已绑定物品/异常恢复路径不得利用未绑定实体输出增加数量；仅显式调用新增 `PhysicalInventoryGuard.ForControlledClonalOutput` 的受控克隆两变更计划（来源槽消耗/减量 + 另一槽新克隆材料输出）可在已映射未绑定输出槽按计划增加数量，且必须有真实前置观察/指纹/绑定匹配。宿主附加状态回调只能修改 `Extensions`，不能修改生命周期/家系/授粉/日志等无关领域状态或绕过候选校验；既有非克隆/克隆旧重载签名不变，未新增第三方通用事务/管理框架。
- **验证与门禁**：Production 1005/1005、Base 181/181、Core/Host Release Rebuild 0/0、Base/Solution 0 错误与既有 2 个 MSB3277 警告、打包/JSON/i18n/`git diff --check` 通过；真实第三方模组加载、真实游戏保存崩溃窗口、双机/分屏、SpaceCore/StardewUI 与主动余数废弃维护语义仍待专项/B10 实机与用户确认；`RealRemoteWritesEnabled=false`、真实 XP/每日汇总关闭保持，不扩展 X01 或延期内容。

### B6.0 基因工程第三方扩展边界（2026-12-18，仅文档；未新增公共扩展 API）

- **D12.7 已确认边界**：第三方可不安装 Base 直接使用 Core/Host 合法能力；可自定义承载物、提取条件、费用/耗时/容量策略、合法兼容性与交互，但不得绕过合法性检查或直接修改权威状态。新增内容/策略沿用启动注册、所有者命名空间与冻结规则；Core 拥有承载物数据/编辑合法性与溯源，Host 拥有游戏集成/权威报价/资源/任务/事务；Base 只承载官方工作台/解锁/职业/默认内容/平衡，不成为通用玩法/任务/插件框架。真实 XP 与远端写入门禁保持关闭。
- **现行可复用扩展面**：内容包/最终资产 `StardewGenetics.Host/GeneticsContent` 的声明式注册类别（含现有 `Carriers`/`Recipes`/物种/结构/映射/生命周期等）与 `RegisterStartup` 启动回调、启动冻结/有效规则指纹；Host `IGeneticsHostGameplayPolicies` 允许无 Base 的第三方在启动窗口以自身命名空间注册受约束的金币/消耗/产出策略（仅现有三类操作，不能脚本/任意事务修改）；Core `CarrierService`/`OperationRegistry`/`OperationRecipes` 是整份 `GeneticRecord` 载体/通用操作原语，**不等于** D12.2 单等位基因承载物扩展契约，第三方不得据此宣称已可注册/使用工程承载物。
- **待批准扩展点（不构成承诺）**：① 单等位基因/空白遗传承载物内容定义与注册（离线/永久数据、一次性使用、来源字段/身份等价与旧 `Carriers` 兼容/隔离策略）；② 提取条件与合法兼容性（可提取材料角色、目标物种/结构/倍性/跨物种规则、载体匹配、冲突/缺失引用校验，不能绕过 Core 合法性或凭空生成等位基因）；③ 费用/耗时/容量策略（在现有 GoldFee 之外最小通用 `ProcessingDuration`/`OperationCapacity` 及工程操作/基础规则；第三方策略只返回受约束调整，不注入脚本、不直接写背包/金币/任务/材料/存档）；④ 交互/工作台扩展仅通过批准的 UI/内容契约，不新增通用 UI/插件框架；⑤ 任务持久化/查询/文件格式由 Host 权威拥有，第三方只读/受限调用，不暴露可写存储或第二套恢复/事务。承载物普通箱/堆叠、跨物种合法规则、策略枚举/API 版本/能力位、任务存储 schema 等待用户/架构确认（见 [BASE_DESIGN.md](BASE_DESIGN.md) 28.5、[API.md](API.md) B6.0）。
- **边界与验证**：无 Base 的第三方不得因 Base 的专属工作台/职业/内容被强制依赖；Base 官方策略/内容作为同一扩展面的使用者注册，不要求第三方安装 Base。安全归属按 Host 真实主机玩家/已安装所有者/启动冻结/权威事务校验；未知或冲突的自动化归属不默认派发。B6.0 仅归档需求，未修改扩展 JSON schema、模块加载、注册表、公共 API 或生产源码，未 build/test；第三方真实加载与兼容验收留 B6.1/B6.3/B6.5 与 B10/专项实机，不宣称已支持。

### B6.1 单等位基因承载物注册与扩展实现（2026-12-18，Core 自动化验收候选；E1–E7 已归档）

- **已实现注册面（Core）**：`IGeneticsRegistry` 追加 `RegisterInheritanceCarrier`、`RegisterInheritanceCapability`、`RegisterInheritanceCompatibility`，仅允许所有者命名空间 ID、冻结后 `Closed`、重复/非法定义/缺失物种或映射等位基因拒绝（`InheritanceCarrierDefinition(Id, ResourceId, BlankResourceId)`、`SpeciesInheritanceCapability(SpeciesId, ExtractionSourceRoles, EditableRoles)`、`CrossSpeciesInheritanceRule(Id, DonorSpeciesId, DonorLocusId, RecipientSpeciesId, RecipientLocusId, AlleleMapping?)`）；内容包/最终资产可选数组 `InheritanceCarriers`/`InheritanceCapabilities`/`InheritanceCompatibility` 经同一 `ContentPackLoader` 阶段注册并进入 `GeneticsCatalog`/`GeneticsCapability.InheritanceEngineering` 与（仅存在新定义时）`sg-effective-v2` 有效规则指纹；未填写时保持旧内容/规则指纹。第三方内容须声明自身物种能力与显式跨物种兼容，不能绕过 Core 合法性或凭空生成等位基因；`IgnoreSpeciesRestriction` 不用于工程跨物种校验。
- **E1–E7 边界与后续扩展点**：E1 空白载体为普通耗材、已装载为独立单等位基因 Core 模型（旧 `Carriers`/`CarrierService` 整记录语义保持且不被工程复用）；E2/E3 数值与空白载体内容由 Base 最终内容定义；E4 工作台并行槽/编辑容量分离、E5 普通箱/种质库容器、E6 Host 世界时间/时长取整、E7 Host 既有策略面扩展（工程操作/`ProcessingDuration` 乘法/`OperationCapacity` 整数加法分离目标/GoldFee 复用/载体消耗不可折扣）均留 B6.2/B6.3/B6.4 与 B6.5 版本契约（`0.3.0-alpha`）；Host 不识别职业 ID，第三方无 Base 可用合法 Core 能力，不暴露强制完成/直接改任务状态接口。承载物普通箱/库存/任务持久化与恢复白名单 schema 尚未实现/批准，第三方不得自行以 Host `ModData` 或独立存储冒充。
- **验证与门禁**：Core 注册/内容包/目录/命名空间/冻结/映射非法拒绝/缺失定义与规则指纹测试已新增（Production 1025/1025、Base 181/181、Core/Host Release Rebuild 0/0、Base/Solution 既有 2 个 MSB3277 警告、`git diff --check` 通过，详见 [TESTING.md](TESTING.md) B6.1）；Item 级真实内容包/第三方模组加载、无 Base 运行、策略枚举/API 版本兼容与实机仍留 B6.2/B6.3/B6.5 与 B10/专项，不宣称已支持。

### B6.1-R1 扩展兼容与 B6.2 接口前置（2026-12-18，Core 自审修复；Host/Base 扩展未改）

- **接口兼容风险记录**：`IGeneticsRegistry` 追加的 `RegisterInheritanceCarrier/RegisterInheritanceCapability/RegisterInheritanceCompatibility` 对自行实现该接口的外部模组构成源/二进制变更（仓内 `ScopedRegistry`/`ClosedRegistry` 已同步）；内容包新增 `InheritanceCarriers/InheritanceCapabilities/InheritanceCompatibility` 为可选字段，未填写时不改变旧 JSON/规则指纹；旧 `Carriers`/`Recipes`/`CarrierService`/`MaterialBindingCodec` 语义未变。R1-B 已恢复 `LifecycleService`、`CoreSaveState.Create/TryRestore`、`ProtectedSaveLoader.Load` 的旧二进制签名并新增含 `InheritanceDefinitionRegistry?` 的重载；既有 `GeneticsCapability` 枚举值未变、仅追加 `InheritanceEngineering=1<<11`；API 版本保持 `0.2.0-alpha`，未提前升级。
- **B6.2 第三方/策略前置（未实现）**：E7 要求扩展现有 Host 策略注册面（工程操作、`ProcessingDuration` 乘法、`OperationCapacity` 整数加法分离编辑/并行目标、复用 `GoldFee`、载体消耗不可折扣、保留旧接口语义/枚举值并新增能力标识），第三方可无 Base 使用合法 Core/Host 能力，不暴露强制完成或直接改任务状态接口，B6.5 统一升级 Core/Host/Base 依赖契约至 `0.3.0-alpha`（不承诺未经验证二进制兼容）。R1-C 建议 B6.2 新增的 Core 冻结方案完成/结果登记 API 属于公共契约扩展，需在 B6.2 批准后同步 Host API/能力位/任务 schema/策略枚举与内容包/第三方扩展边界；本轮不新增 Host 接口、不修改策略枚举/能力位；真实第三方加载/独立使用/旧二进制兼容仍待 B6.5/B10/专项验证。

## B6.2 工程扩展点增补（2026-12-19）

- **承载物/合法性**：沿用 Core `IGeneticsRegistry.RegisterInheritanceCarrier/RegisterInheritanceCapability/RegisterInheritanceCompatibility` 与 `RegisterBinding`（物种/物品角色映射）在启动注册窗/所有者命名空间/冻结规则内注册；`InheritanceCarrierDefinition.ResourceId`/`BlankResourceId` 作为游戏物品 ID 与 Host 物理观测/绑定对应；不新增平行注册框架；Core 继续校验定义/位点/等位基因/角色/副本/跨物种显式规则。
- **费用/解锁**：沿用 `IGeneticsHostPolicyRegistry`（经 `RegisterGameplayPolicies` 启动窗口）注册：`HostGameplayBaseRuleDefinition`（`HostGameplayOperationKind.Extraction` GoldFee 基础费用、`GeneEditing` GoldFee 基础费用与 `ModificationSurcharge` 每有效替换附加费用；仅基础规则支持 ModificationSurcharge）、`RegisterGoldFeePolicy`（工程 GoldFee 倍率调整，只作用于综合费用不减少承载物消耗）、以及新增 `RegisterEngineeringUnlock(HostEngineeringUnlockDefinition, Func<HostEngineeringUnlockContext,bool>)`（只读上下文、所有者命名空间/唯一 ID/上限 128/冻结后 Closed、异常 fail-closed）；无注册规则时解锁默认开放，未注册基础费用会因 BaseMissing 拒绝（不硬编码默认费用）。策略/解锁只能返回受约束结果或 bool，不得直接修改库存/金币/地形/存档/事务。
- **第三方无 Base**：第三方可不安装 Base 注册自定义承载物/定义/费用/解锁并通过 `IGeneticsHostEngineering` 使用合法工程能力；Base 后续以同一契约注册官方默认内容/解锁/职业策略，不成为 Host 通用框架/任务系统；不提前提供 B6.5 版本升级或强制任务/异步接口。

## B6.3 Base 官方内容/解锁/职业与第三方载体管理边界（2026-12-19）

- **Base 使用既有扩展面**：Base 不新增 Host 扩展机制；`BreedingContentPack` 最终资产配置工程费用/售价/配方与 Lv5/Lv8 阈值，`GameplayProfessionPolicies` 经 `IGeneticsHostGameplayPolicies`/`IGeneticsHostPolicyRegistry` 注册 7 基础规则、2 解锁规则与 2 条基因工程师 GoldFee 0.75× 策略（先解锁后费用，失败不注册费用规则以防绕过）；`assets/genetics.json` 使用既有 `InheritanceCarriers`/`InheritanceCapabilities` 阶段注册官方通用载体与 46 物种能力；不新增内容 schema 版本、不强迫第三方安装 Base。第三方仍可不用 Base 自定义载体资源/能力/费用/解锁/策略，需遵守所有者命名空间/启动冻结/上限/可见性；Host 不识别 Base/职业 ID。
- **载体管理/查询扩展点**：既有种质库 `SubmitGeneBankOperation` 扩展为同时支持普通材料与已装载载体（空白/普通物品/双绑定拒绝，普通材料路径兼容）；第三方若直接调用/实现 `IGeneticsHostGeneBank`，需适配新增的 `QueryGeneBankCarriers` 以及追加枚举值 `HostGeneBankReadStatus.InvalidRequest`（接口实现方兼容风险，留 B6.5 统一版本策略）。查询过滤只按四档 `HostEngineeringInfoVisibility` 暴露可见字段，隐藏字段不可筛选/不可旁路；第三方承载物亦须遵循相同身份/绑定/等价规则，不得用显示名称或自定义 ModData 伪造合并兼容。
- **容器/自动化/兼容边界**：载体批次转移白名单仅主机玩家背包/游标与合法普通箱，不向第三方自动化或特殊容器开放，也未提供绕过白名单的新公共接口；普通材料与第三方内容不被 Base 工程规则强制依赖（Base 不安装时 Host 仍可运行，无解锁规则默认开放、缺少基础费用规则则 `BaseMissing`）。不提前提供 B6.5 `0.3.0-alpha` 版本升级/兼容承诺；真实第三方加载/旧二进制兼容留 B6.5/B10/专项。自动化与模拟区分、未验证清单见 [TESTING.md](TESTING.md) B6.3。

## B6.5 扩展契约收敛与 `0.3.0-alpha`（2026-12-19）

- **版本/能力位**：`GeneticsApiVersion.Current`、Core/Host/Base 工程 `<Version>` 与 Host/Base manifest 统一 `0.3.0-alpha`；`HostApiCapabilities` 追加 `EngineeringCarrierProjection=1<<13`、`EngineeringPhenotypePrediction=1<<14`，第三方应通过能力位+接口空检查检测；Base 精确版本校验要求同步升级。不修改内容包 schema/阶段、存档/检查点/同步协议版本或第三方依赖。
- **第三方实现兼容**：`IGeneticsHostEngineering` 追加带默认实现的 `QueryPlayerCarriers`（旧自实现方可不补方法，调用返回 `Unavailable`/`host.engineering.carrier_query.unsupported`）；`HostEngineeringPreviewResult.PredictedPhenotype` 为 init 增量属性，旧调用方未读取时行为不变；新 `HostEngineeringCarrierQueryStatus/Filter/Entry/QueryResult` 与 `HostEngineeringPhenotypePredictionStatus/Value/Effect/Prediction` 为只读传输类型/枚举；种质库载体查询与黑盒可见性规则不变，仅内部复用同一遮蔽表。仍不承诺旧二进制兼容，第三方不得读取 Host `ModData` 绑定或猜测载体载荷/表型，须以 Host 只读投影与权威预览为准；无 Base 使用工程仍需自备基础费用规则与内容。
- **边界/验证**：不开放新写入能力、远端写入、批量提取、普通箱/指定槽位输出 UI、异步队列或第三方自动化；`RealRemoteWritesEnabled=false` 保持。自动化与未实机验证边界见 [TESTING.md](TESTING.md) B6.5 与 [API.md](API.md) B6.5。

## B7.0 第三方扩展三级架构与兼容边界（2026-12-19，仅设计归档；未实现；候选建议已被 B7-T01–B7-T10 与 B7.1 覆盖，保留追溯）

- **已确认原则（D13.7 / B7-D07）**：采用**默认适配、内容包适配、深度 API 适配**三级架构；优先实现默认适配与内容包扩展，深度 API 仅在 B7.0 调查契约需求，B7 不实现、不承诺。支持通过 JSON、Content Patcher 等适用机制扩展用途定义、权重、评价曲线、加工转换、感官描述及经济规则；缺失性状不得凭空生成（可选缺失重归一化、必要缺失不可评价、不把缺失当 0）；规则优先级 **玩家显式配置 > 物种或机器专用规则 > 分类通用规则 > Base 默认规则**；同优先级冲突必须确定性处理及诊断（同内容去重、不同内容 fail-closed 标冲突，不靠加载顺序）；不新增未批准依赖，不把 Base 变成通用插件/玩法框架，第三方不安装 Base 仍可独立使用 Core/Host（但不自动获得官方默认内容）。
- **推荐实现路径（待批准，未实现）**：默认适配由 Base 官方内容与 `EvaluationContent`（建议名）内置六类用途/四曲线/候选规则/四台原版候选机器（酒桶、罐头瓶、产油机、脱水机）；内容包适配建议 Base `AssetRequested` 提供 `StardewGenetics.Base/EvaluationContent`（`Dictionary<string, EvaluationContentPack>`，官方 owner 初始内容，Content Patcher 可 `EditData`/`Load`，`BaseFinalContentProvider` 类缓存/失效），owner 必须为已安装模组/内容包 ID，所有用途/曲线/规则 ID 命名空间化；每内容包上限（建议 ≤64 用途、每用途 ≤32 准则、每曲线 ≤16 阈值）、权重/参数/范围/EffectId 引用严格校验、缺失/损坏/冲突诊断、本地化回退（复用 `GeneticsBrowserText` 的未知键/未知物种回退，不把隐藏内部 ID 暴露为玩法文本）。加工转换规则仅可引用已注册的 Core 效果或已注册加工表型键，不得在内容包凭空定义遗传效果/等位基因；经济规则受硬上限夹取，不允许内容包绕过上限/数量守恒/事务/可见性。评估内容资产真实 CP/SMAPI 最终资产读取时序、条件/多包冲突与第三方实机加载均在 B7.4/B7.5 自动化 + B10/专项验证，**当前无实现、未验证，不承诺兼容完成**。
- **深度 API 契约需求（只调查，不在 B7 实现）**：若未来第三方 C# 模组需要自定义评价曲线/评价器、感官描述模板或第三方机器加工适配器，契约至少需明确：所有者命名空间与启动冻结注册、版本化 schema/能力位、只读评价/上下文输入（不暴露写存储/材料内部对象/跨玩家数据）、校验回调与异常隔离/fail-closed、可见性过滤输出（不可返回受限基因型/条件/Contributors）、加工机器适配器的输入/输出/事务边界（不得直接改受保护实体/库存/金币/Core 状态，须走 Host 权威事务/批准接口）、幂等/恢复/权限/存档兼容、第三方无 Base 时只能使用 Core/Host 既有能力而非 Base 专属扩展。不得为尚未验证的第三方兼容性作完成承诺；不建通用脚本/插件框架。
- **兼容性矩阵（B7.0 调查结论；非实现/兼容验收）**：

| 对象/路径 | 现状/证据 | B7 计划/边界 | 验证状态/承诺 |
|---|---|---|---|
| Base 官方六用途/四曲线/默认四台候选机器 | 当前无实现；官方资源 46 物种/3 结构/18 效果中无果胶/硬度/含水量/含油量/干物质/风味/苦味等 | B7.1 规则/数据、B7.3 加工/经济默认适配（待批准） | 未实现、未验证；不承诺当前可用 |
| 第三方 genetics.json（Host 最终资产） | Host `SmapiContentDiscovery`/`ContentPackLoader` 已支持 Host 最终资产与启动冻结，真实 CP 时序未实机 | 复用既有 Core/Host 注册通道扩展物种/效果/性状/映射；不把 Base 评价/加工/经济规则塞入 Core 遗传规则 | 既有自动化候选，真实 CP/第三方加载未实机 |
| Base `EvaluationContent` 内容包/Content Patcher | **B7.1 已新增** `assets/evaluation.json`/最终资产 `StardewGenetics.Base/EvaluationContent`、严格校验/隔离/优先级/冲突诊断/默认回退；模拟 CP 字典编辑测试通过 | B7.1 实现默认六用途规则、经济配置契约、加工映射待定契约；真实 CP 编辑/加载时序与多包冲突待实机验证；B7.3 再扩展加工/经济 | 自动化验收候选（Base 239/239）；真实 CP/第三方加载未实机，不承诺兼容完成 |
| 原版 AutoLoader（自动上料箱） | 原版 `Chest.CheckAutoLoad`/`AttemptAutoLoad` 调 `performObjectDropInAction`；当前 Host 受管输入要求玩家槽位证明→fail-closed | 普通物品保持原版；已带加工标记物品未安全适配不得半传递/错误堆叠；不纳入默认加工适配 | 未实机验证；当前不是受管材料可用兼容 |
| Automate（本地未安装；公开 develop 源码核对） | `DataBasedObjectMachine.SetInput` 用 `AttemptAutoLoad(chest.Inventory, Game1.player)`，`GetOutput`/`TryPushOutput` 直接读 `heldObject` 推箱，绕过玩家槽位/原版收取；当前 Host 受管输入在 `FindPlayerSlot` 失败→阻断 | **B7-T08 最终决策：仅非冲突兼容**——不开发专用适配器、不调用 Automate API、不新增依赖、不主动接入遗传材料自动化加工/加工品自动化提取；普通物品自动化正常；不得丢遗传数据/错堆/复制/破坏数量守恒；必要仅最小安全防护；不安排 Automate 集成专项 | 未安装、未运行、未兼容验证；不得声称已兼容 |
| 其他第三方/自定义机器 | `Data/Machines` 可扩展，未逐一调查；Core/Host 无通用第三方机器加工表型事务 | 仅通过显式配置/后续深度 API 才可能适配；无法安全适配保持普通物品原版/已标记物品 fail-closed；不硬编码大型模组 | 未验证；不承诺 |
| Content Patcher（真实模组） | Host 已有最小就绪信号/最终资产自动化候选；Base 新 `EvaluationContent` 尚未实现 | 复用最终资产/CP `EditData` 模式；版本/冲突/条件/加载顺序需真实环境验证 | 既有部分仅自动化候选，B7 新资产未实现/实机未验证 |
| StardewUI Continued | Base 已接 0.6.4-unofficial-mushymato.1（现有 UI 自动化候选，实机待 B10） | B7.4 复用现有视图/组件/PerScreen/本地化，不新增框架依赖 | 既有 UI 未实机；B7 UI 未实现 |
| SpaceCore | Base 必需依赖最低 1.28.4；仅现有技能职业适配；真实 XP 关闭 | B7 **不新增**品鉴技能/职业/等级/XP；不把 SpaceCore 引入 Core/Host 或评价引擎 | 既有注册自动化候选；B7 不接入新技能/XP |
| GMCM | 已评估未接入（无玩家配置需求） | B7 不接入、不建空配置菜单；本地显式规则若需配置界面另行评估 | 未接入 |
| 多人客机/远端自动化 | 现有 Base 只读同步，Host 远端写入关闭；Host 机器要求主机本地玩家 | B7 单人/主机先行；客机只读/主动品鉴与远端加工写延期待批，`RealRemoteWritesEnabled=false` | 未验证、不开放远端写入 |

- **B7.0 验证边界**：以上均为调查/设计结论，B7.0 未修改任何内容 schema/Base 资产/Host 能力/CP 兼容代码，未运行真实游戏/CP/Automate/第三方加载测试；推荐内容契约/字段/上限/深度 API 均待 29.6 批准与 B7.1/B7.3/B7.4 实现验证。详见 [BASE_DESIGN.md](BASE_DESIGN.md) 29.2-G/29.4/29.6、[TESTING.md](TESTING.md) B7.0、[API.md](API.md) B7.0。

## B7 最终第三方兼容决策与 B7.1 `EvaluationContent` 契约（2026-12-19，B7-T01–B7-T10 覆盖 B7.0 候选；B7.1 自动化验收候选）

- **最终兼容边界（B7-T05/T08/T10）**：正式支持默认规则及 **JSON、Content Patcher** 配置扩展；**第三方 C# 深度评价 API 暂不开放**（B7 不实现/不承诺）。允许玩家及第三方内容包配置新增性状、评价规则、加工表型转换及经济规则，评价引擎不硬编码固定感官性状白名单（EffectId 必须存在于冻结 Core 目录或经校验的已知效果集）；延续现有第三方作物默认遗传资源机制，不要求第三方修改 Base 原始文件，不新增默认遗传性状/不批量扩充 46 物种资源。第三方机器规则配置**不代表**自动获得安全加工事务能力；其他未验证自动化及第三方机器路径继续保持安全门禁。**Automate 仅要求非冲突兼容**：不开发专用适配器、不调用 Automate API、不新增 Automate 依赖、不主动接入遗传材料自动化加工、不主动接入加工产品自动化提取；普通物品自动化保持正常；不得导致遗传数据丢失、错误堆叠、复制或数量守恒破坏；必要时仅提供最小安全防护；不安排 Automate 功能集成专项。真实 Content Patcher/Automate/第三方机器与内容包加载仍未实机验证，自动化测试不替代兼容验收。
- **B7.1 已落地内容契约**：新增 Base 独立最终资产 **`StardewGenetics.Base/EvaluationContent`**（`StardewGenetics.Base/assets/evaluation.json`，`WorkbenchContent.OnAssetRequested` 以 Medium 优先级提供 `Dictionary<string, EvaluationContentPack>`；Content Patcher 可 `EditData`/`Load` 编辑最终字典而无需修改 Base 原始文件；B7.1 未新增独立 `Saves` 键/同步协议/第三方依赖）。字段与校验：`FormatVersion=1`、`OwnerId`、`Version`、`GradeThresholds`（OrdinaryMin/GoodMin/ExcellentMin/OutstandingMin，默认 4000/6000/8000/9500，严格递增 0<…≤10000）、`Rules`（每包 1..256 条；`RuleId` 必须使用 owner 命名空间且包内唯一；`UseId`；`Layer` 可显式或按匹配约束推断：`BaseDefault`/`Category`（Categories/ItemIds/ProductKinds 匹配） /`SpeciesOrMachine`（SpeciesIds/MachineIds 匹配），`PlayerExplicit` 保留给本地玩家显式规则、不允许内容包冒充；`SubjectKinds` 限定原材料/加工产品；`Criteria` 1..32 条，EffectId 不得重复且必须在已知效果集，Weight>0 且 ≤1,000,000，Missing 必填 Optional/Required，Curve 参数严格绑定类型、幅度上限 ±1,000,000，四种曲线类型 `Positive`/`Inverse`/`Optimal`/`Threshold`（Threshold 1..16 点、严格递增 UpTo 且末尾必须 `UpTo:null` 兜底、分数 0—10000）；未知字段/未知枚举/重复/超限/非法类型一律整包隔离）、`EconomicEffects`（八项上限必填、缩减 0—0.95、增益 0—10、`ApplyProcessingTimeReductionToCrossDayMachines` 必须 false；官方 Base 包必须提供，第三方可选；本轮仅配置契约不执行）、`ProcessingMappings`（待定契约仅允许 `ContractVersion=0` 与 `Status="PendingB7.3A"`，未知字段/其他版本/状态拒绝；官方 Base 包必须提供；**本轮不实现加工映射字段/转换执行器/加工数据/Host 扩展**）。评价内容、加工数据、品鉴持久化分别独立版本化；内容 Schema 更新不强制修改 Core/Host 公共 API，B7.1 未修改 Core/Host 公共源码/契约/能力位。
- **B7.1 校验、隔离与回退**：`BaseEvaluationContent`（加载 `assets/evaluation.json`、`ParseAsset`、`ParseFinalAsset` 字典 JSON）与 `EvaluationContentValidator` 按 owner 排序校验、诊断排序确定、非法包整包隔离（不影响其他合法包），`EvaluationContentProvider` 缓存最终资产、`AssetsInvalidated` 失效刷新、递归保护、加载失败/官方 Base 包缺失或非法时使用内置默认官方规则（与合法第三方包合并）并输出诊断；`EvaluationRuleSet` 暴露独立规则指纹（`sg-eval-rules-v1:`）、Packs、EconomicEffects（含 `OfficialEconomicEffects`）、ProcessingContracts；未知效果目录时规则集标记不可信，不产出评价。规则优先级（高层覆盖低层，同层规范内容一致去重、不同冲突 fail-closed 且不回退）：`PlayerExplicit` > `SpeciesOrMachine` > `Category` > `BaseDefault`。默认官方包六用途规则使用既有官方效果，不新增遗传效果/等位基因；`ProcessingMappings` 仅 `PendingB7.3A` 占位待 B7.3-A 调查确定字段。
- **缓存与只读 API 边界**：评价缓存仅 Base 进程内有界 LRU（默认 512、上限 1024），由规则指纹/显式规则指纹/主体结构（无 MaterialId）/规范表型向量/用途/权威/展示精度/显式开关/存档范围键控；资产失效/规则重载/存档切换清空，不持久化、不跨存档；四档 `GeneticsVisibility` 投影对 Hardcore 无 `PhenotypeValues` 返回 `HiddenOrRestricted`（不泄露分值/等级/贡献/诊断/来源），`MissingTrustedInput` 区分不可用/客机未确认权威。全部评价类型为 Base internal（非公共 API），不建立第三方插件/脚本/通用框架；B8 NPC 偏好与 B9 商业评价后续复用同一评价引擎。
- **记录与未验证**：B7.1 默认资产/JSON/CP 字典结构测试、非法内容隔离、自定义性状、缓存/失效/存档隔离、四档可见性与门禁自动化已通过（详见 [TESTING.md](TESTING.md) B7.1：Production 1082/1082、Base 239/239；Core/Host/Base/Solution Release 构建 0 错误）；**真实 Content Patcher 条件/加载时序/多包冲突、真实游戏内 Base 最终资产读取、Automate/第三方机器/内容包、StardewUI 与双机均未实机验证**；B7.2 原版食用品鉴/个人记录、B7.3-A/B/C 加工/经济、B7.4 UI、B7.5 收敛未开始。

### B7.2 `EvaluationContent.Tasting` 扩展（2026-12-19，自动化验收候选；内容 Schema 兼容扩展）

- **配置字段**：B7.2 在 `EvaluationContent` 内容包兼容增加可选 `Tasting`（`EvaluationTastingConfig`）：`{ "SensoryEffectIds": ["<已知效果ID>", ...] }`，其余字段未知拒绝。`SensoryEffectIds` 非空、1..64 项、必须存在于冻结/已知效果集、字符串有效、不可重复；官方 Base 内容包必须声明（默认仅现有 `StardewGenetics.Base.effect.sweetness`/`acidity`/`aroma`/`spiciness` 四项，不新增遗传效果/性状/物种），第三方内容包可选并可声明额外已注册/扩展效果；校验通过的合法包感官效果以并集进入 `EvaluationRuleSet.TastingSensoryEffectIds` 并参与规则集指纹，非法包按 owner 整包隔离诊断，官方包缺失/非法仍回退默认并合并合法第三方包。Content Patcher 可继续编辑最终 `Dictionary<string, EvaluationContentPack>`（包括 `Tasting`），原始文件不被修改；`EvaluationContent` 独立版本化（`FormatVersion=1` 兼容扩展、未知字段/错误版本拒绝），不强制改 Core/Host 公共 API，不开放第三方 C# 深度 API。
- **引擎/投影扩展**：`TastingSensoryProjector` 只读取 `TastingSensoryEffectIds` 与冻结目录效果范围（`TastingEffectRanges.FromCatalog`）生成粗粒度感官档位；自定义效果无需修改引擎，只要合法注册效果、在 `Tasting.SensoryEffectIds` 声明并在目录提供有效范围；本地化可提供 `tasting.sensory.<short>.<band>` 专属文案，缺失时使用 `trait.effect.<short>`/短标识与 `tasting.band.<band>`/`tasting.sensory.generic` 通用回退；缺失/无范围不虚构描述。B7.2 不新增默认性状、不实现加工映射/经济执行/深度 API/Automate 集成；自动化覆盖官方资产、非法 Tasting 配置隔离、第三方 Tasting 并集与自定义 umami 投影/回退（B7.2-R1 后 Base Tests 284/284、Production 1085/1085，详见 [TESTING.md](TESTING.md) B7.2/B7.2-R1）；真实 Content Patcher 编辑/加载与第三方内容包实测仍未实机验证。B7.2-R1 不改变 `Tasting` 内容 Schema，不开放第三方 C# 深度品鉴 API；第三方动态 `Item.canStackWith` 扩展不受支持：运行期检测到 `Item.canStackWith` 上非 `StardewGenetics.Host` owner 的 Harmony 补丁、Host 已知前缀缺失或未绑定克隆探针不符时仅关闭该次品鉴记录（普通食用与 Host 消耗不变）；绕过 Harmony 的 MonoMod/原生 detour 或特殊实例动态规则无法可靠识别，需移除冲突补丁或专门适配后再评估。


## B7.3-A `ProcessingMappings` v1 加工规则契约与第三方扩展边界（2026-12-19，自动化验收候选；不改公共 API/不加依赖）

- **正式扩展**：复用 `StardewGenetics.Base/EvaluationContent`（`assets/evaluation.json`，`AssetRequested` Medium 提供 `Dictionary<string, EvaluationContentPack>`，Content Patcher 可 `EditData`/`Load` 编辑最终字典）。`ProcessingMappings` 由旧占位正式扩展为 `{ "ContractVersion":1, "Status":"Active", "Rules":[ProcessingRuleConfig...] }`；`ProcessingMappings` 对官方 Base 包必填、第三方可选，未知字段/错误版本/状态整包隔离；每条规则 `RuleId` 必须 owner 命名空间且包内唯一、`RuleRevision?`（默认包 Version，独立版本）、`Layer?` 推断或显式（`SpeciesOrMachine` 需 MachineIds/SpeciesIds/SourceItemIds；`Category` 需 ProductKinds/Categories 且无机器/物种/来源物品约束；`BaseDefault` 可无约束或携带适用机器/产品/来源约束作为低优先级默认回退，官方 9 条默认规则均为此层并保留机器/产品/葡萄干来源约束；内容包禁止 `PlayerExplicit`，玩家显式规则仅作本地纯逻辑参数传入并优先）、约束列表/输出 1..16/输入 1..16（WeightedCombine 2..16）/操作参数/输出范围/权重/缺失策略/接受范围/产品经济效果 ≤8/机器一次性效果绑定严格校验；所有输入与输出 EffectId 必须存在于已知效果集（冻结 Core 目录 + 合法注册/扩展效果），引用未注册效果隔离整包并诊断。
- **旧内容包兼容**：B7.1/B7.2 旧占位 `{ContractVersion:0, Status:"PendingB7.3A"}`（不声明 Rules）继续合法，解释为无实际加工规则（RuleCount=0），旧内容包的评价规则、经济上限契约、Tasting 感官配置与缓存/回退不受影响；省略 `ProcessingMappings` 的第三方内容包保持合法；旧占位声明 Rules/错误状态仍拒绝。官方当前资产为 v1 Active（9 条默认规则，四机器/九产品，完整初始系数见 [BASE_DESIGN.md](BASE_DESIGN.md) 32.6，B10 待平衡）；官方包缺失/非法时内置默认包（含默认加工规则）安全回退并与合法第三方包合并；规则集指纹包含加工规则与 RuleCount。
- **优先级/冲突/隔离**：`PlayerExplicit > SpeciesOrMachine > Category > BaseDefault`，同层规范内容（含 RuleRevision）相同去重按 OwnerId/RuleId 字典序选代表并诊断，不同内容冲突 fail-closed 返回 Conflict 且不回退低层，诊断与内容包/规则加载顺序无关；非法内容包按 owner 整包隔离诊断；规则内容/缓存随 `EvaluationContentProvider.Invalidate`/`AssetsInvalidated` 失效刷新。B7.3-A-R1 后官方默认加工规则为带适用约束的 BaseDefault，第三方具体物种/机器规则（SpeciesOrMachine）、类别规则（Category）与玩家显式规则可自然覆盖，同级真实冲突仍拒绝，不新增第五级或特异性排序；B7.1 评价规则层级语义未改。
- **经济上限配置权限（B7.3-A-R1 结论）**：官方八项默认上限是官方 Base 包 `EvaluationContent.EconomicEffects` 内容数据（默认 0.30/0.50/0.50/0.30/0.25/0.50/0.50/0.50 保持），不是引擎硬编码技术上限；玩家可通过既有最终资产/Content Patcher/本地 JSON 配置在技术安全范围内调整（不新增 UI/全局配置契约）；技术安全上限为 B7.1 契约缩减 0..0.95、增益 0..10、隔夜时间豁免必须 false（校验器与引擎 EffectiveCap 双重夹取）；`min(玩家控制的官方上限, 规则所属包上限)` 允许第三方包合法降低自身上限、阻止第三方单方提高全局上限；B7.1 既有 PlayerExplicit 评价规则优先级保持；独立专用经济上限显式配置/授权契约或 UI 未在既有设计内，如需须另行审批。
- **第三方能力**：支持第三方作物规则、第三方 ProductKind/机器 ID 声明/自定义合法注册效果引用、JSON 与 Content Patcher 最终资产编辑。**配置机器规则不代表机器获得安全加工事务支持**：不自动接管第三方机器、不开放第三方 C# 公共 API（全部 Base internal），不新增依赖，Automate 仅保持非冲突兼容（无专用适配器/API 调用/功能集成），未验证机器/自动化不启用真实遗传加工；B7.3-B Host 最小事务协作已按 B7.3-S 暂缓且未实现，未来恢复须重新审批；`ProcessingMappings` 纯逻辑配置保留但不启用真实加工。真实 Content Patcher 加载时序/条件与第三方机器/自动化未实机验证。

### B7.3-S 加工运行时暂缓后的第三方扩展边界（2026-12-19，仅文档；无 Schema/API 变更）

- **配置与纯逻辑保留**：`StardewGenetics.Base/EvaluationContent` 最终资产及其 `ProcessingMappings` v1 Active 契约、官方 9 条带机器/产品/来源约束的 `BaseDefault` 默认规则、第三方合法效果/ProductKind/机器 ID 声明、严格校验/整包隔离/四级优先级/缓存失效与 CP 最终字典编辑模拟全部保留，本轮未修改 Schema、校验、默认规则或资产；第三方配置与测试继续有效。
- **配置不等于运行时支持**：按 B7.3-S 用户最终决策，B7.3-B（Host 通用受保护物品机制、提供者注册接口、Host 公共 API 加工扩展、实际 modData 写入、真实堆叠/拆分/流通保护、联合加工事务扩展）与 B7.3-C（加工品实际经济效果、加工时间/额外产量、加工品食用品鉴）暂缓且未实现；`ProcessingMappings` 仅作为纯逻辑规则/内容配置保留，不启用真实机器/库存/经济/品鉴行为。未新增运行时开关、配置项、Harmony 补丁或第三方 C# API；既有原材料评价/品鉴及遗传材料保护行为不变。
- **第三方边界与自动化**：加工配置规则不自动接管第三方机器，未验证机器/自动化不启用真实遗传加工；Automate 仅非冲突兼容（不开发专用适配器、不调用 Automate API、不新增依赖、不主动接入遗传材料自动化加工或加工品自动化提取，普通物品保持原版，必要仅最小安全防护）。B7.4 继续开发但排除加工产品专属界面及交互，可继续使用 B7.1/B7.2 既有最终资产/CP 契约；真实 Content Patcher 条件/加载时序/多包冲突与第三方加载仍未实机验证。
- **历史方案冻结**：B7.3-B-T01–T03 已批准架构方案仅作历史设计记录保留并冻结实施授权；T04 尚未确认、不得记为已批准；未来恢复 B7.3-B 须重新核查设计/代码基线并重新审批。
- **验证边界**：本轮仅文档修改；Production Tests 1085/1085 与 Base Tests 340/340 为沿用 `eb97d64` 的上一轮验证基线（本轮未重新运行，不是本轮重新验证结果）；实际执行只读边界扫描、`git diff --check` 与 diff 范围检查。版本 `0.3.0-alpha`、三项门禁 false 保持；权威状态见 [REQUIREMENTS.md](REQUIREMENTS.md) B7.3-S、[ROADMAP.md](ROADMAP.md) B7 最终决策与阶段计划与 [BASE_DESIGN.md](BASE_DESIGN.md) 32.9。

## B7.4 第三方用途、性状与评价规则的 UI/预测扩展边界（2026-12-19，自动化验收候选；无 Schema/公共 API/依赖变更）

- **继续复用 `EvaluationContent`**：用途、曲线、权重、等级阈值、感官配置、经济/加工契约仍仅来自 `StardewGenetics.Base/EvaluationContent`（`assets/evaluation.json` 最终资产，Content Patcher 可编辑），无第二套用途配置资产。B7.4 未修改 `EvaluationContent` Schema、校验规则、默认资产或 `ProcessingMappings` 契约；B7.3-A 纯逻辑与 56 项测试保留，B7.3-B/C 保持暂缓。
- **动态第三方用途与性状**：材料详情、Codex/GeneBank 用途筛选选项按当前有效 `EvaluationRuleSet.UseIds` 动态生成（官方六用途优先，第三方合法用途按显示名/ID 确定性追加），本地化回退短 ID；第三方合法评价曲线/权重/缺失策略经既有引擎参与详情、筛选、排序与 `EvaluationAdvisor` 建议；`UseEvaluationPresenter`/`EvaluationAdvisor` 使用 `GeneticsBrowserText.EffectName` 回退，不硬编码固定用途数量或性状白名单；第三方规则引用合法注册/扩展效果时自动进入多用途展示与预测（预测聚合仍以 Core 枚举/模拟产生的真实候选表型为准）。规则重载/资产失效后 UI 选项重建，被移除用途安全重置为全部用途。
- **类别/物品/物种约束边界**：B7.4-R1 起，材料详情（`CodexRuntime`）、种质库（`GeneBankRuntime` 注入 `categoryResolver`）、工程材料选择（`EngineeringRuntime` 写入 `EngineeringMaterialEntry.SubjectCategory`）与品鉴运行时统一通过 `TrustedItemCategoryResolver` 从真实 `Item.Category` 或 `QualifiedItemId` 对应原版 `Data/Objects` 定义类别解析并映射（`-80 flower/-79 fruit/-75 vegetable/-81 greens`，其它/未知为 null），显式可信类别优先；仅当类别缺失/空白且物种为 Base 官方花卉物种时保留 `flower` 回退，未知/缺失不猜测、回退 BaseDefault 或 `NotApplicable`。Codex 历史知识条目（物种/性状/基因型等）不保存物品 ID/类别，预测候选无物品身份/类别，这些场景下第三方类别规则除官方花卉回退外可能解析为 `NotApplicable`（安全降级、不入数值分布）；如需全界面类别一致需未来独立审批 Codex schema/来源 ItemId 或预测类别投影，本轮不修改存档/公共契约。需要完整类别匹配的第三方内容可在支持类别解析的界面使用 `Categories`，或在 Codex/预测场景使用物种/物品/效果约束。Codex 物种/性状等条目无可信表型数值时显示 `MissingTrustedInput`，不虚构表型。B7.4-R1 的可见分值排序规则（可见等级→同等级合法可见精确分值→无可见分值/grade-only 稳定后置→无可见等级稳定后置，隐藏分值不参与）同样适用于第三方用途与规则。
- **预测与工程扩展边界**：育种预测仅在现有预测契约给出可信候选基因型与概率时聚合用途评价（候选用途评价上限 64，超出部分计入未知质量并标注截断；不重写 Core 繁殖算法、不扩大 `PredictionMaxCombinations` 语义）；工程预览仅消费 Host `PredictedPhenotype=Known` 的 Before/After 表型，第三方评价规则可改变对比结果但不能绕过 Host 可见性（Hard/Hardcore Host 返回 Restricted 时仅提示受限）。不预测加工产品经济/售价/时间/产量/恢复或加工品表型继承。
- **玩家显式规则与校验/缓存缺口**：B7.1 `PlayerExplicit` 纯逻辑优先级与同层去重/fail-closed 保持，`MaterialEvaluationPresentationOptions.ExplicitRules/AllowPlayerExplicitRules` 可透传；当前 Base 无第三方/玩家显式规则的合法内容资产、全局配置或游戏内选择入口，本轮不新增编辑器或授权系统，不能将纯逻辑能力描述为已可游戏内启用。内容规则非法/不可信/加载失败时材料详情/图鉴/种质库安全降级（受限/缺少可信输入/无评价分组），不破坏普通浏览/存取；评价缓存仍为进程内有界 LRU，规则指纹/存档范围失效；真实 Content Patcher 最终资产加载、第三方包冲突与真实 StardewUI 渲染仍未实机验证。

## B7.5 集成封板的内容扩展与兼容性边界（2026-12-19；无 Schema/公共 API/依赖变更）

- **第三方内容契约保持**：`StardewGenetics.Base/EvaluationContent` 仍为唯一评价内容最终资产（`Dictionary<string, EvaluationContentPack>`，官方 Base owner + 第三方 owner，Content Patcher 可编辑），字段/严格校验/整包隔离/官方默认回退规则未改；本轮仅调整校验顺序为优先校验官方 Base 包，避免内容包超过 256 上限时官方包被第三方 key 挤掉导致规则集不可信，并保持确定性输出。合法第三方用途/性状/规则/权重/曲线/阈值/感官配置/经济与加工配置仍按既有入口进入评价、筛选、排序、改良建议与预测；未新增默认遗传性状/46 物种资源修改/任意脚本执行能力；玩家显式规则仍仅有内部纯逻辑透传、无游戏内入口。
- **精度与安全细节**：`EvaluationAdvisor` 建议目标/阈值文本改为规范化精确十进制（不再 4 位小数舍入），避免第三方曲线/阈值配置出现误导性显示；阈值/正向/反向/最优建议仍受效果合法范围可达性约束，最优不产生虚假建议，缺失性状不产生数值目标；无效/未知效果/未知字段/重复/超限内容包继续按 owner 隔离并诊断，单个非法包不影响官方与合法第三方包（必要时回退官方默认）。
- **Content Patcher / Automate / 多人**：最终资产请求（`AssetRequested`）与失效刷新（`AssetsInvalidated` → `EvaluationContentProvider.Invalidate`/`EvaluationService.NotifyRulesChanged`/活动视图刷新）自动化路径保持通过，但真实 SMAPI/Content Patcher 加载时序、多包冲突与实机兼容仍未验证，不宣称 CP 实机通过。Automate 仅非冲突兼容：B7 新增代码无 Automate API/适配器/依赖/主动加工接入，普通物品原版行为与 Host 受管遗传材料消耗保护未改；真实共存验证列入 B10。多人不新增协议/共享快照字段，客机评价输入不可用（`MissingTrustedInput`/GeneBank 用途筛选排序隐藏）、不执行远端品鉴写入。详见 [REQUIREMENTS.md](REQUIREMENTS.md) B7.5、[TESTING.md](TESTING.md) B7.5 与 [MULTIPLAYER.md](MULTIPLAYER.md) B7.5。

### X02 多命名始祖群内容包与第三方扩展（2026-12-19，自动化验收候选）

- **内容格式（复用现有内容包）**：在既有 `genetics.json`/最终资产 `StardewGenetics.Host/GeneticsContent` 的物种定义内新增可选属性 `FounderPopulations`（无需新注册阶段或新文件格式）；元素形状为 `{ "Name": "...", "WeightedGenotypes": [ InitialPopulationEntry... ] }` **或** `{ "Name": "...", "AlleleDistribution": { "LocusId": [ { "Allele": "...", "Weight": 1 }, ... ] } }`，两者严格二选一。`WeightedGenotypes` 复用既有 `InitialPopulationEntry { Weight, Genes }`（基因键集合须等于物种 `InitialGenes` 模板）；`AlleleDistribution` 的位点键须属于物种 `InitialGenes` 模板位点，未覆盖模板位点沿用 `InitialGenes` 副本，schema 中未列入 `InitialGenes` 的位点不自动加入材料。名称物种内唯一（跨物种可同名），1–128 字符点分段（段字符限字母/数字/`_`/`-`），每物种最多 256 个群体；加权池/每位点等位基因列表 1–10000 项，权重为正整数（相对概率），同一分布内等位基因不可重复，权重和/条件权重以 checked long 防溢出。
- **加载/校验/冲突**：沿用 `Species` 阶段与所有者命名空间/冻结规则；非法权重（0/负数）、空池/空分布/空等位基因列表、未知或重复等位基因、未知位点/模板外位点、错误模板键/副本数、未知/非法/重复名称、同时或均未提供两种策略均返回 `InvalidTemplate`/`InvalidOrDuplicate`，整包/候选运行时失败且不发布部分注册；注册时深拷贝集合。内容包与代码扩展（`RegisterSpecies`）+ Base 官方内容共享同一校验；Base 官方 `assets/genetics.json` `1.3.0` 配置 `StardewGenetics.Base.population.parsnip.heirloom`（加权池）、`.parsnip.wild`/`.strawberry.wild`/`.grape.wild`（等位基因分布，四倍体/三倍体示例）并由 `BaseOfficialContent.ValidateCatalog` 校验。第三方无需安装 Base 即可注册/使用命名群体，Content Patcher `EditData` 沿既有最终资产路径生效（真实 CP/游戏加载未实机验证）。
- **指纹与变更**：未填写 `FounderPopulations` 时 JSON 省略字段，`ContentFingerprint`/`EffectiveRuleRevision` 保持固定旧基线；配置后自然纳入现有指纹；`DefinitionFingerprint`（材料身份）始终不包含群体配置，配置修改仅影响未来初始化，已有材料旧指纹/Strict 校验/恢复不变。无渠道/奖励/商店映射或 UI 内容；不写入存档或材料标签。自动化覆盖见 [TESTING.md](TESTING.md) X02（Production 1099/1099、Base 383/383；内容包/第三方无 Base 注册、非法配置原子拒绝、未知群体无副作用；X02-R1 未发现生产缺陷，仅增补回归测试）。

### X03 声明式来源映射内容包与第三方扩展（2026-12-19，自动化验收候选；未进入 B8）

- **内容资产与结构**：Base 新增独立最终内容资产 `StardewGenetics.Base/FounderSourceContent`（官方文件 `StardewGenetics.Base/assets/founder_sources.json`），类型为按所有者索引字典 `{ "<OwnerId>": FounderSourceContentPack }`，官方 `StardewGenetics.Base` 包存在且 `FounderSourceMappings` 为空（**不绑定任何真实商店、NPC、节日、赠礼或奖励；下列示例为测试用途示意，不代表正式玩法映射**）。包字段：`FormatVersion`（当前 `1`）、`OwnerId`（须等于字典键与合法标识）、`Version`（非空文本）、`FounderSourceMappings`（数组，可为空）；映射项字段：`Species`（物种完整 ID，须已在冻结目录注册）、`SourceType`（必填扩展字符串标识）、`SourceId`（可选；null 表示仅按来源类型通用匹配）、`Population`（该物种 `FounderPopulations` 中已注册的命名群体名称，禁止未知或跨物种引用）。示例（合成 ID）：
  ```json
  {
    "FormatVersion": 1,
    "OwnerId": "Example.ThirdParty",
    "Version": "1.0.0",
    "FounderSourceMappings": [
      {
        "Species": "Example.ThirdParty.species.crop.parsnip",
        "SourceType": "Wild",
        "Population": "Example.ThirdParty.population.parsnip.wild"
      },
      {
        "Species": "Example.ThirdParty.species.crop.parsnip",
        "SourceType": "NpcGift",
        "SourceId": "Evelyn",
        "Population": "Example.ThirdParty.population.parsnip.heirloom"
      }
    ]
  }
  ```
- **标识、语义与解析优先级**：来源类型与可选来源标识遵循 `HostFounderSourceIdentifier` 规范（1–128 字符点分段，段字符仅字母/数字/`_`/`-`，Ordinal 区分大小写，不自动 trim）；配置中 `SourceType` 必填且不得为空/空白，`SourceId` 省略/null 为通用键，非 null 必须为合法标识（空串/空白/非法字符拒绝，不视作 null）。允许同一来源对应不同物种、同一物种多个来源、多个来源共享同一命名群体；映射键以 `(Species, SourceType, SourceId?)` 唯一，允许同一 `(Species, SourceType)` 同时存在通用键与精确键。解析优先级由 Host/映射表确定：调用方显式 `FounderPopulation`（非法/未知拒绝不回退）→ 物种+来源类型+来源标识精确匹配 → 物种+来源类型通用匹配 → 既有默认初始化；无来源/无法识别/无匹配走默认路径不猜测来源，物种之间互不命中且禁止跨物种群体引用。
- **校验、发布与诊断**：沿用 Base 最终资产/`AssetRequested`（Medium 优先级）/`AssetsInvalidated` 刷新路径及 `BaseOfficialContent` 资产名规范，不新增通用插件或渠道注册框架。映射校验在 `GeneticsCatalog.RulesFrozen` 后执行：最多 256 个内容包、每包最多 1024 条映射；拒绝缺少官方 Base 包、键与 `OwnerId` 不一致、未知格式版本、空/非法 `Version`、未知字段、重复映射键（同包与**跨内容包**均不静默覆盖）、未知物种、未知或跨物种群体引用、空/空白/非法来源类型或来源标识。任一项非法或资产加载失败/目录未冻结时整组映射不可信且 `Table=null`（不部分生效），保留明确排序诊断并记录到日志；来源映射请求随后 fail-closed（解析失败、Host 拒绝且不产生部分写入），无来源默认初始化不受影响。合法资产按精确→通用解析并在资产失效后清缓存重读重校验。第三方内容包无需安装额外运行时组件即可通过最终资产提供映射；无 Base 的第三方仍直接使用 X02 显式 `FounderPopulation` 入口，不需来源映射层。真实 Content Patcher 最终资产编辑/失效时序未实机验证。

### B8.1 `stardew.shop` 商店来源契约与最小示例（2026-12-19；未进入 B8.4 官方平衡）

- **来源标识契约**：B8.1 是 X03 的首个真实来源类型消费者，固定 `SourceType="stardew.shop"`。Host 使用 `ShopMenu.ShopId` 原始值生成批次键；仅当该原始值满足 `HostFounderSourceIdentifier.IsValid`（1–128 字符点分段，段字符仅字母/数字/`_`/`-`，Ordinal 区分大小写）时作为映射 `SourceId` 参与精确匹配；否则（含空格、斜杠、点段非法、超长等）以 `SourceId=null` 送往既有解析器，只允许命中 `SourceId=null` 的通用映射或默认，不做 trim、大小写折叠、转义或哈希规范化，因此不会与精确条目碰撞或伪造精确映射。无匹配走默认初始群体；Base 配置非法/解析器失败/异常在扣款前 fail-closed。`HostFounderSourceIdentifier.IsValid` 同时作为 Base 映射条目 `SourceType`/`SourceId` 校验规则，故含非法字符的 `SourceId` 不能声明为精确键。
- **最小测试配置示例**（仅契约示意；官方 `StardewGenetics.Base/assets/founder_sources.json` 仍为空映射，不新增官方默认商店群体或平衡数值）：
  ```json
  {
    "FormatVersion": 1,
    "OwnerId": "Example.ShopMappings",
    "Version": "1.0.0",
    "FounderSourceMappings": [
      {
        "Species": "Example.ThirdParty.species.crop.parsnip",
        "SourceType": "stardew.shop",
        "SourceId": "SeedShop",
        "Population": "Example.ThirdParty.population.parsnip.heirloom"
      },
      {
        "Species": "Example.ThirdParty.species.crop.parsnip",
        "SourceType": "stardew.shop",
        "Population": "Example.ThirdParty.population.parsnip.wild"
      }
    ]
  }
  ```
  对合法 ShopId 如 `"SeedShop"` 先精确命中 `heirloom`，对 `"Joja"`/`"Traveler"`/合法金币节日/第三方 ShopId 精确未命中后回退通用 `wild`；`" SeedShop "`/`"SeedShop/Other"` 等非法值仅走通用 `wild` 或默认。第三方标准金币 `ShopMenu` 按能力判定接入，无需 Base 或 Host 新增 API；复杂商店/交易物/特殊货币/回调/非种子/远端不接管。B8.1-R1 只调整 Host 购买堆叠/原版库存等价与恢复门禁，不修改来源类型、映射 JSON 结构、解析优先级、Base 映射 Provider 或第三方扩展面。实际规则/恢复/测试边界见 [BASE_DESIGN.md](BASE_DESIGN.md) 三十八、[ARCHITECTURE.md](ARCHITECTURE.md) B8.1/B8.1-R1 与 [TESTING.md](TESTING.md) B8.1/B8.1-R1。

### B8.2 `stardew.wild` 自然采集来源契约与最小示例（2026-12-19；未进入 B8.4 官方平衡）

> **Alpha.2 范围标注：** 本段保留 B8.2 历史来源契约与映射说明；普通野外采集运行时入口已于 Alpha.2 关闭（基线提交 `b7002c6`），当前版本不开放野外采集遗传玩法，未来未经用户明确授权不得重新开放。`stardew.wild` 映射仅作为预留能力保留，不代表当前版本存在可用的自然采集遗传初始化渠道；已有绑定野生材料继续兼容且不进行破坏性迁移。

- **来源标识契约**：B8.2 复用既有 X03 `FounderSourceContent`/`founder_sources.json`，不新增字段或配置框架，固定 `SourceType="stardew.wild"`。`SourceId` 取自然采集发生地点的唯一名（`location.NameOrUniqueName`）原始字符串；仅当满足 `HostFounderSourceIdentifier.IsValid`（1–128 字符点分段，段字符字母/数字/`_`/`-`，Ordinal 区分大小写）时作为精确 `SourceId` 参与匹配；非法或不可靠地点名（含空格、斜杠、非法点段、超长等）以 `SourceId=null` 送既有解析器，只允许通用 `SourceId=null` 条目或默认初始群体，不做 trim、大小写折叠、转义或哈希规范化，因此不会碰撞或伪造精确映射。无映射/无专用野生群体时遵循既有默认初始群体与默认遗传信息回退；不要求每个遗传物种配置野生群体，不硬编码野生更优或多样性更高；解析失败/非法配置在拾取事务与实体移除前 fail-closed。`stardew.shop` 解析行为未变，官方 `StardewGenetics.Base/assets/founder_sources.json` 保持空映射。
- **映射适用对象**：自然生成地面采集物接管范围仅限主机主玩家本地交互、唯一永久世界地点、普通 `Object`/`ColoredObject`、自然生成且未绑定遗传身份、非任务/大件/Crafting/interactive/错误物、单件堆叠、无特殊标记（排除 `SpecialVariable=724519` 玩家种植野生种子成熟物）、无 `OnItemReceived` 特殊领取行为（`specialItem`/`IsRecipe`/`SetFlagOnPickup`/矿物古物及 GoldCoin/73/858/930/875/876/897/BC256/535/428/102/390/384/380/386/378/74/72/BC248/434）、且具有唯一一致非载体 `stardew` item 映射的自然物；R1-B 同时将同格玩家/建筑占格/其他玩家/NPC/资源团/事件节日/SkullCave/LewisBasement/AbandonedJojaMart/同格后置地图 Action/家具/座位/树/带作物耕地/灌木帐篷等排除接管以保留原版；未映射/非自然/玩家种植采集类作物保持原版；矿洞/火山生成关卡、事件/节日、浆果灌木、杂草野种、树、钓鱼、果树、真菌、垃圾桶、淘金等渠道暂缓支持。第三方若为自定义采集物注册物种与 item 映射（同物品全部角色映射须同物种且非载体）且物品/场景满足上述条件，即可经本来源类型获得带遗传身份的野生始祖；无需 Base 或 Host 新增公共 API，R1 未改来源类型、映射 JSON 结构、解析优先级或 Base Provider。
- **最小测试配置示例**（仅契约示意；官方资产仍为空映射，不新增官方野生群体或平衡数值）：
  ```json
  {
    "FormatVersion": 1,
    "OwnerId": "Example.WildMappings",
    "Version": "1.0.0",
    "FounderSourceMappings": [
      {
        "Species": "Example.ThirdParty.species.crop.grape",
        "SourceType": "stardew.wild",
        "SourceId": "Forest",
        "Population": "Example.ThirdParty.population.grape.forest"
      },
      {
        "Species": "Example.ThirdParty.species.crop.grape",
        "SourceType": "stardew.wild",
        "Population": "Example.ThirdParty.population.grape.wild"
      }
    ]
  }
  ```
  对合法地点 `"Forest"` 先精确命中森林群体；其他合法地点如 `"Town"`/`"Beach"` 与非法地点（如 `"Forest/Deep"` 规范化为 null）精确未命中后回退通用 `wild`；未配置映射的物种走默认初始群体。数据/证据/恢复边界见 [ARCHITECTURE.md](ARCHITECTURE.md) B8.2、[PERSISTENCE.md](PERSISTENCE.md) B8.2 与 [BASE_DESIGN.md](BASE_DESIGN.md) 三十九；自动化覆盖见 [TESTING.md](TESTING.md) B8.2。

### B8.3 `stardew.quest` 特殊订单奖励与 `stardew.mail` 确定性邮件附件来源契约与最小示例（2026-12-19；未进入 B8.4 官方平衡）

- **来源标识契约**：B8.3 复用既有 X03 `FounderSourceContent`/`founder_sources.json` 与解析优先级，不新增字段、配置框架或渠道注册中心，新增来源类型 `stardew.quest`（特殊订单单项对象奖励）与 `stardew.mail`（确定性单物品邮件附件）。`stardew.quest` 的 `SourceId` 取 `SpecialOrder.questKey.Value` 原始字符串，`stardew.mail` 的 `SourceId` 取邮件 ID（`mailbox[0]`/`Data/Mail` 键）原始字符串；仅当满足 `HostFounderSourceIdentifier.IsValid`（1–128 字符点分段 Ordinal，段字符字母/数字/`_`/`-`，不 trim、不折叠大小写）时作为精确 `SourceId` 参与匹配；非法/不可靠值以 `SourceId=null` 送往既有解析器，仅可命中通用 `SourceId=null` 条目或默认初始群体，不能碰撞或伪造精确映射。无匹配/无映射走默认初始群体；非法配置/解析失败/异常在规划与事务写入前 fail-closed 且无部分写入；解析结果不写入材料身份/存档/来源历史，配置变化只影响未提交的后续规划；`stardew.shop`/`stardew.wild` 解析契约未变。官方 `StardewGenetics.Base/assets/founder_sources.json` 保持空映射，不生成官方订单/邮件群体或平衡数值（留 B8.4）。
- **适用对象**：`stardew.quest` 仅适用于主机主玩家、`SpecialOrderStatus.Complete`、`unclaimedRewards` 含本玩家、单一奖励且运行时精确 `typeof(ObjectReward)`、订单键非空、奖励物品解析为 `(O)` 类别 `-74` 且经 `HostFounderCandidateSelection.IsEligibleSeed` 一致映射已知物种、模板为精确普通 `Object`/非大件/品质 0/无颜色/空 `modData`/非配方/非 `specialItem`/无 `SetFlagOnPickup`、数量正值且不超过最大堆叠的种子奖励；其它奖励类型/多奖励/非种子/未映射/子类奖励保留原版。`stardew.mail` 仅适用于主机主玩家当前地点邮箱首个邮件（无活动菜单、非 `passedOut`/`Cooking`、邮件 ID 唯一且未读），邮件文本在 `[#]` 前恰好包含一个 `%item id <id> [amount]` 指令（无 `%action`、无其它 `%item`、普通空格分词、1 或 2 参数且数量合法），物品满足同一普通映射种子与模板约束；含其它 `%item` 子命令/动作/不闭合/多指令/非遗传/未映射/缺失数据邮件保留原版。第三方为自定义作物注册一致 `stardew` item/seed 映射即可通过这两类来源获得带遗传身份的始祖，无需 Base/Host 新增公共 API；官方资产仍为空映射。
- **最小测试配置示例**（仅契约示意；官方资产仍为空映射，不新增官方订单/邮件群体或平衡数值）：
  ```json
  {
    "FormatVersion": 1,
    "OwnerId": "Example.SpecialChannelMappings",
    "Version": "1.0.0",
    "FounderSourceMappings": [
      {
        "Species": "Example.ThirdParty.species.crop.parsnip",
        "SourceType": "stardew.quest",
        "SourceId": "Order_Parsnip",
        "Population": "Example.ThirdParty.population.parsnip.heirloom"
      },
      {
        "Species": "Example.ThirdParty.species.crop.parsnip",
        "SourceType": "stardew.quest",
        "Population": "Example.ThirdParty.population.parsnip.wild"
      },
      {
        "Species": "Example.ThirdParty.species.crop.parsnip",
        "SourceType": "stardew.mail",
        "SourceId": "ExampleMail",
        "Population": "Example.ThirdParty.population.parsnip.heirloom"
      },
      {
        "Species": "Example.ThirdParty.species.crop.parsnip",
        "SourceType": "stardew.mail",
        "Population": "Example.ThirdParty.population.parsnip.wild"
      }
    ]
  }
  ```
  合法订单键 `"Order_Parsnip"` / 邮件 ID `"ExampleMail"` 先精确命中 `heirloom`；其他合法订单/邮件或非法标识（如 `"Order/Bad"`、`"Mail Bad"` 规范化为 null）回退通用 `wild` 或未配置时的默认初始群体。实际确定性批次键、库存合并/领取联合事务、原版等价与恢复证明见 [ARCHITECTURE.md](ARCHITECTURE.md) B8.3、[PERSISTENCE.md](PERSISTENCE.md) B8.3、[DATA_MODEL.md](DATA_MODEL.md) B8.3 与 [BASE_DESIGN.md](BASE_DESIGN.md) 四十；自动化覆盖见 [TESTING.md](TESTING.md) B8.3。

### B8.4 官方完整内容/来源映射/平衡配置的第三方扩展边界（2026-12-19，未改公共契约/内容包格式）

> **Alpha.2 范围标注：** 本段保留 B8.4 历史内容规模与扩展边界；官方 60 物种/52 命名群体/51 映射为历史内容清单，其中 14 种野生植物遗传模板及 16 条 `stardew.wild` 来源映射在 Alpha.2 仅作为预留能力，不代表当前版本开放野外采集遗传玩法。普通野外采集运行时入口已于 Alpha.2 关闭（基线提交 `b7002c6`），未来未经用户明确授权不得重新开放；已有绑定野生材料兼容保留且不进行破坏性迁移。

- **契约零变更**：X02 `FounderPopulations`/`InitialPopulation` 与 X03 `FounderSourceContent`/`founder_sources.json` 的 JSON 字段、校验规则、精确→通用→默认解析、整组 fail-closed 语义未改；B8.4 仅填充官方 Base 包数据。第三方仍可完全不安装 Base，仅用 Core/Host 默认遗传策略或自定义 `FounderPopulations`/显式 `FounderPopulation` 入口；官方 60 物种、52 命名群体、51 条映射仅为 Base 内容，不进入 Core 默认，不覆盖第三方物种/源/映射。
- **官方来源映射可被覆盖/扩展的既有语义**：最终资产字典由各内容包按所有者提交，官方 Base 映射与第三方映射合并校验；同键重复（同包/跨包）、未知物种、未知或跨物种群体引用、畸形/超限内容包仍使整组映射不可信、不发布部分映射，来源请求随之 fail-closed（默认/显式路径不受影响）。官方 `founder_sources.json` 现已非空（51 条 `stardew.shop`/`stardew.wild`），第三方新增自己的 `Species` 映射不受影响；若第三方复制/冲突官方键会整组失败而非静默覆盖。官方未提供 `stardew.quest`/`stardew.mail` 映射（无合格原版奖励/邮件种子），第三方仍可通过自己的包配置这两类来源；`stardew.shop`/`stardew.wild` 契约及非法来源标识规范化规则不变。
- **官方平衡不是 Core 限制**：B8.4 的性状档位、稀有位点频率、费用默认值、难度相关可见性均为 Base 内容/配置或 Base 测试内约束；Core 内容/表型/遗传校验保持通用（仅 X02 既有的群体数量/长度/权重/组合数等结构限制），第三方可定义自己的 schema/性状/物种/剂量/群体/成本配置，不受官方上限或档位约束。官方内容完整加载依赖 Host 效果契约（`growth_speed`/`flower_color`）及 Base 内容加载器，与第三方合并时沿用既有启动顺序与 `HostEffectContracts.Register`/`FreezeRules` 要求。
- **本地化与资产**：`i18n/default.json`/`i18n/zh.json` 新增 14 条野生物种显示名（两文件 1272 键保持对称）；第三方内容包可继续提供自有本地化键或回退，Base 新键不覆盖第三方键。`genetics.json` 体积增长（约 1.1 MB）来自 60 物种默认/命名群体分布；未新增内容包格式字段、文件类型或依赖。
- **渠道消费者现状**：官方映射接通 B8.1 商店（通用/Joja/SeedShop/节日摊位/Traveler/Sandy）与 B8.3 特殊订单/邮件的映射解析层；B8.2 普通野外采集（14 野生植物 + 葡萄/仙人掌果）运行时入口已于 Alpha.2 关闭，其 16 条 `stardew.wild` 映射仅作为预留能力保留，不开放当前版本野外采集遗传玩法；`stardew.quest`/`stardew.mail` 无官方映射，实际回归默认群体（不虚构映射）。第三方 NPC 赠礼/偏好/普通任务/节日事件等新渠道仍未实现，第三方不能通过修改 `founder_sources.json` 伪造 Host 未接管的渠道来源；官方数值/效果兑现范围（仅 `growth_speed`/`flower_color` 实机生效等）与第三方相同，见 [ARCHITECTURE.md](ARCHITECTURE.md) B8.4 与 [REQUIREMENTS.md](REQUIREMENTS.md) B8.4。


## B8.5 来源渠道收敛、多人边界与效果兑现规划（2026-12-19，文档/规划；无生产/资产变更）

- **来源渠道**：既有 `stardew.shop`（标准金币商店，35 官方映射）、`stardew.quest`（特殊订单单一精确 `ObjectReward` 普通种子，官方无映射、默认回退）、`stardew.mail`（单一确定性 `%item id` 种子邮件，官方无映射、默认回退）及 X03 精确→通用→默认解析、冲突/非法配置 fail-closed 保持，不重复实现；`stardew.wild`（16 官方映射）的普通野外采集运行时入口已于 Alpha.2 关闭，映射与相关模板仅作为预留能力保留，已有绑定野生材料兼容且不破坏性迁移；官方 51 条映射与 `stardew.quest`/`stardew.mail` 默认回退不变，未新增映射或官方物种。原版调查确认 NPC 赠礼/冬日星/普通任务/科研主题任务/节日事件直接奖励/社区中心收集包不适用于官方 60 物种；博物馆奖励、浣熊收集包、PrizeTicket 菜单、随机掉落/容器、交易物/特殊货币商店（CalicoEgg/交易物）等存在真实场景但超出既有批准范围/需新 Hook 与事务，均未实现并待明确批准；第三方可继续按既有 `FounderSourceContent` 配置 `stardew.shop`/`wild`/`quest`/`mail`，未配置/未映射保持默认回退，不新增来源类型/字段。详见 [REQUIREMENTS.md](REQUIREMENTS.md) B8.5-A。
- **多人冻结边界**：首发唯一完整支持目标为单人游戏；多人联机与分屏暂不支持，不宣称联机安全已验证。既有 Host/Base 多人基础设施、只读同步与安全回归测试保留（历史实现/自动化记录，不代表实机验收）；不删除、不重构，不新增客机入口、网络消息、同步字段、远端事务、多人 UI 或双机/分屏专项验收；`RealRemoteWritesEnabled=false`、`RealExperienceSettlementEnabled=false`、`DailyPracticeSummaryEnabled=false` 保持；必要 fail-closed 防护保留；仅明确授权后开启独立多人专项。第三方内容/自动化/客机未验证路径继续遵守 fail-closed 与 Host 权威，不因冻结扩大权限。详见 [MULTIPLAYER.md](MULTIPLAYER.md) B8.5-B。
- **效果兑现与扩展边界**：仅 `growth_speed`/`flower_color` 为真实游戏 Hook；`genetic_stability` 成熟突变门槛与 Core 内部 `recombination_tendency` 重组互作逻辑已生效（不误列为缺失 Hook）；感官仅 B7.2 品鉴反馈/记录局部真实入口；其余效果为 Core 表型/Base 评价与 B7.3-A 纯逻辑消费者或未实现，B7.3-B/C 继续暂缓，难度费用/XP、NPC 偏好、品质潜力保持原状态。首发必需新增兑现目标产量加成、再生速度、市场售价纳入 B10 功能冻结前交付计划（仅规划未实现，B9 已批准范围不变；B9 商业加成的价格权威/单次叠加须在 B9 实施前协调；`EvaluationContent.EconomicEffects` 尚未接线）。第三方评价/规则/内容扩展契约不变；详见 [REQUIREMENTS.md](REQUIREMENTS.md) B8.5-C 与 [ROADMAP.md](ROADMAP.md) B8.5。
- **验证**：仅文档修改；Production 1185/1185、Base 404/404、Release 构建、C: 隔离打包与 `git diff --check` 通过；真实游戏/CP/多人未实机验证。

## Alpha R5 内容契约：种子繁育价值与 NPC 性状偏好（2026-12-20）

- **`SeedPricingContent` 最终资产**：资产名 `StardewGenetics.Base/SeedPricingContent`（官方文件 `assets/seed_pricing.json`），类型 `Dictionary<string, SeedPricingContentPack>`（按 OwnerId 索引，可经 Content Patcher `EditData` 编辑/覆盖）。字段：`FormatVersion`（当前 `1`）、`OwnerId`、`Version`、`MinimumMultiplier`、`MaximumMultiplier`、`BaselineMultiplier`、`BaselineScore`（1—9999 定点分）、`Criteria` 数组；准则字段：`EffectId`（必须为冻结目录已知效果）、`Direction`（`Positive`/`Inverse`/`Optimal`/`Threshold`）、`Weight`（>0，≤1,000,000）、`Min`/`Max`/`IdealMin`/`IdealMax`/`Points`（复用评价曲线语义与严格校验）。倍率须满足 `0 < Minimum <= Baseline <= Maximum <= 2`；仅官方 Base 包生效；包级非法/未知字段/未知效果/重复效果/非法曲线会记录诊断并隔离，官方包缺失或非法时回退内置等价默认包，仍不可用则回退原版售价。示例：
```json
{ "StardewGenetics.Base": { "FormatVersion": 1, "OwnerId": "StardewGenetics.Base", "Version": "1.0.0", "MinimumMultiplier": 0.85, "MaximumMultiplier": 1.30, "BaselineMultiplier": 1.0, "BaselineScore": 2500, "Criteria": [ { "EffectId": "StardewGenetics.Base.effect.yield_bonus", "Direction": "Positive", "Weight": 3, "Min": -0.2, "Max": 0.6 } ] } }
```
- **`NpcPreferenceContent` 最终资产**：资产名 `StardewGenetics.Base/NpcPreferenceContent`（官方文件 `assets/npc_preferences.json`），类型 `Dictionary<string, NpcPreferenceContentPack>`。包字段：`FormatVersion`（`1`）、`OwnerId`（须等于字典键）、`Version`、`Settings`（`HighMatchMin`/`SevereMismatchMax` 满足 `0 <= Severe < High <= 10000`；`HighMatchLoveBonusPercent` 0—100，默认 10）、`Npcs` 数组。NPC 条目字段：`NpcId`（稳定 `NPC.Name`，非本地化显示名，去首尾空白≤128）、`DisplayName`（可选显示覆盖）、`Priority`（-1000—1000，默认 0，高优先级覆盖低优先级，同优先级跨包冲突双方跳过并记录日志）、`Preferences`（1—16 条；每条 `EffectId`、`Direction`、`Weight`、`Min`/`Max`/`IdealMin`/`IdealMax`/`Points`）。单个非法 NPC/偏好整条跳过并记录诊断，不阻断同包其他合法 NPC；无效内容包整体跳过；未配置 NPC 返回 null 并保持原版行为；第三方 NPC 可直接配置自身稳定 ID，无需安装 Base 之外的兼容依赖。默认官方包覆盖 34 名原版居民、仅引用当前已存在数值效果；本地化由 Base `npc.*` 模板与游戏 `Data/Characters` 显示名解析提供，缺失显示回退稳定 ID。示例：
```json
{ "Example.ThirdParty": { "FormatVersion": 1, "OwnerId": "Example.ThirdParty", "Version": "1.0.0", "Npcs": [ { "NpcId": "ExampleNpc", "Priority": 1, "Preferences": [ { "EffectId": "StardewGenetics.Base.effect.aroma", "Direction": "Optimal", "Weight": 2, "Min": 0, "IdealMin": 0.3, "IdealMax": 0.7, "Max": 1 } ] } ] } }
```
- **原版喜好调整与发现契约**：`Positive` 越高越喜欢、`Inverse` 越低越喜欢、`Optimal` 区间内最优、`Threshold` 阶梯；多准则按配置权重归一化；缺失/阻塞/非数值/不适用性状省略，不视为 0 或负面。匹配分≥`HighMatchMin` 为高度匹配、≤`SevereMismatchMax` 为严重不匹配；按已确认表最多调整一个原版等级，原版厌恶不变；额外好感度奖励仅原版最爱且高度匹配，按配置百分比并入一次原版 `changeFriendship`。发现仅写入本次礼物中达到显著阈值的有效性状（`NpcId`/`EffectId`/`Evidence`），不保存礼物/材料身份。种子繁育价值与 NPC 偏好配置均不进入 Core 规则指纹或 Host 材料身份。

## Alpha R5-R1 定向调查与最小修复（2026-12-20）

- **基线与范围**：分支 `feature/core-extraction-opencode`，基线 `50ed18ec35da67e412fd4181a62bec35ab80c723`（Alpha R5）。仅处理 R1-A 感官性状全链路、R1-B NPC 偏好有效性、R1-C 送礼结算一致性、R1-D 种子繁育价值；不重设计 R5、不进入 R6、不改版本号/manifest/公共 API/能力位/存档键/依赖，不推送、不修改 master、不查询 Actions。三项安全门禁 `RealRemoteWritesEnabled=false`、`RealExperienceSettlementEnabled=false`、`DailyPracticeSummaryEnabled=false` 已核对并修正配置/默认值保持 false（R5-R2 已把两项经验开关恢复为 true，仅 `RealRemoteWritesEnabled=false` 保持；见 Alpha R5-R2）。
- **R1-A 四类感官全链路**：`sweetness`/`acidity`/`aroma`/`spiciness` 均注册为 Priority 0..1 效果，标准结构有四位点/等位基因与物种通用 trait（0.6/0.9），草莓/葡萄使用剂量/相位互作；标准 schema 对草莓/葡萄以外的物种按位点存在性表达。修复前 60 物种中仅 33 种模板配置了至少一类感官位点，27 种（含新手作物防风草、土豆、花椰菜、青豆、甜瓜、蓝莓、小麦、南瓜等）在 `InitialGenes` 完全没有感官位点；玩家此前看不到甜度等的直接原因是物种模板/默认/命名始祖均不含对应位点，Core 表型字典没有该效果，材料详情/悬浮/用途评价/品鉴只投影实际表达效果，并非效果未注册或 UI 漏接。另发现 Codex 性状详情只列普通 trait、未列剂量规则，导致草莓/葡萄甜度/酸度/香气在休闲难度缺少“遗传基础”行。修复：为 30 个合理作物补齐感官配置（防风草甜度；青豆/花椰菜/土豆/稻米/芋头/甜瓜/红甘蓝/杨桃/南瓜/小白菜/山药/远古水果/Qi 果/胡萝卜甜度+香气；蓝莓甜度+酸度；菠萝酸度+香气；仙人掌果甜度；番茄/小麦/羽衣甘蓝/苋菜/朝鲜蓟/罂粟/向日葵/西兰花香气；茄子和夏南瓜甜度；大蒜辣度；萝卜甜度），纤维保持不配置，不向所有物种机械添加全部感官；模板默认使用隐性零表达等位基因，默认/命名始祖群与加权基因型按可遗传变异填充，新增位点可经授粉/重组/突变/工程进入子代。修复 Codex 性状详情显示剂量规则（新增中英对称 `codex.template.trait-dosage`）；材料详情/图鉴/世界悬停/品鉴/用途评价的难度显示统一沿用 `GeneticsVisibility`（Hardcore 仅定性显示表型数值；合法品鉴知识仍四档可见）。修复后 60 物种中甜度 36、酸度 15、香气 46、辣度 5 种可变；其余按物种设定缺少某感官不算缺陷。
- **R1-B NPC 偏好有效性**：34 名居民/66 条偏好均引用现有冻结数值效果且每条偏好均有可达表达材料（Krobus 的耐旱与反向辣度分别可达，现有作物无同时位点时缺失按中性不构成负面）；7000 高匹配/3000 严重不匹配阈值可区分普通 0.6、优良 0.9、缺失中性等情形；创始人默认/命名群体与子代分离，子代可重组/突变/工程产生新数值；原版 Hate 始终保持 Hate，最爱且高匹配才获额外 10% 奖励。未调整 `npc_preferences.json` 的 34/66 默认内容；补齐作物感官配置后萝卜同时具备甜度与辣度，为 Abigail/Sam/Pam 提供作物级双感官匹配，大蒜增加辣度。修复 `NpcPreferenceEngine`：缺失/阻塞/非数值偏好按中性 5000 分计入总权重而非直接省略，避免缺少多性状之一时把唯一已表达性状重新归一化成 8000—10000 的虚高匹配，同时不将缺失视为负面或触发严重不匹配；Normal 难度仍通过既有基因观察与品鉴/送礼发现链理解。
- **R1-C 送礼事务与结算一致性**：静态核对 `NPC.tryToReceiveActiveObject`→`receiveGift` 与 `Event` 调用链：Base `SmapiGiftPreferenceHook` 在 `receiveGift` 的 High 前缀只读评估（早于 Host `SmapiConsumptionHook.GiftPrefix` 的 Normal 消费前缀）；Host 在进入原版方法体前以既有联合事务精确消耗 1 件并替换为去绑定载荷，原版 `receiveGift` 正常返回才由 Base postfix 提交发现/HUD；原版 `getGiftTasteForThisItem` Last 后置在结果仍等于捕获原版值时替换为最终喜好，`Farmer.changeFriendship` First 前缀仅对一次原版调用叠加额外奖励，不产生第二次消耗/结算。修复 `SmapiGiftPreferenceHook`：前缀要求礼物来自当前实际背包槽；后置会重复一致地应用最终喜好覆盖，并要求 `TasteOverridden` 且原槽精确数量减少 1（或多份时同一物品堆叠减 1）才提交；Host/其他模组前缀跳过、事务失败/回滚/异常均不记录发现或 HUD，其他模组已改变喜好时保持原版回退。偏好发现与友谊/对白/HUD 共用同一成功结算结果。
- **R1-D 种子繁育价值有效性**：默认模板种子倍率 1.00 附近（0.85—1.30 边界保持），生长/产量等已表达性状改善会提高倍率；物种不适用准则通过冻结目录按物种模板位点解析后排除，不再用“仅已表达准则”重归一化，避免甜瓜/蓝莓/辣椒/红甘蓝/霜瓜等仅靠抗性一项就获 1.30 的虚高溢价；适用但未表达的准则按策略基准分 2500 中性计入。`HostMarketPricing.FinalizePrice` 对正溢价在整数截断会抹去全部溢价时至少保留 +1（如 10×1.05→11、5×1.023→6；R5-R2 已撤销该 +1 保底并恢复原版整数截断），其余保持向零截断，商店显示/支付/回购/次日转售/主与迷你出货仍共用同一 Host 终价链。咖啡豆 `(O)433` 同时映射 seed/harvest 时按既有固定角色顺序解析为 seed，种子与收获双角色不重复乘倍率；无配置调整，`seed_pricing.json` 范围/权重/准则不变。
- **旧存档兼容与风险/计划**：不重随机旧存档、不迁移/改写既有材料；旧材料保留原基因型与旧规则指纹，Compatible 校验继续有效，旧档可继续游玩/收获/出售/自交/克隆。由于 30 个物种的 `InitialGenes`/起始群体定义指纹变化，旧存档材料不含新增感官位点；若把旧材料与新版同物种“已含新增位点”的材料配对杂交，Core 现有 `GameteFusion` 可能因位点副本集合不一致返回 `FusionFailed/IncompatibleCopies`。计划：旧材料可继续与同版本旧材料自交/克隆，新始祖/新子代内部配对；如需跨版本旧/新亲本杂交，后续单列内容兼容策略/迁移审批，本轮不改 Core 算法、不重写旧材料（R5-R2 已在 Core 繁殖/授粉/预测入口对合格旧材料按需非持久补全，支持旧/新同物种杂交；旧记录仍不重写，见 Alpha R5-R2）。
- **验证边界**：仅执行 JSON/中英键对称与结构校验（全部 Base 相关 JSON 解析合法、中英本地化键一致、种群结构/位点/等位基因与权重约束静态校验通过）、源码/静态调用链自审、相关 Release 构建（`dotnet build StardewGenetics.sln -c Release --no-restore -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false -p:SpaceCorePath="<SpaceCorePath>"`：0 错误，Base 保留既有 2 个 SpaceCore MSB3277 警告组，无新增 C# 警告）；未新增测试项目/测试用例，未运行游戏模拟或完整测试套件，未运行全量测试，未打包/部署/推送/修改 master，未查询 Actions；不将静态检查或构建通过表述为真实游戏验收。待实机验收：新配置下各物种始祖/命名群体/子代感官显示与品鉴、Hardcore 定性显示、旧存档读回及旧/新亲本杂交边界、34 居民送礼发现/难度/额外奖励/原版对白与 HUD 一致性、低价种子与高价种子商店/出货/回购价格、咖啡豆双角色、第三方模组礼物/口味与 UI 兼容、多人只读门禁。

## Alpha R5-R2 定向修复（2026-12-20）

- **基线与范围**：分支 `feature/core-extraction-opencode`，基线 `1f68144ec7b2771072f1323689fd4d45528c1ae4`（Alpha R5-R1）。仅处理 R2-A 单人经验结算/每日实践汇总开关恢复、R2-B 旧材料缺失新增感官位点的按需兼容补全、R2-C 低价种子强制 +1 保底回退；不重设计 R5、不进入 R6，不改版本号/manifest/公共 API/能力位/存档键/依赖，不推送、不修改 master、不查询 Actions。`RealRemoteWritesEnabled=false` 保持；多人远端写入继续冻结，不新增联机入口。
- **R2-A 单人经验与每日汇总**：`ProgressionConfig` 默认值及 `assets/breeding.json` 的 `RealExperienceSettlementEnabled`、`DailyPracticeSummaryEnabled` 由 false 恢复为 true；`CodexRuntime`/`BreedingRuntime` 既有经验结算与每日实践入口按该配置正常走单人 SpaceCore 经验发放，不重构 XP，不调整科研/实践经验基础值、倍率、递减阈值、技术解锁等级或奖励；既有 Base 测试中直接断言开关为 false 的期望已同步为 true（未运行测试）；多人技能/远端写入仍保持只读与关闭。
- **R2-B 按需兼容补全**：Core 新增内部 `Definitions/MaterialCompatibilityCompletion`（不新增公共 API）。仅在繁殖/授粉/预测执行边界对传入记录生成非持久补全副本，不写回、不扫描或重写存档；仅当记录通过现有 `MaterialValidation.Validate`（Compatible）、物种/结构匹配合法且材料规则指纹不等于当前内容指纹（内容演进遗留）时，对 `SpeciesDefinition.InitialGenes` 中完全缺失的位点补全：默认模板必须为单一等位基因且隐性（dominance ≤ 0）、按该位点所在染色体实际副本数（1..模板副本数）填入默认等位基因（如 `sw/sw`、`ar/ar`、`sp/sp`、`ac/ac` 对应标准二倍体个体与单倍体配子），不新增 `CopyIndices`、不修改现有基因/倍性/染色体/相位/注释/家系/MaterialId/规则指纹，不产生随机或显性有益等位基因；补全结果再次通过现有校验。R5-R1 为 30 个标准作物新增的 46 个感官模板位点均为单一隐性纯合默认，全部符合上述条件。当前定义指纹却缺失模板位点的材料、仅缺部分副本的稀疏位点、非隐性/非纯合默认模板、未知物种/结构/非法副本索引、倍性/染色体异常均不静默补齐；`GameteFusion` 的默认严格副本检查、物种/跨物种规则与融合策略保持不变。
- **R2-B 调用链与影响审计**：直接/自交/杂交/克隆 `ReproductionPipeline` 在提取配子或克隆前补全亲本（`CreateClonalOutcome` 等共用）；自然授粉 `PollinationService.Transfer` 在抽取供体花粉前补全供体，`Fertilize` 在抽取卵配子前补全受体并对已保存/恢复的旧待处理花粉按需补全，旧花粉快照本身不被改写；`ReproductionPredictor` 对克隆与有性预测使用同一补全副本和相同枚举顺序，保证精确预测与实际繁殖一致；人工杂交 Host 经 `IGeneticsQuery.SimulateReproduction` 自动覆盖。旧材料自身仍保留原稀疏基因型、旧规则指纹、MaterialId、家系与登记；有性后代经 `GameteFusion` 取得当前定义新身份并包含补全位点，克隆后代继承旧身份指纹但含补全位点。遗传工程不自动补全/改写旧材料：既有位点提取与编辑继续可用，目标位点完全缺失时仍按既有规则拒绝（提取为无效选择、编辑为结构变更禁止），需先经繁殖/克隆获得补全后代后再操作；品种身份/基因型键算法不变，旧材料键保留缺失占位 `!;` 与既有品种登记，新后代使用含补全位点的完整键，旧/新不自动合并；`GeneticEquivalence`/`MaterialMergeService` 的等价、指纹与堆叠/合并规则不变，旧稀疏材料与新版完整材料不静默等价或堆叠，旧材料登记与堆叠身份不被覆盖。
- **R2-C 种子价格截断**：`HostMarketPricing.FinalizePrice` 移除 R5-R1 的强制 `+1` 正溢价保底，恢复为 `TryApplyMultiplier` 的原版向零整数截断结果；`TryApplyMultiplier` 既有最低 1 与安全回退保持不变；种子繁育倍率 0.85–1.30、物种感知适用准则、缺失中性基准、种子权重、咖啡豆双角色、NPC 偏好与其余经济规则均未调整。
- **文档同步与旧记录修正**：本文件 R5-R1 段中关于经验开关保持 false、`FinalizePrice` 至少 +1、以及旧/新同物种亲本只能等待后续兼容策略的陈述已由本节修正/取代；R5-R1 其余感官内容、NPC 偏好、送礼与种子价值有效化结论保持。
- **验证边界与剩余风险**：仅执行 JSON 合法性/结构静态检查、源码与静态调用链自审、Release 构建（`dotnet build StardewGenetics.sln -c Release --no-restore -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false -p:SpaceCorePath="<SpaceCorePath>"`：0 错误，Base 保留既有 2 个 SpaceCore MSB3277 警告组，无新增 C# 警告）；未新增测试用例，未运行测试、游戏模拟或完整测试套件，未打包/部署/推送/修改 master，未查询 Actions；不将静态检查或构建通过表述为真实游戏验收。剩余风险/待实机验收：单人 SpaceCore 经验实际发放与每日汇总、旧档读回与旧/新同物种自然授粉/人工杂交/克隆/预测、旧待处理花粉受精、旧材料工程/品种/堆叠边界、低价种子与高价种子商店/出货/回购价格、第三方内容与多人只读门禁均需真实游戏验证；旧材料缺失位点若非隐性纯合默认模板或结构不合法时仍不会补齐，旧/新材料不会自动堆叠或迁移。


## Alpha R6 育种委托内容格式与 Content Patcher 扩展（2026-12-20）

- **资产位置/名**：最终资产 `StardewGenetics.Base/CommissionContent`，官方文件 `StardewGenetics.Base/assets/breeding_commissions.json`，类型 `Dictionary<string, CommissionContentPack>`，官方键 `StardewGenetics.Base`。通过 `WorkbenchContent.OnAssetRequested` 以 `AssetLoadPriority.Medium` 加载，可由 Content Patcher 编辑最终资产；失效后清运行时缓存并在下一更新帧失效派生的 `Data/SpecialOrders` 与 `Strings/SpecialOrderStrings`。`scripts/package-dev.ps1` 已将文件纳入 Base 打包清单。
- **结构**：`FormatVersion=1`、`OwnerId`（须与字典键一致）、`Version`、`Settings{ NormalQuestChancePercent(0..100, 默认15), SpecialOrderChancePercent(0..100, 默认20) }`、`Templates[]`。每个模板字段：`Id`（字母/数字/`._-`，全局唯一）、`Type`（`Normal`/`SpecialOrder`）、`NpcId`、`SpeciesId`、`Role`（`seed`/`harvest`）、`QuantityMin`/`QuantityMax`、`Conditions[{ EffectId, Min, Max }]`（1–4 条，至少一个边界，闭区间）、`Seasons[]`（spring/summer/fall/winter）、`MinDaysPlayed`、`RequiredMail[]`、`Duration`（`Week`/`TwoWeeks`，仅特别订单）、`DeadlineDays`（仅普通公告栏，接受后可用天数 1..28；省略时 `seed` 默认 2、`harvest` 默认 7；官方 harvest 模板按作物生长周期 + 2 天配置）、`Weight`、`GoldReward`、`ExperienceReward`、`FriendshipReward`、`Title`/`Description`/`Objective` 各含 `En`/`Zh`。未知扩展字段被忽略并保留以兼容扩展；结构非法条目跳过并记录诊断，其余继续加载。
- **限制**：每包最多 256 条、总计 512 条；普通数量 1..50，特别订单 1..999；金币 1..1,000,000；原始经验 1..10,000，运行时还须位于 `ProgressionConfig.Research.CommissionMinimum..CommissionMaximum`（默认 50..500）；好感 0..1000；权重 1..10000；`DeadlineDays` 1..28（仅普通，非法条目跳过）；标题 En/Zh 各不超过 200 字符，描述/目标不超过 2000 字符且均须非空；`MinDaysPlayed` 0..1,000,000；`RequiredMail` 非空且无控制字符。条件效果必须已在冻结目录注册；条件区间须与效果定义边界相容；目标物种必须有唯一合法物品绑定（`seed` 排除实验幼苗 `(O)StardewGenetics.Base_Seedling_*`）；必须通过 `CommissionReachability` 在物种活跃位点上可达。
- **文本占位符**：`{npc}`、`{species}`、`{item}`、`{role}`、`{quantity}`、`{remaining}`、`{total}`、`{conditions}`、`{deadline}`、`{rewards}`（大小写不敏感）。显示时按当前语言选择 Zh（中文）或 En（其他语言）；缺翻译时回退另一语言。条件名称使用 `trait.effect.<效果短 ID>` 本地化键，缺键回退通用“遗传性状/基因性状”而不泄露内部 ID；拒绝反馈不显示当前隐藏的遗传数值。
- **特别订单派生**：每条 `SpecialOrder` 模板生成 `Data/SpecialOrders` 键 `sg.commission.<templateId>`，`Name="[<prefix>.name]"`、`Requester=NpcId`、`Duration=Week/TwoWeeks`、`Repeatable=true`、`RequiredTags="sg_commission_direct_only"`、`OrderType=""`、`Text="[<prefix>.text]"`、单个 `Donate` 目标（数量固定或 `{sg_quantity}`，`DropBox="SG_BreedingCommission_<safeSegment>"`，无地图 DropBox 动作/位置）、`Money` 与可选 `Friendship` 奖励、`CustomFields["StardewGenetics.Base/commission"]` 静态模板快照；`Strings/SpecialOrderStrings` 生成 `[<prefix>.name/.text]`（prefix 为 `sg.<owner>.<templateId>` 的安全段）。原版 `SpecialOrder.UpdateAvailableSpecialOrders` 不会直接抽到这些条目，只有 Base 概率刷新会实例化。
- **运行时判定**：Base 只读检视 Host `InspectEntity` 并用 `EvaluationPhenotypeAdapter.FromHostLookup` 取表型；要求物品为受管遗传材料、物种/角色/物品 ID 与模板一致、各条件效果存在且为 `PresentNumeric`、数值落在闭区间内。交付成功与否以 Host 权威事务结果为准；内容作者不直接写库存、Core 状态或存档。
- **诊断**：内容包/模板跳过原因通过 `IMonitor` 警告去重输出，前缀为 `Base commission diagnostic:`；运行时不因单条非法模板拒绝其他合法模板。默认 17 条模板已通过 JSON 结构、中英文键与静态可达性核对；真实游戏内 Content Patcher 编辑与加载仍待实机验证。
