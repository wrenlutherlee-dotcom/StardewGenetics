# 内容注册与扩展

## 分层
Core 提供定义注册、校验和扩展数据契约；Host 负责 SMAPI 内容发现、可信所有者身份及游戏效果适配；Base 和 Extensions 实现玩法。果树及可种采集物当前仅要求扩展接口。

## 内容包
SMAPI manifest 使用独立 UniqueID，ContentPackFor.UniqueID 指向 StardewGenetics.Host，同目录放置 genetics.json。OwnerId 必须与 manifest UniqueID 一致，宿主独立提供可信身份。FormatVersion 为 1，Version 为数字 System.Version 字符串，Dependencies 为遗传包所有者 ID 而非任意 SMAPI 模组。

可选数组：Schemas、Species、Effects、Development、Reproduction、Mutations、Interactions、Traits、Dosage、Carriers、Recipes。JSON 属性名不区分大小写，枚举支持名称。依赖拓扑排序，按定义类别跨包注册。错误包含所有者、类别、索引及错误码。缺文件或无效包阻止启动；失败不返回部分注册候选运行时。

```json
{"FormatVersion":1,"OwnerId":"Author.Plants","Version":"1.0.0","Dependencies":[]}
```

现有 DTO 不等于冻结 JSON Schema。依赖版本范围、本地化资产、未知属性拒绝、跨包引用强制校验、嵌套异常校验、自定义代码注入及热重载须按源码核查，不默认承诺支持。

## 扩展存档
不透明字符串按所有者 ID 和键隔离，独立格式版本及乐观修订号。Core 的 ExtensionDataStore 负责键隔离、版本号与 expectedRevision 冲突检查及快照导出/恢复；它本身是内存数据结构，不负责调用者认证、载荷大小限制或磁盘原子写入。解释和迁移由扩展负责；不默认提供自动迁移回调。

若由宿主对外开放扩展数据读写，Host 必须负责所有者认证、授权、串行访问、载荷大小限制，并将快照纳入存档检查点及原子持久化。当前 IGeneticsHostApi 提供启动注册、只读 Query 及 A3.6 客机只读授权视图/刷新通知入口（不授予写入），尚未提供独立的 Host 扩展数据写入 API；不得把 Core 存储结构描述为已经完成游戏侧持久化集成。此契约不替代缺失遗传定义保护。

## 定义校验与缺失保护
校验物种与结构关联、染色体及位点 ID、等位基因成员和个体副本数；不完整或不均衡配子可表达。必需位点、存活、生殖资格及工程权限另行判定。缺省染色体副本数的名义倍性回退及 Strict/Compatible/Ignore 指纹策略须结合现行规则核查；兼容模式不等于语义等价或自动迁移。结构及初始模板指纹使用版本化规范 JSON 和 SHA-256，排除显示文本、保留副本顺序；完整语义指纹还须覆盖生殖、突变、性状、互作和存活规则。

缺失或变化定义、无效数据、错误存档 ID 时保留原始存档，完整恢复成功前不返回可写状态。恢复兼容定义后重试原文。Host 禁止覆盖受保护存档；不要求按物种选择性恢复。测试存档重新生成仅允许显式授权。

实现状态统一在 REQUIREMENTS.md 核查。

## 长期扩展边界
统一注册体系扩充基因、性状及物种库，不重复造轮子。Host 读取 SMAPI 最终资产（含 Content Patcher 修改结果），不自行解析其补丁格式；游戏资产与遗传定义分别注册。未来果树、普通树木、菌类、采集物、鱼类、动物、NPC 按实际生命周期适配，复用遗传与事务能力；鱼类可按实际需求支持野生始祖、个体材料及鱼塘繁育，不强制复用 Crop 生命周期，不预先承诺原版鱼塘计数与个体身份的映射方案。机器复用宿主输入输出事务；Base 玩法扩展见 BASE_DESIGN.md。第三方框架依赖及扩展分发策略见 ARCHITECTURE.md，不进入 Core。动态新物种须专项解决启动冻结、定义版本、资产、存档及联机，不得直接解除冻结。当前只核查必要契约，不提前建立通用机器、脚本或 UI 框架。
