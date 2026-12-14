# Authoritative material authorization / 权威材料授权

AuthoritativeMaterialAuthorization reads current committed lifecycle state, requires a tracked active/stored material with positive quantity, compares canonical full-record fingerprints and delegates ownership to the host. Use its Authorize method as the API material callback. Untracked, stale, altered and sold materials are denied. The host must serialize validation with calculation and revalidate on fulfillment; this does not authenticate parent instance IDs, reserve quantities or inspect physical inventory by itself.

权威材料验证器读取当前已提交生命周期状态，要求材料已登记、处于 active/stored 且数量为正，比较完整记录规范化指纹并由宿主判定所有权。可将 Authorize 作为 API 材料回调。拒绝未登记、过期、篡改及已出售材料。宿主须串行化验证和计算，并在兑现时再次验证；本组件不独立认证亲本实例 ID、预留数量或检查实际库存。
