using System.Globalization;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace StardewGenetics.Base;

/// <summary>等级阈值内容配置；使用 0—10000 定点整数。</summary>
internal sealed class EvaluationGradeThresholdsConfig
{
    public int? OrdinaryMin {get;set;}=4000;
    public int? GoodMin {get;set;}=6000;
    public int? ExcellentMin {get;set;}=8000;
    public int? OutstandingMin {get;set;}=9500;

    [JsonExtensionData]
    public Dictionary<string,JsonElement>? Additional {get;set;}
}

/// <summary>阈值曲线阶梯点内容配置；UpTo 为包含上界，null 表示兜底。</summary>
internal sealed class EvaluationThresholdPointConfig
{
    public decimal? UpTo {get;set;}
    public int? Score {get;set;}

    [JsonExtensionData]
    public Dictionary<string,JsonElement>? Additional {get;set;}
}

/// <summary>评价曲线内容配置；仅使用与 Type 对应的参数。</summary>
internal sealed class EvaluationCurveConfig
{
    public EvaluationCurveKind? Type {get;set;}
    public decimal? Min {get;set;}
    public decimal? Max {get;set;}
    public decimal? IdealMin {get;set;}
    public decimal? IdealMax {get;set;}
    public List<EvaluationThresholdPointConfig>? Points {get;set;}

    [JsonExtensionData]
    public Dictionary<string,JsonElement>? Additional {get;set;}
}

/// <summary>单条评价准则内容配置。</summary>
internal sealed class EvaluationCriterionConfig
{
    public string? EffectId {get;set;}
    public decimal? Weight {get;set;}
    public EvaluationMissingPolicy? Missing {get;set;}
    public EvaluationCurveConfig? Curve {get;set;}

    [JsonExtensionData]
    public Dictionary<string,JsonElement>? Additional {get;set;}
}

/// <summary>用途评价规则内容配置；Layer 省略时按匹配范围推断。</summary>
internal sealed class EvaluationRuleConfig
{
    public string? RuleId {get;set;}
    public string? UseId {get;set;}
    public EvaluationRuleLayer? Layer {get;set;}
    public List<EvaluationSubjectKind>? SubjectKinds {get;set;}
    public List<string>? SpeciesIds {get;set;}
    public List<string>? MachineIds {get;set;}
    public List<string>? Categories {get;set;}
    public List<string>? ItemIds {get;set;}
    public List<string>? ProductKinds {get;set;}
    public List<EvaluationCriterionConfig>? Criteria {get;set;}

    [JsonExtensionData]
    public Dictionary<string,JsonElement>? Additional {get;set;}
}

/// <summary>遗传经济效果配置契约；本轮仅校验与暴露，不接入实际经济结算。</summary>
internal sealed class EvaluationEconomicEffectsConfig
{
    public decimal? GrowthTimeReductionCap {get;set;}
    public decimal? HarvestQuantityBonusCap {get;set;}
    public decimal? RawSalePriceBonusCap {get;set;}
    public decimal? ProcessingTimeReductionCap {get;set;}
    public decimal? ProcessingOutputBonusCap {get;set;}
    public decimal? ProcessedSalePriceBonusCap {get;set;}
    public decimal? HealthRecoveryBonusCap {get;set;}
    public decimal? StaminaRecoveryBonusCap {get;set;}
    public bool? ApplyProcessingTimeReductionToCrossDayMachines {get;set;}

    [JsonExtensionData]
    public Dictionary<string,JsonElement>? Additional {get;set;}
}

/// <summary>加工表型映射契约：旧版 ContractVersion 0/PendingB7.3A 占位保持兼容，ContractVersion 1/Active 声明实际转换规则。</summary>
internal sealed class EvaluationProcessingMappingsConfig
{
    public int? ContractVersion {get;set;}
    public string? Status {get;set;}
    public List<ProcessingRuleConfig>? Rules {get;set;}

    [JsonExtensionData]
    public Dictionary<string,JsonElement>? Additional {get;set;}
}

/// <summary>B7.2 品鉴感官性状配置；仅声明哪些既有/扩展效果可作为合法感官体验展示，不新增默认性状。</summary>
internal sealed class EvaluationTastingConfig
{
    public List<string>? SensoryEffectIds {get;set;}

    [JsonExtensionData]
    public Dictionary<string,JsonElement>? Additional {get;set;}
}

/// <summary>StardewGenetics.Base/EvaluationContent 内容包；支持 Content Patcher 编辑最终资产字典。</summary>
internal sealed class EvaluationContentPack
{
    public int FormatVersion {get;set;}=BaseEvaluationContent.CurrentFormatVersion;
    public string? OwnerId {get;set;}=BaseOfficialContent.OwnerId;
    public string? Version {get;set;}
    public EvaluationGradeThresholdsConfig? GradeThresholds {get;set;}=new();
    public List<EvaluationRuleConfig>? Rules {get;set;}=new();
    public EvaluationEconomicEffectsConfig? EconomicEffects {get;set;}
    public EvaluationProcessingMappingsConfig? ProcessingMappings {get;set;}
    public EvaluationTastingConfig? Tasting {get;set;}

    [JsonExtensionData]
    public Dictionary<string,JsonElement>? Additional {get;set;}
}

/// <summary>通过校验的经济效果定义（八项遗传收益上限与跨日机器时间豁免固定关闭）。</summary>
internal sealed record EvaluationEconomicEffectsDefinition(
    decimal GrowthTimeReductionCap,
    decimal HarvestQuantityBonusCap,
    decimal RawSalePriceBonusCap,
    decimal ProcessingTimeReductionCap,
    decimal ProcessingOutputBonusCap,
    decimal ProcessedSalePriceBonusCap,
    decimal HealthRecoveryBonusCap,
    decimal StaminaRecoveryBonusCap,
    bool ApplyProcessingTimeReductionToCrossDayMachines);

/// <summary>已校验的加工映射契约标记；RuleCount 为当前契约声明的有效加工规则数量。</summary>
internal sealed record EvaluationProcessingContractDefinition(int ContractVersion,string Status,int RuleCount);

/// <summary>有效内容包元数据，参与规则集指纹与诊断。</summary>
internal sealed record EvaluationPackInfo(string OwnerId,string Version,int FormatVersion);

/// <summary>不可变有效评价规则集；包含指纹、有效包、经济契约与诊断。</summary>
internal sealed class EvaluationRuleSet
{
    internal EvaluationRuleSet(
        IReadOnlyList<EvaluationRuleDefinition> rules,
        IReadOnlyList<EvaluationPackInfo> packs,
        IReadOnlyDictionary<string,EvaluationEconomicEffectsDefinition> economicEffects,
        IReadOnlyDictionary<string,EvaluationProcessingContractDefinition> processingContracts,
        IReadOnlyList<string> diagnostics,
        IReadOnlySet<string> knownEffectIds,
        bool isTrusted,
        IReadOnlyList<string>? tastingSensoryEffectIds=null,
        IReadOnlyList<string>? officialTastingSensoryEffectIds=null,
        IReadOnlyList<ProcessingRuleDefinition>? processingRules=null)
    {
        Rules=rules??Array.Empty<EvaluationRuleDefinition>();
        Packs=packs??Array.Empty<EvaluationPackInfo>();
        EconomicEffects=economicEffects??new Dictionary<string,EvaluationEconomicEffectsDefinition>(StringComparer.Ordinal);
        ProcessingContracts=processingContracts??new Dictionary<string,EvaluationProcessingContractDefinition>(StringComparer.Ordinal);
        Diagnostics=diagnostics??Array.Empty<string>();
        KnownEffectIds=knownEffectIds??new HashSet<string>(StringComparer.Ordinal);
        IsTrusted=isTrusted;
        TastingSensoryEffectIds=Array.AsReadOnly((tastingSensoryEffectIds??Array.Empty<string>())
            .Where(id=>!string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal)
            .OrderBy(id=>id,StringComparer.Ordinal).ToArray());
        OfficialTastingSensoryEffectIds=Array.AsReadOnly((officialTastingSensoryEffectIds??Array.Empty<string>())
            .Where(id=>!string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal)
            .OrderBy(id=>id,StringComparer.Ordinal).ToArray());
        UseIds=Array.AsReadOnly(Rules.Select(rule=>rule.UseId).Distinct(StringComparer.Ordinal)
            .OrderBy(id=>id,StringComparer.Ordinal).ToArray());
        ProcessingRules=Array.AsReadOnly((processingRules??Array.Empty<ProcessingRuleDefinition>())
            .OrderBy(rule=>rule.OwnerId,StringComparer.Ordinal)
            .ThenBy(rule=>rule.RuleId,StringComparer.Ordinal).ToArray());
        Fingerprint=EvaluationFingerprint.RuleSet(Rules,Packs,EconomicEffects,ProcessingContracts,
            TastingSensoryEffectIds,ProcessingRules);
        var grouped=new Dictionary<string,List<EvaluationRuleDefinition>>(StringComparer.Ordinal);
        foreach(var rule in Rules)
        {
            if(!grouped.TryGetValue(rule.UseId,out var list))
            {
                list=new List<EvaluationRuleDefinition>();
                grouped[rule.UseId]=list;
            }
            list.Add(rule);
            ruleFingerprints.TryAdd(rule,EvaluationFingerprint.RuleContent(rule));
        }
        rulesByUseId=new Dictionary<string,IReadOnlyList<EvaluationRuleDefinition>>(StringComparer.Ordinal);
        foreach(var pair in grouped)
            rulesByUseId[pair.Key]=Array.AsReadOnly(pair.Value.ToArray());
    }

    private readonly Dictionary<string,IReadOnlyList<EvaluationRuleDefinition>> rulesByUseId;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<EvaluationRuleDefinition,string> ruleFingerprints=
        new();

    /// <summary>按用途预分组返回规则，避免每次解析扫描全部规则并重复校验用途 ID。</summary>
    internal IReadOnlyList<EvaluationRuleDefinition> RulesForUse(string useId)=>
        !string.IsNullOrWhiteSpace(useId)&&rulesByUseId.TryGetValue(useId,out var rules)
            ?rules
            :Array.Empty<EvaluationRuleDefinition>();

    /// <summary>返回规则内容指纹；规则集内规则使用预计算缓存，显式规则按需缓存。</summary>
    internal string RuleContentFingerprint(EvaluationRuleDefinition rule)
    {
        if(rule==null)return string.Empty;
        return ruleFingerprints.GetOrAdd(rule,EvaluationFingerprint.RuleContent);
    }

    internal IReadOnlyList<EvaluationRuleDefinition> Rules {get;}
    internal IReadOnlyList<EvaluationPackInfo> Packs {get;}
    internal IReadOnlyDictionary<string,EvaluationEconomicEffectsDefinition> EconomicEffects {get;}
    internal IReadOnlyDictionary<string,EvaluationProcessingContractDefinition> ProcessingContracts {get;}
    internal IReadOnlyList<ProcessingRuleDefinition> ProcessingRules {get;}
    internal IReadOnlyList<string> Diagnostics {get;}
    internal IReadOnlySet<string> KnownEffectIds {get;}
    internal IReadOnlyList<string> UseIds {get;}
    internal IReadOnlyList<string> TastingSensoryEffectIds {get;}
    internal IReadOnlyList<string> OfficialTastingSensoryEffectIds {get;}
    internal string Fingerprint {get;}
    internal bool IsTrusted {get;}

    /// <summary>取得 Base 官方经济效果配置契约；缺失时返回 null。</summary>
    internal EvaluationEconomicEffectsDefinition? OfficialEconomicEffects=>
        EconomicEffects.TryGetValue(BaseOfficialContent.OwnerId,out var value)?value:null;
}

/// <summary>内容校验结果；非法包被隔离并记录诊断，合法包继续生效。</summary>
internal sealed class EvaluationContentValidationResult
{
    internal EvaluationContentValidationResult(EvaluationRuleSet ruleSet,
        IReadOnlyList<string> diagnostics,IReadOnlySet<string> validOwners)
    {
        RuleSet=ruleSet;
        Diagnostics=diagnostics;
        ValidOwners=validOwners;
    }

    internal EvaluationRuleSet RuleSet {get;}
    internal IReadOnlyList<string> Diagnostics {get;}
    internal IReadOnlySet<string> ValidOwners {get;}
}

/// <summary>EvaluationContent 官方资产加载、默认规则与严格校验入口。</summary>
internal static class BaseEvaluationContent
{
    internal const int CurrentFormatVersion=1;
    internal const int ProcessingContractVersion=1;
    internal const string ProcessingActiveStatus="Active";
    internal const int LegacyProcessingContractVersion=0;
    internal const string LegacyProcessingPendingStatus="PendingB7.3A";
    internal const string ProcessingPendingStatus=LegacyProcessingPendingStatus;

    internal const string ProductionUseId=BaseOfficialContent.OwnerId+".use.production";
    internal const string FreshEatingUseId=BaseOfficialContent.OwnerId+".use.fresh_eating";
    internal const string ProcessingUseId=BaseOfficialContent.OwnerId+".use.processing";
    internal const string CookingUseId=BaseOfficialContent.OwnerId+".use.cooking";
    internal const string OrnamentalUseId=BaseOfficialContent.OwnerId+".use.ornamental";
    internal const string CommercialUseId=BaseOfficialContent.OwnerId+".use.commercial";

    internal static readonly JsonSerializerOptions SerializerOptions=new()
    {
        PropertyNameCaseInsensitive=true,
        WriteIndented=true,
        Converters={new JsonStringEnumConverter(null,false)}
    };

    /// <summary>取得 Base 官方已知效果 ID 集合，供默认规则校验与降级使用。</summary>
    internal static IReadOnlyCollection<string> OfficialKnownEffectIds()
    {
        var set=new HashSet<string>(StringComparer.Ordinal)
        {
            BaseOfficialContent.GrowthSpeedEffectId,
            BaseOfficialContent.FlowerColorEffectId
        };
        foreach(var name in BaseOfficialContent.BaseEffectNames)
            set.Add(BaseOfficialContent.OwnerId+".effect."+name);
        return set;
    }

    /// <summary>构造与 assets/evaluation.json 等价的官方默认内容包。</summary>
    internal static EvaluationContentPack DefaultPack()
    {
        string effect(string name)=>BaseOfficialContent.OwnerId+".effect."+name;
        string rule(string name)=>BaseOfficialContent.OwnerId+".rule."+name;
        EvaluationCriterionConfig criterion(string effectId,decimal weight,EvaluationMissingPolicy missing,
            EvaluationCurveConfig curve)=>new()
        {
            EffectId=effectId,Weight=weight,Missing=missing,Curve=curve
        };
        EvaluationCurveConfig positive(decimal min,decimal max)=>new()
        {
            Type=EvaluationCurveKind.Positive,Min=min,Max=max
        };
        EvaluationCurveConfig inverse(decimal min,decimal max)=>new()
        {
            Type=EvaluationCurveKind.Inverse,Min=min,Max=max
        };
        EvaluationCurveConfig optimal(decimal min,decimal idealMin,decimal idealMax,decimal max)=>new()
        {
            Type=EvaluationCurveKind.Optimal,Min=min,IdealMin=idealMin,IdealMax=idealMax,Max=max
        };
        var rawKinds=new List<EvaluationSubjectKind>{EvaluationSubjectKind.RawMaterial};
        return new EvaluationContentPack
        {
            FormatVersion=CurrentFormatVersion,
            OwnerId=BaseOfficialContent.OwnerId,
            Version="1.0.0",
            GradeThresholds=new EvaluationGradeThresholdsConfig
            {
                OrdinaryMin=4000,GoodMin=6000,ExcellentMin=8000,OutstandingMin=9500
            },
            Rules=new List<EvaluationRuleConfig>
            {
                new()
                {
                    RuleId=rule("production.default"),UseId=ProductionUseId,Layer=EvaluationRuleLayer.BaseDefault,
                    SubjectKinds=new List<EvaluationSubjectKind>(rawKinds),
                    Criteria=new List<EvaluationCriterionConfig>
                    {
                        criterion(effect("yield_bonus"),3m,EvaluationMissingPolicy.Required,positive(0m,0.6m)),
                        criterion(BaseOfficialContent.GrowthSpeedEffectId,2m,EvaluationMissingPolicy.Optional,positive(1.0m,1.3m)),
                        criterion(effect("regrowth_speed"),1m,EvaluationMissingPolicy.Optional,positive(1.0m,1.3m))
                    }
                },
                new()
                {
                    RuleId=rule("fresh_eating.default"),UseId=FreshEatingUseId,Layer=EvaluationRuleLayer.BaseDefault,
                    SubjectKinds=new List<EvaluationSubjectKind>(rawKinds),
                    Criteria=new List<EvaluationCriterionConfig>
                    {
                        criterion(effect("nutrition_multiplier"),2m,EvaluationMissingPolicy.Optional,positive(1.0m,1.5m)),
                        criterion(effect("healing_multiplier"),2m,EvaluationMissingPolicy.Optional,positive(1.0m,1.5m)),
                        criterion(effect("sweetness"),2m,EvaluationMissingPolicy.Optional,positive(0m,1m)),
                        criterion(effect("acidity"),1m,EvaluationMissingPolicy.Optional,optimal(0m,0.15m,0.5m,1m)),
                        criterion(effect("aroma"),1.5m,EvaluationMissingPolicy.Optional,positive(0m,1m)),
                        criterion(effect("spiciness"),1m,EvaluationMissingPolicy.Optional,inverse(0m,1m))
                    }
                },
                new()
                {
                    RuleId=rule("processing.default"),UseId=ProcessingUseId,Layer=EvaluationRuleLayer.BaseDefault,
                    SubjectKinds=new List<EvaluationSubjectKind>(rawKinds),
                    Criteria=new List<EvaluationCriterionConfig>
                    {
                        criterion(effect("processing_bonus"),3m,EvaluationMissingPolicy.Required,positive(0m,0.5m)),
                        criterion(effect("sweetness"),1.5m,EvaluationMissingPolicy.Optional,positive(0m,1m)),
                        criterion(effect("acidity"),1m,EvaluationMissingPolicy.Optional,positive(0m,1m)),
                        criterion(effect("aroma"),1.5m,EvaluationMissingPolicy.Optional,positive(0m,1m))
                    }
                },
                new()
                {
                    RuleId=rule("cooking.default"),UseId=CookingUseId,Layer=EvaluationRuleLayer.BaseDefault,
                    SubjectKinds=new List<EvaluationSubjectKind>(rawKinds),
                    Criteria=new List<EvaluationCriterionConfig>
                    {
                        criterion(effect("spiciness"),2m,EvaluationMissingPolicy.Optional,optimal(0m,0.2m,0.6m,1m)),
                        criterion(effect("aroma"),2m,EvaluationMissingPolicy.Optional,positive(0m,1m)),
                        criterion(effect("acidity"),1.5m,EvaluationMissingPolicy.Optional,optimal(0m,0.15m,0.5m,1m)),
                        criterion(effect("nutrition_multiplier"),1m,EvaluationMissingPolicy.Optional,positive(1.0m,1.5m))
                    }
                },
                new()
                {
                    RuleId=rule("ornamental.default"),UseId=OrnamentalUseId,Layer=EvaluationRuleLayer.Category,
                    SubjectKinds=new List<EvaluationSubjectKind>(rawKinds),
                    Categories=new List<string>{"flower"},
                    Criteria=new List<EvaluationCriterionConfig>
                    {
                        criterion(effect("fruit_gloss"),3m,EvaluationMissingPolicy.Required,positive(0m,1m))
                    }
                },
                new()
                {
                    RuleId=rule("commercial.default"),UseId=CommercialUseId,Layer=EvaluationRuleLayer.BaseDefault,
                    SubjectKinds=new List<EvaluationSubjectKind>(rawKinds),
                    Criteria=new List<EvaluationCriterionConfig>
                    {
                        criterion(effect("market_value_multiplier"),3m,EvaluationMissingPolicy.Required,new EvaluationCurveConfig
                        {
                            Type=EvaluationCurveKind.Threshold,
                            Points=new List<EvaluationThresholdPointConfig>
                            {
                                new(){UpTo=1.0m,Score=2500},
                                new(){UpTo=1.2m,Score=7000},
                                new(){UpTo=null,Score=10000}
                            }
                        }),
                        criterion(effect("yield_bonus"),2m,EvaluationMissingPolicy.Optional,positive(0m,0.6m)),
                        criterion(effect("processing_bonus"),1m,EvaluationMissingPolicy.Optional,positive(0m,0.5m))
                    }
                }
            },
            EconomicEffects=DefaultEconomicEffectsConfig(),
            ProcessingMappings=BaseProcessingContent.DefaultMappingsConfig(),
            Tasting=DefaultTastingConfig()
        };
    }

    /// <summary>官方默认品鉴感官性状配置；仅引用既有四类感官效果，不新增遗传效果/性状。</summary>
    internal static EvaluationTastingConfig DefaultTastingConfig()=>new()
    {
        SensoryEffectIds=new List<string>
        {
            BaseOfficialContent.OwnerId+".effect.sweetness",
            BaseOfficialContent.OwnerId+".effect.acidity",
            BaseOfficialContent.OwnerId+".effect.aroma",
            BaseOfficialContent.OwnerId+".effect.spiciness"
        }
    };

    internal static EvaluationEconomicEffectsConfig DefaultEconomicEffectsConfig()=>new()
    {
        GrowthTimeReductionCap=0.30m,
        HarvestQuantityBonusCap=0.50m,
        RawSalePriceBonusCap=0.50m,
        ProcessingTimeReductionCap=0.30m,
        ProcessingOutputBonusCap=0.25m,
        ProcessedSalePriceBonusCap=0.50m,
        HealthRecoveryBonusCap=0.50m,
        StaminaRecoveryBonusCap=0.50m,
        ApplyProcessingTimeReductionToCrossDayMachines=false
    };

    /// <summary>读取官方 assets/evaluation.json 并包装为最终资产所需的按所有者索引字典。</summary>
    internal static Dictionary<string,EvaluationContentPack> LoadAsset(string modDirectory)
    {
        if(string.IsNullOrWhiteSpace(modDirectory))
            throw new ArgumentException("Mod directory required.",nameof(modDirectory));
        string path=Path.Combine(modDirectory,"assets","evaluation.json");
        if(!File.Exists(path))
        {
            return new Dictionary<string,EvaluationContentPack>(StringComparer.Ordinal)
            {
                [BaseOfficialContent.OwnerId]=DefaultPack()
            };
        }
        return ParseAsset(File.ReadAllText(path));
    }

    /// <summary>解析官方单包 JSON 并包装为按所有者索引字典。</summary>
    internal static Dictionary<string,EvaluationContentPack> ParseAsset(string json)
    {
        var pack=JsonSerializer.Deserialize<EvaluationContentPack>(json,SerializerOptions)
            ??throw new InvalidDataException("Base evaluation content is empty.");
        if(!string.Equals(pack.OwnerId,BaseOfficialContent.OwnerId,StringComparison.Ordinal))
            throw new InvalidDataException(
                $"Base evaluation content owner '{pack.OwnerId}' does not match '{BaseOfficialContent.OwnerId}'.");
        return new Dictionary<string,EvaluationContentPack>(StringComparer.Ordinal)
        {
            [BaseOfficialContent.OwnerId]=pack
        };
    }

    /// <summary>解析 Content Patcher 风格最终资产字典 JSON（Dictionary&lt;string, EvaluationContentPack&gt;）。</summary>
    internal static Dictionary<string,EvaluationContentPack> ParseFinalAsset(string json)=>
        JsonSerializer.Deserialize<Dictionary<string,EvaluationContentPack>>(json,SerializerOptions)
        ??throw new InvalidDataException("Base evaluation final asset is empty.");

    /// <summary>序列化单包或最终资产以支持测试与诊断；不是存档写入入口。</summary>
    internal static string SerializeAsset<T>(T value)=>JsonSerializer.Serialize(value,SerializerOptions);
}

/// <summary>EvaluationContent 严格校验与隔离；任何非法字段或未知效果仅隔离对应内容包。</summary>
internal static class EvaluationContentValidator
{
    internal const int MaxPacks=256;
    internal const int MaxRulesPerPack=256;
    internal const int MaxCriteriaPerRule=32;
    internal const int MaxThresholdPoints=16;
    internal const int MaxConstraintEntries=32;
    internal const int MaxTastingSensoryEffects=64;
    internal const int MaxStringLength=128;
    internal const decimal MaxWeight=1_000_000m;
    internal const decimal MaxCurveMagnitude=1_000_000m;
    internal const decimal MaxReductionCap=0.95m;
    internal const decimal MaxBonusCap=10m;

    /// <summary>校验最终资产字典；返回有效规则集、隔离诊断与有效所有者集合。</summary>
    internal static EvaluationContentValidationResult Validate(
        IReadOnlyDictionary<string,EvaluationContentPack>? packs,
        IReadOnlyCollection<string>? knownEffectIds)
    {
        var diagnostics=new List<string>();
        var known=new HashSet<string>(
            (knownEffectIds??Array.Empty<string>()).Where(id=>!string.IsNullOrWhiteSpace(id)),
            StringComparer.Ordinal);
        bool catalogTrusted=known.Count>0;
        if(!catalogTrusted)
            diagnostics.Add("Known genetic effect catalog is unavailable; evaluation rules cannot be validated.");

        var validRules=new List<EvaluationRuleDefinition>();
        var validPacks=new List<EvaluationPackInfo>();
        var validEconomics=new Dictionary<string,EvaluationEconomicEffectsDefinition>(StringComparer.Ordinal);
        var validProcessing=new Dictionary<string,EvaluationProcessingContractDefinition>(StringComparer.Ordinal);
        var validProcessingRules=new List<ProcessingRuleDefinition>();
        var validTasting=new Dictionary<string,List<string>>(StringComparer.Ordinal);
        var validOwners=new HashSet<string>(StringComparer.Ordinal);
        if(packs==null)
        {
            diagnostics.Add("Evaluation content asset is unavailable.");
            return BuildResult(validRules,validPacks,validEconomics,validProcessing,validProcessingRules,
                validTasting,diagnostics,known,false,validOwners);
        }

        // 官方 Base 包始终优先校验，避免大量第三方内容包占满数量上限后挤掉官方默认回退。
        var orderedPacks=packs.OrderBy(item=>item.Key??string.Empty,StringComparer.Ordinal).ToArray();
        var validationOrder=orderedPacks
            .Where(item=>string.Equals(item.Key,BaseOfficialContent.OwnerId,StringComparison.Ordinal))
            .Concat(orderedPacks.Where(item=>
                !string.Equals(item.Key,BaseOfficialContent.OwnerId,StringComparison.Ordinal)));
        int processed=0;
        foreach(var pair in validationOrder)
        {
            processed++;
            if(processed>MaxPacks)
            {
                diagnostics.Add($"Content packs beyond the maximum count {MaxPacks} were ignored (starting at '{pair.Key}').");
                break;
            }
            var packDiagnostics=new List<string>();
            string packKey=pair.Key??string.Empty;
            string owner=ValidateOnePack(packKey,pair.Value,known,packDiagnostics,validRules,validPacks,
                validEconomics,validProcessing,validProcessingRules,validTasting);
            if(packDiagnostics.Count==0&&owner.Length>0)
            {
                validOwners.Add(owner);
                continue;
            }
            foreach(var diagnostic in packDiagnostics)
                diagnostics.Add($"Content pack '{pair.Key??"<null>"}': {diagnostic}");
        }
        diagnostics.Sort(StringComparer.Ordinal);
        return BuildResult(validRules,validPacks,validEconomics,validProcessing,validProcessingRules,validTasting,
            diagnostics,known,catalogTrusted,validOwners);
    }

    private static EvaluationContentValidationResult BuildResult(
        List<EvaluationRuleDefinition> rules,List<EvaluationPackInfo> packs,
        Dictionary<string,EvaluationEconomicEffectsDefinition> economics,
        Dictionary<string,EvaluationProcessingContractDefinition> processing,
        List<ProcessingRuleDefinition> processingRules,
        Dictionary<string,List<string>> tasting,
        List<string> diagnostics,HashSet<string> known,bool catalogTrusted,
        HashSet<string> validOwners)
    {
        var orderedRules=rules.OrderBy(rule=>rule.OwnerId,StringComparer.Ordinal)
            .ThenBy(rule=>rule.RuleId,StringComparer.Ordinal).ToArray();
        var orderedPacks=packs.OrderBy(pack=>pack.OwnerId,StringComparer.Ordinal).ToArray();
        var sensory=tasting.Values.SelectMany(values=>values)
            .Distinct(StringComparer.Ordinal).OrderBy(value=>value,StringComparer.Ordinal).ToArray();
        var officialSensory=tasting.TryGetValue(BaseOfficialContent.OwnerId,out var official)
            ?official.OrderBy(value=>value,StringComparer.Ordinal).ToArray()
            :Array.Empty<string>();
        var ruleSet=new EvaluationRuleSet(
            Array.AsReadOnly(orderedRules),Array.AsReadOnly(orderedPacks),
            new Dictionary<string,EvaluationEconomicEffectsDefinition>(economics,StringComparer.Ordinal),
            new Dictionary<string,EvaluationProcessingContractDefinition>(processing,StringComparer.Ordinal),
            diagnostics.AsReadOnly(),known,catalogTrusted&&validOwners.Contains(BaseOfficialContent.OwnerId),
            sensory,officialSensory,
            processingRules.OrderBy(rule=>rule.OwnerId,StringComparer.Ordinal)
                .ThenBy(rule=>rule.RuleId,StringComparer.Ordinal).ToArray());
        return new EvaluationContentValidationResult(ruleSet,diagnostics.AsReadOnly(),validOwners);
    }

    private static string ValidateOnePack(string key,EvaluationContentPack? pack,HashSet<string> known,
        List<string> diagnostics,List<EvaluationRuleDefinition> rules,List<EvaluationPackInfo> packs,
        Dictionary<string,EvaluationEconomicEffectsDefinition> economics,
        Dictionary<string,EvaluationProcessingContractDefinition> processing,
        List<ProcessingRuleDefinition> processingRules,
        Dictionary<string,List<string>> tasting)
    {
        if(pack==null)
        {
            diagnostics.Add("Pack entry is null.");
            return string.Empty;
        }
        if(!string.IsNullOrWhiteSpace(key)&&!string.Equals(key,pack.OwnerId,StringComparison.Ordinal))
            diagnostics.Add($"Dictionary key '{key}' does not match OwnerId '{pack.OwnerId}'.");
        if(pack.FormatVersion!=BaseEvaluationContent.CurrentFormatVersion)
            diagnostics.Add($"Unsupported FormatVersion {pack.FormatVersion}; expected {BaseEvaluationContent.CurrentFormatVersion}.");
        if(string.IsNullOrWhiteSpace(pack.OwnerId)||!IsValidText(pack.OwnerId,MaxStringLength))
        {
            diagnostics.Add("OwnerId is empty or invalid.");
            return string.Empty;
        }
        if(string.IsNullOrWhiteSpace(pack.Version)||!IsValidText(pack.Version,MaxStringLength))
            diagnostics.Add("Version is empty or invalid.");
        if(HasUnknownFields(pack.Additional,out var packUnknown))
            diagnostics.Add("Unknown fields: "+packUnknown);
        if(pack.FormatVersion!=BaseEvaluationContent.CurrentFormatVersion||
            string.IsNullOrWhiteSpace(pack.Version)||diagnostics.Any(message=>message.StartsWith("Dictionary key",StringComparison.Ordinal)))
        {
            // 未识别版本或所有者不匹配时不再解释其余字段，避免按未知 Schema 误读。
            return pack.OwnerId;
        }

        EvaluationGradeThresholds? parsedThresholds=null;
        if(pack.GradeThresholds==null)
            diagnostics.Add("GradeThresholds is required.");
        else
        {
            if(HasUnknownFields(pack.GradeThresholds.Additional,out var gradeUnknown))
                diagnostics.Add("GradeThresholds unknown fields: "+gradeUnknown);
            if(TryValidateThresholds(pack.GradeThresholds,out var thresholdsResult,out var thresholdError))
                parsedThresholds=thresholdsResult;
            else diagnostics.Add(thresholdError!);
        }

        if(pack.Rules==null)
            diagnostics.Add("Rules is required.");
        else if(pack.Rules.Count==0)
            diagnostics.Add("Rules must contain at least one rule.");
        else if(pack.Rules.Count>MaxRulesPerPack)
            diagnostics.Add($"Rule count {pack.Rules.Count} exceeds maximum {MaxRulesPerPack}.");

        var localRules=new List<EvaluationRuleDefinition>();
        var ruleIds=new HashSet<string>(StringComparer.Ordinal);
        if(pack.Rules!=null&&parsedThresholds!=null&&pack.Rules.Count>0&&pack.Rules.Count<=MaxRulesPerPack)
        {
            for(int index=0;index<pack.Rules.Count;index++)
            {
                var config=pack.Rules[index];
                if(config==null)
                {
                    diagnostics.Add($"Rule[{index}] is null.");
                    continue;
                }
                ValidateRule(config,pack.OwnerId,pack.Version!,parsedThresholds,known,diagnostics,localRules,ruleIds);
            }
        }

        EvaluationEconomicEffectsDefinition? economic=null;
        if(pack.EconomicEffects!=null)
        {
            if(TryValidateEconomic(pack.EconomicEffects,out var parsed,out var economicError))
                economic=parsed;
            else diagnostics.Add(economicError!);
        }
        else if(string.Equals(pack.OwnerId,BaseOfficialContent.OwnerId,StringComparison.Ordinal))
            diagnostics.Add("Official Base content must define EconomicEffects.");

        EvaluationProcessingContractDefinition? processingContract=null;
        var localProcessingRules=new List<ProcessingRuleDefinition>();
        if(pack.ProcessingMappings!=null)
        {
            processingContract=ProcessingContentValidator.ValidateMappings(pack.OwnerId,pack.Version??string.Empty,
                pack.ProcessingMappings,known,diagnostics,localProcessingRules);
        }
        else if(string.Equals(pack.OwnerId,BaseOfficialContent.OwnerId,StringComparison.Ordinal))
            diagnostics.Add("Official Base content must define ProcessingMappings.");

        List<string>? sensoryEffects=null;
        if(pack.Tasting!=null)
        {
            if(HasUnknownFields(pack.Tasting.Additional,out var tastingUnknown))
                diagnostics.Add("Tasting unknown fields: "+tastingUnknown);
            if(pack.Tasting.SensoryEffectIds==null||pack.Tasting.SensoryEffectIds.Count==0)
                diagnostics.Add("Tasting.SensoryEffectIds must contain at least one effect.");
            else if(pack.Tasting.SensoryEffectIds.Count>MaxTastingSensoryEffects)
                diagnostics.Add($"Tasting.SensoryEffectIds exceeds maximum {MaxTastingSensoryEffects} entries.");
            else
            {
                var parsed=new List<string>();
                var seen=new HashSet<string>(StringComparer.Ordinal);
                foreach(var effectId in pack.Tasting.SensoryEffectIds)
                {
                    if(string.IsNullOrWhiteSpace(effectId)||!IsValidText(effectId,MaxStringLength))
                    {
                        diagnostics.Add("Tasting.SensoryEffectIds contains an empty or invalid value.");
                        continue;
                    }
                    if(!seen.Add(effectId))
                    {
                        diagnostics.Add($"Tasting.SensoryEffectIds contains duplicate effect '{effectId}'.");
                        continue;
                    }
                    if(!known.Contains(effectId))
                        diagnostics.Add($"Tasting.SensoryEffectIds references unknown effect '{effectId}'.");
                    parsed.Add(effectId);
                }
                if(parsed.Count==pack.Tasting.SensoryEffectIds.Count&&seen.Count==parsed.Count)
                {
                    parsed.Sort(StringComparer.Ordinal);
                    sensoryEffects=parsed;
                }
            }
        }
        else if(string.Equals(pack.OwnerId,BaseOfficialContent.OwnerId,StringComparison.Ordinal))
            diagnostics.Add("Official Base content must define Tasting.SensoryEffectIds.");

        if(diagnostics.Count>0)return pack.OwnerId;

        rules.AddRange(localRules);
        packs.Add(new EvaluationPackInfo(pack.OwnerId,pack.Version!,pack.FormatVersion));
        if(economic!=null)economics[pack.OwnerId]=economic;
        if(processingContract!=null)processing[pack.OwnerId]=processingContract;
        processingRules.AddRange(localProcessingRules);
        if(sensoryEffects!=null)tasting[pack.OwnerId]=sensoryEffects;
        return pack.OwnerId;
    }

    private static void ValidateRule(EvaluationRuleConfig config,string owner,string packVersion,
        EvaluationGradeThresholds thresholds,HashSet<string> known,List<string> diagnostics,
        List<EvaluationRuleDefinition> rules,HashSet<string> ruleIds)
    {
        if(HasUnknownFields(config.Additional,out var unknown))
            diagnostics.Add("Rule unknown fields: "+unknown);
        if(string.IsNullOrWhiteSpace(config.RuleId)||!IsValidText(config.RuleId,MaxStringLength))
        {
            diagnostics.Add("RuleId is empty or invalid.");
            return;
        }
        if(!config.RuleId.StartsWith(owner+".",StringComparison.Ordinal))
            diagnostics.Add($"RuleId '{config.RuleId}' must use the owner namespace '{owner}.'.");
        if(!ruleIds.Add(config.RuleId))
            diagnostics.Add($"Duplicate RuleId '{config.RuleId}'.");
        if(string.IsNullOrWhiteSpace(config.UseId)||!IsValidText(config.UseId,MaxStringLength))
        {
            diagnostics.Add($"Rule '{config.RuleId}': UseId is empty or invalid.");
            return;
        }
        var subjectKinds=new List<EvaluationSubjectKind>();
        if(config.SubjectKinds!=null)
        {
            foreach(var kind in config.SubjectKinds)
            {
                if(!Enum.IsDefined(typeof(EvaluationSubjectKind),kind))
                    diagnostics.Add($"Rule '{config.RuleId}': unknown SubjectKind '{kind}'.");
                else if(subjectKinds.Contains(kind))
                    diagnostics.Add($"Rule '{config.RuleId}': duplicate SubjectKind '{kind}'.");
                else subjectKinds.Add(kind);
            }
        }
        var species=NormalizeConstraint(config.SpeciesIds,"SpeciesIds",config.RuleId,diagnostics);
        var machines=NormalizeConstraint(config.MachineIds,"MachineIds",config.RuleId,diagnostics);
        var categories=NormalizeConstraint(config.Categories,"Categories",config.RuleId,diagnostics);
        var items=NormalizeConstraint(config.ItemIds,"ItemIds",config.RuleId,diagnostics);
        var productKinds=NormalizeConstraint(config.ProductKinds,"ProductKinds",config.RuleId,diagnostics);
        bool hasSpeciesOrMachine=species.Count>0||machines.Count>0;
        bool hasCategory=items.Count>0||categories.Count>0||productKinds.Count>0;
        EvaluationRuleLayer layer;
        if(config.Layer.HasValue)
        {
            if(!Enum.IsDefined(typeof(EvaluationRuleLayer),config.Layer.Value))
            {
                diagnostics.Add($"Rule '{config.RuleId}': unknown Layer '{config.Layer.Value}'.");
                return;
            }
            layer=config.Layer.Value;
        }
        else layer=hasSpeciesOrMachine?EvaluationRuleLayer.SpeciesOrMachine:
            hasCategory?EvaluationRuleLayer.Category:EvaluationRuleLayer.BaseDefault;
        switch(layer)
        {
            case EvaluationRuleLayer.PlayerExplicit:
                diagnostics.Add($"Rule '{config.RuleId}': PlayerExplicit layer is reserved for local player configuration and is not allowed in content packs.");
                break;
            case EvaluationRuleLayer.BaseDefault:
                if(hasSpeciesOrMachine||hasCategory)
                    diagnostics.Add($"Rule '{config.RuleId}': BaseDefault layer must not declare matching constraints.");
                break;
            case EvaluationRuleLayer.Category:
                if(!hasCategory||hasSpeciesOrMachine)
                    diagnostics.Add($"Rule '{config.RuleId}': Category layer requires category/item/product/subject constraints and no species/machine constraints.");
                break;
            case EvaluationRuleLayer.SpeciesOrMachine:
                if(!hasSpeciesOrMachine)
                    diagnostics.Add($"Rule '{config.RuleId}': SpeciesOrMachine layer requires SpeciesIds or MachineIds.");
                break;
        }
        if(config.Criteria==null||config.Criteria.Count==0||config.Criteria.Count>MaxCriteriaPerRule)
        {
            diagnostics.Add($"Rule '{config.RuleId}': Criteria count must be between 1 and {MaxCriteriaPerRule}.");
            return;
        }
        var criteria=new List<EvaluationCriterionDefinition>();
        var effectIds=new HashSet<string>(StringComparer.Ordinal);
        foreach(var criterion in config.Criteria)
        {
            if(criterion==null)
            {
                diagnostics.Add($"Rule '{config.RuleId}': criterion is null.");
                continue;
            }
            if(HasUnknownFields(criterion.Additional,out var criterionUnknown))
                diagnostics.Add($"Rule '{config.RuleId}': criterion unknown fields: {criterionUnknown}");
            if(string.IsNullOrWhiteSpace(criterion.EffectId)||!IsValidText(criterion.EffectId,MaxStringLength))
            {
                diagnostics.Add($"Rule '{config.RuleId}': criterion EffectId is empty or invalid.");
                continue;
            }
            if(!effectIds.Add(criterion.EffectId))
                diagnostics.Add($"Rule '{config.RuleId}': duplicate EffectId '{criterion.EffectId}'.");
            if(!known.Contains(criterion.EffectId))
                diagnostics.Add($"Rule '{config.RuleId}': references unknown effect '{criterion.EffectId}'.");
            if(!criterion.Weight.HasValue||criterion.Weight.Value<=0m||criterion.Weight.Value>MaxWeight)
                diagnostics.Add($"Rule '{config.RuleId}': effect '{criterion.EffectId}' weight must be > 0 and <= {MaxWeight}.");
            if(!criterion.Missing.HasValue||!Enum.IsDefined(typeof(EvaluationMissingPolicy),criterion.Missing.Value))
            {
                diagnostics.Add($"Rule '{config.RuleId}': effect '{criterion.EffectId}' missing policy is required.");
                continue;
            }
            if(!TryValidateCurve(criterion.Curve,config.RuleId,criterion.EffectId,out var curve,out var curveError))
            {
                diagnostics.Add(curveError!);
                continue;
            }
            criteria.Add(new EvaluationCriterionDefinition(criterion.EffectId,criterion.Weight ?? 0m,
                criterion.Missing.Value,curve!));
        }
        if(criteria.Count!=config.Criteria.Count)return;
        var orderedCriteria=criteria.OrderBy(item=>item.EffectId,StringComparer.Ordinal).ToArray();
        var normalized= new EvaluationRuleDefinition(
            owner,packVersion,config.RuleId,config.UseId,layer,
            Array.AsReadOnly(subjectKinds.OrderBy(kind=>kind).ToArray()),
            Array.AsReadOnly(species.ToArray()),Array.AsReadOnly(machines.ToArray()),
            Array.AsReadOnly(categories.ToArray()),Array.AsReadOnly(items.ToArray()),
            Array.AsReadOnly(productKinds.ToArray()),Array.AsReadOnly(orderedCriteria),thresholds);
        var fingerprint=EvaluationFingerprint.RuleContent(normalized);
        if(fingerprint.Length==0)
        {
            diagnostics.Add($"Rule '{config.RuleId}': canonical rule fingerprint failed.");
            return;
        }
        rules.Add(normalized);
    }

    internal static List<string> NormalizeConstraint(List<string>? values,string field,string ruleId,
        List<string> diagnostics)
    {
        var result=new List<string>();
        if(values==null)return result;
        if(values.Count>MaxConstraintEntries)
        {
            diagnostics.Add($"Rule '{ruleId}': {field} exceeds maximum {MaxConstraintEntries} entries.");
            return result;
        }
        var seen=new HashSet<string>(StringComparer.Ordinal);
        foreach(var value in values)
        {
            if(string.IsNullOrWhiteSpace(value)||!IsValidText(value,MaxStringLength))
            {
                diagnostics.Add($"Rule '{ruleId}': {field} contains an empty or invalid value.");
                continue;
            }
            if(!seen.Add(value))
            {
                diagnostics.Add($"Rule '{ruleId}': {field} contains duplicate value '{value}'.");
                continue;
            }
            result.Add(value);
        }
        result.Sort(StringComparer.Ordinal);
        return result;
    }

    private static bool TryValidateThresholds(EvaluationGradeThresholdsConfig config,
        out EvaluationGradeThresholds? thresholds,out string? error)
    {
        thresholds=null;
        if(config.OrdinaryMin==null||config.GoodMin==null||config.ExcellentMin==null||config.OutstandingMin==null)
        {
            error="GradeThresholds requires OrdinaryMin, GoodMin, ExcellentMin and OutstandingMin.";
            return false;
        }
        var candidate=new EvaluationGradeThresholds(config.OrdinaryMin.Value,config.GoodMin.Value,
            config.ExcellentMin.Value,config.OutstandingMin.Value);
        if(!candidate.IsValid(out var validationError))
        {
            error=validationError;
            return false;
        }
        thresholds=candidate;
        error=null;
        return true;
    }

    internal static bool TryValidateCurve(EvaluationCurveConfig? config,string ruleId,string effectId,
        out EvaluationCurveDefinition? curve,out string? error)
    {
        curve=null;
        if(config==null)
        {
            error=$"Rule '{ruleId}': effect '{effectId}' curve is required.";
            return false;
        }
        if(HasUnknownFields(config.Additional,out var unknown))
        {
            error=$"Rule '{ruleId}': effect '{effectId}' curve unknown fields: {unknown}.";
            return false;
        }
        if(!config.Type.HasValue||!Enum.IsDefined(typeof(EvaluationCurveKind),config.Type.Value))
        {
            error=$"Rule '{ruleId}': effect '{effectId}' curve Type is required.";
            return false;
        }
        foreach(var value in new[]{config.Min,config.Max,config.IdealMin,config.IdealMax})
        {
            if(value.HasValue&&Math.Abs(value.Value)>MaxCurveMagnitude)
            {
                error=$"Rule '{ruleId}': effect '{effectId}' curve parameter exceeds magnitude {MaxCurveMagnitude}.";
                return false;
            }
        }
        var kind=config.Type.Value;
        switch(kind)
        {
            case EvaluationCurveKind.Positive:
            case EvaluationCurveKind.Inverse:
                if(!config.Min.HasValue||!config.Max.HasValue||config.Min.Value>=config.Max.Value)
                {
                    error=$"Rule '{ruleId}': effect '{effectId}' {kind} curve requires Min < Max.";
                    return false;
                }
                if(config.IdealMin.HasValue||config.IdealMax.HasValue||config.Points!=null)
                {
                    error=$"Rule '{ruleId}': effect '{effectId}' {kind} curve only accepts Min and Max.";
                    return false;
                }
                curve=new EvaluationCurveDefinition(kind,config.Min,config.Max);
                error=null;
                return true;
            case EvaluationCurveKind.Optimal:
                if(!config.Min.HasValue||!config.IdealMin.HasValue||!config.IdealMax.HasValue||!config.Max.HasValue||
                    !(config.Min.Value<config.IdealMin.Value&&config.IdealMin.Value<=config.IdealMax.Value&&
                        config.IdealMax.Value<config.Max.Value))
                {
                    error=$"Rule '{ruleId}': effect '{effectId}' Optimal curve requires Min < IdealMin <= IdealMax < Max.";
                    return false;
                }
                if(config.Points!=null)
                {
                    error=$"Rule '{ruleId}': effect '{effectId}' Optimal curve does not accept Points.";
                    return false;
                }
                curve=new EvaluationCurveDefinition(kind,config.Min,config.Max,config.IdealMin,config.IdealMax);
                error=null;
                return true;
            case EvaluationCurveKind.Threshold:
                if(config.Min.HasValue||config.Max.HasValue||config.IdealMin.HasValue||config.IdealMax.HasValue)
                {
                    error=$"Rule '{ruleId}': effect '{effectId}' Threshold curve only accepts Points.";
                    return false;
                }
                if(config.Points==null||config.Points.Count==0||config.Points.Count>MaxThresholdPoints)
                {
                    error=$"Rule '{ruleId}': effect '{effectId}' Threshold curve requires 1..{MaxThresholdPoints} points.";
                    return false;
                }
                var points=new List<EvaluationThresholdPoint>();
                decimal? previous=null;
                for(int index=0;index<config.Points.Count;index++)
                {
                    var point=config.Points[index];
                    if(point==null)
                    {
                        error=$"Rule '{ruleId}': effect '{effectId}' threshold point[{index}] is null.";
                        return false;
                    }
                    if(HasUnknownFields(point.Additional,out var pointUnknown))
                    {
                        error=$"Rule '{ruleId}': effect '{effectId}' threshold point[{index}] unknown fields: {pointUnknown}.";
                        return false;
                    }
                    if(!point.Score.HasValue||point.Score.Value<0||point.Score.Value>EvaluationMath.MaxScore)
                    {
                        error=$"Rule '{ruleId}': effect '{effectId}' threshold point[{index}] score must be 0..10000.";
                        return false;
                    }
                    if(point.UpTo.HasValue&&Math.Abs(point.UpTo.Value)>MaxCurveMagnitude)
                    {
                        error=$"Rule '{ruleId}': effect '{effectId}' threshold point[{index}] UpTo exceeds magnitude {MaxCurveMagnitude}.";
                        return false;
                    }
                    bool last=index==config.Points.Count-1;
                    if(last)
                    {
                        if(point.UpTo.HasValue)
                        {
                            error=$"Rule '{ruleId}': effect '{effectId}' threshold curve must end with a catch-all point (UpTo null).";
                            return false;
                        }
                    }
                    else
                    {
                        if(!point.UpTo.HasValue||previous.HasValue&&point.UpTo.Value<=previous.Value)
                        {
                            error=$"Rule '{ruleId}': effect '{effectId}' threshold UpTo bounds must be strictly increasing and non-null before catch-all.";
                            return false;
                        }
                        previous=point.UpTo.Value;
                    }
                    points.Add(new EvaluationThresholdPoint(point.UpTo,point.Score.Value));
                }
                curve=new EvaluationCurveDefinition(kind,null,null,null,null,Array.AsReadOnly(points.ToArray()));
                error=null;
                return true;
            default:
                error=$"Rule '{ruleId}': effect '{effectId}' curve Type is invalid.";
                return false;
        }
    }

    private static bool TryValidateEconomic(EvaluationEconomicEffectsConfig config,
        out EvaluationEconomicEffectsDefinition? definition,out string? error)
    {
        definition=null;
        if(HasUnknownFields(config.Additional,out var unknown))
        {
            error="EconomicEffects unknown fields: "+unknown;
            return false;
        }
        if(config.GrowthTimeReductionCap==null||config.HarvestQuantityBonusCap==null||
            config.RawSalePriceBonusCap==null||config.ProcessingTimeReductionCap==null||
            config.ProcessingOutputBonusCap==null||config.ProcessedSalePriceBonusCap==null||
            config.HealthRecoveryBonusCap==null||config.StaminaRecoveryBonusCap==null)
        {
            error="EconomicEffects requires all eight caps.";
            return false;
        }
        if(config.ApplyProcessingTimeReductionToCrossDayMachines!=false)
        {
            error="EconomicEffects ApplyProcessingTimeReductionToCrossDayMachines must be false; cross-day machine time reduction is not applied.";
            return false;
        }
        if(!InRange(config.GrowthTimeReductionCap.Value,0m,MaxReductionCap)||
            !InRange(config.ProcessingTimeReductionCap.Value,0m,MaxReductionCap))
        {
            error=$"EconomicEffects reduction caps must be within [0, {MaxReductionCap}].";
            return false;
        }
        foreach(var bonus in new[]
                {
                    config.HarvestQuantityBonusCap.Value,config.RawSalePriceBonusCap.Value,
                    config.ProcessingOutputBonusCap.Value,config.ProcessedSalePriceBonusCap.Value,
                    config.HealthRecoveryBonusCap.Value,config.StaminaRecoveryBonusCap.Value
                })
        {
            if(!InRange(bonus,0m,MaxBonusCap))
            {
                error=$"EconomicEffects bonus caps must be within [0, {MaxBonusCap}].";
                return false;
            }
        }
        definition=new EvaluationEconomicEffectsDefinition(
            config.GrowthTimeReductionCap.Value,config.HarvestQuantityBonusCap.Value,
            config.RawSalePriceBonusCap.Value,config.ProcessingTimeReductionCap.Value,
            config.ProcessingOutputBonusCap.Value,config.ProcessedSalePriceBonusCap.Value,
            config.HealthRecoveryBonusCap.Value,config.StaminaRecoveryBonusCap.Value,false);
        error=null;
        return true;
    }

    /// <summary>校验玩家显式规则定义；必须全部属于 PlayerExplicit 层且引用已知效果。</summary>
    internal static IReadOnlyList<string> ValidateExplicitRules(
        IReadOnlyList<EvaluationRuleDefinition>? rules,IReadOnlySet<string> knownEffectIds)
    {
        var diagnostics=new List<string>();
        if(rules==null)return diagnostics;
        foreach(var rule in rules)
        {
            if(rule==null)
            {
                diagnostics.Add("Explicit rule is null.");
                continue;
            }
            if(rule.Layer!=EvaluationRuleLayer.PlayerExplicit)
                diagnostics.Add($"Explicit rule '{rule.RuleId}' must use PlayerExplicit layer.");
            ValidateDefinition(rule,knownEffectIds,diagnostics);
        }
        diagnostics.Sort(StringComparer.Ordinal);
        return diagnostics;
    }

    private static void ValidateDefinition(EvaluationRuleDefinition rule,IReadOnlySet<string> known,
        List<string> diagnostics)
    {
        if(string.IsNullOrWhiteSpace(rule.OwnerId)||!IsValidText(rule.OwnerId,MaxStringLength))
            diagnostics.Add($"Rule '{rule.RuleId}': OwnerId is invalid.");
        if(string.IsNullOrWhiteSpace(rule.RuleId)||!IsValidText(rule.RuleId,MaxStringLength))
            diagnostics.Add($"Rule '{rule.RuleId}': RuleId is invalid.");
        if(string.IsNullOrWhiteSpace(rule.UseId)||!IsValidText(rule.UseId,MaxStringLength))
            diagnostics.Add($"Rule '{rule.RuleId}': UseId is invalid.");
        if(!Enum.IsDefined(typeof(EvaluationRuleLayer),rule.Layer))
            diagnostics.Add($"Rule '{rule.RuleId}': Layer is invalid.");
        ValidateDefinitionList(rule.SubjectKinds,"SubjectKinds",rule.RuleId,diagnostics);
        if(rule.SubjectKinds!=null&&rule.SubjectKinds.Any(kind=>!Enum.IsDefined(typeof(EvaluationSubjectKind),kind)))
            diagnostics.Add($"Rule '{rule.RuleId}': SubjectKinds contains an invalid value.");
        ValidateDefinitionList(rule.SpeciesIds,"SpeciesIds",rule.RuleId,diagnostics);
        ValidateDefinitionList(rule.MachineIds,"MachineIds",rule.RuleId,diagnostics);
        ValidateDefinitionList(rule.Categories,"Categories",rule.RuleId,diagnostics);
        ValidateDefinitionList(rule.ItemIds,"ItemIds",rule.RuleId,diagnostics);
        ValidateDefinitionList(rule.ProductKinds,"ProductKinds",rule.RuleId,diagnostics);
        if(rule.Thresholds==null)
            diagnostics.Add($"Rule '{rule.RuleId}': thresholds are invalid.");
        else if(!rule.Thresholds.IsValid(out var thresholdError))
            diagnostics.Add($"Rule '{rule.RuleId}': {thresholdError}");
        if(rule.Criteria==null||rule.Criteria.Count==0||rule.Criteria.Count>MaxCriteriaPerRule)
        {
            diagnostics.Add($"Rule '{rule.RuleId}': Criteria count must be between 1 and {MaxCriteriaPerRule}.");
            return;
        }
        var effects=new HashSet<string>(StringComparer.Ordinal);
        foreach(var criterion in rule.Criteria)
        {
            if(criterion==null)
            {
                diagnostics.Add($"Rule '{rule.RuleId}': criterion is null.");
                continue;
            }
            if(string.IsNullOrWhiteSpace(criterion.EffectId)||!IsValidText(criterion.EffectId,MaxStringLength))
                diagnostics.Add($"Rule '{rule.RuleId}': EffectId is invalid.");
            else if(!known.Contains(criterion.EffectId))
                diagnostics.Add($"Rule '{rule.RuleId}': references unknown effect '{criterion.EffectId}'.");
            if(!string.IsNullOrWhiteSpace(criterion.EffectId)&&!effects.Add(criterion.EffectId))
                diagnostics.Add($"Rule '{rule.RuleId}': duplicate EffectId '{criterion.EffectId}'.");
            if(criterion.Weight<=0m||criterion.Weight>MaxWeight)
                diagnostics.Add($"Rule '{rule.RuleId}': effect '{criterion.EffectId}' weight must be > 0 and <= {MaxWeight}.");
            if(!Enum.IsDefined(typeof(EvaluationMissingPolicy),criterion.Missing))
                diagnostics.Add($"Rule '{rule.RuleId}': effect '{criterion.EffectId}' missing policy is invalid.");
            var error=ValidateCurveDefinition(criterion.Curve);
            if(error!=null)diagnostics.Add($"Rule '{rule.RuleId}': effect '{criterion.EffectId}' {error}");
        }
    }

    private static void ValidateDefinitionList<T>(IReadOnlyList<T>? values,string field,string ruleId,
        List<string> diagnostics)
    {
        if(values==null)
        {
            diagnostics.Add($"Rule '{ruleId}': {field} is null.");
            return;
        }
        if(values.Count>MaxConstraintEntries)
        {
            diagnostics.Add($"Rule '{ruleId}': {field} exceeds maximum {MaxConstraintEntries} entries.");
            return;
        }
        if(typeof(T)==typeof(string))
        {
            var seen=new HashSet<string>(StringComparer.Ordinal);
            foreach(var value in values)
            {
                string? text=value as string;
                if(string.IsNullOrWhiteSpace(text)||!IsValidText(text!,MaxStringLength))
                    diagnostics.Add($"Rule '{ruleId}': {field} contains an invalid value.");
                else if(!seen.Add(text!))
                    diagnostics.Add($"Rule '{ruleId}': {field} contains duplicate value '{text}'.");
            }
        }
    }

    private static string? ValidateCurveDefinition(EvaluationCurveDefinition? curve)
    {
        if(curve==null)return "curve is required.";
        if(!Enum.IsDefined(typeof(EvaluationCurveKind),curve.Kind))return "curve type is invalid.";
        foreach(var value in new[]{curve.Min,curve.Max,curve.IdealMin,curve.IdealMax})
        {
            if(value.HasValue&&Math.Abs(value.Value)>MaxCurveMagnitude)
                return $"curve parameter exceeds magnitude {MaxCurveMagnitude}.";
        }
        switch(curve.Kind)
        {
            case EvaluationCurveKind.Positive:
            case EvaluationCurveKind.Inverse:
                if(!curve.Min.HasValue||!curve.Max.HasValue||curve.Min.Value>=curve.Max.Value||
                    curve.IdealMin.HasValue||curve.IdealMax.HasValue||curve.Thresholds.Count>0)
                    return $"{curve.Kind} curve requires Min < Max and only those parameters.";
                return null;
            case EvaluationCurveKind.Optimal:
                if(!curve.Min.HasValue||!curve.IdealMin.HasValue||!curve.IdealMax.HasValue||!curve.Max.HasValue||
                    !(curve.Min.Value<curve.IdealMin.Value&&curve.IdealMin.Value<=curve.IdealMax.Value&&
                        curve.IdealMax.Value<curve.Max.Value)||curve.Thresholds.Count>0)
                    return "Optimal curve requires Min < IdealMin <= IdealMax < Max and only those parameters.";
                return null;
            case EvaluationCurveKind.Threshold:
                if(curve.Min.HasValue||curve.Max.HasValue||curve.IdealMin.HasValue||curve.IdealMax.HasValue)
                    return "Threshold curve only accepts Points.";
                if(curve.Thresholds.Count==0||curve.Thresholds.Count>MaxThresholdPoints)
                    return $"Threshold curve requires 1..{MaxThresholdPoints} points.";
                decimal? previous=null;
                for(int index=0;index<curve.Thresholds.Count;index++)
                {
                    var point=curve.Thresholds[index];
                    if(point==null||point.Score<0||point.Score>EvaluationMath.MaxScore)
                        return "Threshold point is invalid.";
                    if(point.UpTo.HasValue&&Math.Abs(point.UpTo.Value)>MaxCurveMagnitude)
                        return "Threshold point UpTo exceeds magnitude limit.";
                    bool last=index==curve.Thresholds.Count-1;
                    if(last&&point.UpTo.HasValue)return "Threshold curve must end with catch-all UpTo null.";
                    if(!last&&(!point.UpTo.HasValue||previous.HasValue&&point.UpTo.Value<=previous.Value))
                        return "Threshold UpTo bounds must be strictly increasing before catch-all.";
                    if(!last)previous=point.UpTo;
                }
                return null;
            default:
                return "curve type is invalid.";
        }
    }

    private static bool InRange(decimal value,decimal min,decimal max)=>value>=min&&value<=max;
    private static bool IsValidText(string value,int maxLength)=>
        value.Length>0&&value.Length<=maxLength&&value.Trim()==value&&
        !value.Any(char.IsWhiteSpace)&&!value.Any(char.IsControl);

    private static bool HasUnknownFields(Dictionary<string,JsonElement>? additional,out string names)
    {
        if(additional==null||additional.Count==0)
        {
            names=string.Empty;
            return false;
        }
        names=string.Join(", ",additional.Keys.OrderBy(key=>key,StringComparer.Ordinal));
        return true;
    }
}

/// <summary>评价规则、表型、主体与内容指纹的规范化 SHA-256 计算。</summary>
internal static class EvaluationFingerprint
{
    internal static string NormalizeDecimal(decimal value)
    {
        if(value==0m)return "0";
        string text=value.ToString("0.#############################",CultureInfo.InvariantCulture);
        return text=="-0"?"0":text;
    }

    internal static string RuleContent(EvaluationRuleDefinition rule)
    {
        using var stream=new MemoryStream();
        using(var writer=new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            WriteRuleBody(writer,rule,includeIdentity:false);
            writer.WriteEndObject();
        }
        return Hash("sg-eval-rule-v1:",stream.ToArray());
    }

    internal static string RuleSet(IReadOnlyList<EvaluationRuleDefinition> rules,
        IReadOnlyList<EvaluationPackInfo> packs,
        IReadOnlyDictionary<string,EvaluationEconomicEffectsDefinition> economics,
        IReadOnlyDictionary<string,EvaluationProcessingContractDefinition> processing,
        IReadOnlyList<string>? tastingSensoryEffectIds=null,
        IReadOnlyList<ProcessingRuleDefinition>? processingRules=null)
    {
        using var stream=new MemoryStream();
        using(var writer=new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteStartArray("Packs");
            foreach(var pack in packs.OrderBy(item=>item.OwnerId,StringComparer.Ordinal))
            {
                writer.WriteStartObject();
                writer.WriteString("OwnerId",pack.OwnerId);
                writer.WriteString("Version",pack.Version);
                writer.WriteNumber("FormatVersion",pack.FormatVersion);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            writer.WriteStartArray("Rules");
            foreach(var rule in rules.OrderBy(item=>item.OwnerId,StringComparer.Ordinal)
                         .ThenBy(item=>item.RuleId,StringComparer.Ordinal))
            {
                writer.WriteStartObject();
                WriteRuleBody(writer,rule,includeIdentity:true);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            writer.WriteStartArray("Economics");
            foreach(var pair in economics.OrderBy(item=>item.Key,StringComparer.Ordinal))
            {
                writer.WriteStartObject();
                writer.WriteString("OwnerId",pair.Key);
                WriteEconomic(writer,pair.Value);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            writer.WriteStartArray("Processing");
            foreach(var pair in processing.OrderBy(item=>item.Key,StringComparer.Ordinal))
            {
                writer.WriteStartObject();
                writer.WriteString("OwnerId",pair.Key);
                writer.WriteNumber("ContractVersion",pair.Value.ContractVersion);
                writer.WriteString("Status",pair.Value.Status);
                writer.WriteNumber("RuleCount",pair.Value.RuleCount);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            writer.WriteStartArray("ProcessingRules");
            foreach(var rule in (processingRules??Array.Empty<ProcessingRuleDefinition>())
                         .OrderBy(item=>item.OwnerId,StringComparer.Ordinal)
                         .ThenBy(item=>item.RuleId,StringComparer.Ordinal))
            {
                writer.WriteStartObject();
                ProcessingFingerprint.WriteRuleBody(writer,rule,includeIdentity:true);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            writer.WriteStartArray("TastingSensory");
            foreach(var effectId in (tastingSensoryEffectIds??Array.Empty<string>())
                         .Where(id=>!string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal)
                         .OrderBy(id=>id,StringComparer.Ordinal))
                writer.WriteStringValue(effectId);
            writer.WriteEndArray();
            writer.WriteEndObject();
        }
        return Hash("sg-eval-rules-v1:",stream.ToArray());
    }

    internal static string ExplicitRules(IReadOnlyList<EvaluationRuleDefinition>? rules)
    {
        if(rules==null||rules.Count==0)return "none";
        using var stream=new MemoryStream();
        using(var writer=new Utf8JsonWriter(stream))
        {
            writer.WriteStartArray();
            foreach(var rule in rules.OrderBy(item=>item.OwnerId,StringComparer.Ordinal)
                         .ThenBy(item=>item.RuleId,StringComparer.Ordinal))
            {
                writer.WriteStartObject();
                WriteRuleBody(writer,rule,includeIdentity:true);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
        }
        return Hash("sg-eval-explicit-v1:",stream.ToArray());
    }

    private static readonly ConditionalWeakTable<EvaluationSubject,string> SubjectFingerprints=new();
    private static readonly ConditionalWeakTable<EvaluationPhenotypeInput,string> PhenotypeFingerprints=new();

    internal static string Subject(EvaluationSubject subject)
    {
        ArgumentNullException.ThrowIfNull(subject);
        return SubjectFingerprints.GetValue(subject,ComputeSubject);
    }

    private static string ComputeSubject(EvaluationSubject subject)
    {
        using var stream=new MemoryStream();
        using(var writer=new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("Kind",(int)subject.Kind);
            WriteNullableString(writer,"SpeciesId",subject.SpeciesId);
            WriteNullableString(writer,"ItemId",subject.ItemId);
            WriteNullableString(writer,"Category",subject.Category);
            WriteNullableString(writer,"MachineId",subject.MachineId);
            WriteNullableString(writer,"ProductKind",subject.ProductKind);
            writer.WriteEndObject();
        }
        return Hash("sg-eval-subject-v1:",stream.ToArray());
    }

    internal static string Phenotype(EvaluationPhenotypeInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return PhenotypeFingerprints.GetValue(input,ComputePhenotype);
    }

    private static string ComputePhenotype(EvaluationPhenotypeInput input)
    {
        using var stream=new MemoryStream();
        using(var writer=new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("Status",(int)input.Status);
            writer.WriteStartArray("Effects");
            foreach(var pair in input.Effects.OrderBy(item=>item.Key,StringComparer.Ordinal))
            {
                writer.WriteStartObject();
                writer.WriteString("EffectId",pair.Key);
                WriteEntry(writer,pair.Value);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            writer.WriteEndObject();
        }
        return Hash("sg-eval-phenotype-v1:",stream.ToArray());
    }

    internal static string CacheKey(string rulesFingerprint,string explicitFingerprint,
        EvaluationSubject subject,EvaluationPhenotypeInput phenotype,EvaluationContext context)=>
        CacheKeyPrepared(rulesFingerprint,explicitFingerprint,Subject(subject),Phenotype(phenotype),context);

    /// <summary>
    /// 使用已计算的主体/表型指纹构造缓存键；输出与 CacheKey 完全一致，
    /// 供同批次多用途评价复用主体与表型指纹，避免重复 JSON 序列化与 SHA-256。
    /// </summary>
    internal static string CacheKeyPrepared(string rulesFingerprint,string explicitFingerprint,
        string subjectFingerprint,string phenotypeFingerprint,EvaluationContext context)
    {
        using var stream=new MemoryStream();
        using(var writer=new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("Rules",rulesFingerprint);
            writer.WriteString("Explicit",explicitFingerprint);
            writer.WriteString("Subject",subjectFingerprint);
            writer.WriteString("Phenotype",phenotypeFingerprint);
            writer.WriteString("UseId",context.UseId);
            writer.WriteNumber("Authority",(int)context.Authority);
            writer.WriteNumber("DisplayDecimals",context.DisplayDecimals);
            writer.WriteString("SaveScopeId",context.SaveScopeId);
            writer.WriteBoolean("AllowPlayerExplicitRules",context.AllowPlayerExplicitRules);
            writer.WriteEndObject();
        }
        return Hash("sg-eval-cache-v1:",stream.ToArray());
    }

    private static void WriteRuleBody(Utf8JsonWriter writer,EvaluationRuleDefinition rule,bool includeIdentity)
    {
        if(includeIdentity)
        {
            writer.WriteString("OwnerId",rule.OwnerId);
            writer.WriteString("PackVersion",rule.PackVersion);
            writer.WriteString("RuleId",rule.RuleId);
        }
        writer.WriteString("UseId",rule.UseId);
        writer.WriteNumber("Layer",(int)rule.Layer);
        WriteNumbers(writer,"SubjectKinds",rule.SubjectKinds.Select(kind=>(int)kind));
        WriteStrings(writer,"SpeciesIds",rule.SpeciesIds);
        WriteStrings(writer,"MachineIds",rule.MachineIds);
        WriteStrings(writer,"Categories",rule.Categories);
        WriteStrings(writer,"ItemIds",rule.ItemIds);
        WriteStrings(writer,"ProductKinds",rule.ProductKinds);
        WriteThresholds(writer,rule.Thresholds);
        writer.WriteStartArray("Criteria");
        foreach(var criterion in rule.Criteria.OrderBy(item=>item.EffectId,StringComparer.Ordinal))
        {
            writer.WriteStartObject();
            writer.WriteString("EffectId",criterion.EffectId);
            WriteDecimal(writer,"Weight",criterion.Weight);
            writer.WriteNumber("Missing",(int)criterion.Missing);
            WriteCurve(writer,criterion.Curve);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
    }

    private static void WriteThresholds(Utf8JsonWriter writer,EvaluationGradeThresholds thresholds)
    {
        writer.WriteStartObject("GradeThresholds");
        writer.WriteNumber("OrdinaryMin",thresholds.OrdinaryMin);
        writer.WriteNumber("GoodMin",thresholds.GoodMin);
        writer.WriteNumber("ExcellentMin",thresholds.ExcellentMin);
        writer.WriteNumber("OutstandingMin",thresholds.OutstandingMin);
        writer.WriteEndObject();
    }

    private static void WriteCurve(Utf8JsonWriter writer,EvaluationCurveDefinition curve)
    {
        writer.WriteNumber("CurveKind",(int)curve.Kind);
        WriteNullableDecimal(writer,"Min",curve.Min);
        WriteNullableDecimal(writer,"Max",curve.Max);
        WriteNullableDecimal(writer,"IdealMin",curve.IdealMin);
        WriteNullableDecimal(writer,"IdealMax",curve.IdealMax);
        writer.WriteStartArray("Points");
        foreach(var point in curve.Thresholds)
        {
            writer.WriteStartObject();
            WriteNullableDecimal(writer,"UpTo",point.UpTo);
            writer.WriteNumber("Score",point.Score);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
    }

    private static void WriteEconomic(Utf8JsonWriter writer,EvaluationEconomicEffectsDefinition value)
    {
        WriteDecimal(writer,"GrowthTimeReductionCap",value.GrowthTimeReductionCap);
        WriteDecimal(writer,"HarvestQuantityBonusCap",value.HarvestQuantityBonusCap);
        WriteDecimal(writer,"RawSalePriceBonusCap",value.RawSalePriceBonusCap);
        WriteDecimal(writer,"ProcessingTimeReductionCap",value.ProcessingTimeReductionCap);
        WriteDecimal(writer,"ProcessingOutputBonusCap",value.ProcessingOutputBonusCap);
        WriteDecimal(writer,"ProcessedSalePriceBonusCap",value.ProcessedSalePriceBonusCap);
        WriteDecimal(writer,"HealthRecoveryBonusCap",value.HealthRecoveryBonusCap);
        WriteDecimal(writer,"StaminaRecoveryBonusCap",value.StaminaRecoveryBonusCap);
        writer.WriteBoolean("ApplyProcessingTimeReductionToCrossDayMachines",value.ApplyProcessingTimeReductionToCrossDayMachines);
    }

    private static void WriteEntry(Utf8JsonWriter writer,PhenotypeEntry entry)
    {
        writer.WriteNumber("Presence",(int)entry.Presence);
        WriteNullableDecimal(writer,"NumericValue",entry.NumericValue);
        WriteStrings(writer,"DiscreteValues",entry.DiscreteValues);
    }

    private static void WriteStrings(Utf8JsonWriter writer,string name,IEnumerable<string> values)
    {
        writer.WriteStartArray(name);
        foreach(var value in values.OrderBy(item=>item,StringComparer.Ordinal))writer.WriteStringValue(value);
        writer.WriteEndArray();
    }

    private static void WriteNumbers(Utf8JsonWriter writer,string name,IEnumerable<int> values)
    {
        writer.WriteStartArray(name);
        foreach(var value in values.OrderBy(item=>item))writer.WriteNumberValue(value);
        writer.WriteEndArray();
    }

    private static void WriteNullableString(Utf8JsonWriter writer,string name,string? value)
    {
        if(value==null)writer.WriteNull(name);
        else writer.WriteString(name,value);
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
        writer.WriteNumberValue(decimal.Parse(NormalizeDecimal(value),CultureInfo.InvariantCulture));
    }

    private static string Hash(string prefix,byte[] bytes)=>
        prefix+Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}
