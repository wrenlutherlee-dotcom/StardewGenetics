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
using StardewGenetics.Core.Materials;
using StardewGenetics.Core.Runtime;
using StardewValley.Objects;

namespace StardewGenetics.Host;

/// <summary>一次已验证的田间收获预检，绑定精确 Crop 与预留的背包或地面地址。</summary>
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
    internal string? OffspringObjectId { get; init; }
    internal IEnumerable<SmapiHarvestOutputSlot> AllOutputSlots => OffspringSlot is { } seed ? OutputSlots.Append(seed) : OutputSlots;

    internal IReadOnlyList<SmapiHarvestOutputSlot> OutputSlots { get; init; }
        = Array.Empty<SmapiHarvestOutputSlot>();
    internal IReadOnlyList<SmapiOrdinaryHarvestOutputSlot> OrdinaryOutputs { get; init; }
        = Array.Empty<SmapiOrdinaryHarvestOutputSlot>();
    internal string? OrdinarySideProductId { get; init; }
    internal bool IsPot {get;init;}
    internal JunimoHarvester? Junimo {get;init;}
    internal string? JunimoHutOwner {get;init;}
    internal bool IsJunimoRoute=>Junimo!=null;
    internal HostHarvestTraitPlanner? TraitPlanner {get;init;}
    internal HostHarvestTraitValues? TraitValues {get;init;}
    internal GeneticRecord? TraitRecord {get;init;}
    internal int ExternalBonusQuantity {get;init;}
    internal HostCropFingerprintCache? CropFingerprints {get;init;}
}

/// <summary>一个独立收获产物对应的物理地址与品质。</summary>
internal sealed record SmapiHarvestOutputSlot(InventoryAddress Address,int Slot,int Quality)
{
    internal bool IsGround=>Slot==-1;
    /// <summary>目标为玩家背包中已存在的兼容遗传堆叠。</summary>
    internal bool Merge {get;init;}
    internal string? PreviousMaterialId {get;init;}
    internal int PreviousQuantity {get;init;}
    internal string? PreviousPhysicalFingerprint {get;init;}
    internal string? PreviousBindingRaw {get;init;}
    internal string? MergedMaterialId {get;init;}
    internal string? MixedFamilyId {get;init;}
}

/// <summary>仅 Host 使用的普通产物及其临时交付地址，不进入遗传库存计划。</summary>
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
        IReadOnlyList<SmapiHarvestOutputSlot>? reservedGroundOutputs=null,
        HostHarvestTraitPlanner? traitPlanner=null,
        IReadOnlyList<SmapiHarvestOutputSlot>? reservedPlayerOutputs=null,
        MaterialMergeService? merge=null,GeneticsCore? core=null)
        =>Observe(player,location,dirt,crop,saveId,bindings,find,junimoHarvester,isForcedScytheHarvest,
            reservedOutputSlot,reservedOutputSlots,onInsufficientSlots,deriveOutputId,reservedGroundOutputs,
            out _,out _,traitPlanner:traitPlanner,reservedPlayerOutputs:reservedPlayerOutputs,
            merge:merge,core:core);

    internal static SmapiHarvestSlotProof? Observe(Farmer player,GameLocation location,
        HoeDirt dirt,Crop crop,string saveId,SpeciesBindings bindings,
        Func<string,TrackedMaterial?> find,JunimoHarvester? junimoHarvester,
        bool isForcedScytheHarvest,int? reservedOutputSlot,
        IReadOnlyList<int>? reservedOutputSlots,Action? onInsufficientSlots,
        Func<string,long,int,int,string>? deriveOutputId,
        IReadOnlyList<SmapiHarvestOutputSlot>? reservedGroundOutputs,
        out GeneticInventorySnapshot? snapshot,out IReadOnlyList<ObservedInventorySlot> observations,
        IReadOnlyList<SmapiHarvestOutputSlot>? reservedHutOutputs=null,
        HostHarvestTraitPlanner? traitPlanner=null,HostHarvestTraitValues? precomputedTraitValues=null,
        IReadOnlyList<SmapiHarvestOutputSlot>? reservedPlayerOutputs=null,
        MaterialMergeService? merge=null,GeneticsCore? core=null,
        Func<string,long,int,int,int>? extraYield=null,HostCropFingerprintCache? cropFingerprints=null)
    {
        snapshot=null;
        observations=Array.Empty<ObservedInventorySlot>();
        bool junimo=junimoHarvester!=null;
        bool pot=dirt!=null&&HostPlantSite.IsPotDirt(location,dirt.Tile,dirt);
        if(!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player)||
            !HostPlantSite.IsLoaded(location)||
            !(junimo
                ?HostPlantSite.Matches(location,dirt?.Tile??default,dirt,pot)
                :HostPlantSite.Matches(location,dirt?.Tile??default,dirt,pot)&&
                    ReferenceEquals(location,Game1.currentLocation)&&
                    ReferenceEquals(player.currentLocation,location))||
            (!pot&&!ReferenceEquals(dirt!.Location,location))||!ReferenceEquals(dirt!.crop,crop)||
            !ReferenceEquals(crop.Dirt,dirt)||!ReferenceEquals(crop.currentLocation,location)||
            crop.tilePosition!=dirt.Tile||
            crop.dead.Value||crop.forageCrop.Value||crop.isWildSeedCrop()||
            crop.IsErrorCrop()||crop.modData.ContainsKey(HarvestCropMutationMarkerCodec.Key)||
            crop.phaseDays.Count==0||
            crop.currentPhase.Value<crop.phaseDays.Count-1||
            (crop.fullyGrown.Value&&crop.dayOfCurrentPhase.Value>0)||
            !IsSupportedRoute(crop,player,isForcedScytheHarvest,junimo))
            return null;

        string seedId=crop.netSeedIndex.Value;
        string harvestId=crop.indexOfHarvest.Value;
        if(string.IsNullOrWhiteSpace(seedId)||string.IsNullOrWhiteSpace(harvestId))return null;
        // 原版向日葵种子/花盘配对必须一致；已注册实验植株映射按物种映射校验。
        bool registeredSeedling=bindings.Find("stardew","(O)"+seedId,HostBreeding.SeedlingRole)!=null;
        if(!registeredSeedling&&(seedId=="431")!=(harvestId=="421"))return null;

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
        if(tileX<0||tileY<0||!HostPlantSite.Matches(location,dirt.Tile,dirt,pot))return null;

        if(!SmapiVanillaHarvestCalculator.TryCalculate(crop,dirt,player,out var harvest,isForcedScytheHarvest)||
            harvest==null||harvest.Quantity<=0)return null;

        // 唯一遗传产量/再生接入点：在完整原版结果之后、槽位与物理计划之前各应用一次。
        var traitValues=traitPlanner==null?null:
            precomputedTraitValues??traitPlanner.Evaluate(resolved.Binding.Material.Record,saveId,materialId,cycle);
        int quantity=traitPlanner?.ApplyYield(harvest.Quantity,harvest.MaximumStackSize,traitValues,
            saveId,materialId,cycle)??harvest.Quantity;
        if(quantity<1||quantity>harvest.MaximumStackSize)return null;
        // 额外收获奖励已局限于本次预检；重验仅使用冻结数量，不重新抽样。
        int externalBonus=junimo?0:extraYield?.Invoke(materialId,cycle,quantity,harvest.MaximumStackSize)??0;
        if(externalBonus<0||externalBonus>harvest.MaximumStackSize-quantity)return null;
        quantity+=externalBonus;
        int vanillaRegrowDays=crop.GetData()?.RegrowDays??-1;
        int regrowDays=traitPlanner?.ApplyRegrowth(vanillaRegrowDays,traitValues)??vanillaRegrowDays;

        bool scythe=isForcedScytheHarvest||crop.GetHarvestMethod()==HarvestMethod.Scythe;
        bool groundRoute=scythe&&!junimo;
        var plantAddress=pot
            ?HostPlantSlotAddress.CreatePot(location.NameOrUniqueName,tileX,tileY)
            :HostPlantSlotAddress.Create(location.NameOrUniqueName,tileX,tileY);
        string playerContainer="player:"+player.UniqueMultiplayerID.ToString(CultureInfo.InvariantCulture);
        string? junimoHutOwner=null;
        // Grab 仅首件进入背包，额外主产物落地；镰刀全部落地。祝尼魔产物写入祝尼魔屋输出箱。
        int groundStart=groundRoute?0:1;
        int groundCount=junimo?0:groundRoute?quantity:Math.Max(0,quantity-1);
        var outputs=new List<SmapiHarvestOutputSlot>(quantity);
        if(junimo)
        {
            junimoHutOwner=junimoHarvester!.home is { } home&&home.id.Value!=Guid.Empty
                ?home.id.Value.ToString("N"):null;
            if(junimoHutOwner==null||isForcedScytheHarvest||reservedOutputSlot!=null||
                reservedOutputSlots!=null)return null;
            if(reservedHutOutputs!=null)
            {
                if(reservedHutOutputs.Count!=quantity||
                    reservedHutOutputs.Where((slot,index)=>slot==null||slot.IsGround||
                        slot.Quality!=(index==0?harvest.Quality:0)||
                        !HostInventoryAddressEvidence.TryStockSlot(slot.Address,out var kind,out var owner,out _)||
                        kind!="junimo-hut"||owner!=junimoHutOwner).Any())return null;
                outputs.AddRange(reservedHutOutputs);
            }
            else
            {
                var slots=SmapiContainerDiscovery.JunimoHutEmptySlots(junimoHutOwner,quantity);
                if(slots==null||slots.Count!=quantity)
                {
                    onInsufficientSlots?.Invoke();
                    return null;
                }
                for(int index=0;index<quantity;index++)
                    outputs.Add(new(HostInventoryAddressEvidence.StockSlot("junimo-hut",
                        junimoHutOwner,slots[index]),slots[index],index==0?harvest.Quality:0));
            }
        }
        else if(!scythe)
        {
            if(reservedPlayerOutputs!=null)
            {
                if(reservedOutputSlot!=null||reservedOutputSlots!=null||reservedPlayerOutputs.Count!=1)
                    return null;
                var reserved=reservedPlayerOutputs[0];
                if(reserved==null||reserved.IsGround||reserved.Slot<0||reserved.Slot>=player.Items.Count||
                    reserved.Address.AdapterId!=SmapiInventoryScanner.AdapterId||
                    reserved.Address.ContainerId!=playerContainer||
                    reserved.Address.SlotId!=reserved.Slot.ToString(CultureInfo.InvariantCulture))
                    return null;
                if(reserved.Merge)
                {
                    if(!ValidateReservedMergeTarget(player,reserved.Slot,reserved,saveId,find))
                        return null;
                }
                else if(player.Items[reserved.Slot]!=null)
                {
                    onInsufficientSlots?.Invoke();
                    return null;
                }
                outputs.Add(reserved);
            }
            else
            {
                if(reservedOutputSlot!=null&&reservedOutputSlots!=null)return null;
                if(reservedOutputSlots!=null&&reservedOutputSlots.Count!=1)return null;
                int slot=-1;
                if(reservedOutputSlots!=null)
                    slot=reservedOutputSlots[0];
                else if(reservedOutputSlot!=null)
                    slot=reservedOutputSlot.Value;
                else
                {
                    // 优先合并到已有兼容遗传堆叠的剩余容量；找不到兼容堆叠后再使用首个空槽。
                    Item? probe=CreateOutputProbeItem(core,resolved.Binding.Material.Record,
                        harvestObjectId,harvest.Quality,crop.programColored.Value,find);
                    if(merge!=null&&probe!=null)
                    {
                        for(int index=0;index<player.Items.Count;index++)
                        {
                            if(player.Items[index] is not Item targetItem||
                                !TrySelectMergeTarget(player,index,targetItem,probe,
                                    resolved.Binding.Material.Record,harvest.Quality,saveId,find,merge,
                                    playerContainer,out var mergedSlot))
                                continue;
                            slot=index;
                            outputs.Add(mergedSlot!);
                            break;
                        }
                    }
                    if(outputs.Count==0)
                        slot=FindEmptyPlayerSlots(player,1).DefaultIfEmpty(-1).First();
                }
                if(slot<0||slot>=player.Items.Count)
                {
                    onInsufficientSlots?.Invoke();
                    return null;
                }
                if(outputs.Count==0)
                {
                    if(player.Items[slot]!=null)
                    {
                        onInsufficientSlots?.Invoke();
                        return null;
                    }
                    outputs.Add(new(new(SmapiInventoryScanner.AdapterId,playerContainer,
                        slot.ToString(CultureInfo.InvariantCulture)),slot,harvest.Quality));
                }
            }
        }
        else if(reservedOutputSlot!=null||reservedOutputSlots!=null||reservedPlayerOutputs!=null)return null;

        if(!junimo&&reservedGroundOutputs!=null)
        {
            if(reservedGroundOutputs.Count!=groundCount||
                reservedGroundOutputs.Where((slot,index)=>slot==null||!slot.IsGround||
                    slot.Quality!=(index+groundStart==0?harvest.Quality:0)||
                    !HostGroundSlotAddress.TryParse(slot.Address,out var name,out _)||
                    name!=location.NameOrUniqueName).Any())return null;
            outputs.AddRange(reservedGroundOutputs);
        }
        else if(groundCount>0)
        {
            if(deriveOutputId==null)return null;
            for(int index=groundStart;index<quantity;index++)
                outputs.Add(new(HostGroundSlotAddress.Create(location.NameOrUniqueName,
                    deriveOutputId(materialId,cycle,quantity,index)),
                    -1,index==0?harvest.Quality:0));
        }
        var outputProofs=outputs.ToArray();
        if(outputProofs.Length==0||outputProofs.Select(slot=>slot.Address).Distinct().Count()!=outputProofs.Length)
            return null;
        int outputSlot=outputProofs[0].Slot;
        var outputAddresses=outputProofs.Select(slot=>slot.Address).ToArray();
        var outputAddress=outputAddresses[0];
        var inventory=SmapiJointInventoryScanner.Scan(player,saveId,0,bindings,find,out var observed,
            cropFingerprints:cropFingerprints);
        snapshot=inventory.Snapshot;
        observations=observed;
        if(inventory.Snapshot==null||inventory.Issues.Count!=0)
            return null;
        foreach(var output in outputProofs)
        {
            var existing=inventory.Snapshot.Slots.SingleOrDefault(slot=>slot.Address==output.Address);
            if(output.Merge)
            {
                if(existing==null||existing.MaterialId!=output.PreviousMaterialId||
                    existing.Quantity!=output.PreviousQuantity)return null;
            }
            else if(existing!=null)return null;
        }
        var plantSlot=inventory.Snapshot.Slots.SingleOrDefault(slot=>slot.Address==plantAddress);
        if(plantSlot==null||plantSlot.MaterialId!=materialId||plantSlot.Quantity!=1)
            return null;
        bool regrows=regrowDays>0;
        string fingerprint=Fingerprint(location,dirt,crop,quantity,regrowDays,player,harvest);
        var evidence=new HarvestSlotEvidence(
            plantAddress,outputAddress,saveId,materialId,plantMapping.SpeciesId,
            seedId,harvestObjectId,binding,fingerprint,cycle,outputSlot,
            IsMainPlayer:true,IsLoadedLocation:true,IsCurrentLocation:true,
            IsHoeDirt:true,IsExactCrop:true,IsMature:true,IsLiving:true,
            IsGrabRoute:!isForcedScytheHarvest&&crop.GetHarvestMethod()==HarvestMethod.Grab,
            HasNoJunimoHarvester:!junimo,
            IsNotForcedScytheHarvest:!isForcedScytheHarvest,HasValidPlantMapping:true,
            HasValidHarvestMapping:true,OutputSlotIsEmpty:!outputProofs[0].Merge)
        {
            OutputSlotIsExistingStack=outputProofs[0].Merge,
            IsScytheRoute=scythe,
            UsesNonIndexedOutput=scythe&&!junimo,
            IsAuthorizedForcedScytheRoute=isForcedScytheHarvest,
            IsJunimoHarvest=junimo,
            AdditionalOutputAddresses=outputAddresses.Skip(1).ToArray()
        };
        if(!HarvestSlotGuard.IsValid(evidence))return null;

        return new SmapiHarvestSlotProof(evidence,player,location,dirt.Tile,dirt,crop,
            outputSlot,regrowDays,regrows,crop.programColored.Value,quantity,
            harvest.Quality,harvest.MaximumStackSize)
            {OutputSlots=Array.AsReadOnly(outputProofs),OrdinarySideProductId=harvest.OrdinarySideProductId,
             IsPot=pot,Junimo=junimoHarvester,JunimoHutOwner=junimoHutOwner,TraitPlanner=traitPlanner,
             TraitValues=traitValues,TraitRecord=traitPlanner==null?null:resolved.Binding.Material.Record,
             ExternalBonusQuantity=externalBonus,CropFingerprints=cropFingerprints};
    }

    /// <summary>在产物已写入后仅重新验证 Crop 本身，不要求预留背包槽仍为空。</summary>
    internal static bool RevalidateCrop(SmapiHarvestSlotProof proof,string saveId,
        SpeciesBindings bindings,Func<string,TrackedMaterial?> find)
    {
        if(proof==null||bindings==null||find==null||
            proof.Evidence.SaveId!=saveId||!Context.IsMainPlayer||
            !ReferenceEquals(proof.Player,Game1.player)||
            !HostPlantSite.IsLoaded(proof.Location)||
            !(proof.IsJunimoRoute||
                ReferenceEquals(proof.Location,Game1.currentLocation)&&
                ReferenceEquals(proof.Player.currentLocation,proof.Location))||
            (!proof.IsPot&&!ReferenceEquals(proof.Dirt.Location,proof.Location))||
            !ReferenceEquals(proof.Dirt.crop,proof.Crop)||
            !ReferenceEquals(proof.Crop.Dirt,proof.Dirt)||
            !ReferenceEquals(proof.Crop.currentLocation,proof.Location)||
            proof.Crop.tilePosition!=proof.Dirt.Tile||
            proof.Dirt.Tile!=proof.Tile||
            !HostPlantSite.Matches(proof.Location,proof.Tile,proof.Dirt,proof.IsPot)||
            proof.Crop.dead.Value||proof.Crop.forageCrop.Value||
            proof.Crop.isWildSeedCrop()||proof.Crop.IsErrorCrop()||
            proof.Crop.phaseDays.Count==0||
            proof.Crop.currentPhase.Value<proof.Crop.phaseDays.Count-1||
            (proof.Crop.fullyGrown.Value&&proof.Crop.dayOfCurrentPhase.Value>0)||
            !HarvestSlotGuard.IsValid(proof.Evidence)||
            !IsSupportedRoute(proof.Crop,proof.Player,proof.Evidence.IsAuthorizedForcedScytheRoute,
                proof.IsJunimoRoute)||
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

        if(!SmapiVanillaHarvestCalculator.TryCalculate(proof.Crop,proof.Dirt,
                proof.Player,out var harvest,proof.Evidence.IsAuthorizedForcedScytheRoute)||harvest==null||
            harvest.Quality!=proof.OutputQuality||
            harvest.MaximumStackSize!=proof.MaximumStackSize||
            harvest.OrdinarySideProductId!=proof.OrdinarySideProductId)return false;
        if(proof.TraitPlanner!=null&&
            !HostMarketPricing.SameGeneticRecord(proof.TraitRecord,resolved.Binding?.Material?.Record))
            return false;
        var traitValues=proof.TraitValues;
        int quantity=proof.TraitPlanner?.ApplyYield(harvest.Quantity,harvest.MaximumStackSize,
            traitValues,saveId,proof.Evidence.MaterialId,cycle)??harvest.Quantity;
        if(proof.ExternalBonusQuantity<0||proof.ExternalBonusQuantity>harvest.MaximumStackSize-quantity||
            (proof.IsJunimoRoute&&proof.ExternalBonusQuantity!=0))return false;
        quantity+=proof.ExternalBonusQuantity;
        int vanillaRegrowDays=proof.Crop.GetData()?.RegrowDays??-1;
        int regrowDays=proof.TraitPlanner?.ApplyRegrowth(vanillaRegrowDays,traitValues)??vanillaRegrowDays;
        if(quantity!=proof.OutputQuantity||regrowDays!=proof.RegrowDays||(regrowDays>0)!=proof.Regrows)
            return false;

        string fingerprint=Fingerprint(proof.Location,proof.Dirt,proof.Crop,
            quantity,regrowDays,proof.Player,harvest);
        return fingerprint==proof.Evidence.CropFingerprint;
    }

    /// <summary>在实体写入前重新验证同一 Crop、周期、绑定和交付地址。</summary>
    internal static bool Revalidate(SmapiHarvestSlotProof proof,string saveId,
        SpeciesBindings bindings,Func<string,TrackedMaterial?> find)
    {
        if(proof==null||bindings==null||find==null||proof.Evidence.SaveId!=saveId||
            !ReferenceEquals(proof.Player,Game1.player)||
            !HostPlantSite.IsLoaded(proof.Location)||
            !(proof.IsJunimoRoute||ReferenceEquals(proof.Location,Game1.currentLocation))||
            !ReferenceEquals(proof.Dirt.crop,proof.Crop)||
            !HostPlantSite.Matches(proof.Location,proof.Tile,proof.Dirt,proof.IsPot)||
            proof.OutputSlots==null||proof.OutputSlots.Count!=proof.OutputQuantity||
            proof.OutputSlots.Count==0||proof.OutputSlots[0].Slot!=proof.OutputSlot||
            proof.AllOutputSlots.Select(slot=>slot.Address).Distinct().Count()!=proof.AllOutputSlots.Count())
            return false;

        bool ground=proof.Evidence.UsesNonIndexedOutput;
        if(proof.IsJunimoRoute)
        {
            if(ground||proof.OutputSlots.Any(slot=>slot.IsGround||slot.Merge))return false;
        }
        else if(ground!=proof.Evidence.IsScytheRoute||
            proof.OutputSlots.Where((slot,index)=>slot.IsGround!=(ground||index>0)).Any())return false;
        if(proof.OutputSlots.Any(slot=>slot.Merge&&(slot.IsGround||slot.Slot<0||slot.Slot!=proof.OutputSlot)))
            return false;
        if(proof.IsFlower!=proof.Crop.programColored.Value||
            proof.IsPot!=HostPlantSite.IsPotDirt(proof.Location,proof.Tile,proof.Dirt))
            return false;
        if(!RevalidateCrop(proof,saveId,bindings,find))return false;
        if(!RevalidateOutputSlots(proof,saveId,find))return false;
        if(proof.TraitPlanner!=null&&
            !HostMarketPricing.SameGeneticRecord(proof.TraitRecord,find(proof.Evidence.MaterialId)?.Record))
            return false;
        return RevalidateOrdinaryOutputs(proof,bindings);
    }

    /// <summary>
    /// 复用同一次同步收获操作中已观察的库存快照，仅对受影响槽位做实际物理重读。
    /// 调用方保证从初始扫描到本检查之间没有让出主线程、没有其他实体写入；Crop 本身由
    /// RevalidateCrop 重新计算指纹，若无法证明地址/绑定一致则直接拒绝。
    /// </summary>
    private static bool RevalidateOutputSlots(SmapiHarvestSlotProof proof,string saveId,
        Func<string,TrackedMaterial?> find)
    {
        string playerContainer="player:"+proof.Player.UniqueMultiplayerID.ToString(CultureInfo.InvariantCulture);
        foreach(var slot in proof.OutputSlots)
        {
            if(slot==null||slot.Address==null)return false;
            if(proof.IsJunimoRoute)
            {
                if(!HostInventoryAddressEvidence.TryStockSlot(slot.Address,out var kind,out var owner,out int slotIndex)||
                    kind!="junimo-hut"||owner!=proof.JunimoHutOwner||
                    !SmapiContainerDiscovery.JunimoHutSlotEmpty(owner,slotIndex))return false;
            }
            else if(slot.IsGround)
            {
                if(!HostGroundSlotAddress.TryParse(slot.Address,out var name,out _)||
                    name!=proof.Location.NameOrUniqueName||
                    !SmapiGroundInventoryScanner.MatchesAddress(slot.Address,false,proof.Player))return false;
            }
            else
            {
                if(slot.Slot<0||slot.Slot>=proof.Player.Items.Count||
                    slot.Address!=new InventoryAddress(SmapiInventoryScanner.AdapterId,playerContainer,
                        slot.Slot.ToString(CultureInfo.InvariantCulture)))return false;
                if(slot.Merge)
                {
                    if(!ValidateReservedMergeTarget(proof.Player,slot.Slot,slot,saveId,find))return false;
                }
                else if(proof.Player.Items[slot.Slot]!=null)return false;
            }
        }
        if(proof.OffspringSlot is { } seed)
        {
            if(seed.Merge)return false;
            var id=PollinationOffspringRegistration.MaterialId(proof.Evidence.MaterialId,proof.Evidence.MaturityCycle);
            if(proof.IsJunimoRoute)
            {
                if(seed.Quality!=0||seed.IsGround||
                    !HostInventoryAddressEvidence.TryStockSlot(seed.Address,out var kind,out var owner,out int seedSlot)||
                    kind!="junimo-hut"||owner!=proof.JunimoHutOwner||
                    !SmapiContainerDiscovery.JunimoHutSlotEmpty(owner,seedSlot)||
                    proof.OutputSlots.Any(slot=>slot.Address==seed.Address))return false;
            }
            else if(seed.Quality!=0||!seed.IsGround||
                seed.Address!=HostGroundSlotAddress.Create(proof.Location.NameOrUniqueName,id)||
                !SmapiGroundInventoryScanner.MatchesAddress(seed.Address,false,proof.Player))return false;
        }
        return true;
    }

    /// <summary>为原版未绑定副产物保留独立地面实体。</summary>
    internal static SmapiHarvestSlotProof? ReserveOrdinaryOutputs(SmapiHarvestSlotProof proof,
        SpeciesBindings bindings,IReadOnlyList<Item> items)
    {
        if(proof==null||bindings==null||items==null||proof.OrdinaryOutputs.Count!=0||
            items.Count!=(proof.OrdinarySideProductId==null?0:1)||
            items.Any(item=>item==null||item.QualifiedItemId!=proof.OrdinarySideProductId||
                item.Stack!=1||item is not StardewValley.Object obj||obj.Quality!=0))return null;
        var outputs=new List<SmapiOrdinaryHarvestOutputSlot>();
        foreach(var item in items)
        {
            if(item==null||bindings.Find("stardew",item.QualifiedItemId,MaterialRoles.Item)!=null||
                outputs.Any(x=>ReferenceEquals(x.Item,item))||
                SmapiGroundSlotMutation.ReserveOrdinaryOutput(proof.Player,proof.Location,
                    proof.Tile*64f+new Vector2(32f,32f),item,proof.Evidence.SaveId,()=>true,
                    requireCurrentLocation:!proof.IsJunimoRoute)==null)return null;
            var address=HostOrdinaryHarvestOutputEvidence.CreateGroundAddress(proof.Location.NameOrUniqueName,
                proof.Evidence.MaterialId,proof.Evidence.MaturityCycle,item.QualifiedItemId);
            outputs.Add(new(-1,item,new(address,item.QualifiedItemId,item.Stack,
                SmapiItemFingerprint.Compute(item))));
        }
        return proof with {OrdinaryOutputs=Array.AsReadOnly(outputs.ToArray())};
    }

    internal static bool RevalidateOrdinaryOutputs(SmapiHarvestSlotProof proof,SpeciesBindings bindings)
    {
        if(proof.OrdinaryOutputs==null||
            proof.OrdinaryOutputs.Count!=(proof.OrdinarySideProductId==null?0:1))return false;
        var instances=new HashSet<Item>(ReferenceEqualityComparer.Instance);
        foreach(var output in proof.OrdinaryOutputs)
        {
            if(output==null||output.Item==null||output.Evidence==null||
                output.Evidence.QualifiedItemId!=proof.OrdinarySideProductId||
                output.Evidence.Quantity!=1||output.Item is not StardewValley.Object obj||obj.Quality!=0||
                !instances.Add(output.Item)||output.Slot!=-1||
                output.Evidence.Address!=HostOrdinaryHarvestOutputEvidence.CreateGroundAddress(
                    proof.Location.NameOrUniqueName,proof.Evidence.MaterialId,proof.Evidence.MaturityCycle,
                    output.Evidence.QualifiedItemId)||
                output.Item.QualifiedItemId!=output.Evidence.QualifiedItemId||
                output.Item.Stack!=output.Evidence.Quantity||
                SmapiItemFingerprint.Compute(output.Item)!=output.Evidence.Fingerprint||
                output.Item.modData.ContainsKey(SmapiMaterialBinding.Key)||
                bindings.Find("stardew",output.Item.QualifiedItemId,MaterialRoles.Item)!=null||
                SmapiGroundSlotMutation.ReserveOrdinaryOutput(proof.Player,proof.Location,
                    proof.Tile*64f+new Vector2(32f,32f),output.Item,proof.Evidence.SaveId,()=>true,
                    requireCurrentLocation:!proof.IsJunimoRoute)==null)return false;
        }
        return true;
    }

    /// <summary>授粉子代属于附加交付，预留独立地面材料地址，不占用首件手摘物品的背包槽。</summary>
    internal static SmapiHarvestOutputSlot? ReserveOffspringSlot(SmapiHarvestSlotProof proof)
    {
        if(proof==null||proof.OffspringSlot!=null||!Context.IsMainPlayer||
            !ReferenceEquals(proof.Player,Game1.player))return null;
        if(proof.IsJunimoRoute)
        {
            if(proof.JunimoHutOwner==null)return null;
            var used=proof.AllOutputSlots.Select(slot=>slot.Address).ToHashSet();
            var target=SmapiContainerDiscovery.FindJunimoHutTarget(proof.JunimoHutOwner);
            if(target==null||!target.Available())return null;
            for(int index=0;index<target.Capacity;index++)
            {
                if(index<target.Items.Count&&target.Items[index]!=null)continue;
                var address=HostInventoryAddressEvidence.StockSlot("junimo-hut",
                    proof.JunimoHutOwner,index);
                if(used.Contains(address))continue;
                return new SmapiHarvestOutputSlot(address,index,0);
            }
            return null;
        }
        var id=PollinationOffspringRegistration.MaterialId(proof.Evidence.MaterialId,proof.Evidence.MaturityCycle);
        var groundAddress=HostGroundSlotAddress.Create(proof.Location.NameOrUniqueName,id);
        return !proof.OutputSlots.Any(slot=>slot.Address==groundAddress)&&
            SmapiGroundInventoryScanner.MatchesAddress(groundAddress,false,proof.Player)
            ?new SmapiHarvestOutputSlot(groundAddress,-1,0):null;
    }

    private static Item? CreateOutputProbeItem(GeneticsCore? core,GeneticRecord record,
        string harvestObjectId,int quality,bool flower,Func<string,TrackedMaterial?> find)
    {
        try
        {
            Item? item=ItemRegistry.Create(harvestObjectId,1,quality);
            if(item==null||item.QualifiedItemId!=harvestObjectId)return null;
            if(!flower)return item;
            if(core==null||string.IsNullOrWhiteSpace(record.MaterialId))return null;
            var plan=new PhenotypeEffectPlanning(core.Phenotypes,core.Effects)
                .PlanHarvest(record.MaterialId,FlowerColorSelection.Trigger,find);
            var color=plan==null?null:FlowerColorSelection.Select(plan);
            if(color==null||item is not StardewValley.Object obj)return null;
            var colored=new ColoredObject(obj.ItemId,1,new Color(color.Red,color.Green,color.Blue))
            {
                Quality=quality
            };
            return colored.QualifiedItemId==harvestObjectId?colored:null;
        }
        catch(Exception){return null;}
    }

    private static bool TrySelectMergeTarget(Farmer player,int index,Item targetItem,Item probe,
        GeneticRecord sourceRecord,int quality,string saveId,Func<string,TrackedMaterial?> find,
        MaterialMergeService merge,string playerContainer,out SmapiHarvestOutputSlot? output)
    {
        output=null;
        if(targetItem==null||!SmapiBatchHook.IsManaged(targetItem)||SmapiBatchHook.IsCarrier(targetItem)||
            targetItem.Stack<=0||targetItem.Stack>=targetItem.maximumStackSize()||
            !targetItem.modData.TryGetValue(SmapiMaterialBinding.Key,out var targetRaw)||
            !MaterialBindingCodec.TryDecode(targetRaw,out var targetBinding)||targetBinding==null||
            targetBinding.SaveId!=saveId)return false;
        var targetTracked=find(targetBinding.MaterialId);
        if(targetTracked==null||targetTracked.State!="core.active"||
            targetTracked.Quantity!=targetItem.Stack||
            targetTracked.Record.MaterialId!=targetBinding.MaterialId||
            targetTracked.Record.Material.Kind!=GeneticMaterialKind.Individual)return false;
        if(!HostStackContract.IsMergeCompatible(SmapiItemFingerprint.View(probe),
            SmapiItemFingerprint.View(targetItem),
            SmapiBatchHook.VanillaCompatible(targetItem,probe)))return false;
        if(!merge.Prepare(sourceRecord,targetTracked.Record,MergePolicy.SameGenotype,
            "harvest-merge-check").Allowed)return false;
        if(targetItem.maximumStackSize()-targetItem.Stack<=0)return false;
        output=new SmapiHarvestOutputSlot(new(SmapiInventoryScanner.AdapterId,playerContainer,
            index.ToString(CultureInfo.InvariantCulture)),index,quality)
        {
            Merge=true,
            PreviousMaterialId=targetBinding.MaterialId,
            PreviousQuantity=targetItem.Stack,
            PreviousPhysicalFingerprint=SmapiItemFingerprint.Compute(targetItem),
            PreviousBindingRaw=targetRaw
        };
        return true;
    }

    private static bool ValidateReservedMergeTarget(Farmer player,int slot,SmapiHarvestOutputSlot reserved,
        string saveId,Func<string,TrackedMaterial?> find)
    {
        if(string.IsNullOrWhiteSpace(reserved.PreviousMaterialId)||reserved.PreviousQuantity<=0||
            string.IsNullOrWhiteSpace(reserved.PreviousPhysicalFingerprint)||
            string.IsNullOrWhiteSpace(reserved.PreviousBindingRaw)||
            string.IsNullOrWhiteSpace(reserved.MergedMaterialId)||
            string.IsNullOrWhiteSpace(reserved.MixedFamilyId))return false;
        if(slot<0||slot>=player.Items.Count||player.Items[slot] is not Item item||
            item.Stack!=reserved.PreviousQuantity||item.Stack>=item.maximumStackSize()||
            SmapiItemFingerprint.Compute(item)!=reserved.PreviousPhysicalFingerprint||
            !item.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw)||
            raw!=reserved.PreviousBindingRaw||
            !MaterialBindingCodec.TryDecode(raw,out var binding)||binding==null||
            binding.SaveId!=saveId||binding.MaterialId!=reserved.PreviousMaterialId)return false;
        var tracked=find(reserved.PreviousMaterialId);
        return tracked!=null&&tracked.State=="core.active"&&
            tracked.Quantity==reserved.PreviousQuantity&&
            tracked.Record.MaterialId==reserved.PreviousMaterialId&&
            tracked.Record.Material.Kind==GeneticMaterialKind.Individual;
    }

    internal static bool IsSupportedRoute(Crop crop,Farmer player,bool forced,bool junimo=false)
    {
        bool scythe=player.CurrentTool is MeleeWeapon weapon&&weapon.isScythe();
        var method=crop.GetHarvestMethod();
        if(method!=HarvestMethod.Grab&&method!=HarvestMethod.Scythe)return false;
        if(junimo)return !forced;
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

    private static string Fingerprint(GameLocation location,HoeDirt dirt,Crop crop,int quantity,int regrowDays,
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
            HarvestQuantity=quantity,HarvestQuality=harvest.Quality,
            MaximumStackSize=harvest.MaximumStackSize,OrdinarySideProductId=harvest.OrdinarySideProductId
        });
        return Convert.ToHexString(SHA256.HashData(payload));
    }

}
