using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Characters;
using StardewValley.GameData.Crops;
using StardewValley.TerrainFeatures;
using StardewValley.Tools;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>一次已验证的田间收获预检，绑定精确 Crop 与预留的空背包槽位。</summary>
internal sealed record SmapiHarvestSlotProof(
    HarvestSlotEvidence Evidence,
    Farmer Player,
    GameLocation Location,
    Vector2 Tile,
    HoeDirt Dirt,
    Crop Crop,
    int OutputSlot,
    int RegrowDays,
    bool Regrows,
    bool IsFlower,
    int OutputQuantity,
    int OutputQuality,
    int MaximumStackSize);

/// <summary>只读验证普通田间 Grab 收获入口；不生成产物、不修改 Crop 或背包。</summary>
internal static class SmapiHarvestSlotPreparation
{
    private static readonly HashSet<string> SpecialHarvestIds=new(StringComparer.Ordinal)
    {
        "262", // hay side-product
        "771", // mixed-seed side-product
        "421"  // coffee changes its harvest item ID during vanilla harvest
    };

    internal static SmapiHarvestSlotProof? Observe(Farmer player,GameLocation location,
        HoeDirt dirt,Crop crop,string saveId,SpeciesBindings bindings,
        Func<string,TrackedMaterial?> find,JunimoHarvester? junimoHarvester=null,
        bool isForcedScytheHarvest=false,int? reservedOutputSlot=null)
    {
        if(!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player)||
            !IsLoaded(location)||!ReferenceEquals(location,Game1.currentLocation)||
            !ReferenceEquals(player.currentLocation,location)||
            !ReferenceEquals(dirt.Location,location)||!ReferenceEquals(dirt.crop,crop)||
            !ReferenceEquals(crop.Dirt,dirt)||!ReferenceEquals(crop.currentLocation,location)||
            crop.tilePosition!=dirt.Tile||junimoHarvester!=null||isForcedScytheHarvest||
            player.CurrentTool is MeleeWeapon weapon&&weapon.isScythe()||
            crop.dead.Value||crop.forageCrop.Value||crop.isWildSeedCrop()||
            crop.IsErrorCrop()||crop.phaseDays.Count==0||
            crop.currentPhase.Value<crop.phaseDays.Count-1||
            (crop.fullyGrown.Value&&crop.dayOfCurrentPhase.Value>0)||
            crop.GetHarvestMethod()!=HarvestMethod.Grab)
            return null;

        string seedId=crop.netSeedIndex.Value;
        string harvestId=crop.indexOfHarvest.Value;
        if(string.IsNullOrWhiteSpace(seedId)||string.IsNullOrWhiteSpace(harvestId)||
            SpecialHarvestIds.Contains(harvestId))return null;

        string harvestObjectId="(O)"+harvestId;
        var plantMapping=bindings.Find("stardew",seedId,MaterialRoles.Plant);
        var harvestMapping=bindings.Find("stardew",harvestObjectId,MaterialRoles.Harvest);
        if(plantMapping==null||harvestMapping==null||
            plantMapping.CarrierDefinitionId!=null||harvestMapping.CarrierDefinitionId!=null||
            plantMapping.SpeciesId!=harvestMapping.SpeciesId)return null;

        if(!crop.modData.TryGetValue(SmapiMaterialBinding.Key,out var binding))
            return null;
        var resolved=PlantBinding.Resolve(binding,saveId,"stardew",seedId,
            bindings,find);
        if(resolved.Status!=PlantBindingStatus.Resolved||
            resolved.Binding?.Material?.State!="core.active"||
            resolved.Binding.Material.Record.Material.Kind!=GeneticMaterialKind.Individual||
            resolved.Binding.Material.Record.Material.Identity.SpeciesId!=plantMapping.SpeciesId)
            return null;

        string materialId=resolved.Binding.Material.Record.MaterialId!;
        if(!crop.modData.TryGetValue(SmapiMaturityCycleStateCodec.Key,out var maturityRaw)||
            !SmapiMaturityCycleStateCodec.TryReadCurrent(maturityRaw,saveId,materialId,out long cycle))
            return null;

        int tileX=(int)dirt.Tile.X,tileY=(int)dirt.Tile.Y;
        if(tileX<0||tileY<0||!location.terrainFeatures.TryGetValue(dirt.Tile,out var feature)||
            !ReferenceEquals(feature,dirt))return null;

        if(!SmapiVanillaHarvestCalculator.TryCalculate(crop,dirt,player,out var harvest)||
            harvest==null||harvest.Quantity!=1)return null;
        // 原版额外产物会被重新创建为普通品质；多产物需独立多槽事务，当前先保持关闭。

        int outputSlot=reservedOutputSlot??FindEmptyPlayerSlot(player);
        if(outputSlot<0||outputSlot>=player.Items.Count||player.Items[outputSlot]!=null)
            return null;

        var plantAddress=HostPlantSlotAddress.Create(location.NameOrUniqueName,tileX,tileY);
        string playerContainer="player:"+player.UniqueMultiplayerID.ToString(CultureInfo.InvariantCulture);
        var outputAddress=new InventoryAddress(SmapiInventoryScanner.AdapterId,playerContainer,
            outputSlot.ToString(CultureInfo.InvariantCulture));
        var inventory=SmapiJointInventoryScanner.Scan(player,saveId,0,bindings,find,out _);
        if(inventory.Snapshot==null||inventory.Issues.Count!=0||
            inventory.Snapshot.Slots.Any(slot=>slot.Address==outputAddress))
            return null;
        var plantSlot=inventory.Snapshot.Slots.SingleOrDefault(slot=>slot.Address==plantAddress);
        if(plantSlot==null||plantSlot.MaterialId!=materialId||plantSlot.Quantity!=1)
            return null;
        int regrowDays=crop.GetData()?.RegrowDays??-1;
        bool regrows=regrowDays>0;
        string fingerprint=Fingerprint(location,dirt,crop,regrowDays,player,harvest);
        var evidence=new HarvestSlotEvidence(
            plantAddress,outputAddress,saveId,materialId,plantMapping.SpeciesId,
            seedId,harvestObjectId,binding,fingerprint,cycle,outputSlot,
            IsMainPlayer:true,IsLoadedLocation:true,IsCurrentLocation:true,
            IsHoeDirt:true,IsExactCrop:true,IsMature:true,IsLiving:true,
            IsGrabRoute:true,HasNoJunimoHarvester:true,
            IsNotForcedScytheHarvest:true,HasValidPlantMapping:true,
            HasValidHarvestMapping:true,OutputSlotIsEmpty:true);
        if(!HarvestSlotGuard.IsValid(evidence))return null;

        return new(evidence,player,location,dirt.Tile,dirt,crop,outputSlot,
            regrowDays,regrows,crop.programColored.Value,harvest.Quantity,
            harvest.Quality,harvest.MaximumStackSize);
    }

    /// <summary>在实体写入前重新验证同一 Crop、周期、绑定和空背包槽。</summary>
    internal static bool Revalidate(SmapiHarvestSlotProof proof,string saveId,
        SpeciesBindings bindings,Func<string,TrackedMaterial?> find)
    {
        if(proof==null||proof.Evidence.SaveId!=saveId||
            !ReferenceEquals(proof.Player,Game1.player)||
            !ReferenceEquals(proof.Location,Game1.currentLocation)||
            !ReferenceEquals(proof.Dirt.crop,proof.Crop)||
            proof.Player.Items.Count<=proof.OutputSlot||
            proof.Player.Items[proof.OutputSlot]!=null)return false;

        var actual=Observe(proof.Player,proof.Location,proof.Dirt,proof.Crop,
            saveId,bindings,find,reservedOutputSlot:proof.OutputSlot);
        return actual!=null&&actual.RegrowDays==proof.RegrowDays&&
            actual.Regrows==proof.Regrows&&actual.IsFlower==proof.IsFlower&&
            HarvestSlotGuard.Matches(proof.Evidence,actual.Evidence);
    }

    private static int FindEmptyPlayerSlot(Farmer player)
    {
        for(int i=0;i<player.Items.Count;i++)
            if(player.Items[i]==null)return i;
        return -1;
    }

    private static string Fingerprint(GameLocation location,HoeDirt dirt,Crop crop,int regrowDays,
        Farmer player,SmapiVanillaHarvestResult harvest)
    {
        var dirtData=dirt.modData.Pairs.OrderBy(pair=>pair.Key,StringComparer.Ordinal)
            .Select(pair=>new[]{pair.Key,pair.Value}).ToArray();
        var cropData=crop.modData.Pairs.OrderBy(pair=>pair.Key,StringComparer.Ordinal)
            .Select(pair=>new[]{pair.Key,pair.Value}).ToArray();
        var payload=JsonSerializer.SerializeToUtf8Bytes(new
        {
            Location=location.NameOrUniqueName,TileX=(int)dirt.Tile.X,TileY=(int)dirt.Tile.Y,
            SoilState=dirt.state.Value,Fertilizer=dirt.fertilizer.Value,
            NearWaterForPaddy=dirt.nearWaterForPaddy.Value,DirtModData=dirtData,
            SeedId=crop.netSeedIndex.Value,HarvestId=crop.indexOfHarvest.Value,
            CurrentPhase=crop.currentPhase.Value,DayOfCurrentPhase=crop.dayOfCurrentPhase.Value,
            FullyGrown=crop.fullyGrown.Value,Dead=crop.dead.Value,
            ForageCrop=crop.forageCrop.Value,ProgramColored=crop.programColored.Value,
            Tint=new[]{crop.tintColor.Value.R,crop.tintColor.Value.G,
                crop.tintColor.Value.B,crop.tintColor.Value.A},
            PhaseDays=crop.phaseDays.ToArray(),RegrowDays=regrowDays,CropModData=cropData,
            DaysPlayed=Game1.stats.DaysPlayed,UniqueGameId=Game1.uniqueIDForThisGame,
            FarmingLevel=player.FarmingLevel,
            FertilizerQualityLevel=dirt.GetFertilizerQualityBoostLevel(),
            AverageLuckLevel=player.team.AverageLuckLevel(),
            AverageDailyLuck=player.team.AverageDailyLuck(),
            HarvestQuantity=harvest.Quantity,HarvestQuality=harvest.Quality,
            MaximumStackSize=harvest.MaximumStackSize
        });
        return Convert.ToHexString(SHA256.HashData(payload));
    }

    private static bool IsLoaded(GameLocation location)
        =>location!=null&&(Game1.locations.Any(current=>ReferenceEquals(current,location))||
            ReferenceEquals(Game1.player?.currentLocation,location));
}
