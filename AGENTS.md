# StardewGenetics 开发规范

## 项目目标与架构

为星露谷物语建立可长期游玩、可扩展的遗传育种体系，基于基因、等位基因、配子、倍性、突变和性状表达。

- Core：独立的遗传领域引擎；不得依赖游戏、SMAPI、Harmony、Host、Base 或其他游戏框架。
- Host：游戏适配、实体映射、材料流转、权威事务、权限、持久化与恢复；不拥有官方遗传内容、玩法平衡、NPC 任务或玩法 UI。
- Base：官方基础拓展包（Official Base Expansion）及独立 SMAPI 模组，与第三方玩法拓展同级；拥有官方默认资源、育种、工程、图鉴、经济、品鉴、技能职业、NPC、委托与 UI。Base 可直接使用已确认的游戏和玩法框架，但对受保护实体、材料及库存联合状态的修改必须使用 Host 正式权威接口，不得绕过事务或成为第二权威来源。
- 第三方可独立使用 Core/Host，不强制安装 Base。0.8.x 冻结，仅作历史参考；不得重新引入旧引擎。
- 使用 C#、SMAPI 和 xUnit；公共类和方法使用中文 XML 注释。优先复用已有实现，不擅自更改已确认的遗传规则、删除功能或测试、引入依赖、扩大范围或实施无收益重构。

## 当前维护边界

当前开发分支为 `feature/core-extraction-opencode`；发行候选版本 `1.0.0-alpha.2`，公共 API `0.3.0-alpha`。实际分支、版本及阶段以源码、[需求](Docs/REQUIREMENTS.md) 和 [路线图](Docs/ROADMAP.md) 为准。

- A1–A7 软件开发与历史自动化验收已结束，Core 开发冻结、Host 基础架构冻结、公共 API 软冻结；B0–B10 的过程、历史基线和测试数字归档于现有技术文档及 Git，不在本规范重复维护。
- Alpha.2 为功能范围收敛版本；后续优先处理缺陷、数据安全、性能、平衡、兼容性及玩家反馈。开发冻结不是正式发布验收，也不禁止已确认的必要修复。
- 当前唯一支持目标为单人游戏。多人和分屏暂停，保留 A3/A4/A6 等历史基础设施和测试，不扩展或重构，不宣称联机安全已验证。真实远端生产写入 `RealRemoteWritesEnabled=false` 必须保持，除非用户明确授权另开专项并通过必要验收。单人经验结算和每日实践汇总 `RealExperienceSettlementEnabled=true`、`DailyPracticeSummaryEnabled=true` 保持现行配置。
- 46 种原版常规作物为正式官方遗传范围；14 种野生植物模板及野生来源映射是预留能力。普通野外采集、四季野种与混合种子维持原版未管理行为；兼容已有遗传野生材料，不破坏迁移、删除或解绑。恢复这些入口及扩展新物种均需明确授权。
- 新玩法、新依赖、重大架构及规则变更须先确认，Core 仅接受明确缺陷、规则正确性、数据安全、性能或已证实扩展需求的最小修复；Host 新适配复用既有事务和恢复。公共 API 优先兼容扩展，调整须记录原因、调用方影响、验证与版本策略，不承诺长期二进制兼容。
- 恢复目标为最近有效存档，不承诺全部未保存进度或第三方非法修改；未知状态 fail-closed；不得按设备重复建设事务或恢复系统。

## 开发与 Git 安全

1. 开始前核查目标分支、HEAD、工作区（本地 `git status`）、相关 PR、源码与规范。仅远程访问时明确无法检查本地未提交修改。以最新实际源码为准，已验证且不受影响的模块无需重复审查。
2. 先分析再最小修改；需求不明确、与现有规则冲突、重大风险、用户修改冲突时报告并等待确认。不得覆盖、回退或丢弃用户修改、修改游戏存档或无关内容。
3. 仅修改授权范围内的项目文件；未经明确授权不得创建本地副本、克隆、额外工作区或分支，不得暂存、commit、push、reset、restore、clean、创建/合并 PR、修改 master、发布或修改 CI 工作流。
4. 同一阶段集中修改代码、必要测试和既有文档，一次性验收与提交。新增逻辑按风险维护必要 xUnit 测试，不删除、弱化、跳过测试或隐藏警告；Alpha 维护按用户确认的验证范围优先编译及语法/静态校验，不默认追加实际游戏场景模拟。必要的高风险验证若延期，应明确列出。实机验收由用户完成，历史测试不充当当前测试。
5. 仅按当轮用户授权查询或触发 Actions。独立核心测试不证明游戏集成；实际编译、自动化、打包、实机结果分别记录，不虚报。Git 操作与发布均由用户授权；未经确认不修改或合并 master，不发布。
6. 本地路径不得与某台机器固定绑定。使用相对仓库路径、MSBuild 属性、脚本参数或环境变量；示例以 `<RepositoryRoot>`、`<GamePath>`、`<SpaceCorePath>` 表示。打包从仓库根目录运行 `package.bat "<GamePath>" "<SpaceCorePath>"`，或 `./scripts/package-dev.ps1 -GamePath "<GamePath>" -SpaceCorePath "<SpaceCorePath>"`；也可设置同名环境变量。双击 `package.bat` 自动校验参数、环境变量、已保存路径与常见安装位置（含 Steam 库），SpaceCore 优先查找已选游戏的 Mods/SpaceCore 或唯一匹配项，必要时手动输入。交互运行将已校验路径保存在 Git 忽略的 `.packaging.local.json` 中；直接脚本运行默认不交互，`-Interactive` 可启用提示及记忆，`-ValidatePathsOnly` 只检查路径。第三方 DLL、本地路径配置不随包分发。
7. 报告实际改动、理由、文档、验证证据、Git 状态、未验证项与风险；不把候选状态描述为实机验收或发布完成。

## AI 协同

- 用户负责需求、重大技术方案、Git 授权、完整本地验收、master 合并及版本发布。
- 默认 DeepSeek/OpenCode 集中调查、实现、测试、文档、自审及经授权 Git 操作；ChatGPT 负责需求与架构、必要专项调查、提示词、独立审查、缺陷定位及阶段验收，资源不足时可经用户确认集中终审。需要时使用 Codex 专项执行和独立审查。
- 开发前评估复杂度、推理强度、范围和验证条件；高风险事务/持久化/联机采用充分推理。提示词明确职责、推理强度、新对话、约束、验收及 Git 权限。不同时修改同一分支，不凭聊天记忆覆盖源码。
- 资源受限时可经确认合并阶段或延期非紧急专项，但不得虚报独立审查或实机验收，不降低必要安全标准。

## 文档管理

根目录 AGENTS.md 为全局最高执行规范；README.md 作导航。Docs 维护跨模块的权威契约，各项目 README 及其 Docs/API.md、MODULES.md 仅记录自身能力；Docs/Other 存放对外玩家资料、更新日志及公开说明。

- [REQUIREMENTS.md](Docs/REQUIREMENTS.md) 是唯一需求状态来源；区分待核查、未实现、部分实现、已实现、自动化已验证、实机已验收及已冻结。
- [ROADMAP.md](Docs/ROADMAP.md) 维护阶段、优先级和验收门禁；[ARCHITECTURE.md](Docs/ARCHITECTURE.md) 维护模块职责和依赖；[BASE_DESIGN.md](Docs/BASE_DESIGN.md) 维护官方玩法需求。
- [GENETICS.md](Docs/GENETICS.md) 维护用户确认的遗传规则（不以实现错误反改）；[DATA_MODEL.md](Docs/DATA_MODEL.md)、[API.md](Docs/API.md)、[EXTENSIONS.md](Docs/EXTENSIONS.md)、[PERSISTENCE.md](Docs/PERSISTENCE.md)、[MULTIPLAYER.md](Docs/MULTIPLAYER.md)、[TESTING.md](Docs/TESTING.md) 分别维护相应契约。
- 默认仅更新已有文档；不得擅自新增、删除、重命名、迁移或调整结构。用户提出新增时先核查职责及重合、说明必要性与既有文档替代方案，等待二次明确确认。结构变更需单独授权。
- 不重复复制大量历史进度和测试数字；保留有价值的历史证据，明确历史与现行状态，更新相关章节及链接。同级冲突依职责确定权威来源，重大规则冲突向用户确认。内部文档中文为主，玩家发布资料英文在先、中文在后。

## 第三方与发布

- Base 必需框架以 manifest 为准：StardewUI Continued（`focustense.StardewUI`，最低 0.6.4-unofficial-mushymato.1）及 SpaceCore（最低 1.28.4）；Content Patcher 与 GMCM 是可选集成，Automate 不主动接入自动化。不得把规划中的框架当成已接入，不依赖反向侵入 Core。
- 分层开发、捆绑安装、扩展独立发布：Host 包含 Core DLL，Base 独立 SMAPI 模组，第三方依赖由玩家另行安装；旧 0.8.x 不与新版混装。正式发布须有必要的真实游戏验收；长期存档、兼容性、性能与平衡通过玩家反馈持续修复。
