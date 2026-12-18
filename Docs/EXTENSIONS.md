# 内容注册与扩展

## 分层
Core 提供定义注册、校验和扩展数据契约；Host 负责 SMAPI 内容发现、可信所有者身份及游戏效果适配；Base 正式定位为官方基础拓展包（Official Base Expansion）及独立 SMAPI 模组，是 Core/Host 的使用者而非通用玩法框架；Extensions 与其他遗传学玩法拓展包原则上处于同一架构层级，可不安装 Base 直接使用 Core/Host 正式公共能力。Base 不承担向第三方提供通用玩法框架、通用持久化框架、通用网络协议、通用事务引擎或插件系统的义务。果树及可种采集物当前仅要求扩展接口。

## 内容包
SMAPI manifest 使用独立 UniqueID，ContentPackFor.UniqueID 指向 StardewGenetics.Host，同目录放置 genetics.json。OwnerId 必须与 manifest UniqueID 一致，宿主独立提供可信身份。FormatVersion 为 1，Version 为数字 System.Version 字符串，Dependencies 为遗传包所有者 ID 而非任意 SMAPI 模组。

可选数组：Schemas、Species、Effects、Development、Reproduction、Mutations、MutationGates（可选自然突变稳定性门槛，未填写时不序列化并保持既有内容/有效规则指纹）、LifecycleStates/LifecycleTransitions（可选，未填写时不序列化并保持既有内容/有效规则指纹）、Interactions、Traits、Dosage、Carriers、Recipes。JSON 属性名不区分大小写，枚举支持名称。依赖拓扑排序，按定义类别跨包注册（Schemas→Species→Effects→Development→Reproduction→Mutations→MutationGates→LifecycleStates→LifecycleTransitions→Interactions→Traits→Dosage→Carriers→Bindings→Recipes）。错误包含所有者、类别、索引、错误码及可用时的资源 ID。缺文件或无效包阻止启动；失败不返回部分注册候选运行时。重复标识、缺失引用、非法模板/地址、冻结后修改及未授权跨命名空间引用均拒绝（生命周期转换至少一端须属调用者），且按所有者与类别确定性排序报告。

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
- 资源变更与存档兼容：缺定义、无效数据、错误存档 ID 或缺少已配置扩展生命周期定义时保留原存档并拒绝恢复；不按物种选择性恢复或静默重置。兼容指纹策略不替代语义等价校验。未配置新门槛/生命周期/策略时既有内容与有效规则指纹格式保持不变。A7 复核确认缺失/空 Schema 等无效声明注册按 `InvalidOrDuplicate` 拒绝而非抛出异常，扩展生命周期定义、物种策略及存档恢复边界保持既有契约；当前 Core/Host 进入开发/基础架构冻结及公共 API 软冻结；Base B0.1–B0.3 及 B0.3-R1 定向收敛已建立独立工程、最小运行基础、最终遗传内容资产兼容及 StardewUI Continued 最小只读 UI/本地化，B1 已替换为 46 种原版常规作物正式官方资源库、九大类性状、草莓/葡萄进阶配置与 Host 内置游戏效果契约引用（自动化验收候选，真实游戏、Content Patcher 与 StardewUI Continued 加载及效果待 B10 集中验证），SpaceCore/GMCM/Automate 未接入，Core/Host 不因 Base 的 UI 依赖新增第三方框架依赖，正式冻结仍待用户综合实机验收确认（见 ARCHITECTURE.md、ROADMAP.md）。

## 扩展存档
不透明字符串按所有者 ID 和键隔离，独立格式版本及乐观修订号。Core 的 ExtensionDataStore 负责键隔离、版本号与 expectedRevision 冲突检查及快照导出/恢复；它本身是内存数据结构，不负责调用者认证、载荷大小限制或磁盘原子写入。解释和迁移由扩展负责；不默认提供自动迁移回调。

若由宿主对外开放扩展数据读写，Host 必须负责所有者认证、授权、串行访问、载荷大小限制，并将快照纳入存档检查点及原子持久化。当前 IGeneticsHostApi 提供启动注册、只读 Query、只读 Resources/Mappings、事件订阅、受限宿主操作及客机只读授权视图/刷新通知（不授予写入），尚未提供独立的 Host 扩展数据写入 API；不得把 Core 存储结构描述为已经完成游戏侧持久化集成。此契约不替代缺失遗传定义保护。

## 定义校验与缺失保护
校验物种与结构关联、染色体及位点 ID、等位基因成员、重复位点坐标、模板标识和个体/配子倍性及副本数；配子倍性与基因内容必须一致，不完整或不均衡配子可表达。性状/剂量表达须在冻结前引用已注册效应并匹配离散或数值类型；突变与互作可声明可选物种限定。必需位点、存活、生殖资格及工程权限另行判定。缺省染色体副本数的名义倍性回退及 Strict/Compatible/Ignore 指纹策略须结合现行规则核查；兼容模式不等于语义等价或自动迁移。结构及初始模板指纹使用版本化规范 JSON 和 SHA-256，排除显示文本、保留副本顺序；完整语义指纹还须覆盖生殖、突变、性状、互作和存活规则。

缺失或变化定义、无效数据、错误存档 ID 时保留原始存档，完整恢复成功前不返回可写状态。恢复兼容定义后重试原文。Host 禁止覆盖受保护存档；不要求按物种选择性恢复。测试存档重新生成仅允许显式授权。

实现状态统一在 REQUIREMENTS.md 核查。

## 第三方框架与内容映射边界
- SMAPI 与 Harmony 不进入 Core；Host 与 Base 可按职责使用 SMAPI/Harmony（Host 负责基础遗传材料、游戏实体及权威事务相关适配，Base 负责自身玩法相关适配），须明确职责边界，避免重复接管、相互覆盖或绕过 Host 权威入口；具体补丁冲突、执行顺序及兼容性在后续开发中验证。Host 通过 SMAPI 读取游戏最终资产并执行游戏适配，不自行解析 Content Patcher 补丁格式。Content Patcher 最终资产映射（H53）已在 B0.2 以正式资产 `StardewGenetics.Host/GeneticsContent`、`EditData` 兼容与 `IsConditionsApiReady` 就绪门控实现自动化候选；B0.3-R1 改为通过 SMAPI `GetApi` 代理的最小公开接口契约读取就绪状态（不反射、不缓存暂时失败），未就绪/API 不可用/读取失败等待至超时安全拒绝；`SmapiContentDiscovery` 保留 Host 自有内容包 `genetics.json` 入口并新增最终资产读取；不允许 Content Patcher 依赖侵入 Core，不重复建设资产加载框架，真实游戏/CP 时序待实机验证。
- Base UI 框架已确认选用 StardewUI Continued（Nexus Mods ID 43861，使用层级 Base），B0.3 本地只读核查实际版本 `0.6.4-unofficial-mushymato.1`、Mod ID `focustense.StardewUI`、程序集 `StardewUI.dll`（与原版 StardewUI 共用 Mod ID，需通过最低版本 `0.6.4-unofficial-mushymato.1` 区分；Continued 无独立 NuGet 包）。Base 通过复制自上游 MIT 许可源码的 `StardewUI.Framework.IViewEngine` 官方接口契约与 `Helper.ModRegistry.GetApi<IViewEngine>("focustense.StardewUI")` 集成，manifest 声明必需依赖并声明最低版本，不引用或分发 StardewUI 程序集；`assets/views/GeneticsBrowser.sml` 使用 StarML 声明式布局、INPC 数据绑定、重复列表、click 事件与 scrollable，`i18n/default.json`/`i18n/zh.json` 提供英文与简体中文文本，`sg-genetics-browser` 开发命令打开仅经 `IGeneticsHostApi.GetQuery().GetCatalog()` 冻结快照转换的只读浏览器（不修改材料/权威状态、不产生网络写入），缺失 API/未冻结/查询失败/空目录有明确状态；B0.3-R1 通过 SMAPI `PerScreen` 按屏幕隔离菜单控制器（关闭/返回标题只处理当前屏幕），API 不可用/异常时记录实际加载 StardewUI 模组名称与版本并明确要求 StardewUI Continued（Nexus 43861，最低 0.6.4-unofficial-mushymato.1），仅要求最低版本而不盲目拒绝未来兼容版本。真实游戏加载、渲染/输入/缩放、主机/客机/分屏与第三方资源实机展示仍待验证；B0.3 浏览器不是正式图鉴玩法。SpaceCore 1.28.4 已完成 `IApi`/`ISpaceCoreApi`、`Skills.RegisterSkill`、`Skill`/`Profession`、经验/等级接口、持久化/联机边界调查与隔离编译期/对象构造验证，但未接入 Base、未新增依赖；正式接入需直接引用程序集并另行评估分发。GMCM 1.16.0 已完成可选 API、快捷键/重置/保存与本地化评估，当前无 Base 玩家配置需求，未接入且未建立空菜单。Automate 后续按需研究且不得绕过 Host 材料身份及权威事务。SpaceCore/GMCM/Automate 不是 Core/Host 或 Base 当前依赖，第三方类型不得进入 Core 或公共 Core 契约。
- Base 通过正式公共 API 使用 Core/Host（只读查询/资源/映射/事件及受限宿主操作），不直接访问 Core 内部状态、Host 内部事务执行器/恢复日志/可写存储，不自行复制遗传算法或多人权威逻辑；Base 可按职责直接接入自身负责的游戏玩法机制（SMAPI、游戏 API、Harmony、Content Patcher、StardewUI Continued、SpaceCore 等），但受保护游戏实体、遗传材料及联合状态修改不得绕过 Host 权威事务/身份/库存/恢复/联机权限。Content Patcher 数据驱动内容与自定义代码扩展分别经声明注册和启动回调/宿主 API 接入，定义与游戏资产分别注册。Base 可拥有独立玩法持久化数据（见 PERSISTENCE.md），但不得成为 Core 遗传领域状态或 Host 权威事务状态的第二权威来源。
- 第三方独立使用：Core 与 Host 应能够作为独立遗传学框架被第三方模组使用；第三方模组可不安装 Base，直接使用 Core/Host 正式公共能力提供自己的遗传资源内容、作物/物种扩展、育种玩法、遗传工程设备、UI、经济及任务系统，并遵守资源注册、内容冻结、公共 API、Host 权威操作及多人联机契约。Base 正式定位为官方基础拓展包（Official Base Expansion），与其他玩法拓展包处于同一架构层级，不承担向第三方提供通用玩法/持久化/网络/事务/插件框架的义务；不得将 Base 设为 Core/Host 正常运行的强制依赖；不安装 Base 不自动拥有官方默认遗传资源或玩法内容；仅使用 Core 独立领域能力的调用方不应被强制要求依赖 Host 或 Base。Base 使用的 UI、技能/职业等框架不得成为 Core/Host 强制依赖；B0.1–B0.3 已通过静态架构测试验证 Base 对 Core/Host 的正式契约引用、依赖方向、不复制 Host/Core/StardewUI 程序集及官方内容归属 Base，并自动化验证 Host 公共 API 获取、版本/能力检查、最终资产映射/内容注册、冻结后目录校验、UI 只读目录转换/本地化/访问门禁；Base manifest 必需依赖 StardewUI Continued，但 Core/Host 不新增任何 UI/技能/配置框架依赖，无 Base 时 Host 提供空资产兜底且可使用第三方自有内容包/最终资产条目/启动回调；B0.4 仅文档确认第三方内容与扩展边界，不新增依赖或公共 API；真实游戏加载、真实 Content Patcher、真实 StardewUI Continued UI、缺失依赖、完整安装可行性及第三方实机兼容仍待后续 B0.5 与实机验证，当前不得描述为已完成验证。
- 第三方玩法数据与兼容（B0.4 确认范围）：支持第三方配置物种、NPC 偏好、商店、获取来源、加工设备/产品规则、任务、经济规则及其他已开放玩法数据；NPC 偏好必须数据驱动，支持玩家自定义及 Content Patcher 扩展，允许配置 NPC 唯一标识、适用物种和物品类别、目标性状及偏好范围、偏好权重、好感修正、本地化反馈及发现条件；未配置 NPC 保持原有逻辑。支持配置能力不等于承诺提供所有第三方 NPC 的完整默认配置；不强制依赖 SVE、RSV、East Scarp 或 AI 对话模组，不因兼容性承诺提前增加未经确认的依赖。框架策略：SMAPI 必需；StardewUI Continued 为 Base UI 必需；SpaceCore 在 B5 科研技能与职业实现时接入；Content Patcher 为可选内容扩展（最终资产映射已有自动化候选）；GMCM 为可选配置界面（当前无玩家需求未接入）；Automate 随实际自动化玩法需求调查。跨物种遗传工程、复杂染色体结构工程等暂缓内容不作为初版扩展承诺；第三方与 Base 共同遵守 Host 权威事务、材料身份、启动冻结与有效规则指纹约束。
- 扩展事件订阅仅在成功提交后获得通知，订阅者异常隔离且不能修改内部遗传状态；事件不持久化、不保证跨读档/重启重放，订阅者须自行按事务/事件身份去重并在需要时重新查询状态。

## 长期扩展边界
B0.4 确认开发从框架驱动转向玩法驱动：第三方玩法数据开放随实际玩法按需扩展，不提前建设通用玩法/持久化/联机/UI 基础设施；Base 初版不提供通用插件系统或通用玩法框架。初版暂缓跨物种遗传工程、复杂染色体结构工程、复杂多原料性状组合、自定义烹饪配方、独立酿造系统、复杂动态市场、品种认证/市场声誉/育种竞赛/知识产权、独立通用任务引擎及动态新物种/新作物解锁；果树、林木、高级菌类、采集物驯化、鱼类、动物、NPC 生育等长期扩展不属于当前冻结门禁。
统一注册体系扩充基因、性状及物种库，不重复造轮子。Host 通过 SMAPI 读取最终资产（含 Content Patcher 修改结果）并映射到现有 `GeneticContentPack`，不自行解析其补丁格式；游戏资产与遗传定义分别注册。未来果树、普通树木、菌类、采集物、鱼类、动物、NPC 按实际生命周期适配，复用遗传与事务能力；普通作物、花卉、果树、普通树木、蘑菇、采集物、鱼类、动物及第三方新增物种仅作为扩展能力验证场景，本轮不实现具体物种游戏接入/内容/玩法；鱼类可按实际需求支持野生始祖、个体材料及鱼塘繁育，不强制复用 Crop 生命周期，不预先承诺原版鱼塘计数与个体身份的映射方案。机器复用宿主输入输出事务；Base 长期玩法方向见 BASE_DESIGN.md，官方默认遗传资源及玩法平衡归属 Base。第三方框架依赖及扩展分发策略见 ARCHITECTURE.md，不进入 Core。动态新物种须专项解决启动冻结、定义版本、资产、存档及联机，不得直接解除冻结。当前只核查必要契约，不提前建立通用机器、脚本或 UI 框架；Base B0.1–B0.3 已建立独立工程、最小运行基础、官方最小内容资产框架及 StardewUI Continued 最小 UI/只读浏览器（自动化验收候选，真实游戏、Content Patcher 与 StardewUI Continued 加载待验证），现状与目标差异见 ARCHITECTURE.md。

### B4-R/B4-R1 第三方玩法数据边界补充（2026-12-18；B4-R1 同步 D03/D04/D07）

- **已确认原则（D07，配置优先、API 补充、自动适配优先、显式覆盖兜底）**：通过最终资产及 Content Patcher 支持第三方 NPC 偏好、委托、品鉴、加工、来源映射、本地化等；Core 资源注册支持物种、基因、性状及未来群体；版本、命名空间、引用校验、冲突诊断、本地化回退须明确；内容缺失不得静默删除材料或历史；自动适配为后续增强、不阻塞 B5，不建设通用插件框架，不硬编码特定大型模组。
- **第三方 NPC 偏好/需求/委托数据**：未来 Base 官方玩法数据资产应允许玩家与第三方通过最终资产/Content Patcher 配置 NPC 唯一标识、适用物种/物品类别、目标性状与偏好区间、权重、好感修正、本地化反馈、发现条件及可选需求/委托来源；未配置 NPC 保持原版逻辑；不强制依赖 SVE/RSV/East Scarp 或 AI 对话模组，也不把第三方类型写入 Core 契约。当前尚未实现 NPC 配置资产、版本/引用校验、冲突诊断与本地化方案（B29/B30/B31）；Base 现有 `i18n/default.json`/`zh.json` 为静态文本，第三方物种在正式 UI 中缺翻译时 `GeneticsBrowserText.DisplaySpeciesName` 回退通用“Unknown species”，效果名回退短标识（B45），需在 B8 前按 D07 明确数据驱动本地化/回退约定，避免暴露内部 ID 或显示错乱；内容缺失不得静默删除材料/历史。
- **第三方物种与实验植株**：Host `HostBreedingBindingIndex` 以内容包声明的 `seedling` 角色物品与植株映射为实验植株能力依据；Base `WorkbenchContent` 当前只为官方 `BaseOfficialContent.SpeciesSlugs` 的 46 物种自动生成 `Data/Objects`/`Data/Crops` 实验植株内容。第三方物种可由自己的内容包提供实验植株物品/作物与 `seedling` 映射后参与 Host 育种；按 D07，标准第三方作物尽可能自动生成实验植株/育苗映射为**后续增强**（不阻塞 B5），特殊物种显式覆盖，不安全适配仅禁用对应能力，不硬编码特定大型模组；当前不自动为任意第三方物种生成内容，不改变 Core/Host 依赖方向。
- **第三方品鉴/加工/来源映射**：按 D07 通过最终资产/Content Patcher 扩展，支持范围/校验/回退约定，不强制安装额外内容模组；具体字段/版本与自动适配范围在 B7/B8/后续阶段设计；不得让 Base 内容缺失导致材料/历史被删除或暴露隐藏遗传信息。
- **外部种质来源（D03 原则批准，B8 前专项，不阻塞 B5）**：区分物种、同物种多命名初始群体与获取来源；仅新始祖生成受群体影响，已有材料及后代不按渠道重生成，群体不是遗传性状。Core 管理可选群体及生成规则，Host 验证群体选择及身份事务，Base 管理渠道映射，第三方可扩展；未配置群体保持既有默认行为与默认初始群体/指纹；来源差异配置属 Base 官方玩法 JSON/Content Patcher 资产。指纹、存档兼容、旧档回退、多人一致性、商店/渠道来源识别与防刷取需 B8 前专项设计与验证；不得绕过 Host 伪造始祖基因型；本轮不实现、不修改 Core/Host。
- **C-01（已在 B4-R1 修复，自动化验收候选）**：工作台内容不再运行时读取磁盘 `assets/genetics.json`/Entry `breedingConfig`，统一通过 `BaseFinalContentProvider` 消费最终 `StardewGenetics.Host/GeneticsContent` 与 `StardewGenetics.Base/BreedingContent`，含递归保护、非法引用/缺失/冲突诊断、失效刷新与安全回退；Base Tests 8 项自动化模拟覆盖默认/最终种子映射与工作台配方编辑/合法第三方所有者覆盖/非法引用/重复加载与失效刷新/时序与递归；真实 Content Patcher/SMAPI 最终资产时序、第三方编辑实际生效与游戏内 `Data/Crops`/`Data/CraftingRecipes` 仍待 B10/专项实机验证。详见 ARCHITECTURE.md 与 REQUIREMENTS.md。
- **原版任务/委托扩展边界（D04）**：X03-A 原版普通交付任务/特别订单消耗安全已确认缺陷（Stardew Valley 1.6.15 程序集证据：`ItemDeliveryQuest`/`DeliverObjective`/`QuestContainerMenu`/`LostItemQuest` 等绕过 Host），现有 Host 契约无订单容器/托管与任务状态协调能力，按任务要求停止并提交设计建议，未修改 Host；X03-B Base 遗传委托在 B8 前采用原版兼容任务交互+Base 专有委托逻辑混合模式，优先复用原版任务/特别订单、长期/无期限才用最小 Base 状态、隐性需求不必创建任务、不建通用任务引擎；第三方/Base 委托不得绕过 Host 消耗/事务/权限。
- **无 Base 的 Core/Host 独立使用**：以上 NPC/物种/来源/任务扩展均不得使 Core/Host 反向依赖 Base 或第三方 NPC 模组；不安装 Base 的第三方仍可经正式最终资产/内容包提供物种/规则/映射并自行实现玩法；Base 的第三方兼容配置能力属于官方玩法数据，不建设通用插件/任务/持久化框架。真实 Content Patcher/第三方兼容实机验证仍集中 B10。
