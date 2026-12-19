using System.Globalization;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.Operations;

namespace StardewGenetics.Host;

/// <summary>单次收获读取到的遗传产量与再生性状值；仅用于当前收获预检，不持久化。</summary>
internal sealed record HostHarvestTraitValues(double? YieldBonus,double? RegrowthSpeed);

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

    internal static HostHarvestTraitValues? Resolve(GeneticRecord? record,PhenotypeService? phenotypes,
        IReadOnlySet<string>? yieldEffectIds,IReadOnlySet<string>? regrowthEffectIds)
    {
        if(record?.Material==null||record.Material.Kind!=GeneticMaterialKind.Individual||
            phenotypes==null)return null;
        bool hasYield=yieldEffectIds!=null&&yieldEffectIds.Count>0;
        bool hasRegrowth=regrowthEffectIds!=null&&regrowthEffectIds.Count>0;
        if(!hasYield&&!hasRegrowth)return null;
        IReadOnlyList<PhenotypeEffect> effects;
        try{effects=phenotypes.Evaluate(record);}
        catch(Exception){return null;}
        return new HostHarvestTraitValues(
            hasYield?SelectYieldBonus(effects,yieldEffectIds):null,
            hasRegrowth?SelectRegrowthSpeed(effects,regrowthEffectIds):null);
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
    private readonly CalculationRandom? random;

    internal HostHarvestTraitPlanner(PhenotypeService? phenotypes,
        IReadOnlySet<string>? yieldEffectIds,IReadOnlySet<string>? regrowthEffectIds,
        CalculationRandom? random)
    {
        this.phenotypes=phenotypes;
        this.yieldEffectIds=yieldEffectIds;
        this.regrowthEffectIds=regrowthEffectIds;
        this.random=random;
    }

    internal HostHarvestTraitValues? Evaluate(GeneticRecord? record,string saveId,string materialId,long cycle)
        =>HostHarvestTraits.Resolve(record,phenotypes,yieldEffectIds,regrowthEffectIds);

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
        =>HostHarvestTraits.CalculateRegrowthDays(vanillaRegrowDays,values?.RegrowthSpeed);

    internal static Random CreateYieldRandom(CalculationRandom random,string saveId,string materialId,long cycle)
    {
        ArgumentNullException.ThrowIfNull(random);
        if(string.IsNullOrWhiteSpace(saveId)||string.IsNullOrWhiteSpace(materialId)||cycle<0)
            throw new ArgumentException("Invalid yield roll identity.");
        string id=materialId+":"+cycle.ToString(CultureInfo.InvariantCulture);
        return random.Create(saveId,YieldRollDomain,id,"core.harvest:"+id);
    }
}
