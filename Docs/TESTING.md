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

## A3 多人联机测试矩阵

A3.1 的 `HostNetworkSessionTests` 在 Production Tests 中链接纯 Host 协议文件，覆盖完整握手、版本/存档/修订不匹配、未确认、伪造 Actor 与非法 ModID、未知操作与严格 JSON、租期及等待超时、保存门禁、重复请求、速率/队列/peer 容量、断连及重连、主机重载、过期连接与错误响应源。不引入游戏依赖或可写业务执行器；拒绝路径断言无遗传业务派发。保留全部既有测试；不能以这些测试模拟真实双机或确认游戏实体写入。

双机 A3.1 单独验收：双方加载同一存档及相同内容/二进制，核对主客端 SMAPI Trace 日志中相同探测 RequestId、仅协议 Accepted、无遗传业务/库存变化；测试错误版本/存档/运行时、未握手、断线重连、新主机会话、Saving/恢复阻塞、未安装 Mod 和不支持分屏。确认普通原版行为及原主机 A2 路径无回归，已绑定受管理客机操作仍拦截。实际命令和状态分别按本文件及 REQUIREMENTS.md。

A3.2 只读切片新增 `HostRemoteInventoryObservationTests`（16 个 Fact）并将生产观察模块链接到独立 Production Tests。覆盖两个远端库存身份隔离、实际观察槽位/引用及容量失败、重复材料/引用、错误数量/绑定/地址/指纹、Core/物理/视图独立修订、保存与重连失效；复用 A2 BatchJointPreparation/InventoryTransactionValidation/PhysicalInventoryGuard 验证拆分、部分合并候选和容量，以及 HostExactSlotTransfer 验证整批物理-only 转移、逆序补偿、后达客户端旧前态导致重复身份的风险模拟。网络测试涵盖认证观察、待处理重复、异操作冲突、过期与保存拒绝、严格回包及客机只读缓存失效。无实际远端写执行器、真实联机业务回执或恢复证据；上述为新增测试的场景，不表示自动化已通过，实际结果见 REQUIREMENTS.md。现有 585 项 A3.1 基线单独保留。

A3.3 协同事务新增 `HostRemoteTransactionTests`（20 个 Fact），将 `HostRemoteTransactionAuthorization`/`HostRemoteTransactionCoordinator` 生产源链接到独立 Production Tests，并复用 A2 的 BatchJointPreparation、InventoryScan、PhysicalInventoryGuard、InventoryTransactionValidation 与 InMemoryCoreTransactionStore。覆盖：合法 Host 授权及所属客机执行并一次提交（断言数量守恒、Core 回执与槽位终态）、非法发送者与非可信来源拒绝、非所属玩家库存操作拒绝、执行前状态漂移报告且不盲目执行、重复授权不重复执行、重复结果不重复提交、非法材料身份/数量拒绝签发与伪造证据隔离、客机执行成功但 Host 尚未验证的中间态（Executed 与 Committed 分离）、执行结果丢失经独立观察恢复且不重新执行、断线与观察不可用禁止盲目重试、待确认事务周期只读复核、租期到期不重试、真实远端写入门禁关闭（无执行器只报告未执行且库存不变）及 authorization/execution 严格编解码拒绝伪造。定向审查修复新增回归：执行证据缺失时旧前态观察在同步宽限内保持待确认、超宽限才安全拒绝；前态物理指纹替换不被当作前态未变；同一物理绑定出现在多个槽位时观察无效且不裁决；保存/会话门禁关闭期间拒绝签发与 Core 提交、恢复后复核提交；ledger 仅未完成事务占用 64 条容量、终态记录裁剪后已提交事务经 Core 回执仍幂等、已拒绝重放保持拒绝；待确认周期复核按最小间隔节流不重复观察。以上为受控内存替身与纯逻辑验证，不代表真实 SMAPI 双机、远端 NetFields 收敛或业务闭环；实际结果见 REQUIREMENTS.md。

下一次双机可用时先对照真实 Farmer.Items / NetFields 版本，确认两端背包视图、主机是否实际广播该远端 Farmer root、服务器收到后达客机 delta 的处理、保存重载及断线；未证明完整权威回传不允许真实写入。即使只读观察通过也不能认作业务验收。

既有 `MultiplayerProtocolTests` 和 `ClientSynchronizationTests` 已纳入 Production Tests；已有验证限纯协议门禁、回执去重和缓存差量；新增 A3.1 测试与后续业务验收分别记录。保留这些回归，并复用 AuthoritativeMaterialAuthorizationTests、CoreTransactionTests、JointInventoryRecoveryTests、InventoryRevisionTrackerTests、HostSaveSession/HostSaveLifecycle 和 HostTransactionFaultInjection 等现有测试。下列为新增测试/验收要求，不代表已通过。

| 层次 | 场景与验收 |
|---|---|
| 与游戏无关的协议/协调器测试 | 可信 sender/ModID、host-only 响应、白名单、会话/连接代际、错误存档/规则、未握手、畸形/超长/限流、过期请求、队列失效；无效测试均断言实体执行次数为零。相同请求及异载荷复用 ID、同 ID 不同玩家隔离、并发队列、缓存淘汰后旧请求仍拒绝。 |
| Host 与 Core 事务模拟 | 请求与实际 ID/指纹关联、Core 有回执但 Host 完成/门禁失败、拒绝/补偿/不确定、先提交后丢失响应、已消耗材料的成功重放、整批物理-only 无 Core 修订变化仍幂等；断言源/目标身份、实际数量、输出、Core 回执和物理结果，不仅断言状态码。 |
| 物理库存及权限替身 | 两个玩家同材料/同槽/同箱竞争、同前态不同请求、伪造玩家/材料/数量/目标地址、卡住 mutex、锁释放/切图导致前态改变、容量不足、普通物品被误作空槽、重复材料、离线/不可观察玩家、共享列表去重及独立钱包地址；重用原有精确槽位/补偿回归。 |
| 同步与生命周期测试 | 过滤不授权资源；权限/物理变化但 Core 修订不变时刷新，错误/旧/乱序差量、快照分片不完整、超时和重连完整替换；连接前/SaveLoaded 期间、Saving、恢复隔离、主机重载及返回标题时禁止新事务；排队未开始断开不改状态，已开始断开完成或隔离，明确最近有效存档边界。 |
| 真实 Host 构建 | 使用本文件 Release 命令验证 SMAPI 事件、消息 DTO 反序列化、Harmony 路径、远端 Farmer/NetFields、mutex 及游戏 API。纯逻辑测试可链接无游戏依赖的协调器源文件，不以模拟网络代替实机。 |
| 专项双机/必要分屏实机 | 安装匹配版本，记录主/客机日志、存档、请求/事务 ID、前后 Core/物理数量；先验证主机对远端实物库存读取/写入及原版回传不会覆盖权威结果；按阶段演练背包、田间、箱子、商店/回购、独立/共享钱包出货、消耗、竞争与断连；重发、漏回执、过期请求、异常重连、权限变化、Saving/Saved 及重载，核对两端视图、真实库存、持久证据及无重复副作用。另测无 Mod/版本不兼容及降级拒绝，不能将连得上等同安全。 |

每一新增业务先证明必要的实际物理写入、原版拦截、权限、重放及保存依据，再启用；运行环境不具备时标记实机待验收，不降级绕过或伪造成功。A3 不新增跨存档网络日志/未保存进度恢复；既有 A2 验收和其他冻结门禁继续有效。

## 综合实机验收

按 REQUIREMENTS.md 的 Core/Host 范围，验证种植、生长、成熟、突变、授粉、收获、多产量、花色、再生、移除、制种、蘑菇、花盆、镰刀、祝尼魔、容器、堆叠拆分、消耗、满包、存读档及多人主机权威。记录游戏/SMAPI 版本、DLL、配置和复现日志。验证保存失败及重新加载的一致性，不承诺恢复所有未保存进度。用户完成最终综合验收后方可冻结 Core/Host。

静态检查、已实现、已提交、构建通过、自动化通过、实机通过必须区分。需求状态只在 REQUIREMENTS.md 维护。
