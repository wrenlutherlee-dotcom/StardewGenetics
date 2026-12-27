using System.Globalization;
using StardewGenetics.Core.Expression;
using StardewGenetics.Host;

namespace StardewGenetics.Base;

/// <summary>官方三种抗性效果的固定定义；仅描述效果、位点与季节类别归属，不改遗传表达规则。</summary>
internal sealed record CropResistanceDefinition(
    string EffectId,
    string LocusId,
    HostCropToleranceKind SeasonKind)
{
    internal bool IsDrought=>SeasonKind==HostCropToleranceKind.None;
}

/// <summary>
/// Alpha.5-C 官方作物抗逆规则的唯一来源：季节扩展阈值、耐旱保护阈值与三种效果归属均在此定义，
/// 同时用于 Host 启动注册、实际判定与 Base 全部展示；UI 不得另外硬编码这些阈值。
/// </summary>
internal static class CropResistanceRules
{
    internal static readonly CropResistanceDefinition[] Definitions=
    {
        new(BaseOfficialContent.ColdResistanceEffectId,"Cold",HostCropToleranceKind.Cold),
        new(BaseOfficialContent.HeatResistanceEffectId,"Heat",HostCropToleranceKind.Heat),
        new(BaseOfficialContent.DroughtResistanceEffectId,"Drought",HostCropToleranceKind.None)
    };

    /// <summary>
    /// 已确认的四季扩展与耐旱规则：普通跨季生长/存活≥50%、播种≥75%；夏冬极端跨季生长/存活≥75%、播种100%；
    /// 春/秋互扩取耐寒与耐暑较高值；连续缺水 60% 保护 1 天、100% 保护 2 天。全部为包含边界值。
    /// </summary>
    internal static readonly HostCropEnvironmentPolicyDefinition OfficialPolicy=new(
        BaseOfficialContent.ColdResistanceEffectId,
        BaseOfficialContent.HeatResistanceEffectId,
        BaseOfficialContent.DroughtResistanceEffectId,
        Array.AsReadOnly(new[]
        {
            new HostCropSeasonExtensionRule(HostCropSeasonMask.Spring|HostCropSeasonMask.Fall,
                HostCropSeasonMask.Summer,HostCropToleranceKind.Heat,0.50,0.75),
            new HostCropSeasonExtensionRule(HostCropSeasonMask.Spring|HostCropSeasonMask.Fall,
                HostCropSeasonMask.Winter,HostCropToleranceKind.Cold,0.50,0.75),
            new HostCropSeasonExtensionRule(HostCropSeasonMask.Summer,
                HostCropSeasonMask.Spring|HostCropSeasonMask.Fall,HostCropToleranceKind.Cold,0.50,0.75),
            new HostCropSeasonExtensionRule(HostCropSeasonMask.Summer,
                HostCropSeasonMask.Winter,HostCropToleranceKind.Cold,0.75,1.00),
            new HostCropSeasonExtensionRule(HostCropSeasonMask.Winter,
                HostCropSeasonMask.Spring|HostCropSeasonMask.Fall,HostCropToleranceKind.Heat,0.50,0.75),
            new HostCropSeasonExtensionRule(HostCropSeasonMask.Winter,
                HostCropSeasonMask.Summer,HostCropToleranceKind.Heat,0.75,1.00),
            new HostCropSeasonExtensionRule(HostCropSeasonMask.Spring,
                HostCropSeasonMask.Fall,HostCropToleranceKind.Cold|HostCropToleranceKind.Heat,0.50,0.75),
            new HostCropSeasonExtensionRule(HostCropSeasonMask.Fall,
                HostCropSeasonMask.Spring,HostCropToleranceKind.Cold|HostCropToleranceKind.Heat,0.50,0.75)
        }),
        Array.AsReadOnly(new[]
        {
            new HostCropDroughtProtectionRule(0.60,1),
            new HostCropDroughtProtectionRule(1.00,2)
        }),
        "Official crop environment tolerances",1,
        "Official season extension, planting and deterministic consecutive dry-day protection rules.");

    internal static bool IsResistanceEffect(string? effectId)=>
        Definitions.Any(definition=>string.Equals(definition.EffectId,effectId,StringComparison.Ordinal));

    internal static CropResistanceDefinition? Find(string? effectId)=>
        Definitions.FirstOrDefault(definition=>
            string.Equals(definition.EffectId,effectId,StringComparison.Ordinal));

    internal static CropResistanceDefinition? Find(HostCropToleranceKind kind)=>
        kind==HostCropToleranceKind.None
            ?Definitions.Single(definition=>definition.IsDrought)
            :Definitions.Single(definition=>definition.SeasonKind==kind);

    /// <summary>读取官方三种抗性效果；缺失、阻断、重复或非有限值均保持 null，不追加默认值。</summary>
    internal static HostCropToleranceValues ReadValues(IReadOnlyList<PhenotypeEffect>? effects)
    {
        if(effects==null)return HostCropToleranceValues.Empty;
        return new(
            Read(effects,BaseOfficialContent.ColdResistanceEffectId),
            Read(effects,BaseOfficialContent.HeatResistanceEffectId),
            Read(effects,BaseOfficialContent.DroughtResistanceEffectId));
    }

    internal static double? ValueFor(HostCropToleranceValues? values,CropResistanceDefinition definition)
    {
        if(values==null||definition==null)return null;
        return definition.SeasonKind switch
        {
            HostCropToleranceKind.Cold=>values.ColdTolerance,
            HostCropToleranceKind.Heat=>values.HeatTolerance,
            HostCropToleranceKind.None=>values.DroughtTolerance,
            _=>null
        };
    }

    internal static double? ValueFor(HostCropToleranceValues? values,HostCropToleranceKind kind)
    {
        if(values==null)return null;
        return kind switch
        {
            HostCropToleranceKind.Cold=>values.ColdTolerance,
            HostCropToleranceKind.Heat=>values.HeatTolerance,
            HostCropToleranceKind.Cold|HostCropToleranceKind.Heat=>
                values.ColdTolerance is double cold&&values.HeatTolerance is double heat
                    ?Math.Max(cold,heat)
                    :values.ColdTolerance??values.HeatTolerance,
            _=>values.DroughtTolerance
        };
    }

    /// <summary>某一抗性在该物种原版适宜季节下首次可能产生生长收益的最低阈值；无相关规则返回 null。</summary>
    internal static double? MinimumGrowthThreshold(CropResistanceDefinition definition,
        HostCropSeasonMask nativeSeasons,HostCropEnvironmentPolicyDefinition? policy=null)
    {
        if(definition==null||definition.IsDrought||nativeSeasons==HostCropSeasonMask.None)return null;
        double? minimum=null;
        foreach(var rule in (policy??OfficialPolicy).SeasonRules)
        {
            if((rule.RequiredTolerances&definition.SeasonKind)==HostCropToleranceKind.None||
                (rule.NativeSeasons&nativeSeasons)==HostCropSeasonMask.None)continue;
            if(minimum==null||rule.GrowthThreshold<minimum)minimum=rule.GrowthThreshold;
        }
        return minimum;
    }

    internal static string PercentText(double value)=>
        (value*100).ToString("0.##",CultureInfo.InvariantCulture)+"%";

    internal static string PointsText(double delta)=>
        Math.Max(0,delta*100).ToString("0.##",CultureInfo.InvariantCulture);

    internal static bool SamePolicy(HostCropEnvironmentPolicyDefinition? left,
        HostCropEnvironmentPolicyDefinition? right)
    {
        if(left==null||right==null)return false;
        if(left.ColdEffectId!=right.ColdEffectId||left.HeatEffectId!=right.HeatEffectId||
            left.DroughtEffectId!=right.DroughtEffectId||left.Version!=right.Version||
            left.SeasonRules==null||right.SeasonRules==null||left.DroughtProtectionRules==null||
            right.DroughtProtectionRules==null||left.SeasonRules.Count!=right.SeasonRules.Count||
            left.DroughtProtectionRules.Count!=right.DroughtProtectionRules.Count)return false;
        for(int i=0;i<left.SeasonRules.Count;i++)
            if(left.SeasonRules[i]!=right.SeasonRules[i])return false;
        for(int i=0;i<left.DroughtProtectionRules.Count;i++)
            if(left.DroughtProtectionRules[i]!=right.DroughtProtectionRules[i])return false;
        return true;
    }

    private static double? Read(IReadOnlyList<PhenotypeEffect> effects,string effectId)
    {
        PhenotypeEffect? match=null;
        foreach(var effect in effects)
        {
            if(effect==null||!string.Equals(effect.EffectId,effectId,StringComparison.Ordinal))continue;
            if(match!=null)return null;
            match=effect;
        }
        if(match==null||match.Blocked||match.NumericValue is not double value||!double.IsFinite(value))
            return null;
        return value;
    }
}
