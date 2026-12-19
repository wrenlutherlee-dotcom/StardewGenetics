namespace StardewGenetics.Base;

/// <summary>
/// B7.3-A 加工产品只读评价输入适配：
/// 仅使用合法加工产品数据中的 ProductKind、ProcessedPhenotype 与 EconomicEffects，
/// 不查询已消耗的原材料身份、不要求材料仍存在于 Core 数据库、不重算历史加工表型。
/// 当前用途评价规则由既有 EvaluationService 按现行规则重新计算；异常/跨存档数据返回缺失可信输入。
/// </summary>
internal static class ProcessingEvaluationAdapter
{
    /// <summary>
    /// 构建加工产品评价主体：仅包含 ProductKind，刻意不传入 SourceSpeciesId/SourceItemId/MachineId/Category，
    /// 因为 B7.1 EvaluationRuleResolver.Matches 会按 SpeciesIds/MachineIds/Categories 匹配规则；
    /// 若传入来源摘要，堆叠等价产品（来源不同但表型与经济效果相同）可能产生不同评价结果。
    /// </summary>
    internal static EvaluationSubject BuildSubject(ProcessedProductData product)=>
        EvaluationSubject.ProcessedProduct(product.ProductKind);

    /// <summary>将合法产品的持久化加工表型转换为评价输入；缺失条目保持缺失，不虚构遗传信息。</summary>
    internal static EvaluationPhenotypeInput BuildPhenotypeInput(ProcessedProductData? product)
    {
        if(product?.ProcessedPhenotype==null)return EvaluationPhenotypeInput.Unavailable();
        var effects=new Dictionary<string,PhenotypeEntry>(StringComparer.Ordinal);
        foreach(var item in product.ProcessedPhenotype)
        {
            if(item?.Entry==null||string.IsNullOrWhiteSpace(item.EffectId)||effects.ContainsKey(item.EffectId))
                continue;
            effects[item.EffectId]=item.Entry;
        }
        return EvaluationPhenotypeInput.Trusted(effects);
    }

    /// <summary>使用现行评价规则重新评价历史加工产品；非法/隔离/跨存档数据返回缺失可信输入。</summary>
    internal static EvaluationResult EvaluateAuthoritative(EvaluationService? service,
        ProcessingDecodeResult? decoded,EvaluationContext? context,
        IReadOnlyList<EvaluationRuleDefinition>? explicitRules=null)
    {
        if(service==null||context==null)
            return EvaluationResult.MissingInput(context?.UseId??string.Empty,string.Empty,
                Math.Clamp(context?.DisplayDecimals??0,0,2));
        if(!IsUsableProduct(decoded,context.SaveScopeId,out var product))
            return service.EvaluateAuthoritative(EvaluationSubject.ProcessedProduct(null),
                EvaluationPhenotypeInput.Unavailable(),context,explicitRules);
        return service.EvaluateAuthoritative(BuildSubject(product!),BuildPhenotypeInput(product),context,
            explicitRules);
    }

    /// <summary>按四档可见性将加工产品评价权威结果投影为只读结果。</summary>
    internal static EvaluationProjection EvaluateProjected(EvaluationService? service,
        ProcessingDecodeResult? decoded,EvaluationContext? context,ResearchDifficulty difficulty,
        IReadOnlyList<EvaluationRuleDefinition>? explicitRules=null)
    {
        var result=EvaluateAuthoritative(service,decoded,context,explicitRules);
        return EvaluationVisibilityProjector.Project(result,difficulty);
    }

    private static bool IsUsableProduct(ProcessingDecodeResult? decoded,string? expectedSaveId,
        out ProcessedProductData? product)
    {
        product=null;
        if(decoded==null||!decoded.IsValid||decoded.Product==null)return false;
        if(!ProcessingProductCodec.TryValidateProduct(decoded.Product,expectedSaveId,out _))return false;
        product=decoded.Product;
        return true;
    }
}
