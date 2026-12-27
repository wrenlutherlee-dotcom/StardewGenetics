using System.Text.Json;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Expression;

namespace StardewGenetics.Host;

/// <summary>一个已注册策略与本次表型读取的原始抗性值。</summary>
internal sealed record HostCropEnvironmentReading(
    HostCropEnvironmentPolicyDefinition Policy,
    HostCropToleranceValues Values);

/// <summary>只存在于单个作物 modData 中的最小连续缺水状态；不进入 Core 存档格式。</summary>
internal sealed record HostCropDroughtState(
    string SaveId,
    string MaterialId,
    long LastDay,
    int ConsecutiveDryDays);

/// <summary>一次每日作物更新的耐旱判定及下一状态；NextState=null 表示应移除状态记录。</summary>
internal sealed record HostCropDroughtAdvance(
    bool AllowGrowth,
    HostCropDroughtState? NextState,
    int ProtectionDays);

/// <summary>作物抗逆表型读取与每日耐旱状态推进；不接触游戏对象或持久化系统。</summary>
internal static class HostCropEnvironment
{
    internal const int MaximumConsecutiveDryDays=1_000_000;
    internal const string StateKey="StardewGenetics.Host/drought";

    /// <summary>
    /// 通过既有 Core 表型服务读取一次个体表型，再按已注册策略提取三个原始抗性值；
    /// 缺失、阻断或非法效果保持 null，绝不以默认抗性替代。
    /// </summary>
    internal static IReadOnlyList<HostCropEnvironmentReading> ReadValues(PhenotypeService? phenotypes,
        GeneticRecord? record,IReadOnlyList<HostCropEnvironmentPolicyDefinition>? policies)
    {
        if(phenotypes==null||record?.Material==null||record.Material.Kind!=GeneticMaterialKind.Individual||
            policies==null||policies.Count==0)return Array.Empty<HostCropEnvironmentReading>();
        IReadOnlyList<PhenotypeEffect> effects;
        try{effects=phenotypes.Evaluate(record);}
        catch(Exception){return Array.Empty<HostCropEnvironmentReading>();}
        var readings=new List<HostCropEnvironmentReading>(policies.Count);
        foreach(var policy in policies)
        {
            if(!HostCropEnvironmentRules.IsValidPolicy(policy))continue;
            readings.Add(new(policy,new(
                Read(effects,policy.ColdEffectId),
                Read(effects,policy.HeatEffectId),
                Read(effects,policy.DroughtEffectId))));
        }
        return readings.AsReadOnly();
    }

    /// <summary>在全部已注册策略中判断目标季节是否允许继续生长/存活或播种。</summary>
    internal static bool AllowsSeason(IReadOnlyList<HostCropEnvironmentReading> readings,
        IReadOnlyList<HostCropSeason>? nativeSeasons,HostCropSeason target,bool forPlanting,bool ignoreSeasons)
    {
        if(ignoreSeasons)return true;
        HostCropSeasonMask native=HostCropEnvironmentRules.NativeMask(nativeSeasons);
        if(native==HostCropSeasonMask.None)return false;
        if((native&HostCropEnvironmentRules.MaskFor(target))!=HostCropSeasonMask.None)return true;
        foreach(var reading in readings)
            if(HostCropEnvironmentRules.AllowsSeason(reading.Policy,nativeSeasons,target,reading.Values,
                forPlanting,false))return true;
        return false;
    }

    /// <summary>在所有已注册策略中取最大的耐旱保护天数；异常或缺失值返回 0。</summary>
    internal static int DroughtProtectionDays(IReadOnlyList<HostCropEnvironmentReading> readings)
    {
        int days=0;
        foreach(var reading in readings)
        {
            int current=HostCropEnvironmentRules.DroughtProtectionDays(reading.Policy,reading.Values);
            if(current>days)days=current;
        }
        return days;
    }

    /// <summary>
    /// 推进一个游戏日的连续缺水状态：正常供水或无需浇水时移除记录；
    /// 同一游戏日重复进入沿用已记录天数，不重复消耗保护；超过保护天数后保持原版不生长。
    /// </summary>
    internal static HostCropDroughtAdvance AdvanceDrought(HostCropDroughtState? previous,bool previousInvalid,
        string saveId,string materialId,long today,bool needsWatering,bool watered,int protectionDays)
    {
        if(string.IsNullOrWhiteSpace(saveId)||string.IsNullOrWhiteSpace(materialId)||today<0)
            return new(false,null,0);
        bool identityMatches=previous!=null&&
            string.Equals(previous.SaveId,saveId,StringComparison.Ordinal)&&
            string.Equals(previous.MaterialId,materialId,StringComparison.Ordinal);
        if(!identityMatches)previousInvalid|=previous!=null;
        if(!needsWatering||watered)
            return new(true,null,Math.Max(0,protectionDays));
        if(protectionDays<=0)return new(false,null,0);
        bool clockAnomaly=previous!=null&&previous.LastDay>today;
        if(previousInvalid||clockAnomaly)
            return new(false,new(saveId,materialId,today,1),protectionDays);
        int dryDays;
        if(previous!=null&&previous.LastDay==today)
            dryDays=Math.Clamp(previous.ConsecutiveDryDays,1,MaximumConsecutiveDryDays);
        else if(previous!=null&&previous.LastDay<today)
            dryDays=Math.Min(MaximumConsecutiveDryDays,previous.ConsecutiveDryDays+1);
        else
            dryDays=1;
        return new(dryDays<=protectionDays,new(saveId,materialId,today,dryDays),protectionDays);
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

/// <summary>作物 modData 干旱状态的严格编解码；旧记录缺失时安全返回空，不追溯旧历史。</summary>
internal static class HostCropDroughtStateCodec
{
    private const int Version=1;
    private const int MaximumPayloadLength=4096;
    private static readonly JsonSerializerOptions Options=new()
    {
        PropertyNameCaseInsensitive=false,
        WriteIndented=false
    };

    private sealed class Payload
    {
        public int Version {get;set;}
        public string? SaveId {get;set;}
        public string? MaterialId {get;set;}
        public long LastDay {get;set;}
        public int ConsecutiveDryDays {get;set;}
    }

    internal static string Encode(HostCropDroughtState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if(!Valid(state))throw new InvalidOperationException("Invalid crop drought state.");
        return JsonSerializer.Serialize(new Payload
        {
            Version=Version,
            SaveId=state.SaveId,
            MaterialId=state.MaterialId,
            LastDay=state.LastDay,
            ConsecutiveDryDays=state.ConsecutiveDryDays
        },Options);
    }

    internal static bool TryDecode(string? raw,string? expectedSaveId,string? expectedMaterialId,
        out HostCropDroughtState? state)
    {
        state=null;
        if(string.IsNullOrWhiteSpace(raw)||raw.Length>MaximumPayloadLength||
            string.IsNullOrWhiteSpace(expectedSaveId)||string.IsNullOrWhiteSpace(expectedMaterialId))
            return false;
        Payload? payload;
        try{payload=JsonSerializer.Deserialize<Payload>(raw,Options);}
        catch(JsonException){return false;}
        catch(NotSupportedException){return false;}
        catch(ArgumentException){return false;}
        if(payload==null||payload.Version!=Version||payload.SaveId!=expectedSaveId||
            payload.MaterialId!=expectedMaterialId)return false;
        var candidate=new HostCropDroughtState(payload.SaveId,payload.MaterialId,payload.LastDay,
            payload.ConsecutiveDryDays);
        if(!Valid(candidate))return false;
        state=candidate;
        return true;
    }

    private static bool Valid(HostCropDroughtState? state)=>
        state!=null&&!string.IsNullOrWhiteSpace(state.SaveId)&&state.SaveId.Length<=512&&
        !string.IsNullOrWhiteSpace(state.MaterialId)&&state.MaterialId.Length<=512&&
        state.LastDay>=0&&state.ConsecutiveDryDays>=1&&
        state.ConsecutiveDryDays<=HostCropEnvironment.MaximumConsecutiveDryDays;
}
