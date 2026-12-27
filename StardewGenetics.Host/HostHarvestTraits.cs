using System.Globalization;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.Operations;

namespace StardewGenetics.Host;

/// <summary>单次收获读取到的遗传产量、再生速度与持续收获状态；仅用于当前收获预检，不持久化。</summary>
internal sealed record HostHarvestTraitValues(double? YieldBonus,double? RegrowthSpeed,
    bool ContinuousHarvest=false,bool ContinuousHarvestRegistered=false,bool ContinuousHarvestPresent=false);

/// <summary>
/// B9.5 遗传产量与再生周期唯一纯逻辑计算入口：
/// 只从已冻结表型中读取当前注册的效果 ID，非法/缺失/歧义/阻断值安全回退原版；
/// 产量沿用 Core 既有“整数部分固定、小数部分一次概率”语义，再生沿用成长速度的整数天除数语义。
/// </summary>
internal static class HostHarvestTraits
{
    /// <summary>异常/超限自定义效果的技术安全上限；官方内容上限为 1.0，此值不参与平衡配置。</summary>
    internal const decimal MaximumExpectedExtraYield=1000m;

    internal static double? SelectYieldBonus(IReadOnlyList<PhenotypeEffect>? effects,
        IReadOnlySet<string>? effectIds)
    {
        var effect=SelectSingle(effects,effectIds);
        if(effect==null||effect.Blocked||effect.NumericValue is not double value||
            !double.IsFinite(value)||value<0)return null;
        return value;
    }

    internal static double? SelectRegrowthSpeed(IReadOnlyList<PhenotypeEffect>? effects,
        IReadOnlySet<string>? effectIds)
    {
        var effect=SelectSingle(effects,effectIds);
        if(effect==null||effect.Blocked||effect.NumericValue is not double value||
            !double.IsFinite(value)||value<=0)return null;
        return value;
    }

    internal static bool SelectContinuousHarvest(IReadOnlyList<PhenotypeEffect>? effects,
        IReadOnlySet<string>? effectIds)
    {
        var effect=SelectSingle(effects,effectIds);
        return effect!=null&&!effect.Blocked&&effect.NumericValue is double value&&
            double.IsFinite(value)&&value>=1d;
    }

    internal static HostHarvestTraitValues? Resolve(GeneticRecord? record,PhenotypeService? phenotypes,
        IReadOnlySet<string>? yieldEffectIds,IReadOnlySet<string>? regrowthEffectIds,
        IReadOnlySet<string>? continuousHarvestEffectIds=null)
    {
        if(record?.Material==null||record.Material.Kind!=GeneticMaterialKind.Individual||
            phenotypes==null)return null;
        bool hasYield=yieldEffectIds!=null&&yieldEffectIds.Count>0;
        bool hasRegrowth=regrowthEffectIds!=null&&regrowthEffectIds.Count>0;
        bool hasContinuous=continuousHarvestEffectIds!=null&&continuousHarvestEffectIds.Count>0;
        if(!hasYield&&!hasRegrowth&&!hasContinuous)return null;
        IReadOnlyList<PhenotypeEffect> effects;
        try{effects=phenotypes.Evaluate(record);}
        catch(Exception){return null;}
        bool hasContinuousEffect=hasContinuous&&effects.Any(effect=>effect!=null&&
            continuousHarvestEffectIds!.Contains(effect.EffectId));
        return new HostHarvestTraitValues(
            hasYield?SelectYieldBonus(effects,yieldEffectIds):null,
            hasRegrowth?SelectRegrowthSpeed(effects,regrowthEffectIds):null,
            hasContinuous&&SelectContinuousHarvest(effects,continuousHarvestEffectIds),
            hasContinuous,hasContinuousEffect);
    }

    internal static double? SelectBirdResistance(IReadOnlyList<PhenotypeEffect>? effects,
        IReadOnlySet<string>? effectIds)
    {
        var effect=SelectSingle(effects,effectIds);
        if(effect==null||effect.Blocked||effect.NumericValue is not double value||
            !double.IsFinite(value)||value<0d||value>1d)return null;
        return value;
    }

    internal static double? ResolveBirdResistance(GeneticRecord? record,PhenotypeService? phenotypes,
        IReadOnlySet<string>? effectIds)
    {
        if(record?.Material==null||record.Material.Kind!=GeneticMaterialKind.Individual||
            phenotypes==null||effectIds==null||effectIds.Count==0)return null;
        try{return SelectBirdResistance(phenotypes.Evaluate(record),effectIds);}
        catch(Exception){return null;}
    }

    /// <summary>只使用已校验的 [0,1] 抗性原值和确定性 [0,1) 随机值；0% 不保护，100% 必定保护。</summary>
    internal static bool ResistsBirdAttack(double? resistance,double roll)
    {
        if(resistance is not double value||!double.IsFinite(value)||value<=0d)return false;
        if(value>=1d)return true;
        return double.IsFinite(roll)&&roll>=0d&&roll<1d&&roll<value;
    }

    /// <summary>
    /// 在原版最终收获数量上单次应用额外产量期望：整数部分固定增加，小数部分按一次概率抽取；
    /// 无有效效果、非法/溢出/超出原版堆叠容纳空间的数值安全回退原版数量。
    /// </summary>
    internal static int CalculateYieldQuantity(int vanillaQuantity,int maximumStackSize,
        double? yieldBonus,Func<double>? nextDouble)
    {
        if(vanillaQuantity<1||maximumStackSize<vanillaQuantity)return vanillaQuantity;
        if(yieldBonus is not double value||!double.IsFinite(value)||value<=0)return vanillaQuantity;
        decimal expected;
        try{expected=(decimal)value;}
        catch(OverflowException){return vanillaQuantity;}
        if(expected<=0m||expected>MaximumExpectedExtraYield)return vanillaQuantity;
        decimal room=maximumStackSize-vanillaQuantity;
        if(expected>room)return vanillaQuantity;
        int guaranteed=(int)decimal.Truncate(expected);
        decimal fraction=expected-guaranteed;
        int extra=guaranteed;
        if(fraction>0m)
        {
            if(nextDouble==null)return vanillaQuantity;
            double roll=nextDouble();
            if(!double.IsFinite(roll)||roll<0||roll>=1)return vanillaQuantity;
            if(roll<(double)fraction)extra++;
        }
        if(extra<=0)return vanillaQuantity;
        long total=(long)vanillaQuantity+extra;
        if(total>maximumStackSize||total>int.MaxValue)return vanillaQuantity;
        return (int)total;
    }

    /// <summary>
    /// 仅对原版具有再生能力的作物调整再生周期：原版再生天数除以速度倍率，按 AwayFromZero 取整，最低 1 天；
    /// 一次性作物、无/非法/溢出倍率保持原版再生天数。
    /// </summary>
    internal static int CalculateRegrowthDays(int vanillaRegrowDays,double? regrowthSpeed)
    {
        if(vanillaRegrowDays<=0)return vanillaRegrowDays;
        if(regrowthSpeed is not double speed||!double.IsFinite(speed)||speed<=0)return vanillaRegrowDays;
        double requested=vanillaRegrowDays/speed;
        if(!double.IsFinite(requested)||requested>int.MaxValue)return vanillaRegrowDays;
        int rounded=(int)Math.Round(requested,MidpointRounding.AwayFromZero);
        return Math.Max(1,rounded);
    }

    /// <summary>
    /// 校验原版未受速生/肥料修正的成熟天数数据；缺失、负数、全零或总和溢出时返回 false，
    /// 由调用方保留原版一次性收获并报告原因。
    /// </summary>
    internal static bool TryVanillaMatureDays(IReadOnlyList<int>? daysInPhase,out int days,out string? reason)
    {
        days=0;reason=null;
        if(daysInPhase==null||daysInPhase.Count==0)
        {
            reason="原版 DaysInPhase 缺失或为空";
            return false;
        }
        long total=0;
        foreach(int value in daysInPhase)
        {
            if(value<0)
            {
                reason="原版 DaysInPhase 含负数";
                return false;
            }
            total+=value;
            if(total>int.MaxValue)
            {
                reason="原版 DaysInPhase 总天数溢出";
                return false;
            }
        }
        if(total<=0)
        {
            reason="原版 DaysInPhase 总天数为零";
            return false;
        }
        days=(int)total;
        return true;
    }

    /// <summary>
    /// ContinuousHarvest 新获得重复收获能力时的纯周期规则：以原版成熟天数为基数，
    /// 只应用既有 RegrowthRate 速度并向上取整，最终不低于 max(2, ceil(0.75 × 原版成熟天数))。
    /// 原版已有再生作物不得调用此公式。数据不可靠或最终天数溢出时返回 null。
    /// </summary>
    internal static int? CalculateContinuousHarvestRegrowthDays(int vanillaMatureDays,double? regrowthSpeed)
    {
        if(vanillaMatureDays<=0)return null;
        long lower=(3L*vanillaMatureDays+3)/4;
        if(lower<2)lower=2;
        long candidate=vanillaMatureDays;
        if(regrowthSpeed is double speed&&double.IsFinite(speed)&&speed>0)
        {
            double requested=vanillaMatureDays/speed;
            if(double.IsFinite(requested)&&requested<=int.MaxValue)
                candidate=(long)Math.Ceiling(requested);
        }
        long result=Math.Max(lower,candidate);
        return result>int.MaxValue?null:(int)result;
    }

    /// <summary>
    /// 统一解析本次有效再生天数：注册了持续收获规则时，只有完整表达才进入再生；
    /// 原版重复收获作物表达时沿用原版再生天数并应用速度，未表达时返回 0 表示不再生；
    /// 一次性作物仅在表达且原版成熟周期可靠时进入再生，否则保持原版非再生。
    /// 未注册持续收获规则时保留旧的原版再生回退。不可靠原因通过 out 参数报告，不猜测天数。
    /// </summary>
    internal static int ResolveRegrowthDays(int vanillaRegrowDays,IReadOnlyList<int>? vanillaDaysInPhase,
        HostHarvestTraitValues? values,out bool continuousHarvestApplied,out string? unavailableReason)
    {
        continuousHarvestApplied=false;unavailableReason=null;
        bool continuousRule=values?.ContinuousHarvestPresent==true||values?.ContinuousHarvest==true;
        if(continuousRule&&values!.ContinuousHarvest!=true)
            return vanillaRegrowDays>0?0:vanillaRegrowDays;
        if(vanillaRegrowDays>0)
            return CalculateRegrowthDays(vanillaRegrowDays,values?.RegrowthSpeed);
        if(!continuousRule||values!.ContinuousHarvest!=true)return vanillaRegrowDays;
        if(!TryVanillaMatureDays(vanillaDaysInPhase,out int matureDays,out unavailableReason))
            return vanillaRegrowDays;
        int? calculated=CalculateContinuousHarvestRegrowthDays(matureDays,values.RegrowthSpeed);
        if(calculated is not int days)
        {
            unavailableReason="持续收获再生周期无法安全计算";
            return vanillaRegrowDays;
        }
        continuousHarvestApplied=true;
        return days;
    }

    private static PhenotypeEffect? SelectSingle(IReadOnlyList<PhenotypeEffect>? effects,
        IReadOnlySet<string>? effectIds)
    {
        if(effects==null||effectIds==null||effectIds.Count==0)return null;
        PhenotypeEffect? match=null;
        foreach(var effect in effects)
        {
            if(effect==null||!effectIds.Contains(effect.EffectId))continue;
            if(match!=null)return null;
            match=effect;
        }
        return match;
    }
}

/// <summary>
/// 一次收获会话使用的性状规划器：复用同一次表型读取，按存档/材料/周期确定性派生概率抽取，
/// 不修改实体、库存、随机状态或持久化；无效上下文安全回退原版。
/// </summary>
internal sealed class HostHarvestTraitPlanner
{
    internal const string YieldRollDomain="harvest-yield";

    private readonly PhenotypeService? phenotypes;
    private readonly IReadOnlySet<string>? yieldEffectIds;
    private readonly IReadOnlySet<string>? regrowthEffectIds;
    private readonly IReadOnlySet<string>? continuousHarvestEffectIds;
    private readonly CalculationRandom? random;
    private readonly Action<string>? diagnostic;
    private readonly HashSet<string> reportedDiagnostics=new(StringComparer.Ordinal);

    internal HostHarvestTraitPlanner(PhenotypeService? phenotypes,
        IReadOnlySet<string>? yieldEffectIds,IReadOnlySet<string>? regrowthEffectIds,
        CalculationRandom? random,IReadOnlySet<string>? continuousHarvestEffectIds=null,
        Action<string>? diagnostic=null)
    {
        this.phenotypes=phenotypes;
        this.yieldEffectIds=yieldEffectIds;
        this.regrowthEffectIds=regrowthEffectIds;
        this.random=random;
        this.continuousHarvestEffectIds=continuousHarvestEffectIds;
        this.diagnostic=diagnostic;
    }

    internal HostHarvestTraitValues? Evaluate(GeneticRecord? record,string saveId,string materialId,long cycle)
        =>HostHarvestTraits.Resolve(record,phenotypes,yieldEffectIds,regrowthEffectIds,
            continuousHarvestEffectIds);

    internal int ApplyYield(int vanillaQuantity,int maximumStackSize,HostHarvestTraitValues? values,
        string saveId,string materialId,long cycle)
    {
        if(values?.YieldBonus is not double bonus||bonus<=0||random==null||
            string.IsNullOrWhiteSpace(saveId)||string.IsNullOrWhiteSpace(materialId)||cycle<0)
            return vanillaQuantity;
        return HostHarvestTraits.CalculateYieldQuantity(vanillaQuantity,maximumStackSize,bonus,
            ()=>CreateYieldRandom(random,saveId,materialId,cycle).NextDouble());
    }

    internal int ApplyRegrowth(int vanillaRegrowDays,HostHarvestTraitValues? values)
        =>(values?.ContinuousHarvestPresent==true||values?.ContinuousHarvest==true)&&values?.ContinuousHarvest!=true
            ?vanillaRegrowDays>0?0:vanillaRegrowDays
            :HostHarvestTraits.CalculateRegrowthDays(vanillaRegrowDays,values?.RegrowthSpeed);

    internal void ReportContinuousHarvestUnavailable(string seedId,string reason)
    {
        string message=$"ContinuousHarvest remained inactive for crop '{seedId}': {reason}; vanilla harvest behavior is preserved.";
        if(diagnostic==null||!reportedDiagnostics.Add(message))return;
        try{diagnostic(message);}
        catch{/* 诊断失败不得改变收获行为。 */}
    }

    internal static Random CreateYieldRandom(CalculationRandom random,string saveId,string materialId,long cycle)
    {
        ArgumentNullException.ThrowIfNull(random);
        if(string.IsNullOrWhiteSpace(saveId)||string.IsNullOrWhiteSpace(materialId)||cycle<0)
            throw new ArgumentException("Invalid yield roll identity.");
        string id=materialId+":"+cycle.ToString(CultureInfo.InvariantCulture);
        return random.Create(saveId,YieldRollDomain,id,"core.harvest:"+id);
    }
}
