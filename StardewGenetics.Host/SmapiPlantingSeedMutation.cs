using System.Globalization;
using StardewModdingAPI;
using StardewValley;
using StardewValley.TerrainFeatures;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>种植事务中对预检种子槽执行一次精确扣减或恢复。</summary>
internal static class SmapiPlantingSeedMutation
{
    internal static bool TryConsume(SmapiPlantingSlotProof proof,string saveId,
        Func<string,TrackedMaterial?> current,Crop expectedCrop)
    {
        if(!TryValidate(proof,expectedCrop,out int index,out var seed))return false;
        var binding=SmapiMaterialBinding.Resolve(seed,saveId,current,
            proof.Evidence.SpeciesId,GeneticMaterialKind.Individual);
        if(binding.Status!=MaterialBindingStatus.Resolved||
            binding.Material?.State!="core.active"||
            binding.Material.Quantity!=proof.Evidence.SeedQuantity||
            !string.Equals(seed.Stack.ToString(CultureInfo.InvariantCulture),
                proof.Evidence.SeedQuantity.ToString(CultureInfo.InvariantCulture),StringComparison.Ordinal))
            return false;

        if(proof.Evidence.SeedQuantity==1)
            proof.Player.Items[index]=null;
        else
            seed.Stack--;

        return proof.Evidence.SeedQuantity==1
            ?proof.Player.Items[index]==null&&seed.Stack==1&&
                SmapiItemFingerprint.Compute(seed)==proof.Evidence.SeedFingerprint
            :ReferenceEquals(proof.Player.Items[index],seed)&&
                seed.Stack==proof.Evidence.SeedQuantity-1&&
                SmapiItemFingerprint.Compute(seed)==proof.Evidence.SeedFingerprint;
    }

    internal static bool TryRestore(SmapiPlantingSlotProof proof,Crop expectedCrop)
    {
        if(!TryValidateLocationAndCrop(proof,expectedCrop)||
            !int.TryParse(proof.SeedAddress.SlotId,NumberStyles.None,
                CultureInfo.InvariantCulture,out int index)||
            index<0||index>=proof.Player.Items.Count||
            SmapiItemFingerprint.Compute(proof.Seed)!=proof.Evidence.SeedFingerprint)
            return false;

        var actual=proof.Player.Items[index];
        int original=proof.Evidence.SeedQuantity;
        if(original==1)
        {
            if(ReferenceEquals(actual,proof.Seed)&&proof.Seed.Stack==1)return true;
            if(actual!=null||proof.Seed.Stack!=1)return false;
            proof.Player.Items[index]=proof.Seed;
            return ReferenceEquals(proof.Player.Items[index],proof.Seed)&&proof.Seed.Stack==1;
        }

        if(!ReferenceEquals(actual,proof.Seed))return false;
        if(proof.Seed.Stack==original)return true;
        if(proof.Seed.Stack!=original-1)return false;
        proof.Seed.Stack=original;
        return proof.Seed.Stack==original&&
            ReferenceEquals(proof.Player.Items[index],proof.Seed)&&
            SmapiItemFingerprint.Compute(proof.Seed)==proof.Evidence.SeedFingerprint;
    }

    private static bool TryValidate(SmapiPlantingSlotProof proof,Crop expectedCrop,
        out int index,out StardewValley.Object seed)
    {
        index=-1;seed=null!;
        if(!TryValidateLocationAndCrop(proof,expectedCrop)||
            !SmapiPlantingSlotPreparation.TryGetPlayerSeed(
                proof.Player,proof.SeedAddress,out seed)||
            !ReferenceEquals(seed,proof.Seed)||
            seed.Stack!=proof.Evidence.SeedQuantity||
            SmapiItemFingerprint.Compute(seed)!=proof.Evidence.SeedFingerprint||
            !int.TryParse(proof.SeedAddress.SlotId,NumberStyles.None,
                CultureInfo.InvariantCulture,out index))
            return false;
        return true;
    }

    private static bool TryValidateLocationAndCrop(SmapiPlantingSlotProof proof,Crop expectedCrop)
        =>proof!=null&&expectedCrop!=null&&Context.IsMainPlayer&&
            ReferenceEquals(Game1.player,proof.Player)&&
            ReferenceEquals(proof.Player.currentLocation,proof.Location)&&
            ReferenceEquals(Game1.currentLocation,proof.Location)&&
            proof.Location.terrainFeatures.TryGetValue(proof.Tile,out var feature)&&
            ReferenceEquals(feature,proof.Dirt)&&
            feature is HoeDirt dirt&&ReferenceEquals(dirt.crop,expectedCrop);
}
