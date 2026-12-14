# API consolidation / API 收敛

The five existing API groups remain unchanged. Operations.ExecuteBatch delegates to an optional host-provided BatchTransactionSession, checks operation permission and then batch-specific authorization. Closing the API session also closes its batch capability. Hosts must dedicate the supplied batch session to that API session. Without it, batch execution is rejected. Existing calculation and resource sessions still bind a CoreSaveState instance; the host must refresh/recreate them after external transaction commits to avoid stale reads. This change does not yet solve live resource binding or game inventory integration.

保留五个既有 API 分组。Operations.ExecuteBatch 委托给宿主可选提供的 BatchTransactionSession，先检查操作权限，再检查批次专项授权。关闭 API 会话同时关闭批次能力，宿主须为该 API 会话独立提供批次会话。未提供时拒绝执行。现有计算与资源会话仍绑定 CoreSaveState 实例，外部事务提交后宿主必须刷新或重建会话以避免陈旧读取。本次尚未解决实时资源绑定或游戏库存集成。
