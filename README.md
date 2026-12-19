# Stardew Genetics

> **当前状态（2026-12-20，Alpha R05 取苗事务与作物遗传检视专项修复自动化验收候选完成；待用户实机复验；未提交；基线 HEAD `817548b` Alpha R04 已提交）：** 工程版本 `1.0.0-alpha.1` / 公共 API `0.3.0-alpha`，分支 `feature/core-extraction-opencode`；本轮修复实验植株物品库存扫描/只读检视角色映射（解决田间取苗后 `unmapped-species` 异常导致的会话写入冻结与后续操作只读，并覆盖种植/读档绑定识别）、补强种质资源库连续取苗事务回归测试，移除背包物品 Shift 专用摘要注入并将 Shift 遗传摘要改为按住左/右 Shift 悬停世界中已种植的地面/花盆作物（SMAPI 光标世界地块、HUD 渲染、只读 Presenter/可见性、缓存失效与菜单/地图/存档清理）。Production **1237/1237**、Base **478/478**（0 失败/0 跳过），Core/Host Release 重建 0 警告/0 错误、Base/Solution Release 重建与打包校验通过；**真实游戏/StardewUI 未实机验证**，三项安全门禁保持 false，待用户验收。最新事实以 [测试记录](Docs/TESTING.md) Alpha R05 专项、[需求状态](Docs/REQUIREMENTS.md)、[架构](Docs/ARCHITECTURE.md) 与 [路线图](Docs/ROADMAP.md) 为准；下方历史段落保留为历史记录。

星露谷物语遗传育种 Mod。当前开发基线为 `0.3.0-alpha`：B8.4 已提交（`feefc9170ac6a8662ca2c7e9a32842afcb6f952f`，60 物种/52 命名群体/51 来源映射，Production 1185/1185、Base 404/404），B8.5 完成剩余渠道收敛调查、多人联机首发冻结与遗传效果兑现清单（仅文档/规划；自动化验收候选，真实游戏及 UI 验收待完成，未实机）。**首发唯一完整支持目标为单人游戏；多人联机与分屏暂不支持，不宣称联机安全已验证。** B8.5-C 将首发必需三项遗传效果（产量加成、再生速度、市场售价）纳入 B10 功能冻结前交付计划（尚未实现，不改变 B9 已批准范围；B7.3-B/C 继续暂缓）；当前不具备正式发布验收结论。详见 [需求状态](Docs/REQUIREMENTS.md) B8.5、[路线图](Docs/ROADMAP.md) B8.5、[多人边界](Docs/MULTIPLAYER.md) 与 [测试记录](Docs/TESTING.md) B8.5。

## 开发入口
- [全局规范](AGENTS.md)
- [架构](Docs/ARCHITECTURE.md) · [需求](Docs/REQUIREMENTS.md) · [路线图](Docs/ROADMAP.md)
- [Base 工程](StardewGenetics.Base/README.md)
- [公共 API](Docs/API.md) · [遗传规则](Docs/GENETICS.md) · [数据模型](Docs/DATA_MODEL.md)
- [事务与恢复](Docs/PERSISTENCE.md) · [多人游戏](Docs/MULTIPLAYER.md) · [测试验收](Docs/TESTING.md)

玩家指南、项目介绍、发布文案及更新日志统一位于 [Docs/Other](Docs/Other/)。
