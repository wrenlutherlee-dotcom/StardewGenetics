using System.Globalization;
using StardewModdingAPI;
using StardewValley;
using StardewValley.TerrainFeatures;

namespace StardewGenetics.Host;

/// <summary>已执行原版种植的一次尝试；仅允许补偿本次创建的同一株作物。</summary>
internal sealed class SmapiVanillaPlantingAttempt
{
    private readonly SmapiPlantingSlotProof proof;
    private readonly Crop? createdCrop;
    private readonly int originalDirtState;
    private readonly string? originalFertilizer;
    private readonly int originalPaddyWaterCache;
    private readonly uint originalSeedsSown;
    private readonly IReadOnlyDictionary<string,string>? originalCropModData;
    private static readonly IReadOnlyDictionary<string,string> EmptyModData =
        new System.Collections.ObjectModel.ReadOnlyDictionary<string,string>(
            new Dictionary<string,string>(StringComparer.Ordinal));

    internal Crop Crop => createdCrop
        ?? throw new InvalidOperationException("Vanilla planting did not produce a crop.");
    internal IReadOnlyDictionary<string,string> OriginalCropModData =>
        originalCropModData ?? EmptyModData;

    internal SmapiVanillaPlantingAttempt(SmapiPlantingSlotProof proof, Crop? createdCrop,
        int originalDirtState, string? originalFertilizer, int originalPaddyWaterCache,
        uint originalSeedsSown)
    {
        this.proof=proof;
        this.createdCrop=createdCrop;
        this.originalDirtState=originalDirtState;
        this.originalFertilizer=originalFertilizer;
        this.originalPaddyWaterCache=originalPaddyWaterCache;
        this.originalSeedsSown=originalSeedsSown;
        originalCropModData=createdCrop==null?null:SmapiCropMaterialBinding.ReadModData(createdCrop);
    }

    /// <summary>确认原实体未被替换后，恢复原版种植产生的可逆状态。</summary>
    internal bool TryRollback()
    {
        if (!Context.IsMainPlayer ||
            !ReferenceEquals(Game1.player,proof.Player) ||
            !ReferenceEquals(proof.Player.currentLocation,proof.Location) ||
            !HostPlantSite.Matches(proof.Location,proof.Tile,proof.Dirt,proof.IsPot) ||
            !ReferenceEquals(proof.Dirt.crop,createdCrop) ||
            !int.TryParse(proof.SeedAddress.SlotId,NumberStyles.None,
                CultureInfo.InvariantCulture,out int index) ||
            index<0 || index>=proof.Player.Items.Count ||
            !ReferenceEquals(proof.Player.Items[index],proof.Seed) ||
            proof.Seed.Stack!=proof.Evidence.SeedQuantity)
            return false;

        try
        {
            // 不覆盖创建后由其他模组写入的 ModData；只有仍等于创建时快照才移除 Crop。
            if(createdCrop!=null&&!HostCropBindingGuard.MatchesOriginal(
                originalCropModData!,SmapiCropMaterialBinding.ReadModData(createdCrop)))
                return false;

            proof.Dirt.crop=null;
            proof.Dirt.state.Value=originalDirtState;
            proof.Dirt.fertilizer.Value=originalFertilizer;
            proof.Dirt.nearWaterForPaddy.Value=originalPaddyWaterCache;
            Game1.stats.SeedsSown=originalSeedsSown;
            proof.Dirt.updateNeighbors();

            return proof.Dirt.crop==null &&
                proof.Dirt.state.Value==originalDirtState &&
                proof.Dirt.fertilizer.Value==originalFertilizer &&
                proof.Dirt.nearWaterForPaddy.Value==originalPaddyWaterCache &&
                Game1.stats.SeedsSown==originalSeedsSown;
        }
        catch { return false; }
    }
}

/// <summary>调用原版 HoeDirt.plant；不扣除种子，也不写入遗传身份。</summary>
internal static class SmapiVanillaPlantingAdapter
{
    /// <summary>重新验证预检证据后调用原版种植方法，并返回真实 Crop 引用及补偿句柄。</summary>
    internal static HostPlantingMutationStatus TryPlant(
        SmapiPlantingSlotProof proof,string saveId,
        StardewGenetics.Core.Integration.SpeciesBindings bindings,
        Func<string,StardewGenetics.Core.History.TrackedMaterial?> find,
        out SmapiVanillaPlantingAttempt? attempt)
    {
        attempt=null;
        if (proof==null ||
            !ReferenceEquals(proof.Player.currentLocation,proof.Location) ||
            !SmapiPlantingSlotPreparation.Revalidate(proof,saveId,bindings,find))
            return HostPlantingMutationStatus.Rejected;

        int dirtState=proof.Dirt.state.Value;
        string? fertilizer=proof.Dirt.fertilizer.Value;
        int paddyCache=proof.Dirt.nearWaterForPaddy.Value;
        uint seedsSown=Game1.stats.SeedsSown;

        try
        {
            // plant 内部会调用 Crop.ResolveSeedId 并执行地图、作物及季节检查。
            string seedObjectId=proof.Seed.ItemId;
            using var authorization=proof.AllowSeasonExtension
                ?SmapiPlantingInputHook.AuthorizePlanting(proof.Dirt,seedObjectId,proof.Player,true)
                :SmapiPlantingInputHook.AuthorizePlanting(proof.Dirt,seedObjectId,proof.Player);
            bool planted=proof.Dirt.plant(seedObjectId,proof.Player,isFertilizer:false);
            Crop? crop=proof.Dirt.crop;

            if (!planted || crop==null)
            {
                var failed=new SmapiVanillaPlantingAttempt(
                    proof,crop,dirtState,fertilizer,paddyCache,seedsSown);
                bool changed=crop!=null || proof.Dirt.state.Value!=dirtState ||
                    proof.Dirt.fertilizer.Value!=fertilizer ||
                    proof.Dirt.nearWaterForPaddy.Value!=paddyCache ||
                    Game1.stats.SeedsSown!=seedsSown;
                if (changed && !failed.TryRollback())
                    return HostPlantingMutationStatus.RecoveryRequired;
                return HostPlantingMutationStatus.Rejected;
            }

            attempt=new SmapiVanillaPlantingAttempt(
                proof,crop,dirtState,fertilizer,paddyCache,seedsSown);
            return HostPlantingMutationStatus.Applied;
        }
        catch
        {
            Crop? crop=proof.Dirt.crop;
            bool changed=crop!=null || proof.Dirt.state.Value!=dirtState ||
                proof.Dirt.fertilizer.Value!=fertilizer ||
                proof.Dirt.nearWaterForPaddy.Value!=paddyCache ||
                Game1.stats.SeedsSown!=seedsSown;
            if (!changed) return HostPlantingMutationStatus.Rejected;
            var failed=new SmapiVanillaPlantingAttempt(
                proof,crop,dirtState,fertilizer,paddyCache,seedsSown);
            return failed.TryRollback()
                ? HostPlantingMutationStatus.Rejected
                : HostPlantingMutationStatus.RecoveryRequired;
        }
    }
}
