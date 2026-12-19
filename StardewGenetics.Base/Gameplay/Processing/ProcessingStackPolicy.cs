namespace StardewGenetics.Base;

/// <summary>
/// B7.3-A 加工产品堆叠等价与可用性纯逻辑策略：
/// 堆叠判定不得仅依赖哈希相等，必须同时校验原版堆叠条件、数据合法/版本兼容、同存档、
/// ProductKind、ProcessedPhenotype 与 EconomicEffects 的规范化内容完全一致。
/// 来源摘要（SourceItemId/SourceSpeciesId/MachineId/RuleId/RuleRevision）不参与等价性，
/// 但其差异保留在完整性指纹中；来源摘要仅为摘要，不构成整堆产品完整来源证明。
/// </summary>
internal static class ProcessingStackPolicy
{
    /// <summary>判断两份合法产品行为内容是否完全等价；忽略来源摘要、规则版本、存档标识与完整性指纹。</summary>
    internal static bool AreContentEquivalent(ProcessedProductData? left,ProcessedProductData? right)
    {
        if(left==null||right==null)return false;
        if(left.StackFingerprintVersion!=right.StackFingerprintVersion)return false;
        if(!string.Equals(left.ProductKind,right.ProductKind,StringComparison.Ordinal))return false;
        if(!PhenotypeEquivalent(left.ProcessedPhenotype,right.ProcessedPhenotype))return false;
        if(!EconomicEquivalent(left.EconomicEffects,right.EconomicEffects))return false;
        return true;
    }

    private static bool PhenotypeEquivalent(IReadOnlyList<ProcessingPhenotypeEntry>? left,
        IReadOnlyList<ProcessingPhenotypeEntry>? right)
    {
        if(left==null||right==null)return left==right;
        if(left.Count!=right.Count)return false;
        var orderedLeft=left.OrderBy(item=>item.EffectId,StringComparer.Ordinal).ToArray();
        var orderedRight=right.OrderBy(item=>item.EffectId,StringComparer.Ordinal).ToArray();
        for(int index=0;index<orderedLeft.Length;index++)
        {
            var a=orderedLeft[index];
            var b=orderedRight[index];
            if(!string.Equals(a.EffectId,b.EffectId,StringComparison.Ordinal))return false;
            if(a.Entry.Presence!=b.Entry.Presence)return false;
            if(a.Entry.Presence==PhenotypePresence.PresentNumeric)
            {
                if(a.Entry.NumericValue!=b.Entry.NumericValue)return false;
                if(a.Entry.DiscreteValues.Count!=0||b.Entry.DiscreteValues.Count!=0)return false;
            }
            else if(a.Entry.Presence==PhenotypePresence.PresentDiscrete)
            {
                if(a.Entry.NumericValue.HasValue||b.Entry.NumericValue.HasValue)return false;
                if(!a.Entry.DiscreteValues.OrderBy(value=>value,StringComparer.Ordinal)
                    .SequenceEqual(b.Entry.DiscreteValues.OrderBy(value=>value,StringComparer.Ordinal),
                        StringComparer.Ordinal))return false;
            }
            else return false;
        }
        return true;
    }

    private static bool EconomicEquivalent(IReadOnlyList<ProcessingEconomicEffect>? left,
        IReadOnlyList<ProcessingEconomicEffect>? right)
    {
        if(left==null||right==null)return left==right;
        if(left.Count!=right.Count)return false;
        var orderedLeft=left.OrderBy(item=>item.EffectId,StringComparer.Ordinal).ToArray();
        var orderedRight=right.OrderBy(item=>item.EffectId,StringComparer.Ordinal).ToArray();
        for(int index=0;index<orderedLeft.Length;index++)
        {
            if(!string.Equals(orderedLeft[index].EffectId,orderedRight[index].EffectId,StringComparison.Ordinal))
                return false;
            if(orderedLeft[index].Value!=orderedRight[index].Value)return false;
        }
        return true;
    }

    /// <summary>获取产品行为堆叠等价身份；不替代合法性、存档及原版条件检查。</summary>
    internal static ProcessingStackIdentity? GetStackIdentity(ProcessedProductData? product)=>
        ProcessingProductCodec.TryCreateStackIdentity(product);

    /// <summary>执行纯逻辑堆叠判定；不修改库存、不合并数量、不平均化产品属性。</summary>
    internal static ProcessingStackDecision Evaluate(ProcessingStackRequest? request)
    {
        if(request==null)return new(ProcessingStackDecisionStatus.Rejected,"stack.request_missing",null);
        if(!request.LeftHasPayload&&!request.RightHasPayload)
            return new(ProcessingStackDecisionStatus.NotApplicable,"stack.not_processed",null);
        if(request.LeftHasPayload!=request.RightHasPayload)
            return new(ProcessingStackDecisionStatus.Rejected,"stack.mixed_ordinary_and_processed",null);
        if(!request.VanillaStackConditionsSatisfied)
            return new(ProcessingStackDecisionStatus.Rejected,"stack.vanilla_conditions_failed",null);
        if(request.Left==null||request.Right==null||!request.Left.IsValid||!request.Right.IsValid||
            request.Left.Product==null||request.Right.Product==null)
            return new(ProcessingStackDecisionStatus.Rejected,"stack.data_isolated",null);
        var left=request.Left.Product;
        var right=request.Right.Product;
        if(!ProcessingProductCodec.TryValidateProduct(left,request.CurrentSaveId,out _)||
            !ProcessingProductCodec.TryValidateProduct(right,request.CurrentSaveId,out _))
            return new(ProcessingStackDecisionStatus.Rejected,"stack.data_isolated",null);
        if(left.SchemaVersion!=ProcessingContract.SchemaVersion||
            right.SchemaVersion!=ProcessingContract.SchemaVersion||
            left.StackFingerprintVersion!=ProcessingContract.StackFingerprintVersion||
            right.StackFingerprintVersion!=ProcessingContract.StackFingerprintVersion)
            return new(ProcessingStackDecisionStatus.Rejected,"stack.version_incompatible",null);
        if(!string.Equals(left.SaveId,right.SaveId,StringComparison.Ordinal))
            return new(ProcessingStackDecisionStatus.Rejected,"stack.cross_save",null);
        if(request.CurrentSaveId!=null&&
            (!string.Equals(left.SaveId,request.CurrentSaveId,StringComparison.Ordinal)||
             !string.Equals(right.SaveId,request.CurrentSaveId,StringComparison.Ordinal)))
            return new(ProcessingStackDecisionStatus.Rejected,"stack.cross_save",null);
        if(!AreContentEquivalent(left,right))
            return new(ProcessingStackDecisionStatus.Rejected,"stack.content_mismatch",null);
        var leftIdentity=ProcessingProductCodec.TryCreateStackIdentity(left);
        var rightIdentity=ProcessingProductCodec.TryCreateStackIdentity(right);
        if(leftIdentity==null||rightIdentity==null)
            return new(ProcessingStackDecisionStatus.Rejected,"stack.fingerprint_failed",null);
        if(leftIdentity.Version!=rightIdentity.Version||
            !string.Equals(leftIdentity.Fingerprint,rightIdentity.Fingerprint,StringComparison.Ordinal))
            return new(ProcessingStackDecisionStatus.Rejected,"stack.fingerprint_mismatch",null);
        return new(ProcessingStackDecisionStatus.Allowed,"stack.equivalent",leftIdentity);
    }

    /// <summary>判断合法加工产品是否可用于遗传加工加成；异常/跨存档或缺少当前存档上下文时永不加成。</summary>
    internal static bool CanUseGeneticBonus(ProcessingDecodeResult? decoded,string? currentSaveId)
    {
        if(decoded==null||!decoded.IsValid||decoded.Product==null||string.IsNullOrWhiteSpace(currentSaveId))
            return false;
        return ProcessingProductCodec.TryValidateProduct(decoded.Product,currentSaveId,out _);
    }
}
