# 内容注册与扩展

## 分层
Core 提供定义注册、校验和扩展数据契约；Host 负责 SMAPI 内容发现、可信所有者身份及游戏效果适配；Base 和 Extensions 实现玩法。果树及可种采集物当前仅要求扩展接口。

## 内容包
SMAPI manifest 使用独立 UniqueID，ContentPackFor.UniqueID 指向 StardewGenetics.Host，同目录放置 genetics.json。OwnerId 必须与 manifest UniqueID 一致，宿主独立提供可信身份。FormatVersion 为 1，Version 为数字 System.Version 字符串，Dependencies 为遗传包所有者 ID 而非任意 SMAPI 模组。

可选数组：Schemas、Species、Effects、Development、Reproduction、Mutations、MutationGates（可选自然突变稳定性门槛，未填写时不序列化并保持既有内容/有效规则指纹）、LifecycleStates/LifecycleTransitions（可选，未填写时不序列化并保持既有内容/有效规则指纹）、Interactions、Traits、Dosage、Carriers、Recipes。JSON 属性名不区分大小写，枚举支持名称。依赖拓扑排序，按定义类别跨包注册（Schemas→Species→Effects→Development→Reproduction→Mutations→MutationGates→LifecycleStates→LifecycleTransitions→Interactions→Traits→Dosage→Carriers→Bindings→Recipes）。错误包含所有者、类别、索引、错误码及可用时的资源 ID。缺文件或无效包阻止启动；失败不返回部分注册候选运行时。重复标识、缺失引用、非法模板/地址、冻结后修改及跨包未声明引用均拒绝，且按所有者与类别确定性排序报告。

```json
{"FormatVersion":1,"OwnerId":"Author.Plants","Version":"1.0.0","Dependencies":[]}
```

现有 DTO 不等于冻结 JSON Schema。依赖版本范围、本地化资产、未知属性拒绝、跨包引用强制校验、嵌套异常校验、自定义代码注入及热重载须按源码核查，不默认承诺支持。

## 启动注册与冻结契约

- 注册阶段：由可信宿主在启动时创建 `RegistrationSession`，按所有者命名空间发放 `IGeneticsRegistry`（core 保留）；内容包与代码扩展共享同一注册面。声明式内容加载按上述类别阶段执行，失败时不发布候选运行时；代码扩展通过 Host `RegisterStartup` 或宿主 `RegistrationSession` 在冻结前注册。
- 资源校验阶段：定义注册时校验身份/引用/结构/模板/重复项；跨资源表达引用在冻结前校验（如性状/剂量引用的效应及类型）。非法或缺失引用被拒绝，不静默丢弃或部分注册。
- 注册完成及冻结阶段：`FreezeRules` 冻结全部注册器并计算有效规则指纹；冻结后所有注册（含生命周期定义与物种策略）失败，运行期不提供修改已冻结规则或热重载能力。定义/规则变更必须通过启动内容版本变更并处理存档兼容，不在运行中替换。
- 扩展生命周期定义：`RegisterLifecycleState`/`RegisterLifecycleTransition` 注册所有者命名空间内的新状态及转换（转换至少一端须属调用者），核心级定义应用到该 Core 创建/恢复的每个存档；未注册扩展定义的旧存档在新 Core 中拒绝恢复，恢复时保留原文。未知状态/转换或终止状态出发的转换被拒绝。
- 物种策略：确实需要自定义代码的物种可在启动期通过 `RegisterSpeciesKernel` 注册每物种唯一策略（ID 与物种均须所有者命名空间）。策略工厂接收 `GeneticKernelContext`（物种、结构、分离参数及默认 `IGeneticKernel`），可复用默认分离/克隆算法；数据驱动的结构、倍性、发育、繁殖、突变、稳定性门槛、互作/表达与生命周期定义优先用声明规则表达。每个物种仅一个策略，重复/非法/冻结后注册拒绝；策略 ID/版本进入有效规则指纹与目录描述符，代码版本由宿主运行时修订另行标识。
- 资源变更与存档兼容：缺定义、无效数据、错误存档 ID 或缺少已配置扩展生命周期定义时保留原存档并拒绝恢复；不按物种选择性恢复或静默重置。兼容指纹策略不替代语义等价校验。未配置新门槛/生命周期/策略时既有内容与有效规则指纹格式保持不变。

## 扩展存档
不透明字符串按所有者 ID 和键隔离，独立格式版本及乐观修订号。Core 的 ExtensionDataStore 负责键隔离、版本号与 expectedRevision 冲突检查及快照导出/恢复；它本身是内存数据结构，不负责调用者认证、载荷大小限制或磁盘原子写入。解释和迁移由扩展负责；不默认提供自动迁移回调。

若由宿主对外开放扩展数据读写，Host 必须负责所有者认证、授权、串行访问、载荷大小限制，并将快照纳入存档检查点及原子持久化。当前 IGeneticsHostApi 提供启动注册、只读 Query、只读 Resources/Mappings、事件订阅、受限宿主操作及客机只读授权视图/刷新通知（不授予写入），尚未提供独立的 Host 扩展数据写入 API；不得把 Core 存储结构描述为已经完成游戏侧持久化集成。此契约不替代缺失遗传定义保护。

## 定义校验与缺失保护
校验物种与结构关联、染色体及位点 ID、等位基因成员、重复位点坐标、模板标识和个体/配子倍性及副本数；配子倍性与基因内容必须一致，不完整或不均衡配子可表达。性状/剂量表达须在冻结前引用已注册效应并匹配离散或数值类型；突变与互作可声明可选物种限定。必需位点、存活、生殖资格及工程权限另行判定。缺省染色体副本数的名义倍性回退及 Strict/Compatible/Ignore 指纹策略须结合现行规则核查；兼容模式不等于语义等价或自动迁移。结构及初始模板指纹使用版本化规范 JSON 和 SHA-256，排除显示文本、保留副本顺序；完整语义指纹还须覆盖生殖、突变、性状、互作和存活规则。

缺失或变化定义、无效数据、错误存档 ID 时保留原始存档，完整恢复成功前不返回可写状态。恢复兼容定义后重试原文。Host 禁止覆盖受保护存档；不要求按物种选择性恢复。测试存档重新生成仅允许显式授权。

实现状态统一在 REQUIREMENTS.md 核查。

## 第三方框架与内容映射边界
- SMAPI 与 Harmony 仅由 Host 使用，Core 不依赖；Host 通过 SMAPI 读取游戏最终资产并执行游戏适配，不自行解析 Content Patcher 补丁格式。当前 `SmapiContentDiscovery` 仍只读取自有内容包的 `genetics.json`，Content Patcher 最终资产映射（H53）尚未接入，时序与映射适配留待 B0/对应阶段验证；不重复建设资产加载框架。
- 未来 UI 框架、技能/职业框架（如 StardewUI、SpaceCore、GMCM 等）的最终选择与实际接入须按用户确认的依赖策略在 B0 及玩法阶段完成；当前不引入非必要运行时依赖。第三方类型不得进入 Core 或公共 Core 契约。
- Base 通过 Host 公共 API 获取只读查询/资源/映射/事件与受限宿主操作，不直接访问 Core 内部状态、Host 内部事务执行器/恢复日志/可写存储，不自行复制遗传算法或多人权威逻辑；Content Patcher 数据驱动内容与自定义代码扩展分别经声明注册和启动回调/宿主 API 接入，定义与游戏资产分别注册。
- 扩展事件订阅仅在成功提交后获得通知，订阅者异常隔离且不能修改内部遗传状态；事件不持久化、不保证跨读档/重启重放，订阅者须自行按事务/事件身份去重并在需要时重新查询状态。

## 长期扩展边界
统一注册体系扩充基因、性状及物种库，不重复造轮子。Host 读取 SMAPI 最终资产（含 Content Patcher 修改结果），不自行解析其补丁格式；游戏资产与遗传定义分别注册。未来果树、普通树木、菌类、采集物、鱼类、动物、NPC 按实际生命周期适配，复用遗传与事务能力；普通作物、花卉、果树、普通树木、蘑菇、采集物、鱼类、动物及第三方新增物种仅作为扩展能力验证场景，本轮不实现具体物种游戏接入/内容/玩法；鱼类可按实际需求支持野生始祖、个体材料及鱼塘繁育，不强制复用 Crop 生命周期，不预先承诺原版鱼塘计数与个体身份的映射方案。机器复用宿主输入输出事务；Base 玩法扩展见 BASE_DESIGN.md。第三方框架依赖及扩展分发策略见 ARCHITECTURE.md，不进入 Core。动态新物种须专项解决启动冻结、定义版本、资产、存档及联机，不得直接解除冻结。当前只核查必要契约，不提前建立通用机器、脚本或 UI 框架。
