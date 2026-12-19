# Stardew Genetics

> **当前状态（2026-12-20，Alpha R04 实机缺陷专项修复 R04-A~E 自动化验收候选完成；待用户实机复验；未提交；基线 HEAD `158b4c8` R03-R2 已提交）：** 工程版本 `1.0.0-alpha.1` / 公共 API `0.3.0-alpha`，分支 `feature/core-extraction-opencode`；修复取苗失败/恢复冻结、Shift 悬浮遗传摘要、共享遗传实体身份与列表过滤、种质资源库四区容器布局、菜单延迟切换及配置/布局复查。Production **1232/1232**、Base **473/473**（0 失败/0 跳过），Release 重建与打包校验通过；**真实游戏/StardewUI 未实机验证**，三项安全门禁保持 false，待用户验收。最新事实以 [测试记录](Docs/TESTING.md) Alpha R04 专项、[需求状态](Docs/REQUIREMENTS.md)、[架构](Docs/ARCHITECTURE.md) 与 [路线图](Docs/ROADMAP.md) 为准；下方 B8.x 段落保留为历史记录。

星露谷物语遗传育种 Mod。当前开发基线为 `0.3.0-alpha`：B8.4 已提交（`feefc9170ac6a8662ca2c7e9a32842afcb6f952f`，60 物种/52 命名群体/51 来源映射，Production 1185/1185、Base 404/404），B8.5 完成剩余渠道收敛调查、多人联机首发冻结与遗传效果兑现清单（仅文档/规划；自动化验收候选，真实游戏及 UI 验收待完成，未实机）。**首发唯一完整支持目标为单人游戏；多人联机与分屏暂不支持，不宣称联机安全已验证。** B8.5-C 将首发必需三项遗传效果（产量加成、再生速度、市场售价）纳入 B10 功能冻结前交付计划（尚未实现，不改变 B9 已批准范围；B7.3-B/C 继续暂缓）；当前不具备正式发布验收结论。详见 [需求状态](Docs/REQUIREMENTS.md) B8.5、[路线图](Docs/ROADMAP.md) B8.5、[多人边界](Docs/MULTIPLAYER.md) 与 [测试记录](Docs/TESTING.md) B8.5。

## 开发入口
- [全局规范](AGENTS.md)
- [架构](Docs/ARCHITECTURE.md) · [需求](Docs/REQUIREMENTS.md) · [路线图](Docs/ROADMAP.md)
- [Base 工程](StardewGenetics.Base/README.md)
- [公共 API](Docs/API.md) · [遗传规则](Docs/GENETICS.md) · [数据模型](Docs/DATA_MODEL.md)
- [事务与恢复](Docs/PERSISTENCE.md) · [多人游戏](Docs/MULTIPLAYER.md) · [测试验收](Docs/TESTING.md)

玩家指南、项目介绍、发布文案及更新日志统一位于 [Docs/Other](Docs/Other/)。
