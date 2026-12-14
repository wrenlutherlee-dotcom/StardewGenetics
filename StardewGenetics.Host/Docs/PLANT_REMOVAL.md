# Plant removal / 植株移除

## Current Host integration

The development Host now intercepts destructive HoeDirt.performToolAction(Tool,int,Vector2) paths for bound ordinary field crops:

- Heavy-hitter tools other than Hoe and MeleeWeapon, where vanilla destroys the crop.
- Null-tool damage removal, excluding damage 50 because vanilla only marks the Crop dead and leaves it in the soil.
- Scythe cleanup of a Crop already marked dead.

For a mapped, bound Crop, Host verifies the main player, current loaded location, exact HoeDirt/Crop references, seed mapping, binding and Core lifecycle record. It scans the same combined backpack/loaded-field-crop inventory used by planting, prepares PlantRemovalPreparation, and executes the Core lifecycle transition plus crop-slot removal through the recoverable joint transaction executor.

The physical mutation invokes vanilla HoeDirt.destroyCrop(bool) on the exact dirt/Crop. Partial failure attempts to restore the same Crop reference, paddy-water cache and neighbor state. The original tool-action body is suppressed after a successful transaction, so a Pickaxe cannot continue into vanilla's empty-HoeDirt removal branch. If a managed crop cannot be safely reconciled, the vanilla destructive action is blocked; uncertain transaction failures suspend Host writes. A second guard blocks direct vanilla destroyCrop calls unless they carry the exact in-transaction authorization. Vanilla Crop.harvest is also blocked for every bound Crop until the harvest/product transaction is implemented, preventing the game from generating output and then removing the plant outside Core. This intentionally means managed crops cannot currently be harvested, including regrowing crops.

Lifecycle states are retained, not deleted: confirmed death becomes core.dead, destruction becomes core.destroyed. Stable event identity includes save, material, canonical crop address, reason and host tick.

## Remaining boundary

This is a partial destruction path, not complete crop lifecycle support. Normal harvest and product inheritance are not yet integrated; bound-crop harvest is deliberately blocked until that transaction exists. Seasonal HoeDirt.dayUpdate attempts to call destroyCrop are blocked by the removal guard rather than committed as lifecycle transitions, so the crop remains present. Giant-crop conversion, garden pots, fruit trees, unloaded locations, farmhand actions and external mods that directly assign dirt.crop=null remain unsupported. A crop disappearing from an unloaded or incompletely scanned location is never treated as death. ConfirmedMissing remains a preparation-only path requiring authoritative prior binding and verified removal.

Final in-game acceptance is deferred to the project's comprehensive integration test; no separate manual in-game test phase is required. Build/CI checks do not establish SMAPI runtime behavior.

## 植株移除（中文）

### 当前 Host 接入

开发宿主现已拦截已绑定普通田间作物的破坏性 HoeDirt.performToolAction(Tool,int,Vector2) 路径：

- Hoe 和近战武器以外的重击工具，且原版逻辑会销毁 Crop。
- 空工具造成的伤害移除；排除伤害值 50，因为原版此时只会将 Crop 标记为死亡，仍保留在土壤中。
- 使用镰刀清理已经标记为死亡的 Crop。

对于具有明确映射和遗传绑定的 Crop，Host 会核验主机玩家、当前已加载地图、精确 HoeDirt/Crop 引用、种子映射、遗传绑定及 Core 生命周期记录。随后扫描与种植相同范围的背包/已加载田间作物联合库存，准备 PlantRemovalPreparation，并通过可恢复联合事务执行 Core 生命周期转换和作物槽移除。

实体变更通过反射调用精确土壤对象的原版 HoeDirt.destroyCrop(bool)。部分失败时尝试恢复同一 Crop 引用、稻田水缓存及邻接状态。事务成功后会抑制原版工具动作主体，避免镐子继续进入原版“空 HoeDirt 可被移除”的分支。受管理作物无法安全对账时会阻止原版破坏；事务结果不确定时冻结 Host 写入。 另有一道保护会阻止未携带精确事务授权的原版 destroyCrop 直接调用。收获/产物联合事务完成前，所有已绑定 Crop 的原版 Crop.harvest 也会被阻止，避免游戏先生成产物、再绕过 Core 移除植株。因此目前已绑定作物暂时不能收获，再生作物也包括在内。

生命周期记录不会删除：确认死亡转为 core.dead，破坏转为 core.destroyed。稳定事件身份包含存档、材料、规范作物地址、原因和宿主时间标记。

### 尚未覆盖的范围

这只是部分破坏路径，并非完整作物生命周期。普通收获及产物遗传继承尚未接入；在收获联合事务完成前，已绑定作物的收获会被主动阻止。季节更新中的 HoeDirt.dayUpdate 若尝试调用 destroyCrop，也会被移除保护拦截，而不是伪装成已提交的生命周期转换，因此作物会继续保留在地块中。巨型作物转换、花盆、果树、未加载地图、农场工人操作，以及其他模组直接赋值 dirt.crop=null 的路径仍不受支持。未加载或扫描不完整的地图中作物缺失，绝不会被当作死亡证据。ConfirmedMissing 仍只是准备阶段的能力，必须依赖权威的先前绑定和已验证的移除事实。

实机验收统一放在项目最终综合集成测试中，不再安排独立的实机测试阶段。构建和 CI 不能证明 SMAPI 实际运行行为。
