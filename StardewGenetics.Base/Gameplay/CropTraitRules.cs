using StardewGenetics.Core.Expression;

namespace StardewGenetics.Base;

/// <summary>原版作物成熟/再生基础数据；仅用于 Base 展示，不参与任何运行时写入。</summary>
internal sealed record CropNativeTiming(int VanillaRegrowDays,int? VanillaMatureDays)
{
    internal bool HasNativeRegrowth=>VanillaRegrowDays>0;
}

/// <summary>由运行时最终 Data/Crops 与冻结目录映射解析原版周期；纯逻辑测试可显式传入。</summary>
internal static class CropTraitSource
{
    private static Func<string,CropNativeTiming?>? resolver;

    internal static void Configure(Func<string,CropNativeTiming?>? value)=>resolver=value;

    internal static CropNativeTiming? Resolve(string? speciesId)
    {
        if(string.IsNullOrWhiteSpace(speciesId)||resolver==null)return null;
        try
        {
            var timing=resolver(speciesId!);
            return timing==null?null:timing with
            {
                VanillaMatureDays=timing.VanillaMatureDays is >0?timing.VanillaMatureDays:null
            };
        }
        catch(Exception){return null;}
    }
}

/// <summary>
/// Alpha.5-D 官方作物性状纯展示规则；与 Host 采用的表型定义、周期上下限和百分比口径一致，
/// 不重新模拟遗传、不修改表型或材料。
/// </summary>
internal static class CropTraitRules
{
    internal static double? EffectValue(IReadOnlyList<PhenotypeEffect>? effects,string effectId)
    {
        if(effects==null)return null;
        PhenotypeEffect? match=null;
        foreach(var effect in effects)
        {
            if(effect==null||!string.Equals(effect.EffectId,effectId,StringComparison.Ordinal))continue;
            if(match!=null)return null;
            match=effect;
        }
        if(match==null||match.Blocked)return null;
        return match.NumericValue is double value&&double.IsFinite(value)?value:null;
    }

    internal static double? RegrowthSpeed(IReadOnlyList<PhenotypeEffect>? effects)
    {
        double? value=EffectValue(effects,BaseOfficialContent.RegrowthSpeedEffectId);
        return value is >0?value:null;
    }

    internal static bool ContinuousHarvestActive(IReadOnlyList<PhenotypeEffect>? effects)
    {
        double? value=EffectValue(effects,BaseOfficialContent.ContinuousHarvestEffectId);
        return value is >=1d;
    }

    internal static double BirdResistanceValue(IReadOnlyList<PhenotypeEffect>? effects)
    {
        double? value=EffectValue(effects,BaseOfficialContent.BirdResistanceEffectId);
        return value is double raw&&raw>=0d&&raw<=1d?raw:0d;
    }

    internal static int? ContinuousHarvestRegrowthDays(int vanillaMatureDays,double? regrowthSpeed)
    {
        if(vanillaMatureDays<=0)return null;
        long lower=Math.Max(2,(3L*vanillaMatureDays+3)/4);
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

    internal static int NativeRegrowthDays(int vanillaRegrowDays,double? regrowthSpeed)
    {
        if(vanillaRegrowDays<=0)return vanillaRegrowDays;
        if(regrowthSpeed is not double speed||!double.IsFinite(speed)||speed<=0)
            return vanillaRegrowDays;
        double requested=vanillaRegrowDays/speed;
        if(!double.IsFinite(requested)||requested>int.MaxValue)return vanillaRegrowDays;
        return Math.Max(1,(int)Math.Round(requested,MidpointRounding.AwayFromZero));
    }

    internal static int? EffectiveRegrowthDays(CropNativeTiming? timing,bool continuousHarvestActive,
        double? regrowthSpeed,out string? unavailableReason)
    {
        unavailableReason=null;
        if(timing==null)
        {
            unavailableReason="missing-crop-timing";
            return null;
        }
        if(timing.HasNativeRegrowth)
            return NativeRegrowthDays(timing.VanillaRegrowDays,regrowthSpeed);
        if(!continuousHarvestActive)return null;
        if(timing.VanillaMatureDays is not int mature||mature<=0)
        {
            unavailableReason="unreliable-mature-days";
            return null;
        }
        int? days=ContinuousHarvestRegrowthDays(mature,regrowthSpeed);
        if(days==null)unavailableReason="unreliable-regrowth-period";
        return days;
    }

    internal static string PercentText(double value)=>
        Math.Round(Math.Clamp(value,0d,1d)*100d,0,MidpointRounding.AwayFromZero)
            .ToString("0",System.Globalization.CultureInfo.InvariantCulture)+"%";
}
