# 测试与验收

## 自动化策略

使用 xUnit，优先独立 Core 生产测试。原有有效回归测试不得因重构或 CI 失败而弱化。Core/Host 测试不依赖 Base，也不为 Base 玩法建立强制依赖；Base 工程维护自己的独立测试（`StardewGenetics.Base/Tests`，以纯逻辑/文件静态校验覆盖 Base 运行基础，不引入旧引擎与游戏模拟框架），Core/Host 公共 API/扩展调用方验证不引入 Base 类。验证生产程序集不含旧引擎类型，覆盖显示元数据独立性、无性规则、规则兼容与指纹。

**当前状态（2026-12-19，B8.5 文档/规划完成；B8.4 已提交）：** 最新自动化基线 Production Tests **1185/1185**、Base Tests **404/404**（0 失败/0 跳过；3 个既有测试工程警告保留），Core/Host Release Rebuild 0 警告/0 错误、Base/Solution Release Rebuild 2 个既有 SpaceCore MSB3277 警告/0 错误、C: 隔离打包与 `git diff --check` 通过，详见文末 B8.4/B8.5 小节。B8.5 仅文档/规划（剩余渠道收敛调查、多人联机开发冻结、遗传效果兑现清单与 B10 功能冻结前首发必需三项产量/再生/市场售价交付计划；未新增生产代码/映射/Hook/测试，未实机）；首发唯一完整支持单人游戏，多人联机/分屏暂不支持并开发冻结，不纳入 B10/首发验收；B7.3-B/C 继续暂缓，B9 已批准范围不变。下方按阶段排列的历史记录保留当时验证基线与未验证说明，不代表当前状态。

当前工作流命令：

```powershell
dotnet test StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj -c Release -p:IncludeLegacyReference=false
dotnet build StardewGenetics.Host/StardewGenetics.Host.csproj -c Release -t:Rebuild -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false
dotnet test StardewGenetics.Base/Tests/StardewGenetics.Base.Tests.csproj -c Release -p:IncludeLegacyReference=false
dotnet build StardewGenetics.Base/StardewGenetics.Base.csproj -c Release -t:Rebuild -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false
dotnet build StardewGenetics.sln -c Release -t:Rebuild -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false
```

旧实现依赖问题应迁移或隔离，不以删除有效测试掩盖。独立构建不等于发布验收。纯文档更新不需要测试；混合 PR 的 GitHub 路径过滤仍可能触发 Core Tests，须区分触发行为与测试必要性。B5.1-R2 起 Base 构建/打包需要本地可用的 SpaceCore 1.28.4+：默认读取 `GamePath\Mods\SpaceCore`，也可通过 `-p:SpaceCorePath=<本地目录>`（或同名环境变量）配置，不提交机器绝对路径或第三方 DLL；缺失时 `ValidateSpaceCoreReference` 明确报错。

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
- Saving/Saved 成功配对、暂存异常、缺失或迟到回调、重复回调、显式失败；仅成功配对解除保存门禁。SMAPI Saving 不能取消原版保存，保存开始存在未收敛远端事务时仅挂起并冻结 Host 会话直到重载，不通过抛异常伪称阻止保存。

上述为测试覆盖方向，不是对当前每项测试结果的声明。内存替身、临时目录和确定性状态机不证明真实 SMAPI 保存、操作系统崩溃或所有文件系统持久性。恢复范围以最近有效存档及必要一致性为准，不扩展到任意理论异常组合。

## A3 多人联机测试矩阵

A3.1 的 `HostNetworkSessionTests` 在 Production Tests 中链接纯 Host 协议文件，覆盖完整握手、版本/存档/修订不匹配、未确认、伪造 Actor 与非法 ModID、未知操作与严格 JSON、租期及等待超时、保存门禁、重复请求、速率/队列/peer 容量、断连及重连、主机重载、过期连接与错误响应源。不引入游戏依赖或可写业务执行器；拒绝路径断言无遗传业务派发。保留全部既有测试；不能以这些测试模拟真实双机或确认游戏实体写入。

双机 A3.1 单独验收：双方加载同一存档及相同内容/二进制，核对主客端 SMAPI Trace 日志中相同探测 RequestId、仅协议 Accepted、无遗传业务/库存变化；测试错误版本/存档/运行时、未握手、断线重连、新主机会话、Saving/恢复阻塞、未安装 Mod 和不支持分屏。确认普通原版行为及原主机 A2 路径无回归，已绑定受管理客机操作仍拦截。实际命令和状态分别按本文件及 REQUIREMENTS.md。

A3.2 只读切片新增 `HostRemoteInventoryObservationTests`（16 个 Fact）并将生产观察模块链接到独立 Production Tests。覆盖两个远端库存身份隔离、实际观察槽位/引用及容量失败、重复材料/引用、错误数量/绑定/地址/指纹、Core/物理/视图独立修订、保存与重连失效；复用 A2 BatchJointPreparation/InventoryTransactionValidation/PhysicalInventoryGuard 验证拆分、部分合并候选和容量，以及 HostExactSlotTransfer 验证整批物理-only 转移、逆序补偿、后达客户端旧前态导致重复身份的风险模拟。网络测试涵盖认证观察、待处理重复、异操作冲突、过期与保存拒绝、严格回包及客机只读缓存失效。无实际远端写执行器、真实联机业务回执或恢复证据；上述为新增测试的场景，不表示自动化已通过，实际结果见 REQUIREMENTS.md。现有 585 项 A3.1 基线单独保留。

A3.3 协同事务新增 `HostRemoteTransactionTests`，将 `HostRemoteTransactionAuthorization`/`HostRemoteTransactionCoordinator`/`HostRemoteSplitExecution`/`HostRemoteSplitService` 等生产纯逻辑源链接到独立 Production Tests，并复用 A2 的 BatchJointPreparation、InventoryScan、PhysicalInventoryGuard、InventoryTransactionValidation、HostSlotMutationBatch 与 InMemoryCoreTransactionStore。A3.3-A 原有 20 个 Fact 保留：合法 Host 授权及所属客机执行并一次提交、非法发送者/非可信来源/非所属玩家拒绝、前态漂移、重复授权/结果、非法材料身份与数量、执行与验证前中间态、结果丢失经独立观察恢复、断线/观察不可用不盲目重试、周期只读复核、租期到期、写入门禁关闭、严格编解码、前态物理指纹替换与重复绑定观察无效、保存门禁及终态裁剪回执幂等/拒绝重放、复核节流。A3.3-B 新增 19 个 Fact（共 39 个），覆盖：固定宽限移除后证据缺失且仅前态始终待确认、超时后迟到物理同步经观察提交且不重新执行；冲突证据/不确定证据隔离且不提交；已拒绝终态收到迟到"已执行"证据升级隔离、已提交终态不被迟到消息或后续物理漂移重开/重复提交；Core 修订漂移使已准备候选隔离、Core 提交失败/异常隔离且不重试执行；已拒绝记录裁剪后重放拒绝且禁止重新签发、已提交记录裁剪后旧候选不能重新授权；非所属玩家伪造 Core 回执查询被拒绝且不泄露结果；重连客户端复用已执行报告不重复执行；保存挂起将授权/已执行事务转为待确认并由 `HostSaveSession` 外部门禁阻止本地/自动事务（在途事务保存边界在 R1 中改为挂起并冻结会话直到重载，不伪称取消原版保存）；`inventory.split` 严格请求编解码与伪造/状态错配拒绝；Host 拆分服务生成候选与 Host 派生的输出材料身份、前态/目标占用/竞争请求拒绝；完整网络链请求→授权→执行→裁决→断线重连结果查询；受控纯逻辑执行器合法拆分与数量守恒、原版属性/非遗传 ModData 继承、Host 新身份绑定、目标占用/前态不一致/非所属/非规范授权拒绝、首次写入失败逆序补偿为未执行、补偿无法证明时进入不确定状态。以上为受控内存替身与纯逻辑验证，不代表真实 SMAPI 双机、远端 NetFields 收敛、真实 Farmer.Inventory 写入或保存持久化闭环；实际结果见 REQUIREMENTS.md。

A3.3-B 最终定向修复新增 7 个 Fact（`HostRemoteTransactionTests` 69 → 76 用例，Production Tests 670 → 677 全部通过，0 失败、0 跳过），经实际 `HostNetworkClient`/`HostNetworkSession`/`HostRemoteSplitService`/协调器链路覆盖：首次申请因目标槽占用拒绝后槽位变空闲，历史查询仍拒绝且不创建候选/授权；未抵达 Host 的请求查询未命中不观察不建候选；断线重连后查询既有 Pending/Committed/Rejected/Quarantined 状态且不生成新候选；在途事务关闭本地业务门禁时所属客机仍可查询；保存冻结与隔离冻结下合法查询不恢复授权及 Core 提交；同 RequestId 不同内容摘要查询拒绝；非所属玩家、未知事务、伪造 Actor 查询不能读取或获得授权。`query` 封包经严格线格式解码校验，与申请语义在传输层与业务入口均有可核验区别。

A3.3-B-R2 新增 16 个 Fact/Theory 方法（17 个用例；`HostRemoteTransactionTests` 52 → 69 用例，Production Tests 653 → 670 全部通过，0 失败、0 跳过），通过 `HostNetworkSession` 与 `HostRemoteTransactionCoordinator` 实际协作覆盖：在途远端事务下本地事务门禁关闭但所属客机执行证据仍到达并在会话允许时提交既有候选、同期新远端/本地事务被拒绝；保存冻结后仅收集/挂起证据不授权不提交；NotExecuted 后不同 Uncertain 经网络隔离且重复幂等；不同有效证据经网络进入协调器隔离一次；租期过期后合法重新认证重传 Uncertain 不重新执行；重连自动重传已执行证据并提交但不重复物理执行；旧连接/旧 Host 会话授权与缓存不迁移执行权；过期非法 Applied 证据隔离不提交；拆分请求缓存授权不覆盖最新 Pending/Rejected 裁决；未知事务与非所属玩家伪造证据不触发无关隔离；已拒绝墓碑裁剪后迟到 Applied/Uncertain 幂等升级隔离并进入保存边界；主客机双向时钟偏移握手与执行、客机本地窗口到期、延迟/重复/旧连接授权拒绝、Host 租期不被时钟偏移延长。以上仍为纯逻辑/内存替身验证，不证明真实 SMAPI 双机、跨进程真实网络时序或保存持久化。

A3.3-B-R1 新增 13 个 Fact（`HostRemoteTransactionTests` 39 → 52，Production Tests 640 → 653 全部通过，0 失败、0 跳过），覆盖：规范拆分请求字段级 SHA-256 摘要与非规范编码拒绝；同一 RequestId 相同/不同数量、来源槽、目标槽、绑定、指纹与非所属玩家拒绝；断线重连清空连接级去重缓存后异载荷拒绝；已拒绝/已提交终态裁剪后保留摘要墓碑且不重发；Host 从真实来源生成稳定属性约束、品质/类型/非遗传 ModData 篡改拒绝、客机报告与 Host 独立观察不一致/属性不可读/指纹缺失或非法不提交；保存边界挂起保留证据并冻结会话直到重载且 `Saved` 不解除；租期内/外 Uncertain 均隔离且重复/乱序证据幂等、隔离后 Applied/NotExecuted 不覆盖也不提交；过期保留执行失败证据并可经观察确认拒绝。以上仍为纯逻辑/内存替身验证，不证明真实 SMAPI 双机、保存取消（不存在该接口）或保存持久化。

A3.4 普通田间生命周期新增 `HostRemoteFieldTransactionTests` 36 项（Production Tests 713/713 通过、0 失败、0 跳过，保留原 677 项），将 `HostRemoteFieldProtocol`/`HostRemoteFieldWorld`/`HostRemoteFieldService`/`HostRemoteFieldExecution` 与 `HostRemoteTransactionCoordinator.Field` 等纯生产逻辑链接到独立 Production Tests，并以内存 Guest 库存/田间世界驱动模拟真实入口与证据链；不引入游戏依赖。覆盖：明确映射始祖登记一次、未知/非种子/已绑定拒绝、槽位替换；单粒身份转移与多粒拆出新植株、非空/失效地块/错误位置、同地块竞争、Host 实体失败不扣种、Guest 扣种后 Host 校验失败隔离、实体创建后 Core 提交失败隔离；Grab 首件背包交付、满包拒绝、普通/强制镰刀地面交付、多产量、再生周期唯一兑现、花色与多输出地面颜色、已形成授粉子代、普通未绑定副产物、同周期竞争、物理失败与补偿不可证明隔离；工具破坏与枯死移除区分、地面全量拾取保持身份且不造 Core 事务、满包/同掉落竞争、明确销毁要求真实观察且未知缺失不销毁；请求/授权/查询严格编解码与摘要/摘要篡改/非所属玩家拒绝、重复请求/冲突、过期/断线仅读复核、Uncertain 过期仍隔离、保存 Suspended 待确认与 Host 会话冻结、Core 修订漂移隔离、字段网络链授权→执行→提交→查询、断线重连证据重传不重执行、写入门禁关闭无执行器时仅报告未执行且无物理写入。上述仍为纯逻辑/内存替身，不证明真实 SMAPI 双机、远端 NetFields、Host 权威田间实体同步或真实存档持久化；`RealRemoteWritesEnabled=false` 保持关闭。A3.3-C 实机验收经用户确认暂缓，不阻塞其他可独立验证的软件开发，真实双机/保存持久化门禁保留。

A3.4-R1 提交后定向审查（软件层已执行）：`HostRemoteFieldTransactionTests` 新增 2 个 Fact（713 → 715，合计并随 A3.5/A3.5-R1 至 754 全部通过），覆盖授权前 Host 实体变更返回 `RecoveryRequired` 后隔离条目进入既有字段账本、历史查询/重复请求不重签授权或建候选、`HasUnresolvedTransaction` 与 Host 保存冻结、重复及迟到 NotExecuted/Uncertain 证据幂等隔离且不重复触发门禁、Core 修订不推进。原有 36 项 A3.4 测试保留。地面拾取仍须在真实双端验证 Debris 更新先于/晚于授权的两种时序及实体消失后的安全裁决，见 MULTIPLAYER.md；本轮未凭推测修改原版掉落同步，不得以独立内存 Guest/Host 替身测试代替该同步证据。

A3.5 容器/商店/出货/消耗软件实现新增 `HostRemoteStorageTransactionTests` 29 项（首轮 Production Tests 744/744 通过、0 失败、0 跳过，保留原 713 项并新增 2 项 A3.4-R1 与 29 项 A3.5），将 `HostRemoteManagedAuthorization`/`HostRemoteStorageProtocol`/`HostRemoteStorageWorld`/`HostRemoteStorageExecution`/`HostRemoteStorageService` 与共享协调器字段账本链接到独立 Production Tests，并以内存 Guest 库存、容器/商店/出货/钱包与 Host 驱动替身验证：所属客机背包↔普通/大箱子整批移动保留身份且不造 Core 事务、部分拆分与显式合并数量/身份守恒、满包与目标占用拒绝、非所属玩家/非法容器/锁未持有/位置不符拒绝、请求指纹与客机前态漂移、同容器并发只允许一笔、重复请求/不同载荷重放/历史查询与 query 封包、商店临时回购/次日转售库存买卖与权威报价、余额不足拒绝、重复金额结算不重复扣款/发货、主出货箱最后一件最后完整堆叠撤回与夜间结算置换载荷、迷你出货箱共享/独立钱包列表区分、菜单关闭临时回购退出与重复调用无副作用、食用/普通 NPC 赠礼副作用只兑现一次且需合法目标、整批/部分地面丢弃保持材料 `core.active` 且不终止、整堆明确销毁 `core.destroyed`、NotExecuted 回滚宿主库存/钱包、Uncertain/冲突/迟到证据隔离并参与保存冻结、Core 提交失败不盲目回滚/重试、过期与断线经只读观察提交不重执行、阻塞式生产世界拒绝且无副作用。以上仍为纯逻辑/内存替身验证，不证明真实 SMAPI 双机、原版互斥锁/菜单/钱包/经济与食用赠礼副作用、远端游标可观察性或真实存档持久化；生产容器/商店/出货/消耗适配以 `BlockedRemoteStorageWorld` 拒绝新请求、客机执行委托为 null，`RealRemoteWritesEnabled=false` 保持关闭；真实双机与保存重载门禁保留。

A3.5-R1 定向修复新增 10 项回归（Production Tests 最终 754/754 通过、0 失败、0 跳过；`HostRemoteFieldTransactionTests` 39 项、`HostRemoteStorageTransactionTests` 38 项）：R1.1 覆盖字段与存储服务直接处理外层 Operation 与 payload 内部 Operation 不一致的 request/query 均返回 Rejected 且不产生 Core 修订、物理/经济变更、账本条目或未收敛事务，以及网络会话层不一致封包返回 InvalidRequest 且不入队/不观察；R1.2 直接断言玩家 `Valid()`/`ValidPlayer()` 保持 48 槽上限、容器 `ValidContainer(capacity)` 按 70/128/129 与高索引 60 槽边界校验，覆盖 70 槽容器高索引空槽整批转移/部分拆分/显式合并与越界槽/超大容量拒绝，并验证 128 槽满容量下 Host-only 出货结算与临时回购退出循环全部处理并正确终止（生产逻辑循环上限修复）；R1.3 重写测试 `FakeDriver` 独立保存前态字段与引用快照并逐项验证补偿，覆盖已占用容器槽合并后客机 NotExecuted 恢复原引用/绑定/数量/指纹/稳定属性、部分容器取出后 NotExecuted 恢复容器数量/身份、部分商品购买 NotExecuted 恢复库存与钱包、补偿失败（FailRollback）进入 Quarantined 而非 Rejected、Host 变更中途异常进入既有字段账本隔离（含部分购买扣款前异常）且不虚报拒绝。以上仍为纯逻辑/内存替身验证；真实 SMAPI 双机、原版互斥锁/菜单/钱包/副作用、远端游标与保存持久化仍待实机验收，`RealRemoteWritesEnabled=false` 保持关闭。

A3.6 授权视图同步、生命周期与验收整理新增 17 项定向回归（Production Tests 最终 771/771 通过、0 失败、0 跳过；保留原 754 项）：`HostRemoteInventoryObservationTests` 9 项覆盖纯物理移槽不推进 Core 修订但推进物理/视图修订并生成增改删差量、客户端主动刷新差量、乱序/错误基础修订清空缓存并有界完整快照恢复、旧快照/错误存档/会话拒绝、观察失败不授权、视图过期与只读通知/刷新入口、旧会话 `SessionMismatch` 清缓存重认证、最大 48 槽/14000 字节视图容量与差量严格编解码、离线/未观察玩家不视为空及主出货箱持有者/迷你箱地址边界；`HostRemoteTransactionTests` 5 项覆盖客机/Host 跨业务 RequestId 复用拒绝、Split 结果 Operation 不匹配与迟到状态不覆盖终态（Rejected→Quarantined 允许）、终态事务触发只读视图推送、保存挂起清理排队业务请求不签发授权、14 条未确认证据按速率窗口重传不丢失；字段 2 项与存储 1 项覆盖结果 Operation/迟到状态终态保护及字段请求缓存容量耗尽安全拒绝且保留可查询证据。Host Release Rebuild 25 个既有警告/0 错误；`RealRemoteWritesEnabled=false`，上述仍为纯逻辑/内存替身验证，不证明真实双机/保存持久化。

A3.6-R1 最终定向修复新增 7 项回归（Production Tests 最终 778/778 通过、0 失败、0 跳过；保留原 771 项）：`HostRemoteInventoryObservationTests` 5 项覆盖 `ViewChanged` 订阅者在快照/差量通知内立即调用 `HasUsableView` 与读取视图仍有效（通知前缓存/视图/修订/有效期/刷新状态已提交）、差量失败与观察失败后缓存失效仍保留同连接最高已接受修订并拒绝旧快照/同修订重放、同连接严格更新完整快照恢复、真实连接代际变化才重置修订下限且旧连接包拒绝、在途观察超时失效旧视图/当前连接内冷却重试/迟到旧响应不污染缓存、在途观察期间新增刷新需求保留并在响应后继续刷新；`HostRemoteTransactionTests` 2 项覆盖过期租期主动推送不读取不发送以及保存挂起清理视图缓存/LastView 后重连重建完整快照。Host Release Rebuild 25 个既有警告/0 错误；`RealRemoteWritesEnabled=false`，仍为纯逻辑/内存替身验证，不证明真实双机/保存持久化。

## A3.7 稳定性、代码收敛与测试补齐

- 生产测试范围：`HarvestMultiOutputPreparationTests` 仅依赖生产 Core/Definitions/Transactions，已纳入 Production Tests（4 个有效用例）；保留原 778 基线后为 782，再新增 35 项 A3.7 回归与 21 项 A3.7-R1 回归，A3.7-R1 本地验证为 838/838 通过、0 失败、0 跳过。其余未纳入顶层测试（FamilyStack/FamilyTree/GenomeBinding/GeneticsService/RuleCompatibility/RuleConfiguration/SchemaCompatibility/GeneticKernelAdapter/ReproductionPipeline/Localization/TestConfig）经复核依赖 `IncludeLegacyReference=false` 排除的旧引擎类型、旧配置或 `GeneticKernelAdapter`，继续隔离，不启用旧引擎。
- 新增覆盖：A3.7 原 35 项回归保留（花卉联合事务真实 Begin/Recover 14、保存前置失败冻结 4、联机查询超时/摘要/三服务回执 7、运行时规则/握手 2、观察与主动刷新竞争 3、固定指纹 2、重组 3）。A3.7-R1 新增 21 项：联网查询未命中返回 `Unavailable` 且不阻断后续原请求授权/提交（拆分/字段/存储 3 项）、迟到未命中不覆盖 Authorized/不确认证据且重连可重传（拆分/字段/存储 3 项）、重连重复申请超时返回 `Unavailable` 后仍可查询 Committed（1 项）；花卉事件规范身份与负载指纹生成（1 项）、事件身份/负载指纹/多事件篡改 Begin+Recover 拒绝（Theory 5 项）、非再生移除母株不匹配拒绝、非法新增库存变更拒绝、未完成授粉回执不得降级无子代、候选子代染色体副本数差异（额外无位点染色体）Begin/Recover/恢复收敛（2 项）、母株规则指纹为空/兼容不一致仍可合法收获（2 项）、候选子代与回执精确身份不一致仍拒绝（1 项）。全部新增测试均保留既有安全、无副作用及幂等断言；查询未命中/超时相关原断言更新为协议非终态并补充客户端状态断言。
- 染色体重组生产调用链核查：`GeneticsCore.KernelResolver` 在冻结后使用 `FrozenReproductionSettings.GetSegregation(species)`，`ContractGeneticKernel.Extract` 委托 `ChromosomeSegregation.Split`，因此算法与生产参数接入均存在；默认 `SegregationOptions.RecombinationPer100=0`，本轮未改概率、默认配置、随机消费或确定性结果。已修正过时注释，明确算法存在、生产参数接入、默认零率与完整实机验收的区别。
- 有限性能收敛与可复核指标：`SmapiHarvestTransaction` 首次 `Observe` 返回同一次主线程准备快照及观察列表，移除其后立即重复的 `SmapiJointInventoryScanner.Scan`（该准备阶段扫描次数 2→1；真实写入前 Revalidate、适配器独立读取/投影复核、补偿与恢复扫描保留）。`HarvestFlowerColorPlanning` 的批量 `BindMany`/`ValidateMany` 每次调用只恢复候选 Core 一次（测试夹具断言 3 输出批次均为 1 次恢复，原为每输出 1 次）。D3 容器地址索引经评估可能影响真实实体引用/钱包列表/动态回购与歧义拒绝且缺少游戏实机验证，本轮仅记录静态定位开销与建议，未实施高风险优化；无实机性能数据，不将本批优化标记为 C29 全面完成。
- A3.7-R1 本地验证命令与结果：`dotnet test StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj -c Release -p:IncludeLegacyReference=false` → 838 通过/0 失败/0 跳过；`dotnet build StardewGenetics.Host/StardewGenetics.Host.csproj -c Release -t:Rebuild -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false` → 成功、25 个既有 nullable 警告/0 错误。仍为纯逻辑/内存替身验证，不证明真实 SMAPI 双机、真实存档持久化或游戏实机行为；`RealRemoteWritesEnabled=false` 保持。
- A3.7-R2 新增 7 项用例（4 项 `HostHarvestPlanPreparation` 单花/多花/再生/非再生联合提交与中断恢复一次应用，3 项物种映射标识/库存标识不匹配与替换映射指纹拒绝），已纳入当前 Production Tests 基线（845/845）；A4 后基线为 857/857。测试使用内存库存，实际花卉采收仍需游戏验收。

### A3.6 后未来真实双端联机验收清单（待双机环境，不新增文档）

当前用户确认暂不具备 Host/Guest 双机环境，以下项目保留为后续真实联机验收门禁；不得以自动化、内存替身、`BlockedRemoteStorageWorld` 或 Host 构建通过替代：

1. **真实库存与同步权威**：对照真实 `Farmer.Items`/`NetFields`/广播与 `GameLocation`/Crop/Debris 版本，确认主机对远端背包观察、客机受控自身槽位写入及原版 delta 回传稳定收敛、不被迟到旧状态覆盖；记录双端 Core/物理/视图修订、快照/差量/主动推送/重连刷新时序与失败回退到完整快照后的真实状态。
2. **双机竞争与消息异常**：主/客机及多客机同时操作同材料/同槽/共享箱/同 Crop/同掉落，验证串行、占用、补偿、隔离；注入丢失、重复、乱序、延迟、超过每 peer 速率、跨业务 RequestId 复用、结果 Operation 不一致、旧连接/旧 Host 会话/旧存档消息，核对终态不降级、Rejected→Quarantined 升级、重传证据不丢失、查询不建候选不授权。
3. **业务路径**：按阶段在双机实机演练规范拆分、始祖登记/种植、Grab/普通/强制镰刀收获、多产量/花色/再生/授粉子代/普通副产物、移除/地面全量拾取/明确销毁/补偿顺序、普通/大箱子整批/拆分/显式合并、主/迷你出货共享与独立钱包、商店临时回购/次日转售余额与副作用、食用/普通 NPC 赠礼/丢弃/明确销毁及夜间结算/回购退出；验证数量/身份守恒、无重复副作用、真实容器 mutex/访问权、远端游标、客机菜单/钱包/副作用权威与保存前后实体证据。
4. **保存与重载**：Saving 挂起后排队旧业务请求不执行、在途证据保留、未收敛/隔离事务冻结 Host 会话且 Saved 不解除；真实主存档读回检查点、标记、Core/物理/视图一致性及 Ground omissions；正常保存后重连重新授权视图、旧缓存不迁移；重新登录后核对重放/查询/隔离与最近有效存档边界。分别记录 SMAPI/游戏版本、双方 DLL/配置/日志、请求/事务 ID、前后修订与库存数量。
5. **兼容与拒绝**：无 Mod 客机、版本/内容/运行时/存档不匹配、未握手、分屏及必要屏幕隔离、客机断线/切图/菜单关闭/租期过期/主机重载/返回标题；确认受管理入口 fail-closed、普通原版行为不受影响、不将仅读观察或局部库存扫描宣称为全局唯一性证明。
6. **门禁与冻结**：仅在真实写入/保存证据齐备并按阶段门禁授权后才可打开相应 `RealRemoteWritesEnabled` 路径；在此之前保持关闭、`BlockedRemoteStorageWorld` 及 `RealRemoteWritesEnabled=false`，不宣称 H12/H13 闭环或 Core/Host 达到最终冻结条件。

下一次双机可用时先对照真实 Farmer.Items / NetFields 版本，确认两端背包视图、主机是否实际广播该远端 Farmer root、服务器收到后达客机 delta 的处理、保存重载及断线；同时核对 A3.4 的 Host 权威 Crop/地面实体与客机本地实体/掉落/库存同步时序、同时操作及读档一致性；未证明完整权威回传不允许真实写入。即使只读观察通过也不能认作业务验收。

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

## A4 剩余原版生命周期与生产入口测试

A4 新增/补齐的自动化覆盖（不替代真实 SMAPI/游戏实体验收）：
- Core 无性克隆准备：`ClonalProductionPreparationTests` 覆盖输入消耗与独立克隆批次、家系/世代保留、整批消耗、缺失/非克隆规则拒绝、错误物种映射/数量/同地址拒绝、输出占用/既有材料身份冲突拒绝、重放幂等与冲突；`ClonalRuleGuardTests` 验证 Core 仅接受已注册 Clonal 规则。
- 宿主纯逻辑/契约：`HostAddressExtensionTests` 验证 `pot-crop` 与普通地块地址互斥及机器/祝尼魔屋输出持久槽地址；`HarvestSlotGuardTests` 增加显式 Junimo 自动收获路由；`HostFounderCandidateSelectionTests` 增加仅纯无性物种映射收获物始祖候选；`HostRecoveryJournalTests` 增加 `reason=processing` 消耗与 `core.propagation.clonal` 规范计划历史校验。
- Host 生产接线：花盆投料复用种植联合事务与地址/恢复；种子制造机通过 `SmapiMachineHook` 与 `ExecuteClonalProduction` 在机器输出槽原位绑定克隆产物；普通机器输入统一消耗事务；祝尼魔产物写入祝尼魔屋输出箱并进入库存/恢复/最终确认；容器与受管理机器/花盆销毁 fail-closed；来宾请求保持阻塞且 `RealRemoteWritesEnabled=false`。
- 本地验证命令结果：
```powershell
dotnet test StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj -c Release -p:IncludeLegacyReference=false
dotnet build StardewGenetics.Host/StardewGenetics.Host.csproj -c Release -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false
```
Production Tests 857/857 通过（0 失败、0 跳过）；Host Release Build 成功、14 警告/0 错误。真实双机、真实机器/花盆/祝尼魔/保存重载、原版特殊产出与第三方自动化仍待实机验收。

## A5 遗传内核完善与领域规则收敛

A5 在既有 857 项 Production Tests 基线上新增 24 项自动化回归（合计 881 项，未删除或弱化既有断言）：
- 结构、模板与配子合法化：`A5GenomeValidationTests` 覆盖重复位点坐标拒绝、模板空白标识拒绝且不抛异常、配子零倍体/非零倍体与基因内容一致性、删除全部位点后的零倍体空配子规范化、字典插入顺序无关的稳定编码。
- 有性与无性繁殖：`A5ReproductionTests`、`A5LineageAndCloneTests` 与 `ClonalProductionPreparationTests` 覆盖纯化空万能配子互补与普通/双空拒绝、确定性供体候选排序与重复候选拒绝、空分离产物零倍体、自交/不育亲本/显式跨物种解析器、克隆深拷贝及注解/家系不继承、诱导突变规则排序无关、亲本策略与未知/混合家系及恢复一致性、克隆非法时钟拒绝。
- 突变与表达：`A5MutationAndPhenotypeTests`、`A5IntegrationRegressionTests` 覆盖稳定性门槛（全 S 跳过、Ss 比例、缺失兜底、稳定性位点保护开关、物种限定、纯概率查询不消耗随机状态）、成熟事务入口稳定性门槛及幂等、表达引用冻结前校验（缺失效应、离散/数值错配、重复贡献 ID）、多基因座条件/剂量/互作聚合与优先级稳定、物种限定互作。
- 资源注册与内容：`A5ResourceRegistrationTests` 覆盖可选 `MutationGates` 内容注册并冻结、有效规则指纹生成、配方引用未知操作/输入类型错误/非法参数拒绝；`AssemblyBoundaryTests` 扩展确认生产程序集不含旧家系兼容标识工具。
- 有限性能与正确性：`GeneticEquivalence` 移除重复 JSON 签名序列化并只比较存在位点的染色体，`DevelopmentRules`/`StructureAssessment` 复用已校验结构评估，`ChromosomeSegregation` 单次计算重组率互作，表达规则校验路径复用，`LifecycleService` 导出/查询复用内部不可变快照并在恢复时保留深拷贝；未引入全局缓存、无基准与实机性能声明。

本地验证命令与结果：
```powershell
dotnet test StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj -c Release -p:IncludeLegacyReference=false
dotnet build StardewGenetics.Host/StardewGenetics.Host.csproj -c Release -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false
```
Production Tests 881/881 通过（0 失败、0 跳过）；Host Release Build 成功、14 个既有 nullable 警告/0 错误。以上为纯逻辑/构建验证，不证明真实游戏实机行为；未查询 GitHub Actions。`RealRemoteWritesEnabled=false` 保持，真实双机/机器/花盆/祝尼魔/保存重载与综合实机验收仍待完成。

## A6 公共 API 与扩展契约测试

A6 在既有 881 项 Production Tests 基线上新增 12 项自动化回归（合计 893 项，未删除或弱化既有断言）：
- 查询与预测：`A6QueryContractsTests` 覆盖能力/版本/目录与只读拷贝隔离、结构/表达/表型查询、纯繁殖精确分布（自交、同物种杂交、不同合法倍性、无性克隆预览）、空配子既有 `NoGamete` 语义、复杂规则 `Unsupported`（重组/随机发育/触发式突变/自定义策略）、组合上限 `LimitExceeded`、显式随机模拟与生产随机隔离、亲本兼容性/传递要求/未知规则、独立稳定性门槛查询及查询不改变存档/日志/随机状态。
- 扩展注册与边界：`A6ExtensionAndHostApiTests` 覆盖内容包 `LifecycleStates`/`LifecycleTransitions` 注册、阶段/资源 ID 错误报告、重复/缺失引用/跨命名空间/冻结后拒绝、扩展生命周期定义随存档恢复及缺失定义拒绝恢复、物种策略注册/上下文/默认核委托/重复与冻结拒绝/目录与指纹纳入、自定义生命周期与策略改变有效规则指纹、模拟扩展仅用正式 Registry/Query/Operations/Resources/Events 完成始祖数据、转换/诱导突变计算、生殖计算、拆分/消耗与事件订阅、拒绝未授权/关闭会话访问。
- Host API：`StartupApi` 无 SMAPI 依赖源纳入 Production Tests，覆盖未初始化/无存档/无写入能力/客机角色拒绝、已初始化状态/能力/版本、启动回调按所有者注册、只读资源与映射、重复请求 ID 同内容复用/异内容冲突、事件订阅按安装所有者与投递授权过滤、仅成功提交事件投递、订阅者异常隔离、会话/注册生命周期通知及无处理器 `Unsupported`。
- 依赖边界：`AssemblyBoundaryTests` 新增断言生产 Core 程序集不引用 Stardew Valley、SMAPI 或 Harmony 程序集。
- 本地验证命令与结果：
```powershell
dotnet test StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj -c Release -p:IncludeLegacyReference=false
dotnet build StardewGenetics.Host/StardewGenetics.Host.csproj -c Release -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false
```
Production Tests 893/893 通过（0 失败、0 跳过）；Host Release Build 成功、14 个既有 nullable 警告/0 错误。以上为最小模拟调用方/纯逻辑与构建验证，不等同于真实第三方模组兼容、真实游戏实体/存档或双机实机验收；未查询 GitHub Actions，`RealRemoteWritesEnabled=false` 保持。

## A7 Core/Host 最终收敛与冻结候选验收

A7 在既有 893 项 Production Tests 基线上保留全部有效回归并新增 3 项自动化回归（合计 896 项，未删除或弱化既有断言）：
- `A7RegistrationAndPredictionAuditTests` 覆盖缺失 Schema 的突变/稳定性门槛/互作/性状/剂量/发育注册返回 `InvalidOrDuplicate` 而不抛空引用异常、未知规则纯繁殖预测返回 `Unsupported` 与 `core.prediction.unknown_rule`、遗传变化历史对供体材料及前后记录家系引用的授权拒绝。
- 审查确认纯查询/预测/模拟不写计算日志、不消耗生产随机、不创建正式材料、不改变存档；资源查询返回只读快照并逐引用授权；注册、冻结、有效规则指纹与恢复边界一致；Host 失败加载统一关闭会话并清理运行引用，恢复所需状态阻断后续写入，`RealRemoteWritesEnabled=false` 保持。
- Host nullable 警告处理：14 个既有警告均为可证明的空引用契约/控制流问题，通过 `NotNullWhen` 契约标注、可空适配器工厂委托、局部空值校验与保存身份显式校验修复；未使用 null-forgiving 运算符、全局警告屏蔽或修改编译配置，Host Release Build 降至 0 警告/0 错误。
- 最终本地验证命令与结果：
```powershell
dotnet test StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj -c Release -p:IncludeLegacyReference=false
dotnet build StardewGenetics.Core/StardewGenetics.Core.csproj -c Release --no-restore -t:Rebuild
dotnet build StardewGenetics.Host/StardewGenetics.Host.csproj -c Release -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false
```
Production Tests 896/896 通过（0 失败、0 跳过）；Core Release Rebuild 成功、0 警告/0 错误；Host Release Build 成功、0 警告/0 错误。以上为纯逻辑/构建验证；未查询 GitHub Actions，不证明真实游戏实机、真实存档持久化或双机联机验收。Core/Host 建立冻结候选基线；正式冻结与综合实机验收仍需用户确认，Base 架构及框架选型已确认并进入 B0 准备阶段（尚未实施）；`RealRemoteWritesEnabled=false` 保持。

## 综合实机验收

按 REQUIREMENTS.md 的 Core/Host 范围，验证种植、生长、成熟、突变、授粉、收获、多产量、花色、再生、移除、制种、蘑菇、花盆、镰刀、祝尼魔、容器、堆叠拆分、消耗、满包、存读档及多人主机权威。记录游戏/SMAPI 版本、DLL、配置和复现日志。验证保存失败及重新加载的一致性，不承诺恢复所有未保存进度。用户完成最终综合验收后方可正式冻结 Core/Host；开发冻结不等于正式冻结或永久禁止必要修复/扩展。

## B0 前置与 Base 框架验证（B0.1/B0.2/B0.3/B0.3-R1/B0.5/B0.5-R1 自动化与打包验收候选完成；B0.4 文档收敛完成；B1 官方遗传资源与初版平衡配置、B1-R1 自然授粉/种植门禁定向收敛及 B1-R2 巨型作物临时安全门禁自动化验收候选完成；B2 遗传信息/图鉴/可见性/配置、B3 种质资源库与 B3-R1 定向修复、B4 传统育种与实验植株自动化验收候选完成；B5.1 科研数据 v2/迁移/贡献基础与 B5.1-R2 SpaceCore 1.28.4 真实接入/技能职业注册开发完成、自动化验收通过、实机验收待完成，真实 XP 结算关闭；B5.2-R 遗传知识获取与可见性闭环开发完成、自动化验收通过、实机验收待完成，独立遗传检测玩法延期且不再作为当前版本交付要求；B5.3–B10 待实施；真实游戏集成与玩法效果验证集中至 B10 与综合发布准备及玩家预览阶段）

B0.1 已建立 `StardewGenetics.Base/` 独立工程与最小运行基础；B0.2 已建立官方最小遗传内容资产、最终资产映射与启动注册/冻结框架；B0.3 已建立 StardewUI Continued 最小 UI 接入、英/中本地化与只读遗传资源浏览器，并完成 SpaceCore/GMCM 能力核查；B0.3-R1 已定向收敛 Content Patcher 就绪门控、Host 启动发布一致性、Base 生命周期清理、UI 每屏状态隔离与 StardewUI 不兼容诊断（均为自动化候选）；B0.5 已建立可重复生成的最小统一开发安装包与打包契约测试（自动化与打包验收候选，真实游戏与第三方框架集成验证待用户执行）。真实游戏加载与此后玩法范围尚未验证或未实施。B0.4 仅完成需求/架构/路线文档收敛，未修改当时源码、测试或配置，自动化与实机验证状态不变。B0.5 与后续验证范围以 [ROADMAP.md](ROADMAP.md)、[BASE_DESIGN.md](BASE_DESIGN.md) 为准，测试与验收须覆盖：
1. Base 独立 SMAPI 工程初始化、Core/Host/Base 实际加载及依赖声明、公共 API 获取与版本检查（B0.1/B0.2/B0.3 已完成自动化与静态验证，真实游戏加载待验证）；
2. 默认遗传资源归属 Base 后的资源注册与内容冻结时序（B0.2 建立最终资产提供、`RegisterStartup` 参与及冻结后目录校验；B1 已将 `assets/genetics.json` 替换为 46 种原版常规作物正式官方资源库并通过 Base Tests 自动化校验全量规范/物种/效果存在；真实游戏/Content Patcher 时序与游戏效果仍待验证，旧 0.8.x 内容及旧测试 `genetics.json` 不作官方默认资源）；
3. Content Patcher 最终资产映射与加载顺序（B0.2 已实现 SMAPI 最终资产读取、`Dictionary<string,GeneticContentPack>` 映射、Content Patcher `EditData` 兼容与公开就绪门控，保留 Host 自有内容包 `genetics.json` 入口；H53 为自动化已验证，真实 Content Patcher/游戏加载待验证）；
4. StardewUI Continued（Nexus Mods ID 43861）的实际 Mod ID、程序集/API 引用、manifest 依赖、资源加载、布局/数据绑定/交互事件、菜单生命周期/输入、本地化、多人与分屏 UI 边界及最小真实游戏 UI 集成（B0.3/B0.3-R1 已完成 0.6.4-unofficial-mushymato.1 契约/依赖/StarML/只读展示模型/本地化/每屏状态隔离与不兼容诊断自动化候选；B2 增加正式图鉴/详情视图、原创像素图标、设置/帮助与中英本地化自动化候选；B3 增加正式种质资源库 `GeneBank.sml`、扩展像素图标、视图/筛选/比较/收藏/保护/批量交互与中英本地化自动化候选；真实游戏加载、渲染、输入、缩放/手柄/分屏与第三方资源展示待验证）；
5. SpaceCore 技能/经验/职业能力验证；GMCM 等可选框架必要性评估；Automate 后续按需研究（B0.3 完成 SpaceCore 1.28.4 历史能力调查；B5.1-R2 已基于本地真实 SpaceCore 1.28.4 完成 Base 必需依赖/可配置 `SpaceCorePath` 引用、唯一适配边界、技能/职业真实注册与职业状态读取（开发完成、自动化验收通过、实机验收待完成），唯一育种家传统育苗成本入口接线且默认中性 1.0，真实 XP 结算关闭；GMCM 1.16.0 必要性评估未接入；真实 SpaceCore 技能页/升级/职业选择/存档/分屏/联机与经验 API 保存时序仍待实机验收）；
6. Base 玩法持久化与多人玩法边界：B0.4 已取消独立通用持久化/多人基础设施建设阶段，改为随具体玩法按需实现并验证；B0.5 关注最小打包安装及既有集成验证；B2 已实现图鉴/科研难度 SMAPI 存档数据持久化、损坏/未知版本安全拒绝与主机权威只读客机同步自动化候选；B3 已实现 Host 权威种质库记录于 Core 检查点扩展、联合事务/恢复日志/保存门禁接入、Base 个人收藏按玩家/存档隔离与主机过滤只读客机共享自动化候选，B3-R1 增加空槽写入准备/失败补偿、存入来源意图、保护回执严格校验、受保护合并禁止与手动取出意图、权威快照收藏维护、客机 50,000 条上限与难度/CodexRevision 精确校验、单次地址索引/分组尝试上限、RGBA 模板保真与交错恢复证据回归，真实双机/保存持久化门禁保留；B5.1 增加 `genetics-codex-v2` 与旧 `genetics-codex-v1` 只读迁移、最小贡献引用基础/去重/玩家归属/客机拒绝、同步协议 v2 只读共享知识且快照不含个人贡献，读回校验失败保留旧键只读可重试、损坏/未知版本 fail-closed（B5.1 开发完成、自动化验收通过、实机验收待完成；B5.1-R2 已完成 SpaceCore 1.28.4 真实接入/技能职业注册，真实经验结算关闭；B5.2-R 保持 v2 格式/协议/迁移/容量/只读与客机权限不变，增加正常玩法知识事件、等价继承与预测展示回归，未新增存档字段或跨键事务，真实存档读回/双机仍待 B10/专项）。
7. 不安装 Base 时 Core/Host 的独立使用方式、第三方模组独立使用方式、最小真实游戏集成验证及打包/安装结构。
8. 初版玩法（B1–B10）验证原则：B1–B9 以阶段自动化测试、构建、打包及自审为主，仅在存在明确阻塞性问题或自动化无法覆盖关键风险时提前执行专项实机验证；B0.5 剩余实机验收及各玩法实机验收集中至 B10 与综合发布准备阶段，并增加玩家预览测试及问题反馈阶段（第三方模组兼容、多人联机及分屏、长期存档及性能、玩法平衡与成长节奏、UI 易用性、实际异常及边界场景）。延期不等于验收通过，安全门禁不取消；玩家测试不替代必要的发布安全验证，未经授权不得开启真实远端生产写入。每项玩法按“确定玩家体验/需求核查 → 实现最小可玩闭环 → 自动化测试/构建/打包/自审 → 必要专项与 B10 集中实机验证 → 平衡调整”验收；UI 质量纳入每项具体玩法正式验收（原版像素风、统一设计语言、渐进式信息、成本/结果/风险提示、中英文完整本地化、分屏及不同分辨率适配、信息可见性不泄露）；种质库/育种/工程/检测/品鉴/委托/经济等涉及遗传材料的玩法须覆盖数量守恒、材料身份、家系/世代不可逆规则、背包不足、失败不扣料、存读档与恢复、Host 权威事务及多人权限；遗传知识获取/图鉴/可见性须覆盖四档难度展示、正常玩法入口获取、不依赖独立检测入口的育种预测、难度隐藏信息在 UI/搜索/筛选/计数/排序/错误提示/预测中不泄露、等价/无性知识继承与有性后代不继承、难度切换保知识且不自动产生科研贡献/XP、知识农场共享及个人贡献经验不重复发放（独立检测玩法延期，不再作为当前版本交付要求）；加工须覆盖加工产品不继承遗传身份、堆叠/库存/价格/多人一致性；所有候选数值/概率/等级门槛/配方非最终平衡。测试标准与验证方式不替代既有真实游戏与双机门禁。

### B0.1 自动化验收结果

本地环境：.NET SDK 11.0.101、ModBuildConfig 4.4.0、已安装 SMAPI 4.5.2（本地存在 Stardew Valley 目录，但本轮未启动真实游戏、未修改游戏安装或存档、未查询 GitHub Actions）。实测命令与结果：
- `dotnet test StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj -c Release -p:IncludeLegacyReference=false` → 896/896 通过（0 失败、0 跳过；测试工程编译保留 3 个既有 warning）。
- `dotnet build StardewGenetics.Core/StardewGenetics.Core.csproj -c Release --no-restore -t:Rebuild` → 0 警告、0 错误。
- `dotnet build StardewGenetics.Host/StardewGenetics.Host.csproj -c Release -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false` → 0 警告、0 错误。
- `dotnet test StardewGenetics.Base/Tests/StardewGenetics.Base.Tests.csproj -c Release -p:IncludeLegacyReference=false` → 21/21 通过（0 失败、0 跳过）。
- `dotnet build StardewGenetics.Base/StardewGenetics.Base.csproj -c Release -t:Rebuild -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false` → 0 警告、0 错误；B0.1 输出仅 `StardewGenetics.Base.dll`、`StardewGenetics.Base.deps.json` 与 `manifest.json`（B0.2 起另含 `assets/genetics.json`），不含 Host/Core 程序集副本。
- `dotnet build StardewGenetics.sln -c Release -t:Rebuild -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false` → Core/Host/Base 全部构建成功，0 警告、0 错误。

Base 测试覆盖：manifest 与实际输出/项目配置一致；Host/Core 不反向依赖 Base、Base 不依赖旧遗传引擎；使用真实 `StartupApi` 验证成功路径；API 缺失、版本不匹配、能力位缺失、状态读取异常与存档会话就绪判定失败路径（以上为 B0.1 历史基线；B0.3 起 Base 按授权声明 StardewUI Continued 依赖，SpaceCore/GMCM/Content Patcher/Automate 仍不引用）。上述为纯逻辑/静态与构建验证，不等同于 SMAPI 真实加载、游戏实体或存档验证。

### B0.1 真实游戏验证步骤（待用户执行）

以下场景需在隔离测试安装环境中执行，覆盖四个最小安装组合；不得开启远端写入或重置现有存档：

1. **仅安装 Host/Core（不安装 Base）**：保留现有 Host 模组目录（`StardewGenetics.Host.dll`、`StardewGenetics.Core.dll` 与 `manifest.json`），不放置 `StardewGenetics.Base/`；启动游戏并进入存档。核对 SMAPI 日志中 Base 不存在、Host 初始化日志正常、现有遗传框架行为及存档不受本轮影响。
2. **安装 Host 与 Base**：Host 目录保持上述内容；新建 `StardewGenetics.Base/` 目录，从 Base Release 输出放入 `StardewGenetics.Base.dll`、`manifest.json` 与 `assets/genetics.json`（不复制 Host/Core 程序集）。启动游戏，核对 SMAPI 正确识别 `StardewGenetics.Base`、manifest 无错误；日志应包含 Base entry loaded、Host API acquired（version 0.2.0-alpha、能力位完整）、Host registration completed 后 Base runtime foundation initialized，以及进入存档后的 Host save session changed Available 与 Base save-level foundation ready；进入存档后不出现非预期玩法、库存/Crop/遗传材料状态修改（B0.2 起 Base 官方样本参与原版作物生命周期，实机测试应使用隔离存档）。
3. **Base 依赖缺失**：在隔离安装中仅保留 Base 目录并移除/禁用 Host 目录（或 Host 加载失败）。核对 SMAPI 按 manifest 必需依赖报告 `StardewGenetics.Host` 缺失/加载失败并跳过 Base，不出现未处理异常，不将 Base 初始化描述为成功。
4. **退出及重新进入存档**：在场景 2 中返回标题界面，再重新进入存档。核对返回标题时 Base 释放存档级标记、重新进入后再次获得存档级就绪日志；无重复 Entry 加载、无重复 API 获取/事件订阅或异常；不影响 Host 保存与恢复。

### B0.2 自动化验收结果

本地环境：.NET SDK 11.0.101、ModBuildConfig 4.4.0、已安装 Stardew Valley 1.6.15、SMAPI 4.5.2、Content Patcher 2.9.1（`Pathoschild.ContentPatcher`，仅只读核查安装文件/程序集；未启动游戏、未修改游戏 Mods 目录或存档、未查询 GitHub Actions）。本轮实测：
- `dotnet test StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj -c Release` → 907/907 通过（0 失败、0 跳过；测试工程保留 3 个既有 warning）。新增 `B02ContentFrameworkTests` 11 项覆盖：最终资产映射与未安装所有者拒绝、原始/补丁最终资产值经 `ContentPackLoader` 进入冻结目录与表型计算、官方最小样本的校验/发育/表型/亲本兼容/自交授粉子代/存档恢复操作、官方与第三方内容共存及第三方无 Base 独立加载/空资产初始化、重复所有者与映射冲突/解析失败/空条目/缺失 Schema 原子拒绝、冻结快照与既有存档不受原始资产变更影响、多来源启动回调与 Base 内容共存、启动门控仅在 Content Patcher 公开就绪信号后继续及超时保护、注册事件/失败隔离/存档会话与启动状态分离、Core/Host/Base 依赖边界与官方内容归属 Base。
- `dotnet test StardewGenetics.Base/Tests/StardewGenetics.Base.Tests.csproj -c Release` → 26/26 通过（0 失败、0 跳过）。新增 Base 官方资产加载/所有者校验、官方样本 Core 校验冻结与目录校验、空目录缺失检测、启动注册回调先于冻结且冻结后可查询官方目录测试。
- `dotnet build StardewGenetics.Core/StardewGenetics.Core.csproj -c Release --no-restore -t:Rebuild`、Host Release Rebuild、Base Release Rebuild、`dotnet build StardewGenetics.sln -c Release -t:Rebuild` 均成功、0 警告、0 错误；Base Release 输出包含 `manifest.json`、`StardewGenetics.Base.deps.json`、`StardewGenetics.Base.dll` 与 `assets/genetics.json`，不含 Host/Core DLL；`git diff --check` 通过。
- 以上为纯逻辑/内存/静态与构建验证；模拟最终资产输入与单元测试不证明真实 Content Patcher 补丁加载或真实 SMAPI 游戏加载时序；H53 仅为自动化已验证，实机待验证。

### B0.2 真实游戏与 Content Patcher 验证步骤（待用户执行）

在隔离的测试安装与环境（例如独立 Mods 路径或副本）中执行，不修改正式 Mods 目录及正式存档，不开启 `RealRemoteWritesEnabled`。Content Patcher 本地只读核查版本为 2.9.1，Mod ID `Pathoschild.ContentPatcher`，最低 SMAPI 4.1.10；本仓库未自动修改游戏 Mods。将 Release 输出的 Host 目录（含 `StardewGenetics.Host.dll`、`StardewGenetics.Core.dll`、`manifest.json`）与 Base 目录（含 `StardewGenetics.Base.dll`、`manifest.json`、`assets/genetics.json`，不复制 Host/Core DLL）放入隔离测试环境，并按需安装 Content Patcher 2.9.1。重点核对 SMAPI 日志中 `Final genetic content asset 'StardewGenetics.Host/GeneticsContent' provided ...`、`Independent genetics host initialized. Content revision: ...; rules fingerprint: ...`，以及 Base 的 `Host API acquired`、`Base startup registration callback entered before rule freeze`、`Base runtime foundation initialized with frozen official genetic content`。真实游戏验证场景：
1. **B0.1 加载回归**：Host/Base 正常加载，公共 API 获取成功；Base 在 `RegistrationCompleted` 后报告官方目录校验通过；进入存档后 `Host save session changed: Available` 与 save-level ready 正常；返回标题重新进入无重复 Entry/重复订阅。
2. **无 Base**：仅 Host（可无 Content Patcher）启动，Host 正常冻结；最终资产无内容时记 Trace `has no content packs`，不要求 Base；合法第三方 Host 自有内容包 `genetics.json` 仍可加载。
3. **Base 官方内容**：含 Base 启动，确认最终资产日志列出 `StardewGenetics.Base`，Host 冻结日志与 Base 官方目录校验成功；日志规则指纹与内容修订可作为冻结快照已建立的证据。
4. **Content Patcher 最终资产**：在隔离环境放入 targeting `Pathoschild.ContentPatcher` 的 `Format` `2.0.0` 测试内容包（见下方示例），用 `EditData` 的 `Fields` 修改 `StardewGenetics.Host/GeneticsContent` 中 `StardewGenetics.Base` 条目的顶层 `Version` 字段（例如 `1.1.0` → `1.1.1`）。启动后确认 Content Patcher 无错误，Host 日志的 `Content revision` 相对未打补丁时变化且规则指纹仍可冻结；如需直接证明字段进入冻结目录，可临时用只读探针查询 `Catalog` 中物种/性状数量或通过 `Entries` 添加独立第三方包并在目录中查询。正式自动化测试覆盖最终资产字段值进入冻结目录与表型计算，无需在真实游戏 probe 中重写整组 `Traits` 数组以免删除必需性状。
5. **第三方内容共存**：在上面的测试包中用 `Entries` 添加独立所有者（如 `Example.ThirdParty`）的合法 `GeneticContentPack`，或放置 targeting Host 的自有 SMAPI 内容包（`genetics.json`）；确认官方与第三方资源均可查询且无覆盖/重复注册错误。
6. **非法内容**：在隔离副本提供重复所有者/映射冲突/无效 Schema，或令 Host 自有内容包缺失 `genetics.json`；确认 Host 记录 `Content error`/初始化失败、不发布就绪状态、Base 不报告虚假成功；移除非法内容后恢复。
7. **冻结后资产失效**：通过 Content Patcher 条件/时间变化或控制台使遗传内容资产失效，确认仅出现 Host 警告 `was invalidated after rules froze; frozen definitions remain unchanged until the next game launch.`，无重复注册、无冻结规则或既有材料修改、存档会话不被破坏。
8. **退出及重新进入存档**：返回标题再进入存档，确认无重复初始化/注册；Base 仅释放并恢复存档级标记；冻结规则与资源快照保持一致且不修改存档。

Content Patcher 探针包 `manifest.json` 示例（仅隔离环境使用）：
```json
{
  "Name": "Stardew Genetics B0.2 Patch Probe",
  "Author": "Test",
  "Version": "1.0.0",
  "Description": "Isolated verification probe.",
  "UniqueID": "Example.GeneticsPatchProbe",
  "MinimumApiVersion": "4.1.10",
  "ContentPackFor": { "UniqueID": "Pathoschild.ContentPatcher" },
  "UpdateKeys": []
}
```
`content.json` 示例（`Fields` 修改官方条目顶层字段，避免整组替换 `Traits`；仅隔离环境使用）：
```json
{
  "Format": "2.0.0",
  "Changes": [
    {
      "Action": "EditData",
      "Target": "StardewGenetics.Host/GeneticsContent",
      "Fields": {
        "StardewGenetics.Base": {
          "Version": "1.1.1"
        }
      }
    }
  ]
}
```
注意：Base 官方正式资源库包含 46 种原版常规作物的种子、植株与收获物映射，注册后 Host 会按现有正式机制在存档中自然启用始祖登记、种植、成熟/突变/授粉、生长、花色与收获等已接入流程；实机验证必须使用隔离存档，不得在正式玩家存档中进行。等待真实 Content Patcher 与游戏验证的场景全部完成前，H53 与 B0.2 仅标记自动化已验证/候选，实机验收仍开放；本轮不要求真实双机联机验证、不开启远端生产写入、不完成 H50 综合实机验收。自动化测试、构建与静态依赖检查不等同于真实游戏验收。

### B0.3 自动化验收结果

本地环境：.NET SDK 11.0.101、ModBuildConfig 4.4.0、已安装 Stardew Valley 1.6.15、SMAPI 4.5.2、Content Patcher 2.9.1（`Pathoschild.ContentPatcher`）、StardewUI Continued 0.6.4-unofficial-mushymato.1（`focustense.StardewUI`，Nexus 43861）、SpaceCore 1.28.4（`spacechase0.SpaceCore`）、GMCM 1.16.0（`spacechase0.GenericModConfigMenu`）。仅只读核查安装文件/程序集与公开文档；未启动真实游戏、未修改游戏 Mods 目录或正式存档、未查询 GitHub Actions。本轮实测：
- `dotnet test StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj -c Release -p:IncludeLegacyReference=false` → 907/907 通过（0 失败、0 跳过；测试工程保留 3 个既有 warning）。更新 `B02ContentFrameworkTests.ProductionBoundariesKeepOfficialContentInBaseAndFrameworksOutOfCore` 以反映 Base 新增 StardewUI Continued 必需依赖（最低版本）并继续断言 Core/Host 无 UI/技能/配置框架依赖、Base 无 Content Patcher/SpaceCore/GMCM/Automate/Harmony 或第三方程序集引用。
- `dotnet test StardewGenetics.Base/Tests/StardewGenetics.Base.Tests.csproj -c Release -p:IncludeLegacyReference=false` → 35/35 通过（0 失败、0 跳过）。新增 `GeneticsBrowserTests` 9 项覆盖：冻结官方目录转展示模型（物种/结构/倍性/基因型/染色体/位点/等位基因/绑定/性状/效应/繁殖/发育与指纹）、第三方物种展示与未本地化名称回退稳定标识、物种选择更新详情与 `PropertyChanged`、空目录空状态、缺省可选字段的最小资源、本地化解析与缺失/异常/键回声回退、英/中 i18n 键覆盖、打开门禁（Base/UI/世界/菜单占用/Host 未初始化/API 缺失/版本不兼容/Query 缺失/未冻结/查询异常及不要求存档会话）、架构边界与 UI 资源检查（manifest/manifest 依赖/契约文件 MIT 声明/无第三方程序集引用/无硬编码官方样本/无写操作调用）。
- 实际使用安装的 SpaceCore 1.28.4 `SpaceCore.dll` 与 Stardew Valley/SMAPI/MonoGame 程序集，在仓库忽略的 `obj/spacecore-verify` 临时隔离工程完成编译期契约验证并运行最小对象构造：`Skills.Skill` 子类（`ExperienceCurve`、`Professions`、`ProfessionsForLevels`、`ProfessionPair`）、`Skills.Skill.Profession`、`Skills.RegisterSkill` 及 `Skills.GetSkillLevel`/`GetExperienceFor`/`AddExperience`/`Farmer` 扩展与 `SpaceShared.APIs.ISpaceCoreApi`/`SpaceCore.IApi` 经验/等级/职业接口引用均编译成功；运行仅构造临时对象并输出成功，未调用 `RegisterSkill`、未注册技能、未写入正式存档。隔离工程未提交，SpaceCore 未接入 Base 生产依赖。
- GMCM 1.16.0 仅做 API/可选依赖/快捷键/重置保存/本地化评估；因 B0.3 无 Base 玩家配置需求，未接入、无依赖、无空配置菜单。
- `dotnet build StardewGenetics.Core/StardewGenetics.Core.csproj -c Release --no-restore -t:Rebuild`、Host Release Rebuild、Base Release Rebuild、`dotnet build StardewGenetics.sln -c Release -t:Rebuild -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false` 均成功、0 警告、0 错误；Base Release 输出包含 `manifest.json`、`StardewGenetics.Base.deps.json`、`StardewGenetics.Base.dll`、`assets/genetics.json`、`assets/views/GeneticsBrowser.sml`、`i18n/default.json` 与 `i18n/zh.json`，不含 Host/Core/StardewUI 程序集副本；`git diff --check` 通过。
- 上述为纯逻辑/内存/静态/隔离编译与构建验证；展示模型和访问门禁测试不证明真实 StardewUI Continued 菜单渲染、输入、布局缩放、缺失依赖实机行为或真实多人/分屏 UI；Core/Host 生产源码与公共 API 本轮未修改，`RealRemoteWritesEnabled=false` 保持，ChatGPT 独立源码审查延期未执行。

### B0.3-R1 定向收敛自动化验收结果

本轮集中审查后定向收敛（无真实游戏运行、未修改游戏安装或存档、未查询 GitHub Actions）实测：
- `dotnet test StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj -c Release -p:IncludeLegacyReference=false` → 916/916 通过（0 失败、0 跳过；测试工程保留 3 个既有 warning）。新增 `B03TargetedConvergenceTests` 9 项覆盖：Content Patcher 缺失/暂时不可用/API 获取失败/就绪属性读取失败不缓存并可恢复、持续不可用与超时安全拒绝及诊断、缺失 CP 立即继续、重复调用门控已完成；`StartupApi` 启动回调先于冻结、冻结与运行时就绪分离、初始化成功、冻结失败、冻结后运行时初始化失败不发布查询/映射/资源/事件/成功状态且完成通知为 0、完成通知隔离订阅者异常且只处理一次、失败后 `Abort` 清理状态。更新 `B02ContentFrameworkTests` 门控断言：`Unavailable` 不再直接冻结，而是等待至超时。
- `dotnet test StardewGenetics.Base/Tests/StardewGenetics.Base.Tests.csproj -c Release -p:IncludeLegacyReference=false` → 36/36 通过（0 失败、0 跳过）。新增架构检查覆盖 UI 使用 SMAPI `PerScreen` 隔离屏幕状态、StardewUI 共用 Mod ID/最低版本/加载版本诊断及契约所需成员与 MIT 声明保留。
- `dotnet build StardewGenetics.Core/StardewGenetics.Core.csproj -c Release --no-restore -t:Rebuild`、Host Release Rebuild、Base Release Rebuild、`dotnet build StardewGenetics.sln -c Release -t:Rebuild -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false` 均成功、0 警告、0 错误；`git diff --check` 通过。
- 上述为纯逻辑/静态与构建验证，不证明真实 Content Patcher 就绪时序、SMAPI `GetApi` 代理下 Content Patcher/StardewUI Continued 实际行为、Harmony 部分补丁安装失败的真实回滚、真实 StardewUI Continued 菜单渲染/输入/分屏、真实游戏加载或双机联机；相关实机门禁保留，`RealRemoteWritesEnabled=false` 保持。

### B0.3 真实游戏验证步骤（待用户执行）

在隔离测试安装/副本中执行，不修改正式 Mods 目录或正式存档。部署 Host 目录（`StardewGenetics.Host.dll`、`StardewGenetics.Core.dll`、`manifest.json`）与 Base Release 输出（含 `StardewGenetics.Base.dll`、deps、`manifest.json`、`assets/genetics.json`、`assets/views/GeneticsBrowser.sml`、`i18n/default.json`、`i18n/zh.json`；不复制 Host/Core/StardewUI DLL），并安装 StardewUI Continued 0.6.4-unofficial-mushymato.1（`focustense.StardewUI`，Nexus 43861 独立安装）。需同时保留并执行 B0.1/B0.2 真实游戏与 Content Patcher 验证步骤。B0.3 场景：
1. **B0.1/B0.2 回归**：Host/Base 正常加载、Host API 获取、官方内容注册与冻结、Base 官方目录校验、无 Base 时 Host/Content Patcher 既有行为正常；B0.2 Content Patcher 最终资产映射与冻结时序仍需实际验证。
2. **StardewUI Continued 正常路径**：确认 SMAPI 日志正确加载 `focustense.StardewUI` 0.6.4-unofficial-mushymato.1 且 Base 记录 `StardewUI Continued API acquired; view prefix 'Mods/StardewGenetics.Base/Views' registered`；进入隔离存档后执行控制台命令 `sg-genetics-browser`，确认浏览器菜单打开、物种列表来自冻结目录（至少包含官方防风草与土豆）、选择物种更新详情、详情展示结构/倍率/染色体/位点/等位基因/绑定/规则、列表与详情可滚动、Esc/关闭按钮/右键或手柄返回可关闭、英文与简体中文界面/物种名称正常、无未处理异常。
3. **查询与状态拒绝**：在 Host 尚未完成冻结/菜单占用/标题或无存档状态下尝试打开，确认记录明确不可用日志且不显示空壳/错误界面；验证空资源目录时显示本地化空状态（可通过隔离最小内容配置验证，不修改正式存档）。
4. **第三方资源**：在隔离环境安装合法第三方内容（Host 自有 `genetics.json` 内容包或最终资产条目），确认浏览器无需修改代码即可列出第三方物种；缺少本地化名称时显示正式物种标识而非伪造名称。
5. **UI 依赖缺失/不兼容**：隔离移除或禁用 StardewUI Continued（或安装低于最低版本的兼容性测试环境），确认 SMAPI 按 Base manifest 必需依赖报告 `focustense.StardewUI` 缺失/版本不满足并跳过 Base，Host/Core 仍可独立运行；若绕过 manifest 运行导致 API 不可用，确认 Base 记录 UI 初始化失败并停止 Base 初始化，不继续报告成功。
6. **生命周期**：重复打开/关闭、关闭后再次打开、返回标题再进入存档，确认无重复菜单/事件订阅、关闭后释放控制器、返回标题不保留失效菜单、重新进入后可再次打开且日志无重复 Entry/API 初始化异常。
7. **多人/分屏边界**：有条件时验证主机与客机本地打开只读浏览器不影响对方与 Host 事务、不产生网络写入；分屏菜单状态与输入隔离保留待真实验证，不新增多人消息协议。
8. **独立运行与 SpaceCore/GMCM**：仅安装 Host/Core（不安装 Base/StardewUI/SpaceCore/GMCM）确认 Host 原有能力不受影响；SpaceCore 仅按独立专项在隔离环境验证框架加载、API 获取与临时技能数据（不得修改正式存档）；B0.3 未接入 GMCM，无需验证配置菜单（仅可确认缺失 GMCM 不影响 Base）。
9. 真实多人、分屏及综合实机验收未执行时保留待验证状态；不得将本自动化结果或 SpaceCore 隔离编译验证描述为真实游戏/联机验收。
10. **B0.3-R1 定向补充**：验证 Content Patcher 未安装时 Host 正常冻结；已安装但就绪暂不可用/读取失败时等待并在超时后拒绝冻结且日志包含最后就绪状态与诊断，不读取未经确认的最终资产；Host 冻结后运行时指纹或补丁安装失败时不发布 `RegistrationCompleted`/查询/就绪状态且 Base 不报告成功；Base 失败后清理事件订阅与存档级状态；分屏下每屏 `sg-genetics-browser` 菜单状态互不关闭、释放或阻止，返回标题仅释放当前屏幕控制器；StardewUI 缺失/不兼容（含共用 Mod ID 的原版或低于最低版本）时日志包含实际加载版本与 Nexus 43861/最低版本提示；若无法实机构造部分补丁失败，至少核对启动失败日志与未留下成功状态。

验证必须区分已确认选型、计划研究、实际集成、自动化验证与真实游戏/双机实机验收；不得将计划框架描述为已集成，不得以自动化或构建替代实机验收。B0 不要求完整育种、遗传工程、经济、NPC、品鉴或任务系统，也不要求未来物种扩展；Core/Host 冻结约束与 `RealRemoteWritesEnabled=false` 保持。

静态检查、已实现、已提交、构建通过、自动化通过、实机通过必须区分。需求状态只在 REQUIREMENTS.md 维护。

### B0.4 文档收敛自审记录（仅文档，2026-12-17）

- 起始状态核查：实际 HEAD `e60e1218aa941627c0036631ef5f2c73be5fd72a`，分支 `feature/core-extraction-opencode`，任务开始时 `git status --short` 无输出（工作区干净）；已读取根目录 AGENTS.md。
- 历史设计调查范围：`Docs/Other/Player/WIKI.md`、`SETTINGS.md`、`CROPS.md`、`Docs/Other/CHANGELOG.md`、`Docs/Other/Nexus/ROADMAP.md`、`Docs/Other/Nexus/0.8.2.txt`、旧版 `Docs/BASE_DESIGN.md` 迁移文本、`Docs/GENETICS.md` 概念记录，以及冻结源码 `StardewGenetics/` 与 `StardewGenetics.Core/` 相关实现（Core 遗传/配子/工程、育种工作台与菜单、种子制造机、自然授粉、家系/收藏/委托、研究进度/难度配置、种质资源库及其转移日志、设备/承载物/商店/堆叠/产品效果等）。
- 变更范围核查：仅修改 `AGENTS.md`、`Docs/API.md`、`Docs/ARCHITECTURE.md`、`Docs/BASE_DESIGN.md`、`Docs/EXTENSIONS.md`、`Docs/MULTIPLAYER.md`、`Docs/Other/INTRODUCTION.md`、`Docs/PERSISTENCE.md`、`Docs/REQUIREMENTS.md`、`Docs/ROADMAP.md`、`Docs/TESTING.md`、`StardewGenetics.Base/README.md`、`StardewGenetics.Host/Docs/MODULES.md` 共 13 个现有文档；未修改任何生产源码、测试源码、构建配置或实际玩法配置，未新增文档或调整文档目录结构，未修改 0.8.x 冻结源码/玩家指南/Changelog/Nexus 资料。
- 自审检查项：已核查需求完整性（BASE_DESIGN 覆盖总体原则、官方遗传资源、繁殖/家系/堆叠、种质资源库、传统育种、图鉴/检测、科研技能职业、遗传工程、品鉴、NPC 偏好/委托、经济/加工、品种登记、成长平衡、入口/设备/引导、UI、配置/兼容、暂缓与待确认）；文档架构定位一致（Base=官方基础拓展包（Official Base Expansion），与其他玩法拓展包同级，是 Core/Host 使用者而非通用玩法框架；取消 B0.4 独立通用持久化/多人基础设施计划）；开发阶段与依赖明确（B0.5 最小打包安装与既有集成验证，B1–B10 玩法阶段及依赖）；已确认需求与候选数值区分（所有数值/概率/等级门槛/配方/内容清单标注非最终平衡）；当前实现与未来计划状态区分（B0.1–B0.3-R1 自动化候选记录保留，玩法全部未实现，本轮文档收敛不表示玩法实现）；遗传身份/事务/多人/持久化边界一致（受保护实体与遗传材料经 Host 权威操作，Base 持久化不得成为第二权威来源，知识农场共享与个人经验按贡献结算，RealRemoteWritesEnabled=false 保持）；保留真实游戏、真实 Content Patcher、StardewUI Continued 渲染/输入/分屏、Harmony 回滚与双机联机验证门禁及 B0.3 后续验证步骤。
- 本轮未运行生产测试或构建（仅文档任务，按用户要求不重复运行）；既有自动化基线保留为 Production Tests 916/916、Base Tests 36/36、Core/Host/Base/解决方案 Release Rebuild 0 警告/0 错误（均来自 B0.3-R1，不代表真实游戏验收）。
- `git diff --check`：通过（仅 Git 提示部分文件 LF 将在下次 Git 处理时替换为 CRLF，无空白/冲突标记错误）。最终变更范围核查：`git status --short`/`git diff --name-only` 仅上述 13 个文档文件，无源码、测试或配置修改。
- 未执行 commit、push、reset、restore、clean；未查询 GitHub Actions；未合并 master 或发布版本。

### B0.5 自动化与打包验收结果（2026-12-17）

起始状态：实际 HEAD `1c239620f5c4733b29e5c9d4c86110a98a719717`，分支 `feature/core-extraction-opencode`，任务开始时 `git status` 工作区干净；已读取根目录 AGENTS.md。本轮未启动真实游戏、未访问或修改游戏 Mods 目录/正式存档、未查询 GitHub Actions。

现有能力复用与最小新增：
- 复用 `StardewGenetics.sln`、Core/Host/Base 项目配置与 ModBuildConfig 4.4.0 的 Release 构建输出，保持 `EnableModDeploy=false`/`EnableModZip=false`，不自动部署到游戏目录。ModBuildConfig 按项目生成 zip 无法直接形成 Host+Base 统一安装包，且其 `ProjectVersion` 默认取 MSBuild `Version`（原为 `1.0.0`），故仅新增最小维护脚本 `scripts/package-dev.ps1`，并将 Host/Base 工程 `<Version>` 对齐 manifest 版本 `0.1.0-alpha`。
- 新增 `StardewGenetics.Base/Tests/B05PackagingTests.cs` 2 项静态契约测试：Host manifest/工程独立分发边界（无 Dependencies/UpdateKeys/Base 引用、启用 Harmony、Core 随 Host 输出、版本与 manifest 一致）与打包脚本白名单/禁止文件/不部署游戏目录契约。

打包命令与产物：
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\package-dev.ps1
```
- 脚本先以同一基线执行 `dotnet build StardewGenetics.sln -c Release -t:Rebuild -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false`，再按严格白名单组装 `out/StardewGenetics.Dev/` 并生成 `out/StardewGenetics.Dev-0.1.0-alpha.zip`（构建与 zip/目录条目均只含以下文件）：
  - `StardewGenetics.Host/`：`manifest.json`、`StardewGenetics.Host.dll`、`StardewGenetics.Core.dll`、`StardewGenetics.Host.deps.json`
  - `StardewGenetics.Base/`：`manifest.json`、`StardewGenetics.Base.dll`、`StardewGenetics.Base.deps.json`、`assets/genetics.json`、`assets/views/GeneticsBrowser.sml`、`i18n/default.json`、`i18n/zh.json`
- 脚本校验：Host/Base manifest 版本一致且等于工程 `Version`、Host 无模组依赖、Base 必需依赖 `StardewGenetics.Host` 与 `focustense.StardewUI`（最低 `0.6.4-unofficial-mushymato.1`）且仅此两项、Host 输出 `StardewGenetics.Core.dll` 与 Core Release 构建输出 SHA-256 一致、目录与 zip 文件清单精确匹配、禁止旧 `StardewGenetics.dll`、测试程序集、PDB、Host 输出 Base 程序集、Base 输出 Host/Core 程序集及第三方程序集。第三方依赖（StardewUI Continued、可选 Content Patcher）不随包分发。

本地实测命令与结果：
- `dotnet test StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj -c Release -p:IncludeLegacyReference=false` → 916/916 通过（0 失败、0 跳过；测试工程保留 3 个既有 warning）。
- `dotnet test StardewGenetics.Base/Tests/StardewGenetics.Base.Tests.csproj -c Release -p:IncludeLegacyReference=false` → 38/38 通过（0 失败、0 跳过；保留原 36 项 + 新增 `B05PackagingTests` 2 项）。
- `dotnet build StardewGenetics.sln -c Release -t:Rebuild -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false` → Core/Host/Base 全部成功、0 警告、0 错误。
- `powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\package-dev.ps1` → 构建成功、0 警告、0 错误，`Package layout validation passed.`；目录 `out/StardewGenetics.Dev/` 共 11 个文件，zip `out/StardewGenetics.Dev-0.1.0-alpha.zip` 11 个条目且使用正斜杠。
- `git diff --check` → 通过（无空白错误/冲突标记）。

以上仅为纯逻辑/静态/构建与打包文件验证，不证明 SMAPI 真实加载、依赖缺失/不兼容实机行为、真实 Content Patcher 时序、StardewUI Continued 渲染/输入/本地化/分屏、Harmony 回滚或真实存档/双机联机；`RealRemoteWritesEnabled=false` 保持，相关实机门禁全部保留。未修改生产 Core/Host 源码、公共 API 契约或遗传规则。

### B0.5-R1 Host API 暴露缺陷修复与自动化验收结果（2026-12-17）

真实游戏日志（B0.5 安装包实机启动）：
- `[SMAPI] Stardew Genetics Host (Development) provides an API instance with a non-public type. This isn't currently supported, so the API won't be available to other mods.`
- `[Stardew Genetics Base (Development)] Base initialization failed: MissingApi`

缺陷与实际调用链：Host `ModEntry.GetApi()` 返回 `startup`（实际类型 `StartupApi`），而 `StartupApi` 原声明为 `internal sealed class`，SMAPI 因 API 实例类型非公开拒绝暴露，Base 获取 Host API 得到 `null` 并报 `MissingApi`。核查 HEAD `0734afd4` 后确认现有公共 `IGeneticsHostApi` 契约、权限、事务及初始化逻辑无需改动。

修复：仅将 `StardewGenetics.Host/StartupApi.cs` 中的 `StartupApi` 改为 `public sealed class`，保留 `internal` 构造函数与全部 `internal` 生命周期/通知方法，不改变现有公共 API 契约、权限、事务及初始化逻辑，不新增通用 API 包装层，未修改存档格式，`RealRemoteWritesEnabled=false` 保持。

回归测试：`StardewGenetics.Core/Tests/Production/A6ExtensionAndHostApiTests.cs` 新增 `HostApiImplementationTypeIsPubliclyVisibleWithInternalLifecycle`，验证 `StartupApi` 实际实现类型公开可见（`IsPublic`/`IsVisible`/`sealed` 且实现 `IGeneticsHostApi`），同时验证构造函数与生命周期/通知方法保持 internal 非公开。

本地实测命令与结果（未启动真实游戏、未修改游戏 Mods 目录或存档、未查询 GitHub Actions）：
- `dotnet test StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj -c Release -p:IncludeLegacyReference=false` → 917/917 通过（0 失败、0 跳过；测试工程保留 3 个既有 warning）。
- `dotnet test StardewGenetics.Base/Tests/StardewGenetics.Base.Tests.csproj -c Release -p:IncludeLegacyReference=false` → 38/38 通过（0 失败、0 跳过）。
- `dotnet build StardewGenetics.sln -c Release -t:Rebuild -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false` → 0 警告、0 错误。
- `powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\package-dev.ps1` → 重新生成 `out/StardewGenetics.Dev/` 与 `out/StardewGenetics.Dev-0.1.0-alpha.zip`，`Package layout validation passed.`。

待用户实机复验：使用重新生成的安装包替换隔离 Mods 目录中的 Host/Base 后重新启动游戏，确认 SMAPI 不再输出 `provides an API instance with a non-public type`，Base 不再报 `Base initialization failed: MissingApi`，并出现 `Host API acquired`、启动注册、Host 初始化冻结及 `Base runtime foundation initialized with frozen official genetic content` 日志；随后继续执行下方 B0.5 综合真实游戏验收步骤。自动化通过不等同于实机验收通过。

### B0.5 综合真实游戏验收步骤（整合 B0.1–B0.3-R1，待用户执行）

以下为一次集中验收清单，复用上文 B0.1/B0.2/B0.3 的详细步骤与 Content Patcher 探针包示例（不重复维护多份方案）。在隔离 Mods 目录与隔离存档中执行，不修改正式 Mods 目录或正式存档，不开启 `RealRemoteWritesEnabled`。基准环境记录：Stardew Valley 1.6.15、SMAPI 4.5.2、StardewUI Continued 0.6.4-unofficial-mushymato.1（`focustense.StardewUI`，Nexus 43861，独立安装）、可选 Content Patcher 2.9.1（`Pathoschild.ContentPatcher`）。将 `out/StardewGenetics.Dev/` 内容（或解压 `out/StardewGenetics.Dev-0.1.0-alpha.zip`）放入隔离 Mods 目录；不向 `StardewGenetics.Base/` 复制 Host/Core/StardewUI 程序集。

1. **基础加载与安装组合**（对应 B0.1/B0.3 步骤）：
   - 仅放置 `StardewGenetics.Host/`：启动后 Host 正常初始化冻结、无 manifest 缺失/异常；Base 未加载且不影响 Host；进入隔离存档、返回标题、重新进入存档无异常。
   - 放置 `StardewGenetics.Host/`、`StardewGenetics.Base/` 并独立安装 StardewUI Continued：SMAPI 识别全部模组，且不再出现 `provides an API instance with a non-public type` 警告；日志包含 Base entry loaded、StardewUI Continued API acquired 与视图目录注册、Host API acquired（`0.2.0-alpha`、能力位完整）、startup registration callback entered before rule freeze、Host 初始化的 content revision/rules fingerprint、`Base runtime foundation initialized with frozen official genetic content`，Base 不出现 `Base initialization failed: MissingApi`；进入存档后出现 `Host save session changed: Available` 与 `Base save-level foundation ready`；隔离存档使用后无未预期库存/Crop/遗传材料修改（Base 官方正式资源会参与原版常规作物生命周期，禁止正式存档）。
   - 移除 Host 仅保留 Base：SMAPI 报告 `StardewGenetics.Host` 必需依赖缺失并跳过 Base，不出现 Base 成功日志或未处理异常。
   - 移除 StardewUI Continued：SMAPI 报告 `focustense.StardewUI` 必需依赖缺失并跳过 Base，Host 独立运行；若绕过 manifest 令 API 缺失，Base 记录 UI 初始化失败诊断并停止初始化，不报告成功。
   - 安装不兼容版本（如原版 StardewUI 0.6.1 或低于最低版本，或构造 Host API 版本/能力不匹配）：SMAPI 或 Base 日志明确给出最低版本/Nexus 43861/API 版本或能力诊断并拒绝初始化，不产生虚假成功状态；无法在实机构造的场景记录为待验证。
   - 返回标题并重新进入存档（重复多次）：无重复 Entry 加载/注册/事件订阅；存档级状态释放后重新就绪；Host 既有保存与事务门禁不变。

2. **Content Patcher 可选路径**（对应 B0.2 步骤 2–7 与探针包示例）：
   - 未安装 Content Patcher：Host 正常初始化冻结，Base 官方内容加载，无等待超时错误。
   - 安装 Content Patcher 并使用 B0.2 的隔离探针包通过 `EditData` 修改 `StardewGenetics.Base` 条目 `Version`（`1.1.0`→`1.1.1`）：Content Patcher 无错误；Host 日志的 Content revision 相对未打补丁时变化；规则仍可冻结并保留 46 种官方物种及完整性状。
   - 官方与第三方内容共存：探针包 `Entries` 添加独立所有者合法内容或放置第三方 Host 自有内容包 `genetics.json`，确认两类资源均可查询、无重复/覆盖错误。
   - 就绪与冻结时序：日志顺序为 Content Patcher 就绪后 Host 读取最终资产、执行启动注册回调并冻结、运行时补丁安装完成后才发布 `RegistrationCompleted`；未就绪/读取失败时等待至超时后安全拒绝且不冻结未确认资产。
   - 非法内容与冻结后失效：提供重复所有者/映射冲突/无效 Schema 或缺失所需内容时 Host 记录 `Content error`/初始化失败且 Base 不报告成功；冻结后使资产失效仅出现 `was invalidated after rules froze; frozen definitions remain unchanged until the next game launch.` 警告，无重复注册或规则/材料修改。

3. **StardewUI Continued 与只读浏览器**（对应 B0.3 步骤 2–7）：
   - 隔离存档内执行 `sg-genetics-browser`：菜单真实渲染，物种列表来自冻结目录（包含 46 种官方常规作物，含草莓/葡萄进阶详情及花卉颜色性状）；选择物种更新详情（结构/染色体/位点/等位基因/绑定/性状/繁殖/发育/指纹）；列表与详情可滚动；Esc/关闭按钮/右键或手柄返回可关闭。
   - 英文与简体中文界面/物种名称正常；未本地化第三方物种回退稳定标识；第三方内容可展示；空目录显示本地化空状态。
   - Host 未冻结/菜单已占用/不可用状态下打开被明确拒绝并记录日志；重复打开关闭、返回标题后重新进入无重复菜单/订阅。
   - 不同分辨率缩放与分屏：每屏菜单状态互不关闭/释放/阻止，返回标题只释放当前屏幕控制器；无网络写入或对 Host 事务影响（有条件时验证主/客机）。

4. **安全与失败边界**：
   - 初始化失败（非法内容、依赖/API 不兼容、资产加载失败）不得发布成功状态或 `RegistrationCompleted`。
   - 若可构造 Harmony 部分补丁安装失败（或核对启动失败日志与代码路径），确认既有回滚机制执行、运行时就绪状态不残留且无成功日志；无法实机构造时标记待验证。
   - 全流程不出现非预期遗传材料、库存、Crop 或存档修改；不改变 Host 既有存档与事务安全门禁；日志确认 `RealRemoteWritesEnabled=false`。
   - 记录每次场景的游戏/SMAPI/模组版本、安装文件清单、SMAPI 日志证据与结果；未执行或失败项标记待验证/失败，不以自动化、构建或打包通过替代。真实双机联机与保存持久化门禁继续保留。

### B1 自动化验收结果（2026-12-17，自动化验收候选）

起始状态：实际 HEAD `baa3560cca91148c98f67da65dcfabfd9df8adf9`，分支 `feature/core-extraction-opencode`，任务开始时 `git status` 工作区干净；已读取根目录 AGENTS.md。未启动真实游戏、未修改游戏 Mods 目录或存档、未查询 GitHub Actions、`RealRemoteWritesEnabled=false` 保持。

定向调查与实现：
- 只读解析本地 Stardew Valley 1.6.15 的 `Content/Data/Crops.xnb`、`Objects.xnb`、`GiantCrops.xnb`：共 50 条 Crops 记录，排除四季野生种子 495–498 与混合种子 770 后 46 种常规作物；覆盖普通单次/再生/花卉/多产量/镰刀/特殊副产物/巨型作物关联/咖啡豆同种子收获物/葡萄野生与栽培共享物品身份/稻田与棚架作物等差异，所有种子、植株与收获物 ID 以实际游戏数据为准。
- 官方资产 `StardewGenetics.Base/assets/genetics.json` 替换为正式资源库：46 物种、3 套结构规范、16 个 Base 效果、53 条性状规则、11 条剂量规则、88 条突变规则、3 条成熟稳定性门槛、13 条互作规则、46 条发育规则、92 条繁殖规则（B1-R1 增加 46 条同物种异交/授粉规则后当前为 138 条）与 229 条唯一游戏映射；版本 `1.1.0`；全部初始基因型、初始群体、位点/等位基因引用及加权分布经 Core 注册/冻结校验。
- 进阶作物确定为草莓（四倍体、4 染色体、13 位点、剂量/相位互作/稀有高糖等位基因 `Sx` 与产量-价值取舍）和葡萄（三倍体、3 染色体、12 位点、剂量/相位互作/稀有麝香等位基因 `Mu`、产量-甜度稀释、冷抗与三倍体自交 2～4 倍性后代）；仅此两种使用非二倍体与进阶结构规范。
- Host 新增 `HostEffectContracts`（`StardewGenetics.Host.effect.growth_speed` 与 `flower_color` 的效果定义、执行契约与纯意图处理器），由 `StartupApi.Complete` 在回调与冻结前注册；Host 现有 `SmapiGrowthHook`/`SmapiFlowerColorHook`/收获花色规划因此可对官方性状兑现，并避免花卉映射进入收获门禁后被阻断。未修改 Core 遗传规则、公共 API 版本/签名、存档格式或依赖。
- 九大类性状与用途已定义；当前实际兑现：成熟突变/稳定性门槛（Core + Host 成熟事务）、自然授粉/克隆（Core + Host 现有入口）、生长初速与花色（Host 现有钩子 + 新效果契约）；其他生产/感官/营养/加工/抗逆/外观光泽仅定义与表型计算，待 B5–B9 对应玩法兑现（B4 已兑现传统育种/实验植株生命周期部分）。
- 始祖默认回退与加权初始群体已配置；Host 仅支持库存映射种子/指定无性收获物与机器输入始祖登记，无法可靠区分商店/掉落/锄地/宝箱/奖励来源，未伪造来源分布或来源识别。稀有等位基因仅由合法成熟突变方向获得且不在初始群体。
- 未解决/保留门禁：巨型作物（花椰菜/甜瓜/南瓜/霜瓜/齐瓜）完整遗传支持尚未实现（B1-R2 已按用户确认的初版临时兼容策略增加 Host 形成门禁，移除受管理 Crop 的原版巨型化路径，未受管理候选保持原版机制）；种子制造机特殊产出（混合种子/远古种子）保持原版未绑定；非存活/异常子代播种门禁缺失（B1-R1 已修复）；来源识别与高级效果兑现为后续能力缺口；所有数值为初版候选，真实游戏效果与平衡集中至 B10 与玩家预览阶段验证。
- 本地化与测试：Base `i18n/default.json`/`zh.json` 补齐 46 种官方物种名称；浏览器测试覆盖官方全量物种、草莓/葡萄进阶详情与郁金香花色性状；“最小样本”仅保留为隔离测试数据（`B02ContentFrameworkTests.SamplePackJson`），未删除原有有效框架覆盖。

本地实测命令与结果：
- `dotnet test StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj -c Release -p:IncludeLegacyReference=false` → 917/917 通过（0 失败、0 跳过；保留 3 个既有测试工程 warning）。
- `dotnet test StardewGenetics.Base/Tests/StardewGenetics.Base.Tests.csproj -c Release -p:IncludeLegacyReference=false` → 48/48 通过（0 失败、0 跳过）。
- `dotnet build StardewGenetics.sln -c Release -t:Rebuild -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false` → Core/Host/Base 全部成功、0 警告、0 错误。
- `powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\package-dev.ps1` → 构建成功、0 警告、0 错误，`Package layout validation passed.`，`out/StardewGenetics.Dev/` 与 `out/StardewGenetics.Dev-0.1.0-alpha.zip` 均包含新 `assets/genetics.json`。
- `git diff --check` → 通过。

测试覆盖补充：`B1OfficialContentTests` 9 项及浏览器扩展覆盖 46 种作物覆盖/229 条映射唯一性、合法基因型/位点/等位基因/染色体/倍性/发育/繁殖/复杂度约束、九大类性状表达与数值边界、Host 效果契约计划、进阶剂量/相位/取舍/稀有等位基因、始祖权重/回退/确定性/身份不重抽、突变范围与稳定性门槛、有性繁殖与克隆、内容修订/冻结/有效规则指纹、冻结后拒绝修改、官方与第三方共存及官方资源不泄漏到空运行时；`GeneticsBrowserTests` 增加进阶物种/花色详情渲染测试。以上为纯逻辑/内存/静态/构建与打包验证，不证明真实游戏效果、真实 Content Patcher/StardewUI 加载、实体兼容、存档或联机行为。按用户确认的集中验收策略，B1–B9 以阶段自动化测试、构建、打包及自审为主，仅在明确阻塞性问题或自动化无法覆盖关键风险时提前专项实机验证；B0.5 剩余实机验收及 B1 游戏效果实机验收集中至 B10 与综合发布准备，并增加玩家预览测试及反馈阶段（第三方兼容、联机及分屏、长期存档及性能、平衡与节奏、UI 易用性、异常边界）。延期不等于验收通过，玩家测试不替代必要发布安全验证。

### B1-R1 自然授粉与遗传生命周期定向收敛自动化验收结果（2026-12-17，自动化验收候选）

起始状态：实际 HEAD `8d719dd78bd603e5e96647dbe60a9bfe7fa8501d`，分支 `feature/core-extraction-opencode`，任务开始时工作区干净；未启动真实游戏、未修改游戏 Mods/目录或存档、未查询 GitHub Actions、`RealRemoteWritesEnabled=false` 保持。

定向修复与调查：
- 自然授粉：核查 `ReproductionMode`（SelfFertilization/CrossFertilization/Clonal）、`ReproductionEligibility`、`PollinationService.Transfer` 及 `ModEntry.EnsurePollinationCycle`。既有契约可同时注册自交与异交规则，但 Host 要求唯一授粉规则且在自交模式强制 recipient 为供体。保留 46 种作物既有自交/授粉与克隆规则，为每个物种增加一条 `CompatibleSpecies=[]` 的同物种异交/授粉规则（不开放跨物种）；新增纯逻辑 `NaturalPollinationRuleSelector`，按各规则合法候选权重在自交/异交规则间选择，保留自身候选、九宫格候选及候选权重；`ModEntry.EnsurePollinationCycle` 使用每周期确定性宿主随机源选择规则后仍走同一 `PollinationPreparation`/`PollinationFertilizationPreparation` 与 Core 传粉凭证、受精凭证、周期幂等及恢复路径。当前新 Host 无蜂房权重/天气概率实现，未新增或移除相关规则；Core 传粉/受精算法与恢复系统未重建。
- 非存活子代种植门禁：核查 `PlantingPreparation`、`SmapiPlantingSlotPreparation`、`SmapiPlantingTransaction`、`HostRemoteFieldService` 及授粉子代交接路径；确认合法但 `DevelopmentRules.Evaluate(...).Viable=false` 的种子原先可进入种植候选事务。`PlantingPreparation` 新增必需 `DevelopmentRules` 依赖并在候选事务中拒绝非存活材料，Host 本地/远端种植传入现有 `core.Development`；只检查存活，不检查育性，可存活但不育材料仍可种植；拒绝发生在事务准备阶段，不创建候选/不扣种子，既有数量守恒、恢复及遗传/发育规则不变。
- 巨型作物调查（后续由 B1-R2 处置）：通过本地游戏程序集 IL 核查，`Crop.newDay` 调用 `Crop.TryGrowGiantCrop`；成功时直接对 3×3 `HoeDirt.crop` 调用 `set_crop(null)` 并在 `resourceClumps` 添加未绑定 `GiantCrop`，未触发 Host 的 `destroyCrop`/工具移除钩子或任何 Core 事务。已映射的花椰菜/甜瓜/南瓜/霜瓜/齐瓜形成巨型作物后会遗留 Core `core.active` 孤立植物材料、巨型产物保持原版未绑定；`InventoryScan` 对未出现在观察视图中的活跃材料不报错（`MatchesLifecycle` 允许额外材料），因此不会立即产生库存投影拒绝，但存在长期生命周期/资源一致性缺口。安全修复若阻止已映射作物巨型化会改变原版玩法；若将 3×3 移除与巨型产物登记纳入权威事务则需新增多实体事务/恢复能力，属于较大扩展；B1-R1 未实施更改，随后按用户确认的初版临时兼容策略由 B1-R2 实施 Host 形成门禁。

新增/回归测试：
- `StardewGenetics.Core/Tests/Production/B1R1NaturalPollinationTests.cs` 3 项：仅自身候选选择自交并验证传粉/受精凭证、恢复、重复传粉 Reused、重复受精拒绝与子代登记幂等；自身与不同基因型相邻亲本同时存在时按权重可实际选择异交规则、供体花粉进入子代且凭证可恢复；不兼容异种亲本不可参与、仅不兼容候选提交无供粉终止凭证且自身仍可自交。`PollinationPreparation`/`PollinationFertilizationPreparation` 仍由 Core 原有事务与凭证保护。
- `PlantingPreparationTests` 扩展：新增非存活种子（1/3 粒堆叠）拒绝、事务存储零修订/不扣种子/不创建凭证；可存活但不育三倍体种子仍可种植且堆叠拆分数目守恒、候选记录可恢复；原有 1/5 粒种植继承测试保留。
- `HostRemoteFieldTransactionTests` 增加非存活种子远端种植拒绝测试：在授权前拒绝、客机种子未扣、Host 地块未创建 Crop、Core 修订不变；Base 官方资源测试更新为每物种 3 条繁殖规则并校验同物种异交配置。

本地实测命令与结果：
- `dotnet test StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj -c Release -p:IncludeLegacyReference=false` → 924/924 通过（0 失败、0 跳过；保留 3 个既有测试工程 warning）。
- `dotnet test StardewGenetics.Base/Tests/StardewGenetics.Base.Tests.csproj -c Release -p:IncludeLegacyReference=false` → 48/48 通过（0 失败、0 跳过）。
- `dotnet build StardewGenetics.sln -c Release -t:Rebuild -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false` → Core/Host/Base 全部成功、0 警告、0 错误。
- `powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\package-dev.ps1` → 构建成功、0 警告、0 错误，`Package layout validation passed.`。
- `git diff --check` → 通过。

以上为纯逻辑/内存/静态、构建与打包验证，不证明真实游戏自然授粉九宫格/蜂房/天气行为、巨型作物实机表现、非存活种子实体种植 UI/提示、真实游戏效果或 B0.5 第三方集成；相关真实游戏与平衡验收仍集中至 B10 与综合发布准备及玩家预览阶段。巨型作物安全修复方案已由 B1-R2 按初版临时兼容策略实施；未开启远端写入、未进入 B2。

### B1-R2 巨型作物临时安全门禁自动化验收结果（2026-12-17，自动化验收候选）

起始状态：实际 HEAD `015161771a575cb2d22ef27c56d151927f4e81f3`，分支 `feature/core-extraction-opencode`，任务开始时工作区干净；未启动真实游戏、未修改游戏 Mods/目录或存档、未查询 GitHub Actions、`RealRemoteWritesEnabled=false` 保持。

调用链与最小门禁：
- 原版调用链：`Crop.newDay` → `Crop.TryGrowGiantCrop(bool, Random)`（`public virtual`）→ 使用 `Crop.TryGetGiantCrops` 取得匹配 `GiantCropData` 候选尺寸（`TileSize`），按 `Crop.tilePosition` 检查候选范围并可能在成功后直接清空 `HoeDirt.crop` 与添加未绑定 `GiantCrop`；该路径绕过 Host Crop 移除联合事务，是 B1-R1 已确认的遗留风险。
- Host 新增 `SmapiGiantCropHook` 并在 `ModEntry.InitializeHost` 的 Harmony 安装区注册：在 `Crop.TryGrowGiantCrop(bool, Random)` 前置拦截；对原版 `TryGetGiantCrops` 返回的每个候选定义，使用候选 `TileSize` 与 `Crop.tilePosition` 扫描候选矩形内所有 `HoeDirt` 的 Crop，只要任一 Crop 的 `modData` 含 `StardewGenetics.Host/material` 遗传绑定，就将 `__result=false` 并返回 false 跳过原版方法；候选矩形内不存在受管理 Crop 时返回 true，保持原版巨型作物形成机制。未受管理与受管理 Crop 相邻但不在同一候选矩形内时仍保持原版行为。
- 新门禁仅做只读检查与原版返回结果拦截：不删除、修改、拆分、重新登记或绑定遗传材料，不修改 Core 遗传规则/事务/存档格式/公共 API，不影响成熟、自然授粉、收获及再生路径。属于用户确认的初版临时兼容策略，完整巨型作物遗传支持留待未来独立拓展，不开发巨型作物遗传系统或扩大事务架构。
- 纯逻辑判定抽离为 `HostGiantCropGate.ShouldBlock(width, height, isManaged)`：候选范围和坐标谓词由 Hook 提供，单元测试可独立覆盖受管理/未管理/混合范围及无效数据 fail-closed。

新增/回归测试：
- `StardewGenetics.Core/Tests/Production/B1R2GiantCropGateTests.cs` 3 项（链接 `HostGiantCropGate.cs` 到 Production Tests）：`ManagedCandidateRangeBlocksGiantCropFormation` 遍历 3×3 全部九个受管理位置均阻止；`UnmanagedCandidateRangeKeepsVanillaGiantCropBehavior` 纯未管理候选保持原版；`MixedCandidateRangeWithAnyManagedCropBlocksGiantCropFormation` 验证仅边缘/中心受管理的混合候选阻止、候选范围外的受管理作物不影响未管理候选，以及 0 尺寸/空判定 fail-closed。

本地实测命令与结果：
- `dotnet test StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj -c Release -p:IncludeLegacyReference=false` → 927/927 通过（0 失败、0 跳过；保留 3 个既有测试工程 warning）。
- `dotnet test StardewGenetics.Base/Tests/StardewGenetics.Base.Tests.csproj -c Release -p:IncludeLegacyReference=false` → 48/48 通过（0 失败、0 跳过）。
- `dotnet build StardewGenetics.sln -c Release -t:Rebuild -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false` → Core/Host/Base 全部成功、0 警告、0 错误。
- `powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\package-dev.ps1` → 构建成功、0 警告、0 错误，`Package layout validation passed.`。
- `git diff --check` → 通过。

以上为纯逻辑/静态、构建与打包验证，不证明真实游戏 `Crop.TryGrowGiantCrop` Harmony 拦截、实际巨型作物形成概率、成熟/授粉/收获/再生实机流程或存档行为；真实游戏验证与 B10 实机验收门禁保留，未开启远端写入、未进入 B2。

### B2 遗传信息、图鉴、可见性及配置自动化验收结果（2026-12-17，自动化验收候选）

起始状态：参考基线 HEAD `cc879ca4e0ca1612dc177feb6c6f32766bb9a86b`（实际开工时复核 HEAD 与分支 `feature/core-extraction-opencode`、工作区干净）；未启动真实游戏、未修改游戏 Mods 目录或正式存档、未查询 GitHub Actions、未提交或推送、`RealRemoteWritesEnabled=false` 保持、未进入 B3。

实现与测试覆盖（对照 B2 要求）：
- Host 只读实体查询：`IGeneticsHostEntityInspection.InspectEntity(ownerId, entity)` + `HostMaterialEntityLookupLogic`（绑定/存档/材料/状态/数量/显式映射校验）与 `ModEntry` 主玩家只读快照缓存（提交/保存代次失效、真实 Crop 存活校验）；`B2MaterialEntityInspectionTests` 3 项覆盖有效 Item/Plant、普通无绑定物品、无效/跨存档/缺失/非活跃/数量不符/映射不符、无处理器/异常/未初始化/未授权/所有者权限。非遗传物品保持原版提示（Base 呈现层 `Unbound/Unavailable` 返回空悬停摘要）。
- 信息可见性与四档科研难度：`GeneticsVisibility` 候选默认权限表及 `B2CodexDiscoveryTests`/`B2PresentationAndViewModelTests` 覆盖休闲/普通/困难/硬核差异、硬核隐藏完整基因型/染色体结构/倍性/家系世代/等位基因细节/精确表型数值与精确预测能力位；隐藏信息泄露防护覆盖悬停摘要、材料详情、图鉴条目与搜索文本（硬核下不包含倍性值、基因型组合、位点/等位基因参考与精确数值；不展示隐藏项目总数）。图鉴与诊断浏览器分离，B0.3 资源浏览器默认关闭。
- 自动发现与去重：`CodexDiscovery.Observe` 在接触/观察时记录物种、已观察表型性状及允许时倍性并去重；B2 不自动发现等位基因/基因型/检测结论（保持未知/未检测），无效材料/未知资源/非活跃材料不伪造发现；资源定义变化隐藏过期条目但保留已存知识；克隆掌握知识仅按规范化遗传等价继承、有性繁殖子代不继承（以 Core `Equivalent` 与签名一致性验证）；测试覆盖重复操作幂等。
- 配置、持久化与联机边界：`CodexSaveStateCodec` v1 确定性编码/严格版解码（损坏、缺失版本、未知版本、重复/非法结构拒绝）；`CodexSession` 主机权威写入/难度切换保知识、只读存档状态拒绝写入、客机只读及难度拒绝、快照版本/会话/修订/损坏校验与旧会话拒绝、`LoadGuest`/`Close` 存档隔离；`B2PersistenceAndSyncTests` 覆盖上述；`config.json` 本地偏好（默认快捷键/开关/诊断关闭，不含难度）与官方 JSON/存档状态边界由 `B2LocalizationAndAssetsTests` 检查。
- 正式 UI 与本地化：`Codex.sml`/`MaterialDetail.sml` + 原创像素精灵 `assets/sprites/codex.png/.json`；SML 绑定、`CodexViewModel` 分类/搜索/等级筛选/详情/难度切换（重建过滤且保留知识）/客机只读/本地偏好切换与属性通知由 `B2PresentationAndViewModelTests` 与 `B2LocalizationAndAssetsTests` 覆盖；英/中本地化键完全对应，覆盖全部 18 项效果、18 个位点、18 种花色值、四档难度、状态模板与全部 46 物种，且代码中的静态 UI 键均存在于两种语言。
- 新增专项测试：`B2CodexDiscoveryTests`、`B2PersistenceAndSyncTests`、`B2PresentationAndViewModelTests`、`B2LocalizationAndAssetsTests`（Base Tests 共新增 22 项，含既有测试按新确认能力/架构边界更新后的全部 70 项）与 Production Tests `B2MaterialEntityInspectionTests`（新增 3 项，共 930 项）；未删除既有测试、未弱化断言、未跳过用例。既有 `B02ContentFrameworkTests` 边界检查按架构允许 Base 使用 Harmony UI 钩子更新，`BaseHostApiContractTests` 增加 `EntityInspection` 必需能力位，`BaseArchitectureTests` 增加新视图/精灵/只读 Harmony 边界检查。

本地实测命令与结果：
- `dotnet test StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj -c Release -p:IncludeLegacyReference=false` → 930/930 通过（0 失败、0 跳过；保留 3 个既有测试工程 warning）。
- `dotnet test StardewGenetics.Base/Tests/StardewGenetics.Base.Tests.csproj -c Release -p:IncludeLegacyReference=false` → 70/70 通过（0 失败、0 跳过）。
- `dotnet build StardewGenetics.Core/StardewGenetics.Core.csproj -c Release --no-restore -t:Rebuild` → 0 警告、0 错误。
- `dotnet build StardewGenetics.Host/StardewGenetics.Host.csproj -c Release -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false` → 0 警告、0 错误。
- `dotnet build StardewGenetics.Base/StardewGenetics.Base.csproj -c Release -t:Rebuild -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false` → 0 警告、0 错误。
- `dotnet build StardewGenetics.sln -c Release -t:Rebuild -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false` → Core/Host/Base 全部成功、0 警告、0 错误。
- `powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\package-dev.ps1` → 构建成功 0 警告/0 错误，`Package layout validation passed.`；Base 包含 `assets/views/Codex.sml`、`assets/views/MaterialDetail.sml`、`assets/sprites/codex.png`、`assets/sprites/codex.json` 等新资源，不复制 Host/Core/StardewUI 程序集。
- `git diff --check` → 通过。

B10 与玩家预览阶段新增待验证清单（B2 范围，不因自动化通过而省略）：
1. 真实游戏加载与 Base/Host/StardewUI Continued 兼容（含无 Base、缺少/不兼容依赖、真实 Content Patcher、退出重进）；`SmapiTooltipHook` 对 `Object.getDescription`、`IClickableMenu.drawHoverText`/`drawToolTip` 的 Harmony 补丁在真实游戏与其他模组并存时无冲突/异常，普通物品提示完全保持原版。
2. 真实 StardewUI Continued 渲染、`<textinput>` 搜索绑定、按钮/滚动/焦点/关闭按钮、分辨率与 UI 缩放、手柄/键盘导航、分屏每屏菜单与详情替换原菜单操作体验；原创像素资源在真实游戏纹理管线中的加载与显示。
3. 实际种植/收获/商店/箱子/花盆等场景的悬停摘要、悬停物品/指针处作物/手持物品详情入口、图鉴分类/搜索/筛选/详情/难度切换/设置入口与帮助文本完整中英文表现；hardcore 等各难度的真实显示不泄露隐藏信息。
4. 存档保存/读回/多存档切换/ReturnedToTitle 的图鉴知识与难度隔离、损坏/未知版本数据保留原文且只读运行；确认 SMAPI 存档数据写入时机与真实游戏保存流程一致。
5. 真实多人联机（主机+客机）：Base `codex.sync`/`codex.request` 消息在连接/加载/重连/状态变化时的时序、客机只读快照校验与权限、客机不能伪造发现/修改难度、客机材料详情受限（Host 返回未授权）、分屏行为；当前环境无双机，保持门禁，不得宣称联机功能已验收。
6. 长期存档性能与数据增长（图鉴知识增长、悬停缓存/提交代次缓存、存档写入大小）、第三方内容物种/性状/角色缺省本地化回退与 UI 稳定性。
7. 真实游戏悬停/详情/种植/收获/繁殖事件与遗传知识获取、克隆继承、难度切换和预测展示的衔接（独立检测玩法已延期，B5.2-R 复用既有观察/继承能力；不将自动化知识继承测试描述为完整检测玩法或实机事件时序已验收）。

以上 B2 结果为纯逻辑/内存/静态、构建与打包自动化验证，不证明真实游戏 UI、Harmony、存档或多人联机已验收通过。

### B3 种质资源库与 B2 定向修复自动化验收结果（2026-12-17，自动化验收候选）

起始状态：实际 HEAD `1361ca5af029837de84cbc00c270ebac5c13583f`，分支 `feature/core-extraction-opencode`，工作区起始干净；未启动真实游戏、未修改游戏 Mods 目录或正式存档、未查询 GitHub Actions、未提交或推送、`RealRemoteWritesEnabled=false` 保持、未进入 B4。

实现与测试覆盖（对照 B3 要求）：
- **B3-P 前置修复**：`SaveRetryGate`/`CodexRuntime.OnSaving` 覆盖图鉴保存失败保留待保存状态、日志抑制、300 tick 有界重试与成功后清除；`HoverTracker` 改按游戏节拍过期并支持清除，`LiveInspectTarget` 校验最近悬停物品仍在可见容器/手持位置，`InspectCache`/`InspectItemSignature` 按物品签名、Host `InspectionRevision` 与共享状态版本失效，Host `InspectEntity` 缓存随提交/保存代次失效；`B3PRegressionTests` 5 项回归通过。
- **Host 权威存储与规划（B3-A/B/C）**：`HostGeneBank.cs`（状态/编解码/不变量/联合地址与观察/快照/请求指纹/确认令牌/事件载荷/规划器）与 `HostGeneBankIntentValidation.cs`、`HostGeneBankService.cs`/`HostGeneBankRuntimeAdapter`；`B3GeneBankStateTests` 7 项覆盖编解码确定性/非法/重复/绑定键拒绝、扩展版本/保留损坏载荷、材料/状态/数量/孤立/映射不变量、地址/观察/快照构建、请求指纹/确认令牌、500 记录规模；`B3GeneBankPlannerTests` 18 项覆盖整叠/部分存入身份与模板保留、拒绝无效/过期/跨存档/不支持/数量/容量、整叠/部分空槽取出、兼容堆叠整叠/部分合并、家系混合确认令牌与篡改/过期、自动目标与无空间、保护记录手动确认/剩余保护、记录合并数量守恒/模板/保护、混合/保护合并、溢出/模板/遗传不相容、保护切换 Core-only/NoChange/过期/缺失、连续事务数量守恒；`B3GeneBankRecoveryTests` 7 项覆盖存入/取出/合并规范计划识别与篡改拒绝、提交确认与不匹配拒绝、统一 `TryConfirmJointCommit` 无作物地块确认、未应用回滚、保护 Core-only 回执与后续日志确认及篡改回执拒绝；既有 Host 联合事务故障注入/保存门禁/恢复回归全量通过。
- **Host 公共 API 与权限**：`StartupApi` 实现 `IGeneticsHostGeneBank`、`HostApiCapabilities.GeneBank`、`HostOperationStatus.ConfirmationRequired` 与 `InspectionRevision` 默认实现；`B3GeneBankHostApiTests` 4 项覆盖能力/所有者/初始化/角色/存档/读/异常安全、操作权限门禁、请求 ID/内容幂等与冲突、确认结果不缓存与确认后复用、恢复结果缓存、修订默认/异常。
- **Base 呈现、收藏与玩法（B3-D/E/F）**：`GeneBankFavorites.cs`、`GeneBankPresentation.cs`、`GeneBankGuestSync.cs`、`GeneBankViewModels.cs`、`GeneBankRuntime.cs`、`CodexRuntime`/`ModEntry`/`GeneticsBrowserUi`/`BaseConfig`/`BaseHostApiContract` 接入；Base 自动发现联动仅调用 B2 `ObserveMaterial`（不新增 B5 检测）；`B3GeneBankPresentationTests` 6 项覆盖普通/困难/硬核可见性、未检测基因型不进入分组/搜索/比较、四档权限一致、主机过滤共享快照与客机会话版本/会话/修订/重复/载荷校验、隐藏字段不进入共享序列化、收藏按玩家/存档隔离与失效引用清理；`B3GeneBankViewModelTests` 9 项覆盖收藏个人隔离/收藏视图存入自动收藏、一键存入部分成功与恢复停止、保护手动确认/取消/过期、按数量取出校验、批量低品质优先/跳过保护/满包停止、批量混合确认取消与确认继续的已完成/剩余一致、一键合并跳过保护与不相容/支持混合确认/取消保留进度、保护切换与客机只读/收藏、待确认阻塞、233 条记录分页/多筛选/搜索/分组/排序/比较/批量；`BaseHostApiContractTests` 增加 `GeneBank` 必需能力位。
- **Base 正式 UI、配置与本地化（B3-G）**：`assets/views/GeneBank.sml`（背包区/分页列表/视图与筛选/搜索/详情/比较/数量/收藏/保护/批量/确认/只读与状态）、`Codex.sml` 图鉴入口、`assets/sprites/codex.png/.json` 扩展 `bank/favorite/protected/merge` 图标、完整英/中 `i18n` 种质库键与 `OpenGeneBankKey` 默认 F9/`sg-bank`；`B3GeneBankLocalizationAndAssetsTests` 3 项覆盖代码使用键与中英键完整对应/无空值、ViewModel 公共方法/属性与 SML 绑定、打包/工程/精灵/视图资源与快捷键不冲突；`BaseArchitectureTests`/`B05PackagingTests`/`B2LocalizationAndAssetsTests` 按新资源/能力更新并通过。

本地实测命令与结果：
- `dotnet test StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj --no-restore` → 966/966 通过（0 失败、0 跳过；保留 3 个既有测试工程 warning）。
- `dotnet test StardewGenetics.Base/Tests/StardewGenetics.Base.Tests.csproj --no-restore` → 94/94 通过（0 失败、0 跳过）。
- `dotnet build StardewGenetics.Core/StardewGenetics.Core.csproj -c Release --no-restore -t:Rebuild` → 0 警告、0 错误。
- `dotnet build StardewGenetics.Host/StardewGenetics.Host.csproj -c Release --no-restore -t:Rebuild -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false` → 0 警告、0 错误。
- `dotnet build StardewGenetics.Base/StardewGenetics.Base.csproj -c Release --no-restore -t:Rebuild -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false` → 0 警告、0 错误。
- `dotnet build StardewGenetics.sln -c Release --no-restore -t:Rebuild -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false` → 0 警告、0 错误。
- `powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\package-dev.ps1` → 构建成功 0 警告/0 错误，`Package layout validation passed.`；Base 包含 `assets/views/GeneBank.sml`、扩展 `codex.png/.json`、本地化与 `assets/genetics.json`，不复制 Host/Core/StardewUI 程序集。
- `git diff --check` → 通过。

B10 与玩家预览阶段新增待验证清单（B3 范围，不因自动化通过而省略）：
1. 真实游戏中种质库存入/取出/指定数量/批量/一键存入/一键合并/保护切换/收藏与边界（满包、最大堆叠、不同品质/花色/非遗传 ModData、家系混合确认与拒绝、受保护材料、损坏/过期修订、恢复门禁）以及真实背包/游标交互。
2. 真实 StardewUI Continued 渲染 `GeneBank.sml`：页签/筛选/搜索输入/滚动/按钮/确认提示/详情与比较/背包区域布局、分辨率与 UI 缩放、手柄/键盘导航、分屏每屏控制器与资源加载；确认自定义 SML 事件绑定（`this`/根方法）与真实框架行为一致。
3. 真实存档保存/读回/切换存档/ReturnedToTitle 下种质库与收藏隔离、Host 检查点扩展与恢复日志真实落盘、损坏/中断恢复；确认 SMAPI Saving/Saved 与 Base 收藏/图鉴重试时机一致。
4. 真实多人（主机+客机）：主机共享种质库只读过滤同步 `bank.sync`/`bank.request`、客机个人收藏本地隔离、客机写入/保护请求明确拒绝只读、重连/分屏/客机权限与存档落盘；当前环境无真实双机，保持门禁，不得宣称联机验收通过。
5. 自动发现联动（查看种质库记录图鉴知识）、大规模库存分页/筛选/展示缓存性能、公共 API 版本 0.2.0-alpha 与现有第三方兼容、B2 图鉴保存重试与悬停缓存修复在真实游戏中的行为。

以上 B3 结果为纯逻辑/内存/静态、构建与打包自动化验证，不证明真实游戏库存事务、UI/Harmony、存档落盘或多人联机已验收通过；Core/Host/Base 冻结边界与 `RealRemoteWritesEnabled=false` 保持。

### B3-R1 种质资源库定向修复自动化验收结果（2026-12-17，自动化验收候选）

起始状态：实际 HEAD `1db9bd0b73d96c5e759f56171f751c71f6f5b8e5`，分支 `feature/core-extraction-opencode`，工作区起始干净；未启动真实游戏、未修改游戏 Mods 目录或正式存档、未查询 GitHub Actions、未提交或推送、`RealRemoteWritesEnabled=false` 保持、未进入 B4。

定向修复与回归覆盖：
- **生产空槽写入与失败补偿**：新增纯逻辑 `HostGeneBankSlotWriteRules`（链接入 Production Tests），`HostGeneBankService`/`HostGeneBankRuntimeAdapter` 复用其判断 `CreateOutput`/`Remove`/`ReduceQuantity`/`MergeIntoStack`；空目标槽仅在实际空槽、无快照记录、无冲突观察、合法输出模板与候选材料时创建；已有占用槽仍校验物理前态/绑定/指纹；`B3R1GeneBankSlotPreparationTests` 6 项覆盖整叠/部分空槽、占用槽、目标漂移、冲突观察/非法模板/候选及写入失败补偿与不可恢复恢复门禁。
- **存入意图与保护回执**：Base `DepositIntent` 保留来源槽/材料/数量/品质/前态，单条/批量来源替换、数量变化或批量中途漂移明确拒绝并刷新；`IsProtectionReceipt` 严格校验 `kind`/`rulesRevision`/`recordId`/`previous`/`next`/`bankRevision` 精确字段、JSON 类型、合法记录 ID、前后状态不同、正修订、事件事务/序号/修订/主体一致及 SHA-256 指纹；恢复测试覆盖银行存入、保护 Core-only 与受保护手动部分取出交错并确认联合证据。
- **保护规则与手动意图**：`HostGeneBankPlanMergeRecords` 对所有受保护来源/目标直接拒绝（`host.bank.protected_merge_forbidden`）；`HostGeneBankRequest.ManualOperation` 纳入规范化请求指纹/幂等处理与事务身份种子；受保护取出须显式手动意图与绑定前态确认令牌，非手动/批量请求拒绝（`host.bank.manual_operation_required`）；部分取出后剩余记录保留保护/模板；Base 单条手动请求设置手动意图，批量请求不设置且跳过受保护记录。
- **收藏维护与客机同步**：`GeneBankFavoritesMaintenance` 仅在可用/完整/记录唯一有效的权威主机快照或已同步有效客机共享快照下调用 `PruneMissing`，并通过运行时回调走 `OnFavoritesChanged`/`SaveRetryGate` 有界保存；未初始化/不可用/损坏/来源无效/未同步/不可写均不清理；客机共享上限与 Host 对齐 50,000 条，消息携带 `Difficulty`/`CodexRevision`，客机 `Apply` 必须与当前已同步 Codex 状态精确匹配，Codex 状态变化清空旧共享快照并尽快重新请求；测试覆盖 >10,000 条同步、难度/CodexRevision 不匹配拒绝与未同步不清理。
- **性能与保真**：Host `BankMatchesInventory` 改为单次地址索引；Base 一键合并先按分组聚合且严格最多 256 次尝试，单测覆盖 600 条单组记录零跨组请求、300 组双记录最多 256 请求且配对均同组、Host 受保护拒绝归类跳过；`HostGeneBankColor` 增加默认 255 的 RGBA Alpha，状态编解码/输出模板/物品创建保留 Alpha、品质与非遗传 ModData，旧无 Alpha 颜色载荷向后兼容解码为 255。

本地实测命令与结果：
- `dotnet test StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj --no-restore` → 974/974 通过（0 失败、0 跳过；保留 3 个既有测试工程 warning）。
- `dotnet test StardewGenetics.Base/Tests/StardewGenetics.Base.Tests.csproj --no-restore -c Release` → 97/97 通过（0 失败、0 跳过）。
- Core/Host/Base/解决方案 Release Rebuild → 0 警告、0 错误。
- `powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\package-dev.ps1` → 构建与布局校验通过。
- `git diff --check` → 通过。

以上 B3-R1 结果为纯逻辑/内存/静态、构建与打包自动化验证，不证明真实游戏空槽物品创建、StardewUI 渲染/输入、存档落盘或双机联机已验收通过；真实游戏/UI/Harmony/存档读回/双机/性能与平衡验收仍保留至 B10 与玩家预览阶段。

### B4 传统育种与实验植株自动化验收与 B10 实机门禁（2026-12-18）

- **自动化结果**：Production Tests 985/985、Base Tests 118/118（0 失败/0 跳过；Production 测试工程保留 3 个既有 warning）；Core 独立 Release Rebuild、Host Release Rebuild、Base Release Rebuild、解决方案 Release Rebuild 均 0 警告/0 错误；`scripts/package-dev.ps1` 生成 `out/StardewGenetics.Dev/` 与 `out/StardewGenetics.Dev-0.1.0-alpha.zip`，布局校验包含 `assets/breeding.json`、`assets/views/BreedingWorkbench.sml`、`assets/sprites/workbench.png`/`seedlings.png`/`breeding.png`/`breeding.json` 与完整本地化，并通过校验；`git diff --check` 通过；未启动真实游戏、未修改 Mods/存档、未查询 GitHub Actions、未提交/推送。
- **覆盖范围**：Base 新增 `B4PredictionTests`（精确二倍体/四倍体/三倍体、重组与连锁蒙特卡洛、随机发育存活/育性分母、LimitExceeded 降级与 2048/8192 样本、目标共同概率、零样本、缓存键/容量、预测与生产状态/随机隔离）、`B4WorkbenchTests`（配置默认与校验、育苗/自交/杂交/同堆双个体/数量成本、批次领取、基因库入口、预测可见性/难度/知识/缓存失效、分批推进与取消、客机只读错误与反馈）及 `B4AssetsAndSyncTests`（视图绑定/精灵/配置/本地化全键、客机摘要协议与过滤、Host API 能力兼容/幂等/权限/生命周期）；Production Tests 新增 `B4HostBreedingTests`（绑定索引与无性拒绝、育苗消耗/家系保持/金额/拒绝无副作用/部分消耗/陈旧修订、自交批次占用/产出/领取/满包前态、同堆杂交拆分独立个体、田间取苗材料交接/不重复/世代保持、双角色物品收获凭证、真实生长天数规则、重复/非法尝试拒绝、状态编解码与恢复白名单/金币证据）。Host/Base 游戏类型适配（工作台输入接管、真实贴图/作物数据、物理写入补偿、真实 StardewUI 与联机）由集中实机门禁覆盖。
- **自审修复**：验证并修复规范计划校验字段名、育苗计划源槽筛选、批次虚拟产物槽纳入联合计划、实验植株自然授粉子代改用物种常规种子、金币证据恢复门禁与未变金币前置校验、Base 预测异步分批推进/取消、悬停/备份缓存失效与基因库排除实验植株存入资格等；剩余风险集中在真实游戏数据/贴图字段兼容、工作台输入与菜单生命周期、跨存档恢复门禁、预测实际性能与平衡。
- **B10 实机验收清单（B4 扩充）**：
  1. 工作台实际获取（配方/材料）、放置室内外、正常右键交互、保存读回、合法移除/移动及批次不丢失。
  2. 46 物种实验植株物品在背包/悬停/种植/收获中的真实物品表现与贴图/作物数据兼容。
  3. 育苗（含批量、缺金币/材料/空槽失败无部分扣除）、田间取苗（Shift+右键/可配置键、停长与生长天数、健康/成熟/授粉/事务拒绝）、移栽（季节/土地/位置/存活性门禁、首次 1 天减免、反复取苗移栽不加速）。
  4. 实验植株与普通种植/成熟/自然授粉/收获/再生交错；自然授粉子代为常规种子且家系/世代保持；空间隔离行为。
  5. 人工自交/杂交/同堆双个体/批量独立尝试/亲本占用期间其他操作拒绝/多日耗时/完成领取/背包不足保留/重复点击与跨日重复不重抽/不重复交付。
  6. 存档读回、退出标题/重载、跨日恢复、物理写入失败/补偿/恢复门禁、金币与材料联合结算中断恢复、与种质库存取/种植/收获/容器事务交错。
  7. StardewUI Continued 真实渲染、输入、缩放、分辨率、滚动、手柄与分屏状态隔离；中英本地化切换。
  8. Content Patcher 对官方育种配置/最终资产与第三方物种实验植株映射、兼容性/产物规则；无 Base 时 Core/Host 独立运行不受影响。
  9. 双机联机、主机权威写入、客机只读过滤摘要、重连与会话/修订/CodexRevision 校验，`RealRemoteWritesEnabled=false` 保持。
  10. 复杂预测实际耗时/内存/UI 响应性（精确上限、2048/8192 分批、取消、缓存）、长期存档批次/数据增长、传统育种成本/耗时/产出及玩家预览测试与经济平衡反馈。

## B4-R 沉浸感验收矩阵（A–L，可实际检查；2026-12-18 仅文档调查）

> 本矩阵定义“怎么检查”，不表示已通过任何一项。需求状态见 [REQUIREMENTS.md](REQUIREMENTS.md) B18–B46，阶段顺序见 [ROADMAP.md](ROADMAP.md)，设计见 [BASE_DESIGN.md](BASE_DESIGN.md)。当前除既有 B0–B4 自动化候选外，多数新场景尚未实现；每项须在对应阶段完成自动化/可重复检查，并在 B10 或经批准的专项实机中验收；自动化通过不能替代真实游戏/双机/玩家预览验收。`RealRemoteWritesEnabled=false` 保持。

| 场景 | 前置与可检查步骤 | 合格标准（可观察/可自动断言） | 主要需求 | 验收层级/阶段 |
|---|---|---|---|---|
| A 普通农场主正常经营且自然感知差异 | 新档不打开工作台/图鉴：购买明确映射的普通种子→种植→跨日生长/成熟→观察生长速度、花色或悬停表型差异→相邻受管理作物自然授粉→正常出售/赠礼/原版任务；另一组完全忽略遗传玩法只做原版经营；切换难度后重复观察。 | 自动始祖/自然授粉/成熟无额外 UI 前置；至少生长速度/花色与已兑现表型可感知；未兑现效果未显示为已得收益；原版收益/任务/赠礼不因忽略玩法受罚；无强制教程/每日科研；难度切换不改变遗传与正常经营；`RealRemoteWritesEnabled` 无关单机流程。 | B18、B20、B44、B38 | 自动化（核心逻辑）+ B10 实机/玩家预览 |
| B 兴趣育种者收藏、传统育种、筛选、品鉴获得用途 | 收集/存入种质库并观察/检视遗传材料→通过正常种植/收获/克隆继承获取知识（不依赖独立检测）→在工作台选择亲本自交/杂交并预测→按目标性状区间/候选/项目筛选→领取子代→进行指定用途品鉴→用于 NPC/委托/销售场景；穿插未掌握/受限材料与错误操作。 | 收藏/存取/批量/保护/可见性保持；正常玩法获取不要求独立检测/费用/等待；自由信息难度预测不被不存在检测入口阻断；受限难度不泄露隐藏基因型/概率/计数；预测/目标区间/候选/项目一致；品鉴按用途给出不同评价且不泄露隐藏字段；非目标子代仍可正常使用；全流程保存重载一致；错误/越权/恢复门禁明确拒绝。 | B22、B24–B28、B33、B40、B41、B43、B44 | 自动化（Base/Host 纯逻辑与持久化）+ B10 实机 |
| C 专业育种者长期项目及科研工程 | 建立多个轻量项目并设置目标/区间/候选/预测/批次/登记/委托关联→批量杂交/归档→研究稳定性/倍性/连锁/多效性→在 B6 用配子/承载物/遗传工程与传统育种并列完成同一目标→核对成本、时间、材料、科研贡献、恢复门禁（独立检测与批量检测延期）。 | 项目/候选/历史不复制遗传权威；推荐有界且不自动执行/不保证最优；工程受承载物/材料/时间/资源成本与风险约束且不淘汰传统育种；跨日/多批/中断/恢复后结果确定不重抽；科研贡献/技能经验只按实际贡献结算且可重放幂等；无无限等级/独立声望。 | B23、B24–B28、B40–B42、B46 | 自动化 + B10 实机（含 B6 工程验收） |
| D 隐性需求与显性委托 | 配置数据驱动 NPC 偏好（含一个第三方 NPC）→通过日常对话/季节节日/赠礼/采用触发隐性需求→先交付成果再发现需求→接取育种/科研样本/商业采购/特定用途四类显性委托（含一个长期/无期限）→完成/失败/放弃/重复领取尝试。 | 隐性需求可不进任务日志、无每日强制/失败惩罚、发现自动记录不刷屏；显性委托优先原版任务/特别订单，长期/无期限可运行；奖励幂等不重复；受保护材料交付经 Host 权威处理且数量/身份守恒；隐藏信息不泄露；任务/订单扣除路径若未接入须明确失败安全而非吞料。 | B29、B30、B31、B41、B43 | 自动化 + B10 实机（原版任务/礼物交互） |
| E 登记、认可、采用、推广及记录 | 登记并命名一个品种→用相同规范化基因型另一材料验证同品种识别→用不同基因型验证不混用→让居民/商店采用、采购/销售、获得认可与推广→查看品种历史与档案；尝试未登记材料赠礼/品鉴/研究/改名。 | 品种身份复用 Core 规范化等价，不把品种名写入材料名/堆叠；登记不发科研经验；未登记材料仍可正常用途；采用/历史/商业里程碑按稳定事件 ID 幂等，不记录每次操作；Host 批次裁剪不影响历史；档案聚合不重复持久化；重载后一致。 | B32、B33、B34、B35、B36、B37 | 自动化 + B10 实机 |
| F 满级后持续事业 | 将遗传学技能置满级/完成两条职业路线后继续获得新发现、登记/采用品种、科研贡献、商业里程碑与代表成果；检查等级/声望/签到/成就。 | 等级保持 1～10 且有职业，无无限等级/独立声望/签到/通行证/刷取成就；事业档案持续聚合新成果且可重建、不复制权威事实；满级后仍可参与全部自由玩法并有长期目标。 | B37、B40、B41、B35、B46 | 自动化 + B10 实机（SpaceCore 技能/职业） |
| G 多用途品种差异 | 对同一物种/品种的多个材料按生产/鲜食/酿造/烹饪/观赏/科研/居民偏好评价；配置甜度/酸度/苦味/香气等适宜区间并比较；检查界面/搜索/筛选/推荐/品鉴。 | 不同用途得到不同评价/排序，不输出统一综合战力；适宜区间支持“过高/过低都不佳”，无全局点数上限/强制缺陷/人为互斥；多效/多基因/连锁/倍性/稳定性以实际支持机制表达；隐藏/未掌握信息不进入评分/排序/提示；自定义配置经严格校验及 CP 可编辑。 | B22、B23、B43、B44 | 自动化 + B10 实机/玩家预览 |
| H 批量筛选推荐减负且不绕过约束 | 构造多项目、多候选、多材料/批次场景：执行批量杂交/归档/整理、目标区间筛选、候选标记、亲本推荐与受控重复；中途触发材料不足/金币不足/满包/受保护记录/恢复门禁/权限拒绝/取消（独立检测与批量检测延期）。 | 减少重复点击但每步仍校验材料/费用/时间/空槽/修订/保护/恢复/权限；失败停止并准确报告完成/剩余，无重复扣费/交付；推荐只基于可见已掌握信息、不保证最优、不自动执行/花费/消耗；无无人值守优化；非目标成果仍可使用且无失败补偿；客机只读或被明确拒绝。 | B24–B28、B44、B46 | 自动化 + B10 实机/性能 |
| I 旧档接入不破坏数据 | 准备含原版已种作物/物品/农场、已存在 Host 检查点、旧 Base `genetics-codex-v1`（含损坏/未知版本/未知字段样本，以及 v1 有效迁移样本）的存档→加载→保存→重载→切换新档再返回；与全新存档/已存在 v2 存档对比。 | 不强制重开/不重置农场/作物/遗传数据；旧档未受管理作物继续原版安全运行且不误登记；背包映射种子按规则登记；v2 新键缺失时旧 v1 确定性迁移保留知识与难度、贡献恒空不伪造历史/不补发 XP、读回校验后才可写、旧 v1 保留；损坏/未知版本保留原文并禁用写入、不覆盖旧档；v2 已有效时不重复迁移；不串档/不重复结算/不丢材料。 | B21、B40、B46 | 自动化（编解码/迁移）+ B10 实机存档 |
| J 世界反馈保存重载 | 触发对话/信件/评价、采购/销售/采用、品种历史、科研贡献、条件对话/信件与少量场景表现→保存→退出重开→再次检查；对同一事件重复触发/重放。 | 所有反馈/历史/采用/商业/贡献/档案重载后仍一致；事件/里程碑/奖励/扣费幂等不重复；无持续世界模拟/每日全量卡顿；损坏数据 fail-closed 不覆盖原文；知识/可见性与难度规则在重载后一致；客机只读快照与主机一致。 | B30、B33–B36、B38、B39 | 自动化 + B10 实机/双机 |
| K 第三方 NPC 配置及无 Base 的 Core/Host 独立使用 | ① 仅安装 Core/Host（不装 Base/StardewUI/SpaceCore）启动，加载第三方内容包/最终资产中的物种/规则/映射，运行普通种植/自然授粉/收获；② 添加第三方 NPC 偏好/需求配置（不装 SVE/RSV/East Scarp/AI 模组）验证偏好；③ 提供/不提供第三方物种 seedling 映射；④ 注入非法/冲突/缺失配置。 | Core/Host 无 Base 可启动并运行基础生命周期/自然授粉且程序集/manifest 不依赖 Base/UI/技能框架；第三方 NPC 配置可数据驱动生效且未配置 NPC 保持原版；第三方物种声明 seedling 可参与实验植株，未声明给出明确不支持；非法/冲突配置整体拒绝不部分注册；缺失显示翻译不暴露内部 ID/不崩溃；真实 CP/第三方兼容 B10 实机。 | B38、B45、B29、B44 | 静态架构测试 + 自动化 + B10 实机/第三方兼容 |
| L 身份、数量守恒、事务、持久化、多人安全及长期性能 | 对知识获取/预测/项目/候选/贡献/登记/采用/历史/商业/品鉴/委托等全部新操作执行：重复提交/重放/并发/漂移/满包/恢复门禁/故障注入/取消；主机+客机（或纯逻辑替身）越权/伪造/旧会话/乱序/重连；长时间存档与大量记录（银行 50,000、批次 64/历史 8、项目/贡献/历史/采用/品鉴等上限）；检查 `RealRemoteWritesEnabled`。 | 材料身份/数量守恒、事务提交/回滚/恢复、保存读回/损坏 fail-closed、重复请求幂等、不复制第二权威；客机不能伪造/写入未授权状态，只读同步严格校验版本/会话/修订/难度/CodexRevision，`RealRemoteWritesEnabled=false` 保持直至专项实机与授权；长期数据增长/分页/缓存/内存/存档大小满足阈值且无每帧全量扫描；无 Base 的 Core/Host 边界不被破坏。 | B19、B21、B24–B28、B39–B46 | 自动化（现有 + 新增）+ B10 实机/双机/长期性能/玩家预览 |

### B4-R1 C-01 与 X03-A 验证记录（2026-12-18）

- **C-01 自动化回归（Base Tests `B4R1FinalAssetContentTests` 8 项）**：覆盖官方默认内容派生 46 物种种子映射与默认工作台配方；最终遗传资产种子映射编辑（例如 parsnip → `(O)475`）改变实验植株来源而不改变稳定实验植株物品 ID；最终育种配置工作台配方编辑与标题；合法第三方所有者并存与最终配置共享（工作台/运行时一致、重复读取只加载一次）；非法/缺失/冲突种子映射与无效育种配置诊断并只跳过受影响输出/回退默认；`AssetsInvalidated` 清缓存并按派生资产队列失效 `Data/Crops`/`Data/CraftingRecipes`（合并重复通知、忽略无关资产）；模拟最终资产首次未就绪不缓存失败/后续可用、育种回退后最终配置可用刷新、递归解析保护；工作台/ModEntry/BreedingRuntime 源契约检查（无磁盘 `SeedBySlug`、共用最终配置提供者与失效刷新）。**区分**：以上均为自动化模拟，不证明真实 SMAPI/Content Patcher 最终资产时序或真实游戏内 `Data/Crops`/`Data/CraftingRecipes`/存档兼容；后者保留 B10/专项实机（CP 最终资产修改种子映射/工作台配方后游戏内结果一致、非法引用日志、重复加载/资产失效刷新）。
- **X03-A 调查与待验证**：已用本地 Stardew Valley 1.6.15 程序集核查 `NPC.tryToReceiveActiveObject`、`ItemDeliveryQuest.OnItemOfferedToNpc`、`Inventory.Reduce`、`DeliverObjective.OnItemDelivered`、`SpecialOrder.donatedItems`/`OnFail`/`CheckCompletion`/`Update`、`GameLocation` `"DropBox"`、`QuestContainerMenu.TryToPlace/TryToGrab`、`LostItemQuest/SecretLostItemQuest`、`Farmer.removeFirstOfThisItemFromInventory` 等调用链，确认缺陷；现有 Host 联合事务/恢复仅覆盖固定 reason 与既有容器，无订单容器/托管与任务状态协调能力，按任务要求停止 X03-A 并提交设计建议，未修改 Host。未执行真实游戏任务/特别订单交互验证；后续如批准专项需实机覆盖普通交付、特别订单 NPC 交付/失败返还、DropBox 整批/部分/混合、重复提交/奖励幂等、保存重载与多人权限。
- **构建与测试实测**：Production Tests 985/985 通过（0 失败/0 跳过，3 个既有测试工程 warning）；Base Tests 126/126 通过（0 失败/0 跳过）；Core/Host/Base/解决方案 Release Rebuild 0 警告/0 错误（Host/Base 使用本地隔离 SMAPI 4.5.2 参考文件 + 游戏 1.6.15 DLL，未修改游戏目录/Mods/存档）；`scripts/package-dev.ps1` 打包布局校验通过；`git diff --check` 通过。未查询 GitHub Actions、未启动真实游戏；`RealRemoteWritesEnabled=false` 保持。

### B5.1 科研基础设施自动化验收结果（2026-12-18；历史记录：当时 SpaceCore 接入/技能注册阻塞，已由 B5.1-R2 解除）

- **起始状态与边界**：起始 HEAD `0d008b4a04db0fec386a5380436cbbe51c13c6bd`，分支 `feature/core-extraction-opencode`，工作区起始干净；未启动真实游戏、未修改游戏安装目录/Mods/正式存档、未查询 GitHub Actions、未提交/推送、未进入 B5.2、`RealRemoteWritesEnabled=false` 保持；Core/Host 源码、公共 API、存档格式及第三方内容配置未修改。
- **本地环境与版本**：.NET SDK 11.0.101；ModBuildConfig 4.4.0；Stardew Valley 1.6.15（`Stardew Valley.dll` FileVersion `1.6.15.24356`）；构建参考 SMAPI 4.5.2（隔离临时参考目录中 `StardewModdingAPI.dll` FileVersion `4.5.2.0`，来自本地 SMAPI 4.5.2 安装文件，不修改游戏目录）；**SpaceCore 当前本地未找到任何 `SpaceCore.dll` 或 `Mods` 安装**（仅 B0.3 历史文档记录 1.28.4 调查/隔离编译期验证与旧存档 `spacecore-serialization*.json` 残留），无法读取真实程序集复核类型/签名/注册/经验/生命周期，故 A/B 按任务停止并报告阻塞；未下载/分发/伪造 SpaceCore。历史基线 Production 985/985、Base 126/126、Release 0/0 不作为本轮结果。
- **CET 临时编译器绕行（可复现，历史环境问题）**：正常构建在本机失败并报 `...\sdk\11.0.101\Roslyn\Microsoft.CSharp.Core.targets(97,5): error : Fatal error. Your Windows doesn't fully support CET. Please install all available Windows updates.`（Core 及依赖项目失败）。本轮使用仓库外临时目录 `%TEMP%\opencode\roslyn10` 的既有编译器副本（SDK 11.0.101 Roslyn 文件，`csc.runtimeconfig.json` 的框架版本改为已安装的 `Microsoft.NETCore.App 10.0.16`），通过 `-p:CscToolPath=%TEMP%\opencode\roslyn10 -p:CscToolExe=csc.exe -p:UseSharedCompilation=false`（打包脚本通过同名环境变量传入）执行；未修改仓库/游戏目录或存档，未提交临时二进制。`MSBuild 服务器不可用...回退到进程内生成` 为警告性回退提示，不影响构建成功；可复现步骤：复制 SDK Roslyn 目录到仓库外临时目录、将 `csc.runtimeconfig.json` 的 framework version 设为 10.0.16、按上述属性调用。
- **构建路径策略**：仓库项目/manifest/脚本不提交机器绝对路径；Host/Base 构建通过 `-p:GamePath=<隔离参考目录>`（例如环境变量 `GamePath` 指向 `%TEMP%\opencode\game-with-smapi`，含 Stardew Valley 1.6.15 DLL + SMAPI 4.5.2 参考程序集）指向仓库外隔离参考目录，`EnableModDeploy=false`/`EnableModZip=false`，不部署/修改游戏目录；SpaceCore 不参与构建、不下载、不分发。`scripts/package-dev.ps1` 禁止文件列表已加入 `SpaceCore.dll`、`ContentPatcher.dll`、`GenericModConfigMenu.dll` 等第三方程序集。
- **实现与新增测试（Base 内，真实业务回归）**：`Gameplay/CodexContributions.cs`（`ContributionKind`/`ContributionRecord`/`ContributionIdentity`/`ContributionLedger`：稳定 `EventId`、引用键/玩家归属/去重、仅引用事实/事件、无 XP/等级/职业/基因组副本）、`Gameplay/CodexSaveMigration.cs`（v2 读取→v1 只读迁移→校验→写 v2→读回校验→启用/失败只读可重试，旧键不覆盖，不声明跨键原子性）、`Gameplay/CodexSaveState.cs` v2（`genetics-codex-v2`、`Contributions`、未知字段拒绝、legacy v1 严格解码/迁移、`EncodeForGuestSnapshot` 清空贡献）、`Gameplay/CodexSession.cs`（协议 v2、客机/只读贡献拒绝、快照不含个人贡献）、`CodexRuntime.cs`（仅写 v2、读取旧 v1 迁移）、`scripts/package-dev.ps1` 与 `BaseArchitectureTests` 包/依赖独立约束。新增 `B51ResearchInfrastructureTests` 9 项：v2 编解码确定性与非法字段/未知字段/重复事件拒绝；贡献去重/多玩家分别贡献/无 XP 字段/满级仍可记录；v1→v2 迁移保真/旧键保留/重复迁移幂等；空档与有效 v2 优先；损坏/未知版本/非法字段/读取异常 fail-closed 不覆盖；写入失败/读回失败/损坏写回保留旧键只读可重试；主机/只读/客机贡献权限与快照不含贡献/协议 v2 拒绝 v1；迁移后四档可见性与既有图鉴/悬停回归；经验结算关闭与打包禁止第三方程序集源/脚本检查。`BaseArchitectureTests` 新增 `PackagingExcludesThirdPartyAssembliesAndCoreHostRemainIndependent` 1 项；更新 `B2PersistenceAndSyncTests`/`B2LocalizationAndAssetsTests` 对当前版本 2/协议版本 2 的期望并保留原有效断言。测试使用内存字典委托替身模拟存档读写与失败注入（非通用持久化框架、不证明真实 SMAPI 存档时序），**未使用 SpaceCore 测试替身，不证明真实 SpaceCore 集成**。
- **实际命令与结果**：
  - `dotnet test StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj -c Release -p:IncludeLegacyReference=false -p:CscToolPath=<临时roslyn10> -p:CscToolExe=csc.exe -p:UseSharedCompilation=false` → **985/985 通过**（0 失败、0 跳过；保留 3 个既有测试工程 warning）。
  - `dotnet test StardewGenetics.Base/Tests/StardewGenetics.Base.Tests.csproj -c Release -p:IncludeLegacyReference=false -p:CscToolPath=<临时roslyn10> -p:CscToolExe=csc.exe -p:UseSharedCompilation=false` → **136/136 通过**（0 失败、0 跳过）。
  - `dotnet build StardewGenetics.Core/StardewGenetics.Core.csproj -c Release -t:Rebuild -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false -p:GamePath=<隔离参考目录> -p:CscToolPath=<临时roslyn10> -p:CscToolExe=csc.exe -p:UseSharedCompilation=false`（以及 Host、Base、`StardewGenetics.sln` 同参数 Rebuild）→ **0 警告、0 错误**。
  - `powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\package-dev.ps1`（环境变量提供 `GamePath`、`CscToolPath`、`CscToolExe`、`UseSharedCompilation`）→ 构建成功、`Package layout validation passed.`，包内 Host/Base 白名单与禁止文件（含 `SpaceCore.dll` 等第三方程序集）校验通过，不复制 Host/Core/StardewUI/SpaceCore 程序集。
  - `git diff --check` → **通过**（exit 0；仅 Git 提示 `CodexSaveState.cs`/`CodexSession.cs` 的 LF 将在下次 Git 处理时替换为 CRLF，无空白/冲突标记错误）。
- **未验证与实机门禁**：真实 SpaceCore 1.28.4+ 程序集编译/注册/重复注册/生命周期/异常、技能页/图标/本地化/职业/经验读取与增加/存档重载/分屏/双机（A/B 阻塞）；SpaceCore API 幂等/查询/保存时序/跨 Base 存档恢复策略未验证，真实 XP 结算保持关闭；真实 SMAPI 存档读写/读回/迁移/旧档与损坏档处理、真实 Content Patcher/SMAPI 最终资产时序、C-01、StardewUI 渲染/输入/分屏、双机同步与长期性能均保留至 B10/专项实机；上述自动化结果不构成实机验收。

### B5.1-R1 科研基础设施补充闭环自动化验收结果（2026-12-18；历史记录：当时 SpaceCore 仍阻塞，已由 B5.1-R2 解除）

- **起始/环境**：起始 HEAD 仍为 `0d008b4a04db0fec386a5380436cbbe51c13c6bd`，保留 B5.1 未提交修改；重新检查游戏目录/本地盘/临时目录/存档仍无 SpaceCore 程序集或 `Mods` 安装，A/B 依赖接入与注册继续阻塞；所需本地安装位置 `<GamePath>\Mods\SpaceCore\`（`manifest.json`+`SpaceCore.dll`）或后续批准的可配置引用路径；未下载/分发/伪造 SpaceCore，未修改 manifest/csproj、游戏目录/存档，未查询 GitHub Actions、未提交/推送、未进入 B5.2，`RealRemoteWritesEnabled=false` 保持。环境同 B5.1：.NET SDK 11.0.101、ModBuildConfig 4.4.0、Stardew Valley 1.6.15（`Stardew Valley.dll` FileVersion `1.6.15.24356`）、隔离构建参考 SMAPI 4.5.2.0；原版经验曲线已对本地 Stardew Valley 1.6.15 程序集反编译 `Farmer.getBaseExperienceForLevel` 核查为 100/380/770/1300/2150/3300/4800/6900/10000/15000（SpaceCore 曲线契约仍因依赖缺失未验证）。CET 临时编译器绕行与仓库外隔离 `GamePath` 策略同 B5.1，无机器绝对路径入库/未提交临时二进制。
- **实现与新增回归（`B51R1ResearchInfrastructureTests` 7 项）**：① 已批准技能/职业纯数据契约 `Gameplay/GeneticsSkillConfig.cs`：技能遗传学/Genetics、稳定 ID `StardewGenetics.Base.genetics`、1–10 级默认累计曲线与严格递增/正向/上限校验、5/10 级 `breeder`/`researcher` → `selection_expert`/`propagation_expert`/`gene_engineer`/`geneticist` 稳定键与完整 ID/层级/父级校验、配置化效果方向与中性默认 1.0/范围校验、非法配置拒绝（含 JSON `TryParse`）；`SkillLocalizationAndIconsFollowBaseResourceConventions` 校验中英技能/六职业名称说明键完整且不同、原创图标 `genetics_skill.png` 112×16 RGBA 各图块非空、`genetics_skill.json` 图块映射与工程/打包白名单；`SkillRegistrationDependencyRemainsUnaddedWhileLocalFrameworkIsMissing` 确认 manifest 仍 2 依赖且无第三方技能框架引用/无伪造接入；② 容量：`ContributionCountLimitReturnsExplicitResultWithoutMutatingStateOrBlockingKnowledge` 验证 10,000 条上限（重复先返回 `Duplicate` 保留去重证据；新事件 `LimitReached`/`CodexMutationResult.CapacityExceeded`，状态/修订不变、知识观察/检测继续写入并重载后上限仍生效）；`JsonSizeLimitReturnsExplicitResultWithoutMutatingStateAndKeepsStateUsable` 验证 4,000,000 字符总长度上限经临时副本 `TryEncode` 预检返回 `CapacityExceeded` 且原状态/修订不变、状态仍可编码与切换难度，`TryEncode` 区分 `Ok/Invalid/SizeLimitExceeded`；③ 迁移：`MigrationReloadPreservesValidV2AndNeverOverwritesCorruptV2WithLegacy` 覆盖有效 v2 优先且重载不重写/旧键保留、损坏 v2 多次重载 fail-closed 不用有效 v1 覆盖、损坏写回后重载 fail-closed、写失败保留旧键只读可重试后迁移并重载幂等。另更新 `B2LocalizationAndAssetsTests` 静态 skill 键扫描与 `BaseArchitectureTests` 资源白名单。
- **实际命令与结果**：
  - `dotnet test StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj -c Release -p:IncludeLegacyReference=false`（加 CET 属性）→ **985/985 通过**（0 失败、0 跳过；保留 3 个既有测试工程 warning）。
  - `dotnet test StardewGenetics.Base/Tests/StardewGenetics.Base.Tests.csproj -c Release -p:IncludeLegacyReference=false`（加 CET 属性）→ **143/143 通过**（0 失败、0 跳过；B5.1 136 + R1 7）。
  - `dotnet build StardewGenetics.Core/StardewGenetics.Core.csproj`、`Host`、`Base`、`StardewGenetics.sln` `-c Release -t:Rebuild`（`IncludeLegacyReference=false`、`EnableModDeploy=false`、`EnableModZip=false`、隔离 `GamePath` 与 CET 属性）→ **0 警告、0 错误**。
  - `powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\package-dev.ps1`（环境变量提供隔离 `GamePath` 与 CET 属性）→ 构建 0 警告/0 错误，`Package layout validation passed.`；Base 包包含 `assets/sprites/genetics_skill.png`/`.json`，禁止列表含 `SpaceCore.dll` 等第三方程序集且包内不含 Host/Core/StardewUI/SpaceCore 程序集。
  - `git diff --check` → **通过（exit 0）**（仅有 LF/CRLF 提示，无空白/冲突错误）。
- **未验证与实机门禁**：真实 SpaceCore 1.28.4+ 程序集/注册/真实职业整数 ID/重复注册/生命周期/异常/技能页/UI/存档/重载/分屏/双机与经验增加 API 的幂等/查询/异常/保存时序/联机同步仍因依赖缺失未验证；真实职业效果均未生效（配置默认中性 1.0，注册/职业选择未接入）；真实 XP 结算保持关闭，至多一次策略尚未经真实 API/保存时序证明，不宣称保证成立；真实 SMAPI 存档读回/损坏人工恢复、真实 Content Patcher/SMAPI 时序、C-01、StardewUI 渲染/输入/分屏、双机与长期性能保留 B10/专项实机；自动化结果不构成实机验收。

### B5.1-R2 SpaceCore 真实接入与技能职业注册自动化验收结果（2026-12-18；B5.1 开发完成、自动化验收通过、实机验收待完成）

- **起始/环境与依赖证据**：起始/结束 HEAD 仍为 `0d008b4a04db0fec386a5380436cbbe51c13c6bd`，保留 B5.1/R1 未提交修改；本地实际安装 SpaceCore 位于 `<GamePath>\Mods\SpaceCore`（`manifest.json`：UniqueID `spacechase0.SpaceCore`、Version `1.28.4`、MinimumApiVersion `4.1`、MinimumGameVersion `1.6.14`、EntryDll `SpaceCore.dll`；`SpaceCore.dll` SHA-256 `ECF3140F9C96B56A06C1A67D140D88153EBDD84C636F4F9C10904A8F9658B3A6`，与本地下载副本一致）；环境 Stardew Valley 1.6.15（`Stardew Valley.dll` FileVersion `1.6.15.24356`）、构建参考/本地安装 SMAPI 4.5.2、ModBuildConfig 4.4.0、.NET SDK 11.0.101。真实程序集反编译证据：`Skills.RegisterSkill`（忽略大小写 `Dictionary.Add` + `GameStateQuery.Register("PLAYER_"+skill.Id.ToUpper()+"_LEVEL")`，重复技能抛异常）、`ExperienceCurve`/`GetSkillLevel`（数组倒序返回最高达标 1–10 级）、`Professions[0..5]` 固定槽位与 `ProfessionPair` 前置、`Profession.GetVanillaId` 确定性哈希异或、`SkillsPageIcon` 10×10 4×绘制/`Icon` 与职业图标 16×16、SpaceCore 主机 `OnSaving` 写自身 `skills` 存档数据与 `SkillExperience`/客户端同步消息、`AddExperience` 为 void、无幂等键/结果查询/范围校验，满级且原版等级和/≥25 另加 `MasteryExp`。仓库外临时隔离真实程序集冒烟（不修改游戏/存档、不提交）构造真实 `Skills.Skill`/`Profession` 子类并注册一次，确认 `GetSkillList`、`GameStateQuery.Exists`、`Api.GetProfessionId` 返回预期六个整数 ID，重复注册抛 `ArgumentException`（非实机、非 Base 适配器运行证据）。
- **实现与新增回归**：新增 `Gameplay/GeneticsSkillRegistration.cs`（纯注册计划/预检/稳定整数 ID 契约/一次门禁/图标布局/效果计算）与唯一适配边界 `Gameplay/SpaceCoreGeneticsSkillAdapter.cs`（真实 `Skills.RegisterSkill` 调用一次、预检技能 ID/状态查询键/职业整数 ID 冲突（原版 0..31 与已加载职业技能）、加载原创 112×16 图标并切为 16×16 `Icon`/职业图标与 10×10 最近邻 `SkillsPageIcon`、按 i18n 键动态获取名称/说明、注册后复核）；`ModEntry` 在 Host 运行时就绪校验后、`runtimeReady=true` 前调用一次 `RegisterOnce`，失败 `FailInitialization` 不重试。Base manifest 必需依赖增加 `spacechase0.SpaceCore` 最低 1.28.4；csproj 以可配置 `SpaceCorePath`（默认 `$(GamePath)\Mods\SpaceCore`）引用 `SpaceCore.dll`（`Private=false`/`SpecificVersion=false`）并添加 `ValidateSpaceCoreReference` 明确错误；不提交绝对路径/第三方 DLL。`Gameplay/GeneticsSkillConfig.cs` 保持不变（默认曲线/职业层级/中性默认效果）；`BreedingViewModels`/`BreedingRuntime`/`ModEntry` 将唯一已批准安全入口（育种家传统育苗成本倍率）接入预览与 `FeePerItem`，默认中性 1.0，其余五项效果延期；真实 XP 写入 API 未调用（生产源码断言无 `AddExperience*`）。新增 `B51R2SpaceCoreIntegrationTests` 6 项：Base 三项依赖/可配置引用/无绝对路径/Core-Host 独立/打包禁止 DLL；注册计划曲线/职业顺序/父级/分支/状态查询键/非法配置拒绝；职业整数 ID 对应真实 1.28.4 契约（1526964783/-1764411210/98770151/-1858168273/-1584324335/-2099358395）且无冲突；预检冲突拒绝与一次门禁/无重试/适配边界源码约束；图标切片/10×10 映射/本地化/注册资源与禁止 XP 源码；育种家效果中性/有界倍率/配置校验与接线源码检查。另在 `B4WorkbenchTests` 新增 1 项验证注入职业费用解析器同时影响预览与 `FeePerItem` 且不改变基础配置；更新 `BaseArchitectureTests`、`B02ContentFrameworkTests` 与 R1 旧阻塞断言为当前真实依赖/适配边界约束并保留 Core/Host 无依赖、无 XP 调用与包禁止第三方 DLL 约束。
- **实际命令与结果**：
  - `dotnet test StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj -c Release -p:IncludeLegacyReference=false -p:CscToolPath=<临时roslyn10> -p:CscToolExe=csc.exe -p:UseSharedCompilation=false` → **985/985 通过**（0 失败/0 跳过；保留 3 个既有测试工程 warning：`HarvestPhysicalMutationBatchTests`、`PollinationTransactionTests`、`HostRecoveryJournalTests`）。
  - `dotnet test StardewGenetics.Base/Tests/StardewGenetics.Base.Tests.csproj -c Release -p:IncludeLegacyReference=false -p:CscToolPath=<临时roslyn10> -p:CscToolExe=csc.exe -p:UseSharedCompilation=false` → **150/150 通过**（0 失败/0 跳过；B5.1-R1 143 + R2 6 + B4 效果接线 1）。
  - `dotnet build StardewGenetics.{Core,Host,Base}/<project>.csproj -c Release -t:Rebuild -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false -p:GamePath=<隔离参考目录> -p:SpaceCorePath=<本地SpaceCore目录> -p:CscToolPath=<临时roslyn10> -p:CscToolExe=csc.exe -p:UseSharedCompilation=false` 及同一参数 `StardewGenetics.sln` → Core **0 警告/0 错误**；Host **0 警告/0 错误**；Base **2 个 MSB3277 警告/0 错误**；解决方案 **2 个 MSB3277 警告/0 错误**。MSB3277 为 SpaceCore 1.28.4 程序集引用 `System.Reflection.Metadata 8.0.0.0`/`System.Collections.Immutable 8.0.0.0` 与 net6.0 编译引用 6.0.0.0 的统一提示（Base 不调用相关 API、未复制这些程序集；显式记录，未以抑制方式隐藏）。
  - `powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\package-dev.ps1`（环境变量提供 `GamePath`、`SpaceCorePath`、`CscToolPath`、`CscToolExe`、`UseSharedCompilation`）→ 退出 0，Base/Solution 同类 2 个 MSB3277 警告/0 错误，`Package layout validation passed.`；Base 包包含 `genetics_skill.png/json` 且白名单齐全，Host/Base 均不含 `SpaceCore.dll`/`StardewUI.dll`/`ContentPatcher.dll`/`GenericModConfigMenu.dll`/`StardewValley.dll`/`StardewModdingAPI.dll`/`0Harmony.dll`；manifest 校验 Host、StardewUI、SpaceCore 三项必需依赖与最低版本。
  - `git diff --check` → **通过（exit 0；仅既有 LF/CRLF 提示，无空白/冲突错误）**。
  - 环境绕行：同 B5.1 的仓库外临时 `%TEMP%\opencode\roslyn10`（SDK Roslyn + runtimeconfig 框架 10.0.16）经 `CscToolPath/CscToolExe/UseSharedCompilation=false` 避开本机 CET 构建崩溃；`GamePath` 指向仓库外隔离参考目录（Stardew Valley 1.6.15 + SMAPI 4.5.2），`SpaceCorePath` 指向本地游戏 `Mods\SpaceCore`；未修改游戏目录/正式存档、未部署；仓库与文档不提交绝对路径或临时二进制。`SpaceCore 1.28.4` BCL 8.0 引用冲突属依赖环境警告，已如实记录。
- **未验证与实机门禁**：未启动真实游戏；真实 SpaceCore 技能页/图标/经验条/升级与职业选择菜单/职业即时效果/技能存档与重载/分屏/双机与 SpaceCore 自身 `skills` 网络同步未实机验证；真实 SMAPI 存档读写/损坏人工恢复、真实 Content Patcher/SMAPI 最终资产时序、C-01 游戏内结果、StardewUI 渲染/输入/缩放/手柄/分屏、双机同步与权限、长期性能/平衡均保留 B10/专项实机。自动化测试/隔离真实程序集冒烟不替代实机验收；真实 XP 结算关闭，至多一次仅作 B5.3 设计目标且不保证成立。B5.1 **开发完成、自动化验收通过、实机验收待完成**。

### B5 验收准备（B5.1 含 B5.1-R2 阶段验收有条件通过：开发完成、自动化验收通过、实机验收待完成；SpaceCore 1.28.4 已真实接入；B5.2-R 开发完成、自动化验收通过、实机验收待完成，开发门禁通过并允许后续按阶段推进 B5.3 开发（真实 XP 开放仍须相关专项验证），独立检测玩法延期；B4-R1 按 D01–D08 更新；顺序 B5.1→B5.2-R→B5.3→B5.4→B5-R）

- **B5.1 科研基础设施**：按 D01 将 SpaceCore 作为 Base **必需依赖**：技能 ID/名称/图标/描述/经验曲线/1～10 级/5 与 10 级分支（两条五级路线/四个十级候选职业）注册、经验读取/增加、玩家独立持久化、存档重载，与 Base manifest/csproj/构建/打包（不自行分发 SpaceCore 程序集）/既有架构测试约束一致（更新当前仅 2 依赖/禁止 SpaceCore 的限制时须保留 Core/Host 无依赖断言）；缺失/不兼容版本明确诊断与安全处理（不建备用技能系统）；SpaceCore 权威管理经验/等级/职业，Base 不重复保存 XP。版本化科研数据 schema/迁移：Codex v1 升级/兼容、贡献记录最小字段、保留已有有效发现/检测、不重置材料、不伪造历史贡献/不补发无法证明 XP、幂等/失败保留原始数据；具体 schema/键名/跨 SpaceCore 结算恢复机制调查确定，不预先承诺无法验证的原子性；可见性基础及必要 B3/B4 前置。**2026-12-18 状态（含 B5.1-R2）**：C/D/E 已落实 `genetics-codex-v2`/旧 v1 只读迁移/最小贡献引用基础/容量边界显式拒绝/同步协议 v2/客机拒绝/四档可见性回归（自动化候选）；A/B 已基于本地 SpaceCore 1.28.4 真实 manifest/DLL/反编译与隔离冒烟证据完成 Base 必需依赖声明、可配置 `SpaceCorePath` 引用（`Private=false`）、唯一适配边界预检/真实注册/稳定整数 ID（1526964783/-1764411210/98770151/-1858168273/-1584324335/-2099358395）/图标切片/动态本地化/一次门禁与失败不重试；唯一已接线职业效果为育种家传统育苗成本倍率（默认中性 1.0，作用于现有预览与 `FeePerItem`），其余五项延期；XP 真实 API 已核实无幂等/查询结果，采用已批准至多一次设计目标且真实结算关闭、无法证明保证成立时不宣称保证；SpaceCore 技能页/存档/分屏/双机与真实 SMAPI/CP 时序实机门禁保留；Base/Solution 构建记录 2 个 SpaceCore BCL 统一警告。
- **B5.2-R 遗传知识获取与可见性闭环**：负责人确认遗传信息获取与展示统一由现有四档 `GeneticsVisibility` 控制，**独立遗传检测玩法延期，不再作为当前版本交付要求**；不开发基础/专项/深度检测、独立设备/界面、检测费用/耗时/资源/技术解锁/批量检测、Host 检测费用事务、部分检测存档字段及研究员检测成本职业效果接线。正常玩法接触/观察/种植/成熟/收获/无性繁殖/育苗/等价拆分合并/种质库身份变化/材料检视仅复用既有观察与克隆/等价继承能力，不新增检测操作/费用/等待，不重复实现记录逻辑；普通观察不无条件写成 `Mastered`，难度允许展示与永久掌握严格区分；有性后代不继承掌握结论（即使基因型恰好等价）；材料/知识/品种身份独立。育种预测按现有难度策略提供：自由信息难度不被不存在检测入口阻断，受限难度不泄露隐藏基因型/概率/计数/排序；计算与展示分离（`BreedingPredictionEngine` vs `BreedingPredictionPolicy/Presentation`），不修改 Core 遗传规则、不自动标记全部材料掌握。统一可见性贯穿悬停/详情/植株/图鉴搜索筛选统计排序/种质库/工作台/预测/错误反馈；难度切换不修改遗传数据、不删除合法知识、不自动产生科研贡献/XP/掌握，仅玩家实际打开/刷新种质库时按难度记录可观察知识。保持 `genetics-codex-v2`、v1 只读迁移、容量/损坏拒绝/只读规则、客机只读协议、v2 快照去贡献、无新字段/跨键事务/客机写入、`RealRemoteWritesEnabled=false`；不开放真实 XP、不新增检测贡献生产入口、不实现研究员检测费用优惠、不删除已注册职业。困难模式新增已掌握遗传知识途径有限登记 B10 玩法评估，不重新引入独立检测玩法；开发门禁与实机/发布门禁分开判定。
- **B5.3 贡献/成长**：D05/D06：贡献幂等键、归属玩家、经验经 SpaceCore 只发实际贡献者、重复读档/重放/重复有效实验不重复/不超量结算、防刷上限、满级后仍记有效贡献；图鉴统一展示知识不重复维护事实/不重复存 XP；知识/检测记录农场共享、贡献个人独立；交付不重复结算；客机主动检测/贡献按 D02 延期独立专项，不开放远端写入。B5.1-R1/R2 补充：真实 XP 结算需先核验真实 SpaceCore API 幂等/查询/异常/保存时序；采用已批准至多一次策略（歧义不自动重试、极端异常允许少量经验丢失、不得为恢复重复发放），跨存档非原子/崩溃窗口需明确，无法证明至多一次时不宣称保证成立，不新建重型事务引擎；旧档不补发、满级不阻止贡献记录；**SpaceCore 满级经验可能按原版规则另加 `MasteryExp` 的行为列入 B5.3 平衡与防刷调查（收益上限、刷取路径、与满级贡献/防刷规则关系）**。后续经济系统安全审查须核验职业调整后的费用请求（当前育种家传统育苗折扣经 `HostBreedingRequest.FeePerItem` 传入）的 Host 权威校验、折扣上限/职业状态真实性与篡改/重放防护。
- **B5.4 项目/目标前置与体验增强**：B3/B4 候选/项目/目标区间/稳定性预测最小前置与 B5.2-R 遗传知识/可见性联动（独立检测与批量检测延期）；项目支持个人/共享、候选标记跟随项目归属、不赋予材料私人产权（D06）；推荐遵守可见性与知识、不保证最优、不自动执行、优先 Base 有界缓存/分批（X04）；非阻塞增强不作为 B5.1 开工门槛；B4/C-01 实机验证保留（CP 最终资产修改种子映射/工作台配方后 `Data/Crops`/`Data/CraftingRecipes` 一致）。
- **B8/X03 相关（不阻塞 B5）**：X02 命名初始群体/来源映射 B8 前专项设计与验证（指纹/存档/多人/旧档回退，未配置保持默认）；X03-A 原版任务/特别订单消耗安全需先批准 Host 订单容器/托管与任务状态协调契约并实机验证，当前阻塞；X03-B B8 前混合模式委托，交付不重复结算；第三方配置按 D07 校验/冲突诊断/本地化回退与内容缺失不删除历史，自动适配为后续增强。**X03 专项排期（B5.1 更新）**：排在 B7 后 B8 前，依次 X03.1 设计、X03.2 普通任务、X03.3 订单托管转移返还、X03.4 完成奖励恢复、X03-R 审查实机；不永久拒绝遗传材料提交，完整方案须另行批准。
- **实机门禁（B10/专项）**：SpaceCore 1.28.4 游戏内技能页/图标/经验条/升级与职业选择/经验读取与增加/自身存档重载/分屏/双机（B5.1-R2 已真实注册，真实 XP 结算关闭）；B5.2-R 知识获取事件（种植/成熟/收获/克隆/育苗/种质库）真实游戏时序、预测/图鉴/种质库/工作台渲染/输入/缩放/手柄/分屏/本地化与隐藏信息不泄露；项目/贡献/科研伙伴 UI（检测界面不开发）；旧档 v1→v2 新档/保存读回/损坏恢复与版本迁移；主机/客机权限与只读同步（D02 主机/单人先行，无真实双机前不宣称通过）；CP 最终资产读取与工作台内容实机；C-01 实机门禁保持；`scripts/package-dev.ps1` 资源/布局校验（包不含第三方程序集）；不得以自动化结果替代 B10 玩法验收。

### B5.2 检测/知识/批量调查与阻塞记录（2026-12-18，历史阻塞记录；已由负责人产品决策解除并由 B5.2-R 取代）

- **起始/结束状态**：HEAD `35d99c7c12dffc2ad572d7a430b583d22a661b44`，分支 `feature/core-extraction-opencode`，工作区干净，远端同名分支指向同一提交；未修改生产/测试源码、配置、依赖、公共 API 或存档格式；未新增测试（核心检测行为、费用/批量/失败语义与 UI 方案未获批准，不能为未定义行为编写契约测试）；仅同步更新 `Docs/REQUIREMENTS.md`、`Docs/ROADMAP.md` 与本节。`RealRemoteWritesEnabled=false` 保持，未查询 GitHub Actions、未启动真实游戏、未提交/推送。
- **已有入口映射核查**：`CodexRuntime`/`CodexDiscovery.Observe` 仅记录接触/观察（物种、可观察表型、允许时倍性）；`CodexDiscovery.RecordDetection`/`InheritCloneDetection`/`InheritSexualOffspringDetection`、`CodexSession.RecordDetection`/`RecordContribution` 仅纯逻辑或测试调用，未接入正式玩法；`CodexSaveState` v2 `Detections` 只支持完整 `Mastered` 基因型结论；`GeneticsVisibility` 四档过滤已贯穿悬停/详情/图鉴/种质库/育种预测；`ContributionLedger` 具备稳定事件 ID/去重/容量边界但真实 XP 关闭；`GeneticsSkillConfig.ResearchAndDetectionCostMultiplier` 为中性 1.0，`researcher` 已注册但无检测费用入口；Host 只有只读 `IGeneticsHostEntityInspection`、种质库 `IGeneticsHostGeneBank` 与育苗专用金币事务 `IGeneticsHostBreeding.Nursery`（`FeePerItem`），无通用检测费用/扣费或检测操作入口。
- **阻塞原因**：检测项目/各档揭示内容、可检测材料范围、费用/耗时/解锁矩阵、批量上限/取消/部分完成/失败补偿/贡献触发、检测设备与 UI 方案未获批准（`BASE_DESIGN.md` 第 20 节、`ROADMAP.md` B5 清单明确待定）；Host 无权威检测费用与知识联合事务契约，Base 直接改金币或扩公共 API/存档格式均被任务边界禁止；因此检测闭环、批量、`researcher` 效果、检测 UI 与检测贡献记录全部停止并报告，未以占位配置或虚构数值冒充实现。
- **实际基线复跑（无源码改动）**：
  - `dotnet test StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj -c Release -p:IncludeLegacyReference=false`（加临时 `roslyn10` 编译器属性避开本机 CET 限制）→ **985/985 通过**（0 失败/0 跳过；保留 3 个既有测试工程 warning）。
  - `dotnet test StardewGenetics.Base/Tests/StardewGenetics.Base.Tests.csproj -c Release -p:IncludeLegacyReference=false`（同上）→ **150/150 通过**（0 失败/0 跳过）。
  - Core/Host/Base/`StardewGenetics.sln` Release Rebuild（隔离 `GamePath`、本地 `SpaceCorePath`、`EnableModDeploy=false`/`EnableModZip=false`）→ Core **0 警告/0 错误**、Host **0 警告/0 错误**、Base **2 个 MSB3277 警告/0 错误**、Solution **2 个 MSB3277 警告/0 错误**（SpaceCore 1.28.4 的 `System.Reflection.Metadata`/`System.Collections.Immutable` 8.0.0.0 与 net6.0 统一，未屏蔽）。
  - `scripts/package-dev.ps1`（环境变量提供隔离 `GamePath`、本地 `SpaceCorePath` 与 CET 绕行属性）→ 构建 2 个 MSB3277 警告/0 错误，`Package layout validation passed.`；Base/Solution 布局、三项依赖与禁止第三方 DLL 校验通过。
  - `git diff --check` → 通过；无源码/测试/配置改动。真实游戏、真实存档读回、双机/分屏与玩法验收未执行，全部保留 B10/专项；后续需先完成产品决策与 Host 权威费用契约审批，再另行授权 B5.2 实现。

### B5.2-R 遗传知识获取与可见性闭环自动化验收结果（2026-12-18，开发完成、自动化验收通过、实机验收待完成）

- **起始状态与范围**：起始 HEAD `35d99c7c12dffc2ad572d7a430b583d22a661b44`，分支 `feature/core-extraction-opencode`；保留上一轮未提交的 `Docs/REQUIREMENTS.md`、`Docs/ROADMAP.md`、`Docs/TESTING.md` B5.2 调查结论并标注历史/被取代，未丢弃有效调查记录。负责人确认遗传信息获取与展示统一由现有难度契约控制，独立遗传检测玩法延期且不再作为当前版本交付要求；未新增检测入口/费用/耗时/资源/技术解锁/批量检测/Host 检测费用事务/部分检测存档字段/研究员检测成本效果/真实 XP/新贡献生产入口；Core/Host 公共 API、遗传规则、存档格式与 `RealRemoteWritesEnabled=false` 保持，未查询 GitHub Actions、未启动真实游戏；本阶段按负责人授权统一提交并推送当前分支。
- **调查与实现**：
  - 四档 `GeneticsVisibility` 保持既有批准位集合（Casual 全位；Normal 缺染色体结构/性状条件；Hard 仅物种/可观察表型/精确表型值/倍性/已掌握遗传信息/家系世代；Hardcore 仅物种/可观察表型（定性）），未重定义难度；`CodexDiscovery.Observe` 记录物种/表型/允许时倍性，`RecordDetection`/`InheritCloneDetection`/`InheritSexualOffspringDetection` 语义与生产入口缺口已核查。
  - 新增 `Gameplay/CodexKnowledgeEvents.cs`：复用既有 `CodexSession.ObserveMaterial`/`InheritCloneDetection`/`InheritSexualOffspringDetection`，解析并处理种植/成熟/收获/无性繁殖/育苗/批次拆分合并/种质库存取合并事件；等价同遗传材料按 `GenotypeSignature` 等价继承、无性/育苗/体细胞收获/等价拆分合并/种质库身份变化复用既有掌握结论；自然授粉有性子代（`PollinationOffspringRegistration.MaterialId`）与 `core.breeding.start` 有性批次不继承；普通观察不写 `Mastered`、不调用 `RecordDetection`/贡献/XP；非法/超长载荷、客机/只读安全忽略。
  - `CodexRuntime.cs` 经 Host 公共 `IGeneticsHostApi.GetEvents`/`GetResources` 订阅只读事件（含 `core.breeding.nursery` 与种质库事件）并使用有界队列/主线程处理/保存前处理/切换清理；不修改 Host 事务/权限/网络。
  - `GeneBankRuntime.cs` 改为仅玩家实际打开/刷新种质库视图时记录可观察知识，难度切换与后台共享快照不自动观察，修复“难度切换自动转化为永久知识”的缺口；`GeneBankViewModel` 搜索/筛选/分组/计数/排序/比较仅使用可见字段。
  - 新增 `Gameplay/BreedingPredictionPresentation.cs`：`BreedingPredictionPolicy` 由现有 `GeneticsVisibility` 推导预测能力/字段可见性；`BreedingPredictionPresentation` 裁剪原始结果行/字段；`BreedingPredictionEngine` 去除 `HasMastered`/`FindMasteredGenotype` 依赖，保持 Core `PredictReproduction`/`SimulateReproduction` 计算、缓存与分批取消；休闲/普通允许预测不再被不存在检测入口阻断（普通仍隐藏染色体/连锁），困难仅合法兼容性/可见亲本表型摘要，硬核不提供分布仅保留操作必要反馈/已允许观察；预测不写 `Detections`/`Genotypes`/`Contributions`、不自动标记掌握、不修改 Core 规则。
  - 统一可见性/本地化：悬停/详情/植株/图鉴搜索筛选计数排序/种质库/工作台/预测共享过滤；更新中英本地化过期检测提示为“尚未掌握/不需要基因检测”，保留状态区分；保留 `ContributionKind.Detection`、贡献基础、SpaceCore 技能/职业注册，不开放真实 XP、不新增贡献入口、不实现研究员检测费用优惠、不删除职业；存档/迁移/容量/损坏拒绝/只读/协议 v2/客机只读与快照清空 `Contributions` 保持，`CurrentVersion=2` 与属性集合反射回归固定。
- **新增/更新测试**：新增 `B5R2KnowledgeAndPredictionTests` 9 项：① 四档难度下正常玩法（种植/成熟）知识获取/去重与展示前提/无检测/无贡献；② 收获/克隆/育苗等价继承与有性后代/有性批次不继承；③ 批次拆分合并/种植拆分/种质库存取合并等价复用与不同基因型不继承；④ 客机/只读/非法/超长载荷拒绝；⑤ 难度切换保知识且无贡献/XP/真实遗传修改；⑥ 预测策略四档与 `BreedingPredictionPresentation` 计算/展示分离；⑦ 未掌握/受限视图（Hardcore/Normal 未掌握/Hardcore 已掌握隐藏）搜索文本/分组/比较/客机共享/视图模型计数排序不泄露；⑧ 源码接线/无 `RecordDetection`/无 `RecordContribution`/无 `AddExperience*`/研究员成本未接线/旧 `HasMastered` 移除；⑨ 存档 v2 属性/版本/编解码/快照去贡献/客机拒绝/`RealRemoteWritesEnabled=false`。更新 B2/B3/B4 既有过期文案与 Normal 未掌握预测期望（改为按现有难度允许预测、状态不被写入掌握/贡献），未删除或跳过用例。
- **实际命令与结果**：
  - `dotnet test StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj -c Release -p:IncludeLegacyReference=false`（CET 临时 `roslyn10` 编译器属性）→ **985/985 通过**（0 失败/0 跳过；保留 3 个既有测试工程 warning：`PollinationTransactionTests`、`HarvestPhysicalMutationBatchTests`、`HostRecoveryJournalTests`）。
  - `dotnet test StardewGenetics.Base/Tests/StardewGenetics.Base.Tests.csproj -c Release -p:IncludeLegacyReference=false`（同上）→ **159/159 通过**（0 失败/0 跳过；继承 B5.1-R2 150 + B5.2-R 新增 9）。
  - Core/Host Release Rebuild（隔离 `GamePath`、本地 `SpaceCorePath`、`EnableModDeploy=false`/`EnableModZip=false`）→ **0 警告/0 错误**（Core、Host）。
  - Base Release Rebuild → **0 错误，2 个 MSB3277 警告**（SpaceCore 1.28.4 的 `System.Reflection.Metadata`/`System.Collections.Immutable` 8.0.0.0 与 net6.0 6.0.0.0 统一）；Solution Release Rebuild → **0 错误，2 个同类 MSB3277 警告**；均为既有依赖环境警告，未屏蔽/未升级目标框架/未复制第三方程序集。
  - `scripts/package-dev.ps1`（环境变量提供隔离 `GamePath`、本地 `SpaceCorePath` 与 CET 绕行属性）→ 构建 2 个 MSB3277 警告/0 错误，`Package layout validation passed.`；Host/Base 白名单、三项依赖与禁止第三方程序集/包不含 Host/Core/StardewUI/SpaceCore 校验通过。
  - `git diff --check` → 通过。
- **未验证与实机门禁**：未启动真实游戏；真实 Host 事件时序（种植/成熟/收获/种子制造机克隆/育苗/种质库/自然授粉有性子代）、真实 SMAPI 存档读写与 v1→v2 迁移/损坏恢复、真实 StardewUI Continued 渲染/输入/缩放/手柄/分屏/本地化、真实双机/重连/客机只读权限、长期性能与玩法平衡均未实机验证，保留 B10 与专项验收；自动化/构建/打包通过不代表实机验收通过，独立检测玩法未实现且不作为当前版本交付要求。SpaceCore 1.28.4 的 2 个 MSB3277 构建警告保留记录（未屏蔽/未升级目标框架/未复制第三方程序集），全部实机验收门禁保留，`RealRemoteWritesEnabled=false` 保持。
- **判定：开发门禁与实机/发布门禁**：B5.2-R **开发完成、自动化验收通过、实机验收待完成**；开发门禁已通过，允许后续按阶段推进 B5.3 开发，但实机/发布门禁保留，真实 XP 开放仍须先完成 SpaceCore 保存/同步时序、至多一次策略及相关专项验证，不将开发完成或自动化通过等同于实机/发布通过；本轮未进入 B5.3/B6。困难模式下，独立检测玩法延期后新增“已掌握”遗传知识的正常途径有限（既有合法掌握知识仍可显示并随等价无性材料继承，普通观察不写成 `Mastered`），登记为 **B10 玩法评估项**，不重新引入独立检测玩法，也不得借此绕过可见性/自动掌握约束。

### B4-R 文档收敛自审记录（2026-12-18，纯文档阶段）

- **起始状态**：实际 HEAD `58cd23c2b0a67a7e330792fb409bf79cd2c0423a`，分支 `feature/core-extraction-opencode`（跟踪 `origin/feature/core-extraction-opencode`），工作区起始干净（`git status --porcelain` 无输出）。
- **本轮修改范围**：仅更新 11 个文档文件：`Docs/API.md`、`Docs/ARCHITECTURE.md`、`Docs/BASE_DESIGN.md`、`Docs/EXTENSIONS.md`、`Docs/MULTIPLAYER.md`、`Docs/PERSISTENCE.md`、`Docs/REQUIREMENTS.md`、`Docs/ROADMAP.md`、`Docs/TESTING.md`、`StardewGenetics.Base/README.md`、`StardewGenetics.Host/Docs/API.md`。`git diff --name-only` 核查无 `.cs`、`.csproj`、`.json`、`.sml`、`.png`、`.ps1`、`.yml` 修改；未修改生产/测试源码、配置、依赖、`AGENTS.md` 或存档格式；未新增文档文件。
- **未运行项**：纯文档阶段未运行 `dotnet test`、`dotnet build`、打包脚本或真实游戏/双机测试（无需也不冒用历史结果；Production Tests 985/985、Base Tests 118/118、Release Build 0 警告/0 错误仅为既有历史基线）；未查询 GitHub Actions、未启动真实游戏、未修改游戏 Mods/存档。`RealRemoteWritesEnabled=false` 保持（`StardewGenetics.Host/SmapiNetworkAdapter.cs` 未修改）。
- **自审检查与结果**：
  - `git diff --check` 通过（退出码 0，无空白错误/冲突标记）。
  - 修改文件范围检查：仅文档文件，未暂存/修改任何源码、测试、构建或内容资产。
  - 引用检查：对本轮 11 个文档中的 Markdown 相对链接逐项解析，0 个断链。
  - 编号检查：`REQUIREMENTS.md` 新增 B18–B46 共 29 行需求表行，全部唯一存在；P01–P08 追踪矩阵只引用已定义需求与阶段；原有 C/H/B01–B17/E 编号未重排。
  - 表格检查：REQUIREMENTS B4-R 节、PERSISTENCE B4-R 节、MULTIPLAYER B4-R 节、TESTING A–L 矩阵及 ROADMAP/BASE_DESIGN 全表列数一致，无错列。
  - 原则与覆盖检查：P01–P08 均映射到需求、阶段与 A–L 验收；A–L 每项均有前置、可检查步骤、合格标准与验收层级；B0–B4 调查覆盖任务列出的全部子项并给出实际路径/类型/方法/证据；B5 准备清单覆盖原有任务、新增需求、B1–B4 前置缺口、可延后增强、底层最小扩展、SpaceCore 风险、检测/知识/可见性依赖、科研贡献归属、开发顺序、自动化/实机验收与弹性协作适用性。
  - 边界检查：未修改 Core/Host/公共 API/存档格式；未开放远端写入；未提前实现 B5；未将计划/部分实现标为已实现或实机验收；未创建新文档/未调整文档目录结构。
- **发现并已在本轮文档内修正的自审问题**：追踪矩阵初稿 P06/P08 行遗漏 B 前缀（已修正为 B45/B35）；PERSISTENCE 一处“专家品鉴”笔误（已改“专业品鉴”）；MULTIPLAYER 一处“多人才协议”笔误（已改“多人协议”）；REQUIREMENTS 一处 `GenBankPresentation` 拼写（已改 `GeneBankPresentation`）与不存在类型名 `HostGrant`（已改为 `HostGeneBankIntentValidation.cs`）。
- **Git 交付**：按任务授权仅暂存上述 11 个文档并提交到当前分支、推送当前分支（未强推、未合并 master、未发布、未查询 Actions）；提交 SHA 与最终工作区状态见交付报告。本轮结束后停止，不进入 B5。

### B5.3 科研贡献、技能成长与职业体系闭环自动化验收结果（2026-12-18，开发完成、自动化验收通过、实机验收待完成；真实 XP 默认关闭）

- **起点与环境**：起始 HEAD `ffc241f7be077576617a7493be7d7e2c96c97ff9`，分支 `feature/core-extraction-opencode`，工作区起始干净；未提交/推送、未查询 GitHub Actions、未启动真实游戏、未修改 Core/Host/公共 API/遗传算法/材料事务/远端门禁/第三方依赖或 SpaceCore 存档；`RealRemoteWritesEnabled=false` 保持。本地 .NET SDK 11.0.101 + 既有 CET 临时 `roslyn10` 编译器绕行；Base 构建通过 `GamePath`/`SpaceCorePath` 指向本地 Stardew Valley 1.6.15 + SpaceCore 1.28.4 只读引用（`EnableModDeploy=false`/`EnableModZip=false`，未部署到游戏目录）。
- **新增/更新测试**：新增 `B53ProgressionTests` 15 项：① 科研稳定领域标识（物种/性状/等位基因/结构/实际突变/规范跨物种/稳定品种/奖励与事件 ID）且记录无 XP/等级/职业字段，Commission/Engineering 范围契约；② 默认资产配置值、真实 XP/每日汇总默认关闭、实践 5/1/2 与 50/150/100/50/10、技术 0/1/2/3/5/6/8/10（4/7/9 不填）、非法配置/职业倍率/越界拒绝；③ 关闭模式只记 `Unsettled` 不调用、开启不追溯、永久事实全农场一次（其他玩家不可重复）、研究员科研 25→31/40→50 且实践不受影响、单次调用/单次标记、难度不影响；④ 网关不可用不登记不调用、不确定/异常保留 `Attempted` 不重试不补发、奖励容量上限无副作用、客机/只读拒绝；⑤ 实践 50→50、150→100、300→115 边界，批量 3×10 与逐次结果/总调用等价；⑥ 固定精度余数不逐次向上取整、10% 尾段累计 1、配置变更不重算历史、旧日/未来日/重复事件不发放、跨玩家独立；⑦ 16 玩家日状态/512 近期事件容量 fail-closed、日期推进清理、容量满时同事件科研仍可登记而实践跳过、旧事件清理后不重放、重载余数/幂等延续；⑧ 每日基础上限截断且保持幂等；⑨ 事件归属解析（明确 player 容器唯一匹配/冲突拒绝）、有性批次实际快照输出/自然授粉子代结构与实践、克隆数量、育苗成品、实际注册突变才计稀有突变/伪造突变规则不计；⑩ 知识事件仅真实新观察产生事实（初始化 Encountered 首次观察可发现、Observed 旧档不追溯、悬停/重复/非事件观察不奖励、不自动掌握）；⑪ v1 迁移空进度、旧 v2 缺字段兼容、显式 null/未知/重复事实/非法值/损坏当前 v2 fail-closed 不覆盖、客机快照清空四类个人数据且客机写入拒绝、重载状态/余数保持；⑫ 六职业配置/父分支边界、研究员/选育专家纯计算、批次上限 15 预览/请求、Host 上限 100、育种家等四项保持中性未生效；⑬ 技术配置/关闭安全 0 级/启用 1 级/自定义等级、旧配方不撤销、零级 2 物种+2 性状 130 经验达 1 级、四难度一致；⑭ 四档概览实际等级经验/下级、职业 Active/Not selected 与阻塞/计划说明、技术 Unlocked/Locked/Planned/Native/安全覆盖/公共设施、个人仅发现者统计、最近贡献 `Unsettled/Attempted/Granted` 标注、无内部事实键/ID/隐藏结构/固定奖励表、客机不显示私有贡献、四难度文本一致；⑮ 中英 70 个 progression 键完整、SML 概览绑定、运行期接线/单一 SpaceCore 调用边界/未来事实仅契约/`RealRemoteWritesEnabled=false` 源码检查。同步更新 B51R1/B51R2/B5R2/BaseArchitecture 中“无任何 AddExperience/属性集合/单一适配边界”的旧断言以允许唯一 `TryAddExperienceOnce` 受控边界并继续禁止其他源码直接调用/禁止直接改 SpaceCore 存档；未删除/跳过有效测试。
- **实际命令与结果**：
  - `dotnet test StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj -c Release -p:IncludeLegacyReference=false -p:CscToolPath=<临时roslyn10> -p:CscToolExe=csc.exe -p:UseSharedCompilation=false` → **985/985 通过**（0 失败/0 跳过；保留 3 个既有测试工程 warning：`PollinationTransactionTests`/`HarvestPhysicalMutationBatchTests`/`HostRecoveryJournalTests`）。
  - `dotnet test StardewGenetics.Base/Tests/StardewGenetics.Base.Tests.csproj -c Release -p:IncludeLegacyReference=false`（同编译器属性）→ **174/174 通过**（0 失败/0 跳过；继承 B5.2-R 159 + B5.3 新增 15）。
  - Core/Host Release Rebuild（`-c Release -t:Rebuild -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false` + 隔离/只读 `GamePath`/`SpaceCorePath`）→ Core **0 警告/0 错误**、Host **0 警告/0 错误**。
  - Base Release Rebuild → **0 错误，既有 2 个 MSB3277**（SpaceCore 1.28.4 的 `System.Reflection.Metadata`/`System.Collections.Immutable` 8.0.0.0 与 net6.0 6.0.0.0 统一；未新增警告类型/未屏蔽/未升级目标框架/未复制第三方程序集）；Solution Release Rebuild → **0 错误，同类既有 2 个 MSB3277**。
  - `powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\package-dev.ps1`（环境变量提供 `GamePath`/`SpaceCorePath`/CET 绕行属性）→ 构建 2 个既有 MSB3277 警告/0 错误，`Package layout validation passed.`；Host/Base 白名单、三项必需依赖、禁止第三方程序集与包不含 Host/Core/StardewUI/SpaceCore 校验通过。
  - `git diff --check` → 通过（退出码 0，无空白错误/冲突标记）。
- **未验证与实机门禁**：未启动真实游戏/服务器；真实 Host 事件时序（种植/成熟/突变/收获/种子制造机克隆/育苗/育种批次/自然授粉）、真实 HUD 与 StardewUI 科研概览渲染/滚动/输入/缩放/手柄/分屏、真实 SMAPI 存档读写与 v2 兼容字段读回、真实 SpaceCore `AddCustomSkillExperience` 经验/升级/职业选择/满级 `MasteryExp` 与 `OnSaving` 回调顺序、真实异常/崩溃窗口、双机/客机只读/重连/SpaceCore 技能同步、长期性能与 B10 数值平衡均未实机验证，保留 B10 与专项实机门禁；真实 XP 默认关闭，不宣称严格至多一次或实机验收通过。
- **判定**：**B5.3 开发完成、自动化验收通过、实机验收待完成**；真实 XP 保持默认关闭；育种家费用权威、繁育专家产出/消耗权威、基因工程师 B6、遗传学家未来阶段，以及等位基因/跨物种/稳定品种/委托/工程奖励延期如实记录；未进入 B5.4/B6，等待审查与 Git 提交授权。

### B5.3-R1 通用玩法权威策略与职业效果闭环自动化验收结果（2026-12-18，开发完成、自动化验收通过、实机验收待完成）

- **起点与环境**：起始 HEAD `f63e1e3215855d502658210689f48d4b99ce393d`（B5.3 已提交），分支 `feature/core-extraction-opencode`，工作区起始干净；未 add/commit/push、未查询 Actions、未启动真实游戏、未修改 Core 遗传算法/既有事务体系/远端门禁/第三方依赖或 SpaceCore 存档；`RealRemoteWritesEnabled=false`、`RealExperienceSettlementEnabled=false` 保持。本地 .NET SDK 11.0.101 + 既有 CET 临时 `roslyn10` 编译器属性；隔离/只读 `GamePath`/`SpaceCorePath` 指向本地 Stardew Valley 1.6.15 与 SpaceCore 1.28.4（`EnableModDeploy=false`/`EnableModZip=false`，未部署游戏目录）。
- **新增/更新测试**：新增 Production `B5R1GameplayPolicyTests` 11 项：① StartupApi 育种请求幂等/冲突/客机拒绝与能力位；② PhysicalInventoryGuard 受管理未绑定实体物品允许计划增量但前置观察/指纹/拒绝下降；③ 策略注册命名空间/重复/非法/容量/冻结/访问；④ StartupApi 策略注册/冻结/预览客机与未授权拒绝/Complete 冻结；⑤ 金币多倍率组合顺序无关（1000×0.75×0.8=600）、跨命名空间第三方组合、半值远离零取整（7.5→8、22.5→23 与逐次取整例外）、合法免费与基础规则缺失；⑥ 基础规则冲突/异常/非法倍率/未生效非 1/精度/范围/溢出/策略上限/极小消耗组合截断防护日志拒绝；⑦ 产出 +25% 四次 1 累计 5、育苗消耗 -20% 批量/逐次等价与跨天、编码读回/损坏拒绝/切档隔离/容量 256 fail-closed；⑧ 职业暂失冻结恢复、配置倍率/策略版本变化不继承旧余数；⑨ 育苗规划权威费用/消耗/余数/载荷/恢复日志/金币证据/提交读回，伪造费用/预览变化重新确认/最低资源（4 收 5 苗、8 苗拒绝）/消耗 0 保留来源；⑩ 人工杂交权威费用 23（22.5）、伪造费用/预览变化/金币不足拒绝、合法免费、开始事件金币证据/载荷校验；⑪ ClonalProductionPreparation 钩子持久化余数、4 次 1/1/1/2=5 与唯一身份/数量守恒、钩子失败回滚。另更新既有 Production B4HostBreeding 等回归（保留 3 个既有测试工程 warning）。新增 Base `B5R1GameplayPoliciesTests` 5 项：Base 命名空间基础规则/策略注册与冻结、职业回调生效/身份不匹配不生效、0.75/1.25/0.8 与 +25% 四次 1→5、免费配置/配置变化基础规则、双语键/SML/源码接线/UI 与真实 XP 默认关闭/延期职业标记；同步更新 B4Workbench（Host 报价、明细展开、预览变化重新确认、阻塞阻止提交）、B51R1/B51R2/B53/B4R1/BaseHostApiContract/B4Assets 等既有测试以匹配新默认值与接线（未删除/跳过有效测试）。
- **实际命令与结果**（环境变量提供 `GamePath='C:\storygames\8007\steamapps\common\Stardew Valley'`、`SpaceCorePath='<GamePath>\Mods\SpaceCore'`、`CscToolPath=<临时roslyn10>`、`CscToolExe=csc.exe`、`UseSharedCompilation=false`）：
  - `dotnet test StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj -c Release -p:IncludeLegacyReference=false` → **996/996 通过**，0 失败/0 跳过（退出码 0；保留 3 个既有测试工程 warning：`PollinationTransactionTests` CS8604、`HarvestPhysicalMutationBatchTests` CS0219、`HostRecoveryJournalTests` CS8604）。
  - `dotnet test StardewGenetics.Base/Tests/StardewGenetics.Base.Tests.csproj -c Release -p:IncludeLegacyReference=false` → **181/181 通过**，0 失败/0 跳过（退出码 0；无警告）。
  - Core Release Rebuild → 0 警告/0 错误（退出码 0）；Host Release Rebuild → 0 警告/0 错误（退出码 0）；Base Release Rebuild → 0 错误、**2 个既有 MSB3277**（SpaceCore 1.28.4 BCL 8.0 引用统一，未新增/未屏蔽/未升级框架/未复制第三方 DLL）；Solution Release Rebuild → 0 错误、2 个同类既有 MSB3277（退出码 0）。
  - `powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\package-dev.ps1`（同环境变量）→ 构建 2 个既有 MSB3277 警告/0 错误，`Package layout validation passed.`（退出码 0；Host/Base 白名单与禁止第三方程序集校验通过）。
  - `git diff --check` → 退出码 0（仅 Git 提示 `ProgressionOverview.cs`/`B53ProgressionTests.cs` LF 将转 CRLF，无空白错误/冲突标记）；`assets/breeding.json`、`i18n/default.json`、`i18n/zh.json`、Host/Base `manifest.json` JSON 解析与 i18n 862 键中英对齐/无重复键校验通过（既有未修改 `assets/genetics.json` 不纳入本次 ConvertFrom-Json 大小写重复键限制误报）。
- **未验证与实机门禁**：未启动真实游戏/服务器；真实游戏内工作台育苗/人工杂交费用扣除与重新确认交互、种子制造机产出策略/额外产物绑定/库存容量/补偿、真实 SMAPI 保存读回与崩溃窗口、真实 SpaceCore 职业选择/存档同步、真实 StardewUI 渲染/输入/缩放/手柄/分屏、双机/客机只读/重连、长期性能与 B10 数值平衡均未实机验证，保留 B10 与专项实机门禁；不宣称未经验证的原子性或实机验收通过。
- **判定**：**B5.3-R1 开发完成、自动化验收通过、实机验收待完成**；基因工程师 B6、遗传学家 B8/B9 及其他未实现效果延期；真实 XP 默认关闭，`RealRemoteWritesEnabled=false` 保持；等待审查及 Git 提交授权，不进入 B6。

### B5.3-R2 定向收敛自动化验收结果（2026-12-18，开发完成、自动化验收通过、实机验收待完成；主动余额废弃待用户确认）

- **起点与环境**：起始核查 HEAD `9b236e097d78104367b35810d680234e49ffee23`（B5.3-R1 独立提交，与 `origin/feature/core-extraction-opencode` 一致），但工作区存在既有 B5.3-R2 未提交 WIP；经用户明确授权在保留现有修改前提下继续收敛与验收，未覆盖或回退既有修改。验收期间本地 HEAD 为外部快照 `2ee474df595704cce8807bb84953b35b2876c0e1`（提交信息“临时”，非本会话创建/提交，未推送），其上保留本会话未提交修正；分支 `feature/core-extraction-opencode`，本会话未执行 add/commit/push/reset/restore/clean、未查询 Actions、未启动/部署真实游戏、未进入 B5.4/B6；`RealRemoteWritesEnabled=false`、`RealExperienceSettlementEnabled=false`、`DailyPracticeSummaryEnabled=false` 保持。沿用 .NET SDK 11.0.101、仓库外临时 `%TEMP%\opencode\roslyn10`（`CscToolPath`/`CscToolExe=csc.exe`/`UseSharedCompilation=false`）与只读 `GamePath='C:\storygames\8007\steamapps\common\Stardew Valley'`、`SpaceCorePath='<GamePath>\Mods\SpaceCore'`（`EnableModDeploy=false`/`EnableModZip=false`，未修改游戏目录或存档）。
- **源码收敛修正**：审查发现无生效策略分支原会删除当前基础组合键下的非零余数条目，属于无永久失效证据的非零静默清理；已移除该旧残留清理路径，仅保留匹配组合评估余数为 0 时的删除语义。
- **新增/更新测试**：新增 Production `B5R3ConvergenceTests` 8 项：① 余数活跃/可恢复冻结分类、职业暂失冻结恢复、倍率变化生成新键而旧余额保留并可恢复原组合、策略版本升级保留旧版本余额、输入状态不可变；② 当前未匹配引擎不清理旧策略组合冻结余额；③ 256 条容量满诊断、不逐出/不静默清理、同组合归零删除释放容量；④ 旧存档无扩展按空读取、写入/读回/修订冲突；⑤ 预览与拒绝计划不改变余数/冻结条目；⑥ 育苗 0.8 顺序消耗 4 来源→5 产物（首步零消耗、总消耗 4、无剩余余数）与不合格来源拒绝；⑦ 无生效策略时育苗/克隆基础组合键下非零冻结条目原样保留；⑧ 评估归零的清理候选在育苗规划因无空位被拒绝时不写入存储且余数修订不变。新增 `ClonalProductionPreparationTests.HostStateCallbackMayOnlyModifyExtensionsAndFailureLeavesCandidateUnchanged` 1 项：回调仅写扩展成功提交、回调改生命周期或家系/扩展后返回 true 整候选拒绝且存储/来源/扩展不变、回调写扩展后返回 false 或抛异常整候选拒绝。更新既有 `B5R1GameplayPolicyTests.PhysicalInventoryGuardAllowsOnlyProvenUnboundOutputIncrease`（普通 `ForPlan` 拒绝单输出/两变更增量、专用守卫仅接受受控克隆两变更、拒绝下降/非克隆/已绑定/同材料/未减量来源/指纹变化/观察漂移）与克隆失败断言（失败后来源仍 active、原数量、无克隆记录）。未实现主动余额废弃清理，故“授权清理（若实现）”对应测试不适用（不伪造通过）；现有事务失败/补偿覆盖候选回调失败与计划拒绝不改余数。未删除/跳过/弱化有效测试。
- **实际命令与结果**：
  - `dotnet test StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj -c Release -p:IncludeLegacyReference=false`（加 CET 属性）→ **1005/1005 通过**，0 失败/0 跳过（退出码 0；仅保留 3 个既有测试工程 warning：`PollinationTransactionTests` CS8604、`HarvestPhysicalMutationBatchTests` CS0219、`HostRecoveryJournalTests` CS8604；新增测试无新增警告）。
  - `dotnet test StardewGenetics.Base/Tests/StardewGenetics.Base.Tests.csproj -c Release -p:IncludeLegacyReference=false`（同环境）→ **181/181 通过**，0 失败/0 跳过（退出码 0；无警告）；保留 Base 默认 0.75/1.25/0.8、研究员/选育专家与延期职业语义。
  - Core Release Rebuild → 0 警告/0 错误（退出码 0）；Host Release Rebuild → 0 警告/0 错误（退出码 0）；Base Release Rebuild → 0 错误、**2 个既有 MSB3277**（SpaceCore 1.28.4 BCL 8.0 引用统一，未新增/未屏蔽/未升级框架/未复制第三方 DLL）；Solution Release Rebuild → 0 错误、2 个同类既有 MSB3277（退出码 0）。
  - `powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\package-dev.ps1`（同环境变量）→ 构建 2 个既有 MSB3277 警告/0 错误，`Package layout validation passed.`（实际退出码 0；Host/Base 文件白名单、三项必需依赖与禁止第三方程序集校验通过）。
  - JSON/i18n 校验：Node `JSON.parse` 验证 `StardewGenetics.Base/assets/breeding.json`、`i18n/default.json`、`i18n/zh.json`、Host/Base `manifest.json` 解析通过；`default.json`/`zh.json` 各 862 键且键集合完全一致（0 缺失/0 多余/0 重复键）；`git diff --check` 退出码 0（仅 Git 提示若干修改文件 LF 将转 CRLF，无空白错误/冲突标记）。
- **未验证与实机门禁**：未启动真实游戏/服务器；真实游戏内种子制造机克隆扩容绑定与补偿、工作台育苗/杂交确认与扣费、真实 SMAPI 保存读回与崩溃窗口、真实 SpaceCore 职业状态/存档同步、真实 StardewUI 渲染/输入/缩放/手柄/分屏、双机/客机只读/重连、长期性能与 B10 数值平衡均未实机验证，保留 B10 与专项实机门禁；主动废弃非零余数余额的维护入口/授权/影响范围/确认/不可恢复语义待用户确认；不宣称严格原子性或至多一次，不宣称实机验收通过。
- **判定**：**B5.3-R2 开发完成、自动化验收通过、实机验收待完成；主动余额废弃语义待用户确认**；`RealRemoteWritesEnabled=false`、真实 XP/每日汇总默认关闭保持；等待审查与 Git 提交授权，不进入下一阶段/B6。

### B6.0 基因工程调查阶段验证记录与 G 测试矩阵（2026-12-18，仅文档；矩阵未运行）

- **起点与边界**：分支 `feature/core-extraction-opencode`，HEAD `cf4cb633af02ffc7ab298ae9f3e2cc6b73402e08`（`B5.3-R2 定向收敛` 已提交），`origin/feature/core-extraction-opencode` 与本地一致，工作区起始干净；仅编辑现有文档，未修改生产/测试源码、游戏目录或存档；未 add/commit/push/reset/restore/clean、未改 master、未合并 PR、未发布、未查询 Actions、未启动游戏、未进入 B6.1；`RealRemoteWritesEnabled=false`、`RealExperienceSettlementEnabled=false`、`DailyPracticeSummaryEnabled=false` 保持。
- **本轮验证性质**：B6.0 为纯文档调查/归档，**未运行任何构建或测试**（不冒用 Production 1005/1005、Base 181/181 等历史基线，也不将它们计为 B6 验证）；仅执行 `git diff --check` 与最终 `git status`/变更清单核查，结果见交付报告。B6.1–B6.5 实现时必须按各自批次实际运行相关测试/构建并记录真实命令/结果/警告，不得用本设计矩阵冒充通过。
- **既有相关覆盖（背景，不等于 B6 已覆盖）**：Core `RuntimeEngineeringTests`、`OperationRegistryTests`、`LocusEditingTests`、`ChromosomeEditingTests`、`SparseLocusEditingTests`、`StructureAssessmentTests`、`CarrierRecipeTests`、`CarrierTransferPlanTests`、`CarrierInventoryScanTests`、`CarrierBindingTests`、`SegregationOperationTests`；旧 `StardewGenetics.Tests/EngineeringTests.cs` 仅旧引擎；Host `B4HostBreedingTests`、`HostRecoveryJournalTests`、`B5R1GameplayPolicyTests`、`B5R3ConvergenceTests`；Base `B4WorkbenchTests`、`B4R1FinalAssetContentTests`、`B5R1GameplayPoliciesTests`、`B5R2KnowledgeAndPredictionTests`、`B53ProgressionTests`、`BaseArchitectureTests` 等。它们验证现有通用原语/传统育种/策略/可见性/架构，不覆盖单等位基因承载物、工程提取/编辑、工程任务三态、游戏小时/跨日时钟、工程策略/职业冻结或四页工作台。

#### G 矩阵（设计；目标批次 B6.1–B6.5；层级 A=自动化/纯逻辑/契约，F=故障注入/恢复，R=真实游戏/UI/多人/性能 TODO）

| 编号 | 类别 | 必须验证的内容（含反例/边界） | 目标批次 | 层级与现有缺口 |
|---|---|---|---|---|
| G01 | 合法/非法编辑 | 等位基因替换合法成功；非法位点/等位基因/供体/目标副本/材料角色（植株、非可编辑收获物等）拒绝；不直接改表型、不凭空产生等位基因；结构/倍性编辑明确拒绝；原子多位点任一非法/资源不足整笔拒绝且无部分结果/耗材；跨物种仅在 Core 合法性/能力契约内允许 | B6.1（纯 Core）、B6.2（事务拒绝） | A/F；现有 `LocusEditing`/`SparseLocusEditing`/`ChromosomeEditing`/结构测试仅原语，无 D12 提取/编辑与原子编排 |
| G02 | 副本/多倍体 | 指定同源染色体副本精确替换；二倍体/三倍体/四倍体（如葡萄/草莓模型）按实际替换等位基因计数计费与消耗载体；副本索引/相位未知/缺失位置校验；部分副本/多倍体非目标副本保持不变；不能以总倍性代替实际替换数；多倍体载体消耗不足整笔失败 | B6.1、B6.3 | A；现有 `StructureAssessment`/`SparseLocusEditing` 测试可复用，多倍体工程计费/耗材无覆盖 |
| G03 | 跨物种兼容 | Core 合法性下的跨物种编辑/提取成功路径与规则指纹；不兼容物种/schema/结构/材料/权限拒绝；物种能力契约缺失/未注册拒绝；不把“跨物种”扩大为无限制编辑；旧跨来源配子组合不混入 | B6.1、B6.2 | A；现有 Core `LocusEditing` 有物种限制/同 schema 约束，无 D12 跨物种合法契约/测试 |
| G04 | 承载物守恒 | 1 来源+1 空白载体→1 已装载载体，来源材料实际消耗、空白载体实际消耗；永久不衰减；一次性使用按实际替换数消耗匹配载体；不同等位基因/位点/来源物种/来源材料/日期/空载与满载不得等价堆叠；同身份规则等价载体可堆叠/拆分/转移/合并/消耗并保持数量/来源守恒；不能复制来源或产生多份载体；取消/未执行/失败不耗 | B6.1（模型/规划）、B6.2（库存/事务）、B6.4（展示/检索） | A/F；现有 `CarrierService` 整记录载体/转移测试不覆盖单等位基因/来源/日期/堆叠反例与守恒 |
| G05 | 身份/溯源 | 工程消耗源材料并创建独立新身份（不复用来源 ID）；血缘 `Engineering` 单亲保留世代；遗传变化历史/来源物种/来源材料/日期/载体/操作者/规则快照链可追溯；不自动登记品种或赋予稳定性资格；不同结果身份唯一且可查询；承载物来源链/普通箱/回收后仍可验证 | B6.1、B6.2、B6.4 | A/F；现有 `LineageService.Engineering`/`ChangeGenetics` 原语可复用，无 D12 载体/任务/档案溯源端到端覆盖 |
| G06 | 预览纯净 | Host 权威预览无副作用、不持久化、不扣资源/费用/载体/不建任务、不改变修订/余数/策略状态；普通/高级模式/权限变化下预览字段一致遵循可见性；预览变化（费用/耗时/容量/策略/资源/规则）后执行拒绝并要求重新确认；并发/重复预览不损坏状态 | B6.2、B6.4 | A；现有 `B5R1GameplayPolicyTests` 有现有操作预览无副作用，B6 工程预览/UI 全路径无覆盖 |
| G07 | 费用/时长/容量 | 总费用公式 500G×n×(1+(n−1)×20%) 及配置覆盖、Host 权威取整/边界/溢出/不足金币拒绝；提取 2 游戏小时、编辑 1 游戏日+每额外 2 小时；游戏分钟/跨日/睡眠跳过/晕倒/暂停/菜单/主机时间同步语义；取整方向/上下限；并行槽位与单次编辑容量分别校验、满载拒绝、释放后可调度；开始后不主动取消、未开始/失败不耗；不把游戏日等同现实 24h | B6.2（通用时间/容量）、B6.3（策略/数值）、B6.5（回归） | A/F/R；现有策略仅金币/消耗/产出与整日育种，无 `ProcessingDuration`/`OperationCapacity`/游戏小时时钟；真实时间事件需 R |
| G08 | 职业冻结 | Lv5 提取/制备、Lv6 1 等位基因、Lv7–10 2–5 等位基因解锁/配方正确且不建独立科技树；基因工程师激活时 −25% 费用、−25% 时间、单次编辑容量 +2、不折扣载体；提交时冻结策略快照，之后职业暂失/切换/配置变更不回改已提交任务/费用/时间/容量；新提交按真实当前职业/配置重新报价；SpaceCore 真实职业仅经唯一适配边界、上下文玩家匹配；真实 XP 仍默认关闭、不自动发放/登记 | B6.3、B6.5；真实职业 R | A/F/R；现有 `GameplayProfessionPolicies`/`B5R1` 可参考，`gene_engineer` 未接线、无提交冻结/不折扣载体测试；真实 SpaceCore 职业 R |
| G09 | 并发/重放/幂等 | 重复提交相同请求+相同意图返回复用/幂等不二次扣料/建任务；同请求不同内容冲突拒绝；重复完成/领取相同/不同载荷幂等/冲突；旧请求/跨读档/保存重载后的结果查询与缓存不依赖会话内存；并发点击/双请求/任务与领取竞争；状态修订变化不误重放；未知/缺失归属不派发 | B6.2、B6.5 | A/F/R；现有 `HostBreeding` 内存缓存与 Core 回执/指纹可参考，无工程任务持久幂等/跨读档/竞争覆盖；真实并发 R |
| G10 | 存读档 | `Processing/Ready/Claimed` 全状态与任务 ID/操作者/输入快照/编辑方案/规则与策略快照/时间/结果身份/托管槽/恢复日志/载体身份与堆栈编码往返；旧档/无扩展默认、损坏/未知版本/非法/重复/超长 fail-closed 不覆盖原文；读档后时间到期、领取、重复操作/依赖缺失行为一致；跨存档/切档不串任务/载体/余数 | B6.2、B6.5 | A/F/R；现有 Core 检查点/扩展/恢复测试可复用，无工程任务/单等位载体 schema 与读回；真实 SMAPI 存档 R |
| G11 | 缺失依赖 | 缺失物种/schema/载体定义/配方/规则/职业策略/槽位映射时保留任务并阻塞，不丢弃、不完成出非法结果、不静默重置/清空载体/材料；依赖恢复后按明确规则继续/仍拒绝，不重复扣料/发奖；已提交任务快照与当前定义变化的行为符合批准设计 | B6.2、B6.5 | A/F；现有缺失定义/保护加载可参考，无工程任务保留/阻塞/恢复覆盖 |
| G12 | 故障注入/崩溃窗口 | 在提交物理扣料/扣费后 Core 提交前、Core 提交后任务/结果未写、完成结果身份/Ready/托管槽边界、领取物品已写入但 Claimed/托管未提交、日志/检查点损坏或未收敛、保存中断等注入失败/异常/超时；恢复依据证据前滚/回滚/隔离/冻结，不重复扣料/产物/不丢已提交结果/不静默清理；不声称严格原子或至多一次；与既有保存/恢复门禁一致 | B6.2、B6.5 | F/R；现有 `HostJointRecoveryJournal`/保存门禁可复用，无工程路径注入矩阵；真实游戏崩溃/Saving-Saved R |
| G13 | 领取失败/满包 | 背包满/无合适槽/槽位变化/物品被占用时领取失败保持 `Ready`，产物仍在托管、不丢不复制不扣额外资源；腾出空间后可再次领取；重复领取/并发领取仅一次成功；领取后状态 `Claimed` 与产物/托管槽/恢复证据一致；工作台显示明确原因与重试 | B6.2、B6.4、B6.5 | A/F/R；现有育种满包保留可参考，无工程任务领取失败/重复领取覆盖；真实背包 UI R |
| G14 | 隐藏信息/可见性 | 四档 `GeneticsVisibility` 下四页工作台普通/高级切换不丢方案；高级仅显示合法可见副本/位点/连锁/溯源；隐藏基因型/位点/连锁/来源/计数/排序/概率/错误/工具提示/承载物列表与检索/档案/家系/队列不侧漏；经济费用/耗时正常显示不随难度隐藏；不新增检测系统；切换难度不修改真实数据/不自动掌握/不自动生成贡献 | B6.4、B6.5 | A/R；现有 B2/B5.2 可见性测试可复用，工程 UI/承载物/档案新表面未覆盖；真实 StardewUI 呈现 R |
| G15 | 无 Base | 不安装 Base 时 Host/Core 可独立启动/注册/使用合法工程能力；无 Base 不自动获得官方默认内容/四页工作台/职业；Base 缺失不影响 Host 权威/恢复/策略冻结；第三方自有 UI/内容不被 Base 强制依赖；`RealRemoteWritesEnabled=false` | B6.2、B6.3、B6.5 | A；现有 Core/Host 独立边界/架构测试可复用，无工程第三方/无 Base 运行路径；真实加载 R |
| G16 | 第三方注册/权限 | 第三方以自身命名空间在启动窗口注册承载物/提取条件/策略/合法兼容/交互，重复/外部命名空间/非法范围/不支持组合/冻结后/超容量拒绝；策略只返回受约束调整，不能脚本/直接改权威状态/存储/背包/金币；客机/未授权/未知归属拒绝；Base 官方扩展与第三方同级、不成为通用插件框架 | B6.2、B6.3、B6.5 | A/R；现有 `B5R1GameplayPolicyTests` 注册/冻结/权限可参考，工程新扩展点未实现；真实第三方加载 R |
| G17 | 既有回归 | Core/Host/Base 全量既有测试不删/不跳/不弱化；遗传算法/表达/突变/繁殖/生命周期/家系/事务/恢复/保存/育种/策略/可见性/技能职业/现有 API 版本与边界不回退；旧引擎仍排除生产；`RealRemoteWritesEnabled=false`、真实 XP 与每日汇总关闭、B5.3-R2 主动余额待确认/历史清理延期 B10 不被改动 | B6.1–B6.5 每批末端 | A/F；实际运行结果按批次记录，B6.0 不运行；历史基线仅作对照，非本轮结果 |
| G18 | 真实游戏/实机 TODO | 真实游戏内 SMAPI `timeOfDay`/`DaysPlayed`/`TimeChanged`/暂停/睡眠/晕倒/跨日/多人主机同步；真实保存 Saving/Saved/崩溃窗口/读回；真实 StardewUI 四页渲染/输入/缩放/手柄/分屏/本地化；真实 SpaceCore 职业选择/存档/同步；真实箱内承载物/堆叠/转移；双机客机只读/重连/权限；长期性能与 B10 平衡 | B6.5、B10 与专项实机 | R；B6.0 无任何实机证据，不得以自动化/纯逻辑测试替代；需真实游戏/双机/玩家预览验收 |

#### B6.0 文档自审与交付

- 自审：D12 编号在现有文档中唯一的 7 项；D12.1–D12.7 已确认需求、已批准推荐默认、待用户确认参数与待设计契约分开；B04/B14/B42 状态与 28 节/ROADMAP 一致；旧 9.1–9.3/18/19 已标注历史或被 D12 取代，未被冒充现状；未虚报生产实现、测试通过或实机验收；未改源码/游戏/存档，未进入 B6.1。
- 交付：仅更新既有文档，未新建文档：`Docs/REQUIREMENTS.md`、`Docs/ROADMAP.md`、`Docs/BASE_DESIGN.md`、`Docs/ARCHITECTURE.md`、`Docs/API.md`、`Docs/EXTENSIONS.md`、`Docs/PERSISTENCE.md`、`Docs/MULTIPLAYER.md`、`Docs/TESTING.md`、`Docs/DATA_MODEL.md`、`Docs/GENETICS.md`（补 B6.0 历史/现行边界说明）及 `StardewGenetics.Core/Docs/API.md`、`StardewGenetics.Core/Docs/MODULES.md`、`StardewGenetics.Host/Docs/API.md`、`StardewGenetics.Host/Docs/MODULES.md`、`StardewGenetics.Base/README.md`。实际核查：`git diff --check` 退出码 0（仅 Git 提示 `StardewGenetics.Base/README.md` LF 将转 CRLF 的换行提示，无空白错误/冲突标记）；`git status --short` 仅上述 16 个已修改 Markdown 文档、无未跟踪文件、无生产/测试源码/资产/游戏目录/存档改动。本轮纯文档无需完整重建，未运行构建/测试，不冒用历史构建/测试结果；完整最终状态与变更清单见交付报告。

### B6.1 Core 承载物/提取/精准编辑自动化验收记录（2026-12-18，开发完成、自动化验收候选；实机未开始）

- **起点/环境/边界**：起始 HEAD `f64412b0ae4973dacba0c72bb3cd4af8cf0b71eb`（B6.0 文档提交已存在，工作区起始干净），分支 `feature/core-extraction-opencode`；沿用 .NET SDK 11.0.101 与仓库外临时 `%TEMP%\opencode\roslyn10` 编译器绕行（`-p:UseSharedCompilation=false -p:CscToolPath=... -p:CscToolExe=cscwrap.exe -p:RoslynTargetsPath=...`）；Base/Solution/Host 构建使用只读 `GamePath='C:\storygames\8007\steamapps\common\Stardew Valley'`、`SpaceCorePath='<GamePath>\Mods\SpaceCore'`，`EnableModDeploy=false`/`EnableModZip=false`，未修改游戏目录或存档、未运行部署/打包脚本；未 add/commit/push/reset/restore/clean、未改 master、未查询 Actions、未进入 B6.2；`RealRemoteWritesEnabled=false`、`RealExperienceSettlementEnabled=false`、`DailyPracticeSummaryEnabled=false` 保持。补充归档 E1–E7 同步至现有文档，未新增文档。
- **新增测试（20 项 Production，全部纳入既有 Production 测试工程）**：
  - `StardewGenetics.Core/Tests/Production/B6InheritanceTestSupport.cs`（测试夹具，非测试用例）：四倍体/二倍体/异 schema 物种、承载物定义/能力/兼容注册、载体直接跟踪/提取/编辑请求帮助。
  - `B6InheritanceCarrierTests.cs` 7 项：① 载体 v1 编解码往返/稳定字符串/载荷指纹（不含材料身份、字段变化改变指纹）/未知版本/空载荷/坏 JSON/非法字段拒绝；② 定义引用校验（未知定义/资源不匹配/未知物种/schema/位点/等位基因/物种 schema 不一致）与无注册表不得登记；③ 生命周期等价堆叠/拆分/合并/消耗/来源守恒/跨材料载体 ID 碰撞/非等价合并/终止状态拒绝；④ 绑定 v1 编码/数量/资源/载荷指纹/跨档/缺失/失活/非法拒绝；⑤ 载体状态/拆分来源/历史/存读档往返/缺失定义与篡改快照/缺失来源/`ProtectedSaveLoader` MissingDefinitions 保留原文；⑥ 无载体/无溯源时旧 JSON 形状（不出现 Carriers/Engineering 字段）与旧档恢复；⑦ 旧 `CarrierService` 整记录语义独立保留、新载体非 `GeneticRecord`。
  - `B6InheritanceEngineeringTests.cs` 13 项：① 合法提取纯预览无副作用/输出完整计划/应用消耗来源 1 与规划空白资源 1、登记独立受管载体与溯源、重复应用拒绝、载体不可作为材料来源或编辑目标；② 非法提取（缺失/伪造来源标识/失活/植株/非法角色/无能力/未知位点/越界副本/未知定义/重复 ID/trace/相位未知/稀疏精确副本/时钟不一致）无副作用；③ 未冻结规则拒绝；④ 编辑精确副本合法成功、独立新材料身份/不出现在预览中的家系节点、`Engineering` 单亲家系保留世代、注解 Origin/Modification、变化/载体消耗/溯源、重复应用拒绝；⑤ 无父系材料需显式新家系并记录 Unknown Engineering 节点；⑥ 非法编辑矩阵（无变化/重复目标/未知位点/缺位点或越界副本=结构倍性拒绝/载体不匹配/缺失或失活载体/材料冒充载体/目标角色 Plant/Harvest/无能力/非 Individual/多替换中无变化整体拒绝/无副作用）；⑦ 四倍体原子多位点（精确指定副本、非目标副本不变、同一数量 2 载体批次供 2 次替换、逐替换/聚合消耗、消费者追踪、重复目标/载体不足/原子无变化拒绝且无副作用）；⑧ 跨物种：无显式兼容规则拒绝、显式映射到目标真实等位基因成功、映射缺失等位基因拒绝、不读取 `IgnoreSpeciesRestriction`；⑨ 角色/能力硬门禁（Seed/Harvest 提取、Plant 提取硬拒绝、Seed/Vegetative 编辑、Plant/Harvest 编辑硬拒绝、无能力拒绝）；⑩ 篡改/改变请求/绑定过期计划与源/载体状态变化后应用拒绝且无部分结果；⑪ 溯源存储/快照往返/篡改引用与重复 trace 拒绝/重复记录拒绝；⑫ 注册命名空间/冻结/内容包可选新阶段/目录能力/规则指纹随新定义变化/缺失定义规划拒绝；⑬ `CoreTransactions` 候选应用提取计划提交/复用冲突并持久化载体与溯源。全部覆盖旧 `CarrierService` 语义不回归、生产程序集不含旧引擎（既有 `AssemblyBoundaryTests` 通过）。
- **实际命令与结果**（PowerShell，工作目录 `U:\StardewGenetics`）：
  - `dotnet build StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj -c Release --nologo -p:UseSharedCompilation=false -p:CscToolPath=C:\Users\Administrator\AppData\Local\Temp\opencode\roslyn10 -p:CscToolExe=cscwrap.exe -p:RoslynTargetsPath=C:\Users\Administrator\AppData\Local\Temp\opencode\roslyn10` → 成功，0 错误，3 个既有测试警告（`PollinationTransactionTests` CS8604、`HarvestPhysicalMutationBatchTests` CS0219、`HostRecoveryJournalTests` CS8604；新增测试 0 新增警告）。
  - `dotnet test StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj -c Release --no-build --nologo` → **1025/1025 通过**，0 失败，0 跳过（新增 20 项 + 既有 1005 项；耗时约 30s；退出码 0）。
  - `dotnet build StardewGenetics.Base/Tests/StardewGenetics.Base.Tests.csproj -c Release --nologo -p:UseSharedCompilation=false -p:CscToolPath=... -p:CscToolExe=cscwrap.exe -p:RoslynTargetsPath=...` → 成功，0 警告/0 错误；`dotnet test StardewGenetics.Base/Tests/StardewGenetics.Base.Tests.csproj -c Release --no-build --nologo` → **181/181 通过**，0 失败，0 跳过（退出码 0）。
  - `dotnet build StardewGenetics.Core/StardewGenetics.Core.csproj -c Release -t:Rebuild --nologo`（同 CET 属性）→ 0 警告/0 错误（退出码 0）。
  - `dotnet build StardewGenetics.Host/StardewGenetics.Host.csproj -c Release -t:Rebuild --nologo`（同 CET 属性 + 只读 `GamePath`）→ 0 警告/0 错误（退出码 0）。
  - `dotnet build StardewGenetics.Base/StardewGenetics.Base.csproj -c Release -t:Rebuild --nologo`（同 CET 属性 + 只读 `GamePath`/`SpaceCorePath`）→ 0 错误、**2 个既有 SpaceCore MSB3277 警告**（System.Reflection.Metadata/System.Collections.Immutable 6.0 vs 8.0 统一，未新增/未屏蔽，未复制第三方 DLL；退出码 0）。
  - `dotnet build StardewGenetics.sln -c Release -t:Rebuild --nologo -m:1`（同 CET 属性 + 只读 `GamePath`/`SpaceCorePath`）→ 0 错误、既有 2 个 MSB3277 警告（退出码 0；首次并行/文件锁冲突后以 `-m:1` 重跑成功；未执行部署/打包）。
  - `git diff --check` → 退出码 0（详见交付报告；无空白错误/冲突标记）。
- **G 矩阵 B6.1 覆盖与未运行项**：G01/G02/G03/G04（Core 模型/规划/等价守恒/绑定原语）/G05（Core 独立身份/Engineering 家系/变化与溯源/不自动登记品种稳定性）/G10（Core 快照载体/溯源往返、旧档形状、损坏/未知版本/缺失定义 fail-closed；不含 Host 任务状态）/G11（Core 缺失定义与引用 fail-closed；不含 Host 任务保留阻塞）/G16（Core 注册命名空间/冻结/内容包阶段；不含 Host 策略/权限）/G17（全量 Production 1025、Base 181、Core/Host/Base/Solution Release 构建与既有旧引擎排除回归）已有 B6.1 自动化证据；**未运行/留后续**：G06/G07/G08/G09/G12/G13/G14/G15/G18 的 Host 权威预览/提交/完成/领取、费用/时长/容量/职业冻结、并发重放/持久任务幂等、恢复日志/故障注入、满包领取、真实可见性 UI、无 Base 第三方真实加载与真实游戏时钟/普通箱/UI/双机/保存崩溃窗口/性能/B10 平衡均未实现或未验证；G07/G08 中 E2/E3/E4/E6/E7 数值/配方/槽位/时钟仅归档，未运行；Core 仅满足 B6.1 纯逻辑/契约/回归与“无副作用计划”“失败不落盘”“缺依赖拒绝”等自动化，不替代 Host/Base 或实机验收。旧 0.8.x 引擎/万能配子/旧载体配方未恢复。
- **判定**：**B6.1 Core 开发完成、自动化验收候选通过、实机验收待后续；未进入 B6.2**；等待审查与独立提交授权，不自行提交推送。

### B6.1-R1 定向自审、修复与提交验证记录（2026-12-18，Core 自动化验收候选；Host 未改）

- **起点与环境**：B6.1 已由外部提交 `49fda67ec75394b565577bf15fb5b317f6d0968b`（`6.1 Core 遗传承载物、提取与精准编辑`，与 `origin/feature/core-extraction-opencode` 一致）提交，工作区起始干净；R1 基于该提交。沿用 .NET SDK 11.0.101 与仓库外 `%TEMP%\opencode\roslyn10` 编译器绕行（`-p:UseSharedCompilation=false -p:CscToolPath=... -p:CscToolExe=cscwrap.exe -p:RoslynTargetsPath=...`）；Base/Solution/Host 只读 `GamePath`/`SpaceCorePath`，`EnableModDeploy=false`/`EnableModZip=false`，未部署/打包到游戏目录；未改 `master`、未查询 Actions、未启动游戏、未进入 B6.2；三项门禁保持 false。
- **R1-A 修复与测试**：核查 `PlanExtraction→ApplyExtraction→LifecycleService` 全链确认 1 次成功提取消耗 1 来源单位、数量 N 来源最多 N 次、终止/消耗来源不可再提取、旧计划重复与并发候选冲突不复制资源、空白载体仅计划资源需求。实际发现并修复两处 Core 缺陷：① 计划篡改完整性缺口（原 `ApplyExtraction/ApplyEdit` 只比对外部 `Fingerprint` 后使用可被 `with` 修改的 `SourceConsumption`/`Carrier`/`Changes`/`TargetMaterialId` 等字段）；② 提取/编辑变更前缺少全量预检导致消耗后登记失败可能部分写入（如生命周期未配置继承注册表时 `TrackCarrier` 失败在 `ConsumeBatch` 之后）。修复：`SameExtractionPlan/SameEditPlan` 完整结构/指纹校验并仅用重规划权威计划；新增 `LifecycleService.CanAppendEvents/CanConsumeBatch/CanTrackCarrier/CanConsumeCarriers/CanTrackMaterial` 与 `EngineeringTraceStore.CanRecord` 预检，全部通过后才写入同一候选；失败不修改状态。新增 5 项 Production 测试（`B6InheritanceR1Tests.cs`）：`ExtractionConservesOneUnitPerSuccessUpToSourceQuantity`、`TamperedExtractionPlanAndPreflightFailureLeaveStateUnchanged`、`OldExtractionPlanAfterSourceChangeAndConcurrentCandidatesCannotDuplicateResources`、`TamperedEditPlanIsRejectedWithoutConsumingTargetOrCarriers`、`LegacyPublicSignaturesAndOldOverloadsRemainAvailableWithApiVersionUnchanged`；覆盖 N=3 三次提取后终止且第 4 次/旧计划拒绝、失败计划不扣数量、篡改字段/无注册表预检失败零部分状态、销毁来源后旧计划拒绝、两个并发 `CoreTransactions` 候选仅一个提交且资源/载体/trace 唯一、来源变化与失败 Prepare 不推进修订、编辑篡改不消耗目标/载体、旧公共签名/旧重载/旧绑定与旧 `CarrierService` 仍可用。
- **R1-B 修复**：保留旧二进制签名并新增重载：`LifecycleService(DefinitionRegistry)`；`CoreSaveState.Create`（旧 6 参数 + 新 7 参数含 `InheritanceDefinitionRegistry?`）；`CoreSaveState.TryRestore`（旧 8 参数 + 新 9 参数）；`ProtectedSaveLoader.Load`（旧 7 参数 + 新 8 参数）。未改 `GeneticsApiVersion.Current=0.2.0-alpha`、既有枚举值/旧 `CarrierService`/`MaterialBindingCodec` 行为；`IGeneticsRegistry` 新增方法等剩余兼容风险记录于 API/ARCHITECTURE/EXTENSIONS/REQUIREMENTS 与最终报告，留 B6.5 统一处理。
- **R1-C 调查（未改 Host/未实现 B6.2）**：确认现有 `ApplyExtraction/ApplyEdit` 重新规划要求输入仍 active/stored，提交消耗输入后到期完成会失败；冻结计划已含结果 genotype/来源/变化/`RuleRevision`/家系/身份/指纹，但缺内嵌定义快照与独立父节点快照；建议 B6.2 提交消耗 + 新增最小 Core 冻结方案完成/结果登记 API、Host 持久任务三态/请求指纹/幂等/恢复日志白名单/世界时间/普通箱闭环（详见 [BASE_DESIGN.md](BASE_DESIGN.md) 28.9 与 [ARCHITECTURE.md](ARCHITECTURE.md) B6.1-R1）。本轮未修改 Host 生产源码/公共 API/能力位/策略枚举，未提前实现 B6.2。
- **实际命令与结果**（PowerShell，工作目录 `U:\StardewGenetics`）：
  - `dotnet build StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj -c Release --nologo`（加 CET 属性）→ 成功，0 错误，3 个既有测试警告（`PollinationTransactionTests` CS8604、`HarvestPhysicalMutationBatchTests` CS0219、`HostRecoveryJournalTests` CS8604；R1 新增测试 0 新警告）。
  - `dotnet test StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj -c Release --no-build --nologo` → **1030/1030 通过**，0 失败，0 跳过（既有 1005 + B6.1 20 + R1 5；约 29s；退出码 0）。
  - `dotnet build StardewGenetics.Base/Tests/StardewGenetics.Base.Tests.csproj -c Release --nologo`（同 CET 属性）→ 0 警告/0 错误；`dotnet test StardewGenetics.Base/Tests/StardewGenetics.Base.Tests.csproj -c Release --no-build --nologo` → **181/181 通过**，0 失败，0 跳过（退出码 0）。
  - `dotnet build StardewGenetics.Core/StardewGenetics.Core.csproj -c Release -t:Rebuild --nologo`（同 CET 属性）→ 0 警告/0 错误（退出码 0）。
  - `dotnet build StardewGenetics.Host/StardewGenetics.Host.csproj -c Release -t:Rebuild --nologo`（同 CET 属性 + 只读 `GamePath`）→ 0 警告/0 错误（退出码 0）。
  - `dotnet build StardewGenetics.Base/StardewGenetics.Base.csproj -c Release -t:Rebuild --nologo`（同 CET 属性 + 只读 `GamePath`/`SpaceCorePath`）→ 0 错误、既有 2 个 SpaceCore MSB3277 警告（退出码 0）。
  - `dotnet build StardewGenetics.sln -c Release -t:Rebuild --nologo -m:1`（同 CET 属性 + 只读 `GamePath`/`SpaceCorePath`）→ 0 错误、既有 2 个 MSB3277 警告（退出码 0；未部署/打包）。
  - `git diff --check` → 退出码 0（仅既有 LF/CRLF 提示，无空白错误/冲突标记）。
- **未验证/边界**：未运行真实游戏内时钟/普通箱/种质库/UI/双机/保存崩溃窗口/第三方真实加载/旧二进制兼容/打包部署；新增 Core 冻结完成 API 与 Host 任务/策略/容器/世界时间仅为 B6.2 衔接建议未实现；不得宣称实机验收通过或提前进入 B6.2。完整最终命令/提交与工作区状态见 R1 交付报告。

### B6.2 Host 即时工程权威执行/资源事务闭环自动化验收记录（2026-12-19，自动化验收候选；实机未验证）

- **起点与边界**：起始分支 `feature/core-extraction-opencode`，起始 HEAD `ca2f53d53f1be2ce365caec04b5522c12c401820`（与 `origin/feature/core-extraction-opencode` 一致，工作区干净）；正式设计变更即时工程替代异步工程（取消 `ProcessingDuration/OperationCapacity/Processing-Ready-Claimed/任务持久化/工程时钟/工作台绑定/并行槽位/排队/取消退款/领取队列/专用暂存/耗时容量职业效果`；历史调查保留），保留 B6.1/R1。仅修改仓库内文件，未部署/打包游戏、未改游戏目录或存档、未查询 Actions、未改/合并 master；三项门禁保持 false。
- **新增测试（24 项 Production + 1 项 Base 最小契约）**：
  - `StardewGenetics.Core/Tests/Production/B62HostEngineeringTestSupport.cs`（测试夹具：Core 内容包/载体/能力/绑定、策略/解锁注册、受限容器视图/空槽/箱/种质库构造、规划/提交/恢复辅助）。
  - `B62HostEngineeringTests.cs` 20 项：提取成功与预览纯净；编辑成功与 Engineering 家系/溯源；多单位堆叠守恒与最多 N 次；多位点聚合同一载体批次消耗/费用；来源/空白载体/已装载载体/金币不足；未解锁规则失败；非法/跨玩家/自动化容器地址拒绝；普通箱与种质库输入输出；显式目标容器满/占用/缺失拒绝无静默回退；消耗后释放槽位/自动输出优先释槽再背包；非法堆叠绑定；预览后费用/材料变化与旧凭证拒绝；伪造费用/凭证不改变权威计算；金币折扣不减少承载物消耗；遗传可见性过滤；种质库输出载体记录与种质库输入材料消耗；跨容器消耗/同槽位结果；重复请求幂等/指纹冲突/并发候选仅一提交；关键写入失败补偿、联合恢复与篡改计划白名单拒绝；持久回执跨恢复防重放；远端/客机/未安装/未就绪/写门禁与 `RemoteWritesEnabled=false`；旧玩法策略/余数回归。
  - `B62HostEngineeringAdditionalTests` 4 项：已装载载体不足/重复位点/无变化无副作用；费用向上取整/溢出/非法策略/负基础规则/缺失基础规则；种质库载体记录被编辑消耗与显式普通箱输出成功；来源不可用与恢复日志工程资源证据持久化/重载校验/篡改拒绝。
  - `StardewGenetics.Base/Tests/BaseHostApiContractTests.cs` 1 项：`Engineering` 能力位为增量、Base 原 RequiredCapabilities 匹配、`RemoteWritesEnabled=false`、未注册回调时工程预览/执行安全拒绝。
- **实际命令与结果**（PowerShell，工作目录 `U:\StardewGenetics`；环境 `.NET SDK 11.0.101`，仓库外 CET 临时编译器属性 `-p:UseSharedCompilation=false -p:CscToolPath=<TEMP>\opencode\roslyn10 -p:CscToolExe=cscwrap.exe -p:RoslynTargetsPath=<TEMP>\opencode\roslyn10`；Host/Base 构建使用只读 `GamePath='C:\storygames\8007\steamapps\common\Stardew Valley'`、`SpaceCorePath='<GamePath>\Mods\SpaceCore'`、`EnableModDeploy=false`、`EnableModZip=false`）：
  - Production Tests 构建：成功，0 错误；仅保留 3 个既有测试警告（`PollinationTransactionTests` CS8604、`HarvestPhysicalMutationBatchTests` CS0219、`HostRecoveryJournalTests` CS8604），新增测试 0 警告。
  - `dotnet test StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj -c Release --no-build --nologo` → **1054/1054 通过**（0 失败、0 跳过；= 既有 1030 + 本轮新增 24；约 29s）。
  - Base Tests 构建：成功，0 警告/0 错误；`dotnet test StardewGenetics.Base/Tests/StardewGenetics.Base.Tests.csproj -c Release --no-build --nologo` → **182/182 通过**（0 失败、0 跳过；= 既有 181 + 本轮新增 1；约 3s）。
  - Core Release Rebuild：成功，**0 警告/0 错误**；Host Release Rebuild：成功，**0 警告/0 错误**；Base Release Rebuild：成功，**0 错误、2 个既有 SpaceCore MSB3277 警告**（System.Reflection.Metadata/System.Collections.Immutable 6.0 vs 8.0 统一，未新增/未屏蔽/未升级依赖）；Solution Release Rebuild（`-m:1`）：成功，**0 错误、2 个既有 SpaceCore MSB3277 警告**。
  - `git diff --check` → 退出码 0（仅有若干既有/修改文件 LF 将转 CRLF 提示，无空白错误/冲突标记）。
- **覆盖映射**：任务 28 项最低测试清单对应覆盖：1 提取成功/2 编辑成功/3 多单位堆叠/4 多位点聚合载体/5 来源不足/6 空白载体不足/7 已装载载体不足/8 金币不足/9 未解锁/10 非法容器访问/11 背包-种质库-普通箱输入输出/12 跨容器/13 消耗释放槽位/14 显式目标容量不足/15 自动位置/16 非法堆叠绑定/17 预览无副作用/18 预览后材料变化/19 费用策略变化/20 伪造计划费用结果身份/21 重复请求与指纹冲突/22 并发候选/23 关键写入失败补偿/24 保存恢复防重放/25 金币折扣不影响承载物/26 遗传可见性/27 远端门禁与跨玩家权限/28 同步工程及其他玩法回归均纳入上述自动化用例或既有回归；其中 18/19/20 以计划令牌/预期校验与策略重算验证，23/24 以 `JointInventoryTransaction` 故障注入/恢复与 `HostJointRecoveryJournal` 资源证据重载验证，真实游戏物理槽/金币/保存崩溃窗口不在自动化范围。
- **未验证/实机限制**：真实 SMAPI 加载与普通箱菜单访问/权限、真实物品创建与金币扣除、真实 Saving/Saved 崩溃窗口与读档重放、真实双机/分屏/客机拒绝、Base StardewUI 工作台与第三方真实加载、旧二进制兼容、性能与 B10 平衡均未实机验证；种质库公开手动操作 `SubmitGeneBankOperation` 对载体的存入/取出/合并未扩展（工程事务支持载体记录读取/消耗/输出）；不宣称严格原子或至多一次，不将本记录描述为实机验收通过。

### B6.3 Base 解锁/经济/职业/默认内容与载体管理自动化验收记录（2026-12-19，自动化验收候选；实机未验证）

- **起点与环境**：起始分支 `feature/core-extraction-opencode`，起始 HEAD `b26e9be5f0a513fe0c228f259289b756da0d339f`（B6.2 已提交且与 origin 一致，工作区干净）。沿用 .NET SDK 11.0.101、仓库外 `%TEMP%\opencode\roslyn10` 临时编译器属性（`-p:UseSharedCompilation=false -p:CscToolPath=... -p:CscToolExe=cscwrap.exe -p:RoslynTargetsPath=...`）；Base/Solution 使用只读 `GamePath='C:\storygames\8007\steamapps\common\Stardew Valley'`、`SpaceCorePath='<GamePath>\Mods\SpaceCore'`、`EnableModDeploy=false`、`EnableModZip=false`；未修改游戏目录/存档，未启动真实游戏，未查询 Actions，未改/合并 `master`；未运行打包脚本（仅同步资产白名单并由测试校验）。
- **新增测试清单（23 项 Production + 11 项 Base 测试用例）**：
  - `StardewGenetics.Core/Tests/Production/B63TestSupport.cs`（夹具，不计测试用例）：B6.3 内容包/载体定义/物种能力、种质库扩展写入、背包槽位/模板/载体观察构造辅助。
  - `B63HostEngineeringEconomyTests.cs` 7 项：默认 Base 规则值（提取 500/编辑 2000/附加 1000）且空 Host 策略引擎 fail-closed `BaseMissing`；提取普通 500/基因工程师 375/ceil/不足金币拒绝且不改变状态；编辑 1 项 3000、3 项 5000、职业 2250/3750、有效改造数传递与 3 个载体消耗不变；多策略组合 0.7501×0.5→188 向上取整、预览无副作用、提交后状态/资源/载体守恒与旧预览拒绝；职业/视图/状态变化后旧费用/计划凭证拒绝并重新报价；Host 预览/执行强制工程解锁、技能未知/异常/无规则第三方默认开放对照；非法倍率/非活跃非 1 策略/附加费溢出/负基础规则拒绝无状态变化。
  - `B63GeneBankCarrierTests.cs` 11 项：种质库载体来源规则（空白/普通/双绑定/非活动/已存储/跨档/无注册表拒绝）；整叠与部分存入（身份、模板/ModData/保护、trace、数量守恒、不变量、快照 `IsCarrier`）；整叠/部分取出到空槽/等价堆叠（新建/拆分/合并、保护/确认/过期修订/错误模板/不等价目标/自动跳过不兼容槽）；载体记录合并（等价数量守恒、新身份、不兼容/保护/超堆栈拒绝）；载体记录 `Carrier` 编解码/旧形状省略/不变量（缺记录、数量、模板、状态、孤儿）；只读查询四档可见性遮蔽、合法筛选、隐藏字段筛选拒绝、非法筛选；`StartupApi.QueryGeneBankCarriers` 已安装/授权/客机/未初始化/无存档/未支持与 `RemoteWritesEnabled=false`；`HostGeneBankSlotWriteRules` 载体 CreateOutput/MergeIntoStack 绑定与伪造观察拒绝；载体种质库联合意图恢复日志白名单/持久化重载/篡改计划拒绝；存入请求幂等、相同载荷复用、不同载荷冲突、并发候选旧修订拒绝且只提交一次。
  - `B63CarrierBatchTests.cs` 5 项：Core `MergeCarriers` 部分/整叠重载守恒、非等价/超量拒绝、来源批次记录；`BatchJointPreparation` 载体拆分/部分合并候选与恢复日志白名单、不兼容合并拒绝；持久日志重载 `Unknown` 与 `SimCarrierInventory` 故障注入失败→恢复→重复恢复幂等；非法形状（同槽/占用拆分槽/0 数量/拆出全部/堆叠溢出）拒绝、整叠地址迁移、并发拆分仅一提交、重放 `Reused` 不重复拆分；`HostCarrierTransferRules` 玩家/游标/普通箱允许与远程玩家/迷你出货/出货/商店/机器/种质库拒绝、普通材料路径不受影响。
  - `StardewGenetics.Base/Tests/B63EngineeringBaseTests.cs` 8 项：官方资源通用载体与 46 物种能力声明、Core 提取/编辑实际规则与收获不可编辑；默认 `breeding.json`/配置默认值/校验/克隆隔离/技能倍率 0.75；Base 注册 7 规则/6 策略/2 解锁与默认/职业费用/多策略组合/冻结关闭；自定义费用与倍率流向、其他玩法费用不变、非法配置回退/负基础值拒绝；Lv5/8 阈值、边界/过高/未知/异常 fail-closed、配置调整阈值与非法回退；解锁注册冲突时不留下工程费用规则（`BaseMissing`）、无技能提供器 fail-closed、无 Base 默认开放说明；配方字符串/自定义配方/非法配置回退/Lv5 配方解锁等级/配方阈值/四档可见性映射；原创资源尺寸/工程与打包白名单/i18n 键/源码接线/无商店注册/无真实 XP/Contract 能力位/缺失目录诊断。另 `BaseHostApiContractTests` 能力位 theory 新增 `Breeding`/`GameplayPolicies`/`Engineering` 3 条，共 11 项 Base 新增用例。
- **实际命令与结果**（PowerShell，工作目录 `U:\StardewGenetics`；均使用上述 CET 属性）：
  - `dotnet build StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj -c Release` → 成功，0 错误；仅 3 个既有测试警告（`PollinationTransactionTests` CS8604、`HarvestPhysicalMutationBatchTests` CS0219、`HostRecoveryJournalTests` CS8604；B6.3 新增测试无警告）。
  - `dotnet test StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj -c Release --no-build` → **1077/1077 通过**（0 失败/0 跳过；= 既有 1054 + B6.3 23；约 30s；退出码 0）。
  - `dotnet build StardewGenetics.Base/Tests/StardewGenetics.Base.Tests.csproj -c Release` → 0 警告/0 错误；`dotnet test StardewGenetics.Base/Tests/StardewGenetics.Base.Tests.csproj -c Release --no-build` → **193/193 通过**（0 失败/0 跳过；= 既有 182 用例 + 8 项 B6.3 + 3 条能力位 theory 行）。
  - Core Release Rebuild → **0 警告/0 错误**；Host Release Rebuild（只读 `GamePath`）→ **0 警告/0 错误**；Base Release Rebuild（只读 `GamePath`/`SpaceCorePath`、`EnableModDeploy=false`/`EnableModZip=false`）→ **0 错误、2 个既有 SpaceCore MSB3277 警告**（System.Reflection.Metadata 6.0 vs 8.0、System.Collections.Immutable 6.0 vs 8.0；未新增/未屏蔽/未升级依赖）；Solution Release Rebuild（`-m:1`，同属性）→ **0 错误、同样 2 个 MSB3277 警告**。
  - `git diff --check` → 退出码 0（仅 Git LF→CRLF 提示，无空白错误/冲突标记）。
- **生产路径与模拟边界**：测试直接调用生产类：`GameplayProfessionPolicies`/`HostGameplayPolicyRegistry`/`HostGameplayPolicyEngine`、`HostGeneBankPlanner`/`HostGeneBankSlotWriteRules`/`HostGeneBankCarrierQuery`/`HostGeneBankInvariant`/`HostGeneBankStateCodec`、`HostCarrierTransferRules`、`StartupApi`、`LifecycleService.MergeCarriers`、`BatchJointPreparation`、`PhysicalInventoryGuard`、`HostJointRecoveryJournal`（真实文件日志重载）、`BaseBreedingConfig`/`EngineeringContent`/`WorkbenchContent` 源码与官方资产；`SimCarrierInventory`/`MemoryJournal` 仅为联合事务故障注入/恢复的测试替身，不代表真实 SMAPI 实体行为。`HostGeneBankService`、`HostEngineeringContainerSet` 的 SMAPI/`Farmer`/`Chest` 路径、`SmapiBatchHook`/`SmapiContainerDiscovery`/`SmapiGeneticItemFactory` 的真实菜单点击/右键/Shift/快速堆叠/物品实例/金币/保存写入未在自动化中运行，仅编译与纯规则/源码断言覆盖。
- **覆盖映射与未验证**：G02 多倍体/有效改造计数（Host 费用取 `EffectiveModificationCount` 与 Core plan changes 既有测试）；G04 载体守恒/拆分合并/绑定（B6.3 载体种质库/批次测试 + B6.1/B6.2 回归）；G05 身份/溯源（种质库/批次保留 trace/模板/新身份）；G06 预览纯净/凭证变化（B6.3 费用策略/状态/视图变化拒绝）；G07 费用/取整/不足/非法策略（B6.3 费用测试，已暂缓时长/容量）；G08 职业费用折扣/解锁/不折扣载体/技能 fail-closed（B6.3 Base+Host 测试；真实 SpaceCore 职业与时长/容量效果实机/暂缓）；G09 幂等/冲突/并发/重放（B6.3 种质库与批次测试模拟）；G10/G12 存读档/恢复/故障注入（B6.3 编解码/旧形状/恢复日志/测试替身故障恢复；真实 SMAPI 保存/崩溃窗口未验证）；G14 可见性（只读查询四档遮蔽/隐藏筛选拒绝；真实 B6.4 UI 未验证）；G15 无 Base（Host 无解锁规则默认开放、Base 权限失败关闭；真实加载未验证）；G16 权限/第三方（StartupApi 客机/未授权拒绝、普通箱/远程容器拒绝；真实第三方加载未验证）；G17 既有回归（全量 Production 1077、Base 193、Core/Host/Base/Solution 构建）。**未验证/留后续**：真实游戏 SMAPI 加载/菜单/普通箱交互/物品创建/金币扣除/保存崩溃窗口/双机/分屏/SpaceCore 实机职业/B10 数值平衡；B6.4 统一工作台 UI/档案/可见性页面与 B6.5 `0.3.0-alpha` 统一契约未开始。三项门禁保持 false；判定：**B6.3 增量开发完成、自动化验收候选通过、实机验收待后续；不将自动化或模拟测试描述为实机验收通过。**

### B6.4 Base 基因工程工作台 UI 与遗传结构公共组件自动化验收记录（2026-12-19，自动化验收候选；实机未验证）

- **起点与边界**：起始分支 `feature/core-extraction-opencode`，起始 HEAD `45c85e9798daadf87b76171d01eee590638fb230`（包含 B6.3/master 基线与开发者预览指南文档，工作区干净）；分支 `feature/core-extraction-opencode`。仅修改 Base 生产源码/视图/本地化/测试、Base 测试工程编译链接、`scripts/package-dev.ps1` 白名单与文档；未修改 Core/Host 生产代码或公共 API、未修改目标框架/依赖版本/发布配置、未部署或打包到游戏目录（未运行 `scripts/package-dev.ps1`，仅同步并测试白名单）、未改或合并 `master`、未查询 Actions、未启动真实游戏；`RealRemoteWritesEnabled=false`、`RealExperienceSettlementEnabled=false`、`DailyPracticeSummaryEnabled=false` 保持。
- **新增测试（12 项 Base 测试 + 夹具）**：
  - `StardewGenetics.Base/Tests/B64TestSupport.cs`（夹具，不计用例）：官方/自定义材料与载体条目、种质库载体可见性投影、虚拟源快照与假 Host 操作边界。
  - `StardewGenetics.Base/Tests/B64EngineeringComponentTests.cs` 5 项：统一选择来源/角色/搜索/不可用原因/相同物品类型不同遗传身份保持/选择虚拟性（无 Host 调用、数量不变）；结构视图动态倍性（官方葡萄 3n、草莓 4n、自定义 3n）、特殊染色体结构、空材料/空载体、纯合杂合适用性、相同等位基因按副本地址区分、位点搜索/筛选、数值/离散/乘数表现值（不强制百分比）、多基因标注、第三方 schema/效应；四档难度可见性与搜索/载体列表/摘要/预览不泄露隐藏字段；性状→位点→染色体与位点→性状联动；承载物规则（唯一/多来源、背包未验证、无变化、跨物种映射/拒绝、数量不足/重复占用/无效草稿排除）。
  - `StardewGenetics.Base/Tests/B64EngineeringWorkbenchTests.cs` 7 项：标签解锁条件/技能未知 fail-closed/配置阈值与费用/职业优惠/Host 报价与策略明细展示；提取单目标临时清单/自动空白/背包与种质库输出请求/预览/不可逆确认/执行/Reused/刷新/动画/配置无硬编码；预览受阻（金币/空白/输出容量/锁定/多人/非法请求/策略不可用）清晰原因且不执行、不静默改输出；编辑多位点草稿/唯一来源自动匹配/预测性状/隐藏变化标记未知/Host 费用展示/移除与清空/输出选择；预览失效/刷新仅清理失效意图并保留合法意图/执行中重入只提交一次/Reused 成功/RecoveryRequired 不宣称回滚/关闭清理；客机/只读/不可用/未支持种质库输出/无确认直调的执行守卫；视图绑定/点击方法反射/中英本地化键集与互异/资源/源码边界/打包与 ModEntry/UI 接线。
- **实际命令与结果**（PowerShell，工作目录 `C:\Users\Administrator\source\repos\StardewGenetics`；.NET SDK 11.0.101，沿用仓库外临时编译器属性 `-p:UseSharedCompilation=false -p:CscToolPath=<TEMP>\opencode\roslyn10 -p:CscToolExe=cscwrap.exe -p:RoslynTargetsPath=<TEMP>\opencode\roslyn10` 与 `--disable-build-servers`；Base/Solution 使用只读 `GamePath='C:\storygames\8007\steamapps\common\Stardew Valley'`、`SpaceCorePath='<GamePath>\Mods\SpaceCore'`、`EnableModDeploy=false`、`EnableModZip=false`）：
  - Production Tests 构建：成功，0 错误；仅 3 个既有测试警告（`PollinationTransactionTests` CS8604、`HarvestPhysicalMutationBatchTests` CS0219、`HostRecoveryJournalTests` CS8604）；`dotnet test StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj -c Release --no-build --nologo` → **1077/1077 通过**（0 失败/0 跳过；未改 Core/Host 生产代码）。
  - Base Tests 构建：**0 警告/0 错误**；`dotnet test StardewGenetics.Base/Tests/StardewGenetics.Base.Tests.csproj -c Release --no-build --nologo` → **205/205 通过**（0 失败/0 跳过；= 既有 193 + 本轮新增 12）。
  - Core Release Rebuild：**0 警告/0 错误**；Host Release Rebuild：**0 警告/0 错误**；Base Release Rebuild：**0 错误、2 个既有 SpaceCore MSB3277 警告**（System.Reflection.Metadata / System.Collections.Immutable 6.0 vs 8.0；未新增/未屏蔽/未升级依赖）；Solution Release Rebuild（`-m:1`）：**0 错误、2 个既有 MSB3277 警告、0 个 C# 编译警告**。
  - `git diff --check` → 退出码 0（仅 LF/CRLF 提示，无空白错误/冲突标记）。
- **覆盖性质与未验证**：上述测试仅覆盖纯结构/选择组件、视图模型状态机、Host 契约接入（以假 `IEngineeringOperations` 与虚拟源验证请求/响应/守卫）、视图绑定存在性、本地化与源码/打包/生命周期接线；未验证真实 StardewUI Continued 菜单渲染、输入/滚动/缩放/手柄/分屏、音效与动画实际表现、真实背包/种质库/工作台交互、真实 SpaceCore 技能等级与职业状态、真实 Host 持久事务/保存切换/恢复、双机联机与 B10 数值平衡；不得以自动化通过替代真实渲染交互验收。**契约限制**：背包载体载荷无公开 Host 只读投影（手动选择+Host 预览校验，自动匹配仅限可见的种质库载体）；Host 无原子批量提取（单目标限制）；Host 预览无预测表型字段（公开表型查询辅助并标记未知）；输出为容器级且产出图标为通用已注册精灵。判定：**B6.4-Base 增量开发完成、自动化验收候选通过、实机验收待后续；不进入 B6.5**。

### B6.5 基因工程最终收敛自动化验收记录（2026-12-19，开发与自动化验收候选完成；实机未验证）

- **起点与边界**：分支 `feature/core-extraction-opencode`，起始 HEAD `f218a78004fbb090f4664fec8eac0384635acc47`（与 `origin/feature/core-extraction-opencode` 一致，工作区干净）；修改范围见 B6.5 交付清单；未修改游戏目录/存档、未改/合并 `master`、未查询 Actions、未运行发布/部署/打包脚本（仅测试校验打包白名单/manifest/版本/依赖一致）；目标框架/第三方依赖/既有警告未屏蔽；`RealRemoteWritesEnabled=false`、`RealExperienceSettlementEnabled=false`、`DailyPracticeSummaryEnabled=false` 保持。
- **新增回归测试（10 项测试用例 + 2 条能力位 theory 行）**：
  - `StardewGenetics.Core/Tests/Production/B65HostEngineeringConvergenceTests.cs` 5 项：① 背包载体投影权威解析/字段筛选/四档可见性遮蔽/隐藏筛选拒绝/稳定顺序与计数；② 陈旧/伪造/跨档/失活/数量/资源/双绑定/版本引用均返回 `Resolved=false` 且无载荷；③ `StartupApi.QueryPlayerCarriers` 所有者/客机/未初始化/无存档/未支持/异常与能力位/远端写入 false 边界；④ 预览表型投影与提交后 `IGeneticsQuery.EvaluatePhenotype` 一致、颜色离散/数值变化、重复预览、无副作用（存储编码/修订/回执不变）、NoChromosomeStructure Known/NoAlleleDetails+SpeciesOnly Restricted 且过滤结果无隐藏字段/可反推值、提取 Unknown、旧费用/凭证拒绝；⑤ 不可用预测返回 Unknown 不伪造。另在测试夹具为预测测试增加确定效果/性状定义。
  - `StardewGenetics.Base/Tests/B65EngineeringConvergenceTests.cs` 5 项 + `BaseHostApiContractTests` 2 条能力位 theory 行：① 投影背包载体驱动唯一自动匹配、多候选手动选择（修复误报无合法载体）、数量占用/共享请求、旧 Host 未知回退手动选择+Host 预览拒绝伪造引用、明确无法确认项不可选；② Hard/SpeciesOnly 搜索/摘要/匹配/手动选择不泄露隐藏位点/等位基因/副本，Base 防御性遮蔽误带隐藏字段；③ 预览只展示 Host 权威表型投影（无 `Changes` 仍显示、旧本地候选不会生成的值、Known/Unknown/Restricted、刷新清除旧预测、不执行）；④ 种质库载体投影可见性过滤/详情/搜索/客机共享往返/整叠与拆 1 存入/整叠与 1 个及按数量取出/一键等价合并；⑤ 运行时源码接线检查（`QueryPlayerCarriers`、无 `CarrierBindingKey`/`modData` 读取、删除本地候选重建、`ModEntry` 传入工程 API、版本 0.3.0-alpha 一致）。
  - 既有 B64 测试更新：假预览按新契约提供 Host 预测投影；旧背包未知候选断言保留为回退路径；B6.1/B4 中硬编码 `0.2.0-alpha` 版本断言更新为统一 `0.3.0-alpha`，未删除/跳过/弱化断言。
- **实际命令与结果**（PowerShell，工作目录 `C:\Users\Administrator\source\repos\StardewGenetics`；.NET SDK 11.0.101，沿用仓库外临时编译器属性 `-p:UseSharedCompilation=false -p:CscToolPath=<TEMP>\opencode\roslyn10 -p:CscToolExe=cscwrap.exe -p:RoslynTargetsPath=<TEMP>\opencode\roslyn10` 与 `--disable-build-servers`；Base/Solution 使用只读 `GamePath='C:\storygames\8007\steamapps\common\Stardew Valley'`、`SpaceCorePath='<GamePath>\Mods\SpaceCore'`、`EnableModDeploy=false`、`EnableModZip=false`）：
  - `dotnet test StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj -c Release ...` → **1082/1082 通过**（0 失败/0 跳过；= 既有 1077 + 5；Production 测试构建保留 3 个既有测试警告：`PollinationTransactionTests` CS8604、`HarvestPhysicalMutationBatchTests` CS0219、`HostRecoveryJournalTests` CS8604；新增测试 0 警告）。
  - `dotnet test StardewGenetics.Base/Tests/StardewGenetics.Base.Tests.csproj -c Release ...` → **212/212 通过**（0 失败/0 跳过；= 既有 205 + 5 项 B6.5 + 2 条能力位 theory 行；Base Tests 构建 0 警告/0 错误）。
  - Core Release Rebuild → **0 警告/0 错误**；Host Release Rebuild → **0 警告/0 错误**；Base Release Rebuild → **0 错误、2 个既有 SpaceCore MSB3277 警告**（System.Reflection.Metadata / System.Collections.Immutable 6.0 vs 8.0；未新增/未屏蔽/未升级依赖）；Solution Release Rebuild（`-m:1`，`-p:IncludeLegacyReference=false`）→ **0 错误、2 个既有 MSB3277 警告、0 个 C# 编译警告**。
  - `git diff --check` → 退出码 0（仅 LF/CRLF 提示，无空白错误/冲突标记）。
  - 打包白名单/manifest/依赖/版本一致性由 `B05PackagingTests`、`BaseArchitectureTests`、`BaseHostApiContractTests` 与新增 `B65EngineeringConvergenceTests` 覆盖并通过；**未运行 `scripts/package-dev.ps1`**（按任务要求不运行打包/发布/部署脚本）。
- **覆盖映射**：A 自动匹配/多候选/数量占用/陈旧与伪造引用/跨玩家与权限/四档可见性/隐藏筛选/Base 无内部读取与二次遮蔽；B 预览-执行一致性/隐藏信息/无副作用/陈旧计划与凭证/提取与未知状态/Base 删除本地候选重建；C 已证实缺陷 2 项修复（多候选状态误报、种质库界面未接入载体投影/查询）与本轮定向清理；D/E/F 契约/文档/版本/构建/测试/打包校验同步。既有 B6.1–B6.4 事务/费用/解锁/恢复/幂等/可见性/UI 生命周期回归全部通过，未发现其他需修改缺陷。
- **未验证/实机限制**：真实游戏 SMAPI 加载与工作台/种质库菜单交互、真实 StardewUI Continued 渲染/输入/滚动/缩放/手柄/分屏/音效、真实背包物品/绑定/种质库存取拆分合并、真实 SpaceCore 职业/技能、真实保存/Saving-Saved 崩溃窗口/读档恢复、双机/客机、第三方真实加载/旧二进制兼容、性能与 B10 数值平衡均未实机验证。B6.5 自动化仅使用生产纯逻辑/契约/视图模型与测试替身，不将其描述为实机验收通过；三项门禁保持 false。

## B7.0 多用途评价、品鉴与加工专项调查测试归档（2026-12-19，仅文档；未实现/未运行）

- **起点与验证边界**：分支 `feature/core-extraction-opencode`，起始 HEAD `671e4e5b74fc00fcda2b6bf041576f086468fd1e`，工作区起始干净；本轮仅文档调查/设计归档，未修改生产/测试源码或配置，未实施 B7.1–B7.5，未运行构建或测试、未查询 GitHub Actions、未启动/部署游戏；不冒用 B6.5 的 Production 1082/1082、Base 212/212 或构建结果作为 B7.0 验证。仅执行 `git diff --check`、`git status`、diff 检查与文档自审。B5.4 保持未完成，X02/X03 仍在 B7 后 B8 前，`RealRemoteWritesEnabled=false`、`RealExperienceSettlementEnabled=false`、`DailyPracticeSummaryEnabled=false` 保持。
- **调查证据层级**：B7.0 的原版证据来自本地 Stardew Valley 1.6.15.24356 程序集反编译（`Object`/`MachineDataUtility`/`Farmer`/`Game1`/`ShopMenu`/`Chest`/`HoeDirt` 等）及 `Data/Machines` 实际加载；Automate 证据来自 Pathoschild/StardewMods `develop` 分支公开源码（本地未安装 Automate，未进行运行时测试），不将源码查阅表述为兼容验证；仓库证据来自当前 HEAD 源码。真实游戏、SMAPI、Content Patcher、StardewUI Continued、Automate/原版 AutoLoader、第三方内容包、双机/分屏、保存崩溃窗口、性能与平衡均为**未验证**，集中 B10/专项实机。
- **测试矩阵（设计，按 B7.1–B7.5 分配；不代表已运行）**：

| 领域/需求 | 自动化测试要求（B7.1–B7.5 实现时） | 实机/未验证事项（B10/专项） |
|---|---|---|
| 评价曲线/评分/精度（B7.1/B48） | 正向/最优区间/反向/阈值各自边界、饱和、零点、区间端点、最小值=最大值非法、NaN/Inf/负权重/空准则/重复阈值/无序阈值拒绝；0—10000 定点确定性与 AwayFromZero；等级临界（建议 0/20/40/60/80 与 19.99/20/39.99/40/59.99/60/79.99/80/100）；展示取整与等级判定一致 | 配置数值平衡与可读性由 B10 玩家预览验证 |
| 缺失/权重/规则覆盖（B7.1/B48/B53） | 可选缺失剔除并重新归一化（不得当 0 计入分母）；必要缺失/全部缺失/Blocked 返回 NotEvaluable 并带诊断；缺失≠0；规则优先级 4 层覆盖；同层完全相同去重/不同冲突 fail-closed 且结果不依赖加载顺序；跨命名空间/未知 EffectId/非法引用/超限拒绝；配置损坏/缺失安全回退 | 真实 Content Patcher 修改最终资产时序/条件与多内容包冲突（B10/专项，不承诺已验证） |
| 可见性/状态（B7.1/B48/B51/B44） | 四档难度×知识状态：`Evaluated/Predicted/NotEvaluable/HiddenOrRestricted`；Hardcore 无 `PhenotypeValues` 不显示精确分/精确值/可反推分项；筛选/排序/搜索/计数/风味文本/预测/错误提示不泄露基因型、位点、等位基因、条件、互作、Contributors；未知/受限与不可评价有区分 | 真实 UI 文字/本地化/分屏阅读体验（B10） |
| 缓存/配置更新/存档切换（B7.1/B53） | 规则指纹/表型指纹/上下文变化失效；配置失效/重载清空或版本失效；存档切换/返回标题清空；容量上限/LRU/不无限增长；展示缓存包含可见性/知识修订；缓存命中与未命中结果完全一致；不持久化缓存 | 长期大量物品/配置切换下的真实内存/帧耗时（B10/玩家预览） |
| 评价内容资产/本地化（B7.1/B53） | `EvaluationContent`（建议名）owner/版本/格式/重复/未知字段/引用/上限严格校验；缺失/损坏/冲突 fail-closed；默认六用途和官方数据完整；本地化键对齐/缺失回退；CP 编辑结构契约测试（不替代真实 CP） | 真实 CP/SMAPI 最终资产与 Base 读取时序（B10/专项） |
| 自主品鉴/消耗（B7.2/B50） | 独立动作仅对适用遗传作物生效；普通非遗传物品零拦截/原版行为；堆叠 N 份/最后 1 份只消耗 1，无额外收费/无冷却；Host 消耗失败/取消不记录；无存档写入权限/客机拒绝；不调用 ProgressionEngine/SpaceCore/RecordContribution、不产生 XP；不新增技能/职业/等级；不修改材料基因型 | 真实输入/手持物品/菜单冲突/动画与提示（B10） |
| 品鉴记录/去重/防膨胀（B7.2/B50） | 指纹按粗粒度等价表型+主体/规则版本，不含基因型/材料 ID；同表型不同基因型/实例归同一条、不同表型分条；重复品鉴不增记录；严格编解码/未知字段/版本/重复/上限；新表型容量满在消耗前拒绝、等价表型仍可品鉴；损坏/未知版本保留原文只读；保存失败有界重试/幂等；存档切换不串档；不写 `genetics-codex-v2`；无 XP/贡献 | 真实 SMAPI 存档读回/损坏恢复/双机只读同步（B10/专项） |
| 加工表型载荷/隔离（B7.3/B49） | 载荷版本/最小字段/规范化指纹；不含基因型/位点/等位基因/材料 ID/绑定键；与遗传材料绑定互斥；不进入 Core 生命周期/家系/种质库/育种/工程（负向测试）；未知版本/损坏/跨档 SaveId/指纹不符保留原文不加成；等价指纹仅表型/主体相同可堆叠，不同有效表型、与无载荷/非法载荷不得合并；拆分保留载荷、合并只增数量 | 真实 Item 序列化/跨容器/跨存档蓝图/复制模组行为（B10/专项） |
| 原版四台机器/事务（B7.3/B49） | 按实际 `Data/Machines` 构造 Keg/PreservesJar/OilMaker/Dehydrator 路径：Wine/Juice/Pickle/Jelly/Oil/Raisins/DriedFruit/DriedMushrooms（批准范围）；输入 1 与 RequiredCount=5（同一堆 5、>5 剩余、不足/部分失败）；输出先创建后消耗的失败回滚/不残留载荷；输出生成-消耗成功-载荷写入顺序；机器满/未就绪/收取/背包满恢复/销毁/夜间清理/保存重载；机器 `heldObject` 精确读写与载荷保真；普通机器保持非遗传身份；未适配/异常路径 fail-closed | 真实游戏手动操作酒桶/罐头瓶/产油机/脱水机、收取/破坏/满包/过夜/重新加载（B10/专项） |
| 自动化/容器/商店/出货（B7.3/B49/B53） | 原版 AutoLoader/Automate 入口（以公开源码行为模拟/契约测试）：受管/已标记输入无玩家可证明槽位时拒绝；普通物品保持原版；受保护标记覆盖堆叠/箱子/商店合并/销毁/机器输出；与遗传材料/载体绑定不误判；无静默半传递、无绕过数量守恒 | 本地未安装 Automate：真实 Automate 版本集成、原版 AutoLoader 实机、第三方机器/内容包（B10/专项，不作兼容完成承诺） |
| 经济效果（B7.3/B52） | 七项分别与组合：growth_speed 基线捕获/LastApplied 不重复/阶段至少 1 天/上限 30% 时间（速度≤1.428571）；作物产量在 vanilla 数量/肥料/等级/ExtraHarvestChance/幸运翻倍/向日葵/镰刀之后 +夹 50%/取整/槽位上限；原材料售价与 `sellToStorePrice`/`salePrice`/出货/商店显示与支付/职业（Tiller 1.1）与品质（0/1/2/4 ×1/1.25/1.5/2）与难度一致、不写入 Price、不污染加工基础；加工时间在 ReadyTimeModifiers/days 之后、夹 ≥0.7、Dehydrator 特殊语义；加工额外产量夹 ≤1.25、单输出/堆叠/容量；加工品售价在原料分离基础上夹 ≤1.5、覆盖 Artisan 1.4/品质/Oil 非 Artisan；食用恢复营养/治疗分别夹 ≤1.5、不修改 Edibility、单次、上限封顶、特殊物品/饮品/饱腹 buff 回归；重复调用/读档/刷新不叠加；溢出/NaN/负值拒绝 | 真实数值体感/经济节奏/长期膨胀与平衡（B10 玩家预览），候选上限非最终契约 |
| 加工品品鉴（B7.3/B50） | 加工载荷→加工品表型→自主品鉴文本/记录去重/无 XP/不泄露基因型/消耗 1；加工品与原料品鉴共用可见性/记录框架；未适配/非法载荷处理 | 真实加工品交互/UI/保存（B10） |
| UI/用途引导/预测（B7.4/B51） | MaterialDetail 用途分组/未知/不可评价/受限；Codex/GeneBank 用途筛选排序与搜索/计数不旁路隐藏字段；BreedingWorkbench 预测用途变化按概率分布/样本不确定性展示（不显示单一定值期望）；EngineeringWorkbench 仅展示 Host `PredictedPhenotype=Known` 的用途变化、Restricted/Unknown 不补算；改良方向只到目标性状；品鉴记录展示；本地化键集对齐/回退；SML 绑定/资源/打包白名单；既有视图回归 | 真实 StardewUI Continued 渲染/输入/缩放/手柄/分屏/可读性（B10） |
| 集成/回归/门禁（B7.5） | B7.1–B7.4 全部回归 + 旧档/新档/损坏/容量/配置失效/存档切换；加工品不进入育种/工程/种质库；品鉴不刷 XP；经济组合无重复/溢出；自动化/未适配路径 fail-closed；内容包/CP 资产校验；构建/打包白名单/本地化/文档一致性/`git diff --check`；未验证项清单 | 真实游戏全链路、Content Patcher、StardewUI、Automate/第三方、双机/分屏、长期存档/性能、B10 平衡验收（集中 B10/专项，不前置宣称通过） |

- **本轮实际执行与结果**：B7.0 纯文档，**未运行任何构建或测试**，不产生新测试数量；`git diff --check`、`git status`、仅文档 diff 范围与文档结构自审结果见最终交付报告（并在本轮完成自审后记录；不将调查完成标记为功能实现/实机验收）。后续每个 B7 子阶段实现时必须按上表执行对应自动化测试/构建并如实记录；自动化仅代表纯逻辑/契约/模拟范围，不代表 SMAPI、Harmony、真实游戏实体、StardewUI、Content Patcher、Automate、保存崩溃窗口、多人联机或经济平衡实机通过。

### B7 最终决策对测试矩阵的修订（2026-12-19，B7-T01–B7-T10 覆盖 B7.0 候选）

- **评分/阈值**：默认五级边界改为 `不适合 0—39.99 / 普通 40—59.99 / 良好 60—79.99 / 优秀 80—94.99 / 卓越 95—100`（定点 0/4000/6000/8000/9500），阈值可配置；展示舍入与等级判定一致；内部 0—10000 定点、`AwayFromZero`。
- **原版食用品鉴替代独立动作**：取消独立品鉴快捷键/动作测试项；B7.2 测试改为正常食用遗传食物成功事件、保留原版生命/体力/Buff、首次堆叠等价类别非阻塞反馈、重复不弹/不重复扣物或结算/不额外科研 XP/取消失败不记录、实际堆叠等价契约（不得用粗粒度感官指纹替代）、不可食用产品经材料详情展示；Host 权威个人 `genetics-tasting-v1`（默认 16384 条可配置+安全硬上限、仅必要堆叠等价指纹/首次日期/感官知识、容量不阻食不删旧不重复弹、拆分/重收/转移/出售回购/读档不重置、B7 仅单人/主机本地写、损坏保留原文/只读降级、有界保存重试）；B7.3-C 再测试加工品品鉴。
- **加工/经济阶段拆分与契约**：B7.3 拆为 B7.3-A（加工表型转换/数据模型/序列化，物品自携带版本化 modData，无完整基因组/亲本/原材料唯一身份，异常数据保留原文/禁用加成/禁不安全堆叠）、B7.3-B（Host 通用受保护物品事务协作/机器流转/堆叠拆分合并收取销毁商店箱子/自动化安全门禁；堆叠同时满足原版条件+数据合法兼容+表型等价+实际经济效果等价；Host 不解释感官性状、不建独立 DB/不注册遗传材料）、B7.3-C（实际经济效果与加工品品鉴）；经济默认上限改为**八项**：生长时间−30%、收获数量+50%、原材料售价+50%、加工时间−30%、加工产量+25%、加工产品售价+50%、生命恢复+50%、体力恢复+50%，可配置并校验、独立原版品质/职业/技能仅一次、数量概率取整随机纳入事务防重复、上限为期望上限非单次绝对上限、售价实际计算不永久改基础价格、跨日机器暂不应用加工时间缩短、允许优秀多用途不强制负面。B7.1 只验证配置契约与合法性校验，不测试/实现实际结算。
- **第三方与缓存**：正式支持默认规则+JSON+Content Patcher（`StardewGenetics.Base/EvaluationContent`），B7 不开放第三方 C# 深度 API；Automate 仅非冲突兼容（不设专用适配器/API 调用/依赖/主动遗传自动化接入/集成专项；普通物品保持正常，不丢数据/不错堆/不复制/不破坏数量守恒，必要仅最小安全防护）；缓存键包含表型等价、用途、上下文、生效规则版本、存档范围，容量有界、不持久化、规则重载/存档切换失效；B7.1 已按此验证。

## B7.1 多用途评价引擎与内容契约测试记录（2026-12-19，自动化验收候选完成；B7.2–B7.5 未开始）

- **起点与验证范围**：分支 `feature/core-extraction-opencode`，起始 HEAD `f72350506d729ba014de8bcad5aba7e97dee94a7`（B7.0 已提交）；本轮修改 Base 生产源码/资产/测试、scripts/package-dev.ps1（加入 `assets/evaluation.json`）及文档；未修改 Core/Host 生产源码/公共 API/能力位/存档格式，未新增第三方依赖，未 commit/push/reset/restore/clean，未修改 master，未发布，未查询 GitHub Actions；使用本地游戏目录只读构建引用（`-p:GamePath=...` / `-p:SpaceCorePath=...`，`EnableModDeploy=false`/`EnableModZip=false`，未部署/启动游戏）；三项门禁保持 false，版本保持 `0.3.0-alpha`，B5.4 保持未完成，X02/X03 仍在 B7 后 B8 前。
- **实际执行结果**：
  - `dotnet test StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj -c Release -p:IncludeLegacyReference=false` → **1082/1082 通过**（0 失败/0 跳过；既有基线保持；既有测试编译警告 3 个类别未新增/未屏蔽）。
  - `dotnet test StardewGenetics.Base/Tests/StardewGenetics.Base.Tests.csproj -c Release` → **239/239 通过**（0 失败/0 跳过；= 既有 212 + 新增 27：`B71EvaluationEngineTests` 12 项、`B71EvaluationContentAndServiceTests` 15 项；Base Tests 构建 0 警告/0 错误）。
  - Core Release Rebuild → **0 警告/0 错误**；Host Release Build → **0 警告/0 错误**；Base Release Build（配置本地 `SpaceCorePath`）→ **0 错误、2 个既有 SpaceCore MSB3277 警告**（System.Reflection.Metadata / System.Collections.Immutable 6.0 vs 8.0，未新增/未屏蔽/未升级依赖）；Solution Release Rebuild（配置本地 `GamePath`）→ **0 错误、2 个既有 MSB3277 警告、0 个 C# 编译警告**。
  - `git diff --check` → 退出码 0（仅 LF/CRLF 行尾提示，无空白错误/冲突标记）。
  - 未运行 `scripts/package-dev.ps1`（按任务要求未打包/部署/发布；新增资产已同步脚本白名单并由 `B71EvaluationContentAndServiceTests` 静态核对）。
- **自动化覆盖（真实生产实现，27 项）**：
  1. 四曲线正常值/边界/饱和/非法参数：`PositiveCurveEvaluatesBoundsSaturationAndLinearMidpoint`、`InverseCurveEvaluatesBoundsSaturationAndMidpoint`、`OptimalCurveEvaluatesIdealPlateauAndShoulders`、`ThresholdCurveUsesInclusiveUpperBoundsAndCatchAll`、`CurveValidationRejectsIllegalParametersAndUnknownFields`（含等界/缺参/额外参数/理想区间非法/无兜底/重复阈值/非递增/多兜底/超分/超点数/未知枚举/未知字段/NaN/Inf 字符串拒绝）。
  2. 五级阈值与临界点：`DefaultGradeThresholdsClassifyFiveLevelsAndCriticalPoints`（0/3999/4000/5999/6000/7999/8000/9499/9500/10000 与自定义阈值/非法阈值拒绝）。
  3. 定点评分与显示舍入一致：`DisplayRoundingAndGradeRemainConsistentAcrossAllScoresAndPrecisions`（0—10000 全量 × 0/1/2 位小数验证显示文本解析值、等级与舍入一致；9499 在 2 位=优秀 94.99，在 0 位=卓越 95）、`WeightedScoreUsesFixedPointAndAwayFromZeroRounding`（.5 远离零与权重舍入）。
  4. 可选缺失重归一化：`OptionalMissingRenormalizesWeightsAndIsNotTreatedAsZero`。
  5. 必要缺失/全部缺失/Blocked/离散/溢出：`RequiredMissingBlockedAndAllMissingReturnNotEvaluable`。
  6. 非法权重/重复/未知版本/冲突/未知效果/隔离：`CurveValidationRejectsIllegalParametersAndUnknownFields`、`MalformedContentPacksAreIsolatedWithDiagnostics`（未知版本、未知效果、PlayerExplicit 内容包、经济上限越界/跨日 true、加工映射版本/状态错误、未知字段、阈值非法、key/OwnerId 不匹配、重复 EffectId、合法包保留且诊断/指纹与顺序无关）、`SamePriorityIdenticalRulesDeduplicateDeterministicallyAndConflictsFailClosed`。
  7. 不同用途独立评价无统一总分：`MultipleUsesEvaluateIndependentlyWithoutAggregateScore`、`DefaultRulesProduceExpectedEvaluationsForSixUses`。
  8. 物种/机器/类别/物品/产品类别匹配：`SpeciesMachineCategoryItemAndProductKindMatchingSelectCorrectRules`。
  9. 显式覆盖与默认回退：`PriorityChainFallsBackThroughLayersAndExplicitOverride`（四层优先级、显式不匹配回退、AllowPlayerExplicitRules=false、Host/客机权威、非法显式规则 fail-closed）。
  10. 同优先级冲突确定性：`SamePriorityIdenticalRulesDeduplicateDeterministicallyAndConflictsFailClosed`（相同规范去重选 OwnerId/RuleId 字典序代表；不同冲突 NotEvaluable、不回退低层、两种字典顺序结果/诊断/指纹一致）。
  11. 自定义性状无需修改算法：`CustomTraitAndCustomUseParticipateWithoutAlgorithmChanges`（自定义 use/umami/crunch 正向+阈值曲线、已知效果集校验、不硬编码白名单）。
  12. 缓存命中/容量/规则变更/跨存档隔离/显式键：`CacheHitsEvictionsRuleChangeAndCrossSaveIsolation`（命中与直接计算一致、等价 decimal 标度命中、上下文差异失效、LRU 容量 2 淘汰、规则指纹变化自动清空、`NotifyRulesChanged`、跨存档清空与 miss、显式规则键）、`ProviderCachesInvalidatesReloadsAndFallsBackSafely`（缓存/失效/重载/递归/异常回退/缺官方包合并/目录不可用不缓存可恢复）。
  13. 四级可见性与泄露防护：`VisibilityProjectionHidesRestrictedInfoAcrossFourDifficulties`（Casual/Normal/Hard 可见；Hardcore `HiddenOrRestricted` 无分值/等级/贡献/限制因素/诊断/规则来源/效果 ID；NotEvaluable/NotApplicable/MissingTrustedInput 状态区分；类型无基因型/Contributors/Interactions 字段）。
  14. 权威不可用/不可信：`UnavailableAndUntrustedInputsReturnSafeStates`（null/Unavailable/GuestUnverified/未信任规则集/provider 异常 → `MissingTrustedInput` 且不缓存；非法上下文/显式规则 → NotEvaluable 不伪造分数）、`PhenotypeAdapterUsesRealCorePhenotypeAndHostLookup`（真实 Core 表型与 Host 只读查询、未冻结目录不可用）。
  15. 非遗传物品与加工品边界：`NonGeneticItemsAndProcessedProductsStayUntouchedByEvaluationEngine`（评价源码无游戏/Harmony/食用/机器/持久化/XP 依赖；BaseConfig 无品鉴快捷键；默认原料规则对加工产品 NotApplicable；未绑定/非遗传查询 MissingTrustedInput）。
  16. Core/Host/Base 回归：Production 1082/1082、Base 239/239、Core/Host/Base/Solution Release 构建；`BaseArchitectureTests`/既有 Base 测试全通过；评价适配复用 Core `EvaluatePhenotype` 并验证真实 Core/Host 只读链路。
  17. 外部内容异常隔离与诊断：`MalformedContentPacksAreIsolatedWithDiagnostics`、`ProviderCachesInvalidatesReloadsAndFallsBackSafely`、`ContentPatcherStyleDictionaryEditsExtendRulesWithoutModifyingBaseFiles`（模拟 CP 字典 JSON 序列化/重解析/新增第三方规则/自定阈值覆盖，原磁盘官方资产不变）、`OfficialEvaluationAssetIsValidAndMatchesDefaultPackAndContracts`（文件与内置默认规则指纹一致、默认六用途/四曲线/经济八项/PendingB7.3A、未新增遗传效果/物种）。
  18. 安全门禁与公共 API：`SecurityGatesAndPublicApiRemainClosedAndInternal`（`RealExperienceSettlementEnabled=false`、`DailyPracticeSummaryEnabled=false`、`RealRemoteWritesEnabled=false`、版本 `0.3.0-alpha`、全部评价类型 internal、Host 公共 API 文件无 Evaluation/Tasting 修改）。
- **未验证/实机限制**：真实 SMAPI 加载 Base 最终资产 `StardewGenetics.Base/EvaluationContent` 与游戏内 Content Patcher 条件/动态加载时序、真实 Content Patcher 多内容包冲突、真实 StardewUI Continued 渲染/输入/分屏、真实游戏物品/机器/食用/存档读回、Automate/原版 AutoLoader/第三方机器/内容包、双机客机权限/同步、长期存档/内存/帧耗时与 B10 经济/玩法平衡均**未实机验证**；B7.1 自动化仅覆盖 Base 纯逻辑/契约/模拟与既有回归，不将测试通过表述为实机或第三方兼容验收通过；B7.2–B7.5 尚未实现，B7.1 完成后停止等待用户审查与提交授权。

## B7.2 原版食用品鉴、个人品鉴记录、农场共享感官知识与堆叠等价去重测试记录（2026-12-19，初次自动化验收候选记录；B7.2-R1 最终结果见下节；B7.3-A/B/C、B7.4、B7.5 未开始）

- **起点与实际状态**：分支 `feature/core-extraction-opencode`，实际 HEAD `f72350506d729ba014de8bcad5aba7e97dee94a7`（B7.0 已提交）；工作区开始前已存在 B7.1 生产/测试/文档未提交修改（已保留，不假定 B7.1 已提交）；本轮未执行 commit/push/reset/restore/clean，未改 master，未发布，未查询 Actions；使用本地游戏目录只读构建引用（`-p:GamePath=...`，`EnableModDeploy=false`/`EnableModZip=false`，未部署/启动游戏）；版本保持 `0.3.0-alpha`，三项门禁保持 false，B5.4 保持未完成，X02/X03 仍在 B7 后 B8 前。
- **实际执行结果**：
  - `dotnet test StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj -c Release -p:IncludeLegacyReference=false` → **1082/1082 通过**（0 失败/0 跳过；既有基线保持；保留既有 3 类测试编译警告，未新增/未屏蔽）。
  - `dotnet test StardewGenetics.Base/Tests/StardewGenetics.Base.Tests.csproj -c Release` → **270/270 通过**（0 失败/0 跳过；既有 239 + 新增 31：`B72TastingStackTests` 5、`B72TastingDomainTests` 7、`B72TastingPersistenceTests` 8、`B72TastingEatingFlowTests` 5、`B72TastingBoundaryTests` 6；Base Tests 构建 0 警告/0 错误）。
  - Core Release Rebuild → **0 警告/0 错误**；Host Release Build → **0 警告/0 错误**；Base Release Build（本地 `GamePath`/SpaceCorePath）→ **0 错误、既有 2 个 SpaceCore MSB3277 警告**（未新增/未屏蔽/未升级依赖）；Solution Release Rebuild（本地 `GamePath`）→ **0 错误、既有 2 个 MSB3277 警告、0 个 C# 编译警告**。
  - `git diff --check` → 退出码 0（仅既有 LF/CRLF 行尾提示，无空白错误/冲突标记）。
  - 未运行 `scripts/package-dev.ps1`（未打包/部署/发布；未新增资产文件，`evaluation.json` 已既有白名单且内容扩展已同步）。
- **自动化覆盖（31 项新增，均调用实际 Base 生产纯逻辑/服务/编解码/控制器/投影/指纹及 Host 生产纯堆叠契约链接源码，不依赖测试专用算法）**：
  1. `B72TastingStackTests`（5）：确定性/版本/ModData 顺序无关/排除数量槽位材料 ID/家系/来源/DataVersion（含最大容量 500 vs 999 同指纹）；原版/ Host 物品字段变化与非法输入拒绝；Core `GeneticEquivalence`/`MaterialMergeService(SameGenotype)` 相位（整染色体副本交换等价、单点交换不等价）/注释/规则指纹/材料 ID/家系对齐；Host `HostStackContract` + Core `MaterialMergeService` 组合矩阵逐对双向一致性（同字段/品质/名称/ID/orderData/颜色/额外 ModData/绑定键/不可堆叠/不支持/遗传差异/等价材料）；非法/未验证/null/错误结构/重复 ModData/未知等位基因拒绝。
  2. `B72TastingDomainTests`（7）：仅配置感官性状投影、非感官营养/治疗/市场/产量变化不改变知识/结论、无精确数值/基因/等位基因/位点字段；缺失/离散/Blocked/无范围不虚构味道与结论；自定义 `umami` 感官配置扩展与通用本地化回退；四档 `GeneticsVisibility` 允许合法感官知识且 Hardcore 不泄露基因/等位基因/隐藏性状/不修改全局契约；官方 `Tasting` 配置与指纹、缺失/空/未知/重复/未知字段/超量隔离、第三方并集；中英本地化反馈与分档边界；不可信/无效投影/上下文安全拒绝。
  3. `B72TastingPersistenceTests`（8）：多玩家隔离/首次日期/共享知识去重/引用一致/存档往返不重复首次；玩家容量 1 与共享容量 4096 达限不删旧/不半记录/无悬空引用/已有共享知识仍可新玩家记录；默认 16384 编码往返与硬上限 32768+1 拒绝/共享 JSON 超 2M 大小限制/总超长拒绝；损坏 JSON/未知版本/未知字段/重复 JSON 键/非法玩家 ID/未知指纹版本/悬空引用/读取异常保留原文只读零写入；有界重试（失败保留脏/节流重试/成功后清脏/不每次食用写盘/运行时记录与持久化成功区分）；存档切换清空与不同存档隔离/返回重载；客机只读/权威矩阵；非法输入不修改状态与配置边界（默认 16384/0→默认/超限→32768/反馈开关/无品鉴快捷键）。
  4. `B72TastingEatingFlowTests`（5）：合法遗传食物完整生产链路（快照→证据→doneEating 完成→感官投影→首次记录→首次反馈；不同材料 ID/数量等价新收获/拆分不再记录不重复反馈）；普通食物/取消/失败证据（原版拒绝/载荷不匹配/未去绑定/槽位未减/双减/余量材料不匹配/玩家或存档不匹配）/动画取消/载荷变化全部不记录并清理；最后 1 份不可变快照/满状态无生命体力字段依赖；过期/旧玩家/旧存档/旧载荷/新尝试/重复完成/重复事件不匹配；品鉴异常不抛出/不触达原版效果/无事务或物品写入/源码核对 `Priority.First`、异常清理、`OnEatingCallAborted`、`TryRecord`、Host 消耗入口保持原样；重复 1000 次不增长/不标脏/不重复写。
  5. `B72TastingBoundaryTests`（6）：公共 API/版本/安全门禁/依赖/默认资源文本与配置约束（Core/Host 生产源码无 Tasting 公共实现、Host 公共 API 无 Tasting/StackFingerprint、无 Tasting 能力位、Base 项目仅 2 个内部项目引用/1 个 ModBuildConfig/无 Automate/GMCM/CP 依赖、16 效果/46 物种、Tasting 四项现有感官、ProcessingMappings 仍 PendingB7.3A）；新增品鉴类型全 internal/无第三方或自动化集成/ModEntry 生命周期接线；Host `HostStackContract` 内部提取与绑定键常量/指纹委托/合并委托/生产引用；`tasting.*` 全部中英键对齐与分档文案；关闭反馈仍记录（记录调用先于反馈判断）/返回标题与读档清理快照/客机只读/存档键读写/重试门禁；重复不标脏。
- **实机待验证标记（未在自动化环境验证）**：真实 Stardew Valley 1.6.15 + SMAPI 4.x + Harmony 下 Base `SmapiTastingHook` 与 Host `SmapiConsumptionHook.EatPrefix` 前缀执行顺序/返回值/后缀/finalizer、真实 `eatHeldObject`→`eatObject`→`reduceActiveItemByOne`→`FarmerSprite`→`doneEating` 时序、动画中途取消窗口、满生命/满体力与 Buff/恢复完整保留、最后 1 件槽位移除后的载荷匹配、Host 消耗后余量材料 `InspectEntity` 刷新、真实 `Object.getOne` 对 ColoredObject/orderData/ModData 的载荷保真、真实存档读回/重载/崩溃/损坏原文保留、Content Patcher 编辑 `EvaluationContent.Tasting` 与第三方动态堆叠补丁、分屏与客机实际食用/权限、长期容量/性能与 B10 平衡均**未实机验证**；不将自动化通过表述为实机或第三方兼容验收通过。
- **未进入后续阶段**：B7.3-A 加工表型及数据模型、B7.3-B 加工事务、B7.3-C 加工品鉴及经济效果、B7.4 完整 UI 联动、B7.5 集成回归均未开始；Automate 无功能集成；B5.4 未完成；完成后停止等待用户审查与 Git 提交授权。

## B7.2-R1 定向自审、动态堆叠兼容探测、食用关联加固与持久化性能压力测试记录（2026-12-19，自动化验收候选；B7.3-A 未开始）

- **起点与边界**：分支 `feature/core-extraction-opencode`，起始 HEAD 为 `f72350506d729ba014de8bcad5aba7e97dee94a7`（B7.0 已提交）；工作区保留 B7.1/B7.2 全部未提交合法修改并叠加 B7.2-R1，完成验收后按明确授权将 B7.1/B7.2/B7.2-R1 统一提交并推送当前分支（未修改/合并 `master`、未强推、未 reset/restore/clean、未发布、未查询 Actions、未进入 B7.3-A）。未修改 Core/Host 公共 API、能力位、API 版本、存档/恢复/同步协议或新增第三方依赖；`RealRemoteWritesEnabled=false`、`RealExperienceSettlementEnabled=false`、`DailyPracticeSummaryEnabled=false`、版本 `0.3.0-alpha`、B5.4 未完成、X02/X03 在 B7 后 B8 前保持；未启动真实游戏、未修改游戏目录/Mods/存档。
- **R1-A 堆叠等价契约审查与修复**：逐项核对 `HostStackContract`、`SmapiItemFingerprint`、`HostJointTransactionExecutor`、`TastingStackFingerprint`、Core `GeneticEquivalence` 与 `MaterialMergeService(SameGenotype)`：原版静态字段（运行类型/物品 ID/名称/品质/ColoredObject 颜色/orderData/可堆叠性）与 Host 稳定物品指纹（排除材料/载体绑定键）一致；Host 遗传合并、Base 遗传指纹规范化（物种/结构/版本/类别/倍性/规则指纹/权限排序/异常与改造顺序/染色体拷贝数与整条单倍型签名排序）语义一致，等价材料（仅材料 ID/家系/来源/DataVersion 不同）同指纹，相位/注释/规则指纹差异不同指纹，双向矩阵测试通过；补充 Production `B72HostStackContractTests` 3 项，固定 `HostStackContract.ComputeFingerprint` 历史 JSON 字节形状与 SHA-256 期望值（含绑定键排除、ColoredObject 颜色、合并不变式与全静态字段条件），确认既有物理指纹/事务证据兼容。**第三方动态 `canStackWith` 实际拒绝**：新增纯策略 `TastingStackCompatibilityProbe`（`TastingStackPatchInfo`/`TastingStackCloneProbe`/`CanConfirmStaticContract`）与 Base 只读探针 `SmapiTastingRuntimeProbe`（唯一新增允许 `HarmonyLib` 的 Base 文件，不注册补丁/不修改实体，仅 `Harmony.GetPatchInfo(Item.canStackWith(ISalable))` 读取补丁归属并创建未绑定克隆）；`TastingRuntime.CaptureBeforeEating` 在建立快照前要求：Host 已知前缀存在于 `PatchInfo.Prefixes`、`PatchInfo.Owners` 中无非 `StardewGenetics.Host` owner 的任何 prefix/postfix/transpiler/finalizer、`getOne()` 克隆与原件稳定物品指纹一致且剥离绑定键、同物品克隆可堆叠、改品质克隆被拒绝；任一缺失、外来源 owner、指纹不稳、探针失败或异常均只关闭该次品鉴记录并节流诊断，不影响普通食用或 Host 现有消耗。**限制如实保留**：该探测仅覆盖 Harmony 补丁信息与有限克隆行为，无法可靠识别绕过 Harmony 的 MonoMod/原生 detour 或仅在特殊实例状态/未覆盖分支生效的动态规则；第三方动态堆叠扩展仍不支持。`BaseArchitectureTests` 将 `SmapiTastingRuntimeProbe.cs` 加入 Harmony 白名单并断言仅读取补丁信息/克隆探针且禁止消耗、恢复、Buff、库存/模组数据写入或事务调用；`B72TastingBoundaryTests` 与 `B72TastingR1Tests` 覆盖策略矩阵与源码接线。
- **R1-B 食用成功事件关联安全审查与修复**：核对 `SmapiTastingHook`（前缀 `Priority.First`、`eatHeldObject` 后缀/finalizer、`doneEating` 后缀）、`TastingRuntime`、`TastingEatingFlow`、Host `SmapiConsumptionHook.EatPrefix` 及原版 `eatHeldObject`/`eatObject`/`doneEating` 调用链。修复两处关联弱点：① `TastingPendingTracker.ConfirmConsumption` 新增可选 `attemptSnapshot`，要求与当前待处理快照 `ReferenceEquals`（`OnEatingCallReturned` 传入 `state.Snapshot`），并要求载荷指纹严格等于快照 `StableItemFingerprint`，错误/过期/旧调用立即清理单槽；② `TastingRuntime.OnEatingCompleted` 通过 `TastingEatingAuthority.IsObservedFarmer` 仅接受世界就绪、主机本地且 `ReferenceEquals(player, Game1.player)` 的 `doneEating`，其他 Farmer 的完成事件直接忽略、不取消主角色待完成快照；`OnEatingCallReturned` 对非观测目标清理自身调用状态并标记完成。既有保证保持：仅 Host 消耗证据（槽位精确减 1/末件为空且余量 Host 只读查询一致）+ 原版 `isEating` 接受且 `itemToEat` 为不同实例、剥离绑定且指纹一致 + `doneEating` 完成才记录；TTL 1800 ticks；重复完成/非预期完成/玩家或存档或载荷变化/取消/失败/异常清理；满生命/满体力正常记录；不新增第二次消耗/恢复/Buff，不凭动画/返回值/数值变化判定成功；Host 已消耗但原版 `eatObject` 未接受（`isEating=false`）时沿用 Host 既有 `block?.Invoke()` fail-closed 行为且 Base 不记录。新增 `TastingEatingAuthority` 纯判定与 `B72TastingR1Tests` 的连续/交替普通与遗传食物、不同材料/最后 1 件、快照引用与载荷指纹错配、非目标完成事件、1800 ticks 边界与容量降低保留历史测试。
- **R1-C 持久化容量与性能审查与修复**：原实现每次新增都会构造完整候选状态并全量复制、排序、序列化重复校验；R1 新增 `TastingStateIndex`（共享知识/玩家索引、玩家记录数、共享/玩家元素字符数、数组与总规范 JSON 长度缓存、列表引用与形状校验；不持久化）并将 `PlayerTastingState` 改为可追加列表 + `(FingerprintVersion,StackFingerprint)` 键字典；`TastingLedger.TryRecord` 仅校验本次输入知识、O(1) 查重/共享查找、用增量长度公式核算新增后共享/单玩家/总大小与容量，全部通过后原位追加记录/共享知识并同步索引，异常完整回滚；不再复制全部历史、不全量排序/序列化、不重算历史知识指纹。`TastingSaveStateCodec.TryEncode`/`TryDecode` 仍执行全量严格校验、去重、指纹一致、无悬空引用、容量与大小校验及规范排序，编码 JSON 字段顺序/紧凑形状/长度不变（`CanonicalEncodingGoldenShapeAndLengthFormulaMatchActualJson` 核对属性顺序、子数组/玩家长度、非 ASCII 转义长度与往返一致）；降低玩家配置只拒绝新指纹记录，不删除/截断历史；损坏/未知版本/超限仍 fail-closed 保留原文只读。
- **新增/更新测试（B7.2-R1 共 17 项，其中 Production 3、Base 14）**：Production `B72HostStackContractTests` 3 项（历史 SHA-256/JSON 字节兼容、全静态字段兼容、合并不变式）；Base `B72TastingR1Tests` 8 项（堆叠补丁/克隆探针策略矩阵与原因码、Host 指纹固定哈希与双向遗传等价边界、`ConfirmConsumption` 快照引用/载荷指纹/过期边界、观测权威矩阵与 Host fail-closed 源码核对、黄金编码形状/长度公式、连续混合/不同材料链路、非目标完成事件不取消主机快照、降低配置保留历史）；Base `B72R1TastingPersistencePerformanceTests` 6 项（小规模、4096、16384 默认容量、32768 合法硬上限、4 玩家共享知识、增量分配独立于历史长度）；更新 `BaseArchitectureTests` 与 `B72TastingBoundaryTests` 的 Harmony 白名单/只读探针/内部类型/生命周期接线断言，未删除或弱化既有断言。
- **性能压力测试环境与结果**：本机 Release 单次采样（`B72R1TastingPersistencePerformanceTests`，`ITestOutputHelper` + `Stopwatch` + `GC.GetAllocatedBytesForCurrentThread`；.NET 6.0.5 / Microsoft Windows 10.0.19044 / X64 / 12 逻辑处理器 / Stopwatch 10,000,000 Hz；数值会随机器与运行波动，测试只以宽松上限防回归，不代表真实游戏帧耗时或存档 IO）：
  - 小规模 64 条：第 64 条新增 0.063 ms / 2,672 B；重复查询 0.037 ms / 2,168 B；保存（编码）0.118 ms / 42,032 B；读取（解码）0.299 ms / 115,768 B；JSON 13,841 字符。
  - 4,096 条：填充 4,096 次 17.45 ms / 11,592,088 B；第 4,097 条（触发一次字典扩容）0.118 ms / 68,232 B；重复查询 0.038 ms / 2,168 B；保存 4.02 ms / 2,492,120 B；读取 13.60 ms / 6,855,936 B；JSON 875,931 字符；读回编码一致。
  - 默认容量 16,384 条：第 16,384 条新增 0.157 ms / 2,672 B；重复查询 0.064 ms / 2,168 B；容量拒绝 0.025 ms / 2,168 B；保存 16.42 ms / 9,975,376 B；读取 63.07 ms / 24,046,536 B；JSON 3,511,733 字符；读回 16,384 条且编码一致、单项与总大小均在上限内。
  - 合法硬上限 32,768 条：第 32,768 条新增 0.114 ms / 2,672 B；容量拒绝 0.225 ms / 2,688 B 且状态编码不变；保存 36.97 ms / 19,969,616 B；读取 135.13 ms / 56,736,568 B；JSON 7,034,293 字符；读回 32,768 条且编码一致。
  - 多玩家共享知识（4 玩家×1024 条、共享 2 条知识）：填充 28.66 ms / 11,568,632 B；跨玩家重复查询 0.415 ms / 2,416 B；保存 15.87 ms / 4,732,888 B；读取 24.39 ms / 7,655,056 B；JSON 872,689 字符；无悬空引用且读回一致。
  - 增量分配隔离：小历史尾部新增 0.065 ms / 2,832 B；16,384+ 历史连续 8 次新增分配量中位数 2,648 B、耗时中位数 0.004 ms，样本分配量 `[2648,264816,2648,2648,2648,2648,2648,2648]`、耗时 `[0.068,0.035,0.005,0.004,0.003,0.003,0.004,0.003]` ms（单次 264,816 B 为键字典扩容峰值，属摊还 O(1) 扩容，不随历史长度线性复制/排序/序列化）；测试断言新增中位分配 < 256KB、单次/中位耗时 < 1000ms。
- **完整自动化验收结果（2026-12-19 本轮实际命令）**：
  - `dotnet test StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj -c Release -p:IncludeLegacyReference=false` → **1085/1085 通过**（0 失败/0 跳过；B7.2 基线 1082 + `B72HostStackContractTests` 3；保留既有 3 类测试工程警告：`HarvestPhysicalMutationBatchTests` CS0219、`PollinationTransactionTests` CS8604、`HostRecoveryJournalTests` CS8604；新增测试 0 警告）。
  - `dotnet test StardewGenetics.Base/Tests/StardewGenetics.Base.Tests.csproj -c Release` → **284/284 通过**（0 失败/0 跳过；B7.2 基线 31 + R1 14 项；Base Tests 构建 0 警告/0 错误）。
  - Core Release Rebuild（`dotnet build StardewGenetics.Core/StardewGenetics.Core.csproj -c Release -t:Rebuild`）→ **0 警告/0 错误**。
  - Host Release Build（`-p:GamePath='C:\storygames\8007\steamapps\common\Stardew Valley' -p:EnableModDeploy=false -p:EnableModZip=false`）→ **0 警告/0 错误**。
  - Base Release Build（同 `GamePath` 只读引用，不部署）→ **0 错误 + 既有 2 个 SpaceCore MSB3277 警告**（`System.Reflection.Metadata`/`System.Collections.Immutable` 6.0 vs 8.0，未新增/未屏蔽/未升级依赖）；Solution Release Rebuild（`-m:1`，同 `GamePath`）→ **0 错误 + 既有 2 个 MSB3277 警告 + 0 C# 编译警告**。
  - `git diff --check` → 退出码 0（仅既有 LF/CRLF 行尾提示，无空白错误/冲突标记）；未运行 `scripts/package-dev.ps1`、未打包/部署/发布、未查询 GitHub Actions。
- **未实机项与剩余风险**：真实 Stardew Valley 1.6.15 + SMAPI 4.x + Harmony 下 `Harmony.GetPatchInfo` 对 `Item.canStackWith` 的 owner 列表/前缀识别、真实 `getOne()` 对 Object/ColoredObject/orderData/ModData 克隆探针行为、Base 前缀 `Priority.First` 与 Host `EatPrefix`/其他模组补丁/后缀/finalizer 的执行顺序、`eatHeldObject`→`eatObject`→`doneEating` 动画与取消窗口、真实 Buff/生命/体力保持、真实 SMAPI 存档读回/磁盘失败/崩溃/损坏原文保留、Content Patcher 编辑 `Tasting`、分屏与客机实际食用、真实长期 16384/32768 存档性能/帧耗时与 GC、B10 平衡均**未实机验证**；绕过 Harmony 的第三方 detour 与特殊实例动态堆叠规则仍可能无法识别，若需支持第三方动态堆叠须另行专项设计与实机验证；性能数据为 Release 纯逻辑本地单次采样，不构成实机性能验收。
- **未进入后续阶段**：B7.3-A 加工表型及数据模型、B7.3-B 加工事务、B7.3-C 加工品鉴及经济效果、B7.4 完整 UI 联动、B7.5 集成回归均未开始；Automate 无功能集成；B5.4 未完成；三项门禁保持 false；完成后停止，不自动进入 B7.3-A。


## B7.3-A 加工产品数据契约、表型转换、双指纹与规则引擎测试记录（2026-12-19，自动化验收候选；B7.3-B/C、B7.4、B7.5 未开始）

- **起点与范围**：分支 `feature/core-extraction-opencode`，实际 HEAD `c3f1be9d6afc3e3af1a0e92891685caf8341e57f`，工作区起始干净；仅 Base 纯逻辑实现、`EvaluationContent` 兼容扩展与资产/测试/文档更新；未改 Core/Host 生产源码/公共 API/能力位/存档格式/ModEntry/BaseConfig/第三方依赖；未启动真实游戏、未部署/发布/打包、未查询 GitHub Actions、未 commit/push/reset/restore/clean；`RealRemoteWritesEnabled=false`、`RealExperienceSettlementEnabled=false`、`DailyPracticeSummaryEnabled=false`、版本 `0.3.0-alpha` 保持。
- **新增测试（全部调用实际生产纯逻辑/内容校验/编解码/规则引擎/评价适配，不使用测试专用算法）**：
  1. `B73ProcessingConversionTests`（15 项）：加工品非遗传材料且契约/JSON 无基因组/MaterialId/绑定/历史字段；五种操作正常与边界/范围钳制/6 位 AwayFromZero 舍入/拒绝 NaN/Infinity/溢出/精度；缺失≠0、可选缺失重归一化 vs 显式 0、必需缺失/Blocked/部分快照缺失不可计算；可选 Blocked 省略且其他输出仍计算；多原材料数量加权聚合/顺序与拆分无关（不取最大/不随机）；非法数量/总量溢出/快照过多/非法 ID/非法表型拒绝；Blocked/Untrusted 快照拒绝整计划；离散 Direct 全集合一致传递、冲突/混合/数值操作不计算且不算术平均；普通非遗传输入原版路径 NotApplicable 且忽略伪造表型/混合不提供加成；接受范围/非法值不授权加成；快照防御性复制/只读列表/规则更新不改历史产品且历史 JSON/完整性有效；部分输出/无加成产品/空表型合法契约/无性状输入 NotComputable；默认四机器/九产品/原版物品 ID/9 规则全部初始系数与默认转换/经济效果；经济上限（官方与包取较小）、负/零加成不写入、机器一次性效果不进入产品 JSON、Dehydrator 隔夜强制排除时间缩短（含未传标志自动识别）。
  2. `B73ProcessingCodecAndStackTests`（12 项）：合法产品规范化 JSON 往返/字段顺序/UTF-8 限制/双指纹域与格式；字段/键序/数组顺序/数值表示变化规范化一致；de/fr/tr/ar 文化下编码/指纹/转换一致；完整性指纹篡改（数值/来源/规则/版本/经济/指纹自身）与三种版本不兼容隔离；未知 Schema、递归重复键（根/嵌套/数组对象/离散数组）、缺字段/未知字段、非法 JSON/深层嵌套；非法标识符/枚举/数值精度/量级/NaN 字符串/经济效果、离散值非法/Blocked 拒绝；128 表型/32 经济/256 标识符上限、UTF-8 字节（字符<16384 但字节>16384）编码 SizeLimitExceeded、解码超 16 KiB/129 表型/33 经济隔离；跨存档隔离与 `CanUseGeneticBonus` 要求明确当前存档；堆叠等价相同指纹（来源/机器/规则版本差异不影响完整性与堆叠指纹分离、数值 0.750000/0.75 等价）与不同表型/经济/产品类别/缺失 vs 0/离散值拒绝；堆叠策略原版条件不可绕过、普通与加工品互不堆叠/双方普通 NotApplicable、隔离/跨存档/伪造/损坏拒绝；契约顶层字段精确 13 个且无基因组/材料/历史/玩家/日期/运行时字段。
  3. `B73ProcessingContentAndEvaluationTests`（13 项）：官方资产与 `DefaultPack` 规则集指纹一致、`ProcessingMappings v1 Active RuleCount=9`、规则内容变更改变规则集指纹、既有 6 评价规则/4 品鉴感官/8 经济上限/46 物种/16 效果保持；四级优先级/层推断/显式规则优先与禁用/非法显式规则拒绝；同级冲突确定性诊断（加载顺序无关）/等价规则确定性去重代表选择；第三方自定义效果（umami/richness）+ 自定义机器/产品类型合法引用与未注册效果隔离；45 类非法 ProcessingMappings/规则/输出/输入/经济/机器绑定配置均整包隔离且不影响官方规则/诊断顺序确定；旧 v0 占位与无 ProcessingMappings 旧内容包保留评价/品鉴功能、旧官方占位可用、旧占位声明 Rules 拒绝；Content Patcher 最终字典模拟编辑官方系数+新增第三方包不改磁盘/重新解析校验生效、Provider 缓存命中/Invalidate 重载指纹变化与新系数生效；默认回退包含 9 条默认加工规则；规则更新不改历史产品快照但当前评价规则重评历史产品（4000→8000）且新产品采用 r2 新表型；堆叠等价但不同来源物种/机器/规则版本产品评价结果和规则来源一致（适配器仅传 ProductKind；对照 B7.1 `ProcessedProduct(species,machine)` 会命中 1000 分来源规则）；异常/隔离/跨存档/客机未确认权威返回 `MissingTrustedInput` 无泄露、Hardcore 投影 `HiddenOrRestricted`、默认官方原料规则对加工品 NotApplicable；B7.2 感官投影复用 helper 生成观察与结论且 `TastingSubjectKind`/`genetics-tasting-v1` 不变、无品鉴记录/XP/贡献/游戏调用；全部加工类型 internal、纯逻辑无游戏/Harmony/存档写入/自动化/第三方 token、`ModEntry`/`BaseConfig` 无加工接线、Host/Core 公共 API 未新增加工、版本 `0.3.0-alpha`/门禁 false/依赖/资源规模不变。
- **既有测试更新（非弱化）**：因 `ProcessingMappings` 从占位升级为 v1 Active，更新 `B71EvaluationContentAndServiceTests` 的官方配置 helper 使用默认 v1 配置并断言 ContractVersion=1/Status=Active/RuleCount=9、`B71EvaluationEngineTests.Pack` 同步、`B72TastingBoundaryTests` 改为断言官方资产 v1 Active/9 规则；其他既有 284 项 Base 测试与 1085 项 Production 测试全部保留并继续通过（B71 旧占位解析测试仍覆盖 v0 兼容）。
- **完整自动化验收结果（2026-12-19 本轮实际命令）**：
  - `dotnet test StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj -c Release -p:IncludeLegacyReference=false` → **1085/1085 通过**（0 失败/0 跳过；保留既有 3 类测试工程警告：`HarvestPhysicalMutationBatchTests` CS0219、`PollinationTransactionTests` CS8604、`HostRecoveryJournalTests` CS8604；本轮未改 Production 源码/测试，无新增警告）。
  - `dotnet test StardewGenetics.Base/Tests/StardewGenetics.Base.Tests.csproj -c Release -p:IncludeLegacyReference=false` → **324/324 通过**（0 失败/0 跳过；B7.2 基线 284 + 新增 40 项；Base Tests 构建 0 警告/0 错误）。
  - Core Release Rebuild（`dotnet build StardewGenetics.Core/StardewGenetics.Core.csproj -c Release --no-restore -t:Rebuild`）→ **0 警告/0 错误**。
  - Host Release Rebuild（`-p:IncludeLegacyReference=false -p:GamePath="<本地游戏目录>" -p:EnableModDeploy=false -p:EnableModZip=false`）→ **0 警告/0 错误**。
  - Base Release Rebuild（同 GamePath 只读引用、不部署）→ **0 错误 + 既有 2 个 SpaceCore MSB3277 警告**（System.Reflection.Metadata / System.Collections.Immutable 6.0 vs 8.0，未新增/未屏蔽/未升级依赖）。
  - Solution Release Rebuild（`-p:IncludeLegacyReference=false -p:GamePath=... -p:EnableModDeploy=false -p:EnableModZip=false`）→ **0 错误 + 既有 2 个 MSB3277 警告**。
  - `git diff --check` → 退出码 0（仅既有 LF/CRLF 提示，无空白错误）；未运行 `scripts/package-dev.ps1`、未打包/部署/发布、未查询 GitHub Actions。
- **场景覆盖对照（要求 1–59）**：数据模型/转换 1–16 由转换与内容测试覆盖（1 契约无身份、2 五操作、3 范围、4 精度舍入、5/6 数量加权顺序无关、7 非法数量/溢出、8 缺失≠0、9 可选重归一化、10 必需缺失、11 Blocked/不可信、12 非法数值/溢出、13 离散不平均、14 普通非遗传无虚假效果、15 快照/历史不被更新、16 无基因组/MaterialId）；序列化与隔离 17–29 由编解码测试覆盖（17 往返、18 键序/数值规范化、19 文化、20 完整性篡改、21 指纹版本、22 未知 Schema、23 重复键、24 跨存档、25 非法 ID/枚举、26 条目上限、27 16 KiB UTF-8、28 原文保留、29 无界/嵌套）；堆叠 30–40 由双指纹/堆叠策略测试覆盖（30 等价同指纹、31 表型、32 经济、33 产品类别、34 无关来源、35 无关规则版本、36 行为字段不遗漏/评价同结果、37 普通 vs 加工隔离、38 异常不可堆叠、39 原版条件不可绕过、40 双指纹职责分离）；内容与评价 41–59 由内容/评价/转换/边界测试覆盖（41 四级优先级、42 同级冲突、43 等价去重、44 第三方效果/产品/机器、45 未注册效果拒绝、46 非法包隔离、47 官方默认回退、48 CP 最终资产模拟、49 旧评价/品鉴兼容、50 规则更新/缓存失效、51 规则更新不改历史快照、52 当前评价重评历史产品、53 异常无信任评价、54 默认四类机器/九产品/原版 ID、55 配置规则不开启真实事务、56 经济上限/隔夜排除、57 产品持久化与机器一次性分离、58 不新增默认遗传性状、59 公共 API/安全门禁/依赖不变）。
- **未实机与未验证**：真实 Stardew Valley 1.6.15/SMAPI/Content Patcher 最终资产加载/第三方内容包、真实物品 modData 写入/序列化/跨存档复制、真实 `Item.canStackWith`/容器/箱子/商店/出货/拆分合并、真实酒桶/罐头瓶/产油机/脱水机输入输出/RequiredCount=5/失败回滚/收取/销毁/夜间清理/背包满/保存重载、真实 AutoLoader/Automate/第三方机器 fail-closed、真实多人/客机权限、真实经济效果/恢复/时间/产量/概率余数、加工品品鉴食用事件、长期存档性能与 B10 平衡均未实机验证；纯逻辑测试通过不代表真实加工机器已支持遗传加工；B7.3-B Host 协作未批准、B7.3-C/B7.4/B7.5 未开始；B5.4 保持未完成，X02/X03 仍在 B7 后 B8 前。


## B7.3-A-R1 定向审查、修复与收敛测试记录（2026-12-19，自动化验收候选；B7.3-B/C 未开始）

- **基线**：保留 B7.3-A 工作区（基线提交 `c3f1be9d6afc3e3af1a0e92891685caf8341e57f`，18 个已修改 + 10 个新增文件）；仅针对 R1-A/R1-B/R1-C 最小修复与测试/文档同步；未改 Core/Host 生产源码/公共 API/ModEntry/BaseConfig/依赖/版本/三项门禁；未启动真实游戏、未打包/部署/发布、未查询 Actions；未进入 B7.3-B。
- **R1-A 缺陷与修复验证**：新增 `B73R1ConvergenceTests` 覆盖：`MixedOneGeneticAndFourOrdinary...`（1 遗传+4 普通：客观表型保持 .5/1.5 等原值，售价/生命/体力/加工时间/加工产量按贡献覆盖度 1/5 得 0.1/0.1/0.1/0.06/0.05）；`MixedFourGeneticAndOneOrdinary...`（4/5 得 0.4/0.4/0.4/0.24/0.2；全 5 等价遗传覆盖度 1 保持 0.5/0.5/0.5/0.3/0.25；全普通 NotApplicable）；`DifferentGeneticQuantitiesAndMissingEconomicTraits...`（2 优+3 缺失经济性状覆盖 2/5 得 0.16/0.16/0.16/0.096/0.08；不同数量/不同经济效果均具性状按数量加权覆盖 5/5 得 .28 等）；`NeutralMultipliers...`（中性 1.0/0 不产生效果、低于中性 .8 不产生负加成、Blocked 可选省略且不贡献数量、Blocked/Untrusted 快照与非法数量/数值仍拒绝整计划）；`SensoryPhenotypeMissingSemantics...`（可选缺失不视为 0、缺失香气不出现、必需缺失 NotComputable、甜度表型仍 .4 而经济按 1/5 归一化）；`WeightedCombine...`（同一单位提供多性状只计一次数量 1/5、不同单位各提供一性状并集 2/5、输入顺序与拆分不变、指纹一致）；`InputSplittingAndOrder...`（2 遗传+3 普通拆分/重排经济贡献 .2/.2/.2/.12/.1 一致；全等价遗传拆分一致）。
- **R1-B 调查/验证**：`OfficialDefaultCaps...`（官方默认八项上限保持 0.30/0.50/0.50/0.30/0.25/0.50/0.50/0.50 与隔夜 false；技术边界 0.95/10；模拟玩家经既有最终资产/CP 调整官方 Base 上限至 0.90/0.80/0.70 后规则集生效且计划使用新上限，磁盘官方默认资产未变；B7.1 PlayerExplicit 评价规则仍优先生效）；`ContentPackCanLowerOwnCapButThirdPartyCannotRaiseGlobalCapWithoutPlayerConfig`（第三方内容包合法降低自身上限至 .1/.05；第三方单方面声明更高上限仍被官方默认上限夹取 .5/.3/.25；玩家提高官方 Base 上限后按 min(玩家官方 .8/.75/.7/.6, 第三方自身 .9/.8) 生效，降低包仍为 .1）；`TechnicalSafetyBoundsCannotBeBypassed...`（负值/缩减>.95/增益>10/超大/隔夜 true 全部拒绝；0.95/10 边界合法；绕过内容校验直接构造超限规则集时引擎仍夹取至 10/.95/10）；`CrossDayExemptionAndHistorical...`（Dehydrator 即便时间上限提高仍 0+exempt、产量一次性效果按上限生效；历史产品经济效果快照 .25/.15/.2 在后续上限降至 .1 时仍保持并往返一致，新计划采用 .1）。**经调查不存在默认上限硬编码缺陷**；专用玩家显式经济上限配置契约/UI 未在既有设计中，未新增，若未来需要须单独审批。
- **R1-C 缺陷与修复验证**：`OfficialDefaultRulesAreConstrainedBaseDefaultFallbacks`（9 条官方规则均 `Layer=BaseDefault` 且带 MachineIds/ProductKinds/SourceItemIds 约束，9 组机器/产品/来源正常匹配，错误机器/产品 NotApplicable，葡萄干非 `(O)398` 不匹配）；`ThirdPartySpeciesAndMachineRulesOverrideOfficialDefaultsWithoutConflict`（第三方葡萄物种规则覆盖官方果酒默认，非葡萄回退官方默认；第三方机器规则覆盖官方默认，其他机器保持官方规则）；`CategoryRuleOverridesOfficialDefaultAndFullPriorityChainIsPreserved`（Category 覆盖官方 BaseDefault，SpeciesOrMachine 覆盖 Category，PlayerExplicit 最高且可关闭回落，无覆盖时官方默认生效）；`SameLayerConflicts...`（两个不同 SpeciesOrMachine 规则冲突 fail-closed 不回退官方默认且加载顺序无关；第三方 BaseDefault 不同规则与官方默认同级冲突不静默取官方；等价规则确定性去重 Example.A 代表且顺序无关）；`ContentPatcherFinalAsset...`（官方资产 9 条规则 BaseDefault 约束、`DefaultPack` 指纹一致、CP 模拟编辑新增物种覆盖规则后序列化/重解析/校验生效、官方默认回退正确、原始磁盘资产未变、B7.1 6 评价规则/6 UseIds/4 品鉴感官行为保持）。
- **既有测试更新**：`B73ProcessingContentAndEvaluationTests` 移除已不再非法的“BaseDefault 不得带约束”负向用例（该耦合为 R1-C 明确修复对象；其他 44 类非法配置隔离测试保持不变）；其余既有 324 项 B7.3-A/Base 测试与 1085 项 Production 测试全部保留通过。
- **完整验收结果（2026-12-19 本轮实际命令）**：
  - `dotnet test StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj -c Release -p:IncludeLegacyReference=false` → **1085/1085 通过**（0 失败/0 跳过；保留既有 3 类测试工程警告）。
  - `dotnet test StardewGenetics.Base/Tests/StardewGenetics.Base.Tests.csproj -c Release -p:IncludeLegacyReference=false` → **340/340 通过**（0 失败/0 跳过；B7.3-A 基线 324 + R1 新增 16 项；Base Tests 构建 0 警告/0 错误）。
  - Core Release Rebuild（`dotnet build StardewGenetics.Core/StardewGenetics.Core.csproj -c Release --no-restore -t:Rebuild`）→ **0 警告/0 错误**。
  - Host Release Rebuild（`-p:IncludeLegacyReference=false -p:GamePath="<本地游戏目录>" -p:EnableModDeploy=false -p:EnableModZip=false`）→ **0 警告/0 错误**。
  - Base Release Rebuild（同 GamePath 只读引用、不部署）→ **0 错误 + 既有 2 个 SpaceCore MSB3277 警告**。
  - Solution Release Rebuild（同参数）→ **0 错误 + 既有 2 个 MSB3277 警告**。
  - `git diff --check` → 退出码 0（仅既有 LF/CRLF 提示）；未运行 `scripts/package-dev.ps1`、未打包/部署/发布、未查询 GitHub Actions。
- **未实机与后续**：真实游戏、物品 modData、真实机器/库存/商店/出货、Content Patcher 实机加载、第三方机器/Automate、多人客机、真实经济/恢复/品鉴、长期性能与 B10 平衡未验证；纯逻辑通过不代表真实机器已支持遗传加工；B7.3-B Host 协作未批准/未开始；B7.3-C/B7.4/B7.5 未开始（后续按 B7.3-S 调整为：B7.3-B/C 暂缓未实现、B7.3-A 纯逻辑保留不接入游戏、B7.4 继续开发排除加工产品专属 UI、B7.5 缩减范围验收）；B5.4 未完成，X02/X03 仍在 B7 后 B8 前；三项门禁 false 与版本 `0.3.0-alpha` 保持。


## B7.3-S 加工系统暂缓与路线图收敛核查记录（2026-12-19，用户最终决策；仅文档）

- **基线与范围**：分支 `feature/core-extraction-opencode`，起点 HEAD `eb97d647ac1472516b99e139f14303606e80b0e4`（B7.3-A + B7.3-A-R1 已提交），工作区起始干净；已核查实际 HEAD、工作区及 `AGENTS.md`。本轮按用户最终决策暂缓完整加工产品机制（开发范围调整，非架构失败或代码回退），提交前 diff 仅包含文档；未修改生产源码、测试源码、配置资产、公共 API、依赖、版本或三项门禁。
- **文档同步清单**：`Docs/ROADMAP.md`、`Docs/REQUIREMENTS.md`、`Docs/BASE_DESIGN.md`、`Docs/ARCHITECTURE.md`、`Docs/API.md`、`Docs/EXTENSIONS.md`、`Docs/TESTING.md`、`Docs/PERSISTENCE.md`、`Docs/MULTIPLAYER.md`、`Docs/DATA_MODEL.md`、`StardewGenetics.Base/README.md`、`StardewGenetics.Host/Docs/API.md`、`StardewGenetics.Host/Docs/MODULES.md`、`StardewGenetics.Core/Docs/API.md`、`StardewGenetics.Core/Docs/MODULES.md`。保留全部既有加工系统设计、测试记录与历史交付证据；新增内容明确区分“已实现且启用”“已实现但尚未接入游戏的纯逻辑能力”“暂缓且未实现”“未来恢复需重新审批的架构变更”。
- **只读边界核查证据（实际扫描）**：
  - 在 `StardewGenetics.Base` 运行时生产代码中检索 `ProcessingContract`/`ProcessingConversionEngine`/`ProcessingProductCodec`/`ProcessingStackPolicy`/`ProcessingEvaluationAdapter`/`ProcessingContentValidator`/`BaseProcessingContent`/`ProcessedProductData`：除 `Gameplay/Evaluation/EvaluationContent.cs`（规则 DTO/校验/默认包定义）与 `Gameplay/Evaluation/EvaluationService.cs`（规则集组装/指纹）外，生产代码无其他引用；`ModEntry.cs`、`BaseConfig.cs`、`TastingRuntime.cs` 均无加工转换/编解码/堆叠/评价适配器/运行时引用；`TastingRuntime.cs` 仅构造 `EvaluationSubject.RawMaterial`，不构造 `ProcessedProduct` 主体或调用 `ProcessingEvaluationAdapter`。`assets/evaluation.json` 第 402 行起的 `ProcessingMappings` 仅为 Base 最终内容资产中的规则配置。
  - 在 `StardewGenetics.Core` / `StardewGenetics.Host` 生产源码中检索 `ProcessingConversionEngine`/`ProcessingProductCodec`/`ProcessingStackPolicy`/`ProcessingEvaluationAdapter`/`ProcessingMappings`/`processing-v1` 等：无加工纯逻辑引用；Host 既有 `SmapiMachineHook`/`ModEntry.ExecuteProcessingConsumption`（reason `"processing"`）仅服务既有受管遗传材料（材料绑定/载体绑定）消耗与种子机克隆联合事务，不读写 `StardewGenetics.Base/processing-v1`、不生成加工品载荷、不施加加工品经济/时间/产量/品鉴效果；本轮无 Host/Core 源码修改。
  - Base 现有 Harmony 使用仅 `Ui/SmapiTooltipHook.cs`（悬停 UI 摘要）与 `SmapiTastingHook.cs`（B7.2 原材料正常食用只读观测，配合 `TastingRuntime` 与 `genetics-tasting-v1`）；`Gameplay/Processing/*.cs` 全部 internal 纯逻辑且既有边界测试 `ProcessingBoundariesSecurityGatesPublicApiAndDependenciesRemainClosed` 断言不含 `StardewValley`/`HarmonyLib`/`StardewModdingAPI`/`Automate`/`ContentPatcher`/`SpaceCore`/存档读写/机器/食用/经济提交 token；测试/文档之外无真实机器、库存、售价、恢复或品鉴事件入口。
  - 结论：未发现 B7.3-A 已启用的真实机器、库存、售价、恢复及品鉴事件入口，未发现未经批准的实际游戏行为入口；现有原材料加工行为及 Host 安全保护不因本次范围调整变化，既有遗传材料消耗保护未解除；未新增运行时开关、配置项、Harmony 补丁或公共 API。
- **本轮实际执行的验证项目**：
  - 起始 `git status --short`、`git rev-parse HEAD`、`git branch --show-current`、`git log -1`：确认 HEAD `eb97d647ac1472516b99e139f14303606e80b0e4`、分支 `feature/core-extraction-opencode`、工作区干净。
  - 只读边界扫描：上述 `git grep`/源码检索与既有 `B73ProcessingContentAndEvaluationTests` 边界断言核对；未运行任何测试或构建命令，未修改任何生产/测试行为。
  - 提交前 `git diff --name-only` / `git diff --stat`：仅文档文件有改动，无生产源码、测试源码、配置资产（含 `assets/evaluation.json`、csproj、manifest）或公共 API 修改。
  - `git diff --check`：退出码 0（仅既有 LF/CRLF 提示，无空白错误）。
  - **未重新运行的验证（沿用上一轮 `eb97d64` 基线，不是本轮重新验证结果）**：Production Tests **1085/1085**、Base Tests **340/340**（含 B7.3-A/R1 全部 56 项新增测试）；Core/Host/Base/Solution Release 构建结果亦沿用上一轮（Core/Host 0 警告/0 错误；Base/Solution 0 错误 + 既有 2 个 SpaceCore MSB3277 警告）。本轮因仅文档修改未重新执行测试与构建；未启动真实游戏、未运行打包/部署脚本、未发布、未查询 GitHub Actions、未修改/合并 master。
- **暂缓与授权记录**：B7.3-A 纯逻辑、配置与全部 56 项新增测试保留但不接入真实游戏；**B7.3-B/C 暂缓且未实现，不标记完成**；B7.3-B-T01–T03 已批准架构方案仅作为历史设计记录保留并冻结实施授权，T04 尚未确认、不得记录为已批准；B7.4 继续开发但排除加工产品专属界面及交互（不依赖 B7.3-B/C 运行时）；B7.5 随后已按缩减后的实际开发范围完成开发收敛与自动化验收封板（见文末 B7.5 小节），不将真实加工产品机制/加工品品鉴/实际经济/机器事务作为完成前置。B5.4 仍未完成，X02/X03 仍在 B7 后 B8 前，B8/B9 方向不变；Automate 仅非冲突兼容；`RealRemoteWritesEnabled=false`、`RealExperienceSettlementEnabled=false`、`DailyPracticeSummaryEnabled=false` 与版本 `0.3.0-alpha` 保持。详见 [REQUIREMENTS.md](REQUIREMENTS.md) B7.3-S、[ROADMAP.md](ROADMAP.md) B7 最终决策与阶段计划与 [BASE_DESIGN.md](BASE_DESIGN.md) 32.9。

## B7.4 多用途评价界面、筛选排序、性状级改良建议与育种/工程预测联动测试记录（2026-12-19，自动化验收候选；实机未验证）

- **起点与范围**：分支 `feature/core-extraction-opencode`，起点 HEAD `4c5d020bf900d9edde0ecc8386f233e78550c1a7`（B7.3-S 已提交），工作区起始干净；修改 `StardewGenetics.Base` 生产源码/视图/本地化/测试与文档；未修改 Core/Host 生产源码、公共 API、能力位、版本、持久化/同步协议或安全门禁；未新增第三方依赖；未执行 Git add/commit/push、未启动/部署真实游戏、未运行打包脚本、未查询 GitHub Actions。
- **实际执行命令与结果（本轮重新验证）**：
  - `dotnet test StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj -c Release -p:IncludeLegacyReference=false --nologo -v minimal` → **1085/1085 通过**（0 失败/0 跳过；既有测试工程 3 类编译警告 `CS0219`/`CS8604` 保持不变，未新增/未屏蔽）。
  - `dotnet test StardewGenetics.Base/Tests/StardewGenetics.Base.Tests.csproj -c Release -p:IncludeLegacyReference=false --nologo -v minimal` → **359/359 通过**（0 失败/0 跳过；= 既有 340 + 新增 19 项；Base Tests 构建 0 警告/0 错误）。
  - `dotnet build StardewGenetics.Core/StardewGenetics.Core.csproj -c Release --no-restore -t:Rebuild` → **0 警告/0 错误**。
  - `dotnet build StardewGenetics.Host/StardewGenetics.Host.csproj -c Release -t:Rebuild -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false -p:GamePath="<local Stardew Valley>"` → **0 警告/0 错误**。
  - `dotnet build StardewGenetics.Base/StardewGenetics.Base.csproj -c Release -t:Rebuild -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false -p:GamePath="<local Stardew Valley>"` → **0 错误、2 个既有 SpaceCore MSB3277 警告**（System.Reflection.Metadata / System.Collections.Immutable 6.0 vs 8.0，未新增/未屏蔽/未升级依赖）。
  - `dotnet build StardewGenetics.sln -c Release -t:Rebuild -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false -p:GamePath="<local Stardew Valley>"` → **0 错误、2 个既有 MSB3277 警告、0 个 C# 编译警告**。
  - `git diff --check` → 退出码 0（仅既有 LF/CRLF 行尾提示，无空白错误/冲突标记）。
  - 未运行 `scripts/package-dev.ps1`（本轮无资产白名单/打包结构变化；SML/本地化/资源静态测试通过）；真实游戏/StardewUI/CP/多人/存档实机验证未进行。
- **新增测试（19 项，真实生产实现/测试替身）**：
  1. `B74EvaluationPresentationTests`（8 项）：默认六用途 + 第三方合法用途动态展示与无统一总分/免责声明/投影与展示等级分值精度一致；NotApplicable/NotEvaluable/MissingTrustedInput/HiddenOrRestricted 状态区分与隐藏状态无分值/贡献/建议；不可信规则与评价服务异常安全降级且不影响普通详情/悬停提示保持精简；四曲线改良建议（正向/反向/最优区间两侧/阈值上下方向/效果合法范围可达性/最佳状态无虚假建议）；权重×改善空间确定性排序/默认最多 3 优势 3 改良/缺失与阻塞提示不虚构零值/数量限制；玩家显式规则经展示选项透传并遵循优先级（AllowPlayerExplicitRules=false 回退）；Hardcore 材料详情受限与提示不泄露隐藏字段；品鉴只读查询个人/共享/未品鉴/状态编码不变/材料详情感官记录与非感官隔离/Hardcore 保留合法感官知识且完整评价受限。
  2. `B74FilteringAndViewModelTests`（5 项）：共享筛选排序引擎单用途/最低等级/状态/升降序/同等级保持输入稳定顺序/grade-only 无可见分值仍按等级稳定/隐藏与无摘要不参与；Codex ViewModel 第三方用途动态选项、最低等级/状态/搜索组合、空结果、Hardcore 无基因型条目且剩余条目降级 MissingTrustedInput、规则重载移除用途重置并重算、坏规则提供器安全降级；Codex 客机权威 MissingTrustedInput 与隐藏分值不泄露；GeneBank ViewModel 真实/合成记录筛选排序、空结果、现有 Quality/Name 排序作为同等级稳定次序、隐藏分值与 grade-only 不参与、规则移除/提供器失败/损坏源/客机禁用筛选不破坏浏览、未解析/载体记录无评价；GeneBankPresentation 真实记录构建可见评价与 Hardcore 限制、载体/未解析记录安全、详情/搜索文本无隐藏等级/分值。
  3. `B74PredictionAndEngineeringTests`（5 项）：精确自交候选等级概率聚合（75% 可评价/25% NotEvaluable，不重新归一化、不把不可评价当零分、等级范围、受限难度无候选/用途预测、状态编码与隔离随机源不变）；Monte Carlo 近似分布标注/克隆预测沿用既有契约/缺服务或缺规则合法降级为空；候选评价上限 64 与截断未知质量/非截断不完整概率质量显式未知份额/空候选或缺失依赖不虚构概率；BreedingWorkbench 预测用途分布/范围/近似提示/Hardcore 受限提示/规则重载清空预测并重算；EngineeringWorkbench Known 前后用途等级/分值/优势/改良方向/限制变化并保留确定性说明、费用政策、不可逆确认与只读（ExecuteRequests 为空），Restricted/Unknown 明确提示无本地补算，无评价接线时旧行为不变，规则重载刷新重新计算对比。
  4. `B74PerformanceTests`（1 项，纯逻辑/ViewModel 测量，不代表真实 UI 帧率）：环境 .NET 6.0.5 / Windows 10.0.19044 / X64 / 12 CPU；100/1000/10000 模拟材料冷 `EvaluateAll` 72.6/313.8/2103.3 ms，分配 30,455,768/304,136,304/3,041,193,904 B，未命中 600/6000/60000，淘汰 88/5488/59488（512 LRU）；热缓存 50 项 9.28/6.74/5.11 ms、0 未命中、300 命中；预计算后 GeneBank VM 刷新/用途筛选/最低等级/降序排序在 10000 条为 8.914/1.654/1.366/2.004 ms，分配约 3.07/0.97/—/0.54 MB，筛选排序期间评价服务与规则提供器调用 0；规则指纹变化自动清缓存并重算 7 个用途（`NotifyRulesChanged` 后缓存 0）；1000 候选预测截断为 64 项评价约 18.61 ms、分配 1,338,784 B、评价未命中 2、未知质量 0.936。记录真实风险：10,000 条互异主体全量评价纯逻辑约 2.1 s/3.0 GB 分配，需 B10 以真实数据分布/UI 帧率验证。
- **回归与保留**：既有 B7.1/B7.2 全部测试、B7.3-A/R1 全部 56 项新增测试、B3 图鉴/种质库、B4 育种预测、B64/B65 工程工作台测试保持通过；未删除/跳过/弱化既有测试；Persistence/Tasting 契约测试保持。
- **未验证/限制**：真实 StardewUI Continued 渲染/输入/滚动/缩放/手柄/分屏/长文本与第三方用途数量变化布局、真实 SMAPI 最终资产/Content Patcher 加载时序与第三方包冲突、真实游戏材料详情/图鉴/种质库/育种/工程手感和主线程帧耗时、真实存档/规则重载/多人客机、实际缓存内存与长期性能、B10 平衡均未实机验证；自动化测试通过仅为 B7.4 自动化验收候选，不代表实机验收通过；B7.4 不含加工产品专属界面/交互，B7.3-B/C 暂缓且未实现，B7.5 随后完成（见文末 B7.5 小节）；B5.4 未完成，X02/X03 在 B7 后 B8 前；三项门禁 false 与版本 `0.3.0-alpha` 保持。详见 [REQUIREMENTS.md](REQUIREMENTS.md) B7.4、[BASE_DESIGN.md](BASE_DESIGN.md) 33、[ARCHITECTURE.md](ARCHITECTURE.md) 与 `StardewGenetics.Base/README.md`。

## B7.4-R1 定向收敛、评价性能优化、可见分值排序与可信类别一致性测试记录（2026-12-19，自动化验收候选；实机未验证；随 B7.4 统一提交）

- **起点与范围**：分支 `feature/core-extraction-opencode`，起点 HEAD `4c5d020bf900d9edde0ecc8386f233e78550c1a7`，工作区保留 B7.4 全部未提交修改；仅完成 R1-A（评价按需/性能优化）、R1-B（可见等级+同等级可见精确分值稳定排序）、R1-C（可信物品类别一致性与降级）；未修改 Core/Host 生产源码、公共 API、能力位、版本、持久化/同步协议或安全门禁，未新增依赖/Harmony/后台线程/并行架构，未扩大 LRU；未改动 `master`、未查询 GitHub Actions、未发布。
- **实际执行命令与结果（提交前最终复测）**：
  - `dotnet test StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj -c Release -p:IncludeLegacyReference=false --nologo -v minimal` → **1085/1085 通过**（0 失败/0 跳过；既有测试工程 3 类编译警告 `CS0219`/`CS8604` 保持不变，未新增/未屏蔽）。
  - `dotnet test StardewGenetics.Base/Tests/StardewGenetics.Base.Tests.csproj -c Release -p:IncludeLegacyReference=false --nologo -v minimal` → **369/369 通过**（0 失败/0 跳过；= 既有 340 + B7.4 19 + B7.4-R1 新增 10；Base Tests 构建 0 警告/0 错误）。
  - `dotnet build StardewGenetics.Core/StardewGenetics.Core.csproj -c Release --no-restore -t:Rebuild` → **0 警告/0 错误**。
  - `dotnet build StardewGenetics.Host/StardewGenetics.Host.csproj -c Release -t:Rebuild -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false -p:GamePath="<local Stardew Valley>"` → **0 警告/0 错误**。
  - `dotnet build StardewGenetics.Base/StardewGenetics.Base.csproj -c Release -t:Rebuild -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false -p:GamePath="<local Stardew Valley>"` → **0 错误、2 个既有 SpaceCore MSB3277 警告**（未新增/未屏蔽/未升级依赖）。
  - `dotnet build StardewGenetics.sln -c Release -t:Rebuild -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false -p:GamePath="<local Stardew Valley>"` → **0 错误、2 个既有 MSB3277 警告、0 个 C# 编译警告**。
  - `git diff --check` → 退出码 0（仅既有 LF/CRLF 行尾提示，无空白错误/冲突标记）。
  - 未运行 `scripts/package-dev.ps1`（本轮无资产白名单/打包结构变化；SML/本地化/资源静态测试通过）；真实游戏/StardewUI/CP/多人/存档实机验证未进行。
- **新增测试（10 项）**：
  1. `B74R1Tests`（9 项）：`VisibleScoreSortingHandlesAscendingDescendingStableTiesGradeOnlyMixedAndFullyRestricted`（同等级不同/相同可见分值升/降序稳定、grade-only 无可见分值不参与且稳定、隐藏分值不参与、混合可见性、无可见等级稳定后置、完全受限）；`SortingKeyIsDeterministicAndTransitiveAcrossInputPermutations`（多输入排列下排序键确定性/传递性/反对称）；`CodexViewModelSortsByVisibleScoresWithinSameGradeAndUsesSingleUseOnDemand`（Codex 按可见分值排序、未选用途 0 次评价调用、选中单一用途按需轻量评价、切换用途仅新用途、重复筛选/排序/搜索 0 调用、Hardcore 隐藏分值不泄露、规则重载失效）；`EvaluationSubjectCategoryMappingFallbackAndPriorityAreDeterministicAndCacheInvalidated`（`CategoryForItemCategory` 映射、显式类别、官方花卉回退、未知/缺失回退、缓存指纹包含类别、规则重载失效）；`CategoryRulesDistinguishSubjectsAndReloadInvalidatesCacheWithoutGuessingUnknownCategories`（第三方/类别规则对同物种不同类别区分、显式类别优先、缺失不回退任意类别、规则重载清理）；`SameTrustedMaterialGetsConsistentCategoryEvaluationAcrossDetailAndGeneBank`（同一材料 MaterialDetail 与 GeneBank 预计算/懒构建 ViewModel 详情类别与显示一致，缺类别/未知安全降级）；`GeneBankViewModelEvaluatesLazilyPerSelectedUseAndBuildsDetailOnDemandWithCategoryConsistency`（普通浏览 0 调用、单用途 4 次未命中、筛选复用、详情按需仅选中记录、规则重载重算、难度/存档切换失效）；`GeneBankSortingUpdatesAfterDifficultySwitchAndHardcoreOrderDoesNotLeakScores`（难度切换后排序更新、Hardcore 不泄露分值且保持稳定顺序、恢复可见后按分值重排）；`EngineeringPreviewUsesTrustedCategoryOnlyWhenProvidedAndPredictionCandidatesDegradeSafely`（工程材料 `SubjectCategory` 可信类别进入预览、无类别不猜测、预测候选类别规则 NotApplicable/不虚构概率）。
  2. `B74R1PerformanceTests`（1 项，纯逻辑/ViewModel 边界，不代表真实 UI 帧率）：见下条最终复测数据。
- **R1 最终复测性能数据（.NET 6.0.5 / Windows 10.0.19044 / X64 / 12 CPU）**：
  - `B74PerformanceTests` 全用途 `EvaluateAll`（6 用途）：100/1000/10000 冷 53.2/126.07/1038.82 ms、分配 12,125,928/120,822,232/1,208,421,880 B、未命中 600/6000/60000、淘汰 88/5488/59488（512 LRU），相对 B7.4 优化前记录（72.6/313.8/2103.3 ms、30,455,768/304,136,304/3,041,193,904 B）时间约 −27%/−60%/−51%、分配约 −60%；热缓存 50 项 3.39/3.97/3.66 ms、0 未命中、300 命中；`GeneBank VM` 刷新/用途筛选/最低等级/降序排序在 10000 条约 10.759/1.929/1.74/4.536 ms，分配约 3.07/0.97/—/0.71 MB，筛选排序评价服务与规则提供器调用 0；规则指纹变化自动清缓存并重算 7 个用途（`NotifyRulesChanged` 后缓存 0）；1000 候选预测截断 64 项 19.64 ms、分配 1,257,976 B、评价未命中 2、未知质量 0.936。
  - `B74R1PerformanceTests` 按需路径 100/1000/10000：普通浏览 23.565/1.455/19.505 ms、分配 95,360/539,688/5,339,248 B、评价调用 0；首启用生产用途筛选 24.125/24.047/222.692 ms、分配 2,143,904/21,197,408/211,406,992 B、调用 100/1000/10000、未命中 100/1000/10000、淘汰 0/488/9488（仅 1/6 用途）；重复筛选/排序/搜索/翻页 4.818/2.8/48.04 ms、评价调用 0；切换用途 1.118/13.373/106.185 ms、调用 100/1000/10000（仅新用途）、淘汰 0/1488/19488；选中记录详情 6 次调用（单记录全部 6 用途，不随列表规模增加；首次 100 条含 JIT 203.84 ms/16,093,728 B，后续 31.904/31.831 ms、约 11.77 MB）；规则重载 1.114/14.862/102.8 ms、未命中 100/1000/10000；难度切换 Hardcore 100 条 0.741 ms/0 未命中/100 命中，1000/10000 条 16.664/106.998 ms/1000/10000 未命中（512 LRU 淘汰，未扩大缓存）且可见等级 0；存档作用域切换 1.261/10.661/121.109 ms、100/1000/10000 未命中（缓存清空隔离）。
  - 剩余瓶颈已如实记录：10,000 条互异主体单用途扫描仍需 10,000 次可信评价（约 106–223 ms、约 129–211 MB 分配），10,000 条场景规则/难度/存档切换因 512 LRU 淘汰会重新扫描；全用途完整详情（10,000×6）仍较昂贵，但普通浏览/单用途筛选/列表排序不承担该成本；真实游戏主线程帧率、真实种质库数据分布与长期性能待 B10/实机验证。
- **回归与保留**：B7.4 原有 19 项测试保留（其中 `B74FilteringAndViewModelTests` 同等级排序预期按 R1-B 新规则更新并补充断言，未降低整体覆盖）、B7.3-A/R1 全部 56 项新增测试保留、既有 340 项全部保持通过；未删除/跳过/弱化既有测试。`TrustedItemCategoryResolver.cs` 依赖真实游戏程序集仅在生产 Base 编译，测试通过 `EvaluationSubjectFactory.CategoryForItemCategory`/`BuildRecords` 类别解析回调覆盖映射与一致性。
- **未验证/限制**：真实 StardewUI Continued 渲染/输入/滚动/缩放/手柄/分屏/长文本与第三方用途变化布局、真实游戏物品 `Item.Category`/`Game1.objectData` 运行期解析（含 Content Patcher 修改对象数据）、真实 SMAPI 最终资产/Content Patcher 加载时序与多包冲突、真实游戏材料详情/图鉴/种质库/育种/工程手感与主线程帧耗时、真实存档/规则重载/多人客机、实际缓存内存与长期性能、B10 平衡均未实机验证；自动化通过仅为 B7.4+B7.4-R1 自动化验收候选，不代表实机验收通过；Codex 历史知识条目与预测候选无物品类别，除官方花卉回退外类别受限规则安全降级；B7.3-B/C 暂缓且未实现，B7.5 随后完成（见文末 B7.5 小节）；B5.4 未完成，X02/X03 在 B7 后 B8 前；三项门禁 false 与版本 `0.3.0-alpha` 保持。详见 [REQUIREMENTS.md](REQUIREMENTS.md) B7.4-R1、[BASE_DESIGN.md](BASE_DESIGN.md) 34、[ARCHITECTURE.md](ARCHITECTURE.md) 与 `StardewGenetics.Base/README.md`。

## B7.5 全局集成审查、定向修复及阶段封板测试记录（2026-12-19，开发收敛完成；自动化验收候选；真实游戏及 UI 验收待完成）

- **起点与范围**：分支 `feature/core-extraction-opencode`，起始 HEAD `3424812a796c4710be3892ec9be870cbd5d02fb2`，远端同名分支一致，工作区起始干净；本轮完整执行 B7.5-A–F 审查、定向修复与验证，未修改 Core/Host 生产源码、公共 API/能力位/版本/持久化或同步协议、未新增依赖/默认性状/加工运行时入口；B7.3-A/R1 纯逻辑/配置与 56 项新增测试保留且未接入真实游戏。环境：.NET SDK 8.0.428、测试运行 `.NET 6.0.5`、Windows 10.0.19044、X64、12 CPU、`GamePath=C:\storygames\8007\steamapps\common\Stardew Valley`（使用本机真实 SpaceCore 1.28.4 引用构建，未修改游戏目录/Mods/存档）。
- **实际执行命令与结果（本轮最终复测）**：
  - `dotnet test StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj -c Release -p:IncludeLegacyReference=false --nologo -v minimal` → **1085/1085 通过**（0 失败/0 跳过；既有 3 个测试工程警告 `CS0219`/`CS8604` 保持，未新增/未屏蔽）。
  - `dotnet test StardewGenetics.Base/Tests/StardewGenetics.Base.Tests.csproj -c Release -p:IncludeLegacyReference=false --nologo -v minimal` → **380/380 通过**（= 既有 369 + 新增 `B75IntegrationTests` 11 项；0 失败/0 跳过；Base Tests 构建 0 警告/0 错误）。
  - `dotnet build StardewGenetics.Core/StardewGenetics.Core.csproj -c Release --no-restore -t:Rebuild --nologo -v minimal` → **0 警告/0 错误**。
  - `dotnet build StardewGenetics.Host/StardewGenetics.Host.csproj -c Release -t:Rebuild -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false -p:GamePath="C:\storygames\8007\steamapps\common\Stardew Valley" --nologo -v minimal` → **0 警告/0 错误**。
  - `dotnet build StardewGenetics.Base/StardewGenetics.Base.csproj -c Release -t:Rebuild -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false -p:GamePath="C:\storygames\8007\steamapps\common\Stardew Valley" --nologo -v minimal` → **0 错误、2 个既有 SpaceCore MSB3277 警告**（System.Reflection.Metadata / System.Collections.Immutable 6.0 vs 8.0；未新增/未屏蔽/未升级依赖）。
  - `dotnet build StardewGenetics.sln -c Release -t:Rebuild -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false -p:GamePath="C:\storygames\8007\steamapps\common\Stardew Valley" --nologo -v minimal` → **0 错误、2 个既有 MSB3277 警告、0 个 C# 编译警告**。
  - `git diff --check` → 退出码 0（仅既有 LF/CRLF 行尾提示，无空白错误/冲突标记）；未运行打包脚本（无资产白名单/打包结构变化）、未启动真实游戏/UI、未部署/发布、未查询 GitHub Actions。
- **新增回归测试（`StardewGenetics.Base/Tests/B75IntegrationTests.cs`，11 项）**：
  1. `BreedingWorkbenchRuleRecoveryClearsStalePredictionAndRecomputesUseDistribution`：规则不可用→可信→不可用的指纹变化均清空旧预测缓存与旧预测，恢复后重新生成第三方用途分布（修复 P1 回归）。
  2. `GeneBankPresentationQueriesEachRecordPhenotypeOnceAndSupportsEagerOrLazyEvaluation`：用计数 `IGeneticsQuery` 确认运行期与预计算路径每记录仅 1 次 `EvaluatePhenotype` 且懒路径不预评价（修复 P2 回归）。
  3. `EvaluationPhenotypeInputFactoryCopiesSourceReadOnlyAndKeepsFingerprintCacheConsistent`：`Trusted`/`Unavailable` 防御复制、`Effects` 不可变/不可写、源字典修改不影响指纹与缓存结果、`CacheKeyPrepared` 与 `CacheKey` 一致（修复 P2 回归）。
  4. `ContentReloadRefreshesDetailCodexGeneBankFilteringAndCrossInterfaceConsistency`：规则重载清空服务缓存并在 MaterialDetail、Codex、GeneBank 三界面得到一致的新等级/分值/建议/筛选结果，所选用途筛选保留。
  5. `BatchEvaluationMatchesSingleEvaluationForUsesExplicitRulesConflictsAndHardcoreProjection`：批量 `EvaluateManyAuthoritative/Projected` 与单项结果在官方+第三方用途、显式规则、同层冲突与 Hardcore 投影下一致。
  6. `ThirdPartyUseFlowsThroughDetailAdviceCodexGeneBankPredictionAndEngineeringPreview`：同一第三方用途贯穿材料详情/改良建议、Codex/GeneBank 筛选、育种子代预测与工程 Known 前后对比，工程无真实执行请求。
  7. `HardcoreDifficultySwitchClearsHiddenSortKeysAndAdviceWithoutLeakingScores`：难度切换后隐藏分值/等级/详情不泄露，排序按可见等级与稳定顺序变化并可恢复。
  8. `TastingKnowledgeSurvivesRuleReloadAndHardcoreEvaluationRemainsSeparated`：规则更新不删除/不改写品鉴历史，个人/共享/空存档隔离，Hardcore 完整评价受限而合法感官知识仍展示且状态编码不变。
  9. `InvalidThirdPartyPackAndProviderFailureKeepOrdinaryCodexAndGeneBankBrowsingUsable`：非法第三方包隔离、合法第三方用途保留，加载整体失败回退官方默认且图鉴/种质库浏览继续可用。
  10. `ValidationKeepsOfficialPackWhenThirdPartyPackCountReachesLimit`：超过 256 内容包上限时官方 Base 包仍被校验并保留（修复 P2 回归）。
  11. `AdvisorTargetTextUsesExactConfiguredBoundariesWithoutDisplayRounding`：正/阈值/反向边界目标数字精确显示，不因 4 位舍入产生误导（修复 P2 回归）。
- **性能回归（与 B7.4-R1 同环境/同数据口径，纯逻辑与 ViewModel 边界，不代表真实 UI 帧率）**：
  - 隔离执行 `--filter "FullyQualifiedName~B74PerformanceTests"`：100/1000/10000 条冷全用途 `EvaluateAll` 为 58.44/126.68/960.45 ms、分配 12,126,016/120,820,752/1,208,419,336 B、未命中 600/6000/60000、淘汰 88/5488/59488（512 LRU）；热缓存 50 项 3.72/3.86/3.77 ms、0 未命中、300 命中；规则指纹变化自动清缓存并重算 7 个用途（`NotifyRulesChanged` 后缓存 0）；1000 候选截断 64 项 18.72 ms/1,262,008 B、评价未命中 2、未知质量 0.936。与 B7.4-R1 基线（1038.82 ms/1,208,421,880 B；未命中/淘汰/命中次数相同）相比耗时与分配处于同量级，无稳定分配/调用次数回归（并行混合执行时曾测得 1579.5 ms 时间波动，同口径未命中/淘汰/分配仍一致，判定为环境耗时波动；未为追求毫秒数改动算法）。
  - 隔离执行 `--filter "FullyQualifiedName~B74R1PerformanceTests"`（10000 条）：普通浏览 16.991 ms/5,339,248 B/评价调用 0；首启用生产用途筛选 196.751 ms/211,410,080 B/调用 10000（仅 1/6 用途，未命中 10000、淘汰 9488）；重复筛选/排序/搜索/翻页 42.213 ms/6,787,160 B/评价调用 0；切换用途 100.768 ms/128,661,216 B/调用 10000（仅新用途）；选中记录详情 31.748 ms/11,773,488 B/调用 6 次（不随列表规模增加）；规则重载 93.897 ms/10000 未命中；难度切换 Hardcore 95.303 ms/10000 未命中且可见等级 0（100 条时 0.676 ms/0 未命中/100 命中）；存档范围切换 93.562 ms/10000 未命中。调用/未命中/淘汰/详情 6 次等语义边界与 R1 基线一致，无稳定性能回归；剩余瓶颈仍为 10000 条互异主体单用途全扫描与 512 LRU 淘汰后重扫，真实主线程帧率/真实数据分布待 B10。
  - 品鉴持久化增量性能（`B72R1TastingPersistencePerformanceTests`）保持通过：16384 条历史插入/重复/容量拒绝 0.089/0.040/0.024 ms、分配 2672/2168/2168 B；大历史插入分配中位数约 2.6 KB 且不随历史长度线性增长；32768 硬上限/4096 共享知识/多玩家共享/序列化上限/读回均通过，未回归为每次完整复制或序列化。
- **安全门禁核对**：`RealRemoteWritesEnabled=false`（Host `SmapiNetworkAdapter`）、`RealExperienceSettlementEnabled=false` 与 `DailyPracticeSummaryEnabled=false`（`assets/breeding.json`）、版本 `0.3.0-alpha`（Core/Host/Base csproj 与 Host/Base manifest、`GeneticsApiVersion.Current` 一致性）；未新增公共 API/能力位、多人同步/持久化协议、第三方依赖、默认遗传性状、加工产品运行时入口或 Automate 适配；B7.3-B/C 实施授权冻结未变；B7.5 完成不代表加工运行时完成。
- **B7 后续实机验收清单（供 B10 直接使用；以下全部为未执行/待验收，不得标记通过；暂缓加工运行时不属于本次 B7 封板已实现必测功能）**：
  1. SMAPI 实际加载（Core/Host/Base 版本与依赖、SpaceCore 1.28.4、启动注册/冻结、失败安全禁用与日志）；
  2. StardewUI Continued 真实视图渲染（MaterialDetail/Codex/GeneBank/BreedingWorkbench/EngineeringWorkbench 绑定、异常降级与普通浏览）；
  3. 窗口尺寸、UI 缩放、滚动、长文本、中英本地化与第三方用途数量变化布局；
  4. 手柄及分屏行为、每屏菜单隔离与关闭释放；
  5. 原版食用成功、取消、异常路径及普通非遗传物品行为保持（不额外消耗/恢复/结算/XP）；
  6. Host 消耗事务与 Base 品鉴快照/事件/`doneEating` 完成实际顺序与运行期 Harmony 探针；
  7. 合法堆叠等价、分堆/转移/重新获得/读档不重置首次品鉴，重复不重复弹首次反馈；
  8. 品鉴存档保存、读回、损坏/未知版本、容量满安全降级与客机只读不写入；
  9. 难度切换及信息可见性（四档隐藏字段/排序/筛选/建议/搜索/提示，历史合法知识保留，低难度查看不转化永久知识）；
  10. 图鉴及种质资源库真实操作（观察/发现/搜索/筛选/排序/比较/存取/合并/保护/收藏及客机过滤快照）；
  11. 育种与工程预测（精确/Monte Carlo 标注/候选上限 64/截断与未知质量/Hard-Hardcore 限制、工程 Known/Restricted/Unknown、成本与确认提示、只读预览）；
  12. Content Patcher 最终资产加载（`StardewGenetics.Host/GeneticsContent`、`StardewGenetics.Base/EvaluationContent`/`BreedingContent`）及多包冲突/重载刷新；
  13. 第三方遗传资源及第三方用途/性状（含自定义曲线/阈值/感官/经济/加工配置、缺少类别安全降级与本地化回退）；
  14. Automate 非冲突共存（普通物品自动化保持、受管遗传材料消耗门禁 fail-closed、无错误堆叠/复制/数据丢失）；
  15. 多人主机与客机安全降级（客机评价不可用、GeneBank 无用途筛选/排序、无远端品鉴写入、缓存不跨玩家/存档/权威复用、无新增同步协议）；
  16. 长期运行、缓存释放、真实游戏帧率与真实数据分布的大规模互异材料性能（含 10,000 条场景）；
  17. 评价规则及用途平衡、默认阈值/权重/等级门槛与第三方内容平衡调参（B10）。
- **阶段状态**：**B7（缩减后有效范围）开发收敛完成、自动化验收候选，真实游戏及 UI 验收待完成**；B7.3-A 纯逻辑完成并保留 56 项测试但不接入真实运行时；B7.3-B/C 暂缓未实现；B5.4 未完成；X02/X03 尚未进入开发；B8/B9/B10 尚未进入开发；当前不具备正式发布验收结论。详见 [REQUIREMENTS.md](REQUIREMENTS.md) B7.5、[BASE_DESIGN.md](BASE_DESIGN.md) 35、[ARCHITECTURE.md](ARCHITECTURE.md) B7.5 与 `StardewGenetics.Base/README.md`。

## X02 多命名始祖群测试记录（2026-12-19，自动化验收候选；未进入 X03/B8）

- **起点与环境**：分支 `feature/core-extraction-opencode`，基线 HEAD `2dd64dc5f55d23be67aabf5a563e1a905ae470a0`，工作区起始干净；.NET SDK 8.0.428 / 测试运行时 .NET 6.0.5 / Windows 10.0.19044 X64，`GamePath=C:\storygames\8007\steamapps\common\Stardew Valley`（仅只读构建引用，`EnableModDeploy=false`/`EnableModZip=false`，未修改游戏目录/存档）。
- **实际执行命令与结果（最终复测）**：
  - `dotnet test StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj -c Release -p:IncludeLegacyReference=false --nologo -v minimal` → **1099/1099 通过**（既有 1085 + X02 `X02FounderPopulationTests` 10 项 + X02-R1 新增 4 项 = 14 项；0 失败/0 跳过；既有测试工程警告保持，未新增/未屏蔽）。
  - `dotnet test StardewGenetics.Base/Tests/StardewGenetics.Base.Tests.csproj -c Release -p:IncludeLegacyReference=false --nologo -v minimal` → **383/383 通过**（既有 380 + X02 2 项 + X02-R1 新增 1 项 = 3 项；0 失败/0 跳过；Base Tests 构建 0 警告/0 错误）。
  - `dotnet build StardewGenetics.Core/StardewGenetics.Core.csproj -c Release --no-restore -t:Rebuild --nologo -v minimal` → **0 警告/0 错误**。
  - `dotnet build StardewGenetics.Host/StardewGenetics.Host.csproj -c Release -t:Rebuild -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false -p:GamePath="C:\storygames\8007\steamapps\common\Stardew Valley" --nologo -v minimal` → **0 警告/0 错误**。
  - `dotnet build StardewGenetics.Base/StardewGenetics.Base.csproj -c Release -t:Rebuild -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false -p:GamePath="C:\storygames\8007\steamapps\common\Stardew Valley" --nologo -v minimal` → **0 错误、2 个既有 SpaceCore MSB3277 警告**（System.Reflection.Metadata / System.Collections.Immutable 6.0 vs 8.0；未新增/未屏蔽/未升级依赖）。
  - `dotnet build StardewGenetics.sln -c Release -t:Rebuild -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false -p:GamePath="C:\storygames\8007\steamapps\common\Stardew Valley" --nologo -v minimal` → **0 错误、2 个既有 MSB3277 警告、0 个 C# 编译警告**。
  - `git diff --check` → 退出码 0（仅既有 LF/CRLF 行尾提示，无空白错误/冲突标记）；未运行打包脚本/未启动真实游戏或部署/未查询 GitHub Actions。
- **新增测试覆盖（Production `X02FounderPopulationTests` 14 项 = X02 10 + X02-R1 4；Base `X02FounderPopulationTests` 3 项 = X02 2 + X02-R1 1）**：
  1. `NamedPopulationsAreIsolatedPerSpeciesAndDefaultPathRemainsCompatible`：同物种多命名群体、同名称跨物种隔离、未指定走原 `InitialPopulation`/`InitialGenes` 默认路径、显式未知/大小写错误拒绝；
  2. `WeightedPoolSelectionUsesDeclaredWeightsAndSingleCandidateIsFixed`：受控 `Random` 权重边界（含 `int.MaxValue` 三类权重 long 总计）、单一候选零随机消耗；
  3. `AlleleDistributionProducesLegalPhasedPloidyAndUsesTemplateFallback`：三倍体逐副本分布抽取值/调用次数、未覆盖位点回退 `InitialGenes`、单一等位基因固定零随机、固定种子确定性、严格校验/结构完整；
  4. `AlleleDistributionConditionalPredicateUsesExactFilteredWeights`：谓词筛选后精确权重选择、单一匹配零随机、无匹配返回 null/`CreateTrackedFounder` 拒绝且无材料/家系写入；
  5. `ExplicitMissingPopulationFailsWithoutFallbackOrPartialWrite`：空白/未知群体在 `Select`/`Create`/`CreateFounder`/`CreateTrackedFounder` 明确失败、无副作用、合法命名群体生成记录与默认材料同身份指纹且无标签、存档编码不含群体名、恢复一致；
  6. `InvalidFounderPopulationConfigurationsAreRejectedAtomically`：24 类非法配置（重复/非法名称、双策略/无策略、空池/空分布/空等位基因、零负权重、未知/重复等位基因、未知/模板外位点、错误副本/位点键等）拒绝且不注册/可继续合法注册，注册深拷贝防外部修改；
  7. `ContentPacksAndThirdPartyRegistrationSupportNamedPopulationsWithoutPartialLoad`：第三方内容包序列化与原始 JSON 注册（无 Base）、两种策略选择、坏包与好包同载返回空 Core/错误 Owner/Stage/ResourceId 不部分注册；
  8. `PopulationConfigChangesOnlyAffectFutureInitializationAndFingerprints`：材料定义指纹不变、有效规则指纹随现有机制变化、繁殖/发育/性状规则不变、旧材料恢复与 Strict 校验/幂等重试保持、未来初始化用新配置、未配置基线固定；
  9. `HostInitializationPathValidatesPopulationAndCommitsThroughExistingTransaction`：`HostFounderCandidateSelection` 验证、`CoreTransactions` 既有 Host 候选/提交路径、未知群体 Prepare 拒绝无回执/修订/材料/家系副作用、合法群体提交/事件/复用；
  10. `HostOperationRequestCarriesOptionalPopulationWithoutChangingIdempotency`：`StartupApi` 转发可选 `FounderPopulation`、幂等复用、同 RequestId 不同群体冲突、默认 null 兼容、空白/非始祖操作 `InvalidRequest`；
  11. Base `OfficialContentConfiguresNamedFounderPopulationsWithBothStrategies`：官方 `1.3.0` 防风草两类策略/草莓四倍体/葡萄三倍体配置、固定种子确定性与合法结构/倍性/回退、无稀有 `Sx`/`Mu`、默认路径不变、跨物种名称/未知名称拒绝；
  12. Base `OfficialPopulationConfigChangesDoNotAffectExistingMaterialsOrBreeding`：仅改官方命名群体配置后材料定义指纹/繁殖规则不变、旧存档恢复/Strict 校验/幂等保持、快照不含群体名、仅未来初始化变化；
  13. X02-R1 `SingleAlleleDistributionFillsAllCopiesForDiploidAndPolyploid`：默认 `InitialGenes` 为 `AA` 等全默认等位基因，显式单一等位基因分布 `a` 在二倍体/三倍体/四倍体均填满全部副本为 `aa`/`aaa`/`aaaa`，未覆盖位点 `B` 仍回退 `InitialGenes` 副本，无条件与条件谓词路径均不消耗随机数且 Strict 校验/结构完整；
  14. X02-R1 `ConditionalEnumerationEnforcesCandidateLimitWhileUnconditionalSelectionBypassesEnumeration`：10 等位基因×3 倍性×2 位点组合空间 1,000,000 时无条件生成按副本直接抽取成功（不进入枚举路径），条件谓词在候选数量上限处先抛 `InvalidOperationException` 且未消耗随机；直接 `CreateTrackedFounder` 与 `CoreTransactions.Prepare` 均无材料/家系/修订/回执写入；
  15. X02-R1 `ConditionalWeightOverflowFailsWithoutPartialMaterialLineageOrTransactionWrites`：每等位基因 `int.MaxValue` 权重在无条件生成按单倍点总和 `2×int.MaxValue` 正常抽取，条件枚举跨位点权重乘积溢出时在生成候选前抛明确异常，直接调用与事务 Prepare 均零写入；
  16. X02-R1 `PopulationConfigChangePreservesTransactionCheckpointRecoveryAndIdempotentRetry`：`SaveBoundCheckpoint` 生成/恢复事务检查点跨越命名群体配置变化，旧材料身份/严格校验与新分组结果不变，旧事务同 ID 同指纹 Prepare 返回 `Reused` 不重放、不同指纹返回 `Conflict`，新事务按新配置提交并保持旧材料；Base X02-R1 `PopulationConfigChangeDoesNotReuseBreedingPredictionCacheEntry` 验证仅修改官方命名群体配置即改变 `EffectiveRuleFingerprint` 并使 `BreedingPredictionEngine.CacheKey` 从原键变为新键（同配置键稳定），不会命中旧繁殖预测缓存。
- **X02-R1 定向自审记录（2026-12-19）**：仅核查三项，不重新设计 X02、不进入 X03/B8；**未发现需要修改生产源码的缺陷，未修改 Core/Host/Base 生产源码或配置，仅补充回归测试与文档**。
  1. 单一等位基因填充：源码 `InitialMaterialFactory.cs` 无条件 `SelectAlleleDistribution` 与条件 `SelectEnumeratedDistribution` 均以 `Copies(alleles[0].Allele, species.InitialPloidy)` 填充全部副本，仅分支外未配置位点使用 `species.InitialGenes[locusId]`；新增测试 13 以默认 `AA`、显式单一 `a`、预期 `aa` 覆盖二/三/四倍体与未覆盖位点回退。
  2. 条件枚举上限/溢出/无部分写入：源码 `SelectEnumeratedDistribution` 在 `BuildAlleleSequences` 前按 `MaxConditionalDistributionCandidates=100000` 预检并抛 `conditional selection limit`，`BuildAlleleSequences`/`Visit` 使用 `CheckedWeight` 溢出即抛；`Select` 纯内存构建后返回，`CreateTrackedFounder` 仅在 `Select` 成功后写家系/材料，Host `CoreTransactions.Prepare` 候选失败不提交；`SelectAlleleDistribution` 仅 `predicate != null` 才进入枚举，新增测试 14/15 验证无条件（含超上限空间与超大权重总和）不进入枚举、超限/溢出无材料/家系/事务修订/回执写入。
  3. 旧材料/事务恢复/幂等/预测缓存：`DefinitionFingerprint` 排除 `FounderPopulations`，新增测试 16 覆盖 `SaveBoundCheckpoint` 检查点跨配置恢复、Strict 校验、同事务 ID 同/异指纹 `Reused`/`Conflict` 与新配置事务提交；Base 源码 `BreedingPredictionEngine.CacheKey` 包含 `catalog.EffectiveRuleFingerprint`，配置变化改变该指纹并改变缓存键，新增 Base 测试验证不错误复用旧预测缓存。既有 X02 测试 8/12 继续覆盖旧材料恢复/幂等与官方配置变化。
  - X02-R1 最终回归实测：Production **1099/1099**（0 失败/0 跳过）、Base **383/383**（0 失败/0 跳过）、Core Release Rebuild **0 警告/0 错误**、Host Release Rebuild **0 警告/0 错误**、Base Release Rebuild **0 错误/2 个既有 SpaceCore MSB3277 警告**、Solution Release Rebuild **0 错误/2 个既有 MSB3277 警告/0 个 C# 编译警告**、`git diff --check` 退出码 0（仅 LF/CRLF 行尾提示）。
- **未验证/限制**：真实游戏/SMAPI 加载、真实 Content Patcher 最终资产编辑/时序、真实 Host 背包扫描与 `SubmitOperation(RegisterInventoryFounder)` 实机事务/恢复、真实多人/分屏/客机（远端始祖登记仍仅默认群体）、真实 UI/渠道映射均未实机验证；不虚构实机或联机验收。未新增存档字段/始祖群身份标签/繁殖/家系/克隆/生命周期规则/多人权限；`RealRemoteWritesEnabled=false`、版本 `0.3.0-alpha`、Base 内容版本 `1.3.0` 保持；X03/B8–B10 未进入。

## X03 来源上下文与声明式渠道映射测试记录（2026-12-19，自动化验收候选；未进入 B8）

- **起点与环境**：分支 `feature/core-extraction-opencode`，基线 HEAD `4c296967a91f6b550c97f48f8ccd0f71f98e2d32`（X02/X02-R1 提交，工作区起始干净）；.NET SDK 8.0.428 / 测试运行时 .NET 6.0.5 / Windows 10.0.19044 X64；`GamePath=C:\storygames\8007\steamapps\common\Stardew Valley`（仅只读构建引用，`EnableModDeploy=false`/`EnableModZip=false`，未修改游戏目录/Mods/存档；`Stardew Valley.dll` 与 `Mods\SpaceCore\SpaceCore.dll` 存在）。
- **实际执行命令与结果（最终复测）**：
  - `dotnet test StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj -c Release -p:IncludeLegacyReference=false --nologo -v minimal` → **1104/1104 通过**（既有 1099 + `X03FounderSourceMappingTests` 5 项；0 失败/0 跳过；保留既有测试工程 warning：`PollinationTransactionTests` CS8604、`HarvestPhysicalMutationBatchTests` CS0219、`HostRecoveryJournalTests` CS8604，未新增/未屏蔽）。
  - `dotnet test StardewGenetics.Base/Tests/StardewGenetics.Base.Tests.csproj -c Release -p:IncludeLegacyReference=false --nologo -v minimal` → **389/389 通过**（既有 383 + `X03FounderSourceTests` 5 项 + `BaseHostApiContractTests.RequiredCapabilityBits` 新增 `FounderSources` 理论数据 1 项；0 失败/0 跳过；Base Tests 构建 0 警告/0 错误）。
  - `dotnet build StardewGenetics.Core/StardewGenetics.Core.csproj -c Release --no-restore -t:Rebuild --nologo -v minimal` → **0 警告/0 错误**。
  - `dotnet build StardewGenetics.Host/StardewGenetics.Host.csproj -c Release -t:Rebuild -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false -p:GamePath="C:\storygames\8007\steamapps\common\Stardew Valley" --nologo -v minimal` → **0 警告/0 错误**。
  - `dotnet build StardewGenetics.Base/StardewGenetics.Base.csproj -c Release -t:Rebuild -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false -p:GamePath="C:\storygames\8007\steamapps\common\Stardew Valley" --nologo -v minimal` → **0 错误、2 个既有 SpaceCore MSB3277 警告**（`System.Reflection.Metadata` / `System.Collections.Immutable` 6.0 vs 8.0；未新增/未屏蔽/未升级依赖）。
  - `dotnet build StardewGenetics.sln -c Release -t:Rebuild -p:IncludeLegacyReference=false -p:EnableModDeploy=false -p:EnableModZip=false -p:GamePath="C:\storygames\8007\steamapps\common\Stardew Valley" --nologo -v minimal` → **0 错误、2 个既有 MSB3277 警告、0 个 C# 编译警告**。
  - `git diff --check` → 退出码 0（仅既有 LF/CRLF 行尾提示，无空白错误/冲突标记）；未运行打包脚本/未启动真实游戏或部署/未查询 GitHub Actions。
- **新增测试覆盖（Production `X03FounderSourceMappingTests` 5 项；Base `X03FounderSourceTests` 5 项）**：
  1. `SourceResolutionHonorsPriorityExactGenericSpeciesAndDefaultPath`：精确匹配优先于通用、通用回退、自定义来源类型、未知/缺失来源走默认、无解析器默认、物种隔离与跨物种群体拒绝、显式 `FounderPopulation` 优先且非法显式值拒绝不回退/不调用解析器；
  2. `ResolverFailuresAndMalformedSourceInputsFailClosed`：标识规则（null/空格/空串/非法字符/超长/仅来源标识/自定义类型）、解析器失败/异常/空结果/非法状态组合/未知群体/非法来源上下文均明确失败；
  3. `StartupApiSourceContextIsValidatedIdempotentAndConfigurationIndependent`：`FounderSources` 能力与唯一解析器注册（未授权/重复拒绝）、来源字段转发与校验（空/空白/非法/仅 SourceId/非始祖操作 `InvalidRequest`）、同 RequestId 幂等复用与不同来源/显式群体语义 `host.request.conflict`、请求键不因解析结果变化改变；
  4. `RegistryWithoutBaseDefaultsAndValidatesResolverResults`：无 Base/无解析器默认路径、注册状态 `Unauthorized/InvalidOrDuplicate/Closed`、解析结果基本校验；
  5. `SourceTransactionsReuseReceiptAndFrozenCandidateAcrossMappingChanges`：默认/无来源显式事务指纹与 X02 公式逐字节兼容；映射从 `one` 变 `two` 后已提交事务同指纹 `Reused` 且不重放/不重选/不重生成、旧材料保持严格校验、新请求新事务使用新群体；准备后配置变化提交冻结候选仍用准备时群体；不同指纹 `Conflict`；失败 Prepare 无材料/家系/修订/回执部分写入；
  6. Base `SourceMappingsResolveExactThenGenericWithSpeciesIsolationAndCustomTypes`：精确优先通用回退、物种隔离、自定义来源类型、未映射默认、空白/非法标识 `Failed`；
  7. Base `DuplicateKeysAcrossPacksAndInvalidReferencesRejectWholeMappingSet`：同包重复、跨包冲突、未知物种、未知/跨物种群体、空/空白/非法来源字段均整组拒绝且 `Table=null`、无部分映射、诊断明确、提供器对来源请求 fail-closed；
  8. Base `MalformedContentPacksAreRejectedWithDiagnosticsAndNoPartialTable`：错误格式版本/键与 Owner 不一致/未知字段（包与条目）/缺失映射列表/空包/目录未冻结均拒绝并诊断；
  9. Base `ProviderValidatesAfterCatalogFreezeCachesAndRefreshesOnInvalidation`：目录未冻结不发布且不缓存、冻结后缓存读取、资产失效后重读重校验新映射生效、失效后非法映射整组不可信、加载异常 fail-closed 并记录诊断；
  10. Base `OfficialSourceAssetIsEmptyAndIndependentOfOfficialGeneticContent`：官方 `assets/founder_sources.json` 为空映射且校验通过、不改变 `EffectiveRuleFingerprint`、序列化往返/错误 Owner 拒绝、Host `FounderSources` 能力与 Base 唯一解析器注册。
- **定向自审记录（2026-12-19）**：核查高风险路径：① `HostOperationRequest` 来源校验在 `StartupApi`/`ModEntry`/标识规则一致拒绝空白与非法值，显式群体优先级不被来源覆盖；② 候选写入前完成既有回执检查与全部候选预解析，失败不产生任何材料/家系/库存/事务；③ 来源指纹不含运行时解析结果且默认/无来源显式公式保持不变，已提交回执与冻结候选跨配置变化不重生成；④ Base 校验在目录冻结后执行，同/跨包重复键、未知/跨物种引用、畸形字段整组拒绝不部分发布，目录未冻结/加载失败 fail-closed；⑤ 自审期间将物种/群体引用查找长度与标识规则解耦（仅对来源类型/标识使用 128 字符严格标识规则，物种/群体以冻结目录/群体定义精确存在性为准），避免误拒已注册的长物种 ID；未发现其他需修改生产源码的缺陷。自动化与 Release 构建结果如上；未实机验证不虚构验收。
- **未验证/限制**：真实 Stardew Valley/SMAPI 启动加载、真实 Content Patcher 最终资产编辑/失效时序、真实 Host 背包扫描与 `SubmitOperation(RegisterInventoryFounder)` 来源参数实机事务/恢复、真实多人/分屏/客机（远端始祖登记仍仅默认无来源）、真实 UI/渠道映射、实际商店/野外采集/NPC 赠礼/科研奖励识别或 B8 渠道玩法均未实现/未实机验证；不虚构实机或联机验收。未新增存档字段/材料/家系属性/来源标签/同步协议/权限变化；三项安全门禁 false、版本 `0.3.0-alpha`、Base 内容版本 `1.3.0` 与官方映射资产空集合保持；X03 自身提交/推送未执行（等待用户单独授权），B8–B10 未进入。

## X03-R1 定向自审记录（2026-12-19；未发现生产源码缺陷，仅补充测试与文档）

- **范围与基线**：延续 X03 未提交工作区，基线 HEAD 仍为 `4c296967a91f6b550c97f48f8ccd0f71f98e2d32`（X02 提交）；仅执行 R1-A 映射失败隔离与恢复、R1-B 事务冻结与配置变化、R1-C 打包完整性三项，不重新设计 X03、不进入 B8；Core 生产源码与公共 API 零改动，全部既有安全门禁/版本约束保持。自审结论：**未发现生产源码缺陷，无生产源码/配置/公共 API 改动**，仅补充 1 项生产回归测试与 1 项 Base 回归测试（含 Base 测试工程链接 Host 纯解析/指纹源码），并同步文档。
- **R1-A 源码与测试证据**：`FounderSourceContentProvider` 对目录未冻结/资产缺失/加载异常/非法配置返回不可信（`Resolve` → `Failed`），`HostFounderCandidateSelection.TryResolveInitializationPopulation` 在无来源时直接走默认路径、在合法显式 `FounderPopulation` 时直接返回显式群体（均不调用来源解析器），解析器异常由 `HostFounderSourceRegistry`/`TryResolveInitializationPopulation` 捕获为 `Failed` 且不部分写入；`ModEntry.OnFounderSourceAssetsInvalidated` 在映射资产失效时调用 `FounderSourceContentProvider.Invalidate`，下一次解析重读重校验并可恢复。新增 Base `FailedMappingsAndResolverFailuresIsolateDefaultExplicitPathsAndRecoverAfterInvalidation` 覆盖：非法第三方映射与未映射来源请求均失败且无部分映射；目录未冻结与资产加载失败 fail-closed 并记录诊断；解析器异常时默认/合法显式群体不受影响且不触达解析器、非法显式值仍拒绝；修正映射配置 + `Invalidate`（模拟资产失效）后来源映射恢复；加载失败后失效修正恢复；目录就绪后无需失效即可恢复。
- **R1-B 源码与测试证据**：`SmapiFounderBootstrap.RegisterMappedPlayerItems` 在任何候选写入前先检查既有 Core 回执（指纹匹配直接复用、不解析/不生成；不匹配拒绝）并完成全部候选预解析，解析结果仅作为临时内存状态传入既有 `FounderPopulation` 参数、`CoreTransactions` 与联合事务；联合恢复日志/检查点恢复使用已持久化的 `PreparedTransaction` 候选与指纹，不调用解析器；`StartupApi` 请求幂等键与 `ComputeFounderTransactionFingerprint` 不包含运行时解析结果，映射配置变化/资产失效不改变调用方语义，不同来源/显式群体语义冲突沿用既有契约。新增生产 `ResolverFailureKeepsDefaultExplicitAndFrozenTransactionStable` 覆盖：解析器异常下默认/合法显式群体不触达解析器、非法显式值仍拒绝、来源请求 `founder-source-resolution-failed`；未生成候选前解析失败零修订/零回执/零材料/零家系；准备后解析器异常提交冻结候选仍使用准备时群体且不重解析/不重抽，数量 3 与严格校验保持；已提交事务按原来源语义重试复用原回执、不重放、修订不变、数量守恒；不同来源语义指纹冲突不触碰解析器/候选/库存/回执。既有 X03 测试同时覆盖默认/无来源显式指纹公式兼容、新映射新请求使用新群体、冻结候选跨配置变化与失败 Prepare 零写入。
- **R1-C 打包完整性（实际执行）**：执行 `scripts/package-dev.ps1`，通过进程环境设置 `GamePath=C:\storygames\8007\steamapps\common\Stardew Valley`、`SpaceCorePath=<GamePath>\Mods\SpaceCore`（仅只读构建引用）；脚本输出 ModBuildConfig 选项 `EnableModDeploy=false`/`EnableModZip=false`，构建解决方案并生成 `out/StardewGenetics.Dev/` 与 `out/StardewGenetics.Dev-0.3.0-alpha.zip`，退出码 0，脚本内布局/白名单/ZIP 条目校验通过。核实 Base 源资产 `StardewGenetics.Base/assets/founder_sources.json`、Base Release 构建输出、`out/StardewGenetics.Dev/StardewGenetics.Base/assets/founder_sources.json` 与 ZIP 内 `StardewGenetics.Base/assets/founder_sources.json` 内容一致（源/构建/打包文件 SHA-256 均为 `4D4F7A57976756475F5500387F63C8FF7773B308A1DB78D0371FF7719694C356`，ZIP 条目文本一致；ZIP 共 29 项）；脚本列出的 Base 文件包含 `assets/founder_sources.json`。打包前后检查游戏 `Mods` 无 `StardewGenetics*` 目录创建/修改，未部署、未发布、未修改游戏目录/Mods/存档；`out/` 为 `.gitignore` 忽略目录。
- **最终回归实测（定向自审复测）**：
  - `dotnet test StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj -c Release -p:IncludeLegacyReference=false --nologo -v minimal` → **1105/1105 通过**（既有 1099 + X03 5 + X03-R1 1；0 失败/0 跳过；保留既有 `PollinationTransactionTests` CS8604、`HarvestPhysicalMutationBatchTests` CS0219、`HostRecoveryJournalTests` CS8604 测试工程 warning，未新增/未屏蔽）。
  - `dotnet test StardewGenetics.Base/Tests/StardewGenetics.Base.Tests.csproj -c Release -p:IncludeLegacyReference=false --nologo -v minimal` → **390/390 通过**（既有 383 + X03 5 + X03-R1 1 + `RequiredCapabilityBits` `FounderSources` 理论数据 1；0 失败/0 跳过；Base Tests 构建 0 警告/0 错误）。
  - Core Release Rebuild → **0 警告/0 错误**；Host Release Rebuild（`IncludeLegacyReference=false`、`EnableModDeploy=false`、`EnableModZip=false`、`GamePath=...`）→ **0 警告/0 错误**；Base Release Rebuild → **0 错误/2 个既有 SpaceCore MSB3277 警告**；Solution Release Rebuild → **0 错误/2 个既有 MSB3277 警告/0 个 C# 编译警告**；`scripts/package-dev.ps1` 隔离打包 → **退出码 0、布局校验通过**；`git diff --check` → 退出码 0（仅 LF/CRLF 行尾提示）。
- **未验证/限制**：真实 Stardew Valley/SMAPI 运行、真实 Content Patcher 最终资产加载/失效回调、真实 Host 背包扫描/事务恢复/多人/分屏/UI、实际渠道识别与 B8 玩法均未实机验证；不虚构实机或联机验收；未新增持久化/同步字段或权限变化；三项安全门禁 false、版本 `0.3.0-alpha`、Base 内容版本 `1.3.0` 保持；X03/X03-R1 变更均保留未提交工作区，等待用户 Git 写入授权，未进入 B8。

## B8.0-R 始祖初始化身份与事务幂等定向修复测试记录（2026-12-19，自动化验收候选；未进入 B8.1）

- **起点与环境**：物理仓库 `U:\StardewGenetics`，分支 `feature/core-extraction-opencode`，基线 HEAD `dfb7be03390335505c8fc9700b19b5be1aa87d81`（父提交 X03 `f0f7be9ac0abfec0b503b65ca3afaf52a7202b44`，祖父 X02 `4c296967a91f6b550c97f48f8ccd0f71f98e2d32`），上游 `origin/feature/core-extraction-opencode` 通过 `git ls-remote` 一致，起始 `git status --porcelain` 为空；.NET SDK 8.0.428 / 测试运行时 .NET 6.0.5；`GamePath=C:\storygames\8007\steamapps\common\Stardew Valley`、`SpaceCorePath=<GamePath>\Mods\SpaceCore`（仅只读构建引用，`EnableModDeploy=false`/`EnableModZip=false`，未修改游戏目录/Mods/存档）；三项门禁 false、版本 `0.3.0-alpha` 未改。
- **缺陷复现（先于修复的回归断言）**：通过生产 `HostFounderBootstrapPlanner`（从原 `SmapiFounderBootstrap` 公式与回执短路提取的等价生产适配器，测试工程不引用游戏程序集）驱动真实 `CoreTransactions`/`FounderInventoryPlan`/`InventoryScan`：槽位 0 以旧公式登记旧材料（旧回执存在）→ 经现有消耗事务终止为 `core.consumed`（旧回执/旧材料保留）→ 同槽位出现同物种、同物理指纹、同数量的新未绑定普通物品。临时恢复旧公式（忽略占用历史）运行 `B80FounderIdentityRegressionTests` 实测 **5/9 失败**：同槽新物品/存活移位/连续代次/来源群体/花色约束均在 `Generation Expected: 1 Actual: 0` 失败（`materialId`/`transactionId` 与历史相同；按旧 `existingReceipt` 分支即被标记 `Reused` 并跳过、不写绑定，后续 `PlantingPreparation` 因无有效绑定拒绝；连续代次用例在下一次消耗/候选准备处失败）；恢复修复实现后 9/9 通过。非模拟哈希碰撞；复现经实际槽位/物种/物理指纹/数量输入与真实历史记录链。
- **实际执行命令与结果（最终复测）**：
  - `dotnet test StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj -c Release -p:IncludeLegacyReference=false --nologo -v minimal` → **1114/1114 通过**（既有 1105 + `B80FounderIdentityRegressionTests` 9 项；0 失败/0 跳过；保留既有测试工程 warning：`PollinationTransactionTests` CS8604、`HarvestPhysicalMutationBatchTests` CS0219、`HostRecoveryJournalTests` CS8604，未新增/未屏蔽）。
  - `dotnet test StardewGenetics.Base/Tests/StardewGenetics.Base.Tests.csproj -c Release -p:IncludeLegacyReference=false --nologo -v minimal` → **390/390 通过**（0 失败/0 跳过；Base Tests 构建 0 警告/0 错误）。
  - Core Release Rebuild → **0 警告/0 错误**；Host Release Rebuild（`IncludeLegacyReference=false`、`EnableModDeploy=false`、`EnableModZip=false`）→ **0 警告/0 错误**；Base Release Rebuild（设置 `GamePath`/`SpaceCorePath`）→ **0 错误、2 个既有 SpaceCore MSB3277 警告**；Solution Release Rebuild → **0 错误、2 个既有 MSB3277 警告、0 个 C# 编译警告**。
  - `scripts/package-dev.ps1`（进程环境 `GamePath`/`SpaceCorePath`，隔离本地开发打包）→ **退出码 0、布局校验通过**（生成 `out/StardewGenetics.Dev/` 与 `out/StardewGenetics.Dev-0.3.0-alpha.zip`；未部署、未修改游戏 Mods/存档）。
  - `git diff --check` → 退出码 0（仅既有 LF/CRLF 行尾提示，无空白错误/冲突标记）。
- **新增生产回归（`B80FounderIdentityRegressionTests` 9 项，全部使用生产适配器/Core 事务/联合恢复组件）**：
  1. `NewItemAfterConsumedFounderInSameSlotGetsDistinctIdentityAndValidBinding`：旧公式/旧回执/旧材料基线、消耗后旧回执/基因型不变、检查点重载、同槽同属性新物品获得代次 1 新 `materialId`/`transactionId`/指纹且提交成功、新绑定解析/Strict 校验/种植准备通过、旧绑定解析为 `Inactive`；
  2. `AliveFounderMovedToAnotherSlotDoesNotBlockSameSlotNewItem`：旧材料存活移至槽 1、原槽新物品代次 1，两者并存且各自绑定/种植资格有效、旧基因型/旧回执不变、数量守恒；
  3. `ConsecutiveAndDifferentSlotInitializationsKeepDistinctDeterministicIdentities`：同槽连续代次 0/1/2 身份确定且互异、旧回执保留；不同槽、不同数量、不同物理指纹均代次 0 且与旧公式一致/互不冲突；
  4. `RepeatedSubmitReusesCommittedReceiptWithoutRecreatingMaterial`：已提交事务 `Commit` 与 `Prepare` 重放返回 `Reused`、不调用 apply、不增修订/回执/材料；异指纹 `Conflict`；已绑定物品 `DiscoverUnbound` 无候选；
  5. `FailedUncommittedAttemptRetryUsesSameIdentityAndGenotype`：未提交失败尝试无材料/回执/修订残留，重试同代次/同身份/同指纹/同候选 JSON/同基因型，提交后唯一回执/材料；
  6. `JointFaultRecoveryReusesFrozenCandidateWithoutRerollOrPartialCommit`：生产 `HostJointInventoryAdapter`+`HostJointRecoveryJournal`+`JointInventoryTransaction`：① 预提交库存写失败无部分写入/数量不变、回滚确认清日志、重试同身份/同冻结候选 JSON 后提交；② 物理绑定已应用但 Core 提交故障，恢复用冻结候选提交不重抽/不重复数量；③ Core 提交后日志完成中断，按持久化候选/检查点确认提交并清理日志，基因型/数量/修订保持唯一；
  7. `SourceAndExplicitPopulationPlanningKeepsCallerSemanticsAndOldEvidence`：X02 显式群体 `stable` 与 X03 来源解析 `alt` 的新材料代次 1 身份/指纹/基因型正确且旧回执保留；解析器异常/未知显式群体在任何写入前拒绝，零修订/零回执/零材料；
  8. `FlowerColorConstraintAppliesToNewMaterialAndFailsClosedWithoutPartialWrites`：同槽同物理指纹红色花色旧材料消耗后新物品代次 1 精确满足既定花色表型、旧材料/旧回执保留；不可匹配绿色花色在选择阶段失败且零修订/零回执/零材料；
  9. `InventoryWriteFailurePreservesQuantityAndRetryKeepsIdentity`：既有受管槽数量 2 + 待登记未绑定堆叠数量 3；生产联合适配器写失败不改变库存/不提交 Core/不部分创建，回滚后重试同身份/冻结候选提交，最终总数量 2+3=5、旧材料基因型不变、新绑定解析/Strict 校验通过。
- **定向自审与源码证据**：身份设计以既有持久化事实判定占用，非仅依赖 Core 修订/槽位/时间戳/运行时对象哈希：`Lifecycle.Find` 保留终态历史材料、`FindCarrier` 覆盖载体命名空间、`Store.Find` 覆盖全部历史回执；相同事务在无持久化结果时由确定性派生+固定随机种子得到相同代次/身份/基因型，不每次生成新 GUID；已持久化回执/材料绝不被删除或重写，绑定格式与旧检查点直接读取不变；未完成联合恢复不重跑规划器/解析器/随机；规划器在任何候选写入前完成全部群体/来源解析，保留既有联合守卫/补偿/恢复门禁/种植资格；`SmapiFounderBootstrap` 移除了将未绑定新物品误判为 `Reused` 的旧回执短路，`HostRemoteFieldService` 无来源默认入口复用同一规划器；未新增持久化字段/序列/`BatchKey`/公共 API/迁移/版本变更。`B8.1 已冻结决策仅记录于文档（未进入/未实现）`：不新增商店批次持久化、配置变更可改变同日后续批次；Host 选项 D 接管安全子集的标准金币种子购买至背包并保持原版经济；接管购买中未映射使用默认、非法配置/解析失败在扣费前 fail-closed；复杂交易/回调不接管；B8.2–B8.5 未进入。
- **未验证/限制**：测试工程不引用 Stardew Valley 程序集，真实 `Farmer` 背包/ColoredObject/Harmony Hook 与 SMAPI 实机扫描未直接运行；以生产规划器、真实 Core 事务/库存计划/种植准备与生产联合适配器/恢复日志/协调器验证等价生产链。真实游戏实机背包、存档保存/崩溃窗口、玩家 UI、多人/分屏、SMAPI/Harmony 启动加载均未验证；真实旧存档兼容性以旧公式/检查点/绑定/回执与生产恢复路径回归证明，未在真实存档副本上操作。变更保留未提交工作区等待验收，未 commit/push、未查询 GitHub Actions、未修改游戏目录/存档，未进入 B8.1–B8.5。

## B8.1 商店种子渠道测试记录（2026-12-19，自动化验收候选；未实机）

- **基线**：分支 `feature/core-extraction-opencode`，HEAD `c82907aa5a57b980c6817d73aaa5aca29e0624b5`（B8.0-R），`origin/feature/core-extraction-opencode` 一致，起始工作区干净（0 修改/未跟踪）。
- **自动化实测**：Production Tests **1132/1132**（既有 1114 + `B81ShopSeedChannelTests` 18；0 失败/0 跳过）；Base Tests **392/392**（既有 390 + `B81ShopSeedSourceTests` 2；0 失败/0 跳过）。Core Release Rebuild **0 警告/0 错误**；Host Release Rebuild（`IncludeLegacyReference=false`、`EnableModDeploy=false`、`EnableModZip=false`）**0 警告/0 错误**；Base Release Rebuild 与 Solution Release Rebuild **0 错误、2 个既有 SpaceCore MSB3277 警告、0 新增 C# 编译警告**；`scripts/package-dev.ps1`（设置 `GamePath`/`SpaceCorePath`，隔离本地开发打包）**退出码 0、布局校验通过**（`out/StardewGenetics.Dev/` 与 `out/StardewGenetics.Dev-0.3.0-alpha.zip`；未部署、未修改游戏 Mods/存档）；`git diff --check` 通过（仅既有行尾提示，无空白错误）。
- **新增生产回归 `B81ShopSeedChannelTests` 18 项**（均经生产 `HostShopSeedPurchasePlanner`、`HostFounderBootstrapPlanner`/X03 解析、`CoreTransactions`、`CoreSaveCodec`/`InventoryTransactionValidation`/`GeneticInventoryPlan`/`PhysicalInventoryGuard`、`HostJointInventoryAdapter`、`JointInventoryTransaction`、`HostJointRecoveryJournal`、`HostShopPurchaseEvidenceCodec`/`HostShopPurchaseRecovery`；测试工程不引用 Stardew Valley 程序集，物理金币/同步库存写入用生产 `HostSlotMutationBatch` 的等价测试适配器模拟，未以纯模拟替代规划器/事务/恢复链）：
  1. `SameDayShopSpeciesBatchIsDeterministicAcrossSlotsBatchesAndReload`：同批次键、跨槽/多次/批量（3 组×2 件=6 件）及 Core 检查点重载后基因型一致，独立材料/事务身份，已占用槽拒绝；
  2. `BatchKeyIsolatesDayShopAndSpeciesAndRedrawsAcrossDays`：日/店/物种/存档键隔离、跨日重新抽取出现不同基因型、非法 ShopId 规范化不裁剪/不折叠/不伪造精确来源；
  3. `SourceResolutionUsesExactGenericDefaultAndRejectsInvalidConfigBeforeCharge`：精确/通用/默认路径、非法配置/解析异常/非法群体在扣款前拒绝零 Core 修订/零回执/零槽变化；
  4. `PreviewIsZeroWriteAndRetryReusesFrozenCandidateWithoutReroll`：预览零写入、物理扣款失败补偿、回滚确认、重试同 MaterialId/TransactionId/指纹/候选 JSON/基因型；
  5. `RejectsBeforeChargeForBalanceStockEligibilityOverflowCursorInventoryAndTarget`：余额不足、库存 0/不足、CanBuyItem 失败、数量/价格溢出、持游标、满包/越界目标槽、目标槽占用、Host/资格关闭、空 ShopId、库存非法、负价、零数量全部零写入拒绝；
  6. `FiniteUnlimitedStockDiscountAndActualQuantityPreserveVanillaSemantics`：有限库存 5→2、同步键 `SeedShop/Global/offer-1` 前后态、3 组×2 件=6、折扣实价 80×3=240、金币 500→260；无限库存不改库存；`sets=1500` 按原版 999 上限夹取；每玩家同步键公式；
  7. `SameSlotAfterConsumptionGetsNextGenerationAndDistinctIdentity`：同槽消耗后重买获得下一空闲代次新 MaterialId/TransactionId，旧材料终态/旧回执不变，同批次基因型一致；
  8. `FlowerColorConstraintMatchesCandidateOrRejectsBranchBeforeCharge`：红色花色约束候选满足并写入 `OutputFlowerColor`/证据 RGB；不可满足蓝色约束返回 `shop-flower-color-unmatched` 并零扣款/零修订/零回执；
  9. `ConfigChangeAffectsLaterBatchWithoutChangingExistingMaterial`：同日切换映射群体影响后续批次，已有材料基因型/回执/数量不变；
  10. `ClassifierKeepsManagedUnsupportedAndRemoteBranchesOnExistingPaths`：普通映射种子接管；非遗传种子/映射收获物、回购、非零货币、只读、onPurchase、交易物、ActionsOnPurchase、存储商店、同步底层、配方、非主玩家/非活动菜单、非普通类型/大件/自定义菜单子类不接管；映射种子类别异常仍进入 fail-closed；
  11. `InvalidMappingAndColorFlagFailBeforeCharge`：非法类别/未知物品/颜色标志不一致在扣款前拒绝；
  12. `FaultInjectionKeepsMoneyStockInventoryAndCoreConserved`：分别注入金币、库存、物理槽写入、最终 Verify 失败，逆序补偿恢复金币/同步库存/空槽/零修订/零回执，回滚确认后重试同候选并成功；
  13. `CoreCommitFailureRecoversFrozenCandidateWithoutDoublePhysicalApply`：物理（金币/库存/槽）已应用、Core 提交故障 → `Recover()` 用冻结候选提交且物理只应用一次；
  14. `JournalCompletionInterruptionConfirmsCommittedColoredPurchaseWithoutReplay`：Core 已提交、日志 Complete 抛 `IOException`，重开日志/保存检查点 `TryConfirmJointCommit` 确认花色输出并清理日志，不重放；
  15. `ConsecutivePurchasesKeepDistinctIdentitiesAndBoundaryRecoveryUsesFirstUnpersistedEvidence`：同日志连续两笔独立购买身份/金币/库存守恒，按第一笔保存边界定位第二笔前态证据，`TryConfirmSavedBatchBoundary` 截断尾项保留历史并确认；不误用尾项证据；
  16. `DuplicateCommittedSubmissionDoesNotRepeatChargeAndIndependentPurchaseUsesFreshIdentity`：同一已提交事务重复回调/重放不增修订/回执/扣款/发货/抽取；旧回执下第二笔独立购买 Prepared/Committed 且身份不同；
  17. `RecoveryEvidenceRejectsTamperedMoneyStockAndPlan`：金币/同步库存前/后态匹配与错误金币/库存/缺失 reader 拒绝；篡改 MoneyAfter/TotalCost/SyncedStockAfter/FlowerColor/BatchKey 证据与缓存/原生始祖事件非商店载荷均拒绝；
  18. `MoneyAndStockRollbackFailureLeavesUnprovableStateForQuarantine`：Verify 失败且金币回滚失败导致库存回滚但金币处于后态，证据不再匹配前/后态，进入不可证明/隔离语义（零 Core 修订/无回执）。
- **新增 Base 回归 `B81ShopSeedSourceTests` 2 项**（真实 `FounderSourceContentPack`/`FounderSourceContentValidator`/`FounderSourceContentProvider`/`FounderSourceMappingTable` + 生产规划器）：
  1. `BaseShopMappingsUseExactGenericNormalizedGenericAndDefaultThroughProductionPlanner`：`SeedShop` 精确 `parsnip.heirloom`、有效未精确 `Joja` 回退通用 `parsnip.wild`、`" SeedShop "` 原始 Base 请求拒绝且经生产规划器规范化 null 后只走通用、无映射 Test.Strawberry 走默认初始群体；
  2. `InvalidBaseShopMappingFailsClosedBeforeAnyChargeOrPreparation`：重复键非法包整组不可信、`Resolve`/生产规划器 `founder-source-resolution-failed`、无 Prepared/MaterialId/TransactionId/Core 修订/回执。
- **既有回归**：既有 Production 1114 项与 Base 390 项全量保持通过，包含受管遗传材料商店转售/临时回购/夜间出货共享检查点链（`HostRecoveryJournalTests.ShopResalePurchaseAndOvernightShippingShareTheSameCheckpointChain`）、受管消费/食用/送礼/出货/机器/种植/恢复与远端写入门禁（`RealRemoteWritesEnabled=false`）；B8.1 仅在非受管分支接入，无删除/跳过既有测试、无新增 C# 编译警告。
- **自审/源码证据**：本地反编译 `ShopMenu.tryToPurchaseItem`/`HandleSynchedItemPurchase`、`SynchronizedShopStock.OnItemPurchased/UpdateLocalStockWithSyncedQuanitities`、`Item.CanBuyItem/IsInfiniteStock/GetSalableInstance`、`Object.maximumStackSize/actionWhenPurchased` 与 `ShopBuilder`/`ShopMenu.receiveLeftClick/receiveRightClick` 确认签名、价格/实际数量/股票/同步键/调用者清理行行为；唯一 Harmony 前缀与受管回购互斥；事件载荷恢复证据复用既有 `core.material.founder.registered`，无新增持久化字段/批次表/公共 API/能力位/版本/依赖，`0.3.0-alpha`、Base 内容 `1.3.0`、官方 `founder_sources.json` 空映射与三项门禁 false 保持。
- **未验证/限制（实机验收清单）**：真实 Stardew Valley/SMAPI/Harmony 运行时加载与补丁命中、真实 `ShopMenu` 左右键/Shift/Ctrl 批量与 UI 选中/滚动/反馈、`ColoredObject` 种子真实 `ItemRegistry.Create`/`modData`/背包堆叠与放大、真实 `Farmer.Money`/`SynchronizedShopStock` NetFields 持久化与保存崩溃窗口、真实 Content Patcher 最终资产加载/失效、多人/分屏/远端真实商店、第三方标准金币商店与复杂商店兼容、长期存档性能与 B8.4 官方群体/平衡未验证。测试使用生产规划器/Core/联合恢复组件与等价金币/库存槽模拟，不替代实机验收；变更保留未提交，未 commit/push、未查询 GitHub Actions、未修改游戏目录/存档，未进入 B8.2–B8.5。

## B8.1-R1 商店种子购买堆叠、原版库存等价与恢复门禁定向审查（2026-12-19，自动化验收候选；未实机；未进入 B8.2）

- **基线与范围**：分支 `feature/core-extraction-opencode`，基线 HEAD `7126bd4ea0ac31d6861c8c056d06abb7d8e5ae6b`（B8.1 已提交，上游一致），起始工作区干净；本轮保持未提交，不进入 B8.2。保留方案 D、原版价格/折扣/资格/库存、受管回购/转售路径、X03 映射与 fail-closed、复杂交易不接管、三项安全门禁 false、`0.3.0-alpha`、Base 内容 `1.3.0` 与空 `founder_sources.json`；未新增依赖/公共 API/存档字段/恢复日志 Entry 字段/批次持久化。
- **R1-A 兼容堆叠与多槽购买（P1）**：
  - **缺陷复现**：B8.1 只接管空槽目标，已绑定兼容遗传材料堆叠被 `SmapiBatchHook` 的受管堆叠阻断并在满包+兼容容量场景被 `CanBuyItem` 误拒；只检查空槽也无法处理容量拆分/剩余入槽与既有堆叠恢复。
  - **修复**：`HostShopSeedPurchaseRequest` 引入只读 `HostShopSeedInventorySlot` 槽位事实；Hook 以 `item.GetSalableInstance()` 商品副本、完整 A2 `HostStackContract.IsMergeCompatible`（忽略绑定键的稳定指纹）与 `SmapiBatchHook.VanillaCompatible`（临时绕开受管阻断的只读兼容检查）标记兼容堆叠，并在满包时以单件 `CanBuyItem` 放行资格预检（实际多槽容量由规划器严格核对）。规划器先按槽位顺序消耗兼容堆叠容量，剩余数量进入一个合法空槽；兼容容量不足时在扣款前拒绝 `shop-inventory-full`，不静默减少数量。兼容合并复用 Core `MaterialMergeService.Prepare`/`LifecycleService.MergeBatches`（`MergePolicy.SameGenotype`、混合家系身份），每次购买仍经 `CoreTransactions.Prepare` 冻结独立始祖身份与事务，合并输出/消耗与新购剩余材料均在同一候选生命周期和联合库存计划内完成；物理写入沿用 `SmapiPlayerInventoryPreparation`/`SmapiWritablePlayerSlots` 保留现有 Item 实例并原位更新数量/绑定或写入新空槽。
  - **恢复证据**：既有 `core.material.founder.registered` 事件内 `ShopPurchase` 证据追加可选 `Allocations`（每槽地址、合并标志、基线材料/数量、输出材料/数量、转入数量、顺序校验与互斥材料），仍不新增存档/日志字段；旧 B8.1 单槽 `Allocations=null` 证据保持可读。`HostShopPurchaseEvidenceCodec.MatchesIntent`/`HostJointRecoveryJournal.IsFounderInventoryOnly`/`TryConfirmRollback`/`TryConfirmSavedBatchBoundary`/`TryConfirmJointCommit` 覆盖多槽与既有堆叠修改及失败补偿。
- **R1-B 原版 `stockDictionary`/`HandleSynchedItemPurchase` 等价审计（P1）**：
  - 对照本地反编译 `ShopMenu.tryToPurchaseItem`/`HandleSynchedItemPurchase`/`receiveLeftClick`/`receiveRightClick` 与 `SynchronizedShopStock.OnItemPurchased`：正向扣减继续严格调用 `HandleSynchedItemPurchase`→`OnItemPurchased`，保持 `itemPriceAndStock.ContainsKey` 前件、`Stock != int.MaxValue` 且 `!item.IsInfiniteStock()` 有限分支、`ShopId/Global/SyncedKey` 与 `ShopId/UniqueMultiplayerID/SyncedKey` 同步键公式、缺失键首次写入、`ItemStockInformation.Stock` 原位扣减与 NetInt/NetFields 通知；反射仅用于只读核对和失败时精确恢复字典键存在性/值（缺失键移除，`NetDictionary` 原生 Remove/索引器通知），不建第二套堆叠/同步库存语义。`HasSpecialPurchaseAction` 排除 `isLostItem`/`(O)434` 等原版购买后丢弃/特殊处理分支；售罄行仍通过 `Exhausted` 返回值交给原版调用者清理（含右键 `Stock==0` 清理路径），`shop.hoveredItem=null` 与原版一致。未发现需改写的其它差异；新增缺失键/前后态/连续购买/售罄/失败回滚/玩家库存键/无限库存回归。
- **R1-C 加载恢复与保存边界核查（P1）**：
  - **缺陷复现**：旧 `OnSaveLoaded` 商店门禁把历史 `ShopPurchase.MoneyBefore/MoneyAfter` 与同步库存精确前后态当作未来余额/库存约束，正常保存后收入/支出或原版商店消费会误阻断；保存边界后的普通收入变化也会使 `CheckpointBeforeIntent` 首笔未持久化商店事务前态金币不再等于存档金币。`Uncertain` 旧分支同样依赖历史 `MoneyAfter`。
  - **修复**：`HostShopPurchaseRecovery.AllowsLoadRecovery` 纯门禁：`Clear`/`CheckpointMatches` 允许正常保存重载，不约束未来金币/同步库存；`CheckpointBeforeIntent` 仅在已证明日志边界存在且边界后全部未持久化商店条目状态为 `NotApplied`/`Applied`（非 `Unknown`）时允许进入既有通用库存/Core 边界对账；`Uncertain`/`InvalidEvidence`/未知边界/缺失状态/任何 `Unknown` 一律 fail-closed 保留日志与检查点。`HostJointRecoveryJournal.TryGetUnpersistedShopPurchaseStates` 提供边界后全部未持久化商店状态；`ModEntry.OnSaveLoaded` 在掉落省略投影之后应用该门禁（避免阻断可投影证明的旧存档），保留既有 `TryConfirmSavedBatchBoundary` 纯始祖/商店库存尾部对账（含多槽合并尾项）。历史证据前后态仍由 `HostShopPurchaseRecovery.Matches` 做取证/算术核对，但不再作为未来余额/库存约束。
- **R1-D 批次键与表型约束行为核查（P2）**：保留 `stardew.shop-batch.v1`/`stardew.shop-founder.v1` 规范批次键、无批次持久化与既有确定性随机；同日同店同物种同来源配置且相同有效表型（花色）约束的候选基因型一致；不同花色约束可命中不同基因型；跨日批次键不同并重新抽取但不保证基因型不同；未重构既有正确实现。
- **新增/增强生产回归**：`B81ShopSeedChannelTests` 18 → **30** 项（新增 12 项，另在既有 Core 提交失败/日志完成中断测试补加载门禁断言）：`CompatibleBoundStackPurchasePrefersCapacityThenRemainderAndConservesQuantity`、`FullBagAllowsOnlyCompatibleCapacityAndRejectsBeforeChargeWhenInsufficient`、`CompatibleMergesAcrossMultipleStacksWhenBagFull`、`IncompatibleRuntimeOrCoreStackIsNeverMergedAndHostStackContractMatchesA2Rules`、`MultiSlotFailureRollsBackExistingStackAndEvidenceRejectsTampering`、`ConsecutiveCompatiblePurchasesUseIndependentIdentities`、`MissingSyncedStockKeyFinitePurchaseRollbackAndConsecutiveSoldOut`、`PerPlayerStockKeyAndInfiniteStockBranchesMatchVanillaSyncSemantics`、`NormalSaveReloadAllowsLaterMoneyAndStockChanges`、`CheckpointBeforeIntentIgnoresLiveMoneyDriftAndTrimsMultiSlotMergeTail`、`UnknownShopTailAndInsufficientEvidenceRemainBlocked`、`SameDaySameEffectiveFlowerConstraintIsConsistentWhileColorConstraintsMayDiffer`。覆盖兼容合并优先容量/空槽更早仍优先堆叠、满包兼容容量、多槽容量合计、不足容量扣款前拒绝且不减量、运行时与遗传双重不兼容隔离、A2 兼容纯规则、多槽失败逆序补偿、证据篡改与新增槽尾部顺序、连续兼容合并独立身份、缺失同步键初始化/补偿移除、有限/无限与全局/玩家键、售罄标记、普通收入/支出夹杂、保存前异常退出尾项对账、`Unknown` 阻断、跨日不保证不同与花色约束一致性。
- **自动化实测**：Production Tests **1144/1144**（基线 1132 + 新增 12；0 失败/0 跳过）、Base Tests **392/392**（0 失败/0 跳过）；Core Release Rebuild **0 警告/0 错误**；Host Release Rebuild（`IncludeLegacyReference=false`、`EnableModDeploy=false`、`EnableModZip=false`）**0 警告/0 错误**；Base Release Rebuild 与 Solution Release Rebuild **0 错误、2 个既有 SpaceCore MSB3277 警告、0 新增 C# 编译警告**；`scripts/package-dev.ps1`（隔离本地开发打包）退出码 0、布局校验通过（`out/StardewGenetics.Dev` 与 `out/StardewGenetics.Dev-0.3.0-alpha.zip`；未部署、未修改游戏 Mods/存档）；`git diff --check` 通过（仅既有行尾提示）。测试工程不引用 Stardew Valley 程序集，物理物品/Hook/NetFields 仍以生产规划器/Core 事务/等价槽位与同步字典模拟验证；真实 SMAPI/Harmony/`Item.canStackWith`/`ColoredObject`/`SynchronizedShopStock.NetFields`/背包 UI/保存崩溃窗口与多人未实机验证，模拟通过不等同真实游戏运行验收。

## B8.2 野生种质自然采集渠道（2026-12-19，自动化验收候选；未实机；未进入 B8.3/B8.4）

- **基线与范围**：分支 `feature/core-extraction-opencode`，基线 HEAD `42d3a2db1829ffa8e28c78ef84714eb180d9f063`（B8.1-R1 已提交，上游一致），起始工作区干净；本轮保持未提交，不进入 B8.3/B8.4。保留 Core/Host 公共 API 软冻结、Base 官方内容 `1.3.0`/空 `founder_sources.json`、版本 `0.3.0-alpha`、三项安全门禁 false、`RealRemoteWritesEnabled=false`，无新依赖/存档字段/恢复日志 Entry 字段/独立批次持久化。
- **B8.2-A 原版调查证据**：本地 Stardew Valley 1.6.15.24356 反编译源码显示自然生成采集物在 `GameLocation.spawnObjects()`/`Farm` 初始生成/`FarmCave`/`Beach` 等以 `IsSpawnedObject=true` 普通 `Object` 写入 `location.objects` 瓦片键；`GameLocation.DayUpdate` 每 7 天清理重生与 `destroyOvernight` 移除；自然物无唯一持久实体 ID。拾取内联在 `GameLocation.checkAction` 的 `isSpawnedObject` 分支：`Utility.CreateDaySaveRandom(tile.X,tile.Y*777f)` + `GetHarvestSpawnedObjectQuality`（16 级品质 4，采集等级概率银/金）、`couldInventoryAcceptThisItem`、`OnHarvestedForage`（7 采集经验/建筑内 5 耕种经验）、`addItemToInventoryBool(value.getOne())`、`ItemsForaged++`、13 级 20% 额外 `getOne()`/7 经验、`objects.Remove(tile)`；原版移除不扣减 `numberOfSpawnedObjectsOnMap`。玩家种植野生种子成熟在 `Crop.newDay` 生成 `IsSpawnedObject/CanBeGrabbed` + `SpecialVariable=724519` 对象，栽培采集作物走 `Crop.harvest`，均与自然来源区分并排除。
- **B8.2-B/C 定向实现**：`HostWildForagePickup.cs`（Host internal 纯逻辑）实现：`HostWildForagePickupClassifier`（仅普通 Object/ColoredObject、自然生成、非玩家种植标记、非任务/大件/Crafting/interactive/错误、无绑定、单件、主机主玩家/永久地点/无其他交互、映射唯一非载体）；`HostWildForageIdentity`（`stardew.wild` 来源、地点合法标识精确否则 null 通用/默认、`stardew.wild-batch.v1`/`stardew.wild-founder.v1` 批次键与 `CalculationRandom` 域 `wild-founder`、物理/实体指纹绑定）；`HostWildForagePickupPlanner`（零写入规划、兼容堆叠容量优先+剩余空槽、Core `MergePolicy.SameGenotype`/`LifecycleService.MergeBatches`、同一始祖批次实际数量 1/最多 2、品质 0/1/2/4 与 ColoredObject 花色候选、复用 `HostFounderBootstrapPlanner` 代次与 X03 解析）；`HostWildForagePickupEvidenceCodec`（事件内嵌 `ForagePickup` 严格校验计划/算术/指纹/分配）；`HostWildForageEntityStateInspector`（`PresentOriginal/Absent/DifferentEntity/Unknown`）。`SmapiWildForagePickupHook.cs` 单一 `GameLocation.checkAction` Harmony 前缀，按原版品质/采集者随机与职业/经验/音效语义接管，物理先写/合并背包槽再精确移除自然实体并逆序补偿，失败 cancel/阻断；`SmapiPlayerInventoryPreparation`/`SmapiJointPlayerInventory` 新增可选输出物品工厂与品质传递，保留非遗传字段；`HostJointRecoveryJournal` 校验野生证据、接受有效野生 founder-only 条目、增带实体状态回调的 `TryConfirmRollback`/`TryConfirmSavedBatchBoundary` 重载，`AnalyzeJointHistory`/`ValidateCommittedWildForage` 在联合证明后逐笔验证最终确认；`SmapiJointCropHistory.TryConfirmCommitted` 传入真实实体回调；`ModEntry` 安装钩子并传入加载/回滚/保存回调（B8.2-R1 修复见下）。
- **新增测试（Production 25 + Base 2）**：`B82WildForageChannelTests` 25 项（含 B8.2-R1 3 项）：`ClassifierAcceptsOnlyPlainUnboundNaturalSpawnAndExcludesFarmedForageCrop`、`SourceResolutionUsesWildExactGenericInvalidLocationAndDefaultFallback`、`DeterministicRetryAndDifferentSourcePopulationProduceConsistentIdentityAndAllowedDifference`、`SinglePickupPreservesQualityAndCommitsOneFounderIdentity`、`VanillaGathererQuantityBonusCreatesOneBatchWithoutInflatingFounders`、`GathererQuantityCapsToActualCompatibleCapacityWithoutExtraFounder`、`FullBackpackWithCompatibleCapacityAcquiresThroughMergeAndCapacityInsufficiencyRejects`、`MultiSlotWriteMergesCompatibleCapacityThenAllocatesRemainderToEmptySlot`、`IncompatibleGeneticMaterialIsNeverMergedAndUsesLegalEmptySlotOrRejects`、`FlowerColorConstraintMatchesOrRejectsWildPickupAndRejectsColorMismatch`、`DuplicateInteractionAndRepeatedTransactionNeverDuplicateMaterialOrQuantity`、`SameSlotAfterConsumptionUsesNextGenerationAndDistinctIdentity`、`FailedJointTransactionRollsBackInReverseOrderAndRetryReusesFrozenCandidate`、`InventoryAndEntityWriteFailuresCompensateBeforeCoreAndBlockWhenUnprovable`、`SaveReloadAndInterruptedCheckpointRecoveryRequireProvenEntityState`、`RollbackAndBatchBoundaryFailClosedWhenNaturalEntityStateIsNotOriginal`、`EvidenceCodecRejectsTamperedPlanPayloadAndEntityFingerprint`、`EntityStateInspectorSeparatesBeforeAppliedAndAmbiguousStates`、`PreviewIsZeroWriteAndRejectsInvalidRequestColorAndUnsupportedItem`、`ConsecutiveWildPickupsKeepIndependentIdentitiesAndRecoveryHistory`、`CompatibleMergesAcrossMultipleStacksWhenBagFull`、`CoreCommitFailureAfterPhysicalApplyKeepsUnprovableStateBlocked`、`R1ACommittedConfirmationRequiresCombinedProofAndFutureRefreshRule`、`R1AInconsistentEntityInventoryAndUnfinishedRefreshStatesStayBlocked`、`R1CDifferentNaturalEntitiesUseIndependentDeterministicSampling`；`B82WildForageSourceTests` 2 项：`BaseWildMappingsUseExactGenericInvalidLocationDefaultAndOfficialEmptyFallback`、`InvalidBaseWildMappingFailsClosedBeforeAnyCoreWrite`（真实 Base `FounderSourceContentProvider`/映射表 + 生产规划器）。
- **B8.2-R1 专项验证**：**R1-A** 反编译核对 `GameLocation.checkAction` 分支/实体移除与 `HostJointRecoveryJournal` 所有确认路径；新增 `R1ACommittedConfirmationRequiresCombinedProofAndFutureRefreshRule` 验证 `Absent`/`DifferentEntity` 仅在 Core 候选+库存历史+检查点/日志边界+实体观察联合证明成立时有效、错误库存/Core 状态拒绝、`Unknown` 拒绝、缺实体回调 fail-closed、历史事务同日同指纹 `PresentOriginal` 保守阻断而跨自然日刷新按 `CreatedAt.Tick/10000` 与 `Game1.stats.DaysPlayed` 放行、`TryGetTransactionDay` 从既有 Core 材料创建时间推导且无新增字段；`R1AInconsistentEntityInventoryAndUnfinishedRefreshStatesStayBlocked` 验证原实体在但库存已写、原实体消失但库存未写、未持久化尾链实体状态异常时拒绝回滚/批量截断，并验证原实体+库存基线完整时才能回滚；`FailedJointTransactionRollsBackInReverseOrderAndRetryReusesFrozenCandidate` 增加未完成事务在 `Absent`/`DifferentEntity` 下不能误确认提交断言。**R1-B** 以本地反编译 `GameLocation.checkAction`（含交互优先级、`Utility.CreateDaySaveRandom`、`GetHarvestSpawnedObjectQuality`、`couldInventoryAcceptThisItem`、`OnHarvestedForage`、`addItemToInventoryBool`、`ItemsForaged++`、采集者额外判定、`objects.Remove`）与 `Farmer.addItemToInventory`/`OnItemReceived`/`ShowItemReceivedHudMessageIfNeeded`/`GetItemReceiveBehavior` 为证据逐项审计：修复接管路径 `ignoreItemConsumptionThisFrame=false` 重置、交互收紧（新增同格玩家、LewisBasement/AbandonedJojaMart、建筑属性半径、后置地图 Action/家具/座位/树/带作物耕地/灌木帐篷）、特殊领取行为排除（扩展 `HasSpecialReceiptBehavior` 测试覆盖全部 `OnItemReceived` 特殊 ID/标志）、提交后按原版顺序逐件补发接收/HUD/任务与经验/统计（基础件先于 `ItemsForaged`、额外件后于 `ItemsForaged` 且仅实际获得第二件加 7 经验、失败/重试/重复回调不提前发奖）、容量不足红字仅在本地满包且无 HUD 时提示；测试工程不引用游戏程序集，`OnItemReceived`/HUD 真实游戏反馈时序仍列未实机。已知收紧：未绑定同物品堆叠不自动吸收遗传绑定，无合法空槽/兼容遗传堆叠则 `wild-inventory-full` 拒绝（避免绕过/污染遗传身份），既有已绑定材料仅兼容合并或保持。**R1-C** 将自然实体稳定抽样域（源物品稳定指纹+地点唯一名+瓦片，配合既有绝对日/物种/物品/品质/输出指纹/来源语义）纳入 `stardew.wild-batch.v1`，`R1CDifferentNaturalEntitiesUseIndependentDeterministicSampling` 验证同一实体同输入重试一致、不同瓦片实体 BatchKey 不同且可变群体产生不同基因型、固定群体允许基因型相同、批次抽样不影响物理指纹/材料身份（坐标不进材料持久身份）、同次采集采集者额外产物（数量 2）共享同 BatchKey/候选与单始祖事件、`HostShopSeedBatch.ComputeBatchKey` 商店批次语义不变；失败重试不重抽由既有失败补偿测试断言 BatchKey/CandidateJson 一致覆盖；不使用对象引用/运行时哈希/系统时钟/`Game1.random`，不改始祖群/来源优先级/默认遗传策略，不新增野生种群演化/批次持久化。
- **回归范围**：全量 Production/Base 测试包含 A2 堆叠/拆分、B8.1 商店种子来源与购买、B8.1-R1 多槽/兼容堆叠/恢复门禁、B8.0-R 身份代次、X02/X03 来源/群体、普通采集物分类未映射保持原版、玩家种植野生种子标记排除。未修改既有测试预期。
- **自动化实测**：Production Tests **1169/1169**（基线 1144 + 25；0 失败/0 跳过）、Base Tests **394/394**（基线 392 + 2；0 失败/0 跳过）；Core Release Rebuild **0 警告/0 错误**；Host Release Rebuild **0 警告/0 错误**；Base Release Rebuild 与 Solution Release Rebuild **0 错误、既有 2 个 SpaceCore MSB3277 警告、0 C# 编译警告**；隔离 `scripts/package-dev.ps1` 打包布局校验通过（未部署/未改游戏目录与存档）；`git diff --check` 通过。
- **未验证/限制（实机验收清单）**：测试工程不引用 Stardew Valley 程序集；真实 `GameLocation.checkAction` Harmony 前缀命中与虚拟重写调用顺序、真实 `Object.getOne`/`ColoredObject`/`ItemRegistry`/`modData`/品质显示、真实背包 `maxItems`/堆叠/满包 HUD 与拾取反馈、采集等级/植物学家/采集者职业随机与经验/ItemsForaged、真实落盘保存读回与保存/崩溃窗口、Content Patcher `founder_sources.json` 最终资产加载/失效、多人/分屏/远端均**未实机验证**。暂缓渠道：矿洞/火山等生成关卡、事件/节日/Witch/任务物、浆果灌木摇取、杂草/野种、树/树苗、钓鱼、果树、真菌、垃圾桶、淘金等；不把模拟测试通过表述为真实游戏验收。

## B8.3 特殊订单奖励与确定性邮件附件渠道（2026-12-19，自动化验收候选；未实机；未进入 B8.4/B8.5）

- **基线与范围**：分支 `feature/core-extraction-opencode`，基线 HEAD `cdc52597a776163565d124efb5f4c055205cbfe5`（B8.2-R1 已提交，`origin/feature/core-extraction-opencode` 一致），起始工作区干净；本轮保持未提交，不进入 B8.4/B8.5。保持 Core 公共 API 软冻结与 Base 生产零改动、官方内容 `1.3.0`/空 `assets/founder_sources.json`、版本 `0.3.0-alpha`、三项安全门禁 false、`RealRemoteWritesEnabled=false`，无新依赖/存档字段/恢复日志 Entry 字段/独立批次持久化。
- **B8.3-A 原版调查证据（本地 Stardew Valley 1.6.15.24356 反编译源码）**：`SpecialOrder.Update` 在 `questState==Complete` 且 `unclaimedRewards.Remove(playerId)` 成功时执行 `QuestsCompleted++`、`questcomplete` 音效、`questsDirty`、按 `orderType==""&&!questKey.Contains("QiChallenge")&&!questKey.Contains("DesertFestival")` 增加 `specialOrderPrizeTickets`，随后遍历 `rewards` 调用 `Grant()`；`ObjectReward.Grant()` 创建 `new Object(itemKey,amount)` 后 `addItemByMenuIfNecessary`。`GameLocation.mailbox` 先将首个邮件（排除 `passedOut`/`Cooking`）加入 `mailReceived`、`mailbox.RemoveAt(0)`，加载 `DataLoader.Mail` 后以 `LetterViewerMenu(text,mailId)` 打开；菜单构造先 `Split("[#]")[0]`、替换 `@`/性别/自定义格式、`HandleActionCommand` 处理 `%action`，再 `HandleItemCommand` 处理 `%item`：`id` 关键字 `ToLower()` 比较，1 参数数量 1 且无随机，多参数调用 `Game1.random.Next(array2.Length)` 取 `num3 -= num3%2` 对应物品/数量，分词由 `ArgUtility.SplitBySpace` 仅按普通空格拆分。暂缓渠道：NPC 赠礼/口味（消耗玩家物品无种子奖励，冬日星/对话赠礼使用 `Game1.random.Choose`/`getGiftFromNPC`）、普通任务（`Data/Quests` 仅金钱与 `rewardDescription`，每 3 个日常任务 PrizeTicket 经 `addItemToInventoryBool` 无稳定种子奖励）、节日/事件（`AwardFestivalPrize`/沙漠节 Gil/赛马/学者/仙人掌/鱿鱼节/鳟鱼大赛等随机、`ItemGrabMenu`/标志位）、宝箱/随机战利品/晶洞/钓鱼宝藏、制作配方、种子制造机/转换机器（保持既有生命周期/转换契约）、PrizeTicketMenu/MasteryTrackerMenu、博物馆/冒险家公会 Gil/岛屿办事处/社区中心收集包奖励、全局 `addItemToInventory` 钩子。
- **B8.3-B/C 定向实现**：`HostSpecialOrderReward.cs`（Host internal：请求/只读槽位事实/分配与证据/证据 codec/`HostSpecialOrderRewardIdentity`/`HostSpecialOrderRewardPlanner`）与 `HostMailAttachment.cs`（邮件纯文本解析 `HostMailAttachmentTextParser`、请求/槽位/分配证据/codec/`HostMailAttachmentIdentity`/`HostMailAttachmentPlanner`）；`SmapiSpecialOrderRewardHook.cs`（`SpecialOrder.Update` 前缀，仅精确 `ObjectReward` + 普通映射种子，事务内移除领取标记，提交后补发统计/音效/奖券并返回继续原版清理，失败/阻断 30 ticks 节流保持未领取，R1-B 在阻断分支补执行 `donateMutex.Update`/释放并暂停该实例参与者清理/订单移除）、`SmapiMailAttachmentHook.cs`（`GameLocation.mailbox` 前缀，仅单 `%item id` 普通映射种子且邮箱首条唯一未读邮件，重复/已读以 `mail-state-unsupported` 阻断，事务内 `mailbox.RemoveAt(0)`+`mailReceived.Add`，提交后补调双参数 `Next(2)`、补发反馈、打开 `strippedText` 的 `LetterViewerMenu`）、`SmapiRewardReceiptFeedback.cs`（提交后逐槽 `OnItemReceived`/HUD 反馈，异常隔离，R1-D 合并反馈复用模板不再 `getOne()`）、`SmapiRewardOfferTemplate.cs`（R1-D 纯 `ParsedItemData` 普通种子视图/最大堆叠/兼容预览与运行时模板核对，规划失败/容量不足/节流不构造 `Object`）。规划器复用 `HostFounderBootstrapPlanner`、X03 映射（`stardew.quest`/`stardew.mail`，原始合法标识精确否则 null 通用/默认）、X02 群体、A2 `HostStackContract`/Core `MergePolicy.SameGenotype`/`LifecycleService.MergeBatches`、联合库存 `PhysicalInventoryGuard`/`GeneticInventoryPlan` 与 `HostJointTransactionExecutor`/`SmapiJointPlayerInventory`/`JointInventoryTransaction`；仅空槽初始化，已绑定兼容材料合并容量优先、剩余进一个空槽，不兼容已绑定堆叠/未绑定占用槽不覆盖不初始化，容量不足 `quest-inventory-full`/`mail-inventory-full` 扣前拒绝。批次键：特殊订单 `stardew.quest-batch.v1`/`stardew.quest-founder.v1` + saveId/orderKey/generationSeed/rewardIndex/species/item/quantity/itemFingerprint/source 语义（`quest-founder` 域，同实例跨日/重试一致、不同实例独立）；邮件 `stardew.mail-batch.v1`/`stardew.mail-founder.v1` + saveId/mailId/species/item/quantity/itemFingerprint/source 语义（`mail-founder` 域，R1-C 移除领取日；同存档/邮件 ID/附件内容跨日/重试/跨日实际领取一致，不同邮件/附件内容独立，未来重复投递由既有代次规则区分材料/事务身份）；`stardew.shop`/`stardew.wild` 批次语义未改。`HostJointRecoveryJournal` 扩展：`Load` 严格校验 `QuestReward`/`MailAttachment` 声明即使无效抛异常、新增 evidence 读取辅助、`IsFounderInventoryOnly` 接受特殊渠道、`MatchesSavedBatchBoundary`/`TryConfirmSavedBatchBoundary`/`TryConfirmRollback` 带前态回调重载、`AnalyzeJointHistory`/`ValidateCommittedSpecialChannels` 最终联合证明后逐笔调用 `VerifyCommittedClaim`（缺回调/无效载荷 fail-closed）；`SmapiJointCropHistory.TryConfirmCommitted` 与 `ModEntry` 安装/接入回调；`ModEntry.CloseSave` 清理会话节流/日志状态。
- **自审发现与修复**：① `HostMailAttachmentTextParser` 最初按所有 Unicode 空白分词，与原版 `ArgUtility.SplitBySpace` 仅按普通空格分词不一致（可能接管原版本不会识别为 `%item id` 的制表符/换行分隔指令）；已改为 `Split(' ', ..., StringSplitOptions.RemoveEmptyEntries)` 精确分词并补充制表符/换行/多空格回归断言。② 特殊订单奖励类型最初使用 `is ObjectReward` 会接管第三方子类并跳过其重写 `Grant()`；已收紧 `reward.GetType()==typeof(ObjectReward)`。③ 复核 `SpecialOrder.Update` 在提交后返回 `true` 不会二次发奖（领取标记已移除），邮件 `LetterViewerMenu` 对剥离 `%item` 后的文本仍执行原版格式化/动作/标记。**B8.3-R1 定向修复**：R1-A 收紧 `HostSpecialOrderRewardIdentity.MatchesBeforeClaim` 为原实例存在+完成+待领取、`HostMailAttachmentIdentity.MatchesBeforeClaim`/`VerifyBeforeClaim` 为邮箱唯一未读首条并新增 `CanClaim`，补充联合证明不因订单消失/替换、邮件消失/已读/跨日未完成而绕过、缺少回调/未知状态阻断测试；R1-B 核对 `SpecialOrder.Update` 全分支，保留返回 `false` 仅在目标映射种子订单实例上暂停整段 `Update`，阻断分支单独执行 `donateMutex.Update`/释放，明确并测试文档记录 `RemoveFromParticipants`/订单移除必须有意识暂停以防奖励丢失，其他订单/远端玩家 Update 不受影响；R1-C 邮件批次键移除 `absoluteDay`，改用同存档/邮件 ID/附件内容保守抽样并验证跨日实际领取/失败重试/未来重复投递代次身份不冲突、不同附件内容独立及特殊订单/商店/野生批次回归；R1-D 引入 `SmapiRewardOfferTemplate` 纯解析预览、仅规划 Prepared 后构造一次模板并复用新槽物理写入、回执反馈移除 `getOne()` 克隆，阻断重复/已读种子邮件退回原版，记录规划后事务失败一次模板 `NextBool`、两参数邮件 `NextBool`/`Next(2)` 顺序差异及提交后不可逆副作用无崩溃原子性等残差风险。
- **新增测试（Production 16 + Base 2）**：`B83SpecialAcquisitionChannelTests` 16 项：`QuestAndMailSourceResolutionUseExactGenericInvalidAndDefaultFallback`、`PlannersRejectNonGeneticUnsupportedAndHostDisabledRequestsBeforeWrites`、`MailTextParserAcceptsOnlySingleDeterministicIdAttachment`、`NewFounderPreservesExistingMaterialAndNeverInitializesUnboundSlots`、`RewardBatchSamplingIsDeterministicPerEventAndIndependentAcrossEvents`、`R1CMailSamplingIgnoresClaimDayRetryAndFutureRepeatRedeliveryKeepsIdentityDistinct`、`R1ARecoveryProofsRequireJointStateAndEligibilityAndAllowHistoricalFutureState`、`R1DMailStatePolicyRejectsDuplicateOrReadSeedMailBeforeClaim`、`QuestTransactionCommitsClaimAndInventoryTogetherAndRejectsDuplicateClaim`、`MailTransactionCommitsClaimAndInventoryTogetherAndRejectsDuplicateClaim`、`CompatibleStackingAndMultiSlotAllocationCoverQuantityConservation`、`TransactionFailuresCompensateInReverseWithoutOrphanCoreOrDuplicateReward`、`CoreCommitFailureAfterPhysicalApplyKeepsUnprovableStateBlocked`、`CommittedConfirmationRequiresClaimStateAndAllowsFutureRewardEvents`、`UnpersistedTailRollbackAndEvidenceTamperingStayFailClosed`、`ExistingShopAndWildSourceSemanticsRemainUnchanged`；`B83SpecialAcquisitionSourceTests` 2 项：`BaseQuestAndMailMappingsUseExactGenericInvalidIdentifierDefaultAndOfficialEmptyFallback`、`InvalidBaseQuestAndMailMappingsFailClosedBeforeAnyCoreWrite`。覆盖来源/回退/非法配置、非遗传/宿主禁用预拒绝、邮件文本解析边界（含大小写/数量/多空格/制表符换行/多指令/动作/未闭合/超参数）、新始祖只入空槽且不覆盖未绑定槽与满包拒绝、特殊订单/邮件确定性批次隔离、领取+库存同事务/重复领取拒绝、兼容合并/多槽/满包容量/不足拒绝、失败逆序补偿与重试复用冻结候选、Core 提交失败阻断、最终确认领取状态/future 重投递、未持久化尾项回滚与证据篡改/跨渠道混用拒绝、既有商店/野生来源语义不变；R1 新增覆盖订单消失但库存未写入、邮件消失/已读/跨日未完成、不同实例替换、回滚资格缺失、缺回调/无效证据/Unknown、历史未来状态、邮件同日/跨日/失败重试/跨日实际领取/不同邮件/不同附件内容/未来重复投递身份隔离、重复或已读种子邮件状态阻断与邮件失败逆序补偿；Base 真实 `FounderSourceContentProvider`/映射表与生产规划器联调精确/通用/非法标识/默认/官方空资产及非法配置零写入。
- **自动化实测**：Production Tests **1185/1185**（基线 1169 + 16；0 失败/0 跳过；测试项目编译仅保留既有 3 个非新增警告）、Base Tests **396/396**（基线 394 + 2；0 失败/0 跳过）；Core Release Rebuild **0 警告/0 错误**；Host Release Rebuild（`IncludeLegacyReference=false`、`EnableModDeploy=false`、`EnableModZip=false`）**0 警告/0 错误**；Base Release Rebuild 与 Solution Release Rebuild **0 错误、既有 2 个 SpaceCore MSB3277 警告、0 新增 C# 编译警告**；隔离 `scripts/package-dev.ps1` 布局校验通过（`out/StardewGenetics.Dev` 与 `out/StardewGenetics.Dev-0.3.0-alpha.zip`，未部署/未改游戏 Mods 或存档）；`git diff --check` 通过。测试工程不引用 Stardew Valley 程序集，Hook 以生产规划器/Core 事务/联合恢复组件与等价槽位/状态模拟验证。
- **B8.3-R1 验收结论**：R1-A/B/C/D 四项专项均完成自审与必要修复，无新增特殊渠道、公共 API/存档/恢复 Entry 字段或依赖变化；B8.3-R1 后全量 Production 1185/1185、Base 396/396、Core/Host/Base/Solution Release Rebuild 与隔离打包/布局/`git diff --check` 通过（详见下方自动化实测与 [REQUIREMENTS.md](REQUIREMENTS.md) B8.3）。
- **未验证/限制（实机验收清单）**：真实 Stardew Valley/SMAPI/Harmony 对 `SpecialOrder.Update`/`GameLocation.mailbox` 的前缀命中与调用顺序、真实 `ObjectReward.Grant`/`addItemByMenuIfNecessary`/`LetterViewerMenu`/邮箱/输入与 HUD/任务侧效应、真实 Item 模板构造的 `Game1.random`/`flipped` 副作用、特殊订单/HUD/统计/奖券音效等价、真实保存读回与保存/崩溃窗口、真实多人/分屏/客机同步、Content Patcher 最终资产加载/失效、官方内容实际种子奖励/附件（当前官方 `ObjectReward` 无种子项、官方邮件无种子附件，依赖第三方内容包）均**未实机验证**；已知收紧/残差：邮件打开时即入包而非点击图标/关闭时补发、满包或重复/已读种子邮件不显示溢出菜单且保留未读；特殊订单满包不提供溢出菜单/不部分领取、容量不足/阻断时暂缓该订单 `Update` 可能延迟原版参与者清理与订单移除（保留待领取资格）；规划阶段纯预览不消费随机，仅 Prepared 后构造一次模板并复用物理写入，规划后事务失败仍可能多消耗一次模板 `NextBool`；两参数邮件模板 `NextBool` 在提交前、`Next(2)` 在提交后，总调用数/最终随机状态与原版相同但模板 `flipped` 可能不同，未替换或回滚 `Game1.random`；提交后统计/音效/奖券/反馈为尽力而为、不具备崩溃原子性；不把模拟测试通过表述为真实游戏验收。

## B8.4 官方完整内容、平衡与来源映射测试及模拟记录（2026-12-19，自动化验收候选；未实机；未进入 B8.5）

- **基线与范围**：分支 `feature/core-extraction-opencode`，基线 HEAD `284fd8282f9d841c653c6a66cfbfa734830882f4`（B8.3-R1，`origin/feature/core-extraction-opencode` 一致，工作区起始干净；本轮保持未提交）。修改范围仅 `StardewGenetics.Base` 内容/配置/本地化/校验常量/测试与新增 `tools/GeneticsSim`（临时构建输出在 C: 临时目录，不进入正式包）；Core/Host 生产源码与公共契约零改动；保持 `0.3.0-alpha`、Base 内容 `1.3.0`、`founder_sources.json` `1.0.0`、三项安全门 false；未 commit/push、未查询 Actions、未改游戏目录/存档。
- **新增自动化测试（`StardewGenetics.Base/Tests/B84OfficialContentTests.cs`，8 项）**：
  - `OfficialCoverageIdentifiersBindingsAndLocalizationAreCompleteAndUnique`：`ValidateCatalog` 无缺失；60 物种（46+14）、3 schema、16 Base 效果、381 绑定均唯一且物种有效；14 野生植物物品 ID/仅 `item` 绑定/克隆繁殖/承载能力仅提取无可编辑角色；暂缓/排除原版物品不进入绑定；46 作物保有种子/植株/收获/物品/实验植株角色；中英 14 条新物种名非空且不同。
  - `GeneticStructuresDefaultAndNamedPopulationsAreValidAndSampleable`：逐物种校验位点数/倍性（野生 2、草莓 4、葡萄 3）/模板合法可育、默认 `InitialPopulation` 权重和 100 且含模板、每个条目基因型/倍性/等位基因合法、默认与 52 个命名群体经生产 Core 抽样（默认 24 seed/命名 16 seed）合法可育且基因键一致、52 命名群体结构与加权池成员校验、除 `strawberry.wild` 外全部命名群体被官方映射引用。
  - `RareAllelesStayRestrictedAndReachableThroughOfficialSourcesAndMutations`：默认群体不含 `Sx`/`Mu`；`strawberry.special` `Sweetness:Sx` 与 `grape.muscat` `Aroma:Mu` 频率在 0.5%–3%；其他命名群体不含；`Sw→Sx` 与 `Ar→Mu` 突变规则存在；真实 `Select` 抽样 ≤1200 次可抽到 `Sx`/`Mu`；防风草默认 `GrowthRate:A` 0.05–0.20、`Stability:S` 0.35–0.70。
  - `OfficialFounderSourceMappingsResolveExactGenericAndDefaultForSupportedChannels`：官方包 51 条映射经 `FounderSourceContentValidator` 可信且无诊断；全部仅 `stardew.shop`/`stardew.wild` 且引用存在物种/命名群体；精确/通用/默认/非法来源标识（空白 `" SeedShop "` Failed）与 Quest/Mail 回退默认；葡萄 Joja→efficiency、SeedShop→commercial、防风草 SeedShop→heirloom、夜市 Day1→wild；Traveler/Sandy/节日摊位/野生精确断言；对照本地 1.6.15 `Data/Shops`/`Data/Locations` 只读调查的原版售种与地面采集标识集合。
  - `PhenotypeBoundsAndBalanceTargetsReachReferenceCeilingsWithIntegerDayBoundaries`：全部官方性状/剂量数值落在效果契约 min/max 内；标准二倍体纯合 `*_major` 上限（growth/regrowth 1.45、yield 0.40、market 1.35、processing 0.25）与杂合基础档（1.12/0.10/1.10）、感官 0.60/0.90；草莓 4 拷贝最高 growth 2.0/yield 1.0/regrowth 1.50/market 1.35、Sx 互作 1.50；葡萄 3 拷贝 growth 1.75/yield 1.0/market 1.50/processing 0.35、Mu 互作 0.40；`GrowthPhaseProjection` 整数天（防风草 4 天、杨桃 9 天、草莓 5 天、每阶段 ≥1）；第三方自定义效果 321.5 与自定义物种在合并官方内容后不受官方平衡限制（注册 Host 效果契约后 `FreezeRules`）。
  - `OfficialSourceMappingsDriveProductionShopWildAndSpecialPlannersWithoutSemanticDrift`：真实 `FounderSourceContentProvider` + `HostShopSeedPurchasePlanner` 验证 SeedShop 防风草→heirloom、Joja 防风草→默认（无映射）、SeedShop/其他金币商店小麦→commercial、Joja 小麦/葡萄→efficiency、夜市 Day3 葡萄→muscat、蛋节草莓→special、Traveler 宝石甜莓/咖啡豆→rare、Sandy 杨桃→desert、Sandy 防风草→默认；每次规划 Prepared、Core store Revision=0/无回执/候选可恢复/无校验错误；真实 `HostWildForagePickupPlanner` 验证野萝卜/野葡萄/野生仙人掌果 Prepared 且群体正确、真菌 (O)420 仍 `wild-item-mapping-invalid` 拒绝；真实 `HostSpecialOrderRewardPlanner`/`HostMailAttachmentPlanner` 在官方无 quest/mail 映射时 Prepared、`Population=null`、Revision=0。
  - `ThirdPartyDefaultsCustomMappingsAndInvalidOfficialMappingsFailClosed`：合并官方内容 + 第三方包（默认群体物种与自定义命名群体/显式映射）后第三方默认遗传策略保留、自定义映射解析/自定义群体抽样正常；重复官方键、跨物种群体引用使整组不可信且 provider `Failed`。
  - `OfficialUseEvaluationAndSafetyBalanceSettingsRemainConsistent`：`EvaluationContentProvider` 规则集可信、评价引用的效果全部存在、官方品鉴感官效果合法、生产用途 6/加工规则 9/经济效果契约属性数校验；默认与 special 草莓评价均可评价且 special 分数不低于默认；`breeding.json` 费用 30/50/50/150、育苗 20/杂交 10、进度入口 5/8、空白载体配方与三项开关 false；默认技能乘数（0.75/0.75/0.8/1.25）与四档难度 None 回退；`genetics.json` 保持 `1.3.0`。
- **既有测试更新**：`B1OfficialContentTests`（新物种/性状/平衡/默认与命名群体/绑定规模）、`B63EngineeringBaseTests`/`B64EngineeringWorkbenchTests`（费用/载体默认值与技能校验）、`B71EvaluationContentAndServiceTests`/`B73ProcessingContentAndEvaluationTests`（评价/加工所依赖的物种/位点/效果数量与内容指纹）、`BaseOfficialContentTests`（加载/校验规模）、`GeneticsBrowserTests`（图鉴 60 物种/本地化）、`X02FounderPopulationTests`（官方群体/指纹/缓存）、`X03FounderSourceTests`（官方资产非空 51 条、解析/无 quest/mail/非法来源失败、不改变核心规则指纹；测试名改为 `OfficialSourceAssetCarriesValidatedChannelMappingsAndStaysIndependentOfGeneticContent`）。
- **模拟工具**：`tools/GeneticsSim/GeneticsSim.csproj`（`net8.0`，仅引用 `StardewGenetics.Core`，`IncludeLegacyReference=false`）与 `Program.cs`（约 956 行），无第三方依赖、不引用 Host/Base 程序集、未列入 `scripts/package-dev.ps1` 白名单；`founder` 模式对 60 默认群体 + 52 命名群体抽样（基础群体每种子 5000 样本、含 Sx/Mu/低比例稀有群体每种子 10000 样本，2 种子共 10,000/20,000 样本）统计等位基因频率、基因型分布、表型效果均值/分位、综合指数与分布区间；`breeding` 模式对 7 个代表物种（parsnip/strawberry/wheat/tulip/starfruit/ancient_fruit/grape）× 2 种子 × 策略（随机对照 100 个体 10 代、单目标 20% 选择、多目标 20% 选择、稳定性 20% 选择、5 个具命名群体物种的跨群体混合）使用生产 Core `SimulateReproduction` 与成熟突变 `Mutations.Apply`，另含防风草与野李克隆等价校验；`economy` 模式对 14 个具原版经济数据物种比较默认/命名/合成纯合精英的理论 28 天单季每格收益（不计肥料/职业/品质，单收作物按整数有效生长天数重播、多收作物种一次按整数再生天数收获；仅 `growth_speed` 为真实 Hook，其余为理论投影）。命令：`dotnet <artifacts>/bin/GeneticsSim/release/GeneticsSim.dll all --founder-samples 10000 --rare-samples 20000 --economy-samples 2000 --population 100 --generations 10 --out-dir <temp>`；种子 `20261219,20261220`，内容规则指纹 `sg-effective-v2:ad319cd3267eb222c8718af95194bb272b169ac89a24830df160d95132d6a6db`，报告输出至 `C:\Users\Administrator\AppData\Local\Temp\opencode\b84sim-final2`（非仓库/非正式包）。
- **创始人/默认群体模拟结果（`founder_simulation.json`，112 群体/约 1,140,000 样本）**：

| 群体类别 | 数量 | 平均综合指数 | p95 | 正常 0.98–1.08 | 略高 1.08–1.25 | 明显高 ≥1.25 | growth | yield | market |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 作物默认 | 46 | 1.0596 | 1.1674 | 71.5% | 24.7% | 3.8% | 1.0319 | +0.0317 | 1.0105 |
| 野生植物默认 | 14 | 1.0000* | 1.0000* | 100% | 0% | 0% | — | — | — |
| commercial | 13 | 1.0560 | 1.1918 | 74.9% | 21.4% | 3.7% | 1.0258 | +0.0282 | 1.0127 |
| efficiency | 12 | 1.1762 | 1.5067 | 35.0% | 43.6% | 21.4% | 1.0913 | +0.0962 | 1.0036 |
| desert | 4 | 1.1078 | 1.3547 | 49.9% | 41.4% | 8.7% | 1.0555 | +0.0482 | 1.0555 |
| rare | 2 | 1.0894 | 1.2520 | 60.3% | 33.9% | 5.8% | 1.0418 | +0.0214 | 1.0515 |
| special（草莓） | 1 | 1.2936 | 1.6349 | 20.1% | 20.8% | 59.1% | 1.0544 | +0.1955 | 1.1123 |
| muscat（葡萄） | 1 | 1.2031 | 1.6667 | 50.2% | 11.2% | 38.6% | 1.0000 | +0.1490 | 1.0995 |
| wild（仙人掌果/葡萄/防风草/草莓） | 4 | 1.0676 | 1.2155 | 75.7% | 16.7% | 7.5% | 1.0428 | +0.0616 | 1.0250 |
| heirloom（防风草） | 1 | 1.0437 | 1.0583 | 100% | 0% | 0% | 1.0900 | —（无 Yield 位点） | 1.0000 |
| 野生植物命名群体 | 14 | 1.0000* | 1.0000* | 100% | 0% | 0% | — | — | — |

  \* 野生植物无产量/市场价值位点，其产量/价值合成指数恒为 1.0，不代表感官/营养性状没有变化（见下）。所有群体低于 0.98 的样本占比均为 0%；正常/略高/明显高为各群体内部占比的等权均值；p95 为各群体 p95 的等权均值。作物默认综合指数最低为 fairy_rose 1.019、summer_spangle/tulip/blue_jazz 1.024、poppy/sunflower 1.028，最高为 tomato 1.079、cranberry 1.084、hops 1.088、eggplant 1.091、grape 1.148、strawberry 1.173；默认作物平均 productionIndex 1.0797、valueIndex 1.0421、regrowth 1.0416、processing +0.0358、nutrition/healing 1.0619/1.0595、stability 0.5658。commercial 与 efficiency 在 12 个共有作物上：growth 1.026 vs 1.091、yield +0.029 vs +0.096、regrowth 1.027 vs 1.096、processing +0.048 vs +0.055、market 1.014 vs 1.004、stability 0.579 vs 0.487、综合指数 1.057 vs 1.176（综合指数侧重生长期/产量，故 efficiency 更高但不代表全面更优）。14 个野生植物默认→命名群体平均性状：sweetness 0.386→0.359、aroma 0.380→0.449、acidity 0.360→0.363、spiciness 0.420→0.480、nutrition 1.063→1.054、healing 1.059→1.048、processing 0.035→0.048、drought 0.607→0.697、cold 0.421→0.541、stability 0.536→0.601。稀有等位基因仅在 `strawberry.special`（`Sweetness:Sx` 0.019425，20,000 样本）与 `grape.muscat`（`Aroma:Mu` 0.02085，20,000 样本）观测到，其余默认/命名群体均无。
- **育种模拟结果（`breeding_simulation.json`，66 组 = 7 物种 × 2 种子 × 4 策略 + 5 物种 × 2 种子跨群体）**：全部 10/10 代完成、繁殖失败 0；成熟突变（`stardew.maturity`）实际触发。下表为第 10 代两 seed 结果（“/”分隔；target 为各物种目标效果值，括号内为目标位点优良/稀有位点频率）：

| 物种（目标位点/效果） | 随机对照 g10 目标（等位基因） | 单目标 20% g10 目标（等位基因） | 多目标 20% g10 目标 / 生产指数 / 稳定（等位基因） | 稳定性 20% g10 目标 / 稳定（等位基因） | 跨命名群体 g10 目标（等位基因） |
| --- | --- | --- | --- | --- | --- |
| parsnip（GrowthRate/growth_speed） | 1.004 / 1.062（A .015/.205） | 1.450 / 1.450（A=1） | 1.450 / 1.450 / 1.000（A=1） | 1.450 / 1.000（A=1） | 1.018 / 1.103（A .075/.350） |
| wheat（Yield/yield_bonus） | 0.015 / 0.045（B .075/.175） | 0.400 / 0.400（B=1，生产 1.400） | 0.000 / 1.450 / 1.000（B 丢失，16 基因型） | 0.000 / 1.000（B 丢失） | 0.092 / 0.019（B .330/.095） |
| strawberry（Sweetness/sweetness） | 0.497 / 0.389（Sw .618/.483，Sx .0025） | 0.968 / 0.979（Sx .495/.533） | 0.800 / 5.952 / 1.000（Sw=1，value 2.680） | 0.800 / 1.000（Sw=1） | 0.515 / 0.398（Sx .0075/.0050） |
| tulip（Aroma/aroma） | 0.414 / 0.528（Ar .380/.495） | 0.900 / 0.900（Ar=1） | 0.900 / 1.000 / 1.000（Ar=1） | 0.900 / 1.000（Ar=1） | 无该策略 |
| starfruit（MarketValue/market） | 1.035 / 1.069（V .160/.265） | 1.350 / 1.350（V=1，value 1.407/1.355） | 1.350 / 2.030 / 1.000（V=1，value 1.890） | 1.000 / 1.000（V 丢失） | 1.052 / 1.054（V .215/.230） |
| ancient_fruit（RegrowthRate/regrowth） | 1.034 / 1.040（R .135/.150） | 1.450 / 1.450（R=1，生产 1.697/1.698） | 1.450 / 2.943、2.103 / 1.000（R=1；两 seed 生产指数 2.943/2.103，value 1.890/1.350） | 1.450 / 1.000（R=1，生产 1.725/1.580） | 无该策略 |
| grape（Aroma/aroma，三倍体） | 0.157 / 0.268（Mu .0032/.0171） | 0.993 / 0.993（Mu .916/.912） | 0.808 / 0.459（种子1 Mu .533；种子2 Ar .765） | 0.600 / 0.600（Ar=1，稳定 1.0） | 0.317 / 0.170（Ar .542/.286） |

  说明：随机对照仅靠重组/突变与遗传漂变，目标等位基因频率大多下降或维持低位（草莓/葡萄偶发自然突变产生少量 Sx/Mu 0.3%–1.7%）；20% 单目标截断选择在 10 代内将目标推到官方上限（防风草 1.45、小麦 +0.40、郁金香 0.90、杨桃 1.35、远古水果 1.45），草莓单目标因成熟突变 `Sw→Sx` 被选中而将 Sx 提至约 50%（目标 0.97–0.98），葡萄单目标将 Mu 提至约 91%（目标 0.993），体现“突变 + 选择”可达稀有位点。多目标/稳定性评分不含目标位点权重时会舍弃该位点收益（小麦多目标/稳定选择与杨桃稳定选择最终丢失 B/V 等位基因、目标回落到基线；同时生长/稳定/其他性状达到高值），说明目标导向与综合评分之间存在真实权衡。成熟突变事件累计：草莓随机/单目标 80–134、多目标 14/25、稳定 3/1、跨群体 88/75；葡萄随机 89/74、单目标 89/88、多目标 42/64、稳定 1/2、跨群体 83/70；小麦 7–19；防风草 0–10；郁金香 0–12；杨桃 0–18；远古水果 0（稳定性 1.0）。克隆校验：防风草（作物 `.clone`）与野李（野生 `.clone`）各 2 组（种子 20261219/20261221），每组尝试 20/形成 20/等价 20，等价率 1.0。（表内“/”表示两 seed 各自结果，所有数值以报告 JSON 为准。）
- **经济模拟结果（`economy_simulation.json`，14 物种，默认/命名每档 2,000 样本，2 种子）**：理论模型假设 28 天单季每格、无肥料/农耕职业/品质、每种植周期扣一次种子成本；单收作物按 Core 整数有效生长天数在 28 天内重播，多收作物种一次并按整数再生天数收获；仅 `growth_speed` 为真实 Hook，其余为表型投影。

| 物种 | 原版生长/再生天 | 原版净收益 | 默认净收益比（有效生长天） | 命名群体净收益比 | 合成纯合精英净收益比 |
| --- | --- | ---: | --- | --- | --- |
| parsnip | 4 / — | 175 | 1.026（4.00） | heirloom 1.000、wild 1.000 | 1.560 |
| potato | 6 / — | 284 | 1.112（5.72） | commercial 1.076、efficiency 1.236 | 1.926 |
| cauliflower | 12 / — | 270 | 1.082（11.82） | commercial 1.093、efficiency 1.183 | 3.231 |
| strawberry | 8 / 4 | 634.4 | 1.209（7.68） | wild 1.116、special 1.385 | 4.010（含 Sx 4.126） |
| wheat | 4 / — | 140 | 1.050（4.00） | commercial 1.027、efficiency 1.095 | 1.500 |
| tomato | 11 / 4 | 290 | 1.056（10.63） | commercial 1.028、efficiency 1.135 | 2.043 |
| blueberry | 13 / 4 | 564 | 1.117（12.76） | commercial 1.079（无 Joja 效率群体） | 2.553 |
| pumpkin | 13 / — | 540 | 1.082（12.81） | commercial 1.087、efficiency 1.169 | 3.082 |
| cranberry | 7 / 5 | 667.5 | 1.119（6.71） | commercial 1.077、efficiency 1.272 | 2.463 |
| grape | 10 / 3 | 530 | 1.162（9.63） | wild 1.105、commercial 1.197、efficiency 1.460、muscat 1.274 | 5.377（含 Mu 5.377） |
| starfruit | 13 / — | 1100 | 1.071（12.80） | desert 1.200 | 3.320 |
| ancient_fruit | 28 / 7 | 520 | 1.064（27.41） | 无命名映射 | 3.940 |
| hops | 11 / 1 | 420 | 1.062（10.64） | commercial 1.037、efficiency 1.122 | 1.679 |
| coffee_bean | 10 / 2 | 588 | 1.070（9.78） | rare 1.127 | 3.133 |

  汇总：默认净收益比均值 1.092（范围 1.026–1.209）；commercial 均值 1.078（n=9）、efficiency 1.209（n=8）、desert 1.200（starfruit）、rare 1.127（coffee_bean）、special 1.385、muscat 1.274、wild 均值 1.074（n=3：防风草 1.000、草莓 1.116、葡萄 1.105）、heirloom 1.000；合成纯合精英均值 2.844（1.500–5.377，n=14），含稀有等位基因精英均值 4.751（strawberry 4.126、grape 5.377）。模型仅计入生长/产量/市场/再生，加工/感官/营养/抗逆增益未货币化；精英值显著高于命名群体，提示若未来把全部表型接入真实收获与售价需重新实机平衡，当前仅作为理论投影记录。
- **自动化实测**：自动化实测：Base Tests **404/404**（既有 396 + `B84OfficialContentTests` 8 项；0 失败/0 跳过；构建 0 警告/0 错误）、Production Tests **1185/1185**（0 失败/0 跳过；测试项目仅保留既有 3 个非新增编译警告）、Core Release Rebuild 0 警告/0 错误、Host Release Rebuild 0 警告/0 错误、Base/Solution Release Rebuild 各 2 个既有 SpaceCore `MSB3277` 警告/0 错误、`scripts/package-dev.ps1` 隔离本地开发打包与布局校验通过（`out/StardewGenetics.Dev/` 与 `out/StardewGenetics.Dev-0.3.0-alpha.zip` 各 29 个文件；阶段目录 6,106,030 字节、ZIP 1,866,808 字节；`genetics.json`/`founder_sources.json`/`breeding.json`/`evaluation.json`/i18n 源-构建-打包-ZIP SHA-256 一致：`genetics.json` `C5D2F29D6DD70D553DA2C24F7589A6FB8F3F2BDB9B5FA4C158EA6E974A6A8251`、`founder_sources.json` `DBFA460704C82AC47EDDAA45E2E65A7B0B10E6B50C6286C1E137D4215A291D2B`、`breeding.json` `89FE8DB0A3381132B3F7D4E6AE1951308D4FF81038C3D20E0ABC3BDA2452DCE8`；无 `tools/GeneticsSim`/模拟报告/PDB/测试程序集）、`git diff --check` 通过；未部署、未修改游戏目录/存档。
- **未验证/限制（实机验收清单）**：自动化/模拟不等同实机验收。未验证：真实 Stardew Valley/SMAPI/Harmony/Content Patcher 最终资产加载与热失效、真实 `ShopMenu`/`GameLocation.checkAction`/`SpecialOrder.Update`/`GameLocation.mailbox` 前缀命中与交互、StardewUI 实际渲染/输入/分屏、真实背包/ColoredObject/存档读回/崩溃窗口/多人、长期多存档性能。未实现/延期：难度费用与 XP 乘数（缺既有配置/Host 上下文入口）；产量/再生/市场/加工/营养/治疗/感官/抗逆/光泽/重组实机效果（仅 Core 表型与既有评价/品鉴/B7.3-A 纯逻辑消费者，机器/实际经济未接线）；品质潜力遗传契约；NPC 偏好/礼物反应；B8.5 渠道（NPC 赠礼/普通任务/节日事件等）。官方数值上限/费用为 Base 内容默认值，不代表实机长期平衡已验收。


## B8.5 剩余渠道收敛、多人联机开发冻结与遗传效果兑现清单核查记录（2026-12-19，文档/规划；自动化验收候选；未实机）

- **基线与 Git 状态**：分支 `feature/core-extraction-opencode`，实际 HEAD `feefc9170ac6a8662ca2c7e9a32842afcb6f952f`（提交信息 `B8.4`；父提交 `284fd8282f9d841c653c6a66cfbfa734830882f4` B8.3-R1），上游 `origin/feature/core-extraction-opencode` 一致，起始工作区干净。B8.4 报告记录的起点 `284fd82...` 为 B8.3-R1 基线，不是 B8.4 完成提交；B8.4 交付时记录“保持未提交”，但当前仓库实际已有 B8.4 提交 `feefc91...`，本轮核实其 diff（Base 内容/配置/本地化/测试、Docs、`tools/GeneticsSim`；Core/Host 生产源码与公共契约零改动）后以该提交为 B8.5 基线继续，未重复提交/重写 B8.4。**实际内容核对**：`genetics.json` 60 物种/85 性状/11 剂量/152 繁殖规则/381 绑定/60 传承能力/60 发育规则/52 命名群体；`founder_sources.json` 51 条映射（`stardew.shop` 35 + `stardew.wild` 16，无 `stardew.quest`/`stardew.mail`）；版本 `1.3.0` / `1.0.0`，与 B8.4 报告一致。**本轮改动范围**：仅文档/README（无 Core/Host/Base 生产源码、测试、配置、资产、依赖、公共 API、存档或协议变更）；未执行 commit/push、未查询 GitHub Actions、未发布/部署、未修改游戏目录或存档；因 U: 仅约 0.04GB 可用空间，沿用 C: 仓库外临时副本 `b85root` 进行测试/构建/打包，未向 U: 写入大文件。
- **B8.5-A 调查方法（只读）**：使用本地 Stardew Valley 1.6.15.24356 反编译源码（`gamesrc`）与临时只读 Data 探针（`b85probe`，仅读取游戏安装 `Content`，不写游戏目录/存档），辅以已存在的 B8.4 Data 只读转储；核对入口方法、Data 资产与 46 官方作物种子/14 野生采集物品 ID。未新增 Hook、公共 API、渠道事务或官方映射；未改动 `assets/founder_sources.json` 或渠道规划器。逐渠道结论见 [REQUIREMENTS.md](REQUIREMENTS.md) B8.5-A；关键证据：`Data/SpecialOrders` 的 3 个 `Object` 奖励均为 CalicoEgg、18 个 `Mail` 奖励为邮件标记；`Data/mail` 对官方作物种子 0 命中；`Data/Quests` 66 条仅金钱/文本奖励（Demetrius 科研主题任务仅 550g/1000g），每 3 个每日任务给 PrizeTicket；`AwardFestivalPrize` 仅帽/渔具/PrizeTicket 等；`Data/Events/*`（91 地点/44 资产/231 事件）与 `Data/Festivals/*` 无种子 `addItem`；`Data/Bundles`/`Data/RandomBundles` 仅野种/大件/戒指等（无官方种子）；`Data/MuseumRewards` 含真实官方种子奖励（`(O)499` 远古种子×1 及配方、`(O)474`×9、`(O)479`×9、`(O)486`×1、`(O)490`×9），但经 `LibraryMuseum.OpenRewardMenu`/`ItemGrabMenu`/`OnRewardCollected` 领取并写 `mailReceived`/配方，需新 Hook 与领取状态事务，未实现、待批准；`Raccoon.getBundleReward`、`PrizeTicketMenu.getPrizeItem(0)`、`getRaccoonSeedForCurrentTimeOfYear` 及其随机掉落/容器/采集点调用点（FishingRod 金宝箱、RockGolem、GreenSlime、Bat/Haunted Skull、BreakableContainer、Pan、SeedSpot、MysteryBox、特殊订单 Qi Bean、MineShaft/VolcanoDungeon 等）存在真实官方种子场景，但随机/多产物/需新 Hook 与状态协调，按 B8.3 暂缓口径不实现；`DesertFestival_*`/`Raccoon`/`IslandTrade` 为 CalicoEgg/交易物商店，超出 B8.1 标准金币范围，保持原版；`FarmHouse.AddStarterGiftBox` 的 `(O)472`×15 为普通新档起始物品，保持既有默认行为；NPC 赠礼/冬日星（`Utility.getGiftFromNPC` 的 5 个自定义列表与默认/儿童列表均无官方种子）不适用。未为覆盖率虚构映射，原版 quest/mail 保留默认回退且不扩大接管。
- **B8.5-B 多人联机开发冻结核查**：首发唯一完整支持目标为单人游戏；多人联机/分屏暂不支持并已在根 README、Base/Host README、`Docs/Other/CHANGELOG.md`（未发布说明）与 `Docs/Other/INTRODUCTION.md` 明确，不宣称联机安全已验证。已同步 `AGENTS.md`、`Docs/REQUIREMENTS.md`、`Docs/ROADMAP.md`、`Docs/MULTIPLAYER.md`、`Docs/TESTING.md`、`Docs/ARCHITECTURE.md`、`Docs/BASE_DESIGN.md`、`Docs/PERSISTENCE.md`、`Docs/EXTENSIONS.md`、`StardewGenetics.Host/Docs/MODULES.md` 与各 README/公开说明的必要位置，保留既有历史实现与测试记录，不把冻结写成已实现或已验收。代码核查：`SmapiNetworkAdapter.RealRemoteWritesEnabled=false`；`assets/breeding.json` 与 `ProgressionConfig` 的 `RealExperienceSettlementEnabled=false`、`DailyPracticeSummaryEnabled=false` 保持不变；既有 Production 多人基础设施与安全回归测试（`HostNetworkSessionTests`、`HostRemote*TransactionTests`、`HostRemoteInventoryObservationTests` 等）全部保留且回归通过；未新增客机入口、网络消息、同步字段、远端事务、多人 UI、双机/分屏专项验收或测试；未删除/重构既有基础设施。本文件及 MULTIPLAYER 中历史“B10 多人/分屏验收”表述保留为历史记录，不再作为首发/B10 前置。
- **B8.5-C 遗传效果兑现清单核查**：以源码调用链逐项核对 `growth_speed`、`flower_color`、`yield_bonus`、`regrowth_speed`、`market_value_multiplier`、`processing_bonus`、营养/治疗、感官、抗逆、光泽、重组率、品质潜力及 NPC 偏好，区分真实游戏生效、纯逻辑消费者、仅内容定义、未实现与待实机验证；详细矩阵与首发必需三项（产量加成/再生速度/市场售价）的 B10 功能冻结前交付计划见 [REQUIREMENTS.md](REQUIREMENTS.md) B8.5-C 与 [ROADMAP.md](ROADMAP.md) B8.5。关键区分：仅 `growth_speed`/`flower_color` 具备当前 Host 真实游戏 Hook；`genetic_stability` 成熟突变稳定性门槛与 `recombination_tendency` 的 Core 内部 `ChromosomeSegregation` 重组互作逻辑已实际参与遗传/游戏流程（不得把 Core 内部重组与缺失游戏 Hook 混为一谈）；感官仅 B7.2 品鉴反馈/记录局部真实入口（实机未验证）；其余产量/再生/市场/加工/营养/治疗/抗逆/光泽为 Core 表型及 Base 评价/品鉴/B7.3-A 纯逻辑消费者（抗逆当前无 Host/Base 消费者），未接真实收获/售价/机器/食用/环境；品质潜力无遗传契约；NPC 偏好未实现；难度费用/XP 乘数保持延期；B7.3-B/C 继续暂缓；未删除或改写任何原需求/状态。本轮未实现三项首发必需效果，仅调查与规划；遗传规则/官方分布未变，未重复运行 `tools/GeneticsSim` 百万级模拟，B8.4 理论经济结果不作为真实游戏收益证据。
- **自动化实测（真实执行，C: 临时副本）**：
  - 基线及最终：`dotnet test StardewGenetics.Core/Tests/Production/StardewGenetics.Production.Tests.csproj -c Release -p:IncludeLegacyReference=false` → **1185/1185 通过**（0 失败、0 跳过；保留既有 3 个测试工程编译警告：`PollinationTransactionTests` CS8604、`HarvestPhysicalMutationBatchTests` CS0219、`HostRecoveryJournalTests` CS8604；`baseline-production.trx`）。
  - `dotnet test StardewGenetics.Base/Tests/StardewGenetics.Base.Tests.csproj -c Release -p:IncludeLegacyReference=false -p:GamePath="C:\storygames\8007\steamapps\common\Stardew Valley" -p:SpaceCorePath="C:\storygames\8007\steamapps\common\Stardew Valley\Mods\SpaceCore"` → **404/404 通过**（0 失败、0 跳过；`baseline-base.trx`）。
  - Release Rebuild（C: 临时副本，只读 `GamePath`/`SpaceCorePath`，`EnableModDeploy=false`、`EnableModZip=false`）：Core **0 警告/0 错误**；Host **0 警告/0 错误**；Base **2 个既有 SpaceCore MSB3277 警告/0 错误**（System.Reflection.Metadata/System.Collections.Immutable 6.0 vs 8.0，未新增/未屏蔽）；Solution **2 个既有 SpaceCore MSB3277 警告/0 错误**。
  - `scripts/package-dev.ps1`（C: 临时副本隔离运行，未部署/未写 U:）：构建、Host/Base/manifest/禁止文件/布局/ZIP 校验全部通过（`out/StardewGenetics.Dev/` 与 `out/StardewGenetics.Dev-0.3.0-alpha.zip`，29 个文件；本轮未改包内容，资产/程序集与 B8.4 基线一致）；`git diff --check` 通过（实际文档改动无空白错误）。
- **未验证/限制（实机验收清单）**：自动化/只读数据/源码调查不替代真实游戏验收。未验证：真实 Stardew Valley/SMAPI/Harmony/Content Patcher 最终资产加载与热失效、真实 `ShopMenu`/`GameLocation.checkAction`/`SpecialOrder.Update`/`GameLocation.mailbox` 前缀命中与交互、StardewUI Continued 渲染/输入/分屏、真实背包/ColoredObject/存档读回/崩溃窗口/长期性能、真实多人/分屏（首发不支持，未执行任何双机/分屏专项验收）。未实现/延期：B8.5-A 待批准的真实渠道缺口（博物馆奖励、浣熊收集包、PrizeTicket、随机掉落/容器/特殊货币商店等，均未新增 Hook/映射）；B8.5-C 首发必需三项（产量/再生/市场售价）与其他未兑现效果、品质潜力、NPC 偏好、难度费用/XP、B7.3-B/C 均未实现；`tools/GeneticsSim` 仅为理论投影。实机测试统一留至全量功能完成后的 B10/综合发布准备；本轮无实机测试，不进入 B9。

## B9.1—B9.3 品种身份、登记、管理与界面整合（2026-12-19，自动化验收候选；实机未验证；未提交）

- **基线与环境**：分支 `feature/core-extraction-opencode`，实际基线 HEAD `d314579d3dbfb7faf6c9412bdc2fd5c1dab6ea72`（B8.5 已提交并推送，父提交 `feefc91` B8.4），起始工作区干净；磁盘 C 盘可用空间充足、U 盘仓库盘空间不足（约 43 MB），采用已验证的 C 盘临时构建根隔离构建/测试，不清理用户文件、不修改仓库外内容/游戏目录/存档。
- **新增自动化测试（Base Tests 12 项）**：`B9VarietyIdentityTests` 3 项（规范键与 Core `Equivalent` 对相位/同源置换/倍性/染色体份数/稀疏副本/缺失位点/跨物种/类别/结构版本的一致性；实例 ID/家系/注释/规则指纹/本地化顺序无关与编解码重载稳定；损坏键拒绝）；`B9VarietyRegistryPersistenceTests` 4 项（登记/重复/同名不同基因型/改名/注销/名称安全规则与 ID 稳定；控制器往返/存档隔离/关闭清理/客机只读/写失败重试；损坏/未知版本/未知字段/重复属性/重复 ID/重复身份/超限及第三方物种缺失保留与详情不可用；克隆/有性/基因型变化动态重匹配且不自动登记）；`B9VarietyPresentationUiTests` 6 项（四档可见性/隐藏探测防护/品种详情不可用与市场价值声明/普通物品不变；图鉴品种页列表搜索物种筛选空状态与登记改名注销确认/只读反馈；材料详情登记面板与中英本地化/绑定完整性；育种预测结果品种名与受限难度不泄露/种质库列表详情；安全门禁/无生命周期 Hook/无奖励/边界/缓存失效接线/测试工程链接；登记可见性门禁在 Duplicate 前统一拒绝隐藏/未掌握/硬核，详情匹配材料与无材料统一降级）。
- **覆盖映射（第八节验收 1–12）**：1 等价身份稳定性→身份/重载/注册测试；2 跨物种/结构/倍性/非等价区分→身份测试；3 登记/重复/重命名/注销→登记与 UI 测试；4 无消耗/无额外奖励→源码边界门禁（无物品/金币/经验/事务写接口调用，注册仅自有存档数据，Core 记录不可变）；5 保存/重载/隔离→控制器测试；6 损坏记录/第三方缺失→编解码与缺失内容测试；7 基因型变化重匹配→克隆/有性/变异测试；8 可见性/防泄露→呈现/种质库/育种测试；9 UI 查询/筛选/搜索/空状态→页面测试；10 索引/缓存失效→索引/Revision/视图接线与源码断言；11 普通物品行为不变→Unbound 呈现测试与未修改原版/工具链 Hook；12 安全门禁/第三方边界→门禁源码/默认值断言及全量既有生产/注册/第三方边界回归。
- **定向自审与修复**：完成实现后核查身份只依赖完整基因型语义、无指纹碰撞/运行期哈希/实例 ID 依赖、不依赖表型/内容版本/本地化、存档与第三方缺失兼容、重复登记/缓存残留、可见性旁路、无额外遗传/物品/经济写入、无新增生命周期 Hook、未越界 B9.4/延期功能。发现并修复：① 未掌握/硬核重复登记运行期若直接返回已有记录会泄露已有品种名称——`VarietyRuntime.RegisterFromLookup` 仅在当前难度允许且基因型已掌握时返回记录，否则仅返回重复状态并使用不泄露名称的本地化反馈；② 材料详情登记入口应对合法自有目标开放——增加 `VarietyRuntime.IsRegistrationTarget` 并点击时二次检查当前拥有/合法检视；③ 缓存失效补充覆盖代码状态/评价规则/背包变化与品种变更同步清理。
- **实际执行结果**：Base Tests **416/416**（0 失败/0 跳过；既有 404 + 新增 12）；Production Tests **1185/1185**（0 失败/0 跳过；Core/Host 生产源码与测试未改）；Release 构建（Core/Host/Base/Solution，`IncludeLegacyReference=false`、`EnableModDeploy=false`、`EnableModZip=false`、`-t:Rebuild`，C 盘临时构建根）：Core 0 警告/0 错误、Host 0 警告/0 错误、Base 与 Solution 0 错误并仅保留既有 2 个 SpaceCore 1.28.4 BCL（System.Reflection.Metadata/System.Collections.Immutable）MSB3277 依赖冲突警告、无新增 C# 警告；`git diff --check` 通过（仅 LF/CRLF 提示）；未重复百万级遗传模拟（规则/分布未变）；无打包配置变更故未重复隔离打包；未执行多人/分屏专项实机验收、未部署、未查询 GitHub Actions、未 commit/push。
- **定向核查与最小修复（2026-12-19，保留原未提交改动）**：① **遗传信息可见性**：确认存在两处实际旁路并修复——(a) 未掌握完整基因型/硬核时尝试登记，原实现会先查 Duplicate 再降级反馈，Registered vs Duplicate 状态差异仍可探测隐藏品种身份；现 `VarietyRuntime.RegisterFromLookup` 在调用 `controller.Register` 前执行纯逻辑 `VarietyPresentation.RegistrationVisibilityFailure`，未掌握/当前难度禁止已掌握遗传信息时统一返回 `GenotypeNotVisible`（不读品种索引/不建记录/不改状态），中英新增 `variety.error.genotype-not-visible`；(b) 品种详情在未掌握/硬核时原实现仅在找到匹配材料时展示受限分组、找不到时返回不可用，存在可用性/分组差异探测；现 `VarietyPresentation.BuildDetail` 在完整基因型不满足 `MasteredGenetics && GenotypeKnown` 时，无论是否找到材料均统一返回与“无合法材料”相同的不可用概览。回归断言覆盖：未掌握 Normal、未掌握 Hard、硬核（无论是否掌握）登记均返回 `GenotypeNotVisible`，仅已掌握且难度允许时返回 null；硬核与未掌握 Normal 详情在有/无匹配材料时 Note/Sections 完全一致且不含品种名称/市场声明；运行期源码门禁在 `controller.Register(` 之前且在无品种索引查询下执行。② **性能**：悬停缓存命中路径 `CodexRuntime.BuildTooltipSuffix` 在 `tooltipCache.TryGet` 命中后直接返回（早于 `InspectEntity`/`ForMaterial`/`GenotypeSignature`/`VarietyGenotypeIdentity.TryCreate`），源码证据确认不重复生成规范基因型键；发现并最小修复正常游戏循环性能缺陷——`VarietyRuntime.OnCodexStateChanged` 与 `CodexRuntime.OnVarietyStateChanged` 互相设置 `pendingUiRefresh=true` 会形成每 tick `StateChanged` 乒乓循环，现两者仅分别清理详情缓存/悬停缓存，界面刷新由 `ModEntry` 同步处理器和既有 `StateChanged` 链路完成；新增源码回归断言禁止这两个方法设置 `pendingUiRefresh=true`。未进行压力测试（留 B10）。③ **文档范围**：明确 B9.4 仅负责遗传售价实际接入；长期采购、商业推广、事业档案、商业关系、专利授权等未确认首发功能统一延期且不作为 B9 完成阻塞项。**定向验证结果**：B9 定向测试 **13/13 通过**（0 失败/0 跳过）；Base Release 构建 0 错误、0 新增 C# 警告（仅保留既有 2 个 SpaceCore MSB3277 警告组）；`git diff --check` 通过；按本次要求未重跑全量测试、未提交/推送、未进入 B9.4。
- **未验证与门禁**：真实游戏内 StardewUI Continued 品种页/材料详情渲染、输入/文本输入/缩放/手柄、真实 `IGeneticsHostEntityInspection` 自有目标判断、真实 SMAPI 存档读回与保存崩溃窗口、长期大量品种/背包/种质库性能、真实第三方物种缺失/重装恢复、真实内容包/本地化显示、经济与玩法平衡均未实机验证，保留 B10/玩家预览/专项门禁；自动化通过不等同实机验收。已知限制：仅单人/主机完整支持，客机只读且无品种同步；品种详情完整信息需当前合法背包/种质库材料，否则显示不可用；旧 0.8.x 品种名收藏不迁移；B9.4 仅负责遗传售价实际接入且本轮未进入；长期采购、商业推广、事业档案、商业关系、专利授权、品种历史/采用/多贡献者/客机品种同步等未确认首发功能统一延期，不作为 B9 完成阻塞项。
