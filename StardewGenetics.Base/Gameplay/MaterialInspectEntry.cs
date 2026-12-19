using StardewGenetics.Host;

namespace StardewGenetics.Base;

/// <summary>遗传详情入口的只读判定结果。</summary>
internal sealed record MaterialInspectDecision(bool Allowed,HostMaterialLookupStatus? Status,string MessageKey)
{
    internal const string NoTargetMessageKey="codex.inspect.no-target";
    internal const string UnboundMessageKey="codex.inspect.unbound";
    internal const string InvalidMessageKey="codex.inspect.invalid";
    internal const string UnsupportedMessageKey="codex.inspect.unsupported";
    internal const string UnauthorizedMessageKey="codex.inspect.unauthorized";
    internal const string UnavailableMessageKey="codex.inspect.unavailable";
}

/// <summary>
/// F8 遗传详情入口的统一判定：仅接受 Host 权威实体查询解析成功的已绑定遗传材料。
/// 不把育种、种质库或工程操作资格当作检视资格，不创建绑定，也不因科研难度可见性限制而拒绝合法检视。
/// </summary>
internal static class MaterialInspectEntry
{
    /// <summary>Host 解析结果是否为可检视的已提交遗传材料。</summary>
    internal static bool IsInspectable(HostMaterialEntityLookup? lookup)=>
        GeneticEntityIdentity.Classify(lookup,null,lookup?.ObjectId).IsViewable;

    /// <summary>按 Host 只读查询状态生成统一的入口判定；只有 <see cref="HostMaterialLookupStatus.Available"/> 且已解析材料才允许打开详情。</summary>
    internal static MaterialInspectDecision Evaluate(HostMaterialEntityLookup? lookup)
    {
        var identity=GeneticEntityIdentity.Classify(lookup,null,lookup?.ObjectId);
        if(identity.IsViewable)
            return new(true,HostMaterialLookupStatus.Available,string.Empty);
        if(lookup==null)
            return new(false,null,MaterialInspectDecision.NoTargetMessageKey);
        string key=lookup.Status switch
        {
            HostMaterialLookupStatus.Unbound=>MaterialInspectDecision.UnboundMessageKey,
            HostMaterialLookupStatus.UnsupportedEntity=>MaterialInspectDecision.UnsupportedMessageKey,
            HostMaterialLookupStatus.Unauthorized=>MaterialInspectDecision.UnauthorizedMessageKey,
            HostMaterialLookupStatus.InvalidBinding or HostMaterialLookupStatus.ForeignSave or
                HostMaterialLookupStatus.MissingMaterial or HostMaterialLookupStatus.InactiveMaterial or
                HostMaterialLookupStatus.QuantityMismatch or HostMaterialLookupStatus.MappingMismatch=>
                MaterialInspectDecision.InvalidMessageKey,
            HostMaterialLookupStatus.Available=>MaterialInspectDecision.InvalidMessageKey,
            _=>MaterialInspectDecision.UnavailableMessageKey
        };
        return new(false,lookup.Status,key);
    }
}
