using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.TerrainFeatures;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

internal enum SmapiCropBindingStatus { Applied, Rejected, RecoveryRequired }

/// <summary>一次田间植株身份写入；回滚只撤销本次写入的精确 ModData 键。</summary>
internal sealed class SmapiCropBindingAttempt
{
    private readonly GameLocation location;
    private readonly Vector2 tile;
    private readonly Crop crop;
    private readonly string seedId;
    private readonly IReadOnlyDictionary<string,string> originalModData;
    private readonly string encoded;
    private readonly bool allowLoadedLocation;

    internal SmapiCropBindingAttempt(GameLocation location,Vector2 tile,Crop crop,string seedId,
        IReadOnlyDictionary<string,string> originalModData,string encoded,bool allowLoadedLocation=false)
    {
        this.location=location;this.tile=tile;this.crop=crop;this.seedId=seedId;
        this.originalModData=originalModData;this.encoded=encoded;this.allowLoadedLocation=allowLoadedLocation;
    }

    internal bool TryRollback()
    {
        if(!Context.IsMainPlayer||(!allowLoadedLocation&&!ReferenceEquals(Game1.currentLocation,location))||
            !HostPlantSite.IsLoaded(location)||crop==null||crop.Dirt==null||
            !HostPlantSite.Matches(location,tile,crop.Dirt,
                HostPlantSite.IsPotDirt(location,tile,crop.Dirt))||
            !ReferenceEquals(crop.Dirt.crop,crop)||
            crop.netSeedIndex.Value!=seedId)return false;
        var current=SmapiCropMaterialBinding.ReadModData(crop);
        if(!HostCropBindingGuard.MatchesNewBinding(originalModData,current,
            SmapiMaterialBinding.Key,encoded))return false;
        try
        {
            crop.modData.Remove(SmapiMaterialBinding.Key);
            return HostCropBindingGuard.MatchesOriginal(originalModData,
                SmapiCropMaterialBinding.ReadModData(crop));
        }
        catch{return false;}
    }
}

/// <summary>将候选 Core 个体身份写入刚创建的原版 Crop；不提交 Core 状态。</summary>
internal static class SmapiCropMaterialBinding
{
    internal static IReadOnlyDictionary<string,string> ReadModData(Crop crop)
        =>new System.Collections.ObjectModel.ReadOnlyDictionary<string,string>(
            crop.modData.Pairs.ToDictionary(pair=>pair.Key,pair=>pair.Value,StringComparer.Ordinal));

    /// <summary>只绑定当前地块中的同一株作物，且只接受候选核心中的活跃单体材料。</summary>
    internal static SmapiCropBindingStatus TryBind(GameLocation location,Vector2 tile,Crop crop,
        string expectedSeedId,string saveId,string materialId,string speciesId,
        IReadOnlyDictionary<string,string> expectedModData,SpeciesBindings bindings,
        Func<string,TrackedMaterial?> candidate,out SmapiCropBindingAttempt? attempt,bool allowLoadedLocation=false)
    {
        attempt=null;
        if(!Context.IsMainPlayer||location==null||crop==null||expectedModData==null||
            (!allowLoadedLocation&&!ReferenceEquals(Game1.currentLocation,location))||
            !HostPlantSite.IsLoaded(location)||crop.Dirt==null||
            !HostPlantSite.Matches(location,tile,crop.Dirt,HostPlantSite.IsPotDirt(location,tile,crop.Dirt))||
            !ReferenceEquals(crop.Dirt.crop,crop)||
            crop.netSeedIndex.Value!=expectedSeedId)return SmapiCropBindingStatus.Rejected;
        var mapping=bindings.Find("stardew",expectedSeedId,MaterialRoles.Plant);
        if(mapping==null||mapping.CarrierDefinitionId!=null||mapping.SpeciesId!=speciesId||
            !HostCropBindingGuard.MatchesOriginal(expectedModData,ReadModData(crop))||
            !HostCropBindingGuard.TryPrepareNewBinding(
                expectedModData.TryGetValue(SmapiMaterialBinding.Key,out var raw)?raw:null,
                saveId,materialId,speciesId,candidate,out var encoded))
            return SmapiCropBindingStatus.Rejected;
        try
        {
            crop.modData[SmapiMaterialBinding.Key]=encoded;
            var expectedAfter=HostCropBindingGuard.AddBinding(
                expectedModData,SmapiMaterialBinding.Key,encoded);
            if(!ReferenceEquals(crop.Dirt?.crop,crop)||
                !HostCropBindingGuard.MatchesOriginal(expectedAfter,ReadModData(crop)))
            {
                if(HostCropBindingGuard.MatchesNewBinding(expectedModData,ReadModData(crop),
                    SmapiMaterialBinding.Key,encoded))
                {
                    crop.modData.Remove(SmapiMaterialBinding.Key);
                    return HostCropBindingGuard.MatchesOriginal(expectedModData,ReadModData(crop))
                        ?SmapiCropBindingStatus.Rejected:SmapiCropBindingStatus.RecoveryRequired;
                }
                return SmapiCropBindingStatus.RecoveryRequired;
            }
            attempt=new SmapiCropBindingAttempt(location,tile,crop,expectedSeedId,
                expectedModData,encoded,allowLoadedLocation);
            return SmapiCropBindingStatus.Applied;
        }
        catch
        {
            var current=ReadModData(crop);
            if(HostCropBindingGuard.MatchesNewBinding(expectedModData,current,
                SmapiMaterialBinding.Key,encoded))
            {
                try
                {
                    crop.modData.Remove(SmapiMaterialBinding.Key);
                    return HostCropBindingGuard.MatchesOriginal(expectedModData,ReadModData(crop))
                        ?SmapiCropBindingStatus.Rejected:SmapiCropBindingStatus.RecoveryRequired;
                }
                catch{}
            }
            return HostCropBindingGuard.MatchesOriginal(expectedModData,current)
                ?SmapiCropBindingStatus.Rejected:SmapiCropBindingStatus.RecoveryRequired;
        }
    }
}
