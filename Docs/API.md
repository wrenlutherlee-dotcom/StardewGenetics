# 公共 API（Alpha）

IStardewGeneticsApi 包含五组能力：
- Genetics：IGeneticsQuery 提供材料校验、发育评估、性状计算、遗传等价；集合复制为只读视图，不公开可变组合根。
- Registry：IGeneticsRegistry 仅启动注册，所有者命名空间加点号前缀，core 保留。生殖及发育针对自有物种，突变、互作、性状针对自有结构；物种可引用共享结构，配方可引用已有操作。跨包修改须显式授权。
- Operations：IGeneticsOperations 日志化工程及生殖计算，可选批次能力。计算写日志，不等于纯预览、交付、扣料或提交授权。请求 ID 按所有者隔离，相同指纹重试复用结果，不同指纹冲突。
- Resources：IGeneticsResources 提供已登记材料快照、生命周期历史、家系节点、祖先及所有者扩展数据；祖先逐节点授权，任一拒绝则拒绝查询。引用标识符亦纳入权限策略。
- Events：按准确事件类型过滤，投递时检查授权。

## 会话
可信 Host 创建 GeneticsCore，认证所有者并分配不重叠命名空间，发放 RegistrationSession，加载声明式内容和受支持处理器，关闭注册并冻结规则。注册会话不是安全沙箱。运行期 Registry 关闭。每存档创建 GeneticsApiSession 及独立事件分发器，认证后发放 ForOwner(owner)，串行调用；替换存档重建会话。关闭撤销存档级操作、资源及订阅，纯遗传查询仍可用。

## 权威提交
Host 提供已提交计算服务、已提交资源读取器、材料授权、操作/资源/事件策略及可选批次能力。AuthoritativeMaterialAuthorization 比较完整登记记录并委托所有权判断。Host 核验真实资源、调用量及库存，使用可信事务计划。ScopedFulfillmentSession 仅可信宿主使用；不得公开任意解析器、事务回调、原始运行时或候选状态。运行时修订号包含代码组件版本及规则/内容指纹。

```csharp
var errors = api.Genetics.Validate(record);
if (errors.Count == 0)
{
    var effects = api.Genetics.EvaluatePhenotype(record);
    var result = api.Operations.CalculateEngineering(
        "request-001", new OperationRequest(BasicOperations.Copy, new[] { record }));
}
```

API 仍为 Alpha，不承诺稳定版本兼容。当前 `IGeneticsQuery` 仅提供 Validate、AssessDevelopment、EvaluatePhenotype、Equivalent；`IGeneticsResources` 提供材料历史与家系/祖先读取；`IGeneticsEvents` 提供订阅和投递时授权。当前没有独立的纯繁殖预测（不写计算日志、不消耗随机状态）及稳定性评价查询接口。旧版 `GeneticsService.Prediction` 被生产构建排除，不构成新 API 能力。预测、稳定性、版本协商、分页、引用脱敏、批次写入及结构化错误须按当前源码核验，不沿用原型状态。种质库和游戏库存不属于公共遗传资源查询本身。扩展见 EXTENSIONS.md，事件可靠性见 MULTIPLAYER.md，需求状态见 REQUIREMENTS.md。

## 扩展边界

冻结前核查 C31/C32/H51–H53：物种、繁殖、材料、纯预测、性状、家系、事件及宿主授权操作。纯预测不得写日志或消耗随机状态；日志化计算不能代替预览。未来机器、物种及 Base 玩法 API 按真实需求设计，不宣称已实现；运行期定义注册仍冻结。
