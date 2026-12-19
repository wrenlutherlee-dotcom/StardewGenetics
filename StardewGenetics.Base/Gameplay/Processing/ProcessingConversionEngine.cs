namespace StardewGenetics.Base;

/// <summary>加工规则解析器：四级优先级与同层规范去重/冲突确定性 fail-closed。</summary>
internal static class ProcessingRuleResolver
{
    private static readonly EvaluationRuleLayer[] LayerPriority=
    {
        EvaluationRuleLayer.PlayerExplicit,
        EvaluationRuleLayer.SpeciesOrMachine,
        EvaluationRuleLayer.Category,
        EvaluationRuleLayer.BaseDefault
    };

    /// <summary>解析指定加工上下文生效规则；PlayerExplicit 仅来自显式规则参数。</summary>
    internal static ProcessingRuleResolution Resolve(EvaluationRuleSet? ruleSet,ProcessingMatchContext context,
        IReadOnlyList<ProcessingRuleDefinition>? explicitRules)
    {
        if(ruleSet==null||!ruleSet.IsTrusted)
            return new(ProcessingRuleResolutionStatus.NotApplicable,null,Array.Empty<string>(),
                Array.Empty<string>());
        var candidates=new List<ProcessingRuleDefinition>();
        foreach(var rule in ruleSet.ProcessingRules)
            if(Matches(rule,context))candidates.Add(rule);
        if(explicitRules!=null)
        {
            foreach(var rule in explicitRules)
                if(rule!=null&&rule.Layer==EvaluationRuleLayer.PlayerExplicit&&Matches(rule,context))
                    candidates.Add(rule);
        }
        if(candidates.Count==0)
            return new(ProcessingRuleResolutionStatus.NotApplicable,null,Array.Empty<string>(),
                Array.Empty<string>());
        foreach(var layer in LayerPriority)
        {
            var matches=candidates.Where(rule=>rule.Layer==layer).ToArray();
            if(matches.Length==0)continue;
            return ResolveLayer(matches,layer);
        }
        return new(ProcessingRuleResolutionStatus.NotApplicable,null,Array.Empty<string>(),
            Array.Empty<string>());
    }

    private static ProcessingRuleResolution ResolveLayer(ProcessingRuleDefinition[] matches,EvaluationRuleLayer layer)
    {
        var groups=matches.GroupBy(rule=>ProcessingFingerprint.RuleContent(rule),StringComparer.Ordinal)
            .Select(group=>new
            {
                Fingerprint=group.Key,
                Rules=group.OrderBy(rule=>rule.OwnerId,StringComparer.Ordinal)
                    .ThenBy(rule=>rule.RuleId,StringComparer.Ordinal).ToArray()
            })
            .OrderBy(group=>group.Rules[0].OwnerId,StringComparer.Ordinal)
            .ThenBy(group=>group.Rules[0].RuleId,StringComparer.Ordinal)
            .ToArray();
        var diagnostics=new List<string>();
        var candidateIds=new List<string>();
        foreach(var group in groups)
            foreach(var rule in group.Rules)
                candidateIds.Add(rule.OwnerId+"/"+rule.RuleId);
        candidateIds.Sort(StringComparer.Ordinal);
        if(groups.Length==1)
        {
            var selected=groups[0].Rules[0];
            foreach(var duplicate in groups[0].Rules.Skip(1))
            {
                diagnostics.Add(
                    $"Identical processing rule '{duplicate.OwnerId}/{duplicate.RuleId}' deduplicated in favor of "+
                    $"'{selected.OwnerId}/{selected.RuleId}'.");
            }
            diagnostics.Sort(StringComparer.Ordinal);
            return new(ProcessingRuleResolutionStatus.Resolved,selected,diagnostics.AsReadOnly(),
                candidateIds.AsReadOnly());
        }
        string sources=string.Join(", ",groups.Select(group=>
            group.Rules[0].OwnerId+"/"+group.Rules[0].RuleId));
        diagnostics.Add($"Conflicting processing rules at layer '{layer}': {sources}.");
        return new(ProcessingRuleResolutionStatus.Conflict,null,diagnostics.AsReadOnly(),
            candidateIds.AsReadOnly());
    }

    /// <summary>判断加工规则匹配约束；空约束表示不限，来源匹配采用集合交集。</summary>
    internal static bool Matches(ProcessingRuleDefinition rule,ProcessingMatchContext context)
    {
        if(rule.MachineIds.Count>0&&!rule.MachineIds.Contains(context.MachineId,StringComparer.Ordinal))
            return false;
        if(rule.ProductKinds.Count>0&&!rule.ProductKinds.Contains(context.ProductKind,StringComparer.Ordinal))
            return false;
        if(rule.SpeciesIds.Count>0&&!rule.SpeciesIds.Any(id=>context.SpeciesIds.Contains(id)))
            return false;
        if(rule.SourceItemIds.Count>0&&!rule.SourceItemIds.Any(id=>context.SourceItemIds.Contains(id)))
            return false;
        if(rule.Categories.Count>0&&!rule.Categories.Any(id=>context.Categories.Contains(id)))
            return false;
        return true;
    }
}

/// <summary>
/// B7.3-A 加工转换引擎：确定性十进制计算、数量加权聚合（输入顺序无关）、
/// 缺失/阻塞/不可信输入安全处理、产品经济效果参数与机器一次性效果计划分离。
/// </summary>
internal static class ProcessingConversionEngine
{
    private const int MaxPlanDiagnostics=32;

    /// <summary>执行纯逻辑加工计划；不修改游戏物品、机器、库存、价格或恢复值。</summary>
    internal static ProcessingConversionPlan Plan(EvaluationRuleSet? ruleSet,ProcessingContext? context,
        IReadOnlyList<ProcessingInputSnapshot>? inputs,IReadOnlyList<ProcessingRuleDefinition>? explicitRules=null)
    {
        if(context==null)
            return Failure(ProcessingPlanStatus.Invalid,"processing.context_missing");
        var contextErrors=new List<string>();
        if(!ProcessingProductCodec.IsValidIdentifier(context.SaveId))
            contextErrors.Add("Processing SaveId is empty or invalid.");
        if(!ProcessingProductCodec.IsValidIdentifier(context.MachineId))
            contextErrors.Add("Processing MachineId is empty or invalid.");
        if(!ProcessingProductCodec.IsValidIdentifier(context.ProductKind))
            contextErrors.Add("Processing ProductKind is empty or invalid.");
        var categories=new HashSet<string>(StringComparer.Ordinal);
        if(context.Categories!=null)
        {
            if(context.Categories.Count>ProcessingContentValidator.MaxConstraintEntries)
                contextErrors.Add("Processing Categories exceeds maximum entries.");
            else
            {
                foreach(var category in context.Categories)
                {
                    if(!ProcessingProductCodec.IsValidIdentifier(category))
                        contextErrors.Add("Processing Categories contains an invalid value.");
                    else categories.Add(category);
                }
            }
        }
        if(contextErrors.Count>0)
            return Failure(ProcessingPlanStatus.Invalid,contextErrors.ToArray());
        if(inputs==null||inputs.Count==0||inputs.Count>ProcessingContract.MaxInputSnapshots)
            return Failure(ProcessingPlanStatus.Invalid,
                $"Processing input snapshot count must be between 1 and {ProcessingContract.MaxInputSnapshots}.");

        var inputErrors=new List<string>();
        var trustErrors=new List<string>();
        long totalQuantity=0;
        foreach(var snapshot in inputs)
        {
            if(snapshot==null)
            {
                inputErrors.Add("Processing input snapshot is null.");
                continue;
            }
            if(!ProcessingProductCodec.IsValidIdentifier(snapshot.ItemId))
                inputErrors.Add("Processing input ItemId is invalid.");
            if(snapshot.SourceSpeciesId!=null&&!ProcessingProductCodec.IsValidIdentifier(snapshot.SourceSpeciesId))
                inputErrors.Add($"Processing input '{snapshot.ItemId}' SourceSpeciesId is invalid.");
            if(snapshot.Quantity<=0||snapshot.Quantity>ProcessingContract.MaxInputQuantity)
                inputErrors.Add($"Processing input '{snapshot.ItemId}' quantity must be between 1 and {ProcessingContract.MaxInputQuantity}.");
            else
            {
                try
                {
                    checked
                    {
                        totalQuantity+=snapshot.Quantity;
                    }
                    if(totalQuantity>ProcessingContract.MaxTotalInputQuantity)
                        inputErrors.Add($"Processing total input quantity exceeds {ProcessingContract.MaxTotalInputQuantity}.");
                }
                catch(OverflowException)
                {
                    inputErrors.Add("Processing total input quantity overflowed.");
                }
            }
            if(!Enum.IsDefined(typeof(ProcessingInputTrust),snapshot.Trust)||snapshot.Effects==null)
                inputErrors.Add($"Processing input '{snapshot.ItemId}' trust status or phenotype is invalid.");
            if(snapshot.IsGeneticSource&&snapshot.Trust!=ProcessingInputTrust.Trusted)
                trustErrors.Add($"Processing input '{snapshot.ItemId}' is blocked or untrusted.");
            if(snapshot.IsGeneticSource&&snapshot.Effects!=null)
                ValidateEffects(snapshot,inputErrors);
        }
        if(inputErrors.Count>0)
            return Failure(ProcessingPlanStatus.Invalid,inputErrors.OrderBy(item=>item,StringComparer.Ordinal).ToArray());
        if(trustErrors.Count>0)
            return Failure(ProcessingPlanStatus.Untrusted,trustErrors.OrderBy(item=>item,StringComparer.Ordinal).ToArray());
        if(!inputs.Any(snapshot=>snapshot!.IsGeneticSource))
            return new(ProcessingPlanStatus.NotApplicable,null,null,Array.Empty<ProcessingOutputResult>(),
                Array.AsReadOnly(new[]{"No genetic processing input; ordinary vanilla processing path applies."}));
        if(ruleSet==null||!ruleSet.IsTrusted)
            return Failure(ProcessingPlanStatus.Untrusted,"Processing rules are untrusted or unavailable.");

        var speciesIds=new HashSet<string>(StringComparer.Ordinal);
        foreach(var snapshot in inputs)
        {
            if(snapshot!.IsGeneticSource&&snapshot.SourceSpeciesId!=null)speciesIds.Add(snapshot.SourceSpeciesId);
        }
        var sourceItemIds=new HashSet<string>(inputs.Select(snapshot=>snapshot!.ItemId),StringComparer.Ordinal);
        var matchContext=new ProcessingMatchContext(context.MachineId,context.ProductKind,speciesIds,sourceItemIds,
            categories);
        IReadOnlyList<ProcessingRuleDefinition>? effectiveExplicit=null;
        if(context.AllowPlayerExplicitRules&&explicitRules!=null&&explicitRules.Count>0)
        {
            var explicitDiagnostics=ProcessingContentValidator.ValidateExplicitRules(explicitRules,
                ruleSet.KnownEffectIds);
            if(explicitDiagnostics.Count>0)
                return Failure(ProcessingPlanStatus.Invalid,explicitDiagnostics.ToArray());
            effectiveExplicit=explicitRules.OrderBy(rule=>rule.OwnerId,StringComparer.Ordinal)
                .ThenBy(rule=>rule.RuleId,StringComparer.Ordinal).ToArray();
        }
        var resolution=ProcessingRuleResolver.Resolve(ruleSet,matchContext,effectiveExplicit);
        switch(resolution.Status)
        {
            case ProcessingRuleResolutionStatus.NotApplicable:
                return new(ProcessingPlanStatus.NotApplicable,null,null,Array.Empty<ProcessingOutputResult>(),
                    Array.Empty<string>());
            case ProcessingRuleResolutionStatus.Conflict:
                return Failure(ProcessingPlanStatus.Conflict,resolution.Diagnostics.ToArray());
            case ProcessingRuleResolutionStatus.Resolved:
                break;
            default:
                return Failure(ProcessingPlanStatus.Invalid,"Processing rule resolution failed.");
        }
        return ComputePlan(ruleSet,context!,resolution.Rule!,inputs,resolution.Diagnostics);
    }

    private static void ValidateEffects(ProcessingInputSnapshot snapshot,List<string> errors)
    {
        foreach(var pair in snapshot.Effects)
        {
            if(!ProcessingProductCodec.IsValidIdentifier(pair.Key))
            {
                errors.Add($"Processing input '{snapshot.ItemId}' phenotype key is invalid.");
                continue;
            }
            var entry=pair.Value;
            if(entry==null)
            {
                errors.Add($"Processing input '{snapshot.ItemId}' phenotype '{pair.Key}' is null.");
                continue;
            }
            switch(entry.Presence)
            {
                case PhenotypePresence.PresentNumeric:
                    if(!entry.NumericValue.HasValue||entry.DiscreteValues.Count!=0||
                        Math.Abs(entry.NumericValue.Value)>ProcessingContract.MaxAbsoluteNumericValue)
                        errors.Add($"Processing input '{snapshot.ItemId}' phenotype '{pair.Key}' has invalid numeric value.");
                    break;
                case PhenotypePresence.PresentDiscrete:
                    if(entry.NumericValue.HasValue||entry.DiscreteValues.Count==0||
                        entry.DiscreteValues.Count>ProcessingContract.MaxDiscreteValues)
                    {
                        errors.Add($"Processing input '{snapshot.ItemId}' phenotype '{pair.Key}' has invalid discrete values.");
                        break;
                    }
                    var discrete=new HashSet<string>(StringComparer.Ordinal);
                    foreach(var value in entry.DiscreteValues)
                    {
                        if(!ProcessingProductCodec.IsValidDiscreteValue(value)||!discrete.Add(value))
                        {
                            errors.Add($"Processing input '{snapshot.ItemId}' phenotype '{pair.Key}' has invalid discrete values.");
                            break;
                        }
                    }
                    break;
                case PhenotypePresence.Blocked:
                    break;
                default:
                    errors.Add($"Processing input '{snapshot.ItemId}' phenotype '{pair.Key}' presence is invalid.");
                    break;
            }
        }
    }

    private static ProcessingConversionPlan ComputePlan(EvaluationRuleSet ruleSet,ProcessingContext context,
        ProcessingRuleDefinition rule,IReadOnlyList<ProcessingInputSnapshot> inputs,
        IReadOnlyList<string> ruleDiagnostics)
    {
        var allDiagnostics=new List<string>(ruleDiagnostics);
        var results=new List<ProcessingOutputResult>();
        var computedNumeric=new Dictionary<string,decimal>(StringComparer.Ordinal);
        var computedCoverage=new Dictionary<string,decimal>(StringComparer.Ordinal);
        decimal totalInputQuantity=0m;
        foreach(var snapshot in inputs)
        {
            checked
            {
                totalInputQuantity+=snapshot.Quantity;
            }
        }
        foreach(var output in rule.Outputs.OrderBy(item=>item.EffectId,StringComparer.Ordinal))
        {
            var outputDiagnostics=new List<string>();
            var computed=ComputeOutput(output,inputs,totalInputQuantity,outputDiagnostics);
            var result=computed.Result;
            results.Add(result);
            allDiagnostics.AddRange(outputDiagnostics);
            allDiagnostics.AddRange(result.Diagnostics);
            if(result.Computed&&result.Value!=null&&result.Value.Presence==PhenotypePresence.PresentNumeric&&
                result.Value.NumericValue.HasValue)
            {
                computedNumeric[output.EffectId]=result.Value.NumericValue.Value;
                computedCoverage[output.EffectId]=computed.EconomicCoverage;
            }
        }
        int computedCount=results.Count(result=>result.Computed);
        if(computedCount==0)
        {
            return new(ProcessingPlanStatus.NotComputable,null,null,Array.AsReadOnly(results.ToArray()),
                BoundDiagnostics(allDiagnostics));
        }
        var economic=new List<ProcessingEconomicEffect>();
        foreach(var binding in rule.ProductEconomicEffects.OrderBy(item=>item.EffectId,StringComparer.Ordinal))
        {
            if(!computedNumeric.TryGetValue(binding.SourceEffectId,out var source))continue;
            decimal coverage=computedCoverage.TryGetValue(binding.SourceEffectId,out var sourceCoverage)
                ?sourceCoverage:0m;
            if(coverage<=0m)continue;
            decimal raw;
            try
            {
                checked
                {
                    raw=(source*binding.Factor+binding.Offset)*coverage;
                }
            }
            catch(OverflowException)
            {
                allDiagnostics.Add($"Product economic effect '{binding.EffectId}' calculation overflowed.");
                continue;
            }
            decimal cap=EffectiveCap(ruleSet,rule.OwnerId,effect=>binding.EffectId switch
            {
                ProcessingEconomicEffectIds.ProcessedSalePriceBonus=>effect.ProcessedSalePriceBonusCap,
                ProcessingEconomicEffectIds.HealthRecoveryBonus=>effect.HealthRecoveryBonusCap,
                ProcessingEconomicEffectIds.StaminaRecoveryBonus=>effect.StaminaRecoveryBonusCap,
                _=>0m
            },EvaluationContentValidator.MaxBonusCap);
            decimal clamped=raw<=0m?0m:(raw>=cap?cap:raw);
            if(!ProcessingMath.TryFinalizeNumeric(clamped,null,null,out var normalized)||normalized<=0m)continue;
            economic.Add(new ProcessingEconomicEffect(binding.EffectId,normalized));
        }
        var productMachine=ComputeMachineEffects(ruleSet,rule,context,computedNumeric,computedCoverage,
            allDiagnostics);
        var phenotype=results.Where(result=>result.Computed&&result.Value!=null)
            .Select(result=>new ProcessingPhenotypeEntry(result.EffectId,result.Value!)).ToArray();
        string sourceItemId;
        var distinctItems=inputs.Select(snapshot=>snapshot.ItemId).Distinct(StringComparer.Ordinal).ToArray();
        sourceItemId=distinctItems.Length==1?distinctItems[0]:ProcessingContract.MixedSourceItemId;
        string? sourceSpeciesId=null;
        if(inputs.All(snapshot=>snapshot.SourceSpeciesId!=null))
        {
            var distinctSpecies=inputs.Select(snapshot=>snapshot.SourceSpeciesId!)
                .Distinct(StringComparer.Ordinal).ToArray();
            if(distinctSpecies.Length==1)sourceSpeciesId=distinctSpecies[0];
        }
        if(!ProcessingProductCodec.TryCreateProduct(context.SaveId,context.ProductKind,context.MachineId,
                sourceItemId,sourceSpeciesId,rule.RuleId,rule.RuleRevision,phenotype,economic,
                out var product,out var productError)||product==null)
        {
            allDiagnostics.Add(ProductCreationMessage(productError));
            return new(ProcessingPlanStatus.Invalid,null,null,Array.AsReadOnly(results.ToArray()),
                BoundDiagnostics(allDiagnostics));
        }
        var status=computedCount==rule.Outputs.Count?ProcessingPlanStatus.Computed:
            ProcessingPlanStatus.PartiallyComputed;
        return new(status,product,productMachine,Array.AsReadOnly(results.ToArray()),
            BoundDiagnostics(allDiagnostics));
    }

    private static string ProductCreationMessage(string? error)=>string.IsNullOrWhiteSpace(error)
        ?"Processed product data could not be created.":"Processed product data could not be created: "+error;

    private static ProcessingMachineEffectPlan ComputeMachineEffects(EvaluationRuleSet ruleSet,
        ProcessingRuleDefinition rule,ProcessingContext context,Dictionary<string,decimal> computedNumeric,
        Dictionary<string,decimal> computedCoverage,List<string> diagnostics)
    {
        decimal timeReduction=0m;
        bool exempt=false;
        bool crossDayMachine=context.IsCrossDayMachine||ProcessingVanillaIds.IsKnownCrossDayMachine(context.MachineId);
        var timeBinding=rule.MachineEffects?.ProcessingTimeReduction;
        if(timeBinding!=null)
        {
            decimal raw=ComputeBinding(timeBinding,computedNumeric,computedCoverage,diagnostics,
                "ProcessingTimeReduction");
            decimal cap=EffectiveCap(ruleSet,rule.OwnerId,effect=>effect.ProcessingTimeReductionCap,
                EvaluationContentValidator.MaxReductionCap);
            decimal clamped=raw<=0m?0m:(raw>=cap?cap:raw);
            if(ProcessingMath.TryFinalizeNumeric(clamped,null,null,out var normalized)&&normalized>0m)
            {
                if(crossDayMachine)
                {
                    timeReduction=0m;
                    exempt=true;
                }
                else timeReduction=normalized;
            }
        }
        decimal outputBonus=0m;
        var outputBinding=rule.MachineEffects?.ProcessingOutputBonus;
        if(outputBinding!=null)
        {
            decimal raw=ComputeBinding(outputBinding,computedNumeric,computedCoverage,diagnostics,
                "ProcessingOutputBonus");
            decimal cap=EffectiveCap(ruleSet,rule.OwnerId,effect=>effect.ProcessingOutputBonusCap,
                EvaluationContentValidator.MaxBonusCap);
            decimal clamped=raw<=0m?0m:(raw>=cap?cap:raw);
            if(ProcessingMath.TryFinalizeNumeric(clamped,null,null,out var normalized)&&normalized>0m)
                outputBonus=normalized;
        }
        return new ProcessingMachineEffectPlan(timeReduction,outputBonus,exempt,
            Array.AsReadOnly(Array.Empty<string>()));
    }

    private static decimal ComputeBinding(ProcessingMachineEffectBinding binding,
        Dictionary<string,decimal> computedNumeric,Dictionary<string,decimal> computedCoverage,
        List<string> diagnostics,string name)
    {
        if(!computedNumeric.TryGetValue(binding.SourceEffectId,out var source))return 0m;
        decimal coverage=computedCoverage.TryGetValue(binding.SourceEffectId,out var sourceCoverage)
            ?sourceCoverage:0m;
        if(coverage<=0m)return 0m;
        try
        {
            checked
            {
                return (source*binding.Factor+binding.Offset)*coverage;
            }
        }
        catch(OverflowException)
        {
            diagnostics.Add($"Machine effect '{name}' calculation overflowed.");
            return 0m;
        }
    }

    private static decimal EffectiveCap(EvaluationRuleSet ruleSet,string ownerId,
        Func<EvaluationEconomicEffectsDefinition,decimal> selector,decimal technicalMaximum)
    {
        decimal? official=ruleSet.OfficialEconomicEffects is { } officialValue?selector(officialValue):null;
        decimal? pack=ruleSet.EconomicEffects.TryGetValue(ownerId,out var packValue)&&packValue!=null
            ?selector(packValue):null;
        decimal cap;
        if(official.HasValue&&pack.HasValue)cap=Math.Min(official.Value,pack.Value);
        else cap=official??pack??0m;
        return Math.Clamp(cap,0m,technicalMaximum);
    }

    private sealed record OutputComputation(ProcessingOutputResult Result,decimal EconomicCoverage);

    private static OutputComputation ComputeOutput(ProcessingOutputDefinition output,
        IReadOnlyList<ProcessingInputSnapshot> inputs,decimal totalInputQuantity,List<string> diagnostics)
    {
        if(output.Operation==ProcessingOutputOperation.Direct)
            return ComputeDirect(output,inputs,totalInputQuantity,diagnostics);
        var operands=new List<(ProcessingInputDefinition Reference,decimal Value)>();
        var contributors=new bool[inputs.Count];
        foreach(var inputRef in output.Inputs.OrderBy(item=>item.EffectId,StringComparer.Ordinal))
        {
            if(!TryResolveNumericRef(inputRef,inputs,contributors,diagnostics,out var average))
            {
                if(inputRef.Missing==EvaluationMissingPolicy.Required)
                    return NotComputed(output,"required input unavailable");
                diagnostics.Add($"Optional processing input '{inputRef.EffectId}' is missing or invalid and was omitted.");
                continue;
            }
            operands.Add((inputRef,average));
        }
        if(operands.Count==0)
            return NotComputed(output,"no usable input");
        try
        {
            decimal value;
            checked
            {
                if(output.Operation==ProcessingOutputOperation.WeightedCombine)
                {
                    decimal numerator=0m,weightSum=0m;
                    foreach(var operand in operands)
                    {
                        numerator+=operand.Reference.Weight*operand.Value;
                        weightSum+=operand.Reference.Weight;
                    }
                    if(weightSum<=0m)return NotComputed(output,"total weight is invalid");
                    value=numerator/weightSum;
                }
                else
                {
                    decimal aggregate=operands[0].Value;
                    value=output.Operation switch
                    {
                        ProcessingOutputOperation.Scale=>aggregate*output.Factor!.Value,
                        ProcessingOutputOperation.Linear=>aggregate*output.Factor!.Value+output.Offset!.Value,
                        ProcessingOutputOperation.RangeMap=>MapRange(aggregate,output.InputMinimum!.Value,
                            output.InputMaximum!.Value,output.Minimum!.Value,output.Maximum!.Value),
                        _=>aggregate
                    };
                }
            }
            if(!ProcessingMath.TryFinalizeNumeric(value,output.Minimum,output.Maximum,out var normalized))
                return NotComputed(output,"numeric overflow or range failure");
            return new OutputComputation(new ProcessingOutputResult(output.EffectId,true,
                PhenotypeEntry.Numeric(normalized),Array.AsReadOnly(Array.Empty<string>())),
                ComputeCoverage(contributors,inputs,totalInputQuantity));
        }
        catch(OverflowException)
        {
            return NotComputed(output,"numeric overflow");
        }
        catch(DivideByZeroException)
        {
            return NotComputed(output,"division by zero");
        }
    }

    private static decimal ComputeCoverage(bool[] contributors,IReadOnlyList<ProcessingInputSnapshot> inputs,
        decimal totalInputQuantity)
    {
        if(totalInputQuantity<=0m)return 0m;
        decimal contributingQuantity=0m;
        for(int index=0;index<inputs.Count;index++)
            if(contributors[index])contributingQuantity+=inputs[index].Quantity;
        if(contributingQuantity<=0m)return 0m;
        decimal coverage=contributingQuantity/totalInputQuantity;
        return coverage>1m?1m:coverage;
    }

    private static decimal MapRange(decimal value,decimal inputMin,decimal inputMax,decimal outputMin,
        decimal outputMax)
    {
        if(value<=inputMin)return outputMin;
        if(value>=inputMax)return outputMax;
        return outputMin+(value-inputMin)*(outputMax-outputMin)/(inputMax-inputMin);
    }

    private static OutputComputation ComputeDirect(ProcessingOutputDefinition output,
        IReadOnlyList<ProcessingInputSnapshot> inputs,decimal totalInputQuantity,List<string> diagnostics)
    {
        var inputRef=output.Inputs[0];
        decimal numerator=0m,weightSum=0m;
        bool hasNumeric=false;
        var discreteSets=new List<string[]>();
        var contributors=new bool[inputs.Count];
        for(int index=0;index<inputs.Count;index++)
        {
            var snapshot=inputs[index];
            if(!TryGetUsableEntry(inputRef,snapshot,diagnostics,out var entry,out var missingOrInvalid))
            {
                if(inputRef.Missing==EvaluationMissingPolicy.Required)
                    return NotComputed(output,missingOrInvalid);
                diagnostics.Add($"Optional processing input '{inputRef.EffectId}' is missing or invalid and was omitted.");
                continue;
            }
            contributors[index]=true;
            if(entry!.Presence==PhenotypePresence.PresentNumeric)
            {
                try
                {
                    checked
                    {
                        numerator+=snapshot.Quantity*entry.NumericValue!.Value;
                        weightSum+=snapshot.Quantity;
                    }
                }
                catch(OverflowException)
                {
                    return NotComputed(output,"numeric overflow");
                }
                hasNumeric=true;
            }
            else if(entry.Presence==PhenotypePresence.PresentDiscrete)
            {
                discreteSets.Add(entry.DiscreteValues.OrderBy(value=>value,StringComparer.Ordinal).ToArray());
            }
        }
        if(hasNumeric&&discreteSets.Count>0)
            return NotComputed(output,"mixed numeric and discrete inputs");
        if(hasNumeric)
        {
            if(weightSum<=0m)return NotComputed(output,"no usable input");
            try
            {
                decimal average=numerator/weightSum;
                if(!ProcessingMath.TryFinalizeNumeric(average,output.Minimum,output.Maximum,out var normalized))
                    return NotComputed(output,"numeric overflow or range failure");
                return new OutputComputation(new ProcessingOutputResult(output.EffectId,true,
                    PhenotypeEntry.Numeric(normalized),Array.AsReadOnly(Array.Empty<string>())),
                    ComputeCoverage(contributors,inputs,totalInputQuantity));
            }
            catch(OverflowException)
            {
                return NotComputed(output,"numeric overflow");
            }
        }
        if(discreteSets.Count>0)
        {
            var reference=discreteSets[0];
            foreach(var values in discreteSets.Skip(1))
            {
                if(!reference.SequenceEqual(values,StringComparer.Ordinal))
                    return NotComputed(output,"conflicting discrete input values");
            }
            return new OutputComputation(new ProcessingOutputResult(output.EffectId,true,
                PhenotypeEntry.Discrete(reference),Array.AsReadOnly(Array.Empty<string>())),
                ComputeCoverage(contributors,inputs,totalInputQuantity));
        }
        return NotComputed(output,"no usable input");
    }

    private static bool TryResolveNumericRef(ProcessingInputDefinition inputRef,
        IReadOnlyList<ProcessingInputSnapshot> inputs,bool[] contributors,List<string> diagnostics,
        out decimal average)
    {
        average=0m;
        decimal numerator=0m,weightSum=0m;
        bool any=false;
        for(int index=0;index<inputs.Count;index++)
        {
            var snapshot=inputs[index];
            if(!TryGetUsableEntry(inputRef,snapshot,diagnostics,out var entry,out var missingOrInvalid))
            {
                if(inputRef.Missing==EvaluationMissingPolicy.Required)return false;
                continue;
            }
            if(entry!.Presence!=PhenotypePresence.PresentNumeric||!entry.NumericValue.HasValue)
            {
                if(inputRef.Missing==EvaluationMissingPolicy.Required)return false;
                continue;
            }
            try
            {
                checked
                {
                    numerator+=snapshot.Quantity*entry.NumericValue.Value;
                    weightSum+=snapshot.Quantity;
                }
            }
            catch(OverflowException)
            {
                return false;
            }
            contributors[index]=true;
            any=true;
        }
        if(!any||weightSum<=0m)return false;
        try
        {
            average=numerator/weightSum;
            return true;
        }
        catch(OverflowException)
        {
            return false;
        }
    }

    private static bool TryGetUsableEntry(ProcessingInputDefinition inputRef,ProcessingInputSnapshot snapshot,
        List<string> diagnostics,out PhenotypeEntry? entry,out string failure)
    {
        entry=null;
        failure="missing";
        if(!snapshot.IsGeneticSource)return false;
        if(!snapshot.Effects.TryGetValue(inputRef.EffectId,out entry)||entry==null)
        {
            failure="missing";
            return false;
        }
        if(entry.Presence==PhenotypePresence.Blocked)
        {
            failure="blocked";
            return false;
        }
        if(entry.Presence==PhenotypePresence.PresentNumeric)
        {
            if(!entry.NumericValue.HasValue||entry.DiscreteValues.Count!=0||
                Math.Abs(entry.NumericValue.Value)>ProcessingContract.MaxAbsoluteNumericValue)
            {
                failure="invalid";
                return false;
            }
            decimal value=entry.NumericValue.Value;
            if(inputRef.AcceptedMinimum.HasValue&&value<inputRef.AcceptedMinimum.Value||
                inputRef.AcceptedMaximum.HasValue&&value>inputRef.AcceptedMaximum.Value)
            {
                failure="out of accepted range";
                return false;
            }
            return true;
        }
        if(entry.Presence==PhenotypePresence.PresentDiscrete)
        {
            if(entry.NumericValue.HasValue||entry.DiscreteValues.Count==0||
                entry.DiscreteValues.Count>ProcessingContract.MaxDiscreteValues)
            {
                failure="invalid";
                return false;
            }
            var seen=new HashSet<string>(StringComparer.Ordinal);
            foreach(var value in entry.DiscreteValues)
            {
                if(!ProcessingProductCodec.IsValidDiscreteValue(value)||!seen.Add(value))
                {
                    failure="invalid";
                    return false;
                }
            }
            return true;
        }
        failure="invalid";
        return false;
    }

    private static OutputComputation NotComputed(ProcessingOutputDefinition output,string reason)
    {
        string diagnostic=$"Processing output '{output.EffectId}' is not computable: {reason}.";
        return new OutputComputation(new ProcessingOutputResult(output.EffectId,false,null,
            Array.AsReadOnly(new[]{diagnostic})),0m);
    }

    private static ProcessingConversionPlan Failure(ProcessingPlanStatus status,params string[] diagnostics)=>
        new(status,null,null,Array.Empty<ProcessingOutputResult>(),BoundDiagnostics(diagnostics));

    private static IReadOnlyList<string> BoundDiagnostics(IEnumerable<string> diagnostics)
    {
        var result=diagnostics.Where(message=>!string.IsNullOrWhiteSpace(message))
            .Distinct(StringComparer.Ordinal).OrderBy(message=>message,StringComparer.Ordinal)
            .Take(MaxPlanDiagnostics)
            .Select(message=>message.Length>ProcessingContract.MaxDiagnosticLength
                ?message[..ProcessingContract.MaxDiagnosticLength]:message)
            .ToArray();
        return Array.AsReadOnly(result);
    }
}
