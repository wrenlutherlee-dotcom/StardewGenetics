# Committed resource reads / 权威资源读取

ResourceSession accepts a host state provider. CommittedResourceReader restores the latest committed snapshot per query and fails closed on invalid state or changed save. GeneticsApiSession accepts this provider optionally; fixed-state callers remain supported. Calculation journals still require separate transactional integration; do not replace their state with a transient read provider. Per-query full restoration is a correctness-first implementation, not a performance optimization.

ResourceSession 接受宿主状态提供器。CommittedResourceReader 每次查询恢复最新已提交快照，状态无效或存档变化时拒绝读取。GeneticsApiSession 可选接入该提供器，保留固定状态调用方式。计算日志仍需单独事务集成，不能简单替换为临时读取状态。每次完整恢复优先保证正确性，尚未进行性能优化。
