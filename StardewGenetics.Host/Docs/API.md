# Host API

Host 是 Core 的 Stardew Valley / SMAPI 宿主适配层。跨层公共契约见仓库级 [API](../../Docs/API.md)。

- **启动与注册**：加载受信任内容定义和宿主映射，创建 Core 运行时并冻结注册。
- **存档会话**：按存档身份创建、恢复和关闭独立 Core 会话，管理保存门禁及恢复证据。
- **材料绑定**：维护游戏 Item、Crop 与 Core 材料身份之间的版本化引用；遗传权威数据保存在 Core。
- **生命周期适配**：将原版种植、成熟、授粉、收获、再生、移除及库存变化转换为 Core 操作和宿主事务。
- **实体与库存**：观察物理容器、验证槽位和材料指纹、执行实体变更及补偿。
- **多人权威**：由主机验证玩家请求、材料所有权、实体状态及提交结果，再同步授权视图。

Host 可以调用原版游戏 API，但不得重新实现遗传计算、表达或遗传兼容规则。当前 `IGeneticsHostApi` 提供启动注册、只读 Query，以及 A3.6 最小客机只读授权视图入口：`GetAuthorizedInventoryView`（按 Core/Physical/View 修订返回所属玩家材料投影，未初始化/过期/无效返回 null）、`RequestAuthorizedInventoryViewRefresh`（请求下一次有界只读刷新）与 `AuthorizedInventoryViewChanged`（视图变化/清空通知）；这些入口不授予任何游戏写入或事务授权，不提供运行期实体/效果/容器/机器写入或扩展数据写入 API。Host 启动及基础普通作物/自然授粉路径不依赖 Base；内容发现目前只读取自有 SMAPI 内容包的 `genetics.json`，尚未接入 Content Patcher 最终资产映射。实体写入前必须验证会话、权限、精确实体引用、物理库存及事务意图。未绑定、损坏、跨存档或无法完整观察的实体不得被当作空槽或自动重建身份。未支持或证据不完整的入口必须安全拒绝。

接口签名与能力以当前源码为准。事务、保存恢复和联机约束见 [PERSISTENCE](../../Docs/PERSISTENCE.md) 与 [MULTIPLAYER](../../Docs/MULTIPLAYER.md)。

## 扩展边界

未来实体、效果、容器、机器及扩展存档接口复用权威事务，不开放任意实体写入。当前公开 IGeneticsHostApi 的启动注册、只读查询及只读授权视图/刷新通知不等于完整写入 API。扩展见 [EXTENSIONS](../../Docs/EXTENSIONS.md)。
