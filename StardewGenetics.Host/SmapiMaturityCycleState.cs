using System.Text.Json;

namespace StardewGenetics.Host;

/// <summary>保存同一遗传植株最后完成的成熟周期，支持再生作物跨存档重载递增。</summary>
internal sealed record SmapiMaturityCycleState(int Version,string SaveId,string MaterialId,long Cycle);

internal static class SmapiMaturityCycleStateCodec
{
    internal const string Key="StardewGenetics.Host/maturity-cycle";

    internal static bool TryGetNext(string? raw,string saveId,string materialId,out long cycle)
    {
        cycle=0;
        if(string.IsNullOrEmpty(raw))return true;
        try
        {
            var state=JsonSerializer.Deserialize<SmapiMaturityCycleState>(raw);
            if(state==null||state.Version!=1||state.SaveId!=saveId||
                state.MaterialId!=materialId||state.Cycle<0||state.Cycle==long.MaxValue)
                return false;
            cycle=state.Cycle+1;
            return true;
        }
        catch(JsonException){return false;}
    }

    internal static bool TryReadCurrent(string? raw,string saveId,string materialId,out long cycle)
    {
        cycle=0;
        if(string.IsNullOrEmpty(raw))return false;
        try
        {
            var state=JsonSerializer.Deserialize<SmapiMaturityCycleState>(raw);
            if(state==null||state.Version!=1||state.SaveId!=saveId||
                state.MaterialId!=materialId||state.Cycle<0)return false;
            cycle=state.Cycle;
            return true;
        }
        catch(JsonException){return false;}
    }

    internal static string Encode(string saveId,string materialId,long cycle)
    {
        if(string.IsNullOrWhiteSpace(saveId)||string.IsNullOrWhiteSpace(materialId)||cycle<0)
            throw new ArgumentException("Invalid maturity cycle identity.");
        return JsonSerializer.Serialize(new SmapiMaturityCycleState(1,saveId,materialId,cycle));
    }

    internal static bool IsCurrent(string? raw,string saveId,string materialId,long cycle)
    {
        try
        {
            var state=JsonSerializer.Deserialize<SmapiMaturityCycleState>(raw??string.Empty);
            return state is {Version:1}&&state.SaveId==saveId&&
                state.MaterialId==materialId&&state.Cycle==cycle;
        }
        catch(JsonException){return false;}
    }
}
