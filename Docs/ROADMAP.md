# 开发路线图

唯一需求状态来源：[REQUIREMENTS.md](REQUIREMENTS.md)。本文件只维护阶段、优先级及交付门禁；历史实现与验证记录以 Git 历史为准。

当前阶段：B4 传统育种与实验植株（**自动化验收候选完成**；B5–B10 未开始）。B3 种质资源库及 B3-R1 记录保留；B4 已交付育种工作台/实验植株/育苗/取苗/移栽/人工自交杂交批次/三级预测与可见性过滤/恢复与只读客机摘要，Production Tests 985/985、Base Tests 118/118、各 Release Rebuild 0 警告/0 错误、打包与 `git diff --check` 通过，真实游戏/UI/存档/联机/性能/平衡待 B10。B0.1–B0.3/R1 工程、运行基础、内容框架、StardewUI Continued 最小 UI/浏览器与本地化记录保留；B0.4 完成需求与路线收敛；B0.5 与 B0.5-R1 完成最小统一开发安装包与 Host API 暴露修复（`scripts/package-dev.ps1`，产物 `out/StardewGenetics.Dev/` 与 `out/StardewGenetics.Dev-0.1.0-alpha.zip`）；B1 已建立全部 46 种原版常规作物正式遗传资源、九大类性状、3 套结构规范、229 条游戏映射、始祖初始群体、成熟突变/稳定性门槛及初版遗传平衡配置，确认草莓（四倍体）与葡萄（三倍体）进阶作物并替换原验证样本；Host 增加内置生长速度/花色效果契约并在启动冻结前注册，现有成熟突变/稳定性、自然授粉、克隆、生长与花色路径按资源映射即可工作；B1-R1 为全部官方作物增加同物种异交授粉规则与 Host 多规则自然授粉选择，修复非存活种子种植门禁；B1-R2 按用户确认的初版临时兼容策略增加 Host 巨型作物形成门禁：候选矩形内存在受遗传管理的 Crop 时阻止巨型化，未受管理候选保持原版机制，不删除/修改/重新登记遗传材料，不影响成熟/自然授粉/收获/再生，完整巨型作物遗传支持留待未来独立拓展。B1-R2 自动化实测 Production Tests 927/927、Base Tests 48/48、解决方案 Release Rebuild 0 警告/0 错误、打包脚本通过；B2 已完成遗传信息悬停与材料详情、自动发现图鉴（物种/已观察性状/允许时倍性；等位基因与基因型保留至 B5 检测，克隆按实际遗传等价继承、有性后代不继承）、统一信息可见性与四档科研难度候选规则、本地偏好/官方 JSON/存档状态三类配置边界、StardewUI Continued 正式图鉴与详情界面、原创像素图标与中英本地化、B2 存档知识持久化与主机权威只读客机同步，以及 Host 最小只读实体遗传检查扩展（`IGeneticsHostEntityInspection`/`HostApiCapabilities.EntityInspection`）；B2 自动化实测 Production Tests 930/930、Base Tests 70/70、Core/Host/Base 独立 Release Rebuild 与解决方案 Release Rebuild 0 警告/0 错误、`scripts/package-dev.ps1` 打包布局校验与 `git diff --check` 通过；B3 已完成 Host 权威种质库存储（Core 检查点 ExtensionDataStore + `core.stored` 联合校验）、虚拟槽联合库存/事务/恢复日志集成、受限 `IGeneticsHostGeneBank` 存入/取出/记录合并/共享保护操作与确认令牌、Base 正式种质库 UI/分页/筛选/搜索/分组/比较/收藏/保护/批量/一键存入/一键合并、收藏按玩家与存档隔离、客机只读过滤共享快照、本地化/像素图标与 F9/图鉴入口/`sg-bank`，并修复 B2 图鉴保存重试与悬停缓存/最近实体有效性；B3 自动化实测 Production Tests 966/966、Base Tests 94/94、Core/Host/Base/解决方案 Release Rebuild 0 警告/0 错误、`scripts/package-dev.ps1` 生成含 `GeneBank.sml`/精灵/本地化的统一开发包并校验布局、`git diff --check` 通过；B3-R1 定向修复完成空槽创建写入准备、存入来源意图、保护回执严格校验、受保护合并禁止与受保护手动取出意图、权威快照收藏维护、客机 50,000 条上限/难度与 CodexRevision 校验、单次地址索引与分组尝试上限、RGBA 模板保真及交错恢复证据回归，自动化实测 Production Tests 974/974、Base Tests 97/97、构建/打包与 `git diff --check` 通过；生产/感官/营养/加工/抗逆等其余效果仅完成定义与表型计算，真实游戏效果、真实 StardewUI/Harmony/分屏/存档/双机联机、B0.5 剩余实机验收及玩法平衡集中至 B10 与综合发布准备和玩家预览阶段验证。Core 保持开发冻结，Host 保持基础架构冻结，公共 API 保持软冻结候选 `0.2.0-alpha`；`RealRemoteWritesEnabled=false` 保持，综合实机验收、真实双机/保存持久化及其他未完成门禁保留。

## A — Core 与 Host 收敛（已完成，开发冻结基线）

A1–A7 软件开发与自动化验收已结束，Core 进入开发冻结、Host 进入基础架构冻结、公共 API 进入软冻结。已完成统一需求与架构文档的收敛，并对 Core/Host 生产源码、测试纳入范围及现有事务实现进行审查。种植、植株移除及收获现统一复用 `HostJointInventoryAdapter` 的库存应用状态机；收获专用适配器仅保留物理扫描/守卫和提交后 Crop 标记清理。旧版遗传引擎继续冻结，仅作历史参考。

后续按以下顺序推进，避免重复实现已通过验证的功能：
1. C31/C32、H51–H53 冻结前扩展能力：A6 已补齐候选公共查询/纯预测/独立稳定性查询、扩展生命周期定义与物种策略注册、Host 状态/资源/事件/受限操作契约及自动化验证；A7 完成集中审查与冻结候选收敛，公共 API 仍为候选 `0.2.0-alpha`。A7 时 Content Patcher 最终资产映射尚未接入；B0.2 已实现自动化候选，真实 Content Patcher/游戏验证、未来物种扩展、Base 玩法接入与综合实机验收仍待后续。
2. Host 联合事务恢复：主动性能收敛结束，后续仅处理实际功能缺口及验收发现的问题；不扩大恢复边界，不引入跨事务验证缓存。性能与长期数据增长纳入综合验收。
3. 普通作物成熟周期主动功能扩展结束，保留完整游戏构建及综合实机验收门禁，仅修复验证发现的缺陷；死亡与移除主动功能扩展亦结束（Core Tests #1897 通过），保留 Host 完整构建及综合实机验收门禁；后续收获工作转为集中审查与验证，不重复建设死亡事务或恢复机制。
   - A1 收获交付批次：已完成普通非遗传物品精确槽位写入、前态检查、结果验证及逆序补偿，再复用 `HostHarvestPhysicalMutationBatch` 统一遗传产物与普通物品的有序执行及补偿，并已接入特殊副产物、多产量、花色、授粉子代兑现和镰刀路径；已实现部分直接复用。
   - 地面掉落遵循原版生命周期：只完成创建、拾取、明确销毁、原版实际转移及保存省略的材料一致性；不新增掉落物持久化、跨存档重建或专项恢复框架。现有交付路径进入集中验证，不扩大原版保存边界。
   - A1 主机普通田间收获覆盖 Grab 首件及额外产物、普通/强制镰刀、花色、授粉子代和小麦/纤维/向日葵特殊产物；当前限定范围的生产入口已接入，收敛缺陷并集中验证，不再扩建临时掉落持久化。祝尼魔、其他容器与多人适配按后续阶段推进。
   - 采用阶段级集中开发与验证，优先交付可独立验证的完整子阶段；额度不足时保留安全交付边界，不降低验证要求。涉及游戏实体的收获阶段完成后执行必要的完整游戏构建。
4. A2 材料身份与物理数量一致性：第一、第二批主机常规库存、堆叠/拆分、容器转移、商店及出货结算的生产入口已接入，具体需求状态见 REQUIREMENTS.md。第三批已完成源码集中收敛、必要测试补齐及 Host NetInt 编译错误修复；第三批限定范围的 Production Tests 与 Host Release 构建均已通过，具体验证证据见 REQUIREMENTS.md；源码与自动化验证收尾，不重复建设事务或扩大业务范围。A2 保留综合实机验收门禁（主机背包、游标、普通/大箱子、商店回购/次日转售、主/迷你出货箱、保存重载及连续操作/错误补偿），不得据此宣布 Core/Host 已冻结；A1 及其他阶段的交付门禁仍按各自实际验证结果核定。客机、特殊容器及加工按后续对应阶段处理。
5. A3 多人联机 Host 权威（按阶段交付；唯一需求状态与验证结果见 REQUIREMENTS.md）。遵循 [MULTIPLAYER.md](MULTIPLAYER.md)，逐阶段开放真实业务，不重复 A1/A2。各阶段先完成源码、集中自动化和必要 Host 构建；真实游戏行为保留专项/最终实机门禁。A3.3-C 实机验收经用户确认暂缓，不阻塞可独立验证的软件开发，真实写入门禁不因此开放。
   - **A3.1 传输、身份与安全门禁**：SMAPI 消息、peer 生命周期、握手/会话、只读 probe、有界队列与错误来源/载荷拒绝；不开放写入。验收：双机真实握手与定向消息往返，拒绝路径不得改变受管理状态。
   - **A3.2 最小端到端库存切片**：可信行动者、远端 Farmer 与精确槽位观察、只读授权视图及修订；只读切片不代表完整事务或真实写入安全，真实写入前必须证明远端 NetFields 与保存边界。
   - **A3.3 协同事务框架与受控执行**：Host 授权、所属客机受控执行证据、Host 独立验证后经统一 Core 事务提交；规范拆分请求/查询语义、串行门禁、保存冻结、隔离/墓碑与重连重传。A3.3-A/B 软件与自动化完成；A3.3-C 真实联机拆分及有限写入实机验收暂缓，真实写入门禁关闭。
   - **A3.4 普通田间生命周期**：客机始祖登记、种植、Grab/普通/强制镰刀收获、移除、地面拾取与明确销毁；Host 权威实体变更与客机库存前后态验证。真实写入关闭，范围及状态见 REQUIREMENTS.md。
   - **A3.5 现有 A2 容器、商店/出货与消耗路径**：共享协调器字段账本承载背包↔普通/大箱子、出货、商店及消耗意图与 Host-only 结算/回购退出；原版互斥锁/访问权、菜单/钱包/副作用与同步未证明，生产存储适配保持阻塞拒绝。
   - **A3.6 授权视图同步与生命周期收口**：严格差量、修订下限、主动/重连/过期刷新、跨业务 RequestId、结果 Operation 与终态防降级、Rejected→Quarantined、重传限速与保存窗口边界；软件层完成，真实双机与保存持久化仍待实机验收。
   - **A3.7 Core/Host 全局稳定性与代码收敛**：修复花卉联合事务子代角色校验、保存前置失败统一冻结、联机历史查询非终态隔离、运行时规则指纹纳入、初始观察与主动刷新单在途竞争；收敛收获成熟周期/收获计划/联机协议公共逻辑与 Core 规范化 JSON，有限优化收获重复扫描与批量花色候选恢复，补齐生产测试纳入与染色体重组回归。A3.7-R1 进一步区分查询未命中/超时/冲突与真实业务终态，修复重连重复申请超时，补齐子代染色体副本、规则指纹兼容与收获事件身份/负载指纹校验。不进入 A4/Base/未来物种，保留真实写入门禁关闭；有限优化不代表 C29 全面完成，综合实机与性能/长期数据增长门禁仍待验收，Core/Host 未冻结。
    **A4 剩余原版生命周期与生产入口**：按 A4.1–A4.8 完成核查与接入：容器销毁保护与持久槽扩展、种子制造机克隆与普通机器消耗统一事务、花盆种植/生命周期复用、祝尼魔自动收获与祝尼魔屋输出箱、纯无性/蘑菇物种始祖与克隆规则边界、生命周期/恢复/联机门禁与自动化测试。`RealRemoteWritesEnabled=false` 保持，真实双机、真实机器/花盆/祝尼魔实体行为及综合实机验收仍为开放门禁；本轮不进入 A5/Base，Core/Host 不冻结。具体需求状态仅见 REQUIREMENTS.md，验证见 TESTING.md。
    **A5 遗传内核完善与领域规则收敛**：按 A5.1–A5.12 收敛 Core 遗传领域模型、结构/模板校验、配子倍性与空载体互补规则、有性/无性繁殖、突变稳定性门槛与物种限定、表达交叉引用、家系恢复一致性、确定性排序、稳定快照及有限复制/查询优化；Host 仅完成既有生产入口契约回归及构建验证。Production Tests 881/881、Host Release Build 14 个既有警告/0 错误；不进入 A6 公共 API 冻结或 Base，公开纯预测/稳定性查询、真实综合实机验收与未来物种扩展仍为开放门禁。具体需求状态仅见 REQUIREMENTS.md，验证见 TESTING.md。
    **A6 公共 API 与扩展契约完善**：按 A6.1–A6.12 完成候选公共查询（能力/目录、结构/表达、兼容性、显式随机模拟、纯繁殖概率预测、独立稳定性查询）、扩展生命周期定义与物种策略注册、Host 公共 API（状态/权限、只读资源/映射、事件订阅、受限宿主操作与重复提交幂等）、错误/版本/兼容契约及最小扩展调用方验证；保持 `RealRemoteWritesEnabled=false`，不实现 Base、未来物种玩法、Content Patcher 加载器或 UI/技能框架，不新增文档结构或依赖。Production Tests 893/893、Host Release Build 14 个既有 nullable 警告/0 错误；A6 完成软件开发与自动化结束条件，不进入 A7、不宣布 Core/Host 最终冻结；真实综合实机验收、A4–A6 集中独立审查、A7 最终 API 冻结与 Base 仍为开放门禁。具体需求状态仅见 REQUIREMENTS.md，验证见 TESTING.md。
    **A7 Core/Host 最终收敛、验收与冻结准备**：完成 A7.1–A7.12 集中审查、A4–A6 独立复核与最小修复：修复未知规则纯预测限制码、无效/空注册引用错误语义、遗传变化历史引用授权、Host 保存加载失败清理与恢复门禁顺序、有效初始化扫描重复恢复；通过契约标注与空值校验消除 Host 14 个既有 nullable 警告。公共 API 保持候选 `0.2.0-alpha`，存档/检查点格式保持 v1，`RealRemoteWritesEnabled=false` 保持。最终实测 Production Tests 896/896（0 失败/0 跳过）、Core Release Rebuild 0 警告/0 错误、Host Release Build 0 警告/0 错误；建立 Core/Host 冻结候选基线；当时 B0/Base 进入与正式冻结均待用户确认（用户随后已确认 Base 架构及第三方框架选型并进入 B0 准备，见本文件当前阶段）；Content Patcher H53、未来物种玩法及 Base 玩法/框架集成仍延期且未实现。具体需求状态仅见 REQUIREMENTS.md，验证见 TESTING.md。
6. 收敛当前冻结范围内的遗传规则与扩展契约缺口（C31/C32、H51–H53）：`ContractGeneticKernel` 经 `ChromosomeSegregation.Split` 已具备 `RecombinationPer100` 算法、冻结参数接入与 A3.7 自动化回归（生产默认零率），A6 已补齐候选公共查询、扩展生命周期/物种策略与 Host 接入边界，A7 已完成集中审查、自动化验收与 Core/Host 冻结候选基线（后续 B0.2 已实现 Content Patcher 最终资产映射自动化候选，真实游戏验证待实机）。用户已单独确认 Base 架构与框架选型并进入 B0 准备，不改变综合实机验收门禁；Core/Host 正式冻结、综合实机验收（保存重载、满包、再生、多产物、花色、多人竞争、重连和兼容性）及真实双机/保存持久化仍为开放门禁，不得因自动化通过或 B0 架构定稿而视为已通过；双机实机环境当前不具备，真实远端写入保持关闭。允许 Base 开发与基础设施实机验证并行，但不得据此宣称正式冻结或实机验收完成。

果树及可种采集物当前只要求具备合理扩展契约，不提前建设专用生命周期。恢复目标仍为最近有效存档，不无限扩张未保存进度恢复。

## B — Base 玩法开发

**当前阶段：B4 传统育种与实验植株（自动化验收候选完成）；B5–B10 官方玩法未开始**

B0 的目标已经收敛为：建立能够进入正式玩法开发的最小有效工程基础，并完成初版官方玩法需求与架构边界确认。B0.1–B0.3 及 B0.3-R1 的软件实现与自动化验收候选记录保留（详见 REQUIREMENTS.md、TESTING.md）；真实游戏及第三方框架集成验证门禁不变。B0.4 只完成文档收敛，不将玩法需求标记为已实现。原计划的“B0.4 独立通用持久化与多人玩法基础设施建设”已取消，持久化、多人同步、权限、配置和 UI 随具体玩法实现。B0.5 已完成最小统一开发安装包及自动化/打包验收候选，真实游戏集成验证仍待用户执行；不将自动化、构建或打包通过描述为实机验收通过。

B0.1 已完成自动化验收候选：建立 `StardewGenetics.Base/` 独立工程、SMAPI manifest、ModEntry、Host 公共 API 获取与版本/能力检查、最小生命周期接入、README、独立测试及 `StardewGenetics.sln` 生产构建入口；Base 项目引用 Core/Host 公共契约且不复制 Host/Core 程序集，旧 0.8.x 继续排除于生产构建；Base 不修改游戏实体或遗传状态。B0.2 已完成自动化验收候选：Host 建立正式最终资产 `StardewGenetics.Host/GeneticsContent` 读取/映射与 Content Patcher 就绪门控，保留 Host 自有内容包 `genetics.json` 与启动回调入口；Base 提供 `assets/genetics.json` 最小官方样本（防风草、土豆及临时验证参数，非完整内容库/最终平衡）、参与冻结前 `RegisterStartup` 窗口并在冻结后校验官方目录；兼容 Content Patcher `EditData` 但不引入其强制依赖。B0.3 已完成自动化验收候选：Base 接入 StardewUI Continued 0.6.4-unofficial-mushymato.1（Mod ID `focustense.StardewUI`，官方 `IViewEngine` 接口契约、manifest 必需依赖、`assets/views/GeneticsBrowser.sml`、英/中本地化与 `sg-genetics-browser` 只读开发命令），浏览器仅通过正式 `GetQuery().GetCatalog()` 读取冻结目录并展示物种/结构/染色体/位点/等位基因/映射/规则，不含正式图鉴玩法、材料修改或网络写入；完成 SpaceCore 1.28.4 技能/经验/职业能力调查与隔离编译期验证、GMCM 1.16.0 必要性评估（后两者未接入 Base、不新增依赖）。B0.3-R1 完成集中审查后定向收敛自动化候选：Content Patcher 通过 SMAPI `GetApi` 最小公开接口契约等待就绪（暂不可用/读取失败不缓存、等待至超时安全拒绝、缺失 CP 正常启动），`StartupApi` 分离规则冻结与 Host 运行时就绪（运行时指纹/补丁安装失败不发布成功并回滚补丁），Base 统一失败清理与事件退订，UI 通过 SMAPI `PerScreen` 隔离菜单状态并补充 StardewUI 共用 Mod ID/最低版本诊断。真实游戏加载（无 Base、含 Base、缺少 Host、退出重进）、真实 Content Patcher 最终资产与冻结时序、真实 StardewUI Continued 加载/渲染/输入/本地化/分屏及第三方资源展示尚未执行；Base 独立玩法持久化边界、联机玩法职责验证与统一打包安装结构尚未实施；B0.4 已完成玩法需求与架构定位的文档收敛（不含玩法实现），不存在已完成的真实游戏验收或正式第三方框架实机兼容性验证。B0.5 已完成现有构建与 ModBuildConfig 能力调查、最小统一开发安装包（`scripts/package-dev.ps1`，产物 `out/StardewGenetics.Dev/` 与 `out/StardewGenetics.Dev-0.1.0-alpha.zip`）、Host/Base 工程版本与 manifest 对齐及打包契约测试（自动化与打包验收候选结果见 TESTING.md）；真实游戏加载、缺失/不兼容依赖、Content Patcher、StardewUI Continued、分屏、Harmony 回滚及双机/保存持久化验证门禁保留。

架构与选型边界以 [ARCHITECTURE.md](ARCHITECTURE.md) 为准：Base 正式定位为**官方基础拓展包（Official Base Expansion）**及独立 SMAPI 模组（单一工程），与其他遗传学玩法拓展包处于同一架构层级，是 Core/Host 的使用者而非通用玩法框架；官方默认遗传资源、基础作物遗传玩法、育种科研、种质资源、品鉴、NPC、任务、经济、官方 UI/设备与玩法平衡归属 Base；Base 可按职责直接接入游戏与已确认第三方玩法框架，但受保护实体、遗传材料及联合状态修改必须通过 Host 权威事务/正式公共操作接口；Base 可拥有独立玩法持久化数据但不得成为 Core/Host 第二权威来源，实际数据/同步随玩法按需实现；第三方可不安装 Base 独立使用 Core/Host。UI 框架已确认选用 StardewUI Continued（Nexus Mods ID 43861，使用层级 Base，B0.3 完成 0.6.4-unofficial-mushymato.1 最小接入自动化候选，真实游戏验证待执行），不是未经区分的原版 StardewUI；Content Patcher 已按 B0.2 兼容路径接入最终资产映射，SpaceCore 1.28.4 仅完成能力调查与隔离编译期验证（计划在 B5 科研技能与职业实现时接入），GMCM 1.16.0 已完成必要性评估未接入（B2/配置需求出现时再评估），Automate 后续按需研究。

B0.4 已完成事项（仅文档）：
1. 确认 Base 正式定位为官方基础拓展包（Official Base Expansion），处于与第三方玩法拓展包相同的架构层级，不承担通用玩法/持久化/网络/事务/插件框架义务。
2. 收敛 B0.4 初版官方玩法需求与设计原则（完整权威需求见 [BASE_DESIGN.md](BASE_DESIGN.md)），完成 0.8.x 历史设计调查与继承/调整/暂缓/待确认分类，完成现有架构与公共 API 能力差距核查。
3. 修正架构定位与开发模式：从框架驱动转为玩法驱动（确定玩家体验 → 明确玩法 → 核查现有能力 → 最小可玩闭环 → 自动化与实机验收 → 平衡调整），取消原 B0.4 独立通用持久化与多人基础设施建设计划；持久化、多人同步、权限、配置和 UI 随对应玩法按需实现。
4. 同步 REQUIREMENTS、ARCHITECTURE、TESTING、PERSISTENCE、MULTIPLAYER、EXTENSIONS、API、Base README 与 AGENTS 中的定位、状态、路线及门禁说明；未修改生产源码、测试源码或实际玩法配置。

B0.5 自动化与打包验收候选已完成（真实游戏集成验证待用户执行）：
1. 最小统一开发安装包已建立：统一 Host/Core 与 Base 目录结构、依赖声明、程序集分布、精确文件白名单与 zip 产物，可由 `scripts/package-dev.ps1` 重复生成并自动校验。
2. 真实游戏与框架集成验证待用户按 [TESTING.md](TESTING.md) 的 B0.5 整合步骤执行：无 Base/含 Base/缺失或不兼容依赖/退出重进、真实 Content Patcher 最终资产与就绪时序、真实 StardewUI Continued 加载/渲染/输入/本地化/分屏、Harmony 部分补丁失败回滚、第三方内容展示；双机真实联机与保存持久化门禁保留。
3. 最小可运行验收安装包已就绪；不提前建设通用持久化或多人基础设施。

B1 自动化验收候选已完成（2026-12-17，真实游戏效果与平衡待 B10 集中验证）：
1. 基于本地 Stardew Valley 1.6.15 实际游戏数据核查 50 条 `Data/Crops` 记录，确定 46 种原版常规作物覆盖清单；四季野生种子 495–498（随机采集物来源）与混合种子 770 保持原版未管理路径，不伪造常规作物遗传映射。
2. 在 `StardewGenetics.Base/assets/genetics.json` 建立正式官方资源：46 物种、3 套结构规范（标准 5 染色体/17 位点、草莓 4 染色体/13 位点、葡萄 3 染色体/12 位点）、16 个 Base 效果 + 2 个 Host 内置游戏效果、53 条性状规则、11 条剂量规则、88 条突变规则、3 条成熟稳定性门槛、13 条互作规则、46 条发育规则、138 条繁殖规则（46 自交/授粉 + 46 同物种异交/授粉 + 46 克隆）与 229 条游戏实体映射；替换防风草/土豆最小样本及 `sample_vigor`。
3. 九大类性状覆盖完整；普通作物以二倍体标准规范与简单显性/中性性状为主；草莓四倍体与葡萄三倍体集中剂量表达、同染色体相位互作、重组倾向、稀有突变等位基因、负面/取舍与遗传稳定性风险；始祖初始群体采用物种加权合法基因型、默认回退与确定性 `Create` 固定基因型，来源差异受现有 Host 识别能力限制保留能力缺口。
4. Host 增加内置游戏效果契约/处理器（`StardewGenetics.Host.effect.growth_speed`、`flower_color`）并在 `StartupApi.Complete` 冻结前注册，使现有生长/花色钩子可按官方内容兑现并避免映射花卉被花色门禁阻断；成熟突变/稳定性、自然授粉/克隆按现有 Core/Host 路径运行。其余生产/感官/营养/加工/抗逆/外观光泽效果仅定义与表型计算，待在对应后续玩法兑现（B4 已完成传统育种与实验植株，B5–B9 继续）。
5. 同步 Base 英/中物种本地化（46 种）、浏览器测试与 Content Patcher 验证材料；B1 仅交付自动化与打包验收候选，未启动真实游戏、未进入 B2。

B1-R1 自然授粉与遗传生命周期定向收敛自动化验收候选已完成（2026-12-17）：
1. 自然授粉：保留既有每物种自交/授粉与克隆规则，为全部官方作物增加同物种异交/授粉规则（`CompatibleSpecies=[]`，不开放跨物种）；Host 新增纯逻辑 `NaturalPollinationRuleSelector`，按各规则合法候选权重在自交与同物种异交规则间选择，保留自身候选、九宫格候选及候选权重，Core 传粉/受精凭证、周期幂等与恢复系统不改动；`ModEntry.EnsurePollinationCycle` 不再因多条规则跳过结籽。
2. 非存活子代种植门禁：Core `PlantingPreparation` 复用 `DevelopmentRules.Evaluate` 在候选事务中拒绝 `Viable=false` 种子，`Host` 本地/远端种植路径传入现有 `core.Development`；可存活但不育材料仍可种植，拒绝时事务不准备、不扣种子、数量与恢复机制不变，不育与遗传规则不变。
3. 巨型作物安全性调查（后续由 B1-R2 处置）：确认原版 `Crop.TryGrowGiantCrop` 在 `Crop.newDay` 中直接清空 3×3 `HoeDirt.crop` 并生成未绑定 GiantCrop，绕过 Host Crop 移除联合事务，遗留 Core `core.active` 孤立材料且巨型产物无遗传身份；现有扫描对未观察活跃材料不报错但长期存在一致性缺口。B1-R1 未擅自实施修复，B1-R2 按用户确认采用初版临时安全门禁（见下文 B1-R2）。
4. 新增/调整测试：`B1R1NaturalPollinationTests` 覆盖仅自身候选自交、相邻合法亲本真实异交子代、不兼容亲本排除、凭证恢复/复用/重复受精保护；`PlantingPreparationTests` 覆盖非存活种子拒绝与可存活但不育种子数量守恒；`HostRemoteFieldTransactionTests` 覆盖 Host 远端种植在授权前拒绝非存活种子且不扣客机种子；Base 测试更新官方规则覆盖。
5. B1-R1 实测 Production Tests 924/924、Base Tests 48/48、解决方案 Release Rebuild 0 警告/0 错误、`scripts/package-dev.ps1` 打包布局校验通过、`git diff --check` 通过；未启动真实游戏、未查询 Actions、未进入 B2。

B1-R2 巨型作物临时安全门禁自动化验收候选已完成（2026-12-17，起始 HEAD `015161771a575cb2d22ef27c56d151927f4e81f3`）：
1. 调用链核查：原版 `Crop.newDay` 调用 `Crop.TryGrowGiantCrop(bool, Random)`（`public virtual`），后者通过 `TryGetGiantCrops`/`GiantCropData.TileSize` 检查候选矩形，成功后直接清空 `HoeDirt.crop` 并添加未绑定 `GiantCrop`，绕过 Host Crop 移除联合事务；此前发现的孤立材料与绑定缺口路径确认不变。
2. Host 最小门禁：新增 `SmapiGiantCropHook` 在 `Crop.TryGrowGiantCrop(bool, Random)` 前置拦截，按 `Crop.tilePosition` 及原版候选尺寸扫描矩形内所有 HoeDirt Crop；只要任一候选 Crop 带 `StardewGenetics.Host/material` 遗传绑定，即设置 `__result=false` 跳过原版巨型化；候选矩形内无受管理 Crop 时返回 true 保持原版机制。门禁不删除、修改或重新登记遗传材料，不修改 Core 遗传规则、事务架构、存档格式或公共 API，不影响成熟、自然授粉、收获及再生路径。
3. 临时兼容范围：属于用户确认的初版临时安全限制，完整巨型作物遗传支持留待未来独立拓展；所有未受遗传管理的候选（含未受管理与受管理作物相邻但不在同一候选矩形内的情况）保持原版巨型作物形成机制。
4. 回归测试：新增 `B1R2GiantCropGateTests` 3 项，覆盖受管理候选阻止、未管理候选保持原版、混合候选范围存在任一受管理 Crop 阻止及无效候选尺寸 fail-closed；`HostGiantCropGate` 纯逻辑链接至 Production Tests。
5. B1-R2 实测 Production Tests 927/927、Base Tests 48/48、解决方案 Release Rebuild 0 警告/0 错误、`scripts/package-dev.ps1` 打包布局校验通过、`git diff --check` 通过；未启动真实游戏、未查询 Actions、未提交推送、未进入 B2。

B2 遗传信息、图鉴、可见性及配置自动化验收候选已完成（2026-12-17，起始 HEAD `cc879ca4e0ca1612dc177feb6c6f32766bb9a86b`，分支 `feature/core-extraction-opencode`，工作区起始干净）：
1. Host 最小只读兼容扩展：新增 `IGeneticsHostEntityInspection.InspectEntity(ownerId, entity)` 与 `HostApiCapabilities.EntityInspection`（公共 API 保持 `0.2.0-alpha`，`IGeneticsHostApi` 原签名不变）；按已安装所有者、主玩家、可用存档与提交快照缓存校验真实 Item/Crop 的绑定、存档身份、材料状态、数量及显式物种映射，提交/保存切换时失效缓存；不授予写入或跨玩家权限。纯逻辑覆盖非遗传物品、无效/跨存档/缺失/非活跃/数量不符/映射不符及 StartupApi 权限边界。
2. Base 正式玩法基础：`GeneticsVisibility` 统一四档科研难度候选可见性表（硬核不展示完整基因型、染色体结构、倍性、家系世代、等位基因细节、精确表型数值及后续精确子代概率能力位）；`CodexSaveState`/编解码（版本 1，严格校验，损坏/未知版本拒绝并保留原文而不覆盖）；`CodexDiscovery` 自动接触/观察发现物种、表型性状与允许时倍性并去重，不伪造等位基因/基因型发现；克隆知识仅按规范化遗传等价继承、有性后代不继承；`CodexPresentation` 统一生成仅含可见字段的材料详情、悬停摘要、图鉴条目与搜索文本。
3. 正式 UI 与本地化：StardewUI Continued 新视图 `Codex.sml`/`MaterialDetail.sml`（分类、搜索、等级筛选、详情、难度切换、帮助与本地偏好入口、响应式布局）、原创像素图标 `assets/sprites/codex.png/.json`；`GeneticsBrowserUi` 扩展图鉴/详情打开与每屏状态隔离；Base Harmony 仅用于 `Object.getDescription` 悬停摘要与 `drawHoverText`/`drawToolTip` 悬停物品跟踪，不接管游戏实体或事务；B0.3 诊断浏览器改为默认关闭（`EnableDeveloperDiagnostics=false`）的开发入口；完整英/中本地化覆盖 UI、18 项效果、18 个位点、18 种花色值、四档难度与状态模板。
4. 配置、持久化与联机边界：本地偏好 `config.json`（快捷键/提示开关/诊断入口，不含难度）；主机通过 SMAPI 存档数据保存 Base 图鉴状态（含存档级科研难度）；`CodexSession` 主机权威、客机只读，客机仅接受主机发送的版本/会话/递增修订快照并拒绝写入、伪造及非主机/错会话/损坏消息；默认 F7 打开图鉴、F8 检视悬停物品/指针处植株/手持物品与 `sg-codex` 命令；B2 评估 GMCM 后未接入，无 GMCM 正常运行。
5. 新增测试：`B2CodexDiscoveryTests`/`B2PersistenceAndSyncTests`/`B2PresentationAndViewModelTests`/`B2LocalizationAndAssetsTests`（Base Tests 新增 22 项，共 70/70）及 `B2MaterialEntityInspectionTests`（Production Tests 新增 3 项，共 930/930）；既有测试仅按新确认能力/架构边界更新（Base 允许 Harmony UI 钩子、Host 新增能力位），未删除测试、未跳过用例或弱化断言。
6. 验证与门禁：Core/Host/Base/解决方案 Release Rebuild 0 警告/0 错误，`scripts/package-dev.ps1` 生成包含新视图/精灵资源的统一开发包并校验布局，`git diff --check` 通过；未启动真实游戏、未修改游戏 Mods/存档、未查询 GitHub Actions、未提交推送、未进入 B3。真实游戏悬停补丁、StardewUI Continued 渲染/输入/缩放/控制器/分屏、存档读回、双机同步与客机权限、第三方兼容及平衡集中至 B10 与玩家预览阶段验证。

B3 种质资源库自动化验收候选已完成（2026-12-17，起始 HEAD `1361ca5af029837de84cbc00c270ebac5c13583f`，分支 `feature/core-extraction-opencode`，工作区起始干净）：
1. B3-P 前置修复：`CodexRuntime` 共享图鉴保存失败保留待保存状态并按日更/保存与有界节拍重试（`SaveRetryGate`，抑制重复日志）；悬停缓存/最近悬停实体引用加入宿主提交代次（`IGeneticsHostEntityInspection.InspectionRevision`）、物品签名与存活校验，材料绑定/数量/提交/存取变化后失效。
2. B3-A/B/C 权威存储与事务：Host 在 Core 检查点 `ExtensionDataStore`（`StardewGenetics.Host/gene-bank-v1`）保存版本化权威记录与模板，与 `core.stored` 生命周期材料一一对应联合校验；虚拟槽 `stardew.inventory/gene-bank/<recordId>` 纳入联合库存/事务/恢复日志/保存恢复证据；`HostGeneBankPlanner`/`HostGeneBankService`/`HostGeneBankRuntimeAdapter` 支持整叠/部分/指定数量存入取出、空槽或兼容堆叠目标、记录合并、共享保护、原版模板属性保留、拆分/合并身份守恒、满包/最大堆叠/漂移/损坏/不支持材料拒绝及绑定意图与前态的确认令牌。
3. B3-D/E/F 玩法：Base 复用 `GeneticsVisibility`/`CodexPresentation` 提供物种/可见表型/已掌握基因型分组、品质/倍性/家系/世代/可见性状筛选、可见基因型/等位基因搜索、多材料比较与全部/收藏/保护视图；查看种质库按 B2 记录可观察知识（不解锁 B5 检测）；个人收藏按玩家与存档隔离（主机 `genetics-bank-favorites-v1` 存档数据、客机本地存档哈希+玩家 ID 文件），收藏视图存入自动收藏；共享保护由 Host 权威校验，批量/一键合并跳过受保护材料；客机只读接收主机过滤后的 Base 只读快照并拒绝写入。
4. B3-G 正式 UI/API：新增 `assets/views/GeneBank.sml`、原创像素图标扩展、完整英/中本地化、`OpenGeneBankKey`（默认 F9）、图鉴入口与 `sg-bank`；Host 新增兼容能力 `HostApiCapabilities.GeneBank`、`IGeneticsHostGeneBank`（`GetGeneBank`/`SubmitGeneBankOperation`）、`HostOperationStatus.ConfirmationRequired` 与只读检查修订；`IGeneticsHostApi` 原签名、公共 API `0.2.0-alpha`、`RealRemoteWritesEnabled=false` 保持。
5. 测试与发布证据：Production Tests 966/966、Base Tests 94/94（0 失败/0 跳过）；Core/Host/Base/解决方案 Release Rebuild 0 警告/0 错误；`scripts/package-dev.ps1` 打包布局（含 `GeneBank.sml`/精灵/本地化）通过；`git diff --check` 通过。未启动真实游戏、未修改游戏 Mods/存档、未查询 GitHub Actions、未提交推送、未进入 B4；真实游戏/UI/存档/双机/性能与平衡验收保留至 B10 与玩家预览阶段。

B3-R1 种质资源库定向修复自动化验收候选完成（2026-12-17，起始 HEAD `1db9bd0b73d96c5e759f56171f751c71f6f5b8e5`，分支 `feature/core-extraction-opencode`，工作区起始干净）：
1. 修复生产空槽写入准备：`HostGeneBankSlotWriteRules` 校验空目标槽无快照记录/实际空槽/无冲突观察/合法输出模板与候选材料后创建输出，已有槽保持严格前态/绑定/指纹校验，写入失败沿用补偿与恢复门禁；新增 `B3R1GeneBankSlotPreparationTests` 6 项覆盖整叠/部分空槽、占用槽、漂移、冲突观察/非法模板/候选及写入失败补偿。
2. 存入意图与保护校验：Base 单条/批量存入保留来源槽/材料/数量/品质/前态意图，执行期间来源变化明确拒绝并刷新；保护 `core.gene_bank.protection` 回执严格校验载荷字段/类型/身份/前后状态/银行修订、事件契约与指纹；恢复证据测试覆盖银行存入、保护 Core-only 与手动部分取出交错确认。
3. 受保护规则：Host 明确禁止任意受保护记录合并（`host.bank.protected_merge_forbidden`）；受保护手动取出需 `ManualOperation` 明确意图与绑定前态的确认令牌，批量/非手动请求拒绝（`host.bank.manual_operation_required`），部分取出后剩余记录保留保护与模板；请求指纹/幂等涵盖手动意图。
4. 收藏、客机同步与性能：收藏 `GeneBankFavoritesMaintenance` 仅在运行时取得完整有效权威主机快照或已同步有效客机共享快照时调用 `PruneMissing` 并沿用 bounded 保存重试；客机共享上限与 Host 对齐 50,000 条，消息携带 `Difficulty`/`CodexRevision` 并与当前 Codex 状态精确校验，状态/难度变化清空旧共享快照并重新请求；Host `BankMatchesInventory` 单次地址索引；Base 一键合并按分组执行且严格最多 256 次尝试、跳过受保护记录并处理 Host 保护拒绝；模板保留 RGBA 花色/品质/非遗传 ModData，旧无 Alpha 颜色载荷兼容解码。
5. 测试与门禁：Production Tests 974/974、Base Tests 97/97（0 失败/0 跳过）；Core/Host/Base/解决方案 Release Rebuild 0 警告/0 错误；`scripts/package-dev.ps1` 布局校验与 `git diff --check` 通过。未启动真实游戏、未修改游戏 Mods/存档、未查询 GitHub Actions、未提交推送、未进入 B4；真实游戏/UI/存档/双机/性能与平衡验收保留至 B10 与玩家预览阶段。

B0.5 及 B1–B10 路线（允许按实际依赖调整顺序，但不得随意扩大初版范围）：
- **B0.5 最小打包、安装及现有集成验证（自动化与打包验收候选完成；真实游戏验证待用户执行）**：验收 B0.1–B0.4 的工程、依赖与真实验证门禁，确认可重复安装结构。
- **B1 官方遗传资源、性状定义、始祖来源与遗传平衡配置（含 B1-R1 自然授粉/种植门禁及 B1-R2 巨型作物临时安全门禁定向收敛，自动化验收候选完成）**：全部原版常规作物基础遗传定义；九大类性状；复杂遗传/负面/多基因/倍性集中于草莓（四倍体）与葡萄（三倍体）；始祖初始群体、成熟突变、倍性/稳定性及官方默认平衡候选配置；自然授粉支持自交与同物种异交，非存活种子不得种植；B1-R2 临时阻止受遗传管理的作物形成巨型作物，未受管理候选保持原版行为，完整巨型作物遗传支持留待未来独立拓展。依赖：B0.4 需求收敛、现有 Core/Host 内容注册契约；产出供 B2–B9 使用。真实游戏效果与最终平衡待 B10 与玩家预览阶段验证。
- **B2 遗传信息展示、图鉴、信息可见性及配置（自动化验收候选完成）**：遗传信息悬停/详情、图鉴自动发现、可见性与四档难度基础、三类配置边界、B2 知识持久化/主机权威只读同步、本地化与 StardewUI Continued 正式界面已完成自动化候选（详见上方 B2 记录与 REQUIREMENTS.md）；与 B5 技能/检测、B3–B4 联动，真实游戏/UI/第三人/多人验收保留至 B10。B3 前置条件（B1 内容与 B2 可见性基础已具备；种质库入口/共享/锁定细节与 Host 材料存取能力需 B3 阶段评估/最小扩展，当前无架构阻塞）。
- **B3 种质资源库（自动化验收候选完成）**：Host 权威存储/受限操作/恢复集成、Base 正式 UI 与可见性分类/筛选/搜索/分组/比较/批量/一键存入/一键合并/收藏/共享保护、客机只读过滤共享与个人收藏隔离已完成自动化候选（详见 REQUIREMENTS.md 与 TESTING.md）。入口为 F9/图鉴入口/`sg-bank`，无实体终端/设施门槛；无固定格数上限、Host 权威存储于 Core 检查点；为 B4 育种与 B6 工程准备种质材料管理能力但不提前实现工作台；真实游戏/UI/多人/性能与平衡验收保留至 B10 与玩家预览阶段。
- **B4 传统育种与实验植株（自动化验收候选完成）**：已交付正式工作台实体与四页 UI、46 物种实验植株/育苗/田间取苗/移栽、Host 权威自交/杂交/批量（初版 10 次/日、亲本不消耗、结果确定不重抽、满包保留）、精确/蒙特卡洛/受限三级预测（4096 组合上限、2048/8192 样本、独立随机、目标共同概率、缓存/分批/取消）、B2 可见性与知识过滤、Host 权威扩展/虚拟槽/联合事务/恢复与客机只读摘要；真实游戏/第三方框架/存档/多人/性能与平衡集中至 B10 与玩家预览阶段。依赖 B1、B2、B3 与 Host 公共兼容扩展 `IGeneticsHostBreeding`。
- **B5 遗传检测、科研成长、技能及职业**：表型观察/基础位点/完整检测、自动发现与知识共享、SpaceCore 遗传学技能 1～10 级、两条五级路线与四个十级候选职业、经验来源与防刷取、四档科研难度、个人贡献结算；SpaceCore 于此阶段接入。依赖 B1/B2，需要 Host/Core 检测与知识数据边界评估。
- **B6 配子工程、承载物及遗传工程**：配子提取/剪切/复制/删除/新增/完全分离/纯化/人工诱导/组合/倍性诱导等候选操作，承载物与（待确认的）原初配子/空万能配子概念，混合成本与风险，传统育种性价比优势；依赖 B1、B4、B5 权限，需逐项核查 Core 工程契约与 Host 权威公共操作能力。
- **B7 品鉴与加工性状传递**：感官性状、玩家食用反馈/专业品鉴/NPC 品尝/加工品品鉴、自动记录；原版加工设备、加工产品不继承遗传身份、仅继承适用表型/风味；代表性作物与加工方式验证、堆叠/库存/价格/多人一致性核查。依赖 B1、B5/B8 接口。
- **B8 NPC 偏好与育种委托**：NPC 性状偏好数据驱动、原版 NPC 默认覆盖、发现与记录、第三方 NPC 配置字段；优先复用原版任务/特别订单的育种委托及奖励。依赖 B1/B2/B7（品鉴反馈）与游戏数据扩展。
- **B9 种子经济、专项采购、品种登记与商业记录**：普通出货有限遗传价值加成、专项种质采购需求量/数量限制与防克隆漏洞；品种登记/命名、物种+倍性+完整基因型识别、育种者/日期、档案、材料识别、商业销售记录与 NPC 专项采购。依赖 B1/B3/B4/B8。
- **B10 综合体验、教学、UI、平衡、兼容、联机与发布验收**：非强制事件引导、图形化遗传学手册、德米特里厄斯引导任务、UI 统一与可访问性、完整中英本地化、分屏/分辨率、第三方兼容验证、多人玩法权限与同步、经济与玩法平衡、性能/长期存档、发布验收。依赖 B1–B9；按集中验收策略，B1–B9 以阶段自动化测试、构建、打包及自审为主，仅在明确阻塞性问题或自动化无法覆盖关键风险时提前专项实机验证；B0.5 剩余实机验收及各玩法实机验收集中至 B10 与综合发布准备阶段，并增加玩家预览测试及问题反馈阶段（第三方模组兼容、多人联机及分屏、长期存档及性能、玩法平衡与成长节奏、UI 易用性、实际异常及边界场景）。玩家测试不替代必要发布安全验证，未经授权不得开启真实远端生产写入。

阶段门禁与安全约束：
- Core 开发冻结、Host 基础架构冻结、公共 API 软冻结保持；`RealRemoteWritesEnabled=false` 保持。
- 保留 B0.1–B0.3-R1 自动化验收候选记录及所有真实游戏、真实 Content Patcher、StardewUI Continued、分屏、Harmony 回滚与双机联机验证门禁；B1-R2 自动化验收实测 Production Tests 927/927、Base Tests 48/48、解决方案 Release Rebuild 0 警告/0 错误、打包脚本通过；B2 自动化验收实测 Production Tests 930/930、Base Tests 70/70；B3 自动化验收实测 Production Tests 966/966、Base Tests 94/94；B3-R1 自动化验收实测 Production Tests 974/974、Base Tests 97/97、Core/Host/Base/解决方案 Release Rebuild 0 警告/0 错误、`scripts/package-dev.ps1` 打包布局校验与 `git diff --check` 通过（真实游戏/UI/多人验收仍待 B10）。
- 育种工作台/基因工程工作台等涉及受保护实体与遗传材料的操作须先具备 Host 权威事务/公共操作接口；种质资源库已通过 Host `IGeneticsHostGeneBank`/联合库存恢复路径承载；每阶段实施前按 [BASE_DESIGN.md](BASE_DESIGN.md) 与 [API.md](API.md) 核查现有能力，不足时专项评估最小扩展，不绕过 Host。
- 持久化、多人同步、权限、配置与 UI 随对应玩法实现；不提前建设通用框架、通用持久化或通用网络协议。
- 具体玩法需求、顺序、概率、数值及平衡规则仍以用户确认与 BASE_DESIGN 为准；B1 初版官方资源及所有候选数值不是最终平衡。
- B1/B1-R1/B1-R2、B2、B3、B3-R1 与 B4 完成后停止，不自动进入 B5；未经授权不执行提交或推送。

已暂缓（不在初版范围）：跨物种遗传工程、复杂染色体结构工程、复杂多原料性状组合、自定义烹饪配方、独立酿造系统、复杂动态市场、复杂认证/市场声誉/育种竞赛/知识产权、独立通用任务引擎、通用玩法/持久化/联机框架、动态新物种及新作物解锁、未来物种扩展（果树、普通树木、高级菌类、采集物驯化、鱼类、动物、NPC 生育等）。

旧版具体数值、费用、权限及配方不自动成为新 Core 规则；开发前核查 [BASE_DESIGN.md](BASE_DESIGN.md)、[GENETICS.md](GENETICS.md)、冻结源码和用户确认需求。

## C — 综合发布准备

用户综合实机验收、性能及长期数据增长检查、内容包示例、公共 API 及文档审查。按 ARCHITECTURE.md 的分层开发、捆绑安装、扩展独立发布策略验证发布包和依赖声明：首个正式主安装包计划包含 Core、Host、Base 及必要的自研内容包；StardewUI Continued、Content Patcher、SpaceCore 等第三方依赖原则上由玩家根据实际依赖要求独立安装；Core/Host 框架独立发布在公共 API 稳定且实际需求出现后实施；Base 作为独立 SMAPI 模组不意味着当前必须单独在 Nexus Mods 发布；实际安装目录、程序集分布、manifest 依赖及加载方式须在 B0 与正式发布前验证。用户决定 master 合并及正式发布。预览测试档仅在明确授权时重置；稳定版本需明确兼容政策。

## 尚待确认的设计问题

B0.4 已确认的初版玩法需求与待确认事项统一见 [BASE_DESIGN.md](BASE_DESIGN.md) 第十八至二十节（包括进阶作物选择、种质库入口/共享/锁定细节、原初配子定义与承载物对应关系、子代预测精度与降级、四档难度完整权限/成本表（B2 仅确定可见性候选基础，见 BASE_DESIGN.md 7.5）、职业与经验数值、加工与品鉴范围、NPC 偏好清单、品种登记与商业细节等）。所有候选数值、概率、等级门槛、配方与内容清单均非最终平衡。Base 架构与第三方框架选型确认不等同于基础设施实机验收或第三方兼容性验证通过；初始群体概率、必需位点、表达模式、工程成本/失败/迁移等须在对应阶段核查现有 Core/Host 能力并确认，不由旧实现反向决定。

## 玩家资料

保留 [Nexus 发布文案](Other/Nexus/0.8.2.txt)、[公开开发计划](Other/Nexus/ROADMAP.md)、[更新日志](Other/CHANGELOG.md) 与 WIKI、SETTINGS、CROPS 等独立用途资料。公开发布资料英文在前、中文在后。

## 长期实施顺序
A 阶段已完成 C31/C32/H51–H53 扩展能力核查与 Core/Host 开发冻结基线；B 阶段已完成 B0.1–B0.3 与 B0.3-R1 的工程、运行基础、内容框架及最小 UI 自动化验收候选，以及 B0.4 的文档需求收敛；B0.5 最小打包/安装与既有集成验证已完成自动化与打包验收候选（真实游戏验证待用户执行）；B1 官方遗传资源与平衡配置、B1-R1 自然授粉/种植门禁、B1-R2 巨型作物临时安全门禁及 B2 信息展示/图鉴/可见性/配置已完成自动化验收候选，随后按玩法依赖推进 B3 种质资源库、B4 传统育种与实验植株、B5 检测/科研技能职业、B6 配子工程/承载物/遗传工程、B7 品鉴与加工性状传递、B8 NPC 偏好与育种委托、B9 种子经济/专项采购/品种登记与商业记录、B10 综合体验/教学/UI/平衡/兼容/联机与发布验收及玩家预览测试。阶段可根据真实玩法依赖弹性调整顺序并先完成最小前置，但不得随意扩大初版范围；持久化、多人同步、权限、配置及 UI 随对应玩法实现；B1–B9 以阶段自动化测试、构建、打包及自审为主，B0.5 剩余实机验收与各玩法实机验收集中至 B10 与综合发布准备并增加玩家预览测试及反馈阶段。果树与林木、采集物驯化、高级菌类及机器、鱼类与水产繁育、动物繁殖、NPC 生育、动态新物种等作为长期扩展，独立交付，不属于初版范围或当前冻结门禁。
