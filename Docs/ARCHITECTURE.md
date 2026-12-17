# Stardew Genetics 架构

## 职责与依赖
Core 独立于游戏、SMAPI、Harmony、Host、Base。Runtime/GeneticsCore 组装权威契约服务。Host 依赖 Core，负责游戏生命周期、实体绑定、物理库存、存档、主机权威和游戏效果适配，不重复遗传算法。Base 通过公共契约实现工作台、科研、种质库、登记、界面、难度与平衡、委托。Extensions 通过受限注册和宿主契约扩展。0.8.x 冻结，旧引擎及 GeneticKernelAdapter 仅作参考或回归资产，不用于新生产集成。

## Core 模块
- Contracts、Definitions：身份、结构、染色体、位点及校验。
- Reproduction：IGeneticKernel、ContractGeneticKernel、ChromosomeSegregation、ReproductionPipeline、PollinationService；生殖、融合、授粉与发育。克隆复制遗传内容，不直接继承出生标记。
- Expression：突变、互作、剂量及性状聚合。
- Engineering：工程原子操作、承载物、资源配方。
- Lineage、History、Materials：亲本、世代、历史、批次身份及生命周期。
- Persistence、Operations、Transactions：CoreSaveState、快照、计算日志、兑现、版本化提交。
- Integration：库存计划、联合事务、恢复、宿主协议、客户端同步。
- Api：受限查询、注册、操作、资源及事件。内容及本地化分离稳定标识与展示文字。

## 运行流程
注册定义 → 冻结规则 → 创建或恢复存档 → 认证调用者 → 操作与材料授权 → 遗传计算及日志 → 准备兑现 → 验证真实库存 → 联合事务提交 → 发布事件。

仅可信宿主访问可变候选状态；串行写入、保存随机密钥和必要恢复证据。物理变更前核验实体与库存，失败逆序补偿，成功后复核投影并提交 Core。未知状态安全拒绝。保存恢复以最近有效存档为目标，不要求任意混合事务的无损前向恢复。Host 网络 RuntimeRevision 在规则冻结后纳入 `EffectiveRuleFingerprint` 规则组件（内容、Host/Core 代码、游戏版本信息保持）；未完成冻结或无有效指纹不得开放网络会话。Core 内容指纹与有效规则指纹共用规范化 JSON 递归写入，保持原排序、顺序、数值表示、哈希算法与前缀。花卉收获联合事务按权威收获事件、母株、周期、受精回执与候选材料校验主产物/合法子代角色与花色。Host 保存前置检查与检查点暂存共用统一失败冻结门禁。

## 游戏边界
Host 映射物种和物品，区分已绑定材料与未绑定始祖候选。原位登记保留对象属性；Crop 与 Item 通过权威身份绑定。种植避免原版重复扣料。收获计划保留每个输出独立材料身份、数量、品质及花色；同一母株体细胞遗传不等于同一材料 ID。实体写入、Crop 生命周期变更和补偿由 Host 负责。自然授粉的环境采集属于 Host，遗传兼容性和固定结果属于 Core。A4 同一 Host 联合事务承载花盆 Crop、祝尼魔屋产物、机器输入消耗与原版种子制造机无性克隆（Core `ClonalProductionPreparation` 仅接受已注册 Clonal 规则）；普通加工产出保持未绑定，机器/花盆/祝尼魔屋输出槽与容器销毁路径复用持久地址及 fail-closed 门禁。游戏入口支持范围以源码和 REQUIREMENTS.md 为准，不沿用旧单产量限制。

## 扩展及维护
优先复用 SMAPI、原版数据及 Content Patcher；声明式配置和有限扩展点优先，不建设通用脚本语言、UI 或机器计时框架。Core 不负责商店、天气、蜜蜂行为、NPC 喜好、科研成长。保留未知扩展数据与旧规则身份，禁止静默重置基因组。移除旧依赖前核查引用、共享本地化及有效回归测试。

### 第三方依赖与分发（2026-12-17 确认规划）
Core 不依赖游戏及第三方模组；Host 使用 SMAPI 及其提供的 Harmony，读取最终游戏资产而不强制依赖 Content Patcher。Base 计划使用 Content Patcher 内容包、StardewUI 界面及 SpaceCore 技能职业；GMCM 可选，Automate 与其他内容模组按需兼容。具体最低版本、API、分屏及联机适配待 B0/对应功能阶段核验，当前不引入依赖。UI 的布局、视图状态、业务命令与遗传/实体事务分离；Base 经公开 API 提交操作，不直接修改 Core 数据或物理库存。第三方类型不得进入 Core 契约。

开发分层、安装捆绑、扩展独立发布。首版计划在同一主安装包中分发 Core（随 Host 的程序集）、Host、Base 及必要的自研内容包；第三方模组由玩家独立安装，按实际接入声明必需或可选依赖。Host/Base 保持各自模组职责及显式依赖，不提前承诺具体打包目录；框架独立分发待 API 稳定及需求明确后评估。实际打包和程序集加载须在发布前验证。

旧版玩法源码及 Git 历史保留参考；旧版架构中的具体玩法实现不作为新 Core/Host 契约。Base 迁移前重新核查其有效需求。遗传规则见 GENETICS.md，扩展见 EXTENSIONS.md，联机见 MULTIPLAYER.md，验收见 TESTING.md，唯一需求状态见 REQUIREMENTS.md。

## 定稿边界（2026-12-15）
Core 物种无关，负责遗传材料生命周期、发育、生殖资格、突变、授粉兼容性及概率规则、配子、子代和家系。Host 负责实际实体种植、生长、成熟、收获、再生、死亡及移除，采集空间候选、蜂房、天气和隔离环境，调度并兑现 Core 结果。默认作物授粉范围九宫格含自身；地图扫描属 Host，遗传判定属 Core。必要定义与映射加载后，自然授粉及基础生命周期不依赖 Base。Base 提供人工授粉、实验植株、科研、机器玩法、种质库、品鉴、NPC 偏好、种子经济和品种登记。机器计算属 Core，物理事务属 Host，配方与解锁属 Base。Extensions 按需依赖各层公共 API。不同物种不强制共享 Crop 状态机。
