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
    int MaximumStackSize)
{
    /// <summary>本次收获每个独立实体产物槽及其原版品质。</summary>
    internal SmapiHarvestOutputSlot? OffspringSlot { get; init; }
    internal IEnumerable<SmapiHarvestOutputSlot> AllOutputSlots => OffspringSlot is { } seed ? OutputSlots.Append(seed) : OutputSlots;

    internal IReadOnlyList<SmapiHarvestOutputSlot> OutputSlots { get; init; }
        = Array.Empty<SmapiHarvestOutputSlot>();
    internal IReadOnlyList<SmapiOrdinaryHarvestOutputSlot> OrdinaryOutputs { get; init; }
        = Array.Empty<SmapiOrdinaryHarvestOutputSlot>();
    internal string? OrdinarySideProductId { get; init; }
}

/// <summary>一个独立收获产物对应的背包槽与品质。</summary>
internal sealed record SmapiHarvestOutputSlot(InventoryAddress Address,int Slot,int Quality)
{
    internal bool IsGround=>Slot==-1;
}

/// <summary>仅 Host 使用的普通产物及其预留空槽，不进入遗传库存计划。</summary>
internal sealed record SmapiOrdinaryHarvestOutputSlot(int Slot,Item Item,HostOrdinaryHarvestOutputEvidence Evidence);

/// <summary>只读验证普通田间 Grab 收获入口；不生成产物、不修改 Crop 或背包。</summary>
internal static class SmapiHarvestSlotPreparation
{
    internal static SmapiHarvestSlotProof? Observe(Farmer player,GameLocation location,
        HoeDirt dirt,Crop crop,string saveId,SpeciesBindings bindings,
        Func<string,TrackedMaterial?> find,JunimoHarvester? junimoHarvester=null,
        bool isForcedScytheHarvest=false,int? reservedOutputSlot=null,
        IReadOnlyList<int>? reservedOutputSlots=null,Action? onInsufficientSlots=null,
        Func<string,long,int,int,string>? deriveOutputId=null,
        IReadOnlyList<SmapiHarvestOutputSlot>? reservedGroundOutputs=null)
    {
        if(!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player)||
            !IsLoaded(location)||!ReferenceEquals(location,Game1.currentLocation)||
            !ReferenceEquals(player.currentLocation,location)||
            !ReferenceEquals(dirt.Location,location)||!ReferenceEquals(dirt.crop,crop)||
            !ReferenceEquals(crop.Dirt,dirt)||!ReferenceEquals(crop.currentLocation,location)||
            crop.tilePosition!=dirt.Tile||junimoHarvester!=null||
            crop.dead.Value||crop.forageCrop.Value||crop.isWildSeedCrop()||
            crop.IsErrorCrop()||crop.modData.ContainsKey(HarvestCropMutationMarkerCodec.Key)||
            crop.phaseDays.Count==0||
            crop.currentPhase.Value<crop.phaseDays.Count-1||
            (crop.fullyGrown.Value&&crop.dayOfCurrentPhase.Value>0)||
            !IsSupportedRoute(crop,player,isForcedScytheHarvest))
            return null;

        string seedId=crop.netSeedIndex.Value;
        string harvestId=crop.indexOfHarvest.Value;
        if(string.IsNullOrWhiteSpace(seedId)||string.IsNullOrWhiteSpace(harvestId)||
            // 向日葵种子属于遗传材料，不能按普通副产物交付。
            seedId=="431"||harvestId=="421")return null;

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

        if(!SmapiVanillaHarvestCalculator.TryCalculate(crop,dirt,player,out var harvest,isForcedScytheHarvest)||
            harvest==null||harvest.Quantity<=0)return null;

        bool scythe=isForcedScytheHarvest||crop.GetHarvestMethod()==HarvestMethod.Scythe;
        var plantAddress=HostPlantSlotAddress.Create(location.NameOrUniqueName,tileX,tileY);
        string playerContainer="player:"+player.UniqueMultiplayerID.ToString(CultureInfo.InvariantCulture);
        SmapiHarvestOutputSlot[] outputProofs;
        if(scythe)
        {
            // 原版镰刀产物直接落地；以 Core 稳定材料身份预留地址，不依赖背包容量。
            if(reservedOutputSlot!=null||reservedOutputSlots!=null)return null;
            if(reservedGroundOutputs!=null)
            {
                outputProofs=reservedGroundOutputs.ToArray();
                if(outputProofs.Length!=harvest.Quantity||
                    outputProofs.Where((slot,index)=>slot==null||!slot.IsGround||
                        slot.Quality!=(index==0?harvest.Quality:0)||
                        !HostGroundSlotAddress.TryParse(slot.Address,out var name,out _)||
                        name!=location.NameOrUniqueName).Any())return null;
            }
            else
            {
                if(deriveOutputId==null)return null;
                outputProofs=Enumerable.Range(0,harvest.Quantity).Select(index=>
                    new SmapiHarvestOutputSlot(HostGroundSlotAddress.Create(location.NameOrUniqueName,
                        deriveOutputId(materialId,cycle,harvest.Quantity,index)),
                        -1,index==0?harvest.Quality:0)).ToArray();
            }
        }
        else
        {
            if(reservedGroundOutputs!=null)return null;
            int[] outputSlots;
            if(reservedOutputSlots!=null)
            {
                outputSlots=reservedOutputSlots.ToArray();
                if(reservedOutputSlot!=null||outputSlots.Length!=harvest.Quantity||
                    outputSlots.Distinct().Count()!=outputSlots.Length||
                    outputSlots.Any(slot=>slot<0||slot>=player.Items.Count||player.Items[slot]!=null))
                    return null;
            }
            else if(reservedOutputSlot!=null)
            {
                int slot=reservedOutputSlot.Value;
                if(harvest.Quantity!=1||slot<0||slot>=player.Items.Count||player.Items[slot]!=null)
                    return null;
                outputSlots=new[]{slot};
            }
            else
            {
                outputSlots=FindEmptyPlayerSlots(player,harvest.Quantity);
                if(outputSlots.Length!=harvest.Quantity)
                {
                    onInsufficientSlots?.Invoke();
                    return null;
                }
            }
            outputProofs=outputSlots.Select((slot,index)=>new SmapiHarvestOutputSlot(
                new InventoryAddress(SmapiInventoryScanner.AdapterId,playerContainer,
                    slot.ToString(CultureInfo.InvariantCulture)),slot,index==0?harvest.Quality:0)).ToArray();
        }
        if(outputProofs.Length==0||outputProofs.Select(slot=>slot.Address).Distinct().Count()!=outputProofs.Length)
            return null;
        int outputSlot=outputProofs[0].Slot;
        var outputAddresses=outputProofs.Select(slot=>slot.Address).ToArray();
        var outputAddress=outputAddresses[0];
        var inventory=SmapiJointInventoryScanner.Scan(player,saveId,0,bindings,find,out _);
        if(inventory.Snapshot==null||inventory.Issues.Count!=0||
            outputAddresses.Any(address=>inventory.Snapshot.Slots.Any(slot=>slot.Address==address)))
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
            IsGrabRoute:!isForcedScytheHarvest&&crop.GetHarvestMethod()==HarvestMethod.Grab,HasNoJunimoHarvester:true,
            IsNotForcedScytheHarvest:!isForcedScytheHarvest,HasValidPlantMapping:true,
            HasValidHarvestMapping:true,OutputSlotIsEmpty:true)
        {
            IsScytheRoute=scythe,
            UsesNonIndexedOutput=scythe,
            IsAuthorizedForcedScytheRoute=isForcedScytheHarvest,
            AdditionalOutputAddresses=outputAddresses.Skip(1).ToArray()
        };
        if(!HarvestSlotGuard.IsValid(evidence))return null;

         return new SmapiHarvestSlotProof(evidence,player,location,dirt.Tile,dirt,crop,
            outputSlot,regrowDays,regrows,crop.programColored.Value,harvest.Quantity,
            harvest.Quality,harvest.MaximumStackSize)
            {OutputSlots=Array.AsReadOnly(outputProofs),OrdinarySideProductId=harvest.OrdinarySideProductId};
    }

    /// <summary>在产物已写入后仅重新验证 Crop 本身，不要求预留背包槽仍为空。</summary>
    internal static bool RevalidateCrop(SmapiHarvestSlotProof proof,string saveId,
        SpeciesBindings bindings,Func<string,TrackedMaterial?> find)
    {
        if(proof==null||bindings==null||find==null||
            proof.Evidence.SaveId!=saveId||!Context.IsMainPlayer||
            !ReferenceEquals(proof.Player,Game1.player)||
            !ReferenceEquals(proof.Location,Game1.currentLocation)||
            !ReferenceEquals(proof.Player.currentLocation,proof.Location)||
            !ReferenceEquals(proof.Dirt.Location,proof.Location)||
            !ReferenceEquals(proof.Dirt.crop,proof.Crop)||
            !ReferenceEquals(proof.Crop.Dirt,proof.Dirt)||
            !ReferenceEquals(proof.Crop.currentLocation,proof.Location)||
            proof.Crop.tilePosition!=proof.Dirt.Tile||
            proof.Dirt.Tile!=proof.Tile||!IsLoaded(proof.Location)||
            !proof.Location.terrainFeatures.TryGetValue(proof.Tile,out var feature)||
            !ReferenceEquals(feature,proof.Dirt)||
            proof.Crop.dead.Value||proof.Crop.forageCrop.Value||
            proof.Crop.isWildSeedCrop()||proof.Crop.IsErrorCrop()||
            proof.Crop.phaseDays.Count==0||
            proof.Crop.currentPhase.Value<proof.Crop.phaseDays.Count-1||
            (proof.Crop.fullyGrown.Value&&proof.Crop.dayOfCurrentPhase.Value>0)||
            !HarvestSlotGuard.IsValid(proof.Evidence)||
            !IsSupportedRoute(proof.Crop,proof.Player,proof.Evidence.IsAuthorizedForcedScytheRoute)||
            proof.Evidence.IsScytheRoute!=(proof.Evidence.IsAuthorizedForcedScytheRoute||
                proof.Crop.GetHarvestMethod()==HarvestMethod.Scythe)||
            proof.Crop.netSeedIndex.Value!=proof.Evidence.SeedObjectId||
            "(O)"+proof.Crop.indexOfHarvest.Value!=proof.Evidence.HarvestObjectId||
            proof.Crop.modData.ContainsKey(HarvestCropMutationMarkerCodec.Key))
            return false;

        var plantMapping=bindings.Find("stardew",proof.Crop.netSeedIndex.Value,MaterialRoles.Plant);
        if(plantMapping==null||plantMapping.SpeciesId!=proof.Evidence.SpeciesId||
            !proof.Crop.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw)||
            raw!=proof.Evidence.CropBinding)return false;
        var resolved=PlantBinding.Resolve(raw,saveId,"stardew",
            proof.Crop.netSeedIndex.Value,bindings,find);
        if(resolved.Status!=PlantBindingStatus.Resolved||
            resolved.Binding?.Material?.Record.MaterialId!=proof.Evidence.MaterialId||
            !proof.Crop.modData.TryGetValue(SmapiMaturityCycleStateCodec.Key,out var cycleRaw)||
            !SmapiMaturityCycleStateCodec.TryReadCurrent(cycleRaw,saveId,
                proof.Evidence.MaterialId,out long cycle)||
            cycle!=proof.Evidence.MaturityCycle)return false;

        int regrowDays=proof.Crop.GetData()?.RegrowDays??-1;
        if(regrowDays!=proof.RegrowDays||(regrowDays>0)!=proof.Regrows||
            !SmapiVanillaHarvestCalculator.TryCalculate(proof.Crop,proof.Dirt,
                proof.Player,out var harvest,proof.Evidence.IsAuthorizedForcedScytheRoute)||harvest==null||
            harvest.Quantity!=proof.OutputQuantity||harvest.Quality!=proof.OutputQuality||
            harvest.MaximumStackSize!=proof.MaximumStackSize||
            harvest.OrdinarySideProductId!=proof.OrdinarySideProductId)return false;

        string fingerprint=Fingerprint(proof.Location,proof.Dirt,proof.Crop,
            regrowDays,proof.Player,harvest);
        return fingerprint==proof.Evidence.CropFingerprint;
    }

    /// <summary>在实体写入前重新验证同一 Crop、周期、绑定和空背包槽。</summary>
    internal static bool Revalidate(SmapiHarvestSlotProof proof,string saveId,
        SpeciesBindings bindings,Func<string,TrackedMaterial?> find)
    {
        if(proof==null||proof.Evidence.SaveId!=saveId||
            !ReferenceEquals(proof.Player,Game1.player)||
            !ReferenceEquals(proof.Location,Game1.currentLocation)||
            !ReferenceEquals(proof.Dirt.crop,proof.Crop)||
            proof.OutputSlots==null||proof.OutputSlots.Count!=proof.OutputQuantity||
            proof.OutputSlots.Count==0||proof.OutputSlots[0].Slot!=proof.OutputSlot||
            proof.AllOutputSlots.Select(slot=>slot.Address).Distinct().Count()!=proof.AllOutputSlots.Count())
            return false;

        bool ground=proof.Evidence.UsesNonIndexedOutput;
        if(ground!=proof.Evidence.IsScytheRoute||
            proof.AllOutputSlots.Any(slot=>slot.IsGround!=ground))return false;
        if(proof.OffspringSlot is { } seed)
        {
            if(seed.Quality!=0)return false;
            if(ground)
            {
                var id=PollinationOffspringRegistration.MaterialId(proof.Evidence.MaterialId,proof.Evidence.MaturityCycle);
                if(seed.Address!=HostGroundSlotAddress.Create(proof.Location.NameOrUniqueName,id)||
                    !SmapiGroundInventoryScanner.MatchesAddress(seed.Address,false,proof.Player))return false;
            }
            else if(seed.Slot<0||seed.Slot>=proof.Player.Items.Count||proof.Player.Items[seed.Slot]!=null||
                proof.OutputSlots.Any(x=>x.Slot==seed.Slot)||
                seed.Address!=new InventoryAddress(SmapiInventoryScanner.AdapterId,
                    "player:"+proof.Player.UniqueMultiplayerID.ToString(CultureInfo.InvariantCulture),
                    seed.Slot.ToString(CultureInfo.InvariantCulture)))return false;
        }
        var actual=Observe(proof.Player,proof.Location,proof.Dirt,proof.Crop,
            saveId,bindings,find,isForcedScytheHarvest:proof.Evidence.IsAuthorizedForcedScytheRoute,
            reservedOutputSlots:ground?null:proof.OutputSlots.Select(slot=>slot.Slot).ToArray(),
            reservedGroundOutputs:ground?proof.OutputSlots:null);
        return actual!=null&&actual.RegrowDays==proof.RegrowDays&&
            actual.Regrows==proof.Regrows&&actual.IsFlower==proof.IsFlower&&
            actual.OutputSlots.SequenceEqual(proof.OutputSlots)&&
            actual.OrdinarySideProductId==proof.OrdinarySideProductId&&
            HarvestSlotGuard.Matches(proof.Evidence,actual.Evidence)&&
            RevalidateOrdinaryOutputs(proof,bindings);
    }

    /// <summary>在所有遗传产物及子代槽确定后，为原版未绑定副产物保留独立空槽。</summary>
    internal static SmapiHarvestSlotProof? ReserveOrdinaryOutputs(SmapiHarvestSlotProof proof,
        SpeciesBindings bindings,IReadOnlyList<Item> items)
    {
        if(proof==null||bindings==null||items==null||proof.OrdinaryOutputs.Count!=0||
            items.Count!=(proof.OrdinarySideProductId==null?0:1)||
            items.Any(item=>item==null||item.QualifiedItemId!=proof.OrdinarySideProductId||
                item.Stack!=1||item is not StardewValley.Object obj||obj.Quality!=0))return null;
        var reserved=proof.AllOutputSlots.Where(x=>!x.IsGround).Select(x=>x.Slot).ToHashSet();
        var outputs=new List<SmapiOrdinaryHarvestOutputSlot>();
        foreach(var item in items)
        {
            if(item==null||bindings.Find("stardew",item.QualifiedItemId,MaterialRoles.Item)!=null||
                outputs.Any(x=>ReferenceEquals(x.Item,item)))return null;
            var reservation=SmapiWritablePlayerSlots.ReserveOrdinaryOutput(proof.Player,item,reserved);
            if(reservation==null)return null;
            int slot=reservation.Value.Slot;
            reserved.Add(slot);
            var address=new InventoryAddress(SmapiInventoryScanner.AdapterId,
                "player:"+proof.Player.UniqueMultiplayerID.ToString(CultureInfo.InvariantCulture),
                slot.ToString(CultureInfo.InvariantCulture));
            outputs.Add(new(slot,item,new(address,item.QualifiedItemId,item.Stack,
                SmapiItemFingerprint.Compute(item))));
        }
        return proof with {OrdinaryOutputs=Array.AsReadOnly(outputs.ToArray())};
    }

    internal static bool RevalidateOrdinaryOutputs(SmapiHarvestSlotProof proof,SpeciesBindings bindings)
    {
        if(proof.OrdinaryOutputs==null||
            proof.OrdinaryOutputs.Count!=(proof.OrdinarySideProductId==null?0:1))return false;
        var reserved=proof.AllOutputSlots.Where(x=>!x.IsGround).Select(x=>x.Slot).ToHashSet();
        var instances=new HashSet<Item>(ReferenceEqualityComparer.Instance);
        foreach(var output in proof.OrdinaryOutputs)
        {
            if(output==null||output.Item==null||output.Evidence==null||
                output.Evidence.QualifiedItemId!=proof.OrdinarySideProductId||
                output.Evidence.Quantity!=1||output.Item is not StardewValley.Object obj||obj.Quality!=0||
                !reserved.Add(output.Slot)||!instances.Add(output.Item)||
                output.Slot<0||output.Slot>=proof.Player.Items.Count||
                proof.Player.Items[output.Slot]!=null||
                output.Evidence.Address!=new InventoryAddress(SmapiInventoryScanner.AdapterId,
                    "player:"+proof.Player.UniqueMultiplayerID.ToString(CultureInfo.InvariantCulture),
                    output.Slot.ToString(CultureInfo.InvariantCulture))||
                output.Item.QualifiedItemId!=output.Evidence.QualifiedItemId||
                output.Item.Stack!=output.Evidence.Quantity||
                SmapiItemFingerprint.Compute(output.Item)!=output.Evidence.Fingerprint||
                output.Item.modData.ContainsKey(SmapiMaterialBinding.Key)||
                bindings.Find("stardew",output.Item.QualifiedItemId,MaterialRoles.Item)!=null||
                SmapiWritablePlayerSlots.ReserveEmptyOutput(proof.Player,output.Slot,
                    output.Item,requireUnbound:true)==null)return false;
        }
        return true;
    }

    /// <summary>为授粉子代预留独立空槽，不占用普通收获产物槽。</summary>
    internal static SmapiHarvestOutputSlot? ReserveOffspringSlot(SmapiHarvestSlotProof proof)
    {
        if(proof==null||proof.OffspringSlot!=null||!Context.IsMainPlayer||
            !ReferenceEquals(proof.Player,Game1.player))return null;
        if(proof.Evidence.UsesNonIndexedOutput)
        {
            var id=PollinationOffspringRegistration.MaterialId(proof.Evidence.MaterialId,proof.Evidence.MaturityCycle);
            var address=HostGroundSlotAddress.Create(proof.Location.NameOrUniqueName,id);
            return !proof.OutputSlots.Any(slot=>slot.Address==address)&&
                SmapiGroundInventoryScanner.MatchesAddress(address,false,proof.Player)
                ?new SmapiHarvestOutputSlot(address,-1,0):null;
        }
        var reserved=proof.OutputSlots.Select(x=>x.Slot)
            .Concat(proof.OrdinaryOutputs.Select(x=>x.Slot)).ToHashSet();
        for(int i=0;i<proof.Player.Items.Count;i++)
        {
            if(reserved.Contains(i)||proof.Player.Items[i]!=null)continue;
            var address=new InventoryAddress(SmapiInventoryScanner.AdapterId,
                "player:"+proof.Player.UniqueMultiplayerID.ToString(CultureInfo.InvariantCulture),
                i.ToString(CultureInfo.InvariantCulture));
            return new SmapiHarvestOutputSlot(address,i,0);
        }
        return null;
    }

    private static bool IsSupportedRoute(Crop crop,Farmer player,bool forced)
    {
        bool scythe=player.CurrentTool is MeleeWeapon weapon&&weapon.isScythe();
        var method=crop.GetHarvestMethod();
        if(method!=HarvestMethod.Grab&&method!=HarvestMethod.Scythe)return false;
        return forced?scythe:method==HarvestMethod.Grab?!scythe:scythe;
    }

    private static int[] FindEmptyPlayerSlots(Farmer player,int count)
    {
        if(count<=0)return Array.Empty<int>();
        var slots=new List<int>(count);
        for(int i=0;i<player.Items.Count&&slots.Count<count;i++)
            if(player.Items[i]==null)slots.Add(i);
        return slots.ToArray();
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
            MaximumStackSize=harvest.MaximumStackSize,OrdinarySideProductId=harvest.OrdinarySideProductId
        });
        return Convert.ToHexString(SHA256.HashData(payload));
    }

    private static bool IsLoaded(GameLocation location)
        =>location!=null&&(Game1.locations.Any(current=>ReferenceEquals(current,location))||
            ReferenceEquals(Game1.player?.currentLocation,location));
}
