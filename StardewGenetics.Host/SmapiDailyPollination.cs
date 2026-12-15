using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.TerrainFeatures;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Reproduction;

namespace StardewGenetics.Host;

/// <summary>在每日作物更新完成后统一采集成熟周期及授粉候选，避免逐格更新顺序影响候选范围。</summary>
internal static class SmapiDailyPollination
{
    internal sealed record Target(string MaterialId,long Cycle,IReadOnlyList<PollenCandidate> Candidates);

    internal static IReadOnlyList<Target> Collect(string saveId,SpeciesBindings bindings,
        Func<string,TrackedMaterial?> find)
    {
        if(!Context.IsMainPlayer||!Context.IsWorldReady||string.IsNullOrWhiteSpace(saveId))
            return Array.Empty<Target>();
        var targets=new List<Target>();
        var seen=new HashSet<string>(StringComparer.Ordinal);
        var duplicates=new HashSet<string>(StringComparer.Ordinal);
        foreach(var location in Game1.locations.Append(Game1.currentLocation).Distinct())
        {
            if(location==null)continue;
            foreach(var pair in location.terrainFeatures.Pairs)
            {
                if(pair.Value is not HoeDirt dirt||dirt.crop is not Crop crop||
                    crop.tilePosition!=pair.Key||!SmapiMaturityHook.IsMature(crop)||
                    !crop.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw)||
                    !crop.modData.TryGetValue(SmapiMaturityCycleStateCodec.Key,out var cycleRaw))
                    continue;
                var resolved=PlantBinding.Resolve(raw,saveId,"stardew",crop.netSeedIndex.Value,bindings,find);
                var material=resolved.Binding?.Material;
                var id=material?.Record.MaterialId;
                if(resolved.Status!=PlantBindingStatus.Resolved||material==null||
                    material.State!="core.active"||material.Quantity!=1||string.IsNullOrWhiteSpace(id)||
                    !SmapiMaturityCycleStateCodec.TryReadCurrent(cycleRaw,saveId,id,out var cycle))
                    continue;
                if(!seen.Add(id)){duplicates.Add(id);continue;}
                targets.Add(new Target(id,cycle,SmapiPollinationCandidates.Collect(location,pair.Key,saveId,bindings,find)));
            }
        }
        return Array.AsReadOnly(targets.Where(x=>!duplicates.Contains(x.MaterialId))
            .OrderBy(x=>x.MaterialId,StringComparer.Ordinal).ThenBy(x=>x.Cycle).ToArray());
    }
}
