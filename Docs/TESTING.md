# 测试与验收

## 自动化策略

使用 xUnit，优先独立 Core 生产测试。原有有效回归测试不得因重构或 CI 失败而弱化。独立测试不引入 Base 类；纯 Base 登记测试留在对应层，混合测试保留 Core 家系、快照、收获断言。验证生产程序集不含旧引擎类型，覆盖显示元数据独立性、无性规则、规则兼容与指纹。

当前工作流命令：

```powershell
dotnet test StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj -c Release -p:IncludeLegacyReference=false
dotnet build StardewGenetics.Host/StardewGenetics.Host.csproj -c Release -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false
```

旧实现依赖问题应迁移或隔离，不以删除有效测试掩盖。独立构建不等于发布验收。纯文档更新不需要测试；混合 PR 的 GitHub 路径过滤仍可能触发 Core Tests，须区分触发行为与测试必要性。

## 事务回归标准

- 库存拒绝、Core 提交拒绝、未知回执、协调器重建、重复提交。
- 竞争兑现仅一笔提交；错误指纹、回调拒绝、标记恢复、重复兑现、无效标记。
- 原位绑定保留 Item 引用及无关 ModData；后续槽位失败逆序补偿；冲突或补偿失败安全隔离。
- 执行门禁覆盖未知结果、提交异常、检查点不匹配、未确认日志、重入及会话不可用。
- 日志文件故障注入覆盖临时文件刷新、替换、删除及重开；未知证据不当作干净状态。
- 收获 Crop 恢复覆盖实体标记存在/缺失、未提交前态/部分态/目标态、已提交目标态、原始 ModData 变化，以及按实际写入顺序（FullyGrown 后 DayOfCurrentPhase）排除不可能的字段交叉组合。
- 多事务部分恢复按地块身份核对 Crop 历史边界：仅允许候选事务对应地块跨越候选边界，其他受影响地块必须仍能证明处于持久化边界。
- 多事务候选补偿覆盖库存槽逆向恢复后 Crop 补偿中断的重试；库存已全部恢复时必须生成空库存步骤并继续 Crop 补偿，重复执行已完成候选不得重复修改实体。
- 检查点、库存前后投影和槽位地址必须一致；丢弃未持久化尾项不得损坏已确认前缀。
- Saving/Saved 成功配对、暂存异常、缺失或迟到回调、重复回调、显式失败；仅成功配对解除保存门禁。

上述为测试覆盖方向，不是对当前每项测试结果的声明。内存替身、临时目录和确定性状态机不证明真实 SMAPI 保存、操作系统崩溃或所有文件系统持久性。恢复范围以最近有效存档及必要一致性为准，不扩展到任意理论异常组合。

## 综合实机验收

按 REQUIREMENTS.md 的 Core/Host 范围，验证种植、生长、成熟、突变、授粉、收获、多产量、花色、再生、移除、制种、蘑菇、花盆、镰刀、祝尼魔、容器、堆叠拆分、消耗、满包、存读档及多人主机权威。记录游戏/SMAPI 版本、DLL、配置和复现日志。验证保存失败及重新加载的一致性，不承诺恢复所有未保存进度。用户完成最终综合验收后方可冻结 Core/Host。

静态检查、已实现、已提交、构建通过、自动化通过、实机通过必须区分。需求状态只在 REQUIREMENTS.md 维护。
