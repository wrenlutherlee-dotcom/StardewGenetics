using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.TerrainFeatures;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Reproduction;

namespace StardewGenetics.Host;

/// <summary>只读采集同地图九格内的成熟遗传植株；生殖资格由 Core 判断。</summary>
internal static class SmapiPollinationCandidates
{
    internal static IReadOnlyList<PollenCandidate> Collect(GameLocation location,Vector2 center,
        string saveId,SpeciesBindings bindings,Func<string,TrackedMaterial?> find)
    {
        if(!Context.IsMainPlayer||location==null||bindings==null||find==null||
            string.IsNullOrWhiteSpace(saveId)||
            !Game1.locations.Append(Game1.currentLocation).Any(x=>ReferenceEquals(x,location)))
            return Array.Empty<PollenCandidate>();
        var candidates=new List<PollenCandidate>();
        var seen=new HashSet<string>(StringComparer.Ordinal);
        for(int y=-1;y<=1;y++)
        for(int x=-1;x<=1;x++)
        {
            var tile=center+new Vector2(x,y);
            foreach(var pot in new[]{false,true})
            {
                if(!HostPlantSite.TryGetCrop(location,(int)tile.X,(int)tile.Y,pot,
                    out _,out var crop)||crop==null||
                    crop.tilePosition!=tile||!SmapiMaturityHook.IsMature(crop)||
                    !crop.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw))
                    continue;
                var resolved=PlantBinding.Resolve(raw,saveId,"stardew",crop.netSeedIndex.Value,bindings,find);
                var material=resolved.Binding?.Material;
                if(resolved.Status!=PlantBindingStatus.Resolved||material==null||
                    material.State!="core.active"||material.Quantity!=1||
                    string.IsNullOrWhiteSpace(material.Record.MaterialId))
                    continue;
                if(!seen.Add(material.Record.MaterialId))
                    return Array.Empty<PollenCandidate>();
                candidates.Add(new PollenCandidate(
                    new ReproductionParent(material.Record.MaterialId,material.Record),1.0));
            }
        }
        return Array.AsReadOnly(candidates.OrderBy(x=>x.Donor.IndividualId,StringComparer.Ordinal).ToArray());
    }
}
