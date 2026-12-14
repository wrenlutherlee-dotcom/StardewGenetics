# Stardew Genetics 玩家手册 / Player Guide

**0.8.2（开发版 / development build）** · Stardew Valley 1.6 · SMAPI 4.0+ · [English guide](#english-guide)

想培育新品种，用 **育种工作台**。想完整复制收获物的基因留种，用 **种子制造机**。想知道基因有什么用，按 **F7** 打开科研中心。

## 中文指南

### 种质资源库（v0.8.2）

用 40 木材、2 铁锭和 1 精炼石英制作终端并放置，按 F8 或右键终端打开资源库。配方在读档时加入，默认要求已放置终端。左侧选作物，右侧查看库存和品质统计。点击背包格存入，点击库存行取出。左键转移一叠，右键转移一个，按住 Shift 点击库存行可尽量取出。背包旁的「一键存入」会存入全部合格材料。收藏视图内存入会自动收藏，也可悬停后按 F 调整单条记录的收藏状态。联机由主机授权。超时后会查询原请求结果，重连时按交接证据恢复。证据不一致时保留日志并暂停库存写入。

搜索框支持作物名、登记品系名与可见基因型。输入 `aabbcc` 或 `aa bb cc` 查找完整基因型，输入 `A` 查找含该等位基因的材料，区分大小写。悬停下方背包格可查看遗传详情。入库的染色花朵会保留原色和品质。

取出默认占用空背包格，保留原家系与世代。满包时，只有存在可混合的同基因型、同倍性、同作物来源堆叠才会询问。原版品质等堆叠条件和品系保护仍有效。确认混合后原家系或世代不可恢复，拆堆也不会恢复。拒绝时已取出的物品仍留在背包，余量留在库内。


### 先选难度

打开 GMCM 的 Stardew Genetics 设置，或修改 `config.json` 中的 Difficulty。保存后返回标题再读档。未指定时使用普通模式。以下表格按默认个人设置列出，后文未另行标注的费用和概率以普通模式为准。

| 模式 | 能看到什么 | 育种与科研 |
|---|---|---|
| Casual 休闲 | 以性状为主，隐藏作物基因型和染色体排列，显示倍性和性状效果概率 | 0 级育苗、自交、杂交，3 级提取，4 级组合。育苗 10 金，科研 ×1.5，复制与诱导免承载物 |
| Normal 普通 | 默认显示基因型和倍性，提供各位点、组合和性状预测 | 标准互补，育苗 20 金，科研 ×1 |
| Hard 困难 | 3 级部分基因型，4 级完整基因型，7 级倍性。关闭预测 | 严格匹配，育苗 30 金，科研 ×0.9，每个承载物槽需 2 件 |
| Hardcore 硬核 | 以可观察性状和家系推断，隐藏未鉴定基因型、倍性、配子组成、兼容性与预测 | 严格匹配，育苗 20 金，科研 ×1，标准耗材 |
| Custom 自定义 | 从任一预设继承，按需覆盖 | 详见[设置示例](SETTINGS.md#难度与自定义规则) |

严格匹配要求亲本倍性和位点集合一致，配子均衡且位点集合相同。休闲模式允许普通空配子参与符合结构要求的组合，关闭随机异常分离与随机成种失败。无效结构、致死互作和必需位点缺失仍会失败。休闲成熟突变触发率乘 1.25，有益方向权重乘 2，有害方向乘 0.5，不能保证得到目标性状。

未开放样本信息时，工程台仅提供一个匿名选择，按内部顺序使用首个合格目标。硬核模式的完整鉴定实验尚未开放，提升等级或登记品系不会自动显示被鉴定权限锁定的数据。需要逐基因选择时，可用 Custom 单独开放配子组成、倍性和染色体。任何难度切换都不重抽已有结果或追溯修改已结算经验。

[第一次育种](#第一次育种) · [读懂性状](#读懂性状) · [留种扩繁](#留种扩繁) · [跨作物育种](#跨作物育种) · [基因工程](#基因工程) · [配子互补与萌发](#配子互补与萌发) · [设置与排错](#设置与排错)

### 安装和入口

安装时只需解压 **StardewGenetics** 运行包。**StardewGenetics-Guide** 是独立帮助包，可解压到任意阅读目录。从本页开始，另见[设置指南](SETTINGS.md)和[作物对照表](CROPS.md)。

1. 安装与游戏匹配的 SMAPI，将运行包解压到游戏的 `Mods` 目录。确认 `Mods/StardewGenetics/` 内有 `manifest.json`、`StardewGenetics.dll`、`genetics.json` 和包含 `default.json`、`zh.json` 的 `i18n` 文件夹。用 SMAPI 启动游戏。
2. 进入存档，放置工作台后右键使用。自由行动时按 **F7** 打开科研中心查看等级、实验、职业和图鉴。在 `config.json` 修改 `ResearchCenterKey` 后重新读档即可改键。
3. 更新前备份存档和自定义配置。首次启动生成 `config.json`，首次进入存档生成 `breeding-orders.json`。更新时保留这两份个人设置。以下范例使用随包默认值，改过配置时以自己的图鉴和物品提示为准。

| 制作物 | 每件材料 | 用途 |
|---|---|---|
| 育种工作台 | 木材 ×25、纤维 ×10 | 放置后右键育种 |
| 基因工程工作台 | 木材 ×30、铁锭 ×2、精炼石英 ×1 | 5 级选职业后使用 |
| 基因承载物 | 精炼石英 ×1、史莱姆泥 ×5、树液 ×2 | 基因工程耗材，不能直接组合成种子 |

### 科研入门

| 默认等级 | 新能力 |
|---|---|
| 0～2 | 0 级观察性状与自然授粉，1 级育苗、取苗与工作台授粉，2 级查看家系和后代统计 |
| 3～4 | 科研鉴定能力提升。普通模式从开局即可查看基因型和基础分离预测 |
| 5～7 | 5 级提取，6 级配子组合，7 级倍性与异常检测，传统路线可用亲本完整分离 |
| 8～10 | 8 级剪切、复制与完全分离，9 级删除和新增，10 级诱导、纯化和跨来源组合 |

1. 在育种台登记不同作物的种子或收获物，不消耗材料。科研 1 级后先育苗，再用实验植株自交获得可种植种子，给种子改名并登记。实验页可逐项检查。
2. 累计 2150 经验且完成育种实验，达到 5 级时自动学习工程台和承载物配方，再到科研中心选择职业。传统育种可预览组合基因型，纯化、复制不限次，其他工程操作各能实习成功一次。工程路线可重复全部操作。选择后暂不能重选。
3. 基因工程工作台 5 级可提取，6 级用同源配子组合出可种植种子。工程台 8 级练习复制、剪切和完全分离，9 级练习删除和新增。复制产物可作万能供体。直接纯化、诱导和跨来源结合默认 10 级开放。
4. 完成工程实验且累计 15000 经验后，传统路线选双份取样或不限次诱导，工程路线选复制或诱导免承载物。科研委托自动结算，可以跳过部分目标。稳定性至少 99% 即可完成稳定品种发现。

### 第一次育种

**目标：培育带两份速生基因的土豆。** 准备几颗收获的土豆，留出背包空位。先留一颗备用，自交和杂交会消耗实验植株。

1. 让作物自然授粉，收获时可能额外掉落种子。默认授粉范围为自身和周围八格。科研 1 级后在育种台用成熟收获物「育苗」，每株默认消耗一件收获物和 20 金。普通种子需先种下。玩家也可以指向相邻的未成熟作物按住 Shift 并右键取苗。默认至少已生长一天，成功取苗后原株消失。联机客机需要一个空背包格。主机已拔下但尚未交付的植株会为原请求者保留，重连后有空格即可自动领取。按键和最低天数可在 GMCM 中修改。
2. 在育种台选「自交」，选择一堆土豆实验植株。也可以选「杂交」，从两个格子各选一株。手持实验植株右键空耕地可移栽，默认少长一天，传统职业再省一天。移栽后正常参与田间授粉。
3. 选择单次或整批，工作台随机受精。没有配子或受精失败时不结籽，异常种子不能种植。
4. 先比较实际表现，再用科研 4 级完整检测筛选 `A+/A+`。若亲本都是 `A+/a`，正常分离时该位点有四分之一机会获得两份 `A+`。
5. 在「改名」中选择正常种子，输入品系名，例如“春早一号”，按「保存名称」。改名作用于整堆，留空保存可恢复原名。配子也能改名。
6. 在适宜季节试种。收获后再次核对基因，把满意的土豆送去制种。想比较两个品系，可在同一天用相同肥料并排种下，记录首次收获日期。

### 查看母株与子代预测

按住 **左 Shift**，将鼠标移到耕地或花盆里的生长中、成熟或再生植株上。作物种类取自游戏本地化收获物名称。开启家系查看后，同一家系、同一完整基因型匹配当前玩家品系登记时，另列登记品种。混合来源和未知来源不推断品种。显示的是当前母株，授粉产生的种子另有基因组。缺少旧记录时显示未知，查看不会补建数据、触发突变或获得科研经验。

自然繁殖方式可在图鉴和性状提示中查看。隔离种植能排除异交，允许自交的植株仍可结籽。仅异交的植株需要窗口内相容且允许异交的邻株。普通与实验植株共用规则。工作台人工育种独立，详见 [配置示例](SETTINGS.md)。

选齐亲本后，点击育种台左上角 **子代预测**，用滚轮或左右键翻页，右键或 Esc 返回。结果只统计正常分离后可萌发的种子，不包括异常分离、随机成种异常、成熟突变或未来育性。小规模独立二倍体可精确计算，其他情况显示抽样估算。没有样本不代表绝对不可能。组合最多列 24 项，剩余概率单列。获得染色体信息后，连锁位点按相同的同源染色体顺序排列。性状行箭头左侧是效果，右侧是出现概率。预测不耗材料。

### 读懂性状

位点是某一类基因的位置，等位基因是该位置可选的不同版本。比如 `A+/a` 和 `aa` 都是两份生长基因。缺少某个位点则连隐性等位基因也没有，自然突变不能凭空补出这个位点。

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

**科研中心图鉴**可点击位点标签，或用滚轮、左右键切换。图鉴展示农场成员登记过的二倍体位点组合。耐寒、耐暑、抗旱的机制页不要求先登记对应组合。自然繁殖页列出默认方式及例外。查看自己手里的多倍体时，以物品提示为准。显性等位基因数量和基因版本都会影响加成，效果有上限。

生长、再生、产量和品质看母株。售价和食用效果看收获物本身。配子只是遗传材料，没有成株表现。随包有 46 种原版作物模板，完整清单见随包的 `CROPS.md`。

打怪、锄地、开宝箱和完成任务获得的新种子，默认每堆有 5% 的机会变异。已有基因随物品传递。无记录时以作物专属初始模板为基础，缺少专属配置时使用全局模板。混合种子和混合花种在成功种下后逐株判定。咖啡豆等兼作种子的物品仍需实际收获后才能作为收获物用于育种。

商店货架不显示商品的遗传信息，买到后再查看。每件新商品独立抽取，旅行商人默认有 25% 的变异机会。批量购买时，普通品留在手上，变异品按基因型分组入包。全部变异时第一组留在手上。背包放不下的部分掉落在脚边，请及时拾取。回购不会重抽。概率见 [商店变异设置](SETTINGS.md#商店变异)。

### 品系收藏与委托

右键育种工作台，在「登记」选正常种子或收获物，点击「登记品系」。登记不消耗物品。想保留品系名，请先给种子改名。同一家系、同基因型保留首次登记的名称和日期。在「收藏」用滚轮、左右键或按钮翻页，性状按当前设置计算。

在「委托」点击目标切换任务。选择一件达标收获物，确认后按「交付一件」。检查的是收获物自身的遗传效果，肥料、职业和星级不能代替。默认有 4 份全年一次性委托，每季另有 4 份当季委托，次年同季可再次完成。使用世界季节判断交付时间，冬季可交库存或温室作物。自定义见[委托设置](SETTINGS.md#自定义育种委托)。珍贵品系建议先制种，收藏不能取回实物。

### 批量育种与一键登记

育苗、自交、杂交、提取、分离和组合后，原格剩余的可用材料继续选中，可直接再点一次。某一亲本用完时，另一堆仍可继续使用。工程操作保留可用的源配子和对应目标选择，源配子耗尽时重新选材。新产物不会自动填入操作栏。

批量育苗会显示本批费用。金币不足或背包放不下时整批取消，不收钱也不扣收获物。按默认设置培育 10 株需要 10 件成熟收获物和 200 金。

在基因工程工作台选择收获物后，点击「全部提取」或已解锁的「全部分离」处理选中的整堆。选择两堆配子后，「全部组合」按较少一堆的数量执行。同堆选两次则每次扣两枚，奇数堆会剩一枚。把鼠标移到批量按钮上滚动可调次数，按住 Shift 每格调 10 次。原单次按钮仍然可用。

每次独立计算结果，产物按堆叠规则入包。工作台自动入包只合并同来源及相同模板状态的物品。整批放不下时不扣料，可减少次数后重试。「登记」页的「一键登记背包」扫描所有正常种子和成熟收获物，不消耗材料，同品系重复登记不重复计分。

普通配子组合默认有 5% 的独立随机异常概率，基因型正常也可能无法萌发。可在 `config.json` 调整 `AbnormalSeedChance`。设为 0 后仍须满足倍性和必需位点要求。组合前可查看当前随机概率，完成后看结果提示或开启性状显示并悬浮异常种子查看原因。

### 家系追踪

在两台工作台或科研中心打开「家系」，也可以从「收藏」点击「查看家系」。物品悬浮提示中的六位编号对应档案里的短编号。选择记录后，点击上方来源追踪亲本，下方列表查看直接衍生材料，点击「查看祖先」可展开所有上游记录。右键或 Esc 返回上一步。

买到普通种子或成熟作物后，悬浮提示会显示「家系 · 六位编号 · F0 · 初始品系」。不同商店和奖励的同模板普通品共享编号。变异品会显示「商店变异」或「野生变异」。购买前货架仍隐藏这些信息。

F0 表示这份档案能追溯到的起点。授粉、自交、杂交及配子组合产生子代时增加一代，克隆不增加代数。工程「新增」能查到目标与供体。旧物品有初始标记时会自动补档，缺少来源证据时显示「历史来源未知」。旧收藏没有记录过的亲本无法还原。

在原版背包中手持一堆，左键放到另一堆，或右键从格子取入手持堆。未保护的同型材料可手动跨家系合并，也可继续并入混合来源。合并不同已知家系后，接收堆显示「混合来源 · 世代未知」，按固定遗传数据保存。拆分、存读档或再合堆不会还原原亲本。部分转移时，原堆余量不变。自动入包与整理仍须来源和模板状态一致。想保留来源，请在合堆前到工作台操作页右键背包格保护整堆，再次右键解除。带「保」的材料只与同家系且同样受保护的材料合堆。种植、收获、制种会传递保护，新提取的配子和组合产物需要另行保护。

### 怎样看染色体

同时获得基因型、倍性与染色体信息权限后，可查看每套条数、实际条数及各条的排列。Chr1 表示一号染色体，斜线分隔同源染色体。配子提示按 Chr 编号列出染色体条数、位置、位点和方括号内的等位基因。各位点按保存顺序展示，不均衡片段不补齐，未定位的位点单列。AD/ad 和 Ad/aD 都是 AaDd，常见后代却不同。默认相距 200 的两个标记有 20% 重组机会。保留你想要的排列，同一条上的优势组合更容易共同传递。

基础工程选择整条染色体，剪切会保留选中的整条，删除则去掉选中的整条。科研 10 级后可点工程台的「基础／高级」切换，按位点选择等位基因。原有职业限制仍生效。跨来源先看组合预览，缺失条数超限或额外增加染色体都会产生不能种植的异常种子。旧存档没有记录原始排列，升级后按固定顺序分配。

### 蘑菇、抗性和花色

普通蘑菇、红蘑菇、紫蘑菇、羊肚菌、鸡油菌和熔岩菇可登记，放入种子制造机得到同种蘑菇。每批默认有 0.1% 机会发生单份变异。它们不能授粉、育苗或提供配子。

C 耐寒、T 耐暑、D 抗旱分别按有效等位基因数累计，每份 60%，上限 100%，不除以倍性。强度不是成功概率。原季节不允许时，冬季看耐寒、夏季看耐暑，默认超过 50% 可继续存活，超过 75% 可播种或移栽。60% 可存活，100% 两者都可以。春秋不变。

每日生长检查将抗旱强度乘 1.5 向上取整。60% 和 100% 分别覆盖连续缺水的前 1 天和 2 天，之后按正常缺水规则处理。实际有水重置，土壤不会变湿。D 默认将已有首次速生效果乘 1.1，例如 10% 变 11%，再应用互作和上限。启用 RequireSameCopy 时需 D 与正显性速生等位基因位于同一条同源染色体上。花色 F+ 偏红、F- 偏蓝，F+F- 混色，不影响品质。

### 留种扩繁

1. 先核对要投入的**收获物**。成熟时可能突变，母株和收获物的基因可能不同。
2. 放进种子制造机。默认按原产量完整复制收获物基因和家系。
3. 留一些种子作备份，再种其余的。制种固定了这一批种子，下一轮成熟仍可能突变。**全 S 能防止成熟突变，杂合位点自交仍会分离。**

咖啡豆和纤维需要能核验种植收获来源。刚制出的咖啡种子要先种下再收获，不能直接反复回投。

**突变概率怎么看？** 默认全 S 不进入自然突变判定，Ss 有 25%、ss 有 50% 机会进入，缺少稳定性位点时为 75%。进入后各可变位点再独立判定，默认每个位点 20%。例如 Ss 母株的一个可变位点走到这一步的概率为 25% × 20% = 5%，还需要有可用的突变方向。稳定性位点自身默认不自然突变。

### 跨作物育种

默认需要科研 10 级。在基因工程工作台组合配子。传统杂交仅允许相同作物来源。

完成 5 级突破并选择职业后，右键基因工程工作台。两条路线均可重复纯化。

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

「完整分离」仅限传统育种路线科研 7 级及以上，直接消耗一件成熟收获物，得到两枚互补配子。**「基因工程」里的「完全分离」处理已有配子**，需要两件承载物。

进入工程页，先选操作，再按槽位选择原配子和材料。剪切和删除在基础模式选择染色体，在高级模式选择等位基因，人工诱导选择可突变的等位基因，最后按执行按钮。珍贵配子建议先复制。下表按普通成本列出，10 级工程专精可免除对应操作的承载物，所有工程产物都是万能配子。

| 操作 | 额外材料 | 原配子和结果 |
|---|---|---|
| 剪切 | 承载物 ×1 | 消耗原配子，只留下选中的染色体或等位基因，其余丢弃 |
| 复制 | 承载物 ×1 | 保留原配子，另得一枚完整复制品 |
| 删除 | 承载物 ×1 | 消耗原配子，留下未选中的染色体或等位基因，可全部删空 |
| 新增 | 万能供体 ×1 | 消耗双方，合并双方的遗传信息，保留第一枚的来源 |
| 完全分离 | 承载物 ×2 | 消耗原配子，各位点随机均分，奇数多出的一份随机归一边 |
| 人工诱导 | 承载物 ×1 | 消耗原配子，指定一个等位基因，按可用方向权重突变，不能指定结果 |
| 纯化 | 无 | 原配子转为万能，基因与来源不变 |

完全分离允许单倍配子，可能得到空配子，零倍配子不能再分。空万能配子可以代替一件承载物，也能直接参与互补。普通空配子先纯化。制作的承载物只能用作耗材。

### 配子互补与萌发

按 F7 打开「科研中心 → 特殊发现」。独立提取和配子组合各有三类发现，首次达成会保留实例并奖励最多 150 经验。空万能配子或等位基因数量互补得到异常种子，也能记录互补现象。完整分离、操作预览和重复尝试同一现象不额外计分。

- 正常独立提取时，偶数倍亲本通常给一半倍性，奇数倍向上或向下取整的机会相等。默认有 5% 概率发生异常分离。异常配子有时仍能互补，别急着丢。
- 来源相同或至少一方万能时，把双方所有出现的位点分别相加，缺失算零。每个位点最终等位基因数量必须相同且大于零。这个数就是子代倍性。双方都空无法组合。
- 例如 `ABB + AAB`，A 有 1 + 2 = 3 份，B 有 2 + 1 = 3 份，能组成三倍体。换成 `ABB + AB`，A 有 2 份而 B 有 3 份，无法组合。还存在其他位点时也要逐一检查。
- **能组合不保证能发芽。** 初始倍性为 p 时，允许萌发的范围是 `max(2, p−1)` 到 `p+1`，含两端。初始二倍体只接受二倍或三倍后代。若自定义了生存必需位点，子代还必须具备它们。异常种子不能种植或继续育种。

### 设置与排错

首次运行后返回标题画面，编辑 `config.json`，保存后重新读档。保留文件中其他设置。更多模板示例见随包 `SETTINGS.md`。

| 遇到的问题 | 检查方法 |
|---|---|
| 找不到入口 | 右键两台设备，或按 F7 打开科研中心 |
| 材料是灰色 | 检查当前分页、已经选中的第一枚配子和剩余数量。提取需要成熟收获物，组合需要配子，工程承载物不能用于组合 |
| 工程操作被锁定 | 检查职业、实习次数和材料。EnableGeneEngineering 是调试放行开关 |
| 想隐藏基因字母 | `ShowGenotype` 设为 `false`，`ShowPhenotype` 保持 `true`，只看性状 |
| 想修改初始作物 | 在 `InitialCrops` 中按种子 ID 填完整模板。已固定的育种和制种品系不会跟随模板重置 |
| 同种物品不能堆叠 | 核对品系保护、名称、品质、基因、倍性、染色体排列和收获标记。自动堆叠还会检查家系及固定状态。手持物品，开启 DeveloperMode 后在 SMAPI 控制台输入 `sg_inspect` 查看详细记录 |
| 升级制种机还会出混合种子 | 请先检查是否单独配置了 Self 模式。如果机器无法识别，在 `AdditionalSeedMakerIds` 中加入实际机器 ID，例如 `["(BC)ExampleMod.IridiumMachine"]`，示例须替换。不要填显示名称。完全绕过原版加工流程的机器可能需要独立适配 |

升级机器沿用其产量和耗时。联机、分屏和第三方机器尚未全面验证。反馈时请附游戏、SMAPI 和模组版本、复现步骤、日志及相关机器名称和 ID。

---

## English guide

### Gene Bank (v0.8.2)

Craft a Gene Bank Terminal with 40 Wood, 2 Iron Bars, and 1 Refined Quartz. The recipe is added when you load your save. With a terminal placed, press F8 or right-click the terminal to open the bank. Choose a crop on the left. Click backpack slots to deposit or bank rows to withdraw. Left-click moves a stack, right-click moves one, and Shift-clicking a stock row withdraws as much as fits. Deposit All stores every eligible item in the backpack. Search by crop or registered variety, enter `aabbcc` or `aa bb cc` for a whole visible genotype, or enter `A` to find items carrying that exact allele. Genetic searches are case-sensitive. Hover over backpack slots for genetic details. Stored colored flowers keep their color and quality.

Withdrawals normally use empty slots and preserve family and generation. When the backpack is full, compatible stacks can be mixed only after confirming the irreversible loss of family or generation records. Declining keeps anything already withdrawn in the backpack and leaves the rest in the bank. Deposits made on the Favorites tab are favorited. Hover a stock row and press F to manage favorites. The host authorizes multiplayer transfers. After a timeout, the farmhand checks the original request. Rejoining can resolve the transfer when the evidence matches. Unresolved handoffs pause bank writes.


### Difficulty

Select a mode in Generic Mod Config Menu or edit Difficulty in config.json. Return to the title screen and reload your save. Normal is the default for new and existing saves. Switching preserves past XP, gametes, pedigrees and completed breeding results.

- Casual emphasizes traits, shows an inheritance estimate, removes random segregation and seed failure rolls, and awards 1.5× research XP. Nursery cost is 10g per plant. Structural failures remain possible.
- Normal shows genotypes and ploidy immediately. Nursery cost is 20g and XP is unchanged.
- Hard unlocks information through research and disables forecasts. It requires stricter matching, costs 30g per plant and two units per carrier slot, and grants 0.9× XP.
- Hardcore hides unidentified data, pairing details and forecasts. It uses strict matching with standard costs and XP. When sample details are hidden, engineering offers the first eligible target anonymously. Full sample identification experiments are not yet available.
- Custom inherits CustomBase and merges CustomOverrides. See the JSON example in SETTINGS.md. The descriptions below assume Normal.

[中文指南](#中文指南) · [First cross](#first-cross) · [Traits](#traits) · [Seed production](#seed-production) · [Crossing crops](#crossing-crops) · [Engineering](#engineering) · [Compatibility and viability](#compatibility-and-viability) · [Troubleshooting](#troubleshooting)

With chromosome access, plant displays separate homologous chromosomes with a slash. Gamete tooltips show chromosome counts, locus positions and stored alleles in brackets. Uneven lists stay uneven. AD/ad and Ad/aD have different inheritance patterns and stack separately. Markers 200 units apart have a default 20% recombination chance. Older saves receive a deterministic arrangement because they stored no phase.

Basic engineering handles whole chromosomes. At research level 10, toggle Advanced to select genes by chromosome, coordinate and copy. Profession restrictions still apply. Check the pairing preview for missing or extra chromosomes. GMCM changes to coordinate matching and missing-copy tolerance apply after reloading the save.

The Seed Maker propagates common, red and purple mushrooms, morels, chanterelles and magma caps as the same item. Each batch has a 0.1% mutation chance. These items cannot pollinate or supply gametes.

Each C, T or D contributes 60% to its own score, capped at 100% regardless of ploidy. Scores measure strength. Outside the normal season, winter checks cold and summer checks heat. Defaults require above 50% for survival and above 75% for planting. The daily growth check covers the first ceil(drought score × 1.5) dry days, one at 60% or two at 100%. Water resets the streak. Soil stays dry. D multiplies an existing first-growth bonus by 1.1 by default before interactions and caps. RequireSameCopy requires D and the active growth allele on the same homolog. FlowerColor mixes red (F+) and blue (F-) independently of quality.

Use the breeding bench to breed a new variety, the research center (default F7, configurable via `ResearchCenterKey`) to compare traits, and the **Seed Maker** for cloning harvested crops. The interface follows the game language, with English and Simplified Chinese available. Install Generic Mod Config Menu to change controls and gameplay settings in-game.

### Installation and crafting

Install SMAPI 4.0 or later. Extract the **StardewGenetics** runtime ZIP into `Mods`. Check that `Mods/StardewGenetics/` contains the DLL, `manifest.json`, `genetics.json`, and both language files in `i18n/`. Launch through SMAPI. Keep your saves, `config.json`, and `breeding-orders.json` when updating.

The **StardewGenetics-Guide** ZIP is optional. Extract it anywhere outside Mods and open `WIKI.md`. The Chinese settings reference and crop tables are in `SETTINGS.md` and `CROPS.md`.

Place a workbench and right-click it. These examples use the default crop profiles.

| Craftable item | Materials per item | Use |
|---|---|---|
| 育种工作台 · Breeding workbench | 25 Wood, 10 Fiber | Right-click to breed |
| 基因工程工作台 · Engineering bench | 30 Wood, 2 Iron Bars, 1 Refined Quartz | Choose a profession at level 5 |
| 基因承载物 · Gene carrier | 1 Refined Quartz, 5 Slime, 2 Sap | Consumed by engineering operations. Cannot be paired to make seeds |

### Research progression

Register crops on the breeding bench for XP. Both engineering recipes unlock at level 5. Finish the breeding checklist (self-pollinate for viable seed, name and register) and earn 2,150 XP to choose a career in 科研中心 (F7). Choices are permanent in this build.

Breeders preview gene combinations and can repeatedly purify and copy. Each other operation gets one successful training use. Engineers can repeat all seven. Complete extraction, viable pairing, copying, cutting, separation, deletion and insertion and reach 15,000 XP for a specialization. Breeders choose double sampling or unlimited induction. Engineers waive the carrier cost for copying or induction. Research objectives award XP automatically and are separate from gold orders.

### First cross

**Goal: breed a potato with two copies of the fast-growth allele.** Bring several harvested potatoes and leave some space in your inventory. Keep one potato in reserve. Extraction consumes the produce.

1. Collect seeds from natural pollination. At level 1, use Nursery to raise experimental seedlings. Each costs one harvested crop and 20g by default. Plant ordinary seeds first. Point at an adjacent immature crop and hold Shift while right-clicking to uproot it after at least one day of growth. Farmhands need an empty backpack slot. If the host uproots a plant but delivery is interrupted, the farmhand receives it automatically after reconnecting with a free slot. Both the key and the minimum age are configurable.
2. Select 自交 for selfing or 杂交 for two separate stacks of experimental seedlings from the same crop.
3. Breed once or in bulk. Failed attempts consume produce.
4. Select offspring by growth, then inspect genotypes according to the chosen information rules. Use the engineering bench for extraction at level 5 and pairing at level 6.
5. Under **改名** (rename), select a viable seed or gamete and click **保存名称** (save name) after typing a name. The entire stack is renamed. Save a blank name to restore the default.
6. Plant in season. To compare varieties, plant them on the same day with the same fertilizer and record the first harvest date. Check the harvested potatoes before choosing one for the Seed Maker.

Remaining eligible inputs stay selected after breeding or processing. Nursery batches require enough gold and inventory space for the entire batch. Use 全部提取, 全部分离 or 全部组合 to process the selected stacks. Scroll over the batch button to change the count, or hold Shift to adjust by ten. Selecting one stack twice uses two gametes per pair. If the whole batch cannot fit, no materials are consumed. In 登记, 一键登记背包 registers all eligible seeds and produce without consuming them.

### Inspecting plants and forecasting offspring

Hold **Left Shift** over a growing, mature or regrowing crop in soil or a pot. The crop name comes from the localized harvest item. A registered variety appears separately when pedigree access is available and the family and genome match your journal. This reads the saved maternal genome only. Missing data stays unknown. Transplants follow ordinary field pollination rules. Isolation prevents crossing but still permits allowed selfing. Cross-only plants need a compatible neighbor that also permits crossing. The bench uses separate rules. See [settings](SETTINGS.md).

Select the parents and click **Forecast** at the top left if available. Use the wheel or arrow keys to turn pages and right-click or press Esc to return. The denominator is viable seeds from normal segregation, excluding abnormal segregation, random seed failure and maturity mutations. Future fertility is not predicted. Small independent diploid crosses can be exact. Estimates use up to 4,096 trials and may miss rare outcomes. The top 24 combinations keep their actual shares. Chromosome access enables phased combinations. Trait rows show effect → probability.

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

Press F7 to open the research center for **育种图鉴**. Click a tab, scroll, or use the left and right arrows. The guide shows registered diploid combinations from your farm. Check the tooltip for your actual plant or item. Allele variants and the number of dominant copies affect bonuses, up to their caps.

Growth, regrowth, yield, and quality depend on the parent plant. Price and food bonuses use the harvested item's own genes. Gametes carry genes but have no mature plant traits. The bundled Chinese reference `CROPS.md` lists all 46 starting profiles by seed ID.

### Collection and orders

Right-click the breeding bench and use 登记 to record a viable seed or harvest without consuming it. Rename seeds first. 收藏 keeps the first name and date for each lineage and genotype. Browse with the wheel or arrow keys. Effects reflect current settings.

In 委托, click the target to cycle through orders. Select a qualifying harvest and click 交付一件 to trade one item for gold. Only inherited traits count. The four original orders are available once per player year-round. Four more are active per season and return next year. Stored or greenhouse produce counts. Edit `breeding-orders.json` and reload your save to customize orders. Multiply rare varieties first. The collection stores records only.

### Lineage

Open 家系 on either bench or in the research center. Use 查看家系 in the collection to jump to a registered line. Click the source cards to trace parents or donors, 查看祖先 to list all ancestors, or a derived sample to follow its branch. Right-click or press Esc to go back. F0 is the earliest recorded origin. Fertilization advances the generation, including selfing in the Seed Maker. Cloning preserves it. Only direct manual stacking allows unprotected matching items from different lines to merge. The receiving stack permanently retains mixed origins and an unknown generation, even after splitting. Automatic stacking requires the same origin and template status. Before merging, right-click a backpack slot on a workbench operation page to toggle protection. Protected stacks only merge with protected stacks of the same line. Old saves cannot reconstruct missing parents.

### Seed production

1. Pick the **harvested item** whose genes you want. Mutations can make its profile different from the parent plant.
2. The Seed Maker defaults to cloning the harvested crop.
3. Save a few seeds as a backup. The next harvest may mutate again. Select an all-S variety for long-term stability.

Coffee Beans and Fiber need a verifiable crop harvest record. Plant and harvest newly made coffee seeds before putting them back into the machine.

**How likely is mutation?** By default, an all-S plant skips the check. Ss has a 25% chance to enter the next stage and ss has a 50% chance. A plant without the stability locus has a 75% chance. Each eligible locus then rolls independently at 20%. For Ss, a particular eligible locus passes both rolls 5% of the time. A valid mutation direction must also exist. The stability locus itself is protected from natural mutation by default.

### Crossing crops

Choose a profession at level 5, then right-click the engineering bench. Both paths unlock copying at level 8 and purification at level 10. Cross-source pairing requires level 10.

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

**完整分离** requires the breeding path and research level 7. It consumes one harvested item and returns two complementary gametes. **完全分离** inside the engineering tab splits an existing gamete and costs two carriers.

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

Open 科研中心 → 特殊发现 with F7 to review six discoveries from independent extraction and pairing. Each first example earns up to 150 XP. Successful complementary pairing can count even when the resulting seed cannot germinate.

- Independent extraction normally halves even ploidy. For odd ploidy, rounding up and down are equally likely. The default abnormal segregation chance is 5%. An unusual gamete may still be useful.
- If the crops match or at least one gamete is universal, count the combined copies at every locus present in either gamete. Missing copies count as zero. Every resulting locus must have the same positive count. That count determines offspring ploidy. Two empty gametes cannot combine.
- For `ABB + AAB`, A has 1 + 2 copies and B has 2 + 1. The result is triploid. For `ABB + AB`, A has two copies and B has three, so the pair fails. Check any other loci too.
- **A successful combination does not guarantee germination.** For starting crop ploidy p, the viable range is `max(2, p−1)` through `p+1`, inclusive. A diploid starting crop accepts diploid or triploid offspring. Any configured essential loci must also be present. An abnormal seed (异常种子) cannot be planted or bred.

### Troubleshooting

After the first launch, return to the title screen, edit `config.json`, save, and reload your farm. Keep unrelated settings intact.

| Problem | What to check |
|---|---|
| Missing menu | Right-click the benches or press F7 to open the research center |
| An item is grayed out | Check the active tab, first gamete, and remaining stack count. Extract from harvested produce and pair gametes only |
| Locked action | Check your profession and training attempts. EnableGeneEngineering bypasses research restrictions for debugging |
| I only want trait bonuses | Set `ShowGenotype` to `false` and leave `ShowPhenotype` on |
| I want different starting genes | Add complete profiles under `InitialCrops` by seed ID. Established bred and Seed Maker lines keep their genes. See the JSON example in `SETTINGS.md` |
| Items will not stack | Compare protection, names, quality, genes, ploidy, and template status. Enable DeveloperMode, hold an item and run `sg_inspect` in the SMAPI console |
| My upgraded machine still gives Mixed Seeds | Check for a Self override. For an unrecognized machine, in `AdditionalSeedMakerIds`, enter the actual ID, for example `["(BC)ExampleMod.IridiumMachine"]`. Replace the example with the machine ID, not its display name |

Compatible upgraded machines retain their own yield and processing time. Machines that bypass the game's processing system may need a dedicated patch. Multiplayer, split-screen, and third-party machines have limited testing. For bug reports, include versions, reproduction steps, the SMAPI log, and the relevant machine name and ID.
