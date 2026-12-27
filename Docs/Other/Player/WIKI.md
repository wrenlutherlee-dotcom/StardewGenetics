# Stardew Genetics — Player guide / 玩家指南

**1.0.0-alpha.5 · Alpha.5-F single-player reference candidate**

## English guide

### Installation

- Stardew Valley 1.6 and SMAPI 4.0+; StardewUI Continued (0.6.4-unofficial-mushymato.1+) and SpaceCore (1.28.4+) are required for Base. GMCM and Content Patcher are optional.
- Extract both Host and Base folders into Mods; Core is included with Host. Do not install the old 0.8.x mod alongside them; back up your save.
- Single-player only. Multiplayer and split-screen are not supported; this Alpha is not a promise of save or mod compatibility.

### Start a breeding project

1. Buy or obtain supported crop seeds and plant them normally. Genetic material can enter ordinary planting, pollination, maturation and harvest; compare inherited traits and preserve lines you like. Ordinary wild forage and seasonal/mixed seeds remain vanilla.
2. Press F7 for the genetic codex. Hover over a genetically bound item or crop for a short genetic summary; press Left Shift (or your configured inspect key) on an eligible hovered item or plant to inspect it, including items in an open chest. Closing details returns to the original menu. Research difficulty governs the information shown. Left Shift is also a vanilla modifier key; if it conflicts with Shift shortcuts, rebind the inspect key in GMCM or `config.json`.
3. F9 opens the Gene Bank. Manage, compare and retrieve eligible material; variety registration is in the codex. Neither requires constructing an old Gene Bank terminal. Material eligibility, knowledge and a writable save still apply.
4. At Genetics Lv1, craft the breeding workbench (25 wood, 10 fiber), use eligible harvests to raise experimental seedlings, and select eligible plants for artificial self/cross breeding. Review fees, parents and predicted outcomes; claim completed batches from the workbench. Use Shift + right-click on an eligible growing plant to uproot it; experimental planting is also gated by Lv1. Actual eligibility and current resources are checked when submitting.
5. Use the vanilla Seed Maker with eligible genetic material for controlled clonal propagation. This is not the same as producing a sexually bred offspring.
6. Research observations, breeding practice and other eligible activities advance Genetics skill; daily practice summaries are enabled. At Lv5 unlock complete gamete engineering, the engineering workbench and first-tier professions: extract complete gametes from mature crop material, view/select and save them, extract or delete chromosomes, insert an authorized donor chromosome, and fuse two complete gametes. Extraction consumes its source. At Lv8 unlock single-gene gamete engineering: extract/delete/insert one gene copy (including a registered locus absent from the target) and precisely replace alleles; only gametes are edited, never a whole seed, plant or harvest. At Lv10 unlock second-tier professions. Legacy single-allele carriers remain readable for history but no longer participate in current engineering gameplay; the old blank-carrier recipe is no longer granted to new players, while already-learned recipes, legacy items and saves remain intact. Follow the in-game valid material list, research visibility, fees and restrictions.
7. Register varieties, compare use evaluations, discover NPC preferences and fulfill available commissions. First eligible tasting can show feedback; there is no separate tasting hotkey.

Default workbench fees are 20g per nursery unit and 10g per artificial breeding attempt, subject to policies; nursery, selfing and crossing batches default to one game day; claim the results after they are ready. Artificial breeding allows up to 10 attempts by default. Engineering defaults: extraction 30g, editing 50g plus 50g per effective modification, before policies. Consult the in-game quote; the quote is not a completed transaction.

### Genetics and limitations

Growth, regrowth, extra yield, market price and other supported features depend on the actual expressed traits and the integrated game path. Some traits are evaluation/reference data only; not every phenotype has a direct vanilla gameplay effect. The generated [crop genetics reference](CROPS.md) lists all 46 official crop profiles and separates species templates, founder distributions and individual genotypes, including resistance thresholds, breeding reachability and Schema limits. Existing genetic wild material is kept compatible, but no ordinary wild forage genetics or domestication gameplay is enabled. Giant crop conversion is blocked for managed plants; unsupported third-party containers or machines may reject genetic operations. Automate integration is not provided. Legacy codex entries that cannot be immediately reconstructed are preserved and may resolve after a later exact observation; legacy single-allele carriers remain readable but do not participate in current engineering. Save regularly and report reproducible bugs with the SMAPI log, game/mod versions and reproduction steps.

### Crop resistance and growing seasons

Genetically managed crops can keep growing and survive outside their native seasons through Cold Tolerance and Heat Resistance. Normal cross-season growth/survival requires at least 50% tolerance and planting requires at least 75%; Summer-to-Winter and Winter-to-Summer extreme crossings require at least 75% to grow/survive and 100% to plant. Spring and Fall can extend into each other using the higher of Cold Tolerance and Heat Resistance. Crops with multiple native seasons check every native season, and any legal path that meets the threshold works. Native seasons always work. Greenhouses, Ginger Island and indoor pots keep their vanilla season rules, and resistance never bypasses land, placement, special-crop or other mod restrictions.

Drought Tolerance is deterministic, not a daily chance: below 60% you keep the vanilla dry-soil behavior; 60% to below 100% allows growth through 1 consecutive dry day; 100% allows 2 consecutive dry days; beyond the protection the vanilla dry-soil behavior returns. Real water from rain, sprinklers or manual watering resets the consecutive-dry count. A dry-day protection never changes soil wetness, watering devices or weather, and does not give extra harvests or growth stages. Open genetic details (Left Shift) to see native seasons, allowed growth/planting seasons, the next threshold increase, actual dry-day protection and whether a missing resistance locus can be introduced with current gamete engineering and Schema rules. Information still follows the save's research difficulty.

### Continuous harvest and bird resistance

Continuous Harvest (`Ch`) is recessive: every expected chromosome copy of a crop must carry `Ch`, and missing copies never count as favorable homozygosity. Only full expression keeps the plant alive after harvest. The 16 natively repeat-harvesting official crops start with every copy fixed to `Ch` in their templates and starting pools; when expressed they use their native regrowth period (shortened by Regrowth Speed as usual), and without full expression they are harvested once and removed. A natively single-harvest crop that expresses Continuous Harvest keeps the plant after harvest and regrows using its vanilla mature days (the sum of `DaysInPhase`), only the existing Regrowth Speed effect, rounded up, with a minimum of 2 days and at least 75% of the vanilla mature time. Missing or unreliable vanilla timing falls back to single-harvest behavior. The locus is registered in all three official Schemas, so other crops with a compatible Schema can acquire it through same-species breeding or existing gamete engineering where the game permits; natively single-harvest official templates do not include it.

Bird Resistance uses the number of favorable `Br` copies: 0 copies gives 0% protection, exactly 1 copy gives 60%, and 2 or more copies give 100%. A check occurs only when a vanilla crow has already selected a managed crop and would destroy it after scarecrow protection has been checked. Resistance never creates extra crows, re-rolls target selection, or affects scarecrows and unmanaged crops. A resisted attack only cancels that selected destruction; a failed resistance check uses the normal managed crop removal and lifecycle path. Initial official templates include the bird locus for Potato, Strawberry and Grape; no other species template is padded with it. Open genetic details (Left Shift) to see the expected copies, expression, estimated period, Regrowth Speed impact and engineering potential allowed by research difficulty. Old official-definition materials generated for the 16 native repeat crops are normalized to all `Ch` once at load; a locus you deliberately removed in the current version stays removed. A save using unknown or inconsistent legacy data is refused rather than partially rewritten.

## 简体中文

### 安装

- 星露谷 1.6、SMAPI 4.0+；Base 必需 StardewUI Continued（0.6.4-unofficial-mushymato.1 或更新）与 SpaceCore（1.28.4 或更新）。GMCM、Content Patcher 可选。
- 将 Host 与 Base 两个目录解压到 Mods；Core 随 Host 提供，不与冻结的 0.8.x 混装。进入旧档前备份。
- Alpha 仅支持单人目标，不支持多人联机与分屏，不保证所有存档及第三方模组兼容。

### 从种植到育种

1. 正常获取并种植受支持的作物种子；原版种植、授粉、成熟与收获接入遗传流程，选择继承性状并保留喜欢的材料。普通采集物、四季野种与混合种保持原版未管理行为。
2. F7 打开遗传图鉴；悬停带遗传绑定的物品或作物即可查看简要遗传摘要，无需按键；对合格的悬停物品或植株按左 Shift（或已配置的检视键）打开遗传详情（支持箱子和背包），关闭详情返回原菜单。科研难度控制可见信息，详见[设置](SETTINGS.md)。左 Shift 同时是原版修饰键；如与 Shift 组合操作冲突，可在 GMCM 或 `config.json` 中改键。
3. F9 打开种质资源库，用于存取、筛选和比较合格的遗传材料；图鉴提供品种登记。无需建造旧版种质资源库终端，但材料资格、知识要求和会话可写状态仍有效。
4. 遗传学 Lv1 解锁基础育种工作台（25 木材、10 纤维）、育苗、人工自交/杂交和实验植株操作。用合格收获物育苗，选取亲本，查看费用与预测，完成后领取批次产物。对符合条件的成长中植株使用 Shift + 右键取苗；实验植株移栽同样受 Lv1 限制。提交时以实际资格及资源检查为准。
5. 通过原版种子制造机对合格遗传材料受控无性繁殖；这不同于有性育种产生的后代。
6. 科研发现、育种实践等合格活动提高遗传学技能，默认启用每日实践汇总。Lv5 解锁完整配子工程、基因工程工作台及一阶职业：从成熟作物材料提取完整配子，查看/选择并保存配子，提取或删除染色体，插入已授权供体染色体，并融合两枚完整配子；提取会消耗来源材料。Lv8 解锁配子单基因工程：提取/删除/插入单个基因副本（包括目标原本缺失但 Schema 已登记的合法位点），并精准替换等位基因；编辑对象仅为配子，不直接编辑种子、植株或收获物的完整个体。Lv10 解锁二阶职业。旧单等位基因载体仅保留历史读取，不再参与当前工程玩法；旧的空白载体配方不再向未学习玩家发放，已学配方、旧物品与存档保留。以游戏内的可用材料、科研可见性、费用及门禁为准。
7. 登记品种、比较用途评价、探索 NPC 偏好并完成可用委托；首次合格品尝可出现反馈，不设独立品鉴快捷键。

基础育苗费用为每单位 20 金、人工繁殖每次尝试 10 金；育苗、自交与杂交默认均耗时一个游戏日，到期后领取；人工育种默认最多 10 次尝试。工程基础提取 30 金，编辑基础 50 金并按每个有效替换加收 50 金，最终费用以策略及游戏内预览为准。预览并不等于已提交事务。

### 功能边界

生长、再生、额外产量、售价等实际效果取决于表达性状与已接入游戏路径；部分性状仅用于评价或参考，并非所有性状均直接影响原版机制。自动生成的[作物遗传参考资料](CROPS.md)列出 46 种官方作物，区分物种模板、始祖分布与个体基因型，并包含抗逆阈值、育种可达性与 Schema 限制。野生遗传材料保留兼容，但野外采集遗传与驯化暂缓；受管理植株巨型化暂时阻止。部分第三方机器、容器或未验证入口拒绝遗传操作，不提供 Automate 自动化接入。无法立即重建的旧图鉴知识原样保留，以后精确观察可解析；旧单等位基因载体仅保留历史读取，不参与当前工程。建议备份存档；报告问题时附 SMAPI 日志、版本和复现步骤。

### 抗逆与季节适应性

受遗传管理的作物可通过耐寒与耐暑在原版适宜季节之外继续生长、存活和播种。普通跨季扩展要求生长/存活至少 50%、播种至少 75%；夏季与冬季之间的极端跨季要求生长/存活至少 75%、播种 100%。春季与秋季互相扩展时取耐寒与耐暑的较高值。原版具有多个适宜季节的作物会逐个原版季节检查，任一合法路径达到阈值即可；原版适宜季节始终允许。温室、姜岛与室内花盆维持原版季节规则，抗性不会绕过土地、地块占用、特殊作物限制或其他模组的独立限制。

耐旱为确定性连续保护，不是每日概率：低于 60% 保持原版缺水行为；60% 至低于 100% 时连续缺水 1 天仍可生长；100% 时连续缺水 2 天仍可生长；超过保护天数后恢复原版缺水行为。降雨、洒水器或手动浇水的实际供水会重置连续缺水记录。耐旱保护不会改变地块湿润状态、浇水设备或天气，也不会产生额外收获或额外生长阶段。按左 Shift 打开遗传详情可查看原版适宜季节、可生长/存活与可播种季节、下一次阈值提升、实际缺水保护，以及缺少的抗性位点能否按当前 Schema 与配子工程规则引入；所有说明仍遵循当前存档的科研难度。

### 持续收获与抗鸟害

持续收获（`Ch`）为全应有副本隐性：作物的每一条应有染色体副本都必须携带 `Ch`，缺失副本不会计作有利纯合。只有完整表达才在收获后保留植株。官方 16 种原版重复收获作物的模板与起始群体均固定为全 `Ch`：表达时沿用原版再生周期并由再生速度照常缩短；若育种或工程结果失去完整表达，则按一次性收获移除植株。原本一次性收获的作物在持续收获完整表达后进入再生：以原版成熟天数（`DaysInPhase` 总和）为基数，只应用既有的再生速度效果，向上取整，且周期至少为 2 天和不低于原版成熟天数的 75%；原版成熟数据缺失或不可靠时回退为一次性收获。三套官方 Schema 均已登记该位点，因此 Schema 兼容的其他作物可在游戏规则允许时通过同物种育种或既有配子工程获得；原本一次性收获的官方模板不含该位点。

抗鸟害按有利 `Br` 副本数计算：0 个为 0% 保护，恰好 1 个为 60%，2 个及以上为 100%。只有原版乌鸦已经选中受管理作物、且稻草人保护检查后确实准备销毁时才会判定；抗性不会新增乌鸦、重选目标，也不会改变稻草人或未管理作物的原版行为。抵抗成功只取消这次已选中的销毁；未抵抗时沿用正常的受管理作物移除与生命周期路径。官方初始模板中，马铃薯、草莓和葡萄包含抗鸟害位点，其余物种模板不会补入该位点。按左 Shift 打开遗传详情，可查看应有副本数、表达状态、预计再生周期、再生速度的影响及当前科研难度允许显示的工程潜力。旧版官方定义产生的 16 种原版重复收获作物材料会在读档时一次性规范为全 `Ch`；进入当前版本后你主动删除的位点不会被恢复。未知或不一致的旧数据会被拒绝，而不会部分改写存档。
