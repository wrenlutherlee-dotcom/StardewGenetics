# 更新日志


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
