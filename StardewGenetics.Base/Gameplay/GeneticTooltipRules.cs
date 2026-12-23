using StardewGenetics.Host;

namespace StardewGenetics.Base;

/// <summary>遗传悬浮摘要的状态；用于区分无遗传信息、正常、受限、查询失败、渲染失败与输入未识别。</summary>
internal enum GeneticTooltipState
{
    /// <summary>无遗传信息或普通实体：不追加任何提示，保持原版/其他模组文本。</summary>
    Hidden,
    /// <summary>正常可用摘要。</summary>
    Available,
    /// <summary>摘要可用，但部分内容受科研难度可见性限制并已附带受限说明。</summary>
    Restricted,
    /// <summary>显式遗传实体但绑定无效/失联/失活/数量或映射不符。</summary>
    InvalidBinding,
    /// <summary>当前游戏状态/玩家角色限制（例如客机不可查看）。</summary>
    GameplayRestricted,
    /// <summary>实体类型不支持遗传摘要。</summary>
    UnsupportedEntity,
    /// <summary>Host 查询或解析失败/不可用。</summary>
    QueryFailed,
    /// <summary>摘要展示构建失败。</summary>
    RenderFailed,
    /// <summary>悬停目标的输入检测失败或不可识别。</summary>
    InputUnrecognized
}

/// <summary>悬浮摘要状态与最终后缀；状态仅用于内部诊断和验证，不向玩家泄露受限字段。</summary>
internal sealed record GeneticTooltipOutcome(GeneticTooltipState State,string? Suffix)
{
    internal bool HasSuffix=>!string.IsNullOrWhiteSpace(Suffix);
}

/// <summary>
/// 遗传悬浮摘要纯规则：自动悬停请求，普通/无显式遗传身份实体保持隐藏；
/// 显式遗传实体查询失败、绑定无效、玩法受限、渲染失败均给出明确但不泄露隐藏遗传信息的本地化提示。
/// </summary>
internal static class GeneticTooltipRules
{
    internal const string InvalidBindingKey="tooltip.status.invalid";
    internal const string UnavailableKey="tooltip.status.unavailable";
    internal const string UnsupportedKey="tooltip.status.unsupported";
    internal const string HostOnlyKey="tooltip.status.host-only";
    internal const string RenderFailedKey="tooltip.status.render-failed";
    internal const string CarrierKey="tooltip.status.carrier";

    /// <summary>启用摘要且存在显式遗传身份时才查询；不需要按住修饰键。</summary>
    internal static bool ShouldRequest(bool showTooltips,bool targetRecognized)=>
        showTooltips&&targetRecognized;

    /// <summary>保留原始悬停正文；多层绘制重载转发相同摘要时不重复追加。</summary>
    internal static string AppendSummary(string? body,string? suffix)
    {
        string original=body??string.Empty;
        if(string.IsNullOrWhiteSpace(suffix)||original.Contains(suffix,StringComparison.Ordinal))
            return original;
        return string.IsNullOrEmpty(original)?suffix:original+"\n"+suffix;
    }

    /// <summary>只有文本确属当前存活悬停物品的原版描述时，才允许无物品参数的绘制使用该物品。</summary>
    internal static bool MatchesDescription(string? body,string? description)
    {
        if(string.IsNullOrWhiteSpace(body)||string.IsNullOrWhiteSpace(description))return false;
        if(string.Equals(body.Trim(),description.Trim(),StringComparison.Ordinal))return true;
        // The game may wrap a description to the menu width. Ignore differences in
        // whitespace boundaries, but not words, punctuation, or additional unrelated text.
        return body.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries)
            .SequenceEqual(description.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries),StringComparer.Ordinal);
    }

    /// <summary>输入检测不可识别（例如探测异常）时返回输入未识别状态且不追加文本。</summary>
    internal static GeneticTooltipOutcome InputUnrecognized()=>
        new(GeneticTooltipState.InputUnrecognized,null);

    /// <summary>普通实体或未绑定且没有显式遗传信息的物品：不追加任何摘要。</summary>
    internal static GeneticTooltipOutcome Hidden()=>new(GeneticTooltipState.Hidden,null);

    /// <summary>按 Host 解析状态与共享身份给出未解析实体的摘要；普通工具/无关物品始终隐藏。</summary>
    internal static GeneticTooltipOutcome ForUnresolved(HostMaterialLookupStatus status,GeneticEntityIdentity identity,
        GeneticsBrowserText text)
    {
        if(!identity.IsRecognized)return Hidden();
        if(identity.IsCarrier)
            return new(GeneticTooltipState.GameplayRestricted,text.Text(CarrierKey));
        return status switch
        {
            HostMaterialLookupStatus.Unbound=>Hidden(),
            HostMaterialLookupStatus.InvalidBinding or HostMaterialLookupStatus.ForeignSave or
                HostMaterialLookupStatus.MissingMaterial or HostMaterialLookupStatus.InactiveMaterial or
                HostMaterialLookupStatus.QuantityMismatch or HostMaterialLookupStatus.MappingMismatch=>
                new(GeneticTooltipState.InvalidBinding,text.Text(InvalidBindingKey)),
            HostMaterialLookupStatus.Unauthorized=>
                new(GeneticTooltipState.GameplayRestricted,text.Text(HostOnlyKey)),
            HostMaterialLookupStatus.UnsupportedEntity=>
                new(GeneticTooltipState.UnsupportedEntity,text.Text(UnsupportedKey)),
            _=>new(GeneticTooltipState.QueryFailed,text.Text(UnavailableKey))
        };
    }

    /// <summary>已解析材料但构建不出摘要时明确报告渲染失败，避免与普通物品无提示混淆。</summary>
    internal static GeneticTooltipOutcome ForResolved(bool presentationAvailable,string? suffix,bool restricted,
        GeneticsBrowserText text)
    {
        if(!presentationAvailable||string.IsNullOrWhiteSpace(suffix))
            return new(GeneticTooltipState.RenderFailed,text.Text(RenderFailedKey));
        return new(restricted?GeneticTooltipState.Restricted:GeneticTooltipState.Available,suffix);
    }

    /// <summary>Host 查询异常或不可用时返回查询失败提示（仅对显式遗传实体调用）。</summary>
    internal static GeneticTooltipOutcome QueryFailed(GeneticsBrowserText text)=>
        new(GeneticTooltipState.QueryFailed,text.Text(UnavailableKey));

    /// <summary>摘要构建异常时返回渲染失败提示。</summary>
    internal static GeneticTooltipOutcome RenderFailed(GeneticsBrowserText text)=>
        new(GeneticTooltipState.RenderFailed,text.Text(RenderFailedKey));
}
