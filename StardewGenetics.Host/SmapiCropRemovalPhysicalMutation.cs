using HarmonyLib;
using StardewModdingAPI;
using StardewValley;
using StardewValley.TerrainFeatures;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>一次原版 Crop 移除及其精确补偿句柄。</summary>
internal sealed class SmapiCropRemovalAttempt
{
    private readonly SmapiPlantRemovalProof proof;
    private readonly int originalPaddyWater;
    private bool removed;

    internal SmapiCropRemovalAttempt(SmapiPlantRemovalProof proof)
    {
        this.proof=proof;
        originalPaddyWater=proof.Dirt.nearWaterForPaddy.Value;
    }

    internal PlayerSlotWriteStatus TryRemove()
    {
        if(removed||!proof.IsCurrent())return PlayerSlotWriteStatus.Rejected;
        var destroy=AccessTools.Method(typeof(HoeDirt),"destroyCrop",new[]{typeof(bool)});
        if(destroy==null)return PlayerSlotWriteStatus.Rejected;
        try
        {
            using var authorization=SmapiPlantRemovalHook.Authorize(proof.Dirt,proof.Crop);
            destroy.Invoke(proof.Dirt,new object[]{proof.ShowAnimation});
            if(!ReferenceEquals(proof.Dirt.crop,null))
                throw new InvalidOperationException("Vanilla crop removal did not clear the exact Crop.");
            removed=true;
            return PlayerSlotWriteStatus.Applied;
        }
        catch
        {
            if(ReferenceEquals(proof.Dirt.crop,proof.Crop)&&
                proof.Dirt.nearWaterForPaddy.Value==originalPaddyWater)
                return PlayerSlotWriteStatus.Rejected;
            return TryRestore()?PlayerSlotWriteStatus.Rejected:PlayerSlotWriteStatus.RecoveryRequired;
        }
    }

    /// <summary>仅在原土壤仍为空且位置未变时恢复本次移除的同一 Crop。</summary>
    internal bool TryRestore()
    {
        if(!Context.IsMainPlayer||!ReferenceEquals(Game1.player,proof.Player)||
            !ReferenceEquals(Game1.currentLocation,proof.Location)||
            !HostPlantSite.Matches(proof.Location,proof.Tile,proof.Dirt,proof.IsPot)||
            (proof.Dirt.crop!=null&&!ReferenceEquals(proof.Dirt.crop,proof.Crop)))
            return false;
        try
        {
            if(proof.Dirt.crop==null)proof.Dirt.crop=proof.Crop;
            proof.Dirt.nearWaterForPaddy.Value=originalPaddyWater;
            proof.Dirt.updateNeighbors();
            bool restored=ReferenceEquals(proof.Dirt.crop,proof.Crop)&&
                proof.Dirt.nearWaterForPaddy.Value==originalPaddyWater;
            if(restored)removed=false;
            return restored;
        }
        catch{return false;}
    }
}

/// <summary>执行原版 HoeDirt.destroyCrop，并为失败事务恢复同一 Crop 引用。</summary>
internal static class SmapiCropRemovalPhysicalMutation
{
    internal static PlayerSlotWriteStatus Apply(SmapiPlantRemovalProof proof,
        GeneticInventoryPlan plan,Func<string,TrackedMaterial?> current,
        Func<string,TrackedMaterial?> candidate)
    {
        if(proof==null||plan==null||current==null||candidate==null||
            !proof.IsCurrent()||plan.AdapterId!=SmapiInventoryScanner.AdapterId||
            plan.Changes==null||plan.Changes.Count!=1)return PlayerSlotWriteStatus.Rejected;

        var address=proof.IsPot
            ?HostPlantSlotAddress.CreatePot(proof.Location.NameOrUniqueName,
                (int)proof.Tile.X,(int)proof.Tile.Y)
            :HostPlantSlotAddress.Create(proof.Location.NameOrUniqueName,
                (int)proof.Tile.X,(int)proof.Tile.Y);
        var change=plan.Changes[0];
        if(change.Address!=address||change.Before==null||change.After!=null||
            change.Before.MaterialId!=proof.MaterialId||change.Before.Quantity!=1)
            return PlayerSlotWriteStatus.Rejected;

        var before=current(proof.MaterialId);
        var after=candidate(proof.MaterialId);
        string expectedState=proof.Reason switch
        {
            PlantRemovalReason.Death=>"core.dead",
            PlantRemovalReason.Destruction=>"core.destroyed",
            _=>"core.unknown"
        };
        if(before==null||before.State!="core.active"||before.Quantity!=1||
            before.Record.Material.Kind!=GeneticMaterialKind.Individual||
            before.Record.Material.Identity.SpeciesId!=proof.SpeciesId||
            after==null||after.State!=expectedState||after.Quantity!=1||
            after.Record.MaterialId!=proof.MaterialId||
            after.Record.Material.Kind!=GeneticMaterialKind.Individual||
            after.Record.Material.Identity.SpeciesId!=proof.SpeciesId)
            return PlayerSlotWriteStatus.Rejected;

        var attempt=new SmapiCropRemovalAttempt(proof);
        return attempt.TryRemove();
    }
}
