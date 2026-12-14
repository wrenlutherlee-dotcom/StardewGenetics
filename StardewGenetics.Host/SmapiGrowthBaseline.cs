using StardewValley;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>仅在宿主确认原版速度计算刚结束时读取非遗传基准。</summary>
internal static class SmapiGrowthBaseline
{
    internal static IReadOnlyList<int>? Capture(Crop crop)
    {
        if(crop.dead.Value||crop.fullyGrown.Value||crop.currentPhase.Value!=0||
            crop.dayOfCurrentPhase.Value!=0||crop.GetData()?.DaysInPhase is not { } original||
            original.Count==0||crop.phaseDays.Count!=original.Count+1)return null;
        var phases=crop.phaseDays.Take(original.Count).ToArray();
        return phases.Any(x=>x<0)?null:Array.AsReadOnly(phases);
    }
    internal static IReadOnlyList<int>? Project(IReadOnlyList<int> baseline,double speedMultiplier)=>
        GrowthPhaseProjection.Calculate(baseline,speedMultiplier);
}
