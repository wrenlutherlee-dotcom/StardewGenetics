using System.Text.Json;

namespace StardewGenetics.Host;

/// <summary>作物成熟事件的持久幂等标记；Pending 时间戳用于跨重载稳定重试。</summary>
internal sealed record HostMaturityCycleMarker(
    int Version,string SaveId,string MaterialId,long Cycle,long PendingTick,bool Completed)
{
    internal static bool TryBegin(string? raw,string saveId,string materialId,long observedTick,
        out HostMaturityCycleMarker? marker,out bool alreadyCompleted)
    {
        marker=null;
        alreadyCompleted=false;
        if(string.IsNullOrWhiteSpace(saveId)||string.IsNullOrWhiteSpace(materialId)||observedTick<0)
            return false;

        if(raw==null)
        {
            marker=new(1,saveId,materialId,0,observedTick,false);
            return true;
        }

        try
        {
            var parsed=JsonSerializer.Deserialize<HostMaturityCycleMarker>(raw);
            if(parsed==null||parsed.Version!=1||parsed.SaveId!=saveId||
                parsed.MaterialId!=materialId||parsed.Cycle<0||parsed.PendingTick<0)
                return false;
            marker=parsed;
            alreadyCompleted=parsed.Completed;
            return true;
        }
        catch(JsonException)
        {
            return false;
        }
    }

    internal string Encode()=>JsonSerializer.Serialize(this);

    internal HostMaturityCycleMarker Complete()
        =>this with {Completed=true};
}
