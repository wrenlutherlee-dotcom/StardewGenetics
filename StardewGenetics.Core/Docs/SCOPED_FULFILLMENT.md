# Scoped fulfillment / 兑现权限

Trusted hosts can use ScopedFulfillmentSession to prepare fulfillment of owner-scoped calculation IDs, with separate authorization and revocation. It namespaces transaction IDs and does not expose mutable candidate state to extensions. The owner argument must be authenticated by the host. The host still binds transaction fingerprints to complete requests, revalidates resources and uses joint inventory recovery. Not a public extension capability.

可信宿主可通过 ScopedFulfillmentSession 准备所有者隔离的计算兑现事务，支持独立授权和撤销，并隔离事务标识。不得向拓展暴露候选状态或允许其指定未经认证的 owner。宿主仍需绑定完整事务指纹、重新验证资源并使用联合库存恢复机制。本组件不是公开拓展能力。
