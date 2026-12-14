# Extension API (0.1.0-alpha)

IStardewGeneticsApi groups Genetics (validation, development, phenotype, equivalence), Registry (startup definitions), Operations (journaled engineering/reproduction and optional batch execution), Resources (materials, history, lineage, batch origins and owner extension data), Events (scoped subscriptions).

Startup: trusted host creates GeneticsCore, grants owner-scoped RegistrationSession, loads declarative content, registers code handlers, closes registration and freezes rules. Runtime registry is closed. Host creates GeneticsApiSession per save and issues ForOwner(owner) only after authenticating the caller. Close revokes save-scoped operations, resources and events; pure queries are not save-scoped.

Example for an already authorized extension:

```csharp
var errors = api.Genetics.Validate(record);
if (errors.Count == 0)
{
    var effects = api.Genetics.EvaluatePhenotype(record);
    var result = api.Operations.CalculateEngineering(
        "request-001", new OperationRequest(BasicOperations.Copy, new[] { record }));
    // Calculation is not delivery or inventory consumption.
}
```

Use unique request IDs per owner. Retrying the same ID and fingerprint reuses the journal result; changed requests conflict. Host supplies committed calculation service, committed resource reader, material authorization, operation/resource/event policies and optional batch capability. AuthoritativeMaterialAuthorization compares full tracked records and delegates ownership. ScopedFulfillmentSession is trusted host-only, not an extension API; host must revalidate actual resources and commit through recovery coordination. Never expose raw runtime or transaction candidates to untrusted callers.

Content packs use format 1 with owner, dependencies and supported declaration arrays. Loading validates a candidate registry before activation; no automatic SMAPI discovery or hot reload yet. Runtime revision must include code component versions as well as rule/content fingerprints. API and format remain Alpha.

# 拓展接口（0.1.0-alpha）

IStardewGeneticsApi 分为 Genetics（校验、发育、性状、等价）、Registry（启动注册）、Operations（日志化工程/生殖及可选批次操作）、Resources（材料、历史、家系、批次来源及所属拓展数据）、Events（受限订阅）。

启动时可信宿主创建 GeneticsCore，发放所有者隔离的 RegistrationSession，加载声明式内容、注册代码处理器、关闭注册并冻结规则。运行期注册接口关闭。宿主按存档创建 GeneticsApiSession，仅向已认证调用者发放 ForOwner(owner)。关闭会话撤销存档级操作、资源及事件能力；纯遗传查询不绑定存档。

调用示例见上方。遗传计算不等于产物交付或库存消耗。请求 ID 在所有者范围内唯一；相同指纹重试复用结果，修改请求产生冲突。

宿主提供已提交计算服务、已提交资源读取器、材料授权、操作/资源/事件策略及可选批次能力。AuthoritativeMaterialAuthorization 比较完整登记记录并委托所有权判定。ScopedFulfillmentSession 仅供可信宿主使用，不属于公开拓展接口；宿主必须重新验证真实资源并通过恢复协调机制提交。不得向不可信调用者暴露原始运行时或事务候选状态。

内容包采用 format 1，包含所有者、依赖及受支持的声明数组。加载先验证候选注册表再激活；尚未实现 SMAPI 自动发现或热加载。运行时修订号需包含代码组件版本及规则/内容指纹。API 与格式仍为 Alpha。
