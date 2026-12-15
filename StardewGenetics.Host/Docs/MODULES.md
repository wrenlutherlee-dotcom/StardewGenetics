# Host 游戏集成

## 映射与身份
JSON Bindings 或可信启动注册 RegisterBinding 将 AdapterId、ObjectId、Role 映射到所有者 SpeciesId。stardew/item 使用限定物品 ID，seed 区分种子，plant 使用 Crop.netSeedIndex 原始值。种子与产物可对应同物种，重复键拒绝。已绑定但无映射阻止扫描；未绑定不等于可安全重建。
Item 与 Crop 的 StardewGenetics.Host/material 保存版本化 JSON 引用（Version、SaveId、MaterialId），不保存权威基因组。Core 生命周期决定遗传与数量。区分未绑定、损坏、跨档、缺失、非活动及数量/物种/类型不符；单次解析不能证明唯一性或所有权。

## 始祖及种植
初始群体抽取、家系及材料登记在隔离候选中进行；相同材料/节点/家系/数量请求复用记录，冲突拒绝。失败丢弃候选；原位绑定保留物品属性。种植单粒材料移动身份，多粒堆拆出一单位子材料。Host 验证主机权限、已加载地图、准确地块和 Crop 引用、种子 ID、plant 映射、完整 ModData 前态、无旧绑定及候选活动 Individual 数量一。
原版 HoeDirt.plant 创建 Crop 后绑定候选 ID，再精确扣一粒种子，复扫联合库存与投影一致才提交。Object.placementAction 接管路径抑制原版重复扣料。回滚仅在原 Crop/地块及无关 ModData 未变化时删除绑定或实体，否则进入恢复隔离。

## 实体观察及容器
InventoryContainers 按会话唯一容器 ID 注册提供器，统一扫描；提供器失败、越界或重复地址拒绝快照。SmapiItemContainer 适配有序物品列表，槽位索引是观察位置而非持久身份。串行注册及扫描，使用已验证库存版本。
发现器覆盖在线玩家、Game1.locations 对象、普通箱子列表和已占用机器产物槽的契约；特殊/共享箱子、嵌套地图、离线玩家、出货箱、掉落物、模组容器、花盆及实际事件接入范围须源码核查。指纹包括限定 ID、品质、排序 ModData，不代表全部专有字段或全局唯一性。
恢复证据须交叉核对物理占用、绑定和遗传快照：真实空槽且无绑定/观察才是空证据；占用且绑定与观察一致才是材料证据；占用未绑定或无法解析绝非空槽。提交时复核实体映射、数量及权限。

## 通用载体
CarrierDefinitionId 映射允许 SpeciesId 为空，定义须存在且属于注册者；Bindings 在 Carriers 后注册，纳入有效规则指纹。CarrierBindingValidation/CarrierService 校验类型、结构、容量，不限制物种。空载体也校验定义，不进入遗传批次快照但参与观察修订；装载载体解析权威绑定。观察不等于实体载体唯一身份或装卸授权。

## 后续迁移
本文件先收敛身份、映射、种植绑定及容器契约；其余成熟、授粉、收获、性状、转移、保存会话等专项文档仍须迁入。实现状态仅在 ../../Docs/REQUIREMENTS.md 核查，不以早期原型限制替代源码。事务恢复见 ../../Docs/PERSISTENCE.md，联机见 ../../Docs/MULTIPLAYER.md。
