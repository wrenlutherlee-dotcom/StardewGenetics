using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace StardewGenetics.Base;

/// <summary>单项加工输出输入引用内容配置。</summary>
internal sealed class ProcessingInputConfig
{
    public string? EffectId {get;set;}
    public decimal? Weight {get;set;}
    public EvaluationMissingPolicy? Missing {get;set;}
    public decimal? AcceptedMinimum {get;set;}
    public decimal? AcceptedMaximum {get;set;}

    [JsonExtensionData]
    public Dictionary<string,JsonElement>? Additional {get;set;}
}

/// <summary>加工输出转换内容配置；只接受五种固定操作参数。</summary>
internal sealed class ProcessingOutputConfig
{
    public string? EffectId {get;set;}
    public ProcessingOutputOperation? Operation {get;set;}
    public List<ProcessingInputConfig>? Inputs {get;set;}
    public decimal? Factor {get;set;}
    public decimal? Offset {get;set;}
    public decimal? InputMinimum {get;set;}
    public decimal? InputMaximum {get;set;}
    public decimal? Minimum {get;set;}
    public decimal? Maximum {get;set;}

    [JsonExtensionData]
    public Dictionary<string,JsonElement>? Additional {get;set;}
}

/// <summary>产品持久化经济效果参数推导内容配置。</summary>
internal sealed class ProcessingProductEconomicEffectConfig
{
    public string? EffectId {get;set;}
    public string? SourceEffectId {get;set;}
    public decimal? Factor {get;set;}
    public decimal? Offset {get;set;}

    [JsonExtensionData]
    public Dictionary<string,JsonElement>? Additional {get;set;}
}

/// <summary>机器一次性效果推导绑定内容配置。</summary>
internal sealed class ProcessingMachineEffectBindingConfig
{
    public string? SourceEffectId {get;set;}
    public decimal? Factor {get;set;}
    public decimal? Offset {get;set;}

    [JsonExtensionData]
    public Dictionary<string,JsonElement>? Additional {get;set;}
}

/// <summary>机器一次性效果计划配置；不写入产品持久化数据。</summary>
internal sealed class ProcessingMachineEffectsConfig
{
    public ProcessingMachineEffectBindingConfig? ProcessingTimeReduction {get;set;}
    public ProcessingMachineEffectBindingConfig? ProcessingOutputBonus {get;set;}

    [JsonExtensionData]
    public Dictionary<string,JsonElement>? Additional {get;set;}
}

/// <summary>加工转换规则内容配置。</summary>
internal sealed class ProcessingRuleConfig
{
    public string? RuleId {get;set;}
    public string? RuleRevision {get;set;}
    public EvaluationRuleLayer? Layer {get;set;}
    public List<string>? MachineIds {get;set;}
    public List<string>? SpeciesIds {get;set;}
    public List<string>? SourceItemIds {get;set;}
    public List<string>? Categories {get;set;}
    public List<string>? ProductKinds {get;set;}
    public List<ProcessingOutputConfig>? Outputs {get;set;}
    public List<ProcessingProductEconomicEffectConfig>? ProductEconomicEffects {get;set;}
    public ProcessingMachineEffectsConfig? MachineEffects {get;set;}

    [JsonExtensionData]
    public Dictionary<string,JsonElement>? Additional {get;set;}
}

/// <summary>加工规则内容校验与隔离；非法加工规则导致所属内容包整体隔离并给出稳定诊断。</summary>
internal static class ProcessingContentValidator
{
    internal const int MaxRulesPerPack=128;
    internal const int MaxOutputsPerRule=16;
    internal const int MaxInputsPerOutput=16;
    internal const int MaxProductEconomicEffectsPerRule=8;
    internal const int MaxConstraintEntries=32;
    internal const decimal MaxWeight=1_000_000m;
    internal const decimal MaxMagnitude=1_000_000m;

    /// <summary>校验 ProcessingMappings；旧占位契约保持兼容且不产生加工规则。</summary>
    internal static EvaluationProcessingContractDefinition? ValidateMappings(string owner,string packVersion,
        EvaluationProcessingMappingsConfig config,HashSet<string> known,List<string> diagnostics,
        List<ProcessingRuleDefinition> rules)
    {
        int before=diagnostics.Count;
        if(HasUnknownFields(config.Additional,out var unknown))
        {
            diagnostics.Add("ProcessingMappings unknown fields: "+unknown);
            return null;
        }
        if(config.ContractVersion==BaseEvaluationContent.LegacyProcessingContractVersion)
        {
            if(!string.Equals(config.Status,BaseEvaluationContent.LegacyProcessingPendingStatus,StringComparison.Ordinal))
                diagnostics.Add($"ProcessingMappings Status must be '{BaseEvaluationContent.LegacyProcessingPendingStatus}' for legacy ContractVersion 0.");
            if(config.Rules!=null&&config.Rules.Count>0)
                diagnostics.Add("ProcessingMappings ContractVersion 0 placeholder must not declare Rules.");
            return diagnostics.Count==before
                ?new EvaluationProcessingContractDefinition(config.ContractVersion.Value,
                    BaseEvaluationContent.LegacyProcessingPendingStatus,0)
                :null;
        }
        if(config.ContractVersion!=BaseEvaluationContent.ProcessingContractVersion)
        {
            diagnostics.Add(
                $"ProcessingMappings ContractVersion must be {BaseEvaluationContent.ProcessingContractVersion} or legacy {BaseEvaluationContent.LegacyProcessingContractVersion}; got '{config.ContractVersion?.ToString(CultureInfo.InvariantCulture)??"<missing>"}'.");
            return null;
        }
        if(!string.Equals(config.Status,BaseEvaluationContent.ProcessingActiveStatus,StringComparison.Ordinal))
        {
            diagnostics.Add($"ProcessingMappings Status must be '{BaseEvaluationContent.ProcessingActiveStatus}' for ContractVersion {BaseEvaluationContent.ProcessingContractVersion}.");
            return null;
        }
        if(config.Rules==null||config.Rules.Count==0||config.Rules.Count>MaxRulesPerPack)
        {
            diagnostics.Add($"ProcessingMappings Rules count must be between 1 and {MaxRulesPerPack}.");
            return null;
        }
        var local=new List<ProcessingRuleDefinition>();
        var ruleIds=new HashSet<string>(StringComparer.Ordinal);
        for(int index=0;index<config.Rules.Count;index++)
        {
            var rule=config.Rules[index];
            if(rule==null)
            {
                diagnostics.Add($"ProcessingMappings Rule[{index}] is null.");
                continue;
            }
            ValidateRule(owner,packVersion,rule,known,diagnostics,local,ruleIds);
        }
        if(diagnostics.Count>before||local.Count!=config.Rules.Count)return null;
        rules.AddRange(local);
        return new EvaluationProcessingContractDefinition(config.ContractVersion.Value,config.Status!,local.Count);
    }

    private static void ValidateRule(string owner,string packVersion,ProcessingRuleConfig config,
        HashSet<string> known,List<string> diagnostics,List<ProcessingRuleDefinition> rules,
        HashSet<string> ruleIds)
    {
        int before=diagnostics.Count;
        if(HasUnknownFields(config.Additional,out var unknown))
            diagnostics.Add("Processing rule unknown fields: "+unknown);
        if(string.IsNullOrWhiteSpace(config.RuleId)||!IsValidText(config.RuleId,ProcessingContract.MaxIdentifierLength))
        {
            diagnostics.Add("Processing rule RuleId is empty or invalid.");
            return;
        }
        string ruleId=config.RuleId;
        if(!ruleId.StartsWith(owner+".",StringComparison.Ordinal))
            diagnostics.Add($"Processing rule '{ruleId}' must use the owner namespace '{owner}.'.");
        if(!ruleIds.Add(ruleId))
            diagnostics.Add($"Duplicate Processing rule RuleId '{ruleId}'.");
        string revision=packVersion;
        if(config.RuleRevision!=null)
        {
            if(!IsValidText(config.RuleRevision,ProcessingContract.MaxIdentifierLength))
                diagnostics.Add($"Processing rule '{ruleId}': RuleRevision is invalid.");
            else revision=config.RuleRevision;
        }
        if(string.IsNullOrWhiteSpace(packVersion)||!IsValidText(packVersion,ProcessingContract.MaxIdentifierLength))
            diagnostics.Add($"Processing rule '{ruleId}': pack Version is invalid.");

        var machines=EvaluationContentValidator.NormalizeConstraint(config.MachineIds,"MachineIds",ruleId,diagnostics);
        var species=EvaluationContentValidator.NormalizeConstraint(config.SpeciesIds,"SpeciesIds",ruleId,diagnostics);
        var sourceItems=EvaluationContentValidator.NormalizeConstraint(config.SourceItemIds,"SourceItemIds",ruleId,diagnostics);
        var categories=EvaluationContentValidator.NormalizeConstraint(config.Categories,"Categories",ruleId,diagnostics);
        var productKinds=EvaluationContentValidator.NormalizeConstraint(config.ProductKinds,"ProductKinds",ruleId,diagnostics);
        bool hasSpeciesOrMachine=machines.Count>0||species.Count>0||sourceItems.Count>0;
        bool hasCategory=categories.Count>0||productKinds.Count>0;
        EvaluationRuleLayer layer;
        if(config.Layer.HasValue)
        {
            if(!Enum.IsDefined(typeof(EvaluationRuleLayer),config.Layer.Value))
            {
                diagnostics.Add($"Processing rule '{ruleId}': unknown Layer '{config.Layer.Value}'.");
                return;
            }
            layer=config.Layer.Value;
        }
        else layer=hasSpeciesOrMachine?EvaluationRuleLayer.SpeciesOrMachine:
            hasCategory?EvaluationRuleLayer.Category:EvaluationRuleLayer.BaseDefault;
        switch(layer)
        {
            case EvaluationRuleLayer.PlayerExplicit:
                diagnostics.Add($"Processing rule '{ruleId}': PlayerExplicit layer is reserved for local player configuration and is not allowed in content packs.");
                break;
            case EvaluationRuleLayer.BaseDefault:
                // 加工规则允许 BaseDefault 携带机器/产品/来源等适用范围约束，作为低优先级默认回退，
                // 不与高优先级物种/机器/类别/玩家显式规则争夺同一层级；匹配仍由 ProcessingRuleResolver 统一校验。
                break;
            case EvaluationRuleLayer.Category:
                if(!hasCategory||hasSpeciesOrMachine)
                    diagnostics.Add($"Processing rule '{ruleId}': Category layer requires ProductKinds/Categories constraints and no machine/species/source-item constraints.");
                break;
            case EvaluationRuleLayer.SpeciesOrMachine:
                if(!hasSpeciesOrMachine)
                    diagnostics.Add($"Processing rule '{ruleId}': SpeciesOrMachine layer requires MachineIds, SpeciesIds or SourceItemIds.");
                break;
        }

        var outputs=new List<ProcessingOutputDefinition>();
        var outputEffectIds=new HashSet<string>(StringComparer.Ordinal);
        if(config.Outputs==null||config.Outputs.Count==0||config.Outputs.Count>MaxOutputsPerRule)
        {
            diagnostics.Add($"Processing rule '{ruleId}': Outputs count must be between 1 and {MaxOutputsPerRule}.");
        }
        else
        {
            for(int index=0;index<config.Outputs.Count;index++)
            {
                var output=config.Outputs[index];
                if(output==null)
                {
                    diagnostics.Add($"Processing rule '{ruleId}': Output[{index}] is null.");
                    continue;
                }
                var normalized=ValidateOutput(ruleId,index,output,known,diagnostics);
                if(normalized==null)continue;
                if(!outputEffectIds.Add(normalized.EffectId))
                {
                    diagnostics.Add($"Processing rule '{ruleId}': duplicate output EffectId '{normalized.EffectId}'.");
                    continue;
                }
                outputs.Add(normalized);
            }
        }
        var orderedOutputs=outputs.OrderBy(output=>output.EffectId,StringComparer.Ordinal)
            .Select(CanonicalOutput).ToArray();

        var productEconomics=new List<ProcessingProductEconomicEffectDefinition>();
        if(config.ProductEconomicEffects!=null)
        {
            if(config.ProductEconomicEffects.Count>MaxProductEconomicEffectsPerRule)
                diagnostics.Add($"Processing rule '{ruleId}': ProductEconomicEffects exceeds maximum {MaxProductEconomicEffectsPerRule} entries.");
            else
            {
                var seenEconomic=new HashSet<string>(StringComparer.Ordinal);
                for(int index=0;index<config.ProductEconomicEffects.Count;index++)
                {
                    var economic=config.ProductEconomicEffects[index];
                    if(economic==null)
                    {
                        diagnostics.Add($"Processing rule '{ruleId}': ProductEconomicEffects[{index}] is null.");
                        continue;
                    }
                    if(HasUnknownFields(economic.Additional,out var economicUnknown))
                        diagnostics.Add($"Processing rule '{ruleId}': ProductEconomicEffects[{index}] unknown fields: {economicUnknown}");
                    if(string.IsNullOrWhiteSpace(economic.EffectId)||!ProcessingEconomicEffectIds.IsKnown(economic.EffectId))
                    {
                        diagnostics.Add($"Processing rule '{ruleId}': ProductEconomicEffects[{index}] references unknown economic effect '{economic.EffectId}'.");
                        continue;
                    }
                    if(!seenEconomic.Add(economic.EffectId))
                    {
                        diagnostics.Add($"Processing rule '{ruleId}': duplicate ProductEconomicEffects EffectId '{economic.EffectId}'.");
                        continue;
                    }
                    if(string.IsNullOrWhiteSpace(economic.SourceEffectId)||
                        !outputEffectIds.Contains(economic.SourceEffectId))
                        diagnostics.Add($"Processing rule '{ruleId}': ProductEconomicEffects '{economic.EffectId}' must reference a declared output EffectId.");
                    decimal? factor=null,offset=null;
                    if(!TryRequiredNumber(economic.Factor,MaxMagnitude,out factor)||
                        !TryRequiredNumber(economic.Offset,MaxMagnitude,out offset))
                    {
                        diagnostics.Add($"Processing rule '{ruleId}': ProductEconomicEffects '{economic.EffectId}' requires finite bounded Factor and Offset.");
                        continue;
                    }
                    productEconomics.Add(new ProcessingProductEconomicEffectDefinition(economic.EffectId!,
                        economic.SourceEffectId!,factor!.Value,offset!.Value));
                }
            }
        }
        var orderedEconomics=productEconomics.OrderBy(item=>item.EffectId,StringComparer.Ordinal).ToArray();

        ProcessingMachineEffectsDefinition? machineEffects=null;
        if(config.MachineEffects!=null)
        {
            var meConfig=config.MachineEffects;
            if(HasUnknownFields(meConfig.Additional,out var machineUnknown))
                diagnostics.Add($"Processing rule '{ruleId}': MachineEffects unknown fields: {machineUnknown}");
            var timeReduction=ValidateMachineBinding(ruleId,"ProcessingTimeReduction",
                meConfig.ProcessingTimeReduction,outputEffectIds,diagnostics);
            var outputBonus=ValidateMachineBinding(ruleId,"ProcessingOutputBonus",
                meConfig.ProcessingOutputBonus,outputEffectIds,diagnostics);
            if(timeReduction!=null||outputBonus!=null)
                machineEffects=new ProcessingMachineEffectsDefinition(timeReduction,outputBonus);
        }
        if(diagnostics.Count>before)return;
        var normalizedRule=new ProcessingRuleDefinition(owner,packVersion,ruleId,revision,layer,
            Array.AsReadOnly(machines.ToArray()),Array.AsReadOnly(species.ToArray()),
            Array.AsReadOnly(sourceItems.ToArray()),Array.AsReadOnly(categories.ToArray()),
            Array.AsReadOnly(productKinds.ToArray()),Array.AsReadOnly(orderedOutputs),
            Array.AsReadOnly(orderedEconomics),machineEffects);
        if(ProcessingFingerprint.RuleContent(normalizedRule).Length==0)
        {
            diagnostics.Add($"Processing rule '{ruleId}': canonical rule fingerprint failed.");
            return;
        }
        rules.Add(normalizedRule);
    }

    private static ProcessingOutputDefinition CanonicalOutput(ProcessingOutputDefinition output)=>
        output with {Inputs=Array.AsReadOnly(output.Inputs.OrderBy(item=>item.EffectId,StringComparer.Ordinal).ToArray())};

    private static ProcessingOutputDefinition? ValidateOutput(string ruleId,int index,ProcessingOutputConfig config,
        HashSet<string> known,List<string> diagnostics)
    {
        int before=diagnostics.Count;
        string label=$"Processing rule '{ruleId}': Output[{index}]";
        if(HasUnknownFields(config.Additional,out var unknown))
            diagnostics.Add($"{label} unknown fields: {unknown}");
        if(string.IsNullOrWhiteSpace(config.EffectId)||!IsValidText(config.EffectId,ProcessingContract.MaxIdentifierLength))
        {
            diagnostics.Add($"{label} EffectId is empty or invalid.");
            return null;
        }
        if(!known.Contains(config.EffectId))
            diagnostics.Add($"{label} references unknown effect '{config.EffectId}'.");
        if(!config.Operation.HasValue||!Enum.IsDefined(typeof(ProcessingOutputOperation),config.Operation.Value))
        {
            diagnostics.Add($"{label} Operation is required.");
            return null;
        }
        var operation=config.Operation.Value;
        var inputs=ValidateInputs(ruleId,index,config.Inputs,operation,known,diagnostics);

        decimal? factor=null,offset=null,inputMin=null,inputMax=null,minimum=null,maximum=null;
        if(!ValidateNumberField(config.Factor,$"{label} Factor",MaxMagnitude,diagnostics,out factor)||
            !ValidateNumberField(config.Offset,$"{label} Offset",MaxMagnitude,diagnostics,out offset)||
            !ValidateNumberField(config.InputMinimum,$"{label} InputMinimum",MaxMagnitude,diagnostics,out inputMin)||
            !ValidateNumberField(config.InputMaximum,$"{label} InputMaximum",MaxMagnitude,diagnostics,out inputMax)||
            !ValidateNumberField(config.Minimum,$"{label} Minimum",MaxMagnitude,diagnostics,out minimum)||
            !ValidateNumberField(config.Maximum,$"{label} Maximum",MaxMagnitude,diagnostics,out maximum))
            return null;

        void RejectUnexpected(string field,decimal? value,bool allowed)
        {
            if(value.HasValue&&!allowed)diagnostics.Add($"{label} {field} is not allowed for {operation}.");
        }
        RejectUnexpected("Factor",factor,operation is ProcessingOutputOperation.Scale or ProcessingOutputOperation.Linear);
        RejectUnexpected("Offset",offset,operation==ProcessingOutputOperation.Linear);
        RejectUnexpected("InputMinimum",inputMin,operation==ProcessingOutputOperation.RangeMap);
        RejectUnexpected("InputMaximum",inputMax,operation==ProcessingOutputOperation.RangeMap);

        switch(operation)
        {
            case ProcessingOutputOperation.Direct:
                if(!minimum.HasValue!=!maximum.HasValue)
                    diagnostics.Add($"{label} Direct requires both Minimum and Maximum or neither.");
                else if(minimum.HasValue&&minimum.Value>=maximum!.Value)
                    diagnostics.Add($"{label} requires Minimum < Maximum.");
                break;
            case ProcessingOutputOperation.Scale:
                if(!factor.HasValue||factor.Value<=0m)
                    diagnostics.Add($"{label} Scale requires Factor > 0.");
                RequireRange(label,minimum,maximum,diagnostics);
                break;
            case ProcessingOutputOperation.Linear:
                if(!factor.HasValue||factor.Value<0m)
                    diagnostics.Add($"{label} Linear requires Factor >= 0.");
                if(!offset.HasValue)
                    diagnostics.Add($"{label} Linear requires Offset.");
                RequireRange(label,minimum,maximum,diagnostics);
                break;
            case ProcessingOutputOperation.RangeMap:
                if(!inputMin.HasValue||!inputMax.HasValue||inputMin.Value>=inputMax!.Value)
                    diagnostics.Add($"{label} RangeMap requires InputMinimum < InputMaximum.");
                RequireRange(label,minimum,maximum,diagnostics);
                break;
            case ProcessingOutputOperation.WeightedCombine:
                RequireRange(label,minimum,maximum,diagnostics);
                break;
        }
        if(inputs==null||diagnostics.Count>before)return null;
        return new ProcessingOutputDefinition(config.EffectId,operation,Array.AsReadOnly(inputs.ToArray()),
            factor,offset,inputMin,inputMax,minimum,maximum);
    }

    private static void RequireRange(string label,decimal? minimum,decimal? maximum,List<string> diagnostics)
    {
        if(!minimum.HasValue||!maximum.HasValue)
            diagnostics.Add($"{label} requires Minimum and Maximum.");
        else if(minimum.Value>=maximum.Value)
            diagnostics.Add($"{label} requires Minimum < Maximum.");
    }

    private static List<ProcessingInputDefinition>? ValidateInputs(string ruleId,int outputIndex,
        List<ProcessingInputConfig>? configs,ProcessingOutputOperation operation,HashSet<string> known,
        List<string> diagnostics)
    {
        string label=$"Processing rule '{ruleId}': Output[{outputIndex}]";
        if(configs==null||configs.Count==0||configs.Count>MaxInputsPerOutput)
        {
            diagnostics.Add($"{label} Inputs count must be between 1 and {MaxInputsPerOutput}.");
            return null;
        }
        int expectedMin=operation==ProcessingOutputOperation.WeightedCombine?2:1;
        int expectedMax=operation==ProcessingOutputOperation.WeightedCombine?MaxInputsPerOutput:1;
        if(configs.Count<expectedMin||configs.Count>expectedMax)
        {
            diagnostics.Add($"{label} {operation} requires {expectedMin}..{expectedMax} inputs.");
            return null;
        }
        var result=new List<ProcessingInputDefinition>();
        var effectIds=new HashSet<string>(StringComparer.Ordinal);
        int before=diagnostics.Count;
        for(int index=0;index<configs.Count;index++)
        {
            var input=configs[index];
            if(input==null)
            {
                diagnostics.Add($"{label} Input[{index}] is null.");
                continue;
            }
            if(HasUnknownFields(input.Additional,out var unknown))
                diagnostics.Add($"{label} Input[{index}] unknown fields: {unknown}");
            if(string.IsNullOrWhiteSpace(input.EffectId)||!IsValidText(input.EffectId,ProcessingContract.MaxIdentifierLength))
            {
                diagnostics.Add($"{label} Input[{index}] EffectId is empty or invalid.");
                continue;
            }
            if(!known.Contains(input.EffectId))
                diagnostics.Add($"{label} Input[{index}] references unknown effect '{input.EffectId}'.");
            if(!effectIds.Add(input.EffectId))
                diagnostics.Add($"{label} duplicate input EffectId '{input.EffectId}'.");
            if(!input.Weight.HasValue||input.Weight.Value<=0m||input.Weight.Value>MaxWeight)
            {
                diagnostics.Add($"{label} Input '{input.EffectId}' Weight must be > 0 and <= {MaxWeight}.");
                continue;
            }
            if(!ProcessingMath.TryNormalizeConfiguredNumber(input.Weight.Value,out var weight)||weight<=0m)
            {
                diagnostics.Add($"{label} Input '{input.EffectId}' Weight is invalid.");
                continue;
            }
            if(!input.Missing.HasValue||!Enum.IsDefined(typeof(EvaluationMissingPolicy),input.Missing.Value))
            {
                diagnostics.Add($"{label} Input '{input.EffectId}' Missing policy is required.");
                continue;
            }
            if(!ValidateNumberField(input.AcceptedMinimum,$"{label} Input '{input.EffectId}' AcceptedMinimum",
                    MaxMagnitude,diagnostics,out var acceptedMin)||
                !ValidateNumberField(input.AcceptedMaximum,$"{label} Input '{input.EffectId}' AcceptedMaximum",
                    MaxMagnitude,diagnostics,out var acceptedMax))
                continue;
            if(acceptedMin.HasValue&&acceptedMax.HasValue&&acceptedMin.Value>acceptedMax.Value)
            {
                diagnostics.Add($"{label} Input '{input.EffectId}' AcceptedMinimum must be <= AcceptedMaximum.");
                continue;
            }
            result.Add(new ProcessingInputDefinition(input.EffectId,weight,input.Missing.Value,acceptedMin,acceptedMax));
        }
        if(diagnostics.Count>before)return null;
        result.Sort((left,right)=>StringComparer.Ordinal.Compare(left.EffectId,right.EffectId));
        return result;
    }

    private static ProcessingMachineEffectBinding? ValidateMachineBinding(string ruleId,string name,
        ProcessingMachineEffectBindingConfig? config,HashSet<string> outputEffectIds,List<string> diagnostics)
    {
        if(config==null)return null;
        int before=diagnostics.Count;
        string label=$"Processing rule '{ruleId}': MachineEffects.{name}";
        if(HasUnknownFields(config.Additional,out var unknown))
            diagnostics.Add($"{label} unknown fields: {unknown}");
        if(string.IsNullOrWhiteSpace(config.SourceEffectId)||!outputEffectIds.Contains(config.SourceEffectId))
            diagnostics.Add($"{label} must reference a declared output EffectId.");
        decimal? factor=null,offset=null;
        if(!TryRequiredNumber(config.Factor,MaxMagnitude,out factor)||
            !TryRequiredNumber(config.Offset,MaxMagnitude,out offset))
            diagnostics.Add($"{label} requires finite bounded Factor and Offset.");
        if(diagnostics.Count>before)return null;
        return new ProcessingMachineEffectBinding(config.SourceEffectId!,factor!.Value,offset!.Value);
    }

    private static bool ValidateNumberField(decimal? input,string field,decimal maxMagnitude,
        List<string> diagnostics,out decimal? normalized)
    {
        normalized=null;
        if(!input.HasValue)return true;
        if(Math.Abs(input.Value)>maxMagnitude||
            !ProcessingMath.TryNormalizeConfiguredNumber(input.Value,out var value))
        {
            diagnostics.Add($"{field} exceeds magnitude {maxMagnitude} or is invalid.");
            return false;
        }
        normalized=value;
        return true;
    }

    private static bool TryRequiredNumber(decimal? input,decimal maxMagnitude,out decimal? normalized)
    {
        normalized=null;
        if(!input.HasValue)return false;
        if(Math.Abs(input.Value)>maxMagnitude||
            !ProcessingMath.TryNormalizeConfiguredNumber(input.Value,out var value))
            return false;
        normalized=value;
        return true;
    }

    /// <summary>校验玩家显式加工规则定义；必须全部属于 PlayerExplicit 层且引用已知效果。</summary>
    internal static IReadOnlyList<string> ValidateExplicitRules(
        IReadOnlyList<ProcessingRuleDefinition>? rules,IReadOnlySet<string> knownEffectIds)
    {
        var diagnostics=new List<string>();
        if(rules==null)return diagnostics;
        foreach(var rule in rules)
        {
            if(rule==null)
            {
                diagnostics.Add("Explicit processing rule is null.");
                continue;
            }
            ValidateExplicitRule(rule,knownEffectIds,diagnostics);
        }
        diagnostics.Sort(StringComparer.Ordinal);
        return Array.AsReadOnly(diagnostics.ToArray());
    }

    private static void ValidateExplicitRule(ProcessingRuleDefinition rule,IReadOnlySet<string> known,
        List<string> diagnostics)
    {
        if(rule.Layer!=EvaluationRuleLayer.PlayerExplicit)
            diagnostics.Add($"Explicit processing rule '{rule.RuleId}' must use PlayerExplicit layer.");
        if(string.IsNullOrWhiteSpace(rule.OwnerId)||!IsValidText(rule.OwnerId,ProcessingContract.MaxIdentifierLength))
            diagnostics.Add($"Explicit processing rule '{rule.RuleId}': OwnerId is invalid.");
        if(string.IsNullOrWhiteSpace(rule.RuleId)||!IsValidText(rule.RuleId,ProcessingContract.MaxIdentifierLength))
            diagnostics.Add($"Explicit processing rule '{rule.RuleId}': RuleId is invalid.");
        if(string.IsNullOrWhiteSpace(rule.RuleRevision)||
            !IsValidText(rule.RuleRevision,ProcessingContract.MaxIdentifierLength))
            diagnostics.Add($"Explicit processing rule '{rule.RuleId}': RuleRevision is invalid.");
        ValidateExplicitList(rule.MachineIds,"MachineIds",rule.RuleId,diagnostics);
        ValidateExplicitList(rule.SpeciesIds,"SpeciesIds",rule.RuleId,diagnostics);
        ValidateExplicitList(rule.SourceItemIds,"SourceItemIds",rule.RuleId,diagnostics);
        ValidateExplicitList(rule.Categories,"Categories",rule.RuleId,diagnostics);
        ValidateExplicitList(rule.ProductKinds,"ProductKinds",rule.RuleId,diagnostics);
        if(rule.Outputs==null||rule.Outputs.Count==0||rule.Outputs.Count>MaxOutputsPerRule)
        {
            diagnostics.Add($"Explicit processing rule '{rule.RuleId}': Outputs count must be between 1 and {MaxOutputsPerRule}.");
            return;
        }
        var outputIds=new HashSet<string>(StringComparer.Ordinal);
        foreach(var output in rule.Outputs)
        {
            if(output==null)
            {
                diagnostics.Add($"Explicit processing rule '{rule.RuleId}': output is null.");
                continue;
            }
            if(string.IsNullOrWhiteSpace(output.EffectId)||!IsValidText(output.EffectId,ProcessingContract.MaxIdentifierLength))
                diagnostics.Add($"Explicit processing rule '{rule.RuleId}': output EffectId is invalid.");
            else if(!known.Contains(output.EffectId))
                diagnostics.Add($"Explicit processing rule '{rule.RuleId}': references unknown effect '{output.EffectId}'.");
            if(!string.IsNullOrWhiteSpace(output.EffectId)&&!outputIds.Add(output.EffectId))
                diagnostics.Add($"Explicit processing rule '{rule.RuleId}': duplicate output EffectId '{output.EffectId}'.");
            if(!Enum.IsDefined(typeof(ProcessingOutputOperation),output.Operation))
            {
                diagnostics.Add($"Explicit processing rule '{rule.RuleId}': output '{output.EffectId}' Operation is invalid.");
                continue;
            }
            ValidateExplicitOutput(rule.RuleId,output,known,diagnostics);
        }
        if(rule.ProductEconomicEffects!=null)
        {
            if(rule.ProductEconomicEffects.Count>MaxProductEconomicEffectsPerRule)
                diagnostics.Add($"Explicit processing rule '{rule.RuleId}': ProductEconomicEffects exceeds maximum {MaxProductEconomicEffectsPerRule} entries.");
            var seenEconomic=new HashSet<string>(StringComparer.Ordinal);
            foreach(var economic in rule.ProductEconomicEffects)
            {
                if(economic==null||!ProcessingEconomicEffectIds.IsKnown(economic.EffectId)||
                    !seenEconomic.Add(economic.EffectId??string.Empty))
                    diagnostics.Add($"Explicit processing rule '{rule.RuleId}': ProductEconomicEffects contains an invalid or duplicate entry.");
                else if(!outputIds.Contains(economic.SourceEffectId))
                    diagnostics.Add($"Explicit processing rule '{rule.RuleId}': ProductEconomicEffects '{economic.EffectId}' must reference a declared output EffectId.");
                else if(Math.Abs(economic.Factor)>MaxMagnitude||Math.Abs(economic.Offset)>MaxMagnitude)
                    diagnostics.Add($"Explicit processing rule '{rule.RuleId}': ProductEconomicEffects '{economic.EffectId}' exceeds magnitude limit.");
            }
        }
        if(rule.MachineEffects!=null)
        {
            ValidateExplicitMachineBinding(rule.RuleId,"ProcessingTimeReduction",
                rule.MachineEffects.ProcessingTimeReduction,outputIds,diagnostics);
            ValidateExplicitMachineBinding(rule.RuleId,"ProcessingOutputBonus",
                rule.MachineEffects.ProcessingOutputBonus,outputIds,diagnostics);
        }
    }

    private static void ValidateExplicitOutput(string ruleId,ProcessingOutputDefinition output,
        IReadOnlySet<string> known,List<string> diagnostics)
    {
        if(output.Inputs==null||output.Inputs.Count==0||output.Inputs.Count>MaxInputsPerOutput)
        {
            diagnostics.Add($"Explicit processing rule '{ruleId}': output '{output.EffectId}' input count is invalid.");
            return;
        }
        int expectedMin=output.Operation==ProcessingOutputOperation.WeightedCombine?2:1;
        int expectedMax=output.Operation==ProcessingOutputOperation.WeightedCombine?MaxInputsPerOutput:1;
        if(output.Inputs.Count<expectedMin||output.Inputs.Count>expectedMax)
            diagnostics.Add($"Explicit processing rule '{ruleId}': output '{output.EffectId}' input count is invalid for {output.Operation}.");
        var seenInputs=new HashSet<string>(StringComparer.Ordinal);
        foreach(var input in output.Inputs)
        {
            if(input==null||string.IsNullOrWhiteSpace(input.EffectId)||
                !IsValidText(input.EffectId,ProcessingContract.MaxIdentifierLength))
            {
                diagnostics.Add($"Explicit processing rule '{ruleId}': output '{output.EffectId}' input EffectId is invalid.");
                continue;
            }
            if(!known.Contains(input.EffectId))
                diagnostics.Add($"Explicit processing rule '{ruleId}': output '{output.EffectId}' input '{input.EffectId}' references unknown effect.");
            if(!seenInputs.Add(input.EffectId))
                diagnostics.Add($"Explicit processing rule '{ruleId}': output '{output.EffectId}' duplicate input '{input.EffectId}'.");
            if(input.Weight<=0m||input.Weight>MaxWeight)
                diagnostics.Add($"Explicit processing rule '{ruleId}': output '{output.EffectId}' input weight is invalid.");
            if(!Enum.IsDefined(typeof(EvaluationMissingPolicy),input.Missing))
                diagnostics.Add($"Explicit processing rule '{ruleId}': output '{output.EffectId}' input missing policy is invalid.");
            if(Math.Abs(input.AcceptedMinimum??0m)>MaxMagnitude||Math.Abs(input.AcceptedMaximum??0m)>MaxMagnitude)
                diagnostics.Add($"Explicit processing rule '{ruleId}': output '{output.EffectId}' input accepted range exceeds magnitude limit.");
            if(input.AcceptedMinimum.HasValue&&input.AcceptedMaximum.HasValue&&
                input.AcceptedMinimum.Value>input.AcceptedMaximum.Value)
                diagnostics.Add($"Explicit processing rule '{ruleId}': output '{output.EffectId}' input accepted range is invalid.");
        }
        foreach(var value in new[]{output.Factor,output.Offset,output.InputMinimum,output.InputMaximum,
                    output.Minimum,output.Maximum})
        {
            if(value.HasValue&&Math.Abs(value.Value)>MaxMagnitude)
                diagnostics.Add($"Explicit processing rule '{ruleId}': output '{output.EffectId}' parameter exceeds magnitude limit.");
        }
        if(output.Operation==ProcessingOutputOperation.Direct)
        {
            if(output.Factor.HasValue||output.Offset.HasValue||output.InputMinimum.HasValue||output.InputMaximum.HasValue)
                diagnostics.Add($"Explicit processing rule '{ruleId}': output '{output.EffectId}' Direct accepts no extra parameters.");
            if(output.Minimum.HasValue!=output.Maximum.HasValue||
                output.Minimum.HasValue&&output.Minimum.Value>=output.Maximum!.Value)
                diagnostics.Add($"Explicit processing rule '{ruleId}': output '{output.EffectId}' output range is invalid.");
        }
        else if(output.Operation==ProcessingOutputOperation.Scale)
        {
            if(!output.Factor.HasValue||output.Factor.Value<=0m||output.Offset.HasValue||
                output.InputMinimum.HasValue||output.InputMaximum.HasValue)
                diagnostics.Add($"Explicit processing rule '{ruleId}': output '{output.EffectId}' Scale parameters are invalid.");
            RequireExplicitRange(ruleId,output,diagnostics);
        }
        else if(output.Operation==ProcessingOutputOperation.Linear)
        {
            if(!output.Factor.HasValue||output.Factor.Value<0m||!output.Offset.HasValue||
                output.InputMinimum.HasValue||output.InputMaximum.HasValue)
                diagnostics.Add($"Explicit processing rule '{ruleId}': output '{output.EffectId}' Linear parameters are invalid.");
            RequireExplicitRange(ruleId,output,diagnostics);
        }
        else if(output.Operation==ProcessingOutputOperation.RangeMap)
        {
            if(!output.InputMinimum.HasValue||!output.InputMaximum.HasValue||
                output.InputMinimum.Value>=output.InputMaximum.Value||output.Factor.HasValue||output.Offset.HasValue)
                diagnostics.Add($"Explicit processing rule '{ruleId}': output '{output.EffectId}' RangeMap parameters are invalid.");
            RequireExplicitRange(ruleId,output,diagnostics);
        }
        else if(output.Operation==ProcessingOutputOperation.WeightedCombine)
        {
            if(output.Factor.HasValue||output.Offset.HasValue||output.InputMinimum.HasValue||output.InputMaximum.HasValue)
                diagnostics.Add($"Explicit processing rule '{ruleId}': output '{output.EffectId}' WeightedCombine accepts no extra parameters.");
            RequireExplicitRange(ruleId,output,diagnostics);
        }
    }

    private static void RequireExplicitRange(string ruleId,ProcessingOutputDefinition output,List<string> diagnostics)
    {
        if(!output.Minimum.HasValue||!output.Maximum.HasValue||output.Minimum.Value>=output.Maximum.Value)
            diagnostics.Add($"Explicit processing rule '{ruleId}': output '{output.EffectId}' requires Minimum < Maximum.");
    }

    private static void ValidateExplicitMachineBinding(string ruleId,string name,
        ProcessingMachineEffectBinding? binding,HashSet<string> outputIds,List<string> diagnostics)
    {
        if(binding==null)return;
        if(!outputIds.Contains(binding.SourceEffectId))
            diagnostics.Add($"Explicit processing rule '{ruleId}': MachineEffects.{name} must reference a declared output EffectId.");
        if(Math.Abs(binding.Factor)>MaxMagnitude||Math.Abs(binding.Offset)>MaxMagnitude)
            diagnostics.Add($"Explicit processing rule '{ruleId}': MachineEffects.{name} exceeds magnitude limit.");
    }

    private static void ValidateExplicitList(IReadOnlyList<string>? values,string field,string ruleId,
        List<string> diagnostics)
    {
        if(values==null)
        {
            diagnostics.Add($"Explicit processing rule '{ruleId}': {field} is null.");
            return;
        }
        if(values.Count>MaxConstraintEntries)
        {
            diagnostics.Add($"Explicit processing rule '{ruleId}': {field} exceeds maximum {MaxConstraintEntries} entries.");
            return;
        }
        var seen=new HashSet<string>(StringComparer.Ordinal);
        foreach(var value in values)
        {
            if(string.IsNullOrWhiteSpace(value)||!IsValidText(value,ProcessingContract.MaxIdentifierLength))
                diagnostics.Add($"Explicit processing rule '{ruleId}': {field} contains an invalid value.");
            else if(!seen.Add(value))
                diagnostics.Add($"Explicit processing rule '{ruleId}': {field} contains duplicate value '{value}'.");
        }
    }

    internal static bool HasUnknownFields(Dictionary<string,JsonElement>? additional,out string names)
    {
        if(additional==null||additional.Count==0)
        {
            names=string.Empty;
            return false;
        }
        names=string.Join(", ",additional.Keys.OrderBy(key=>key,StringComparer.Ordinal));
        return true;
    }

    internal static bool IsValidText(string value,int maxLength)=>
        value.Length>0&&value.Length<=maxLength&&value.Trim()==value&&
        !value.Any(char.IsWhiteSpace)&&!value.Any(char.IsControl);
}

/// <summary>加工规则规范化指纹与规则集写入；独立版本域，不绑定模组版本。</summary>
internal static class ProcessingFingerprint
{
    internal static string RuleContent(ProcessingRuleDefinition rule)
    {
        if(rule==null)return string.Empty;
        try
        {
            using var stream=new MemoryStream();
            using(var writer=new Utf8JsonWriter(stream))
            {
                writer.WriteStartObject();
                WriteRuleBody(writer,rule,includeIdentity:false);
                writer.WriteEndObject();
            }
            return Hash(ProcessingContract.RuleFingerprintDomain,stream.ToArray());
        }
        catch(InvalidOperationException)
        {
            return string.Empty;
        }
    }

    internal static void WriteRuleBody(Utf8JsonWriter writer,ProcessingRuleDefinition rule,bool includeIdentity)
    {
        if(includeIdentity)
        {
            writer.WriteString("OwnerId",rule.OwnerId);
            writer.WriteString("PackVersion",rule.PackVersion);
            writer.WriteString("RuleId",rule.RuleId);
        }
        writer.WriteString("RuleRevision",rule.RuleRevision);
        writer.WriteNumber("Layer",(int)rule.Layer);
        WriteStrings(writer,"MachineIds",rule.MachineIds);
        WriteStrings(writer,"SpeciesIds",rule.SpeciesIds);
        WriteStrings(writer,"SourceItemIds",rule.SourceItemIds);
        WriteStrings(writer,"Categories",rule.Categories);
        WriteStrings(writer,"ProductKinds",rule.ProductKinds);
        writer.WriteStartArray("Outputs");
        foreach(var output in rule.Outputs.OrderBy(item=>item.EffectId,StringComparer.Ordinal))
        {
            writer.WriteStartObject();
            writer.WriteString("EffectId",output.EffectId);
            writer.WriteNumber("Operation",(int)output.Operation);
            WriteNullableDecimal(writer,"Factor",output.Factor);
            WriteNullableDecimal(writer,"Offset",output.Offset);
            WriteNullableDecimal(writer,"InputMinimum",output.InputMinimum);
            WriteNullableDecimal(writer,"InputMaximum",output.InputMaximum);
            WriteNullableDecimal(writer,"Minimum",output.Minimum);
            WriteNullableDecimal(writer,"Maximum",output.Maximum);
            writer.WriteStartArray("Inputs");
            foreach(var input in output.Inputs.OrderBy(item=>item.EffectId,StringComparer.Ordinal))
            {
                writer.WriteStartObject();
                writer.WriteString("EffectId",input.EffectId);
                WriteDecimal(writer,"Weight",input.Weight);
                writer.WriteNumber("Missing",(int)input.Missing);
                WriteNullableDecimal(writer,"AcceptedMinimum",input.AcceptedMinimum);
                WriteNullableDecimal(writer,"AcceptedMaximum",input.AcceptedMaximum);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        writer.WriteStartArray("ProductEconomicEffects");
        foreach(var economic in (rule.ProductEconomicEffects??Array.Empty<ProcessingProductEconomicEffectDefinition>())
                     .OrderBy(item=>item.EffectId,StringComparer.Ordinal))
        {
            writer.WriteStartObject();
            writer.WriteString("EffectId",economic.EffectId);
            writer.WriteString("SourceEffectId",economic.SourceEffectId);
            WriteDecimal(writer,"Factor",economic.Factor);
            WriteDecimal(writer,"Offset",economic.Offset);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        WriteBinding(writer,"ProcessingTimeReduction",rule.MachineEffects?.ProcessingTimeReduction);
        WriteBinding(writer,"ProcessingOutputBonus",rule.MachineEffects?.ProcessingOutputBonus);
    }

    private static void WriteBinding(Utf8JsonWriter writer,string name,ProcessingMachineEffectBinding? binding)
    {
        if(binding==null)
        {
            writer.WriteNull(name);
            return;
        }
        writer.WriteStartObject(name);
        writer.WriteString("SourceEffectId",binding.SourceEffectId);
        WriteDecimal(writer,"Factor",binding.Factor);
        WriteDecimal(writer,"Offset",binding.Offset);
        writer.WriteEndObject();
    }

    private static void WriteStrings(Utf8JsonWriter writer,string name,IEnumerable<string> values)
    {
        writer.WriteStartArray(name);
        foreach(var value in values.OrderBy(item=>item,StringComparer.Ordinal))writer.WriteStringValue(value);
        writer.WriteEndArray();
    }

    private static void WriteDecimal(Utf8JsonWriter writer,string name,decimal value)
    {
        writer.WritePropertyName(name);
        WriteDecimalValue(writer,value);
    }

    private static void WriteNullableDecimal(Utf8JsonWriter writer,string name,decimal? value)
    {
        if(!value.HasValue)
        {
            writer.WriteNull(name);
            return;
        }
        WriteDecimal(writer,name,value.Value);
    }

    private static void WriteDecimalValue(Utf8JsonWriter writer,decimal value)
    {
        if(value==0m)
        {
            writer.WriteNumberValue(0);
            return;
        }
        writer.WriteNumberValue(decimal.Parse(EvaluationFingerprint.NormalizeDecimal(value),
            CultureInfo.InvariantCulture));
    }

    internal static string Hash(string domain,byte[] bytes)=>
        domain+Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}

/// <summary>B7.3-A 官方默认加工转换规则；初始系数为可配置初始平衡值（B10 待平衡）。</summary>
internal static class BaseProcessingContent
{
    private sealed record ProductDefaults(string Slug,string MachineId,string ProductKind,
        string[] SourceItemIds,decimal Sweetness,decimal Acidity,decimal Aroma,decimal Spiciness);

    private static readonly ProductDefaults[] Defaults=
    {
        new("keg.wine",ProcessingVanillaIds.KegMachineId,ProcessingVanillaIds.WineProductKind,
            Array.Empty<string>(),0.75m,1.15m,1.25m,0.80m),
        new("keg.juice",ProcessingVanillaIds.KegMachineId,ProcessingVanillaIds.JuiceProductKind,
            Array.Empty<string>(),1.00m,1.00m,1.00m,0.90m),
        new("preserves_jar.jelly",ProcessingVanillaIds.PreservesJarMachineId,ProcessingVanillaIds.JellyProductKind,
            Array.Empty<string>(),1.25m,0.90m,1.15m,0.85m),
        new("preserves_jar.pickle",ProcessingVanillaIds.PreservesJarMachineId,ProcessingVanillaIds.PickleProductKind,
            Array.Empty<string>(),0.80m,1.25m,1.05m,1.20m),
        new("oil_maker.oil",ProcessingVanillaIds.OilMakerMachineId,ProcessingVanillaIds.OilProductKind,
            Array.Empty<string>(),0.85m,0.85m,1.10m,0.90m),
        new("oil_maker.truffle_oil",ProcessingVanillaIds.OilMakerMachineId,ProcessingVanillaIds.TruffleOilProductKind,
            Array.Empty<string>(),0.80m,0.90m,1.30m,0.95m),
        new("dehydrator.dried_fruit",ProcessingVanillaIds.DehydratorMachineId,ProcessingVanillaIds.DriedFruitProductKind,
            Array.Empty<string>(),1.30m,1.10m,1.15m,0.90m),
        new("dehydrator.dried_mushrooms",ProcessingVanillaIds.DehydratorMachineId,
            ProcessingVanillaIds.DriedMushroomsProductKind,Array.Empty<string>(),0.75m,0.85m,1.30m,1.10m),
        new("dehydrator.raisins",ProcessingVanillaIds.DehydratorMachineId,ProcessingVanillaIds.RaisinsProductKind,
            new[]{ProcessingVanillaIds.GrapeItemId},1.35m,1.05m,1.15m,0.85m)
    };

    /// <summary>构造与 assets/evaluation.json 等价的官方默认加工映射配置。</summary>
    internal static EvaluationProcessingMappingsConfig DefaultMappingsConfig()=>new()
    {
        ContractVersion=BaseEvaluationContent.ProcessingContractVersion,
        Status=BaseEvaluationContent.ProcessingActiveStatus,
        Rules=DefaultRules()
    };

    /// <summary>构造 B7.1/B7.2 旧占位配置；校验仍兼容但不再声明实际转换规则。</summary>
    internal static EvaluationProcessingMappingsConfig LegacyPlaceholderConfig()=>new()
    {
        ContractVersion=BaseEvaluationContent.LegacyProcessingContractVersion,
        Status=BaseEvaluationContent.LegacyProcessingPendingStatus
    };

    internal static List<ProcessingRuleConfig> DefaultRules()=>Defaults.Select(BuildRule).ToList();

    private static ProcessingRuleConfig BuildRule(ProductDefaults defaults)
    {
        string effect(string name)=>BaseOfficialContent.OwnerId+".effect."+name;
        ProcessingInputConfig input(string name,decimal acceptedMin,decimal acceptedMax)=>new()
        {
            EffectId=effect(name),Weight=1m,Missing=EvaluationMissingPolicy.Optional,
            AcceptedMinimum=acceptedMin,AcceptedMaximum=acceptedMax
        };
        ProcessingOutputConfig scale(string name,decimal factor,decimal min,decimal max,
            decimal acceptedMin,decimal acceptedMax)=>new()
        {
            EffectId=effect(name),Operation=ProcessingOutputOperation.Scale,
            Inputs=new(){input(name,acceptedMin,acceptedMax)},Factor=factor,Minimum=min,Maximum=max
        };
        ProcessingOutputConfig direct(string name,decimal min,decimal max,decimal acceptedMin,decimal acceptedMax)=>new()
        {
            EffectId=effect(name),Operation=ProcessingOutputOperation.Direct,
            Inputs=new(){input(name,acceptedMin,acceptedMax)},Minimum=min,Maximum=max
        };
        return new ProcessingRuleConfig
        {
            RuleId=BaseOfficialContent.OwnerId+".processing.rule."+defaults.Slug,
            RuleRevision="1.0.0",
            Layer=EvaluationRuleLayer.BaseDefault,
            MachineIds=new List<string>{defaults.MachineId},
            SpeciesIds=new List<string>(),
            SourceItemIds=new List<string>(defaults.SourceItemIds),
            Categories=new List<string>(),
            ProductKinds=new List<string>{defaults.ProductKind},
            Outputs=new List<ProcessingOutputConfig>
            {
                scale("sweetness",defaults.Sweetness,0m,1m,0m,1m),
                scale("acidity",defaults.Acidity,0m,1m,0m,1m),
                scale("aroma",defaults.Aroma,0m,1m,0m,1m),
                scale("spiciness",defaults.Spiciness,0m,1m,0m,1m),
                direct("processing_bonus",0m,0.5m,0m,0.5m),
                direct("nutrition_multiplier",0.8m,1.5m,0.8m,1.5m),
                direct("healing_multiplier",0.8m,1.5m,0.8m,1.5m)
            },
            ProductEconomicEffects=new List<ProcessingProductEconomicEffectConfig>
            {
                new(){EffectId=ProcessingEconomicEffectIds.ProcessedSalePriceBonus,
                    SourceEffectId=effect("processing_bonus"),Factor=1m,Offset=0m},
                new(){EffectId=ProcessingEconomicEffectIds.HealthRecoveryBonus,
                    SourceEffectId=effect("healing_multiplier"),Factor=1m,Offset=-1m},
                new(){EffectId=ProcessingEconomicEffectIds.StaminaRecoveryBonus,
                    SourceEffectId=effect("nutrition_multiplier"),Factor=1m,Offset=-1m}
            },
            MachineEffects=new ProcessingMachineEffectsConfig
            {
                ProcessingTimeReduction=new()
                {
                    SourceEffectId=effect("processing_bonus"),Factor=0.6m,Offset=0m
                },
                ProcessingOutputBonus=new()
                {
                    SourceEffectId=effect("processing_bonus"),Factor=0.5m,Offset=0m
                }
            }
        };
    }
}
