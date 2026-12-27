# 更新日志

## 1.0.0-alpha.5 — development candidate (2026-12-27)

### English

- Scope and version: this is an unreleased development candidate on `feature/core-extraction-opencode` based on `85f20a8328b4965dda14307d2c28b578221cef16`. Project and Host/Base manifest versions are aligned as `1.0.0-alpha.5`, correcting the previous `aplha` spelling; the public API remains `0.3.0-alpha` and adds the `HostApiCapabilities.CropEnvironment` capability bit. Single-player remains the only supported target, multiplayer/split-screen writes and synchronization stay suspended, and `RealRemoteWritesEnabled=false` is unchanged. No Core production source, Core expression algorithm, 46 official crop templates/Schemas or founder distributions, skill gates, fees, third-party dependencies, save/recovery format or legacy 0.8.x engine were changed. Continuous harvest and bird resistance are not part of this stage.
- Growing seasons and planting: Cold Tolerance and Heat Resistance now extend real crop growth/survival and planting beyond native seasons. Normal cross-season extension requires at least 50% tolerance to grow/survive and at least 75% to plant; Summer/Winter extreme crossings require at least 75% and 100% respectively, with all thresholds using raw unrounded values and inclusive boundaries. Spring and Fall extend into each other using the higher of Cold Tolerance and Heat Resistance. Crops with multiple native seasons check every native season and require any one legal path. Native seasons, greenhouses, Ginger Island, vanilla indoor pots and other season-ignoring environments keep vanilla behavior; resistance does not bypass land, location, occupancy, special-crop or third-party restrictions. Mixed seeds, seasonal wild seeds and unmanaged crops remain vanilla.
- Deterministic drought protection: below 60% Drought Tolerance keeps vanilla dry-day behavior; 60% to below 100% still permits growth after one consecutive dry day; 100% permits growth after two. Beyond the protected count, vanilla no-growth behavior resumes; actual rain, sprinkler or manual watering resets the count. This is deterministic protection, not a daily chance. It changes only the water argument used by vanilla daily crop growth, never writes wetness, weather or sprinkler state, and never calls growth, harvesting or maturation itself. Minimal consecutive-dry-day state is stored only in `Crop.modData` under `StardewGenetics.Host/drought` (private version 1 with save/material identity, last processed day and count); it adds no Core save field, transaction, recovery entry or independent storage. Same-day updates do not count twice; old saves initialize safely; corrupt, foreign or unreadable state grants no bonus.
- Runtime and UI: Host adds the frozen startup-window `IGeneticsHostCropEnvironment` policy contract, validates planting thresholds inside the existing planting transaction, and grants season checks only inside an exact thread-local authorization after Host approval. Growth/survival is evaluated in a `Crop.IsInSeason` postfix, daily water only in a `Crop.newDay` prefix, and only the `List<Season>.Contains` member check in `HoeDirt.plant` is replaced; both `call` and `callvirt` are matched. Base owns the single official policy and uses it across normal hover summaries, Shift details, Codex, Gene Bank, breeding prediction, legacy/current engineering previews and variety details. Views show native seasons, current grow/survive and plant seasons, next thresholds, actual protected dry days and breeding potential where permitted; offspring resistance probabilities are explicitly probabilities, and research-difficulty visibility remains enforced. Complete-gamete fusion previews now fill the existing `PredictedPhenotype` projection at the requested visibility without changing its shape or granting new write access.
- Verification: Production Tests 1359 total (1353 passed, 6 failed); Base Tests 553 total (543 passed, 10 failed). Both final failure sets are identical to the 16 historical failures at the starting baseline, with no new regressions. The new tests cover rules, inclusive boundaries, the full season matrix, multi-native-season paths, vanilla fallbacks, deterministic drought days, state round-trip and fail-closed handling, registration/authorization safety, all unified presentation surfaces, four visibility levels and bilingual placeholders. The Release solution rebuild succeeds with 0 errors and 2 existing `MSB3277` dependency-version warnings; `git diff --check` exits 0; both JSON files have 1730 symmetric keys with zero placeholder mismatches. Real SMAPI hook/IL injection, actual planting and daily growth, greenhouse/Ginger Island/pots, save/load/QuickSave, UI rendering and third-party environments remain unverified in real gameplay.

### 简体中文

- 范围与版本：本阶段是 `feature/core-extraction-opencode` 上基于 `85f20a8328b4965dda14307d2c28b578221cef16` 的未发布开发候选。工程与 Host/Base manifest 版本统一为 `1.0.0-alpha.5`，同时纠正此前 `aplha` 拼写；公共 API 保持 `0.3.0-alpha`，新增 `HostApiCapabilities.CropEnvironment` 能力位。单人仍是唯一支持目标，多人/分屏写入与同步继续暂停，`RealRemoteWritesEnabled=false` 不变。本轮未修改 Core 生产源码、Core 表达算法、46 种正式作物模板/Schema 或始祖分布、技能门槛、费用、第三方依赖、存档/恢复格式或旧 0.8.x 引擎；持续收获与抗鸟害不属于本阶段。
- 生长季节与播种：耐寒和耐暑现可扩展真实作物的跨季生长/存活与播种。普通跨季扩展要求生长/存活至少 50%、播种至少 75%；夏季与冬季之间的极端跨季分别要求至少 75% 与 100%；全部阈值使用未四舍五入原值并包含边界。春/秋互扩取耐寒与耐暑的较高值；具有多个原版适宜季节的作物逐个原版季节判断，任一合法路径满足即可。原版适宜季节、温室、姜岛、原版室内花盆及其他不限季节环境保持原版；抗性不绕过土地、地点、占用、特殊作物或第三方独立限制。混合种子、四季野种与未受遗传管理的作物保持原版。
- 确定性耐旱保护：耐旱低于 60% 保持原版缺水行为；60% 至低于 100% 在连续缺水 1 天后仍可生长；100% 在连续缺水 2 天后仍可生长。超过保护天数后恢复原版不生长，实际降雨、洒水器或手动浇水提供的水分会重置连续计数。该保护是确定性规则，不是每日概率；只调整原版每日生长使用的水分参数，不写地块湿润状态、天气或洒水器，不自行调用生长、收获或成熟。最小连续缺水状态只存于 `Crop.modData` 的 `StardewGenetics.Host/drought`（私有版本 1，含存档/材料身份、最后处理日与天数），不新增 Core 存档字段、事务、恢复条目或独立存储。同一游戏日不重复计数；旧档安全初始化；损坏、身份不符或不可读状态不提供额外抗性。
- 运行时与界面：Host 新增启动窗口冻结的 `IGeneticsHostCropEnvironment` 策略契约，在既有种植事务内校验播种阈值，并仅在 Host 批准后通过精确线程内授权放行季节检查。生长/存活在 `Crop.IsInSeason` 后置判断，每日水分仅在 `Crop.newDay` 前置调整，`HoeDirt.plant` 只替换 `List<Season>.Contains` 成员检查并同时匹配 `call`/`callvirt`。Base 独占唯一官方策略，将其用于普通悬停摘要、Shift 详情、图鉴、种质库、育种预测、旧/新工程预览和品种详情，显示原版适宜季节、当前可生长/存活与可播种季节、下一阈值、实际耐旱保护天数及权限允许的育种潜力；后代抗性显示明确为概率，科研四档可见性继续执行。完整配子融合预览按请求可见性填充既有 `PredictedPhenotype` 投影，不改变形状也不授予新写入权限。
- 验证：Production Tests 共 1359 项（1353 通过、6 失败）；Base Tests 共 553 项（543 通过、10 失败）。最终失败集合与起始基线中的 16 项历史失败逐一相同，无新增回归。新增测试覆盖规则、包含边界值、完整季节矩阵、多原生季节路径、原版回退、确定性耐旱天数、状态往返与 fail-closed、注册/授权安全、全部统一展示入口、四档可见性与双语占位符。Release 解决方案完整重建成功，0 错误、2 条既有 `MSB3277` 依赖版本警告；`git diff --check` 退出码 0；中英文 JSON 各 1730 键且对称，占位符不匹配 0 项。真实 SMAPI Hook/IL 注入、实际播种与每日生长、温室/姜岛/花盆、保存/读档/QuickSave、UI 渲染与第三方环境仍未经实机验收。

## Unreleased — Alpha.5-B-R1 final targeted fixes (2026-12-27, automation candidate; no version bump, release, staging, commit or push)

### English

- Baseline `8aa034844a4f37ef2fe2ea5cd5a4d82c08ef4044`; only two independently confirmed defects were changed. Physical split now validates separate states: `HostGeneticSplitRules.Validate` uses `current` for the original item binding/role/species/Individual-or-complete-Gamete kind/active state/pre-split quantity, and `candidate` for remaining source, new output and quantity conservation. It also preserves the full genetic-record fingerprint (genetic identity, phase, lineage, annotations/permissions; only MaterialId changes) and the existing item fingerprint/Quality/ModData/TryBind safety checks. `SmapiGeneticItemFactory.CreateSplit` and `SmapiPlayerInventoryPreparation.Prepare` now pass both lookups; the old comparison of candidate remaining quantity to the original physical stack is removed. No core split algorithm or transaction architecture changed.
- Non-balanced gamete workbench choices now use each chromosome's real `Material.Chromosomes` copy count in both Full and Normal blind paths (with the Core Ploidy fallback only for missing entries), and LocusInsertion uses the locus chromosome's real count plus real `CopyPositions`, skipping zero-copy chromosomes and existing loci with unknown positions. Normal still shows only opaque blind labels and hidden-coordinate summaries; real `ChromosomeNumber`/`CopyPosition` values remain internal Host parameters. Legal deletion of an actual copy succeeds in Host planning; copy/chromosome indices outside the real counts are rejected. Genetic rules, skill gates, saves and fees are unchanged.
- Verification: Production Tests 1351 total (1345 passed, 6 failed); Base Tests 542 total (532 passed, 10 failed); the same 16 historical failures remain and are out of scope. 10 new test cases cover real lifecycle seed/harvest/complete-Gamete split success and invalid-state rejection, plus non-balanced gamete chromosome/locus choices (Normal and Casual) and legal/illegal Host operations. Release build and diff results are recorded in TESTING.md. Real SMAPI inventory/Item/ModData split execution remains for in-game verification.

### 简体中文

- 基线 `8aa034844a4f37ef2fe2ea5cd5a4d82c08ef4044`，仅修复两个经独立确认的问题。物理拆分改为双状态校验：`HostGeneticSplitRules.Validate` 用 `current` 校验原始物品绑定/角色/物种/Individual 或完整 Gamete 材料类型/活动状态/拆分前数量，用 `candidate` 校验剩余来源、新产物和数量守恒；同时以完整遗传记录指纹保留遗传身份、相位、家系、Annotations/权限（仅 MaterialId 改变），保留原物品指纹、Quality、ModData 与 TryBind 安全校验。`SmapiGeneticItemFactory.CreateSplit` 与 `SmapiPlayerInventoryPreparation.Prepare` 现同时传入 current/candidate，移除了用 candidate 剩余数量与原始物理堆叠比较的错误。未改 Core 拆分算法或事务架构。
- 非平衡配子工作台的 `BuildChromosomeRows`（Full 与 Normal 盲选）现按 `Material.Chromosomes` 的每染色体真实副本数生成（仅缺失条目按 Core 约定回退 Ploidy）；`BuildTargetLocusRows` 的 LocusInsertion 同样按位点所在染色体的真实数量与真实 `CopyPositions` 计算合法空位，跳过 0 副本及无法确认相位的已存在位点。Normal 仍只显示无真实编号/坐标的通用盲选标签和隐藏坐标摘要，真实 `ChromosomeNumber`/`CopyPosition` 仅保留为内部 Host 参数。Host 规划测试确认合法实际副本删除可 Prepared，超出实际副本数或不存在的染色体请求被拒绝。未改遗传规则、技能门槛、存档格式和费用。
- 验证：Production Tests 共 1351 项（1345 通过、6 失败）；Base Tests 共 542 项（532 通过、10 失败）；仍为原有 16 项历史失败，不在本轮范围。新增 10 项测试用例，覆盖真实生命周期的种子/收获物/完整 Gamete 拆分成功及非法状态拒绝，以及非平衡配子 Normal/Casual 染色体与位点选择、Host 合法/非法操作。Release 构建与差异结果见 TESTING.md。真实 SMAPI 背包/Item/ModData 拆分执行仍待实机验收。

## Unreleased — Alpha.5-B-R1 targeted fixes (2026-12-27, automation candidate; no version bump, release, staging, commit or push)

### English

- Baseline and compatibility: targeted fixes only, on `feature/core-extraction-opencode` commit `a74042307906e6677ffccfad877f8a8cd65e1f2e`. The release candidate stays `1.0.0-alpha.4`, the public API version stays `0.3.0-alpha`, and no new capability bit was added. Existing 46 official crop gamete item IDs, templates, skills, fusion and ploidy rules are unchanged; wild management is not expanded. Old single-allele carriers, save records and completed receipts remain readable and are never converted into or represented as complete gametes.
- Third-party default-template crops: automatically registered ordinary crops now receive an independent, deterministic, stable dedicated gamete item ID `(O)StardewGenetics.Host_Gamete_<32 hex>` derived by SHA-256 from the template owner and full seed ID (not the seed or harvest ID, not display name/order). Host registers its own sprite `Mods/StardewGenetics.Host/Sprites/auto_gamete` (packaged asset) and `Data/Objects` definitions at `AssetEditPriority.Late+1000` for eligible crops: `Type=Basic`, `Category=0`, `Price=0`, `Edibility=-300`, `CanBeGivenAsGift=false`, without overwriting existing items. Shared candidate selection, formal `gamete` mapping, item creation, storage, stacking, splitting, gene-bank deposit/withdraw, editing and fusion all use the new ID. Seed items no longer get a `gamete` role; official 46 crops keep their existing dedicated gamete IDs. Compatibility: unpublished intermediate R1 test saves that bound a legal Gamete to the old seed item are not auto-converted, migrated or deleted; that `gamete` role mapping no longer exists, so such materials fail closed in current engineering/gene-bank/stacking checks (the seed Individual remains valid), and a gene bank containing them may fail the template-mapping invariant.
- Gamete material management: material eligibility now accepts gametes for gene-bank deposit and gamete gene editing. Gene-bank invariants, observation, deposit/withdraw/split/merge and slot-write rules resolve item roles by actual material kind. Gametes can be stored, partially withdrawn, withdrawn into a compatible gamete stack, split and merged in the bank, and round-trip save serialization while preserving real chromosomes, copy positions, alleles, species, permissions, identity and quantity. Same-item-ID Individual stacks are rejected from gamete merges. Inventory preparation, item factories, incoming merges, ground pickup and joint transfers now handle both Individual and Gamete when validated (with item ID/role/species/binding checks), without changing old carrier paths. New gamete engineering inputs still use only the main player's backpack and do not add chest/gene-bank workstation inputs.
- Authoritative validation: `HostEngineeringContainerSet.BuildItemSlot` now resolves the physical item through `HostMaterialEntityLookupLogic.ResolveItem`; `HostGameteEngineeringPlanner.TryResolveInput` rechecks material type, species, unique formal gamete item mapping, binding identity, quantity/state, Core validation and registered permission IDs for every input. Wrong item mappings, other-species gamete items, illegal bindings and unknown permissions fail closed. Legal donor authorization, transfer and fusion rules are unchanged.
- Workbench and visibility: ChromosomeInsertion lists only donor chromosome copies (never mixed with target rows) and shows target/donor/fusion-partner roles explicitly, donor authorization, allowed actual structure/alleles and previewed/offspring genetics. Casual (Full) shows full structure, actual allele order and real copy positions through `EngineeringStructureBuilder`; Normal (`NoChromosomeStructure`) returns only the actual allele multiset per locus, each locus independently ordinal-sorted (`Genes`), with `Chromosomes` and `CopyIndices` both null. The Normal workbench does not display real chromosome/copy positions or linkage phase: locus choices are grouped by allele with sorted labels, chromosome selection uses opaque option labels with no real chromosome number/index, selection summaries hide coordinates, and temporary display records are phase-hidden without writing Core. Real `ChromosomeNumber`/`CopyPosition` values remain internal Host request parameters so operations still work. Hard/Hardcore retain their existing restrictions; no preview or UI surface leaks phase through `Chromosomes`, `Genes`, `CopyIndices` or allele ordering. Existing Codex, gene-bank and variety actual-genotype displays also sort each locus independently when ChromosomeStructure is unavailable; actual records/signatures remain unchanged.
- History, trace and research flow: the legacy blank-carrier recipe now follows plan B. `EnsureGeneEngineeringRecipesUnlocked` synchronizes only the current `GeneWorkbenchRecipeId`; `ModEntry` skill-mismatch checks no longer depend on `BlankCarrierRecipeId`. New/unlearned players are no longer granted the old recipe, while learned recipe knowledge is never removed; the old recipe definition, carrier item definitions, legacy materials, history records and save compatibility remain intact, but the old carrier no longer participates in current engineering gameplay. The current gene-engineering workbench recipe and Lv5/Lv8 skill unlocks are unaffected. New gamete results have a null `TraceId`; the internal event field is a real transaction correlation ID for a740 compatibility. Base subscribes to `core.engineering.gamete`, observes outputs through existing Codex knowledge and creates existing Structure research facts through the existing progression reader; no new experience values or practice kinds were added.
- Verification: Production Tests 1344 total (1338 passed, 6 failed); Base Tests 539 total (529 passed, 10 failed). The same 16 historical failures (6 + 10) remain and are classified in TESTING.md; 16 new automated tests cover the R1 paths (12 initial + 4 follow-up). Release build, diff check and JSON/key counts are recorded in TESTING.md. Real-game UI/input, Data/Objects asset registration/order, physical inventory/chest/gene-bank/QuickSave behavior, SpaceCore gating and Farmer recipe knowledge remain unverified by real play.

### 简体中文

- 基线与兼容：仅针对 `feature/core-extraction-opencode` 的 `a74042307906e6677ffccfad877f8a8cd65e1f2e` 做定向修复。发行候选仍为 `1.0.0-alpha.4`，公共 API 仍为 `0.3.0-alpha`，未新增能力位。既有 46 种官方作物配子物品 ID、模板、技能门槛、融合与倍性规则均不变，不扩大野生管理范围。旧单等位基因载体、存档记录和已完成回执继续可读，不转换为完整配子也不冒充完整配子。
- 第三方默认模板作物：自动注册的常规作物改为拥有独立、确定性、稳定的专属配子物品 ID `(O)StardewGenetics.Host_Gamete_<32 位十六进制>`，由模板所有者与完整种子 ID 经 SHA-256 派生（不是种子/收获物 ID，不依赖显示名/顺序）。Host 注册自有贴图 `Mods/StardewGenetics.Host/Sprites/auto_gamete`（打包资产），并在 `Data/Objects` 的 `AssetEditPriority.Late+1000` 为合法候选创建 `Type=Basic`、`Category=0`、`Price=0`、`Edibility=-300`、`CanBeGivenAsGift=false` 的物品定义，不覆盖已有项。候选筛选、正式 `gamete` 映射、物品创建、存入/取出、堆叠/拆分、种质库存取、编辑及融合均使用新 ID；种子物品不再带 `gamete` 角色；官方 46 种作物保留原有专属配子物品 ID。兼容影响：未发布的中间 R1 测试存档若把合法 Gamete 绑定到旧种子物品，不自动转换、迁移或删除；该 `gamete` 角色映射现已不存在，此类材料在工程/种质库/堆叠校验中 fail-closed（种子 Individual 仍有效），含此类记录的种质库可能不满足模板映射不变量。
- 配子材料管理：材料资格接受 Gamete 存入种质库及配子单基因编辑。种质库不变量、观察、存入/取出/拆分/合并规划与物理槽规则均按真实材料类型解析物品角色；Gamete 可存入、部分取出、取回到兼容 Gamete 堆叠、在库内合并记录及拆分，并在保存编解码往返后保留真实染色体、副本位置、等位基因、物种、权限、身份与数量；同物品 ID 的 Individual 堆叠不会被合并。背包准备、物品工厂、自动入库合并、地面拾取与联合转移在物品 ID/角色/物种/绑定校验通过时兼容 Individual 与 Gamete，旧载体路径保持不变。新配子工程仍只接受主玩家背包，不新增箱子/种质库工作台输入。
- 权威校验：`HostEngineeringContainerSet.BuildItemSlot` 改用 `HostMaterialEntityLookupLogic.ResolveItem` 解析真实物品；`HostGameteEngineeringPlanner.TryResolveInput` 对所有输入重新核对材料类型、物种、唯一正式配子物品映射、binding 身份、数量/状态、Core 验证与已注册权限。错误物品映射、其他物种配子物品、非法绑定与未知权限均安全拒绝；合法供体授权、转移与融合规则不变。
- 工作台与可见性：染色体插入仅列供体染色体副本、不与目标行混列；明确显示提取来源/目标配子/供体配子/融合伙伴、供体授权、允许范围内的实际结构/等位基因和预览/后代遗传信息。Casual（Full）经 `EngineeringStructureBuilder` 显示完整结构、实际等位基因顺序与真实副本位置；Normal（`NoChromosomeStructure`）只返回实际等位基因多重集合，每个位点独立按 ordinal 排序（`Genes`），`Chromosomes` 与 `CopyIndices` 均为 null。Normal 工作台不显示真实染色体/副本位置或连锁相位：locus 选择按等位基因分组并隐藏副本坐标，染色体盲选只显示无真实编号/副本序号的统一选项标签，已选摘要隐藏坐标；临时展示副本去除相位，绝不写回 Core。真实 `ChromosomeNumber`/`CopyPosition` 仍仅作为内部 Host 操作参数，工程操作保持可用。Hard/Hardcore 维持既有信息限制；任何预览或 UI 都不得经 `Chromosomes`、`Genes`、`CopyIndices` 或等位基因排列顺序间接泄露相位。 既有图鉴、种质库与品种的实际基因型展示在无 ChromosomeStructure 时也逐位点独立排序；真实记录/签名保持不变。
- 历史、溯源与科研衔接：旧空白载体配方已执行方案 B。`EnsureGeneEngineeringRecipesUnlocked` 只同步当前 `GeneWorkbenchRecipeId`；`ModEntry` 技能差异检查不再依赖 `BlankCarrierRecipeId`。未学习的新玩家不再获得旧配方，已学玩家的配方知识不再被移除；旧配方定义、旧载体物品定义、旧材料、历史记录和存档兼容全部保留，但旧载体不参与当前工程玩法。当前基因工程工作台配方和 Lv5/Lv8 技能解锁不受影响。新完整配子结果 `TraceId` 为 null，内部事件字段为真实事务关联 ID 以兼容 a740；Base 订阅 `core.engineering.gamete`，经既有图鉴知识观察与现有进度读取器生成 Structure 科研事实，未新增经验数值或实践种类。
- 验证：Production Tests 共 1344 项（1338 通过、6 失败）；Base Tests 共 539 项（529 通过、10 失败）。仍为原有 16 项历史失败（6 + 10），影响分类见 TESTING.md；R1 累计新增 16 项自动化覆盖（初稿 12 + 后续 4）。Release 构建、diff 检查及 JSON/键数量记录在 TESTING.md。真实游戏 UI/输入、Data/Objects 资产注册顺序、物理背包/箱子/种质库/QuickSave、SpaceCore 门禁及真实 Farmer 的旧配方已学状态仍需实机验收。

## Unreleased — Alpha.5-B complete gamete engineering (2026-12-27, development candidate; no version bump or release)

### English

- Scope and status: this is an unreleased development candidate on `feature/core-extraction-opencode`; the release candidate remains `1.0.0-alpha.4` and the public API remains `0.3.0-alpha`. Single-player remains the only supported target; multiplayer/split-screen writes and synchronization stay suspended, and `RealRemoteWritesEnabled=false` is unchanged. No master, staging, commit, push, release or CI action was performed by this work.
- Core structure semantics: chromosome editing now judges completeness from the chromosomes, loci, allele copies and phase actually carried by a material rather than requiring every optional Schema or template locus. Deleting a chromosome preserves the remaining copy positions; sparse locus editing can introduce a registered locus missing from the target; replacement reads donor alleles by real copy position. Existing fusion, development, ploidy and survival algorithms are unchanged; intermediate engineered material may be sparse, but a normal child must satisfy both viability and complete structure. Missing copies are never auto-filled.
- Lv5 complete gamete engineering (implemented and covered by automated simulations): extract a complete gamete from mature seed/harvest material, view/select and persist gametes, extract or delete chromosome copies, authorize a donor gamete, insert a legal donor chromosome fragment, and fuse two chosen complete gametes into a seed that must pass real structure/viability checks. A gamete retains real chromosomes, copy positions, alleles, lineage and permissions; it is not reduced to a legacy single-allele carrier.
- Lv8 single-gene engineering (targets gametes only): extract a single-gene fragment, delete one gene copy, insert into an existing empty copy or a registered locus absent from the target, and precisely replace an allele by real copy position. New edits no longer target an individual seed/plant/harvest genotype; the old Host single-allele extraction/direct-edit requests are closed with `host.engineering.legacy_entry_closed`. Existing old carriers, history and completed receipts remain readable/replayable (legacy request fingerprints keep their pre-gamete shape); old materials are never fabricated into complete gametes.
- Host authority and safety: the new operations use the existing Core transaction store, joint inventory transaction executor, recovery journal whitelist, material binding and gameplay policies. Preview is read-only; execution replans, verifies skill gate, material type/quantity/slot, structure/phase, donor permission, Schema/species/ploidy, output space and fee, and commits one atomic transaction with idempotent receipts. Input consumption and product identities/quantities are conserved per operation, and invalid operations leave no partial results. No second transaction or recovery system was added.
- Base workbench: the in-game gene workbench entry now opens the new complete-gamete workbench with material/view selection, chromosome/locus copy selection, preview, execution confirmation, real viability prediction and localized failure reasons for skill, material type, missing locus/copy, chromosome structure, ploidy, species/donor permission and non-viable offspring. Research visibility is respected: Normal may offer content-free chromosome/copy blind selection when structure is hidden, Hard disables single-gene selection when alleles are hidden, and detailed viability reasons are Full-only. The old single-allele workbench code/view is retained only as historical/test code, not as the active in-game entry.
- Content, economy and compatibility: 46 official crops each receive a species-specific complete-gamete item and `gamete` role mapping; wild-reserved species are not expanded, and the carrier sprite sheet now has a third column. Full-gamete extraction uses the existing `ExtractionFee`; Lv8 single-gene operations use the existing `GeneEditingFee` plus one modification surcharge; existing profession discounts apply. No fees or extra material costs were invented for Lv5 chromosome operations, donor authorization or fusion (they consume only their explicit gamete inputs). Existing skill thresholds, 46 templates, ploidy ranges and configured values are unchanged.
- Representative deterministic simulations on the official asset: parsnip (which has no `Heat` template locus) received `Heat` through Lv5 chromosome deletion/insertion using an authorized melon donor, fused into a complete viable diploid seed, and that seed continued through the existing selfing reproduction rule. Lv8 inserted registered `Heat` into both gametes and fused a complete viable child; a one-sided `Heat` fusion is rejected. Strawberry (tetraploid, 4 chromosomes) and grape (triploid, 3 chromosomes) follow their own Schema/ploidy rules; because neither current Schema registers `Heat`, they cannot acquire it through the current engineering rules without a separately approved Schema/template/permission extension.
- Verification: Production Tests 1335 total (1329 passed, 6 failed); Base Tests 532 total (522 passed, 10 failed). Both failure sets exactly match the pre-change baselines. Core/Host Release rebuild has 0 warnings/0 errors; Base Release builds with 0 errors and its existing SpaceCore dependency-version warning groups. Real-game UI/input, physical inventory/gold/save/QuickSave, recovery and SpaceCore skill integration are not yet verified by this work; only deterministic automated simulations were added. New operations currently use the main player's backpack only and do not add gene-bank/chest input/output; new fees for chromosome operations or fusion remain unconfirmed.

### 简体中文

- 范围与状态：本阶段是 `feature/core-extraction-opencode` 上的未发布开发候选；发行候选仍为 `1.0.0-alpha.4`，公共 API 仍为 `0.3.0-alpha`。单人仍是唯一支持目标；多人/分屏写入与同步继续暂停，`RealRemoteWritesEnabled=false` 不变。本阶段未修改 master，未暂存、提交、推送、发布或查询 CI。
- Core 结构语义：染色体编辑按材料实际携带的染色体、位点、等位基因副本及相位判定完整性，不再要求 Schema 或模板的全部可选位点。删除染色体保留剩余副本的真实位置；稀疏位点编辑可引入目标原本缺失、Schema 已登记的位点；替换按真实副本位置读取供体等位基因。既有融合、发育、倍性与存活算法不变；工程中间材料可暂时稀疏，但正常后代必须同时通过存活与完整结构检查，缺失副本不会被自动补齐。
- Lv5 完整配子工程（已实现并有自动化模拟覆盖）：从成熟种子/收获物提取完整配子，查看/选择并持久保存配子，提取或删除染色体副本，授权供体配子并插入合法供体染色体片段，人工选择两枚完整配子融合为须通过真实结构与存活检查的种子。完整配子保留真实染色体、副本位置、等位基因、家系与权限，不简化为旧单等位基因载体。
- Lv8 单基因工程（编辑对象仅为配子）：提供单基因提取（只保留该基因片段）、单基因删除、单基因插入（可插入现有空缺副本或目标原本缺失但 Schema 已登记的位点）和按真实副本位置精准替换等位基因。新编辑不再直接修改种子/植株/收获物的完整个体基因型；旧 Host 单等位基因提取/直接编辑新请求返回 `host.engineering.legacy_entry_closed`。旧载体、材料、历史记录与已完成回执仍可读取/重放（旧请求指纹保持升级前形状），不会把旧材料伪造为完整配子。
- Host 权威与安全：新操作复用既有 Core 事务存储、联合库存事务执行器、恢复日志白名单、材料绑定和玩法策略。预览只读；执行时重新规划并校验技能门禁、材料类型/数量/槽位、结构/相位、供体权限、Schema/物种/倍性、输出空间与费用，提交单一原子事务并支持同请求幂等回执。每次操作的输入消耗与产物身份/数量守恒，非法操作不留下部分产物。未建立第二事务或恢复系统。
- Base 工作台：游戏内基因工程工作台入口改为新的完整配子工作台，支持材料/视图选择、染色体/位点副本选择、预览、执行确认、真实存活预测，以及技能不足、材料类型错误、位点/副本缺失、染色体结构不兼容、倍性不兼容、物种/供体权限不足、后代不可存活等中英文失败原因。遵循科研可见性：Normal 隐藏具体结构时只提供无内容的染色体编号/副本盲选，Hard 隐藏等位基因时禁用单基因选择，详细存活原因仅 Full 返回。旧单等位基因工作台代码/视图仅保留作测试与历史用途，不再是当前游戏入口。
- 内容、经济与兼容：46 种官方常规作物各新增一个物种专属完整配子物品和 `gamete` 角色映射，不扩展野生预留范围；承载物精灵图新增第三列。完整配子提取沿用既有 `ExtractionFee`，Lv8 单基因操作沿用既有 `GeneEditingFee`+单个修饰附加费，既有职业折扣生效。Lv5 染色体操作、供体授权与融合不新增费用或额外材料消耗（只消耗显式输入配子），未擅自制定新费用。既有技能阈值、46 种模板、倍性存活范围与配置数值不变。
- 正式资产代表性确定性模拟：初始模板无 `Heat` 的防风草通过 Lv5 删除 3 号染色体并以已授权甜瓜供体的染色体片段插入，引入 `Heat`，融合为结构完整、可存活且可育的二倍体种子，并经既有自交繁殖规则继续繁殖。Lv8 向双方配子插入 Schema 已登记的 `Heat` 后融合为完整可存活后代；仅单侧有 `Heat` 的融合被拒绝。草莓（四倍体、4 条染色体）与葡萄（三倍体、3 条染色体）按各自 Schema/倍性规则通过；两者当前 Schema 均未登记 `Heat`，故在不另行确认 Schema/模板/权限扩展前不能通过当前工程引入 `Heat`。
- 验证：Production Tests 共 1335 项（1329 通过、6 失败）；Base Tests 共 532 项（522 通过、10 失败）。两套失败集合与修改前基线完全相同。Core/Host Release 重建 0 警告/0 错误；Base Release 0 错误并保留既有 SpaceCore 依赖版本警告组。真实游戏 UI/输入、物理背包/金币/存档/QuickSave、恢复与 SpaceCore 技能接线尚未由本轮实机验证；新增自动化仅为确定性模拟。新操作当前只使用主玩家背包，未接入种质库/箱子输入输出；染色体操作/融合的新费用仍待确认。


## 1.0.0-alpha.4 — development candidate (2026-12-26)

### English

- Scope and compatibility: the public API remains `0.3.0-alpha`. Single-player is still the only supported target; multiplayer and split-screen writes and synchronization remain suspended. The 46 preconfigured vanilla crops and the default template for unmapped ordinary modded crops are unchanged; ordinary wild forage, seasonal wild seeds and mixed seeds remain unmanaged, and existing wild genetic bindings remain compatible.
- Hover summaries: hovering a genetically bound item (backpack, chests, hotbar and other vanilla-rendered item tooltips) or a field/potted crop now appends a concise read-only genetic summary without a key press. It shows the visible species, ploidy, generation, registered variety when permitted, and up to three main visible traits. Summaries now go through the final item tooltip renderer, fixing missing summaries in inventories and the hotbar. Original descriptions, the Shift/custom-key detail menu and visibility rules are unchanged.
- Unified binding by mapping: ordinary seeds with an explicit mapping, cultivated crop outputs and existing unbound plants are now registered through the same Host transaction path regardless of how they were acquired: fishing, loot, quests, mail, shops, third-party rewards, existing inventory or supported persistent vanilla chests. Existing valid bindings and normal planting/harvest transactions take priority. Wild/mixed seed items, unmapped species, ordinary byproducts and natural forage remain unmanaged.
- Supplemental harvest rewards: general extra items created by third-party harvest bonuses, including Level Up bonus crops, are observed within a committed harvest and bound through the existing Host inventory transaction. Same-species, same-output rewards inherit the parent when a committed harvest proves it; other mapped crops receive their species' default founder, without cross-species inheritance. The Level Up-specific compatibility patch is removed. Rewards that cannot be attributed, and ordinary byproducts, remain unmanaged.
- Mixed seeds: fixed placement of mixed seeds and Mixed Flower Seeds being rejected; vanilla ground and pot planting work again. Newly grown mixed-seed crops are marked as unmanaged so automatic founder registration skips them. Seasonal wild seeds are unchanged.
- Modded species names: auto-generated species for modded crops now fall back to the current-language display name of the corresponding game item instead of "Unknown species" when no translation exists. Explicit translations still take priority; only presentation changes.
- Shops: restored vanilla right-click cursor accumulation for eligible standard-gold seed purchases. Each click is still charged and deducted immediately by vanilla; binding is committed in one Host transaction when the held stack is put into the backpack (or the purchase is closed). Each genotype from the same gesture becomes a separate material: groups that fit use empty slots and overflow becomes bound ground drops, with recovery evidence covering the whole gesture. Default per-item shop mutation chances are restored: SeedShop 1/300, Joja 1/500, Traveler 1/4, other 1/400. Source resolution can optionally supply this chance via `HostFounderSourceResolution.ShopVariantChance` (default null); existing third-party resolvers are unaffected. Left-click and Shift bulk purchases keep the existing path.
- Delivery quests: ordinary item-delivery quests now commit the exact managed-item consumption through a Host `quest` transaction and suppress the vanilla duplicate reduction; vanilla dialogue, friendship and quest completion still run. If the Host refuses, the item is not consumed and fallback to gifting is blocked. This fixes a delivery/gifting error that could close the write gate and make QuickSave fail with "Save session unavailable". Special-order NPC delivery, special-order drop boxes and lost-item quests remain unsupported.
- Read/write separation: while saving, write-protected or awaiting recovery, a confirmed snapshot remains available for tooltips, the codex, gene bank and read-only breeding/engineering previews, while writes stay blocked. In single-player, a readable session now reports `Available` instead of `Frozen`; transient read-only validation failures no longer cause a permanent write freeze, and genuinely uncertain transactions remain protected.
- Recovery persistence: in clean single-player sessions, recovery logs and snapshots are kept in memory and flushed in the existing order only at Saving/QuickSave boundaries or when a transaction becomes uncertain; normal save confirmation cleans them up. Identity, quantity, compensation and marker verification are unchanged. Unsaved progress is not promised across process restarts.
- Save history reconciliation: loading an older complete save is no longer quarantined because a newer QuickSave left a completed journal. After complete checkpoint, inventory and entity verification, the older save opens and the newer log is archived as `.detached-*` without replay or rewriting saved genetic data. QuickSave recovery of completed unified-binding suffixes now also accepts fully verified unified-binding entries.
- Dangling-binding audit: at load and the start of each day, Host checks for dangling bindings. It first tries to reattach a uniquely proven existing active material using its committed receipt, without creating a new founder; ambiguity leaves the entity unbound. Only when every issue is a missing record on a supported entity does Host keep the original item, crop, quantity and binding text, recreate the Core record under current default rules and mark the repair; this does not claim to restore the original genotype.
- Shipping bin: managed items awaiting settlement in the shipping bin no longer block QuickSave. Nightly shipping settlement and validation are unchanged.
- Performance: the bulk planting and harvest hot paths now do less repeated work. Planting validation scans only the player inventory/cursor and the target tile or pot; crop fingerprints and Core checkpoint encodings are reused; harvest fingerprint caching persists across consecutive harvests; storage reads enumerate each location once. Full scans at load, daily rollover and save boundaries, transaction checks, rollback and recovery proofs are unchanged. No real-game timing comparison is claimed.
- Breeding commissions: daily board breeding commissions can now appear on festival days and festival eves when vanilla leaves the daily quest empty, using the same date-deterministic chance (default 15%) and existing template eligibility; non-festival vanilla empty days still get none. After loading, the ordinary commission that should have been generated for that day is restored once the world and Host are ready.
- Commission deadlines: ordinary commissions snapshot their deadline when accepted: seed commissions 2 days; harvest commissions default to 7 days; official templates use growth time + 2 days (parsnip 6, carrot 5, tulip 8, tomato 13, blueberry 15, pumpkin 15), configurable from 1 to 28 days. Vanilla still decrements, cancels, expires and completes the quest. Old records without the field fall back to 2 days for display and are not rewritten on load; special orders are unchanged.
- Verification: this is a development candidate; final build, packaging and real-game verification remain pending.

### 简体中文

- 范围与兼容：公共 API 版本保持 `0.3.0-alpha`。单人仍是唯一支持目标，多人与分屏写入及同步继续暂停。46 种原版预配置常规作物及未显式映射第三方常规作物的默认模板不变；普通野外采集、四季野种和混合种子保持原版未管理，已有野生遗传绑定继续兼容。
- 悬停摘要：悬停带遗传绑定的物品（背包、箱子、快捷栏及沿用原版物品提示的界面）或田间/花盆作物时，现在无需按键即追加只读遗传简要摘要，显示可见物种、倍性、世代、允许展示的登记品种及最多三项主要可见性状。摘要改由最终物品提示渲染入口写入，修复部分库存与快捷栏不显示摘要的问题；原物品描述、Shift/自定义键详情菜单和可见性规则不变。
- 按映射统一绑定：显式映射的普通种子、栽培作物产物与既有未绑定植株，不论来自钓鱼、战利品、任务、邮件、商店、第三方奖励，还是既有背包和受支持的持久原版箱子，均经同一 Host 事务路径登记。已有合法绑定及正常种植/收获事务优先；野种/混合种子物品、无映射物种、普通副产物和自然野外采集仍不受管理。
- 额外收获奖励：第三方收获加成创建的一般额外物品（包括 Level Up 的奖励作物）在已提交收获的调用范围内被识别，并经既有 Host 库存事务绑定。有已提交收获证明的同种同产物继承亲本；其他已映射作物使用所属物种的默认始祖，不跨物种继承。原先针对 Level Up 的专用补丁已移除；无法确认来源的奖励和普通副产物仍不受管理。
- 混合种子：修复混合种子与混合花种被拒绝放置的问题，原版地面与花盆种植恢复；新长出的混合作物会标记为不受管理，自动始祖登记会跳过。四季野种不变。
- 第三方物种名：没有专用翻译的自动生成第三方作物物种，在展示时回退为当前语言下对应游戏物品的显示名，不再显示“未知物种”；已有翻译仍最优先。仅影响展示。
- 商店：恢复安全子集内标准金币购买种子的原版右键游标累积。每次点击仍由原版即时扣款和扣库存，手持堆叠放入背包（或关闭购买）时才以单次 Host 事务提交绑定。同一手势的每个基因型各成一个材料：放得下的分组进入空槽，放不下的以带绑定的地面掉落交付，整个手势有恢复证据。恢复逐件商店变异的旧默认概率：SeedShop 1/300、Joja 1/500、旅行货车 1/4、其他 1/400；来源解析可通过可选的 `HostFounderSourceResolution.ShopVariantChance`（默认 null）提供该概率，既有第三方来源解析器不受影响。左键和 Shift 批量购买保持既有路径。
- 交付任务：普通物品交付任务现在先经 Host `quest` 事务提交受管物品的精确消耗，再抑制同一次原版重复扣料；原版对话、好感与任务完成流程仍继续执行。Host 拒绝时不扣物品并阻止回退到赠礼。这修复交付/送礼异常可能关闭写入门禁、导致 QuickSave 报 “Save session unavailable” 的问题。特别订单 NPC 交付、特别订单交付箱与失物任务仍未接入。
- 读/写分离：保存中、写保护或等待恢复期间，已确认快照仍可用于摘要、图鉴、种质库以及只读的育种和工程预览，写入保持关闭。单人可读会话现在发布 `Available` 而非 `Frozen`；只读校验的暂态异常不再导致永久写冻结，真正不确定的事务仍保留保护。
- 恢复持久化：单人干净会话的恢复日志和快照保留在内存，只在 Saving/QuickSave 保存边界或事务进入不确定状态时按既有顺序落盘，正常保存确认后清理。身份、数量、补偿和标记校验不变；未保存进度不承诺跨进程恢复。
- 存档历史核对：加载较早的完整存档时，不再因较新的 QuickSave 留下已完成日志而被隔离。只有完成检查点、库存与实体完整验证后，才打开旧存档并把较新日志归档为 `.detached-*`，不重放事务、不改写已保存遗传数据。QuickSave 对已完成的统一绑定尾链恢复也接受经过完整校验的统一绑定条目。
- 悬空绑定自检：读档后和每日开始时，Host 检查悬空绑定。优先按已提交回执唯一找回仍活跃的既有材料并只恢复绑定，不制造新始祖；存在歧义时保持未绑定。仅当全部异常都是受支持实体上的缺失记录时，才保持原物品、作物、数量与绑定原文，按当前默认规则补建 Core 记录并标记修复，不声称恢复原基因型。
- 出货箱：出货箱中等待结算的受管材料不再阻止 QuickSave；夜间出货结算和校验不变。
- 性能：减少大量种植和收获热路径上的重复工作。种植校验只扫描玩家背包/游标和目标地块/花盆；按对象复用作物指纹与 Core 检查点编码；连续收获复用作物指纹缓存；读取库存时每个地点只枚举一次。读档、每日和保存边界的全量扫描，以及事务校验、回滚和恢复证明不变；不宣称已有实机耗时对比。
- 育种委托：节日当天或节日前夕若原版每日委托为空，现在可用同一日期确定性概率（默认 15%）与既有模板资格生成普通公告栏育种委托；非节日的原版空日仍不生成。读档后，世界与 Host 就绪时会恢复当日本应生成的普通育种委托。
- 育种委托期限：普通委托接受时按快照设定期限：种子委托 2 天；收获物委托默认 7 天；官方模板按生长时间 + 2 天（防风草 6、胡萝卜 5、郁金香 8、番茄 13、蓝莓 15、南瓜 15），可配置 1–28 天；仍由原版递减、取消、过期和完成。旧记录缺该字段时仅显示回退 2 天，不在读档时改写；特别订单不变。
- 验证：本版为开发候选，最终构建、打包与实机验证仍待完成。

## 1.0.0-alpha.2 — development candidate (2026-12-20)

### English

- Current scope: 46 cultivated crop profiles; ordinary wild forage, seasonal wild and mixed seeds remain unmanaged. Existing genetic wild bindings are preserved.
- Single-player only; multiplayer and split-screen writes/synchronization remain suspended.
- Genetics experience settlement and daily practice summary are enabled. Technology route: Lv1 breeding, Lv5 basic engineering and first profession tier, Lv8 precision editing, Lv10 second profession tier.
- Nursery now starts a timed batch using the same game-day duration as selfing and crossing; collect experimental plants when ready.
- Default material inspection key changed to Left Shift, including both inventories in open chests; the original press-to-open trigger, eligibility filtering and visibility rules are retained, and existing saved key preferences are preserved. Left Shift is also a vanilla and field modifier key, so rebind inspection in GMCM or config.json if it conflicts with Shift shortcuts.
- Correct gameplay unlock registration and align nursery/hybridization preview and submission context. Engineering uses its own unlock registration.
- Defer ordinary seed founder registration until the fishing treasure menu closes, and retain pending registration across temporary transaction gates. Registered items still use the existing inventory and gene bank safety rules.
- Integrate DeLiXx QuickSave save/load events with Host checkpoint staging. Legacy quicksaves can recover the original founder genetics when the exact committed journal and loaded inventory prove the same material; incompatible or missing evidence remains protected. Real-game verification pending.
- Reconstruct all missing ordinary seed founder stacks together across the player's inventory and supported persistent vanilla chests on load when the joint recovery journal is clear and the complete checkpoint and inventory prove their same-save canonical IDs have no retained records or references. This includes old shop-offer fingerprints that cannot be re-derived from the item. Retain item bindings and quantities; initialize missing records under current default rules, not a claim of restoring the original genotype. QuickSave load also rechecks the final embedded checkpoint. Real-game verification pending.
- Prevent already intercepted NPC breeding commission delivery from falling back to vanilla item delivery or gifting if processing fails.
- Reject unverified material for recognized genetic special orders and defer rewards until escrow is confirmed empty.
- Improve Windows packaging path detection, validate the game/SMAPI and SpaceCore assemblies, and remember verified paths in a Git-ignored local configuration.
- Decouple local build paths and synchronize player and developer documentation. Affected projects compile in Release; packaging and real-game validation remain pending.

### 简体中文

- 正式范围收敛至 46 种常规作物；普通野外采集、四季野种及混合种保持原版未管理行为，保留已有野生遗传绑定。
- 单人运行；多人与分屏写入及同步继续暂停。
- 单人科研经验与每日实践汇总开启；Lv1 育种、Lv5 基础工程与一阶职业、Lv8 精准编辑、Lv10 二阶职业。
- 育苗与自交、杂交统一采用有耗时的育种批次；到期领取实验植株。
- 默认遗传详情键改为左 Shift，支持箱子两侧库存；沿用原检视键的按下触发、资格过滤与可见性规则，旧版已保存的自定义快捷键保持不变。左 Shift 同时是原版与田间操作修饰键，如与 Shift 组合操作冲突，可通过 GMCM 或 config.json 改键。
- 修正通用解锁注册范围，统一育苗和人工繁殖预览与提交上下文；工程独立注册。
- 钓鱼宝箱关闭后再登记普通种子的始祖身份，事务门禁临时关闭时保留待登记请求；已登记材料仍遵循既有原版箱子和种质库事务校验。
- 接入 DeLiXx QuickSave 存读档事件与 Host 检查点暂存；旧快速存档在已提交日志与实际库存精确证明同一始祖材料时恢复原始遗传记录，证据缺失或冲突时保留保护。待实机复验。
- 读档时一次性补登记背包与原版普通持久箱子（普通箱、大箱）内所有符合条件的普通种子孤儿始祖堆，避免箱子中其他孤儿绑定阻塞背包修复：仅在联合日志为空、完整检查点不存在旧材料/载体/回执/身份引用且同存档规范身份与实际库存唯一匹配时执行，覆盖旧商店报价指纹无法由当前物品反推的情况。保留原物品绑定与数量，按当前默认始祖规则重建缺失记录，不宣称原基因型恢复。QuickSave 完成加载时复核最终内嵌检查点。待实机复验。
- 修复 NPC 育种委托已接管交付在异常后可能回退到原版扣料或赠礼的问题。
- 已识别的遗传特别订单在资格无法验证时拒绝材料，托管列表未确认清空时暂停奖励与清理。
- 优化 Windows 打包路径识别与游戏/SMAPI、SpaceCore 程序集校验，交互式记忆经验证的路径（Git 忽略）。
- 解耦本地构建路径，更新玩家与开发者文档；受影响工程 Release 编译已通过，打包与实机验收仍待执行。

## 1.0.0-alpha.1 — historical candidate

- Initial single-player Alpha feature baseline; layered Core/Host/Base package, breeding, engineering, gene bank, codex, variety registration, evaluation and research progression; subsequent fixes and feedback are recorded in the technical documents and Git.
- 首版单人 Alpha 候选基线，Core/Host/Base 分层安装包及育种、工程、种质库、图鉴、登记、评价与科研成长；后续修复与反馈记录见技术文档和 Git。

## Historical records / 历史记录

The following entries describe their original development stage, not current gates or feature status.
下文为当时阶段记录，不代表当前门禁或功能状态。

## 未发布（0.3.0-alpha 开发线，2026-12-19）

### English

- Current development line (`0.3.0-alpha`): single-player is the only fully supported launch target. Multiplayer and split-screen are not supported in the first release; do not assume multiplayer safety has been verified. Existing multiplayer code and safety regression tests are retained and frozen; `RealRemoteWritesEnabled=false`, `RealExperienceSettlementEnabled=false`, and `DailyPracticeSummaryEnabled=false` remain unchanged.
- B8.4 content baseline (60 species, 52 named founder populations, 51 official shop/wild source mappings) is committed. B8.5 completes the remaining channel investigation, single-player launch scope freeze, and the genetic effect fulfillment checklist; yield bonus, regrowth speed, and market value multiplier are scheduled before the B10 feature freeze and are not implemented yet. All real-game/UI/balance verification remains pending.

### 简体中文

- 当前开发线（`0.3.0-alpha`）：首发唯一完整支持目标为单人游戏。首发暂不支持多人联机与分屏，请勿假定联机安全已经验证。既有联机代码与安全回归测试保留并冻结；`RealRemoteWritesEnabled=false`、`RealExperienceSettlementEnabled=false`、`DailyPracticeSummaryEnabled=false` 保持不变。
- B8.4 内容基线（60 物种、52 命名始祖群、51 条官方商店/野生来源映射）已提交。B8.5 完成剩余渠道调查、单人首发范围冻结与遗传效果兑现清单；产量加成、再生速度、市场售价列入 B10 功能冻结前交付计划，当前尚未实现。全部真实游戏/UI/平衡验收仍待后续完成。

## 0.8.2 · Gene Bank / 种质资源库

### English

- Search visible full genotypes or individual alleles, inspect genetic details by hovering over bank backpack slots, and store colored flowers without losing their color.
- Added the Gene Bank Terminal and F8 shortcut. F7 is the default Research Center shortcut.
- Browse inventory by crop and visible genotype, with optional family and generation grouping. Added search, quality filters, and quantities by quality on hover.
- Deposit and withdraw directly through the backpack grid. Added single-item and stack transfers, Shift-click transfers, and a Deposit All button for eligible items.
- Added All and Favorites views. Depositing in Favorites marks the new entry as a favorite. Press F over a stock row to manage favorites for individual entries.
- Withdrawals use empty slots first and preserve family and generation. When full, you can confirm irreversible mixing of compatible stacks. Declining leaves any undelivered items in the bank.
- Farmhands can now uproot eligible immature crops with host validation. If delivery is interrupted after uprooting, the seedling is held for the original requester and delivered when they have an empty slot.
- Remote bank transfers record backpack handoffs. The host can complete or cancel an interrupted transfer when the stored evidence matches. Unresolved transfers pause bank writes.
- Legacy inventory locks clear once the transfer journal has no unresolved entries.

### 简体中文

- 支持检索可见的完整基因型或单个等位基因。悬停资源库背包格可查看遗传详情，染色花朵存取会保留颜色。
- 新增种质资源库终端和 F8 快捷入口。科研中心默认按键为 F7。
- 按作物和可见基因型浏览库存，可选按家系和世代细分。新增搜索、品质筛选及悬停显示各品质数量。
- 在资源库界面使用背包格直接存取，支持单件、整叠、Shift 快速转移和一键存入全部合格材料。
- 新增「全部」和「收藏」视图。收藏视图内存入的条目自动收藏，悬停库存行按 F 可管理单条记录的收藏。
- 取出先占空格并保留家系和世代。满包时可确认混合兼容堆叠，混合不可逆。拒绝后未交付的物品留在库内。
- 客机可请求提取未成熟作物，由主机校验。原株已拔下但交接中断时，植株会保留给原请求者，背包有空格后可自动交付。
- 联机资源库记录背包交接证据。重连后，主机可在证据一致时补交或取消原事务。存在未决交接时暂停资源库写入。
- 无未决交接后，自动解除旧库存锁定标记。

## 0.8.1+hotfix.1 · 待实机验收 / Pending playtest

- 田间提示区分游戏本地化作物名和已登记品种。修正图鉴翻页，补齐未登记时的抗性说明。
- 配子按实际染色体与位点显示等位基因，统一工程和遗传术语。
- 手动合并允许混合来源继续接收同型物品，拆分保留混合标记。自动入包要求来源与模板状态一致。
- Plant tooltips distinguish localized crop names from registered varieties. Guide navigation respects page boundaries and resistance notes no longer require prior registration.
- Gametes show stored alleles by chromosome and locus. Editing terms distinguish chromosomes from alleles.
- Manual stacking now supports matching items of mixed origin. Splits retain mixed status. Automatic stacking requires matching origins and template status.

## 0.8.1 · 已发布 / Released

- 修正工作台背包预检、扣料后空位和合堆。繁殖未结籽时显示实际结果。
- 按住左 Shift 查看已种植母株，遵循难度与科研权限。
- 统一抗性名称，图鉴补充跨季门槛、连续缺水及速生互作。
- 自然繁殖可全局配置或按种子 ID 覆盖，双方都须允许异交。
- 自交、杂交可分页查看各位点、完整组合和性状分布，标明估算与剩余概率。
- 移栽的实验植株正常参与田间授粉，工作台维持受控繁殖。

### English

- Fixed inventory planning for spent materials and compatible stacks. Seedless attempts report their actual outcome.
- Hold Left Shift to inspect a planted mother's saved traits within difficulty and research limits.
- Localized resistance labels and explained seasonal thresholds, dry spells and growth synergy.
- Added global and per-seed field breeding modes. Crossing requires permission from both parents.
- Added paged locus, whole-genotype and trait forecasts for selfing and crossing, with estimates and omitted probability labeled.
- Transplanted experimental seedlings now participate in field pollination. Bench breeding stays controlled.

## 未发布 · 难度与配置

- 新增 Casual、Normal、Hard、Hardcore 和 Custom。新旧配置默认 Normal。支持 GMCM 选择，保存后重新读档。
- 新增 difficulty.json，支持分项覆盖信息权限、遗传风险、兼容性、成长与成本。正常模式默认直接查看基因型和倍性。
- 工作台、图鉴、家系及物品提示使用有效权限。新增性状概率提示与匿名工程选材。未提供完整的样本检测实验。
- 历史科研经验按原值保留，新增成果增量结算。记录已满足的操作门槛，切换难度保留成种时的倍性判定。
- 发布包加入预设文件，更新中文、英文资源及游玩指南。
