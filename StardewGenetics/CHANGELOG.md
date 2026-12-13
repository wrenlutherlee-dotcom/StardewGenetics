# 更新日志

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
