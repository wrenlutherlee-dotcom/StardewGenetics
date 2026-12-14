# Changelog / 更新日志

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

### English

- Plant tooltips distinguish localized crop names from registered varieties. Guide navigation respects page boundaries and resistance notes no longer require prior registration.
- Gametes show stored alleles by chromosome and locus. Editing terms distinguish chromosomes from alleles.
- Manual stacking now supports matching items of mixed origin. Splits retain mixed status. Automatic stacking requires matching origins and template status.

### 简体中文

- 田间提示区分游戏本地化作物名和已登记品种。修正图鉴翻页，补齐未登记时的抗性说明。
- 配子按实际染色体与位点显示等位基因，统一工程和遗传术语。
- 手动合并允许混合来源继续接收同型物品，拆分保留混合标记。自动入包要求来源与模板状态一致。

## 0.8.1 · 已发布 / Released

### English

- Fixed inventory planning for spent materials and compatible stacks. Seedless attempts report their actual outcome.
- Hold Left Shift to inspect a planted mother's saved traits within difficulty and research limits.
- Localized resistance labels and explained seasonal thresholds, dry spells and growth synergy.
- Added global and per-seed field breeding modes. Crossing requires permission from both parents.
- Added paged locus, whole-genotype and trait forecasts for selfing and crossing, with estimates and omitted probability labeled.
- Transplanted experimental seedlings now participate in field pollination. Bench breeding stays controlled.

### 简体中文


- 修正工作台背包预检、扣料后空位和合堆。繁殖未结籽时显示实际结果。
- 按住左 Shift 查看已种植母株，遵循难度与科研权限。
- 统一抗性名称，图鉴补充跨季门槛、连续缺水及速生互作。
- 自然繁殖可全局配置或按种子 ID 覆盖，双方都须允许异交。
- 自交、杂交可分页查看各位点、完整组合和性状分布，标明估算与剩余概率。
- 移栽的实验植株正常参与田间授粉，工作台维持受控繁殖。

## Unreleased · Difficulty & configuration / 未发布 · 难度与配置

### English

- Added Casual, Normal, Hard, Hardcore and Custom presets. Normal is the default for new and existing configurations. GMCM selection takes effect after reloading the save.
- Added difficulty.json overrides for information access, genetic risks, compatibility, progression and costs. Normal displays genotypes and ploidy by default.
- Workbenches, encyclopedia, lineage and item tooltips respect effective permissions. Added trait probability hints and anonymous engineering material selection. Full sample testing experiments are not yet available.
- Preserved historical research experience, with incremental rewards for new achievements. Recorded satisfied operation requirements; changing difficulty preserves the ploidy decision made when seeds were formed.
- Included preset files in the release package and updated English and Simplified Chinese resources and the player guide.

### 简体中文


- 新增 Casual、Normal、Hard、Hardcore 和 Custom。新旧配置默认 Normal。支持 GMCM 选择，保存后重新读档。
- 新增 difficulty.json，支持分项覆盖信息权限、遗传风险、兼容性、成长与成本。正常模式默认直接查看基因型和倍性。
- 工作台、图鉴、家系及物品提示使用有效权限。新增性状概率提示与匿名工程选材。未提供完整的样本检测实验。
- 历史科研经验按原值保留，新增成果增量结算。记录已满足的操作门槛，切换难度保留成种时的倍性判定。
- 发布包加入预设文件，更新中文、英文资源及游玩指南。
