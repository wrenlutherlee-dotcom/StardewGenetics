# Player settings / 玩家设置

**Alpha.2**

Use the optional Generic Mod Config Menu (GMCM) for local preferences. Research difficulty is a save-level setting, not a local config option: load a single-player save, change it in GMCM, and save the setting. The codex shows its status read-only. Difficulty changes visibility, not the underlying genes or existing knowledge.

| Difficulty | Visible information |
|---|---|
| Casual | Full information including structure, trait conditions, genotype, exact prediction and evaluations. |
| Normal | Genotype, alleles, reference information, dominance, ploidy, lineage, exact phenotype and prediction; hides chromosome structure and trait conditions. |
| Hard | Identity, phenotype (including values), ploidy, lineage, evaluations; hides genotype and exact predictions. |
| Hardcore | Identity and qualitative observable phenotype only. |

Local preferences (`StardewGenetics.Base/config.json`): `OpenCodexKey` (F7), `InspectKey` (LeftShift; existing saved key preferences are preserved), `OpenGeneBankKey` (F9), `UprootKey` (MouseRight), `UprootModifier` (LeftShift), `ShowGeneticTooltips`, `ShowInspectHints`, `ShowTastingFeedback`, `ShowExperienceFeedback` (all true by default). LeftShift is also a vanilla and field modifier key; if it conflicts with Shift shortcuts, choose another inspect key in GMCM or `config.json`. Turning off experience feedback does not turn off experience settlement. Developer diagnostics are not a normal gameplay option. Do not copy 0.8.x custom difficulty settings into Alpha.2.

## 简体中文

安装可选 GMCM 后，在模组选项修改本地偏好；科研难度是存档级设置，须加载单人存档后在 GMCM 设置并保存，图鉴仅显示状态，不在本地 config.json 中设置。难度影响可见性，不删除遗传数据或已有知识。

| 难度 | 可见信息 |
|---|---|
| 休闲 | 完整遗传信息，包括染色体结构、性状条件、实际基因型、精确预测及评价。 |
| 普通 | 基因型、等位基因、参考信息、显隐性、倍性、家系、精确表型及预测；隐藏结构和性状条件。 |
| 困难 | 物种、表型及数值、倍性、家系、用途评价；隐藏基因型与精确预测。 |
| 硬核 | 仅物种身份与定性可观察表型。 |

本地配置位于 Base 模组的 `config.json`，字段见英文列表。默认 F7 图鉴、左 Shift 检视遗传详情（支持背包与箱子悬停物品）、F9 种质资源库、左 Shift + 鼠标右键田间取苗。左 Shift 同时是原版与田间操作修饰键；如与 Shift 组合操作冲突，可通过 GMCM 或 `config.json` 修改 `InspectKey`。旧版已保存的自定义快捷键保持不变。遗传悬停摘要、检视提示、首次品鉴反馈与经验即时反馈默认开启，可单独关闭显示。关闭经验反馈不关闭经验发放。旧 0.8.x 的自定义难度规则及字段不适用于 Alpha.2。
