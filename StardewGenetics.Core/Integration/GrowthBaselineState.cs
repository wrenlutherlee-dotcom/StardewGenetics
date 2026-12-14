using System.Text.Json;
namespace StardewGenetics.Core.Integration;

/// <summary>按存档及材料身份保存非遗传基准和最后一次确认应用的阶段。</summary>
public sealed record GrowthBaselineState(int Version,string SaveId,string MaterialId,
    IReadOnlyList<int> Baseline,IReadOnlyList<int> LastApplied);
public static class GrowthBaselineStateCodec
{
    public static bool Valid(GrowthBaselineState? state)=>state!=null&&state.Version==1&&
        !string.IsNullOrWhiteSpace(state.SaveId)&&!string.IsNullOrWhiteSpace(state.MaterialId)&&
        state.Baseline!=null&&state.LastApplied!=null&&state.Baseline.Count>0&&
        state.Baseline.Count==state.LastApplied.Count&&state.Baseline.All(x=>x>=0)&&
        state.LastApplied.All(x=>x>=0)&&state.Baseline.Zip(state.LastApplied).All(p=>(p.First==0)==(p.Second==0));
    public static string Encode(GrowthBaselineState state)=>Valid(state)?JsonSerializer.Serialize(state):
        throw new ArgumentException("Invalid growth baseline.");
    public static GrowthBaselineState? Decode(string raw,string saveId,string materialId)
    {
        try
        {
            var state=JsonSerializer.Deserialize<GrowthBaselineState>(raw);
            return Valid(state)&&state!.SaveId==saveId&&state.MaterialId==materialId?state:null;
        }
        catch(JsonException){return null;}
    }
    public static GrowthBaselineState? Prepare(GrowthBaselineState state,IReadOnlyList<int> observed,double multiplier)
    {
        if(!Valid(state)||observed==null||!observed.SequenceEqual(state.LastApplied))return null;
        var target=GrowthPhaseProjection.Calculate(state.Baseline,multiplier);
        return target==null?null:state with {Baseline=Array.AsReadOnly(state.Baseline.ToArray()),LastApplied=target};
    }
}
