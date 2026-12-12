# Stardew Genetics 玩家手册 / Player Guide

**0.1.0** · Stardew Valley 1.6 · SMAPI 4.0+ · [English guide](#english-guide)

想培育新品种，用 **F8 育种工作台**。想把一件好收成变成更多同基因种子，用 **种子制造机**。想知道基因有什么用，按 **F9**。

## 中文指南

[第一次育种](#第一次育种) · [读懂性状](#读懂性状) · [留种扩繁](#留种扩繁) · [跨作物育种](#跨作物育种) · [基因工程](#基因工程) · [配子互补与萌发](#配子互补与萌发) · [设置与排错](#设置与排错)

### 安装和入口

1. 安装与游戏匹配的 SMAPI。将模组解压到游戏目录，检查 `Mods/StardewGenetics/manifest.json`、`StardewGenetics.dll` 和 `genetics.json` 位于同一个文件夹。用 SMAPI 启动游戏。
2. 进入存档，关闭其他菜单。自由行动时按 **F8** 打开工作台，按 **F9** 查看图鉴。也可以制作工作台，放置后右键使用。
3. 更新前备份存档和自定义配置。以下范例使用随包默认值，改过配置时以自己的图鉴和物品提示为准。

| 制作物 | 每件材料 | 用途 |
|---|---|---|
| 育种工作台 | 木材 ×25、纤维 ×10 | 放置在农场，和 F8 使用同一套菜单 |
| 基因承载物 | 精炼石英 ×1、史莱姆泥 ×5、树液 ×2 | 基因工程耗材，不能直接组合成种子 |

### 第一次育种

**目标：培育带两份速生基因的土豆。** 准备几颗收获的土豆，留出背包空位。先留一颗备用，提取会消耗收获物。

1. 悬停查看土豆。默认初始基因是 `A+/a bb Ss`。其中 `A+` 是一个完整的基因符号，斜线分隔同一位点的两个副本。
2. 按 F8，在「独立提取」中点一颗土豆，按「提取配子」。每次消耗一件，得到一枚配子。再提取一次或多次。
3. 找两枚都带 `A+` 的正常单倍配子，例如 `A+ b S` 和 `A+ b s`。每次独立抽取，两次不保证刚好凑齐。没抽到目标时可先保存其他配子。
4. 进入「配子组合」，选好两枚后按「组合种子」。同一堆有足够数量时可选两次。上例合并得到 `A+/A+ bb Ss`。即使基因齐全，也有小概率得到不能种的异常种子。
5. 在「改名」中选择正常种子，输入品系名，例如“春早一号”，按「保存名称」。改名作用于整堆，留空保存可恢复原名。配子也能改名。
6. 在适宜季节试种。收获后再次核对基因，把满意的土豆送去制种。想比较两个品系，可在同一天用相同肥料并排种下，记录首次收获日期。

### 读懂性状

位点是某一类基因的位置，等位基因是该位置可选的不同版本。比如 `A+/a` 和 `aa` 都是两份生长基因。缺少某个位点则连隐性副本也没有，自然突变不能凭空补出这个位点。

| 标记 | 影响 | 挑选时注意 |
|---|---|---|
| A | 首次生长 | 默认土豆的 A+/a 缩短 32%，实际天数受整天取整影响 |
| B | 额外产量 | 默认青豆 B+/b 额外 1 件，另有 60% 概率再多 1 件 |
| R | 再生间隔 | 只影响能重复收获的作物，不能让一次性作物再生 |
| S | 稳定性 | 全部为 S 时跳过自然突变，适合保种 |
| Q | 品质下限 | 默认宝石甜莓至少金星，原有更高品质不会被降低 |
| V | 原产物售价 | 默认杨桃 V+/v 加成 32%，不能据此推算果酒价格 |
| E | 体力恢复 | 增强原本为正的食用体力恢复 |
| H | 生命恢复 | 增强原本为正的食用生命恢复 |

**F9 图鉴**可点击位点标签，或用滚轮、左右键切换。图鉴展示当前配置下的二倍体示例。查看自己手里的多倍体时，以物品提示为准。显性副本数量和基因版本都会影响加成，效果有上限。

生长、再生、产量和品质看母株。售价和食用效果看收获物本身。配子只是遗传材料，没有成株表现。随包有 46 种原版作物模板，完整清单见随包的 `CROPS.md`。

### 留种扩繁

1. 先核对要投入的**收获物**。成熟时可能突变，母株和收获物的基因可能不同。
2. 放进种子制造机。原版每次产出 1–3 粒，整批复制投入物的作物来源、倍性、各位点副本和已发生的突变。缺失的位点仍然缺失。制种不重抽基因，也不随机产出混合种子或上古种子。远古水果仍制成上古种子。
3. 留一些种子作备份，再种其余的。制种固定了这一批种子，下一轮成熟仍可能突变。**想长期稳定复制，优先保留全 S 品系。**

咖啡豆和纤维需要能核验种植收获来源。刚制出的咖啡种子要先种下再收获，不能直接反复回投。

**突变概率怎么看？** 默认全 S 不进入自然突变判定，Ss 和 ss 各有 50% 机会进入，缺少稳定性位点时为 75%。进入后各可变位点再独立判定，默认每个位点 20%。例如 Ss 母株的一个可变位点走到这一步的概率为 50% × 20% = 10%，还需要有可用的突变方向。稳定性位点自身默认不自然突变。

### 跨作物育种

先退出到标题画面，打开模组目录的 `config.json`，把 `EnableGeneEngineering` 改成 `true`，保存后重新读档。此时 F8 多出「完整分离」和「基因工程」。

**实例：让小麦继承土豆的 A+。** 默认土豆和小麦都有 A、B、S 位点，适合第一次尝试。

1. 从小麦提取普通配子，例如 `a b S`。保留它的普通状态，以确定后代是小麦。
2. 从土豆提取带 `A+` 的配子，例如 `A+ b s`。在「基因工程」选择「纯化」，放入这枚土豆配子并执行，无需承载物。
3. 回到「配子组合」，用普通小麦配子配上万能土豆配子。上例得到的小麦基因是 `A+/a bb Ss`。检查是否正常，再试种扩繁。

| 组合 | 子代作物 | 默认直接异常概率 |
|---|---|---|
| 普通 + 普通 | 只能同种 | 5% |
| 普通 + 万能 | 普通一方，顺序不限 | 3.75% |
| 万能 + 万能 | 同种沿用该种，异种随机选一方 | 同种 2.5%，异种 3.75% |

万能只解除来源限制，仍保留原作物信息。想指定作物种类时，只纯化供体一方。表中概率不包括倍性越界等生存条件导致的异常。

### 基因工程

「完整分离」直接消耗一件成熟收获物，得到两枚互补配子。**「基因工程」里的「完全分离」处理已有配子**，需要两件承载物。

进入工程页，先选操作，再按槽位选择原配子和材料。剪切、删除、人工诱导还要点选具体副本，最后按执行按钮。珍贵配子建议先复制。下表的承载物都会消耗，所有工程产物都是万能配子。

| 操作 | 额外材料 | 原配子和结果 |
|---|---|---|
| 剪切 | 承载物 ×1 | 消耗原配子，只留下选中的副本，其余丢弃 |
| 复制 | 承载物 ×1 | 保留原配子，另得一枚完整复制品 |
| 删除 | 承载物 ×1 | 消耗原配子，留下未选中的副本，可全部删空 |
| 新增 | 万能供体 ×1 | 消耗双方，合并所有副本，保留第一枚的来源 |
| 完全分离 | 承载物 ×2 | 消耗原配子，各位点随机均分，奇数多出的一份随机归一边 |
| 人工诱导 | 承载物 ×1 | 消耗原配子，指定一份副本，按可用方向权重突变，不能指定结果 |
| 纯化 | 无 | 原配子转为万能，基因与来源不变 |

完全分离允许单倍配子，可能得到空配子，零倍配子不能再分。空万能配子可以代替一件承载物，也能直接参与互补。普通空配子先纯化。制作的承载物只能用作耗材。

### 配子互补与萌发

- 正常独立提取时，偶数倍亲本通常给一半倍性，奇数倍向上或向下取整的机会相等。默认有 5% 概率发生异常分离。异常配子有时仍能互补，别急着丢。
- 来源相同或至少一方万能时，把双方所有出现的位点分别相加，缺失算零。每个位点最终副本数必须相同且大于零。这个数就是子代倍性。双方都空无法组合。
- 例如 `ABB + AAB`，A 有 1 + 2 = 3 份，B 有 2 + 1 = 3 份，能组成三倍体。换成 `ABB + AB`，A 有 2 份而 B 有 3 份，无法组合。还存在其他位点时也要逐一检查。
- **能组合不保证能发芽。** 初始倍性为 p 时，允许萌发的范围是 `max(2, p−1)` 到 `p+1`，含两端。初始二倍体只接受二倍或三倍后代。若自定义了生存必需位点，子代还必须具备它们。异常种子不能种植或继续育种。

### 设置与排错

首次运行后返回标题画面，编辑 `config.json`，保存后重新读档。保留文件中其他设置。更多模板示例见随包 `SETTINGS.md`。

| 遇到的问题 | 检查方法 |
|---|---|
| F8、F9 被占用 | 自由行动时在 SMAPI 控制台输入 `sg_breed` 或 `sg_guide` |
| 材料是灰色 | 检查当前分页、已经选中的第一枚配子和剩余数量。提取需要成熟收获物，组合需要配子，工程承载物不能用于组合 |
| 只有四页 | `EnableGeneEngineering` 默认关闭。能制作承载物不表示工程页已开启 |
| 想隐藏基因字母 | `ShowGenotype` 设为 `false`，`ShowPhenotype` 保持 `true`，只看性状 |
| 想修改初始作物 | 在 `InitialCrops` 中按种子 ID 填完整模板。已固定的育种和制种品系不会跟随模板重置 |
| 同种物品不能堆叠 | 先核对名称、品质、基因和倍性。手持物品，在 SMAPI 控制台输入 `sg_inspect` 查看详细记录 |
| 升级制种机还会出混合种子 | 在 `AdditionalSeedMakerIds` 中加入实际机器 ID，例如 `["(BC)ExampleMod.IridiumMachine"]`，示例须替换。不要填显示名称。完全绕过原版加工流程的机器可能需要独立适配 |

升级机器沿用其产量和耗时。联机、分屏和第三方机器尚未全面验证。反馈时请附游戏、SMAPI 和模组版本、复现步骤、日志及相关机器名称和 ID。

---

## English guide

[中文指南](#中文指南) · [First cross](#first-cross) · [Traits](#traits) · [Seed production](#seed-production) · [Crossing crops](#crossing-crops) · [Engineering](#engineering) · [Compatibility and viability](#compatibility-and-viability) · [Troubleshooting](#troubleshooting)

Use **F8** to breed a new variety, **F9** to compare traits, and the **Seed Maker** to multiply a harvest you already like. The interface is primarily in Simplified Chinese. The labels below match the buttons in the game.

### Installation and crafting

Install a compatible version of SMAPI 4.0 or later. Extract the mod so that `Mods/StardewGenetics/manifest.json`, `StardewGenetics.dll`, and `genetics.json` are together in the same folder. Launch through SMAPI. Back up your saves and custom settings before updating.

Close other menus and press F8 while free to move. You can also place a workbench and right-click it. These examples use the default crop profiles.

| Craftable item | Materials per item | Use |
|---|---|---|
| 育种工作台 · Breeding workbench | 25 Wood, 10 Fiber | Opens the same menu as F8 |
| 基因承载物 · Gene carrier | 1 Refined Quartz, 5 Slime, 2 Sap | Consumed by engineering operations. Cannot be paired to make seeds |

### First cross

**Goal: breed a potato with two copies of the fast-growth allele.** Bring several harvested potatoes and leave some space in your inventory. Keep one potato in reserve. Extraction consumes the produce.

1. Hover over a potato. The starting profile is `A+/a bb Ss`. The plus sign belongs to the allele name. The slash separates two copies at the same locus.
2. Press F8. Under **独立提取** (independent extraction), select a potato and click **提取配子** (extract). Each attempt consumes one potato and gives one gamete. Repeat with another potato.
3. Look for two normal haploid gametes carrying `A+`, such as `A+ b S` and `A+ b s`. Each draw is independent. You might need several tries.
4. Under **配子组合** (pair gametes), select both and click **组合种子** (combine). You can select the same stack twice if it contains at least two. This example gives `A+/A+ bb Ss`. A compatible pair can still produce a nonviable seed.
5. Under **改名** (rename), select a viable seed or gamete and click **保存名称** (save name) after typing a name. The entire stack is renamed. Save a blank name to restore the default.
6. Plant in season. To compare varieties, plant them on the same day with the same fertilizer and record the first harvest date. Check the harvested potatoes before choosing one for the Seed Maker.

### Traits

A locus is a position in the genetic profile. An allele is a particular version of the gene there. Both `A+/a` and `aa` have two copies at the growth locus. If the locus is missing entirely, natural mutation cannot create it.

| Symbol | Trait | Example or limit |
|---|---|---|
| A | Initial growth | Starting potatoes get a 32% reduction before rounding to whole days |
| B | Extra yield | Green Beans give one extra item and a 60% chance of another |
| R | Regrowth | Shortens the interval only for crops that already regrow |
| S | Stability | An all-S plant skips natural mutation |
| Q | Quality floor | Sweet Gem Berries start at gold or better. Higher quality is preserved |
| V | Sale price | Starting Starfruit gets +32% when sold raw. Do not assume this applies to wine |
| E | Energy | Boosts positive energy recovery when eaten |
| H | Health | Boosts positive health recovery when eaten |

Press F9 for **育种图鉴**. Click a tab, scroll, or use the left and right arrows. The guide shows diploid examples under your settings. Check the tooltip for your actual plant or item. Allele variants and the number of dominant copies affect bonuses, up to their caps.

Growth, regrowth, yield, and quality depend on the parent plant. Price and food bonuses use the harvested item's own genes. Gametes carry genes but have no mature plant traits. The bundled Chinese reference `CROPS.md` lists all 46 starting profiles by seed ID.

### Seed production

1. Pick the **harvested item** whose genes you want. Mutations can make its profile different from the parent plant.
2. Put it in the Seed Maker. The vanilla machine produces 1–3 seeds matching the input crop, ploidy, allele copies, missing loci, and existing mutations. There is no new mutation roll or random substitution with Mixed Seeds or Ancient Seeds. Ancient Fruit still makes Ancient Seeds.
3. Save a few seeds as a backup. The next harvest may mutate again. Select an all-S variety for long-term stability.

Coffee Beans and Fiber need a verifiable crop harvest record. Plant and harvest newly made coffee seeds before putting them back into the machine.

**How likely is mutation?** By default, an all-S plant skips the check. Both Ss and ss have a 50% chance to enter the next stage. A plant without the stability locus has a 75% chance. Each eligible locus then rolls independently at 20%. For Ss, a particular eligible locus passes both rolls 10% of the time. A valid mutation direction must also exist. The stability locus itself is protected from natural mutation by default.

### Crossing crops

Return to the title screen. In the mod's `config.json`, set `EnableGeneEngineering` to `true`, save, and reload your farm. F8 now has two more tabs.

**Example: give wheat the potato's fast-growth allele.** Both crops start with the A, B, and S loci.

1. Extract an ordinary wheat gamete such as `a b S`. Keep it ordinary so the offspring will be wheat.
2. Extract a potato gamete such as `A+ b s`. Under **基因工程** (engineering), select **纯化** (purify) and apply it to the potato gamete. No carrier is required.
3. Pair the ordinary wheat gamete with the universal potato gamete under **配子组合**. This example gives wheat with `A+/a bb Ss`. Check viability, grow a test plot, and multiply the best harvest.

| Pair | Offspring crop | Default random failure chance |
|---|---|---|
| Two ordinary | Must share a crop | 5% |
| Ordinary and universal | The ordinary parent's crop, in either order | 3.75% |
| Two universal | Shared crop if the same, otherwise one chosen at random | 2.5% same crop, 3.75% different crops |

Universal gametes retain their origin. Only the crop restriction is removed. To control the offspring's crop, purify just the donor. The table excludes failures caused by ploidy or missing required loci.

### Engineering

**完整分离** on the main workbench consumes one harvested item and returns two complementary gametes. **完全分离** inside the engineering tab splits an existing gamete and costs two carriers.

Choose an operation, the original gamete, and any materials in slot order. For cut, delete, or induce, also select the individual copies to affect. Click the execute button. Copy valuable material first. All engineering outputs are universal gametes. All extra materials listed below are consumed.

| Button | Extra cost | Result |
|---|---|---|
| 剪切 · Cut | 1 carrier | Consumes the original. Keeps only selected copies and discards the rest |
| 复制 · Copy | 1 carrier | Keeps the original and returns a complete copy |
| 删除 · Delete | 1 carrier | Consumes the original. Keeps unselected copies. You can remove everything |
| 新增 · Add | 1 universal donor | Consumes both gametes. Combines all copies and retains the first gamete's origin |
| 完全分离 · Split | 2 carriers | Consumes the original. Divides copies at each locus evenly, assigning any odd copy to a random side |
| 人工诱导 · Induce | 1 carrier | Consumes the original. Choose one copy. The mutation follows available weighted directions |
| 纯化 · Purify | None | Converts the original to universal without changing its genes or origin |

Splitting a haploid gamete is allowed and can produce an empty gamete. A zero-ploidy gamete cannot be split. An empty universal gamete can replace a carrier or participate in a cross. Purify an ordinary empty gamete first. A crafted carrier can only be used as a consumable.

### Compatibility and viability

- Independent extraction normally halves even ploidy. For odd ploidy, rounding up and down are equally likely. The default abnormal segregation chance is 5%. An unusual gamete may still be useful.
- If the crops match or at least one gamete is universal, count the combined copies at every locus present in either gamete. Missing copies count as zero. Every resulting locus must have the same positive count. That count determines offspring ploidy. Two empty gametes cannot combine.
- For `ABB + AAB`, A has 1 + 2 copies and B has 2 + 1. The result is triploid. For `ABB + AB`, A has two copies and B has three, so the pair fails. Check any other loci too.
- **A successful combination does not guarantee germination.** For starting crop ploidy p, the viable range is `max(2, p−1)` through `p+1`, inclusive. A diploid starting crop accepts diploid or triploid offspring. Any configured essential loci must also be present. An abnormal seed (异常种子) cannot be planted or bred.

### Troubleshooting

After the first launch, return to the title screen, edit `config.json`, save, and reload your farm. Keep unrelated settings intact.

| Problem | What to check |
|---|---|
| F8 or F9 conflicts with another mod | While free to move, enter `sg_breed` or `sg_guide` in the SMAPI console |
| An item is grayed out | Check the active tab, first gamete, and remaining stack count. Extract from harvested produce and pair gametes only |
| Only four tabs appear | `EnableGeneEngineering` defaults to `false`. Having the carrier recipe does not unlock engineering |
| I only want trait bonuses | Set `ShowGenotype` to `false` and leave `ShowPhenotype` on |
| I want different starting genes | Add complete profiles under `InitialCrops` by seed ID. Established bred and Seed Maker lines keep their genes. See the JSON example in `SETTINGS.md` |
| Items will not stack | Compare names, quality, genes, and ploidy. Hold an item and run `sg_inspect` in the SMAPI console |
| My upgraded machine still gives Mixed Seeds | In `AdditionalSeedMakerIds`, enter the actual ID, for example `["(BC)ExampleMod.IridiumMachine"]`. Replace the example with the machine ID, not its display name |

Compatible upgraded machines retain their own yield and processing time. Machines that bypass the game's processing system may need a dedicated patch. Multiplayer, split-screen, and third-party machines have limited testing. For bug reports, include versions, reproduction steps, the SMAPI log, and the relevant machine name and ID.
