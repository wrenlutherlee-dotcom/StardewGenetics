using System.Collections.ObjectModel;
using System.Globalization;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Expression;
using StardewGenetics.Host;

namespace StardewGenetics.Base;

/// <summary>评价主体类别；加工产品与遗传材料严格区分。</summary>
internal enum EvaluationSubjectKind
{
    RawMaterial=0,
    ProcessedProduct=1
}

/// <summary>评价规则优先级层；同层冲突按确定性失败处理，不回退到低层。</summary>
internal enum EvaluationRuleLayer
{
    BaseDefault=1,
    Category=2,
    SpeciesOrMachine=3,
    PlayerExplicit=4
}

/// <summary>性状缺失时的处理策略；可选缺失重新归一化，必要缺失返回不可评估。</summary>
internal enum EvaluationMissingPolicy
{
    Required=0,
    Optional=1
}

/// <summary>数据驱动评价曲线类型。</summary>
internal enum EvaluationCurveKind
{
    Positive=0,
    Inverse=1,
    Optimal=2,
    Threshold=3
}

/// <summary>五级默认评价等级；阈值可由内容配置覆盖。</summary>
internal enum EvaluationGrade
{
    Unsuitable=0,
    Ordinary=1,
    Good=2,
    Excellent=3,
    Outstanding=4
}

/// <summary>评价可用状态；投影层区分不可评估、不可见与缺少可信输入。</summary>
internal enum EvaluationStatus
{
    Evaluated=0,
    NotEvaluable=1,
    NotApplicable=2,
    HiddenOrRestricted=3,
    MissingTrustedInput=4
}

/// <summary>评价规则与输入的权威状态；客机未确认权威规则时不得产出本地权威结果。</summary>
internal enum EvaluationAuthority
{
    LocalAuthoritative=0,
    HostAuthoritative=1,
    GuestUnverified=2
}

/// <summary>客观表型条目存在形态；缺失由字典中不存在该效果表达，不等价于零。</summary>
internal enum PhenotypePresence
{
    PresentNumeric=0,
    PresentDiscrete=1,
    Blocked=2
}

/// <summary>评价输入是否来自可信权威来源。</summary>
internal enum EvaluationInputStatus
{
    Trusted=0,
    Unavailable=1
}

/// <summary>单项准则在评价中的处理结果。</summary>
internal enum EvaluationContributionStatus
{
    Scored=0,
    MissingOptionalOmitted=1,
    BlockedOptionalOmitted=2,
    NonNumericOptionalOmitted=3,
    MissingRequired=4,
    BlockedRequired=5,
    NonNumericRequired=6
}

/// <summary>限制因素原因。</summary>
internal enum EvaluationLimitingReason
{
    MissingRequired=0,
    BlockedRequired=1,
    NonNumericRequired=2,
    LowScore=3
}

/// <summary>评价主体标识；不包含材料唯一 ID 或基因型信息。</summary>
internal sealed record EvaluationSubject(
    EvaluationSubjectKind Kind,
    string? SpeciesId=null,
    string? ItemId=null,
    string? Category=null,
    string? MachineId=null,
    string? ProductKind=null)
{
    /// <summary>创建原材料评价主体。</summary>
    internal static EvaluationSubject RawMaterial(string? speciesId,string? itemId=null,string? category=null)=>
        new(EvaluationSubjectKind.RawMaterial,speciesId,itemId,category);

    /// <summary>创建加工产品评价主体；不携带基因型或原材料材料身份。</summary>
    internal static EvaluationSubject ProcessedProduct(string? productKind,string? speciesId=null,
        string? machineId=null,string? category=null)=>
        new(EvaluationSubjectKind.ProcessedProduct,speciesId,null,category,machineId,productKind);
}

/// <summary>客观表型条目；数值使用十进制避免二进制浮点带来的平台差异。</summary>
internal sealed record PhenotypeEntry
{
    internal PhenotypeEntry(PhenotypePresence presence,decimal? numericValue=null,
        IReadOnlyList<string>? discreteValues=null)
    {
        Presence=presence;
        NumericValue=numericValue;
        DiscreteValues=discreteValues??Array.Empty<string>();
    }

    internal PhenotypePresence Presence {get;}
    internal decimal? NumericValue {get;}
    internal IReadOnlyList<string> DiscreteValues {get;}

    /// <summary>创建数值表型条目。</summary>
    internal static PhenotypeEntry Numeric(decimal value)=>new(PhenotypePresence.PresentNumeric,value);

    /// <summary>创建离散表型条目；数值曲线不能消费离散值。</summary>
    internal static PhenotypeEntry Discrete(IEnumerable<string> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var normalized=values.Where(value=>!string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.Ordinal).OrderBy(value=>value,StringComparer.Ordinal)
            .ToArray();
        return new(PhenotypePresence.PresentDiscrete,null,Array.AsReadOnly(normalized));
    }

    /// <summary>创建被遗传互作阻塞的表型条目。</summary>
    internal static PhenotypeEntry Blocked()=>new(PhenotypePresence.Blocked);
}

/// <summary>
/// 规范客观表型向量；仅由 Core 客观表型结果转换而来，不包含贡献者、互作或基因型信息。
/// 缺失效果不出现在字典中，未知或隐藏性状不会被默认当零处理。
/// </summary>
internal sealed record EvaluationPhenotypeInput(
    EvaluationInputStatus Status,
    IReadOnlyDictionary<string,PhenotypeEntry> Effects,
    string? SourceFingerprint=null)
{
    private static readonly IReadOnlyDictionary<string,EvaluationTraitAvailability> EmptyTraitAvailability=
        new ReadOnlyDictionary<string,EvaluationTraitAvailability>(
            new Dictionary<string,EvaluationTraitAvailability>(StringComparer.Ordinal));

    /// <summary>展示分类使用的性状可得性映射；不改变遗传计算或权威评价数值。</summary>
    internal IReadOnlyDictionary<string,EvaluationTraitAvailability> TraitAvailability {get;init;}=EmptyTraitAvailability;

    /// <summary>权威输入不可用时的安全空输入；字典以只读包装对外暴露，防止指纹缓存依赖被修改。</summary>
    internal static EvaluationPhenotypeInput Unavailable()=>
        new(EvaluationInputStatus.Unavailable,new ReadOnlyDictionary<string,PhenotypeEntry>(
            new Dictionary<string,PhenotypeEntry>(StringComparer.Ordinal)));

    /// <summary>克隆并规范化表型条目，避免调用方后续修改影响评价缓存或结果。</summary>
    internal static EvaluationPhenotypeInput Trusted(IReadOnlyDictionary<string,PhenotypeEntry>? effects)
    {
        var copy=new Dictionary<string,PhenotypeEntry>(StringComparer.Ordinal);
        if(effects!=null)
        {
            foreach(var pair in effects.OrderBy(item=>item.Key,StringComparer.Ordinal))
            {
                if(string.IsNullOrWhiteSpace(pair.Key))continue;
                var entry=pair.Value;
                if(entry==null)
                {
                    copy[pair.Key]=PhenotypeEntry.Blocked();
                    continue;
                }
                switch(entry.Presence)
                {
                    case PhenotypePresence.PresentNumeric when entry.NumericValue.HasValue:
                        copy[pair.Key]=PhenotypeEntry.Numeric(entry.NumericValue.Value);
                        break;
                    case PhenotypePresence.PresentDiscrete when entry.DiscreteValues.Count>0:
                        copy[pair.Key]=PhenotypeEntry.Discrete(entry.DiscreteValues);
                        break;
                    default:
                        copy[pair.Key]=PhenotypeEntry.Blocked();
                        break;
                }
            }
        }
        return new(EvaluationInputStatus.Trusted,new ReadOnlyDictionary<string,PhenotypeEntry>(copy));
    }
}

/// <summary>评价调用上下文；包含用途、权威状态、展示精度、存档范围与玩家显式规则开关。</summary>
internal sealed record EvaluationContext(
    string UseId,
    EvaluationAuthority Authority=EvaluationAuthority.LocalAuthoritative,
    int DisplayDecimals=0,
    string SaveScopeId="default",
    bool AllowPlayerExplicitRules=true)
{
    /// <summary>校验上下文是否可用于评价。</summary>
    internal bool IsValid(out string? error)
    {
        if(string.IsNullOrWhiteSpace(UseId)||UseId.Length>128||HasWhitespaceOrControl(UseId))
        {
            error="Evaluation use ID is empty or invalid.";
            return false;
        }
        if(!Enum.IsDefined(typeof(EvaluationAuthority),Authority))
        {
            error="Evaluation authority is invalid.";
            return false;
        }
        if(DisplayDecimals<0||DisplayDecimals>2)
        {
            error="Evaluation display decimals must be between 0 and 2.";
            return false;
        }
        if(string.IsNullOrWhiteSpace(SaveScopeId)||SaveScopeId.Length>128)
        {
            error="Evaluation save scope ID is empty or invalid.";
            return false;
        }
        error=null;
        return true;
    }

    private static bool HasWhitespaceOrControl(string value)=>
        value.Any(char.IsWhiteSpace)||value.Any(char.IsControl);
}

/// <summary>可配置五级等级阈值，使用 0—10000 定点整数（对应 0.00—100.00）。</summary>
internal sealed record EvaluationGradeThresholds(
    int OrdinaryMin=4000,
    int GoodMin=6000,
    int ExcellentMin=8000,
    int OutstandingMin=9500)
{
    /// <summary>默认五级阈值：0—39.99 不适合、40—59.99 普通、60—79.99 良好、80—94.99 优秀、95—100 卓越。</summary>
    internal static EvaluationGradeThresholds Default {get;}=new();

    /// <summary>校验阈值严格递增且位于合法范围。</summary>
    internal bool IsValid(out string? error)
    {
        if(OrdinaryMin<=0||GoodMin<=OrdinaryMin||ExcellentMin<=GoodMin||
            OutstandingMin<=ExcellentMin||OutstandingMin>10000)
        {
            error="Grade thresholds must satisfy 0 < OrdinaryMin < GoodMin < ExcellentMin < OutstandingMin <= 10000.";
            return false;
        }
        error=null;
        return true;
    }

    /// <summary>按展示舍入后的定点评分判定等级，确保显示值与等级一致。</summary>
    internal EvaluationGrade Classify(int displayFixedScore)
    {
        int score=Math.Clamp(displayFixedScore,0,EvaluationMath.MaxScore);
        if(score>=OutstandingMin)return EvaluationGrade.Outstanding;
        if(score>=ExcellentMin)return EvaluationGrade.Excellent;
        if(score>=GoodMin)return EvaluationGrade.Good;
        if(score>=OrdinaryMin)return EvaluationGrade.Ordinary;
        return EvaluationGrade.Unsuitable;
    }
}

/// <summary>阈值曲线阶梯点；UpTo 为包含上界，null 表示兜底阶梯且必须位于末尾。</summary>
internal sealed record EvaluationThresholdPoint(decimal? UpTo,int Score);

/// <summary>评价曲线定义；参数合法性由内容校验器统一检查。</summary>
internal sealed record EvaluationCurveDefinition(
    EvaluationCurveKind Kind,
    decimal? Min=null,
    decimal? Max=null,
    decimal? IdealMin=null,
    decimal? IdealMax=null,
    IReadOnlyList<EvaluationThresholdPoint>? Points=null)
{
    internal IReadOnlyList<EvaluationThresholdPoint> Thresholds=>Points??Array.Empty<EvaluationThresholdPoint>();
}

/// <summary>评价准则：效果、权重、缺失策略与曲线。</summary>
internal sealed record EvaluationCriterionDefinition(
    string EffectId,
    decimal Weight,
    EvaluationMissingPolicy Missing,
    EvaluationCurveDefinition Curve);

/// <summary>已完成校验的规范化评价规则。</summary>
internal sealed record EvaluationRuleDefinition(
    string OwnerId,
    string PackVersion,
    string RuleId,
    string UseId,
    EvaluationRuleLayer Layer,
    IReadOnlyList<EvaluationSubjectKind> SubjectKinds,
    IReadOnlyList<string> SpeciesIds,
    IReadOnlyList<string> MachineIds,
    IReadOnlyList<string> Categories,
    IReadOnlyList<string> ItemIds,
    IReadOnlyList<string> ProductKinds,
    IReadOnlyList<EvaluationCriterionDefinition> Criteria,
    EvaluationGradeThresholds Thresholds);

/// <summary>评价结果规则来源与版本信息；仅内部权威结果携带。</summary>
internal sealed record EvaluationRuleSource(
    string OwnerId,
    string RuleId,
    string PackVersion,
    EvaluationRuleLayer Layer,
    EvaluationGradeThresholds Thresholds);

/// <summary>单条准则对评价的贡献；不包含基因型、等位基因或原始表型数值。</summary>
internal sealed record EvaluationContribution(
    string EffectId,
    decimal Weight,
    EvaluationMissingPolicy Missing,
    EvaluationCurveKind CurveKind,
    EvaluationContributionStatus Status,
    int? CriterionScoreFixed);

/// <summary>评价限制因素；只描述效果与原因，不暴露 Contributor 或互作条件。</summary>
internal sealed record EvaluationLimitingFactor(
    string EffectId,
    EvaluationLimitingReason Reason,
    int? CriterionScoreFixed);

/// <summary>
/// 权威评价内部结果；包含规则来源、原始定点分、展示舍入分、等级、贡献与限制因素。
/// 展示层必须经可见性投影后才能交给玩家。
/// </summary>
internal sealed record EvaluationResult(
    string UseId,
    EvaluationStatus Status,
    int? RawScoreFixed,
    int? DisplayScoreFixed,
    EvaluationGrade? Grade,
    string? DisplayScoreText,
    int DisplayDecimals,
    IReadOnlyList<EvaluationContribution> Contributions,
    IReadOnlyList<EvaluationLimitingFactor> LimitingFactors,
    IReadOnlyList<string> Diagnostics,
    EvaluationRuleSource? RuleSource,
    string RulesFingerprint,
    string? RuleFingerprint,
    bool IsAuthoritative)
{
    /// <summary>创建缺少可信输入的保守结果。</summary>
    internal static EvaluationResult MissingInput(string useId,string rulesFingerprint,int displayDecimals)=>
        new(useId,EvaluationStatus.MissingTrustedInput,null,null,null,null,displayDecimals,
            Array.Empty<EvaluationContribution>(),Array.Empty<EvaluationLimitingFactor>(),
            Array.Empty<string>(),null,rulesFingerprint,null,false);
}

/// <summary>当前玩家可见的只读评价投影；受限状态下不携带分值、等级、贡献或诊断。</summary>
internal sealed record EvaluationProjection(
    string UseId,
    EvaluationStatus Status,
    EvaluationGrade? Grade,
    int? VisibleScoreFixed,
    string? DisplayScoreText,
    IReadOnlyList<EvaluationContribution> Contributions,
    IReadOnlyList<EvaluationLimitingFactor> LimitingFactors,
    IReadOnlyList<string> Diagnostics,
    bool Restricted,
    bool IsAuthoritative);

/// <summary>曲线计算与定点舍入工具；所有算法使用确定性十进制运算。</summary>
internal static class EvaluationMath
{
    internal const int MaxScore=10000;

    /// <summary>向远离零方向舍入到整数，保证 .5 边界确定。</summary>
    internal static int RoundAwayFromZero(decimal value)
    {
        var rounded=decimal.Round(value,0,MidpointRounding.AwayFromZero);
        if(rounded>=int.MaxValue)return int.MaxValue;
        if(rounded<=int.MinValue)return int.MinValue;
        return (int)rounded;
    }

    /// <summary>按展示小数位对定点分舍入；级别判定与显示文本均使用该结果。</summary>
    internal static int RoundToDisplayFixed(int rawFixedScore,int displayDecimals)
    {
        int clamped=Math.Clamp(rawFixedScore,0,MaxScore);
        if(displayDecimals>=2)return clamped;
        int step=displayDecimals==1?10:100;
        int units=RoundAwayFromZero((decimal)clamped/step);
        return Math.Clamp(units*step,0,MaxScore);
    }

    /// <summary>使用不变文化格式化展示分值，确保与等级判定使用同一舍入结果。</summary>
    internal static string FormatDisplayScore(int displayFixedScore,int displayDecimals)
    {
        decimal value=displayFixedScore/100m;
        string format=displayDecimals switch
        {
            <=0=>"0",
            1=>"0.0",
            _=>"0.00"
        };
        return value.ToString(format,CultureInfo.InvariantCulture);
    }

    /// <summary>计算曲线定点评分并夹取到 0—10000。</summary>
    internal static int EvaluateCurve(EvaluationCurveDefinition curve,decimal value)
    {
        decimal score;
        switch(curve.Kind)
        {
            case EvaluationCurveKind.Positive:
            {
                decimal min=curve.Min!.Value,max=curve.Max!.Value;
                if(value<=min)score=0m;
                else if(value>=max)score=MaxScore;
                else score=(value-min)*MaxScore/(max-min);
                break;
            }
            case EvaluationCurveKind.Inverse:
            {
                decimal min=curve.Min!.Value,max=curve.Max!.Value;
                if(value<=min)score=MaxScore;
                else if(value>=max)score=0m;
                else score=(max-value)*MaxScore/(max-min);
                break;
            }
            case EvaluationCurveKind.Optimal:
            {
                decimal min=curve.Min!.Value,idealMin=curve.IdealMin!.Value;
                decimal idealMax=curve.IdealMax!.Value,max=curve.Max!.Value;
                if(value<=min||value>=max)score=0m;
                else if(value>=idealMin&&value<=idealMax)score=MaxScore;
                else if(value<idealMin)score=(value-min)*MaxScore/(idealMin-min);
                else score=(max-value)*MaxScore/(max-idealMax);
                break;
            }
            case EvaluationCurveKind.Threshold:
            {
                int step=0;
                foreach(var point in curve.Thresholds)
                {
                    step=point.Score;
                    if(!point.UpTo.HasValue||value<=point.UpTo.Value)break;
                }
                score=step;
                break;
            }
            default:
                throw new InvalidOperationException("Unknown evaluation curve kind.");
        }
        return Math.Clamp(RoundAwayFromZero(score),0,MaxScore);
    }
}

/// <summary>将 Core 客观表型或 Host 权威只读查询结果转换为评价输入，不重复实现遗传计算。</summary>
internal static class EvaluationPhenotypeAdapter
{
    /// <summary>从 Core 表型效果列表转换；仅保留数值/离散/阻塞存在形态，丢弃贡献者与互作明细。</summary>
    internal static EvaluationPhenotypeInput FromCore(IReadOnlyList<PhenotypeEffect>? effects,
        GeneticRecord? record=null,GeneticsCatalog? catalog=null)
    {
        if(effects==null)return EvaluationPhenotypeInput.Unavailable();
        var map=new Dictionary<string,PhenotypeEntry>(StringComparer.Ordinal);
        foreach(var effect in effects)
        {
            if(effect==null||string.IsNullOrWhiteSpace(effect.EffectId))continue;
            if(effect.Blocked)
            {
                map[effect.EffectId]=PhenotypeEntry.Blocked();
                continue;
            }
            if(effect.NumericValue is double numeric)
            {
                if(!double.IsFinite(numeric))
                {
                    map[effect.EffectId]=PhenotypeEntry.Blocked();
                    continue;
                }
                try
                {
                    map[effect.EffectId]=PhenotypeEntry.Numeric((decimal)numeric);
                }
                catch(OverflowException)
                {
                    map[effect.EffectId]=PhenotypeEntry.Blocked();
                }
                continue;
            }
            if(effect.DiscreteValues!=null&&effect.DiscreteValues.Count>0)
                map[effect.EffectId]=PhenotypeEntry.Discrete(effect.DiscreteValues);
            else
                map[effect.EffectId]=PhenotypeEntry.Blocked();
        }
        var input=EvaluationPhenotypeInput.Trusted(map);
        return record!=null&&catalog!=null?AttachTraitAvailability(input,catalog,record):input;
    }

    /// <summary>为可信表型附加仅用于展示的性状可得性分类；不改变表型字典或评价计算输入。</summary>
    internal static EvaluationPhenotypeInput AttachTraitAvailability(EvaluationPhenotypeInput input,
        GeneticsCatalog? catalog,GeneticRecord? record)
    {
        if(input is null)return EvaluationPhenotypeInput.Unavailable();
        if(input.Status!=EvaluationInputStatus.Trusted)return input;
        var potential=EvaluationTraitPotential.Build(catalog,record);
        if(potential.Count==0)return input;
        var map=new Dictionary<string,EvaluationTraitAvailability>(potential,StringComparer.Ordinal);
        foreach(var pair in input.Effects)
            map[pair.Key]=EvaluationTraitAvailability.ExistsExpressed;
        return input with
        {
            TraitAvailability=new ReadOnlyDictionary<string,EvaluationTraitAvailability>(map)
        };
    }

    /// <summary>
    /// 通过既有 Host 只读实体检查与 Core 公共查询取得客观表型；
    /// 输入不可信、目录未冻结、实体未解析或查询失败时返回不可用而不是猜测数值。
    /// </summary>
    internal static EvaluationPhenotypeInput FromHostLookup(HostMaterialEntityLookup? lookup,
        IGeneticsQuery? query,GeneticsCatalog? catalog)
    {
        if(lookup==null||!lookup.Resolved||lookup.Material==null||query==null||catalog==null||
            !catalog.RulesFrozen)
            return EvaluationPhenotypeInput.Unavailable();
        var record=lookup.Material.Record;
        if(record?.Material==null||record.Material.Kind!=GeneticMaterialKind.Individual)
            return EvaluationPhenotypeInput.Unavailable();
        var species=catalog.Species.FirstOrDefault(item=>
            string.Equals(item.Id,record.Material.Identity.SpeciesId,StringComparison.Ordinal));
        if(species==null||species.Schema!=record.Material.Identity.Schema)
            return EvaluationPhenotypeInput.Unavailable();
        try
        {
            var effects=query.EvaluatePhenotype(record);
            return effects==null?EvaluationPhenotypeInput.Unavailable():FromCore(effects,record,catalog);
        }
        catch
        {
            return EvaluationPhenotypeInput.Unavailable();
        }
    }
}
