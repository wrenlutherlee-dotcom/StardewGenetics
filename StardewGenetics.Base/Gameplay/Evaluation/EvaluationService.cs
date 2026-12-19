namespace StardewGenetics.Base;

/// <summary>有界进程内 LRU 评价缓存；不持久化、不跨存档共享，仅优化确定性计算。</summary>
internal sealed class EvaluationCache
{
    private sealed record Entry(string Key,EvaluationResult Value);

    private readonly int capacity;
    private readonly Dictionary<string,LinkedListNode<Entry>> entries=new(StringComparer.Ordinal);
    private readonly LinkedList<Entry> order=new();

    /// <summary>创建容量受限于 1..1024 的评价缓存。</summary>
    internal EvaluationCache(int capacity=512)
    {
        this.capacity=Math.Clamp(capacity,1,1024);
    }

    internal int Capacity=>capacity;
    internal int Count=>entries.Count;
    internal long Hits {get;private set;}
    internal long Misses {get;private set;}
    internal long Evictions {get;private set;}

    /// <summary>尝试取得缓存结果并更新最近使用顺序。</summary>
    internal bool TryGet(string key,out EvaluationResult? value)
    {
        if(!entries.TryGetValue(key,out var node))
        {
            Misses++;
            value=null;
            return false;
        }
        Hits++;
        order.Remove(node);
        order.AddFirst(node);
        value=node.Value.Value;
        return true;
    }

    /// <summary>写入或更新缓存条目，超容量时淘汰最久未使用项。</summary>
    internal void Add(string key,EvaluationResult value)
    {
        if(entries.TryGetValue(key,out var existing))
        {
            order.Remove(existing);
            entries.Remove(key);
        }
        while(order.Count>=capacity&&order.Last!=null)
        {
            var last=order.Last;
            order.RemoveLast();
            entries.Remove(last.Value.Key);
            Evictions++;
        }
        var node=order.AddFirst(new Entry(key,value));
        entries[key]=node;
    }

    /// <summary>清空所有缓存条目；用于规则重载、存档切换或可见性上下文重置。</summary>
    internal void Clear()
    {
        entries.Clear();
        order.Clear();
    }
}

/// <summary>
/// Base 内部只读评价入口：规则重载自动失效、按存档范围隔离缓存，
/// 并提供权威结果与按可见性裁剪的玩家投影。
/// </summary>
internal sealed class EvaluationService
{
    private readonly Func<EvaluationRuleSet> ruleSetProvider;
    private readonly EvaluationCache cache;
    private string? lastRulesFingerprint;
    private string? activeSaveScope;

    internal EvaluationService(Func<EvaluationRuleSet> ruleSetProvider,int cacheCapacity=512)
    {
        this.ruleSetProvider=ruleSetProvider??throw new ArgumentNullException(nameof(ruleSetProvider));
        cache=new EvaluationCache(cacheCapacity);
    }

    internal EvaluationService(EvaluationContentProvider provider,int cacheCapacity=512)
        :this(()=>(provider??throw new ArgumentNullException(nameof(provider))).GetRuleSet(),cacheCapacity)
    {
    }

    internal EvaluationCache Cache=>cache;

    /// <summary>内容规则重载后清空缓存；下一次评价读取最新生效规则。</summary>
    internal void NotifyRulesChanged()
    {
        cache.Clear();
        lastRulesFingerprint=null;
    }

    /// <summary>存档切换或返回标题时清空缓存并更新存档隔离范围。</summary>
    internal void NotifySaveChanged(string? saveScopeId)
    {
        activeSaveScope=string.IsNullOrWhiteSpace(saveScopeId)?"default":saveScopeId;
        cache.Clear();
    }

    /// <summary>清空全部缓存；不改变规则或存档范围。</summary>
    internal void ClearCache()=>cache.Clear();

    private void PrepareCacheScope(EvaluationRuleSet ruleSet,string scope)
    {
        if(!string.Equals(activeSaveScope,scope,StringComparison.Ordinal))
        {
            cache.Clear();
            activeSaveScope=scope;
        }
        if(!string.Equals(lastRulesFingerprint,ruleSet.Fingerprint,StringComparison.Ordinal))
        {
            cache.Clear();
            lastRulesFingerprint=ruleSet.Fingerprint;
        }
    }

    private EvaluationRuleDefinition[]? PrepareExplicitRules(EvaluationRuleSet ruleSet,
        EvaluationContext context,IReadOnlyList<EvaluationRuleDefinition>? explicitRules,
        out string explicitFingerprint,out IReadOnlyList<string>? diagnostics)
    {
        diagnostics=null;
        explicitFingerprint="none";
        if(!context.AllowPlayerExplicitRules||explicitRules==null||explicitRules.Count==0)return null;
        var messages=EvaluationContentValidator.ValidateExplicitRules(explicitRules,ruleSet.KnownEffectIds);
        if(messages.Count>0)
        {
            diagnostics=messages;
            return null;
        }
        var effective=explicitRules.OrderBy(rule=>rule.OwnerId,StringComparer.Ordinal)
            .ThenBy(rule=>rule.RuleId,StringComparer.Ordinal).ToArray();
        explicitFingerprint=EvaluationFingerprint.ExplicitRules(effective);
        return effective;
    }

    private EvaluationResult EvaluatePrepared(EvaluationRuleSet ruleSet,EvaluationSubject subject,
        EvaluationPhenotypeInput phenotype,EvaluationContext context,
        EvaluationRuleDefinition[]? effectiveExplicit,string explicitFingerprint,
        string subjectFingerprint,string phenotypeFingerprint)
    {
        string cacheKey=EvaluationFingerprint.CacheKeyPrepared(ruleSet.Fingerprint,explicitFingerprint,
            subjectFingerprint,phenotypeFingerprint,context);
        if(cache.TryGet(cacheKey,out var cached)&&cached!=null)return cached;

        var resolution=EvaluationRuleResolver.Resolve(ruleSet,subject,context.UseId,effectiveExplicit);
        EvaluationResult result;
        switch(resolution.Status)
        {
            case EvaluationRuleResolutionStatus.NotApplicable:
                result=new(context.UseId,EvaluationStatus.NotApplicable,null,null,null,null,
                    context.DisplayDecimals,Array.Empty<EvaluationContribution>(),
                    Array.Empty<EvaluationLimitingFactor>(),Array.Empty<string>(),null,
                    ruleSet.Fingerprint,null,true);
                break;
            case EvaluationRuleResolutionStatus.Conflict:
                result=new(context.UseId,EvaluationStatus.NotEvaluable,null,null,null,null,
                    context.DisplayDecimals,Array.Empty<EvaluationContribution>(),
                    Array.Empty<EvaluationLimitingFactor>(),resolution.Diagnostics,null,
                    ruleSet.Fingerprint,null,true);
                break;
            case EvaluationRuleResolutionStatus.Resolved:
                result=EvaluationEngine.Evaluate(resolution.Rule!,phenotype,context,ruleSet.Fingerprint,
                    ruleSet.RuleContentFingerprint(resolution.Rule!));
                if(resolution.Diagnostics.Count>0)
                {
                    var mergedDiagnostics=result.Diagnostics.Concat(resolution.Diagnostics)
                        .Distinct(StringComparer.Ordinal).OrderBy(message=>message,StringComparer.Ordinal)
                        .ToArray();
                    result=result with {Diagnostics=Array.AsReadOnly(mergedDiagnostics)};
                }
                break;
            default:
                result=EvaluationResult.MissingInput(context.UseId,ruleSet.Fingerprint,context.DisplayDecimals);
                break;
        }
        cache.Add(cacheKey,result);
        return result;
    }

    /// <summary>评价单个用途并返回权威内部结果。</summary>
    internal EvaluationResult EvaluateAuthoritative(EvaluationSubject subject,EvaluationPhenotypeInput? phenotype,
        EvaluationContext context,IReadOnlyList<EvaluationRuleDefinition>? explicitRules=null)
    {
        ArgumentNullException.ThrowIfNull(subject);
        ArgumentNullException.ThrowIfNull(context);
        var ruleSet=ReadRuleSet();
        if(ruleSet==null||!ruleSet.IsTrusted)
            return EvaluationResult.MissingInput(context.UseId,ruleSet?.Fingerprint??string.Empty,
                Math.Clamp(context.DisplayDecimals,0,2));
        if(!context.IsValid(out var contextError))
        {
            return new(context.UseId??string.Empty,EvaluationStatus.NotEvaluable,null,null,null,null,
                Math.Clamp(context.DisplayDecimals,0,2),Array.Empty<EvaluationContribution>(),
                Array.Empty<EvaluationLimitingFactor>(),new[]{contextError!},null,ruleSet.Fingerprint,
                null,false);
        }
        if(phenotype==null||phenotype.Status!=EvaluationInputStatus.Trusted||
            context.Authority==EvaluationAuthority.GuestUnverified)
            return EvaluationResult.MissingInput(context.UseId,ruleSet.Fingerprint,context.DisplayDecimals);

        PrepareCacheScope(ruleSet,context.SaveScopeId);
        var effectiveExplicit=PrepareExplicitRules(ruleSet,context,explicitRules,out string explicitFingerprint,
            out var explicitDiagnostics);
        if(explicitDiagnostics!=null)
        {
            return new(context.UseId,EvaluationStatus.NotEvaluable,null,null,null,null,
                context.DisplayDecimals,Array.Empty<EvaluationContribution>(),
                Array.Empty<EvaluationLimitingFactor>(),explicitDiagnostics,null,ruleSet.Fingerprint,
                null,true);
        }
        return EvaluatePrepared(ruleSet,subject,phenotype,context,effectiveExplicit,explicitFingerprint,
            EvaluationFingerprint.Subject(subject),EvaluationFingerprint.Phenotype(phenotype));
    }

    /// <summary>
    /// 对指定用途集合批量返回权威内部结果：一次读取规则集、校验上下文/显式规则，
    /// 并在同批次内复用不可变主体/表型指纹与规则内容指纹；每个用途仍独立缓存与计数。
    /// </summary>
    internal IReadOnlyList<EvaluationResult> EvaluateManyAuthoritative(EvaluationSubject subject,
        EvaluationPhenotypeInput? phenotype,EvaluationContext contextTemplate,IReadOnlyList<string>? useIds,
        IReadOnlyList<EvaluationRuleDefinition>? explicitRules=null)
    {
        ArgumentNullException.ThrowIfNull(subject);
        ArgumentNullException.ThrowIfNull(contextTemplate);
        var ruleSet=ReadRuleSet();
        var ids=BuildUseIdList(ruleSet,contextTemplate,useIds,explicitRules);
        if(ids.Count==0)return Array.Empty<EvaluationResult>();
        var results=new List<EvaluationResult>(ids.Count);
        if(ruleSet==null||!ruleSet.IsTrusted)
        {
            foreach(var useId in ids)
                results.Add(EvaluationResult.MissingInput(useId,ruleSet?.Fingerprint??string.Empty,
                    Math.Clamp(contextTemplate.DisplayDecimals,0,2)));
            return results.AsReadOnly();
        }
        bool templateValid=ValidateContextBase(contextTemplate,out string? templateError);
        if(!templateValid)
        {
            foreach(var useId in ids)
            {
                results.Add(new(useId,EvaluationStatus.NotEvaluable,null,null,null,null,
                    Math.Clamp(contextTemplate.DisplayDecimals,0,2),Array.Empty<EvaluationContribution>(),
                    Array.Empty<EvaluationLimitingFactor>(),new[]{templateError!},null,ruleSet.Fingerprint,
                    null,false));
            }
            return results.AsReadOnly();
        }
        bool canEvaluate=phenotype!=null&&phenotype.Status==EvaluationInputStatus.Trusted&&
            contextTemplate.Authority!=EvaluationAuthority.GuestUnverified;
        if(!canEvaluate)
        {
            foreach(var useId in ids)
                results.Add(EvaluationResult.MissingInput(useId,ruleSet.Fingerprint,contextTemplate.DisplayDecimals));
            return results.AsReadOnly();
        }
        PrepareCacheScope(ruleSet,contextTemplate.SaveScopeId);
        var effectiveExplicit=PrepareExplicitRules(ruleSet,contextTemplate,explicitRules,
            out string explicitFingerprint,out var explicitDiagnostics);
        if(explicitDiagnostics!=null)
        {
            foreach(var useId in ids)
            {
                results.Add(new(useId,EvaluationStatus.NotEvaluable,null,null,null,null,
                    contextTemplate.DisplayDecimals,Array.Empty<EvaluationContribution>(),
                    Array.Empty<EvaluationLimitingFactor>(),explicitDiagnostics,null,ruleSet.Fingerprint,
                    null,true));
            }
            return results.AsReadOnly();
        }
        string subjectFingerprint=EvaluationFingerprint.Subject(subject);
        string phenotypeFingerprint=EvaluationFingerprint.Phenotype(phenotype!);
        foreach(var useId in ids)
        {
            var context=contextTemplate with {UseId=useId};
            if(!context.IsValid(out var contextError))
            {
                results.Add(new(useId,EvaluationStatus.NotEvaluable,null,null,null,null,
                    Math.Clamp(context.DisplayDecimals,0,2),Array.Empty<EvaluationContribution>(),
                    Array.Empty<EvaluationLimitingFactor>(),new[]{contextError!},null,ruleSet.Fingerprint,
                    null,false));
                continue;
            }
            results.Add(EvaluatePrepared(ruleSet,subject,phenotype!,context,effectiveExplicit,
                explicitFingerprint,subjectFingerprint,phenotypeFingerprint));
        }
        return results.AsReadOnly();
    }

    private static bool ValidateContextBase(EvaluationContext context,out string? error)
    {
        error=null;
        if(!Enum.IsDefined(typeof(EvaluationAuthority),context.Authority))
        {
            error="Evaluation authority is invalid.";
            return false;
        }
        if(context.DisplayDecimals<0||context.DisplayDecimals>2)
        {
            error="Evaluation display decimals must be between 0 and 2.";
            return false;
        }
        if(string.IsNullOrWhiteSpace(context.SaveScopeId)||context.SaveScopeId.Length>128)
        {
            error="Evaluation save scope ID is empty or invalid.";
            return false;
        }
        return true;
    }

    private static IReadOnlyList<string> BuildUseIdList(EvaluationRuleSet? ruleSet,EvaluationContext context,
        IReadOnlyList<string>? requestedUseIds,IReadOnlyList<EvaluationRuleDefinition>? explicitRules)
    {
        if(requestedUseIds!=null)
        {
            var requested=new List<string>(requestedUseIds.Count);
            var seen=new HashSet<string>(StringComparer.Ordinal);
            foreach(var useId in requestedUseIds)
                if(!string.IsNullOrWhiteSpace(useId)&&seen.Add(useId))requested.Add(useId);
            return requested;
        }
        if(ruleSet==null||!ruleSet.IsTrusted)return Array.Empty<string>();
        var useIds=new SortedSet<string>(ruleSet.UseIds,StringComparer.Ordinal);
        if(context.AllowPlayerExplicitRules&&explicitRules!=null)
        {
            foreach(var rule in explicitRules)
            {
                if(rule!=null&&rule.Layer==EvaluationRuleLayer.PlayerExplicit&&
                    !string.IsNullOrWhiteSpace(rule.UseId))useIds.Add(rule.UseId);
            }
        }
        return useIds.ToArray();
    }

    /// <summary>对所有已注册用途逐一返回独立权威评价；不存在统一综合评分。</summary>
    internal IReadOnlyList<EvaluationResult> EvaluateAllAuthoritative(EvaluationSubject subject,
        EvaluationPhenotypeInput? phenotype,EvaluationContext context,
        IReadOnlyList<EvaluationRuleDefinition>? explicitRules=null)
    {
        ArgumentNullException.ThrowIfNull(subject);
        ArgumentNullException.ThrowIfNull(context);
        var ruleSet=ReadRuleSet();
        if(ruleSet==null||!ruleSet.IsTrusted||!context.IsValid(out _)||phenotype==null||
            phenotype.Status!=EvaluationInputStatus.Trusted||
            context.Authority==EvaluationAuthority.GuestUnverified)
            return Array.Empty<EvaluationResult>();
        return EvaluateManyAuthoritative(subject,phenotype,context,null,explicitRules);
    }

    /// <summary>评价单个用途并按当前玩家难度投影为可安全展示的只读结果。</summary>
    internal EvaluationProjection EvaluateProjected(EvaluationSubject subject,EvaluationPhenotypeInput? phenotype,
        EvaluationContext context,ResearchDifficulty difficulty,
        IReadOnlyList<EvaluationRuleDefinition>? explicitRules=null)
    {
        var result=EvaluateAuthoritative(subject,phenotype,context,explicitRules);
        return EvaluationVisibilityProjector.Project(result,difficulty);
    }

    /// <summary>对所有已注册用途返回独立可见性投影。</summary>
    internal IReadOnlyList<EvaluationProjection> EvaluateAllProjected(EvaluationSubject subject,
        EvaluationPhenotypeInput? phenotype,EvaluationContext context,ResearchDifficulty difficulty,
        IReadOnlyList<EvaluationRuleDefinition>? explicitRules=null)
    {
        var results=EvaluateAllAuthoritative(subject,phenotype,context,explicitRules);
        var projections=new List<EvaluationProjection>(results.Count);
        foreach(var result in results)
            projections.Add(EvaluationVisibilityProjector.Project(result,difficulty));
        return projections.AsReadOnly();
    }

    /// <summary>
    /// 对指定用途集合批量返回独立可见性投影；同批次复用规则集、显式规则与主体/表型指纹。
    /// </summary>
    internal IReadOnlyList<EvaluationProjection> EvaluateManyProjected(EvaluationSubject subject,
        EvaluationPhenotypeInput? phenotype,EvaluationContext contextTemplate,IReadOnlyList<string> useIds,
        ResearchDifficulty difficulty,IReadOnlyList<EvaluationRuleDefinition>? explicitRules=null)
    {
        ArgumentNullException.ThrowIfNull(subject);
        ArgumentNullException.ThrowIfNull(contextTemplate);
        ArgumentNullException.ThrowIfNull(useIds);
        var results=EvaluateManyAuthoritative(subject,phenotype,contextTemplate,useIds,explicitRules);
        var projections=new List<EvaluationProjection>(results.Count);
        foreach(var result in results)
            projections.Add(EvaluationVisibilityProjector.Project(result,difficulty));
        return projections.AsReadOnly();
    }

    private EvaluationRuleSet? ReadRuleSet()
    {
        try
        {
            return ruleSetProvider();
        }
        catch
        {
            return null;
        }
    }
}

/// <summary>
/// EvaluationContent 最终资产提供器：加载、缓存、失效刷新与官方默认安全回退；
/// 非法内容包仅隔离自身并记录诊断。
/// </summary>
internal sealed class EvaluationContentProvider
{
    private readonly Func<Dictionary<string,EvaluationContentPack>?> loadAsset;
    private readonly Func<IReadOnlyCollection<string>> knownEffectIds;
    private readonly Action<string>? warn;
    private EvaluationRuleSet? cached;
    private bool resolving;
    private string? lastFailure;

    internal EvaluationContentProvider(Func<Dictionary<string,EvaluationContentPack>?> loadAsset,
        Func<IReadOnlyCollection<string>> knownEffectIds,Action<string>? warn=null)
    {
        this.loadAsset=loadAsset??throw new ArgumentNullException(nameof(loadAsset));
        this.knownEffectIds=knownEffectIds??throw new ArgumentNullException(nameof(knownEffectIds));
        this.warn=warn;
    }

    internal bool IsCached=>cached!=null;

    /// <summary>取得当前有效评价规则集；缓存、递归或加载失败时安全回退并给出诊断。</summary>
    internal EvaluationRuleSet GetRuleSet(bool forceRefresh=false)
    {
        if(forceRefresh)Invalidate();
        if(cached!=null)return cached;
        var known=ReadKnownEffects();
        if(resolving)
        {
            WarnOnce("Base evaluation content resolution re-entered recursively; built-in default rules used.");
            return BuildFallback(known);
        }
        resolving=true;
        try
        {
            if(known.Count==0)
            {
                WarnOnce("Known genetic effect catalog is unavailable; evaluation rules remain untrusted until it loads.");
                return new EvaluationRuleSet(Array.Empty<EvaluationRuleDefinition>(),
                    Array.Empty<EvaluationPackInfo>(),
                    new Dictionary<string,EvaluationEconomicEffectsDefinition>(StringComparer.Ordinal),
                    new Dictionary<string,EvaluationProcessingContractDefinition>(StringComparer.Ordinal),
                    new[]{"Known genetic effect catalog is unavailable; evaluation rules cannot be validated."},
                    known,false);
            }
            Dictionary<string,EvaluationContentPack>? asset=null;
            string? loadFailure=null;
            try
            {
                asset=loadAsset();
            }
            catch(Exception ex)
            {
                loadFailure=$"load failed ({ex.GetType().Name})";
            }
            EvaluationContentValidationResult validation;
            if(asset==null)
            {
                WarnOnce($"Base evaluation content asset is missing or unavailable ({loadFailure??"null"}); "+
                    "built-in official default rules used until it reloads.");
                validation=ValidateDefaultOnly(known);
            }
            else
            {
                validation=EvaluationContentValidator.Validate(asset,known);
                if(!validation.ValidOwners.Contains(BaseOfficialContent.OwnerId))
                {
                    WarnOnce("Base evaluation content asset is missing a valid official Base pack; "+
                        "built-in official default rules merged with valid content packs.");
                    var originalDiagnostics=validation.Diagnostics;
                    var merged=new Dictionary<string,EvaluationContentPack>(asset,StringComparer.Ordinal)
                    {
                        [BaseOfficialContent.OwnerId]=BaseEvaluationContent.DefaultPack()
                    };
                    var mergedValidation=EvaluationContentValidator.Validate(merged,known);
                    var combined=originalDiagnostics.Concat(mergedValidation.Diagnostics)
                        .Distinct(StringComparer.Ordinal).OrderBy(message=>message,StringComparer.Ordinal)
                        .ToArray();
                    var combinedSet=new EvaluationRuleSet(mergedValidation.RuleSet.Rules,
                        mergedValidation.RuleSet.Packs,mergedValidation.RuleSet.EconomicEffects,
                        mergedValidation.RuleSet.ProcessingContracts,Array.AsReadOnly(combined),
                        known,mergedValidation.RuleSet.IsTrusted,
                        mergedValidation.RuleSet.TastingSensoryEffectIds,
                        mergedValidation.RuleSet.OfficialTastingSensoryEffectIds,
                        mergedValidation.RuleSet.ProcessingRules);
                    validation=new EvaluationContentValidationResult(combinedSet,
                        Array.AsReadOnly(combined),mergedValidation.ValidOwners);
                }
            }
            foreach(var diagnostic in validation.Diagnostics)
                warn?.Invoke("Base evaluation content diagnostic: "+diagnostic);
            if(validation.RuleSet.IsTrusted)
            {
                cached=validation.RuleSet;
                lastFailure=null;
            }
            return validation.RuleSet;
        }
        finally
        {
            resolving=false;
        }
    }

    /// <summary>资产失效后清除缓存；下一次读取重新请求最终资产。</summary>
    internal bool Invalidate()
    {
        bool changed=cached!=null;
        cached=null;
        lastFailure=null;
        return changed;
    }

    private HashSet<string> ReadKnownEffects()
    {
        try
        {
            return new HashSet<string>(
                (knownEffectIds()??Array.Empty<string>()).Where(id=>!string.IsNullOrWhiteSpace(id)),
                StringComparer.Ordinal);
        }
        catch
        {
            return new HashSet<string>(StringComparer.Ordinal);
        }
    }

    private static EvaluationRuleSet BuildFallback(HashSet<string> known)=>ValidateDefaultOnly(known).RuleSet;

    private static EvaluationContentValidationResult ValidateDefaultOnly(HashSet<string> known)
    {
        var asset=new Dictionary<string,EvaluationContentPack>(StringComparer.Ordinal)
        {
            [BaseOfficialContent.OwnerId]=BaseEvaluationContent.DefaultPack()
        };
        return EvaluationContentValidator.Validate(asset,known);
    }

    private void WarnOnce(string message)
    {
        if(string.Equals(lastFailure,message,StringComparison.Ordinal))return;
        lastFailure=message;
        warn?.Invoke(message);
    }
}
