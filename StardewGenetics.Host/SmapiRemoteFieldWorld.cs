using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using HarmonyLib;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.GameData.Crops;
using StardewValley.Objects;
using StardewValley.TerrainFeatures;
using StardewValley.Tools;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Runtime;

namespace StardewGenetics.Host;

/// <summary>
/// Host 侧普通田间生命周期 SMAPI 适配：只读观察真实远端玩家/地图/作物/地面掉落，
/// 并在 Host 权威字段上应用可补偿的精确实体变更。真实写入门禁关闭时不由此路径签发或执行。
/// </summary>
internal sealed class SmapiRemoteFieldWorld : IHostRemoteFieldWorld
{
    private readonly GeneticsCore core;
    private readonly HostSaveSession session;
    private readonly Func<HoeDirt,Crop,bool>? ensureHarvestCycle;

    internal sealed class PlantSiteToken
    {
        internal readonly GameLocation Location;
        internal readonly HoeDirt Dirt;
        internal PlantSiteToken(GameLocation location,HoeDirt dirt)
        {Location=location;Dirt=dirt;}
    }

    internal sealed class CropToken
    {
        internal readonly GameLocation Location;
        internal readonly HoeDirt Dirt;
        internal readonly Crop Crop;
        internal readonly Farmer Player;
        internal CropToken(GameLocation location,HoeDirt dirt,Crop crop,Farmer player)
        {Location=location;Dirt=dirt;Crop=crop;Player=player;}
    }

    internal sealed class GroundToken
    {
        internal readonly GameLocation Location;
        internal readonly Debris Debris;
        internal readonly Item Item;
        internal GroundToken(GameLocation location,Debris debris,Item item)
        {Location=location;Debris=debris;Item=item;}
    }

    internal SmapiRemoteFieldWorld(GeneticsCore core,HostSaveSession session,
        Func<HoeDirt,Crop,bool>? ensureHarvestCycle=null)
    {
        this.core=core??throw new ArgumentNullException(nameof(core));
        this.session=session??throw new ArgumentNullException(nameof(session));
        this.ensureHarvestCycle=ensureHarvestCycle;
    }

    public RemoteFieldPlayerSnapshot? ObservePlayer(long actor)
    {
        if(!Context.IsMainPlayer||Context.ScreenId!=0||!Context.IsWorldReady)return null;
        var player=SmapiRemoteInventoryObservation.Resolve(actor);
        if(player==null||player.Items==null||player.currentLocation==null)return null;
        var items=player.Items;
        if(items.Count is <1 or >RemoteInventoryView.MaxSlots)return null;
        var slots=new List<RemoteFieldSlotObservation>(items.Count);
        for(int i=0;i<items.Count;i++)
        {
            var item=items[i];
            if(item==null)
            {
                slots.Add(new(i,null,0,null,null,null,null,0,null));
                continue;
            }
            slots.Add(new(i,
                item.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw)?raw:null,
                item.Stack,SmapiItemFingerprint.Compute(item),SmapiItemFingerprint.Compute(item,true),
                item.QualifiedItemId,item.ItemId,
                item is StardewValley.Object obj?obj.Category:0,
                item is ColoredObject colored?colored.color.Value.PackedValue:null));
        }
        var tool=player.CurrentTool;
        bool scythe=tool is MeleeWeapon weapon&&weapon.isScythe();
        bool destructive=tool!=null&&tool.isHeavyHitter()&&tool is not Hoe&&tool is not MeleeWeapon;
        return new(actor,true,player.currentLocation.NameOrUniqueName,
            (int)player.Tile.X,(int)player.Tile.Y,tool?.QualifiedItemId??"",scythe,destructive,
            Array.AsReadOnly(slots.ToArray()),player);
    }

    public RemoteFieldPlantSiteSnapshot? ObservePlantSite(string locationName,int tileX,int tileY)
    {
        if(!Context.IsMainPlayer||!Context.IsWorldReady||tileX<0||tileY<0)
            return new(false,locationName,tileX,tileY,false,false,false,false,null);
        var location=FindLoadedLocation(locationName);
        if(location==null)
            return new(false,locationName,tileX,tileY,false,false,false,false,null);
        var tile=new Vector2(tileX,tileY);
        bool exists=location.terrainFeatures.TryGetValue(tile,out var feature)&&feature!=null;
        if(!exists||feature is not HoeDirt dirt)
            return new(true,locationName,tileX,tileY,true,exists,false,
                feature is HoeDirt d&&d.crop!=null,null);
        string fingerprint=DirtFingerprint(location,tileX,tileY,dirt);
        return new(true,locationName,tileX,tileY,true,true,true,dirt.crop!=null,
            fingerprint,new PlantSiteToken(location,dirt));
    }

    public RemoteFieldCropSnapshot? ObserveCrop(long actor,string locationName,int tileX,int tileY,
        bool forcedScythe=false)
    {
        if(!Context.IsMainPlayer||!Context.IsWorldReady||tileX<0||tileY<0)return null;
        var location=FindLoadedLocation(locationName);
        var player=SmapiRemoteInventoryObservation.Resolve(actor);
        if(location==null||player==null)return null;
        var tile=new Vector2(tileX,tileY);
        if(!location.terrainFeatures.TryGetValue(tile,out var feature)||feature is not HoeDirt dirt||
            dirt.crop is not Crop crop||!ReferenceEquals(dirt.Location,location)||
            !ReferenceEquals(crop.Dirt,dirt)||!ReferenceEquals(crop.currentLocation,location)||
            crop.tilePosition!=tile||!ReferenceEquals(location.terrainFeatures[tile],dirt))
            return new(false,locationName,tileX,tileY,true,true,feature is HoeDirt,false,
                null,null,null,null,null,-1,false,false,false,0,false,false,0,0,0,null);
        string? raw=crop.modData.TryGetValue(SmapiMaterialBinding.Key,out var binding)?binding:null;
        string seedId=crop.netSeedIndex.Value;
        string harvestId="(O)"+crop.indexOfHarvest.Value;
        string fingerprint=SmapiCropInventoryScanner.Fingerprint(location,tileX,tileY,seedId,crop);
        string? speciesId=core.Bindings.Find("stardew",seedId,MaterialRoles.Plant)?.SpeciesId;
        string saveId=session.Store.Read().SaveId;
        long cycle=-1;
        if(raw!=null&&MaterialBindingCodec.TryDecode(raw,out var decoded)&&decoded!=null&&
            decoded.SaveId==saveId&&
            crop.modData.TryGetValue(SmapiMaturityCycleStateCodec.Key,out var markerRaw))
            SmapiMaturityCycleStateCodec.TryReadCurrent(markerRaw,saveId,decoded.MaterialId,out cycle);
        if(speciesId==null&&raw!=null&&MaterialBindingCodec.TryDecode(raw,out var b)&&b!=null)
        {
            var snapshot=session.Store.Read();
            if(core.TryRestoreSave(saveId,snapshot,out var state)&&state!=null)
                speciesId=state.Lifecycle.Find(b.MaterialId)?.Record.Material.Identity.SpeciesId;
        }
        int regrowDays=crop.GetData()?.RegrowDays??-1;
        int quantity=0,quality=0,maxStack=0;
        string? sideProduct=null;
        if(SmapiVanillaHarvestCalculator.TryCalculate(crop,dirt,player,out var harvest,forcedScythe)&&
            harvest!=null)
        {
            quantity=harvest.Quantity;quality=harvest.Quality;
            maxStack=harvest.MaximumStackSize;sideProduct=harvest.OrdinarySideProductId;
        }
        bool valid=raw!=null&&seedId.Length>0&&crop.indexOfHarvest.Value.Length>0&&
            speciesId!=null;
        return new(valid,locationName,tileX,tileY,true,true,true,true,raw,fingerprint,
            seedId,speciesId,harvestId,cycle,crop.dead.Value,SmapiMaturityHook.IsMature(crop),
            regrowDays>0,regrowDays,crop.programColored.Value,
            crop.GetHarvestMethod()==HarvestMethod.Scythe,
            quantity,quality,maxStack,sideProduct,new CropToken(location,dirt,crop,player));
    }

    public RemoteFieldGroundSnapshot? ObserveGround(string locationName,string materialId)
    {
        if(!Context.IsMainPlayer||!Context.IsWorldReady||string.IsNullOrWhiteSpace(materialId))
            return null;
        var location=FindLoadedLocation(locationName);
        if(location==null)return null;
        string saveId=session.Store.Read().SaveId;
        Debris? match=null;
        Item? matchItem=null;
        foreach(var debris in location.debris)
        {
            if(debris?.item is not Item item)continue;
            if(!item.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw)||
                !MaterialBindingCodec.TryDecode(raw,out var binding)||binding==null||
                binding.SaveId!=saveId||binding.MaterialId!=materialId)continue;
            if(match!=null)return null;
            match=debris;matchItem=item;
        }
        if(match==null||matchItem==null)return null;
        string? rawBinding=matchItem.modData.TryGetValue(SmapiMaterialBinding.Key,out var rawValue)
            ?rawValue:null;
        if(rawBinding==null)return null;
        return new(true,locationName,materialId,rawBinding,matchItem.Stack,
            SmapiItemFingerprint.Compute(matchItem),SmapiItemFingerprint.Compute(matchItem,true),
            matchItem.QualifiedItemId,matchItem.ItemId,
            matchItem is StardewValley.Object obj?obj.Category:0,
            matchItem is ColoredObject colored?colored.color.Value.PackedValue:null,
            match.isEssentialItem(),new GroundToken(location,match,matchItem));
    }

    public bool GroundSlotAvailable(InventoryAddress address)
    {
        if(address==null)return false;
        string locationName;
        if(HostGroundSlotAddress.TryParse(address,out var name,out var materialId))
            locationName=name;
        else if(HostOrdinaryHarvestOutputEvidence.IsGroundAddress(address)&&
            address.ContainerId.StartsWith("location:",StringComparison.Ordinal))
        {
            try{locationName=Uri.UnescapeDataString(address.ContainerId["location:".Length..]);}
            catch{return false;}
            materialId="";
        }
        else return false;
        var location=FindLoadedLocation(locationName);
        if(location==null)return false;
        if(materialId.Length==0)return true;
        string saveId=session.Store.Read().SaveId;
        foreach(var debris in location.debris)
        {
            if(debris?.item is not Item item)continue;
            if(!item.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw)||
                !MaterialBindingCodec.TryDecode(raw,out var binding)||binding==null)continue;
            if(binding.SaveId==saveId&&binding.MaterialId==materialId)return false;
        }
        return true;
    }

    public bool EnsureHarvestCycle(long actor,RemoteFieldCropSnapshot crop)
    {
        if(crop?.WorldToken is not CropToken token)return false;
        if(ensureHarvestCycle==null)return true;
        try
        {
            if(!IsLoadedLocation(token.Location)||
                !token.Location.terrainFeatures.TryGetValue(token.Dirt.Tile,out var feature)||
                feature is not HoeDirt dirt||!ReferenceEquals(dirt,token.Dirt)||
                !ReferenceEquals(token.Dirt.crop,token.Crop)||
                !ReferenceEquals(token.Crop.Dirt,token.Dirt)||
                token.Player.UniqueMultiplayerID!=actor)
                return false;
            return ensureHarvestCycle(dirt,token.Crop);
        }
        catch
        {
            return false;
        }
    }

    public IRemoteFieldDriver CreateDriver(RemoteFieldMutationPlan plan)
        =>new Driver(plan,core,session);

    private static GameLocation? FindLoadedLocation(string name)
    {
        var seen=new HashSet<GameLocation>(ReferenceEqualityComparer.Instance);
        var matches=new List<GameLocation>();
        foreach(var location in Game1.locations)
            if(location!=null&&seen.Add(location)&&location.NameOrUniqueName==name)
                matches.Add(location);
        if(Game1.currentLocation!=null&&seen.Add(Game1.currentLocation)&&
            Game1.currentLocation.NameOrUniqueName==name)matches.Add(Game1.currentLocation);
        return matches.Count==1?matches[0]:null;
    }

    private static bool IsLoadedLocation(GameLocation location)
    {
        if(location==null)return false;
        var seen=new HashSet<GameLocation>(ReferenceEqualityComparer.Instance);
        int count=0;
        foreach(var candidate in Game1.locations.Append(Game1.currentLocation))
            if(candidate!=null&&seen.Add(candidate)&&candidate.NameOrUniqueName==location.NameOrUniqueName)
            {
                if(!ReferenceEquals(candidate,location))return false;
                count++;
            }
        return count==1;
    }

    private static string DirtFingerprint(GameLocation location,int tileX,int tileY,HoeDirt dirt)
    {
        var dirtData=dirt.modData.Pairs.OrderBy(pair=>pair.Key,StringComparer.Ordinal)
            .Select(pair=>new[]{pair.Key,pair.Value}).ToArray();
        var payload=JsonSerializer.SerializeToUtf8Bytes(new
        {
            Location=location.NameOrUniqueName,TileX=tileX,TileY=tileY,
            State=dirt.state.Value,Fertilizer=dirt.fertilizer.Value,ModData=dirtData
        });
        return Convert.ToHexString(SHA256.HashData(payload));
    }

    private static IReadOnlyDictionary<string,string> CopyModData(Crop crop)
        =>new Dictionary<string,string>(crop.modData.Pairs.ToDictionary(pair=>pair.Key,
            pair=>pair.Value,StringComparer.Ordinal),StringComparer.Ordinal);

    private static bool ModDataMatches(IReadOnlyDictionary<string,string> expected,Crop crop,
        string? extraKey=null,string? extraValue=null)
    {
        var actual=crop.modData.Pairs.ToDictionary(pair=>pair.Key,pair=>pair.Value,StringComparer.Ordinal);
        if(extraKey!=null&&(!actual.TryGetValue(extraKey,out var value)||value!=extraValue))return false;
        foreach(var pair in expected)
            if(!actual.TryGetValue(pair.Key,out var actualValue)||actualValue!=pair.Value)return false;
        return actual.Count==expected.Count+(extraKey==null?0:expected.ContainsKey(extraKey)?0:1);
    }

    private static FlowerColor? ColorOf(uint? packed)
        =>packed is { } value
            ?new FlowerColor((byte)(value&0xFF),(byte)((value>>8)&0xFF),(byte)((value>>16)&0xFF))
            :null;

    private sealed class Driver : IRemoteFieldDriver
    {
        private sealed record CreatedDebris(Debris Debris,Item Item,string Fingerprint,
            string StableFingerprint,string? MaterialId);
        private readonly RemoteFieldMutationPlan plan;
        private readonly GeneticsCore core;
        private readonly HostSaveSession session;
        private bool applied;
        private PlantSiteToken? plantSite;
        private Crop? plantCrop;
        private int plantDirtState;
        private string? plantFertilizer;
        private int plantPaddy;
        private uint plantSeedsSown;
        private IReadOnlyDictionary<string,string>? plantOriginalModData;
        private string? plantBinding;
        private CropToken? cropToken;
        private int cropOriginalPaddy;
        private bool cropOriginalFullyGrown;
        private int cropOriginalDay;
        private int cropOriginalPhase;
        private IReadOnlyDictionary<string,string>? cropOriginalModData;
        private readonly List<CreatedDebris> createdGround=new();
        private readonly List<CreatedDebris> createdOrdinary=new();
        private GroundToken? groundToken;

        internal Driver(RemoteFieldMutationPlan plan,GeneticsCore core,HostSaveSession session)
        {this.plan=plan;this.core=core;this.session=session;}

        public RemoteFieldMutationStatus ApplyHostField()
        {
            try
            {
                var status=plan.Operation switch
                {
                    HostRemoteFieldOperations.Plant=>ApplyPlant(),
                    HostRemoteFieldOperations.Harvest=>ApplyHarvest(),
                    HostRemoteFieldOperations.Remove=>ApplyRemove(),
                    HostRemoteFieldOperations.GroundPickup=>ApplyGround(),
                    HostRemoteFieldOperations.GroundDestroy=>ApplyGround(),
                    _=>RemoteFieldMutationStatus.Rejected
                };
                if(status==RemoteFieldMutationStatus.Rejected)
                    return TryRollbackHost()?RemoteFieldMutationStatus.Rejected:
                        RemoteFieldMutationStatus.RecoveryRequired;
                if(status==RemoteFieldMutationStatus.Applied)applied=true;
                return status;
            }
            catch
            {
                return TryRollbackHost()?RemoteFieldMutationStatus.Rejected:
                    RemoteFieldMutationStatus.RecoveryRequired;
            }
        }

        public bool VerifyHostAfter()
        {
            if(!applied)return false;
            try
            {
                return plan.Operation switch
                {
                    HostRemoteFieldOperations.Plant=>VerifyPlantAfter(),
                    HostRemoteFieldOperations.Harvest=>VerifyHarvestAfter(),
                    HostRemoteFieldOperations.Remove=>VerifyRemoveAfter(),
                    HostRemoteFieldOperations.GroundPickup=>VerifyGroundAfter(),
                    HostRemoteFieldOperations.GroundDestroy=>VerifyGroundAfter(),
                    _=>false
                };
            }
            catch{return false;}
        }

        public bool TryRollbackHost()
        {
            try
            {
                return plan.Operation switch
                {
                    HostRemoteFieldOperations.Plant=>RollbackPlant(),
                    HostRemoteFieldOperations.Harvest=>RollbackHarvest(),
                    HostRemoteFieldOperations.Remove=>RollbackRemove(),
                    HostRemoteFieldOperations.GroundPickup=>RollbackGround(),
                    HostRemoteFieldOperations.GroundDestroy=>RollbackGround(),
                    _=>false
                };
            }
            catch{return false;}
        }

        public bool Complete()=>true;

        private RemoteFieldMutationStatus ApplyPlant()
        {
            if(plan.Site?.WorldToken is not PlantSiteToken site||!IsLoadedLocation(site.Location)||
                !site.Location.terrainFeatures.TryGetValue(new Vector2(plan.TileX,plan.TileY),out var feature)||
                !ReferenceEquals(feature,site.Dirt)||site.Dirt.crop!=null||
                plan.Player.WorldToken is not Farmer player||
                player.UniqueMultiplayerID!=plan.Player.Actor||
                player.currentLocation?.NameOrUniqueName!=plan.Location)
                return RemoteFieldMutationStatus.Rejected;
            if(DirtFingerprint(site.Location,plan.TileX,plan.TileY,site.Dirt)!=plan.Site.DirtFingerprint)
                return RemoteFieldMutationStatus.Rejected;
            if(string.IsNullOrWhiteSpace(plan.MaterialId)||string.IsNullOrWhiteSpace(plan.SeedItemId)||
                string.IsNullOrWhiteSpace(plan.SpeciesId))return RemoteFieldMutationStatus.Rejected;
            var material=plan.Candidate(plan.MaterialId);
            if(material==null||material.State!="core.active"||material.Quantity!=1||
                material.Record.Material.Kind!=GeneticMaterialKind.Individual||
                material.Record.Material.Identity.SpeciesId!=plan.SpeciesId)
                return RemoteFieldMutationStatus.Rejected;
            string binding=MaterialBindingCodec.Encode(new(1,plan.SaveId,plan.MaterialId));
            if(MaterialBindingCodec.Resolve(binding,plan.SaveId,1,plan.Candidate,
                plan.SpeciesId,GeneticMaterialKind.Individual).Status!=MaterialBindingStatus.Resolved)
                return RemoteFieldMutationStatus.Rejected;

            plantSite=site;
            plantDirtState=site.Dirt.state.Value;
            plantFertilizer=site.Dirt.fertilizer.Value;
            plantPaddy=site.Dirt.nearWaterForPaddy.Value;
            plantSeedsSown=Game1.stats.SeedsSown;
            plantBinding=binding;
            bool planted=site.Dirt.plant(plan.SeedItemId,player,false);
            var crop=site.Dirt.crop;
            if(crop!=null)
            {
                plantCrop=crop;
                plantOriginalModData=CopyModData(crop);
            }
            if(!planted||crop==null)return RemoteFieldMutationStatus.Rejected;
            if(crop.netSeedIndex.Value!=plan.SeedItemId)return RemoteFieldMutationStatus.Rejected;
            crop.modData[SmapiMaterialBinding.Key]=binding;
            if(crop.modData[SmapiMaterialBinding.Key]!=binding)return RemoteFieldMutationStatus.Rejected;
            return RemoteFieldMutationStatus.Applied;
        }

        private bool VerifyPlantAfter()
        {
            if(plantSite==null||plantCrop==null||plantBinding==null)return false;
            if(!IsLoadedLocation(plantSite.Location))return false;
            if(!plantSite.Location.terrainFeatures.TryGetValue(new Vector2(plan.TileX,plan.TileY),out var feature)||
                !ReferenceEquals(feature,plantSite.Dirt)||
                !ReferenceEquals(plantSite.Dirt.crop,plantCrop)||
                plantCrop.netSeedIndex.Value!=plan.SeedItemId)
                return false;
            return plantCrop.modData.TryGetValue(SmapiMaterialBinding.Key,out var binding)&&
                binding==plantBinding;
        }

        private bool RollbackPlant()
        {
            if(plantSite==null)return true;
            if(!IsLoadedLocation(plantSite.Location))return false;
            if(!plantSite.Location.terrainFeatures.TryGetValue(new Vector2(plan.TileX,plan.TileY),out var feature)||
                !ReferenceEquals(feature,plantSite.Dirt))return false;
            var dirt=plantSite.Dirt;
            if(dirt.crop!=null)
            {
                if(plantCrop==null||!ReferenceEquals(dirt.crop,plantCrop))return false;
                if(plantOriginalModData!=null)
                {
                    bool withBinding=plantBinding!=null&&
                        ModDataMatches(plantOriginalModData,plantCrop,SmapiMaterialBinding.Key,plantBinding);
                    bool withoutBinding=ModDataMatches(plantOriginalModData,plantCrop);
                    if(!withBinding&&!withoutBinding)return false;
                    plantCrop.modData.Remove(SmapiMaterialBinding.Key);
                    if(!ModDataMatches(plantOriginalModData,plantCrop))return false;
                }
                dirt.crop=null;
            }
            dirt.state.Value=plantDirtState;
            dirt.fertilizer.Value=plantFertilizer;
            dirt.nearWaterForPaddy.Value=plantPaddy;
            Game1.stats.SeedsSown=plantSeedsSown;
            dirt.updateNeighbors();
            plantCrop=null;
            return dirt.crop==null&&dirt.state.Value==plantDirtState&&
                dirt.fertilizer.Value==plantFertilizer&&dirt.nearWaterForPaddy.Value==plantPaddy&&
                Game1.stats.SeedsSown==plantSeedsSown;
        }

        private RemoteFieldMutationStatus ApplyHarvest()
        {
            if(plan.Crop?.WorldToken is not CropToken token||!CropTokenMatches(token,plan))
                return RemoteFieldMutationStatus.Rejected;
            cropToken=token;
            cropOriginalPaddy=token.Dirt.nearWaterForPaddy.Value;
            cropOriginalFullyGrown=token.Crop.fullyGrown.Value;
            cropOriginalDay=token.Crop.dayOfCurrentPhase.Value;
            cropOriginalPhase=token.Crop.currentPhase.Value;
            cropOriginalModData=CopyModData(token.Crop);
            if(plan.GroundOutputs==null||plan.OrdinaryOutput!=null&&plan.OrdinaryOutput.Quantity<1)
                return RemoteFieldMutationStatus.Rejected;
            var origin=new Vector2(plan.TileX*64f+32f,plan.TileY*64f+32f);
            foreach(var output in plan.GroundOutputs)
            {
                if(output==null||!HostGroundSlotAddress.TryParse(output.Address,out var name,out var id)||
                    name!=plan.Location||id!=output.MaterialId)return RemoteFieldMutationStatus.Rejected;
                var material=plan.Candidate(output.MaterialId);
                if(material==null||material.State!="core.active"||material.Quantity!=output.Quantity||
                    material.Record.Material.Kind!=GeneticMaterialKind.Individual||
                    material.Record.Material.Identity.SpeciesId!=plan.SpeciesId)
                    return RemoteFieldMutationStatus.Rejected;
                var item=SmapiGeneticItemFactory.Create(output.QualifiedItemId,plan.SaveId,
                    new GeneticInventorySlot(output.Address,output.MaterialId,output.Quantity),
                    core.Bindings,plan.Candidate,ColorOf(output.PackedColor),output.Quality);
                if(item==null||item.Stack!=output.Quantity||item.QualifiedItemId!=output.QualifiedItemId)
                    return RemoteFieldMutationStatus.Rejected;
                string expectedStable=RemoteFieldStableFingerprint.ComputeItem(
                    output.QualifiedItemId,output.Quality,output.PackedColor);
                string stable=SmapiItemFingerprint.Compute(item,true);
                if(stable!=expectedStable)return RemoteFieldMutationStatus.Rejected;
                var debris=new Debris(item,origin);
                if(debris.isEssentialItem())return RemoteFieldMutationStatus.Rejected;
                token.Location.debris.Add(debris);
                createdGround.Add(new CreatedDebris(debris,item,SmapiItemFingerprint.Compute(item),
                    stable,output.MaterialId));
            }
            if(plan.OrdinaryOutput is { } ordinary)
            {
                if(!HostOrdinaryHarvestOutputEvidence.IsGroundAddress(ordinary.Address)||
                    !TryGetGroundLocationName(ordinary.Address,out var ordinaryLocation)||
                    ordinaryLocation!=plan.Location)return RemoteFieldMutationStatus.Rejected;
                var item=ItemRegistry.Create(ordinary.QualifiedItemId,ordinary.Quantity,0);
                if(item==null||item.Stack!=ordinary.Quantity||item.QualifiedItemId!=ordinary.QualifiedItemId||
                    item.modData.ContainsKey(SmapiMaterialBinding.Key))
                    return RemoteFieldMutationStatus.Rejected;
                var debris=new Debris(item,origin);
                if(debris.isEssentialItem())return RemoteFieldMutationStatus.Rejected;
                token.Location.debris.Add(debris);
                createdOrdinary.Add(new CreatedDebris(debris,item,SmapiItemFingerprint.Compute(item),
                    SmapiItemFingerprint.Compute(item,true),null));
            }
            if(plan.Regrows)
            {
                if(!ReferenceEquals(token.Dirt.crop,token.Crop))return RemoteFieldMutationStatus.Rejected;
                token.Crop.fullyGrown.Value=true;
                token.Crop.dayOfCurrentPhase.Value=plan.RegrowDays;
                if(!ReferenceEquals(token.Dirt.crop,token.Crop)||!token.Crop.fullyGrown.Value||
                    token.Crop.dayOfCurrentPhase.Value!=plan.RegrowDays)
                    return RemoteFieldMutationStatus.Rejected;
            }
            else
            {
                var destroy=AccessTools.Method(typeof(HoeDirt),"destroyCrop",new[]{typeof(bool)});
                if(destroy==null||!ReferenceEquals(token.Dirt.crop,token.Crop))
                    return RemoteFieldMutationStatus.Rejected;
                using var authorization=SmapiPlantRemovalHook.Authorize(token.Dirt,token.Crop);
                destroy.Invoke(token.Dirt,new object[]{false});
                if(token.Dirt.crop!=null)return RemoteFieldMutationStatus.Rejected;
            }
            return RemoteFieldMutationStatus.Applied;
        }

        private bool VerifyHarvestAfter()
        {
            if(cropToken==null||!IsLoadedLocation(cropToken.Location))return false;
            if(!VerifiesCreatedDebris(cropToken.Location))return false;
            if(plan.Regrows)
                return ReferenceEquals(cropToken.Dirt.crop,cropToken.Crop)&&
                    cropToken.Crop.fullyGrown.Value&&
                    cropToken.Crop.dayOfCurrentPhase.Value==plan.RegrowDays&&
                    CropTokenMatches(cropToken,plan);
            return cropToken.Dirt.crop==null;
        }

        private bool RollbackHarvest()
        {
            bool ok=true;
            if(cropToken==null)return createdGround.Count==0&&createdOrdinary.Count==0;
            if(!RemoveCreatedDebris(cropToken.Location))ok=false;
            if(!IsLoadedLocation(cropToken.Location))return false;
            if(!cropToken.Location.terrainFeatures.TryGetValue(cropToken.Crop.tilePosition,out var feature)||
                !ReferenceEquals(feature,cropToken.Dirt))return false;
            if(plan.Regrows)
            {
                if(!ReferenceEquals(cropToken.Dirt.crop,cropToken.Crop))
                {
                    if(cropToken.Dirt.crop!=null)return false;
                    cropToken.Dirt.crop=cropToken.Crop;
                }
                cropToken.Crop.fullyGrown.Value=cropOriginalFullyGrown;
                cropToken.Crop.dayOfCurrentPhase.Value=cropOriginalDay;
                cropToken.Crop.currentPhase.Value=cropOriginalPhase;
                cropToken.Dirt.nearWaterForPaddy.Value=cropOriginalPaddy;
                cropToken.Dirt.updateNeighbors();
                ok=ok&&cropToken.Crop.fullyGrown.Value==cropOriginalFullyGrown&&
                    cropToken.Crop.dayOfCurrentPhase.Value==cropOriginalDay&&
                    cropToken.Crop.currentPhase.Value==cropOriginalPhase;
            }
            else
            {
                if(cropToken.Dirt.crop!=null&&!ReferenceEquals(cropToken.Dirt.crop,cropToken.Crop))
                    return false;
                if(cropToken.Dirt.crop==null)cropToken.Dirt.crop=cropToken.Crop;
                cropToken.Dirt.nearWaterForPaddy.Value=cropOriginalPaddy;
                cropToken.Dirt.updateNeighbors();
                ok=ok&&ReferenceEquals(cropToken.Dirt.crop,cropToken.Crop)&&
                    cropToken.Dirt.nearWaterForPaddy.Value==cropOriginalPaddy;
            }
            if(ok)applied=false;
            return ok;
        }

        private RemoteFieldMutationStatus ApplyRemove()
        {
            if(plan.Crop?.WorldToken is not CropToken token||!CropTokenMatches(token,plan))
                return RemoteFieldMutationStatus.Rejected;
            cropToken=token;
            cropOriginalPaddy=token.Dirt.nearWaterForPaddy.Value;
            cropOriginalFullyGrown=token.Crop.fullyGrown.Value;
            cropOriginalDay=token.Crop.dayOfCurrentPhase.Value;
            cropOriginalPhase=token.Crop.currentPhase.Value;
            cropOriginalModData=CopyModData(token.Crop);
            var destroy=AccessTools.Method(typeof(HoeDirt),"destroyCrop",new[]{typeof(bool)});
            if(destroy==null||!ReferenceEquals(token.Dirt.crop,token.Crop))
                return RemoteFieldMutationStatus.Rejected;
            using var authorization=SmapiPlantRemovalHook.Authorize(token.Dirt,token.Crop);
            destroy.Invoke(token.Dirt,new object[]{true});
            if(token.Dirt.crop!=null)return RemoteFieldMutationStatus.Rejected;
            return RemoteFieldMutationStatus.Applied;
        }

        private bool VerifyRemoveAfter()
            =>cropToken!=null&&IsLoadedLocation(cropToken.Location)&&cropToken.Dirt.crop==null;

        private bool RollbackRemove()
        {
            if(cropToken==null)return true;
            if(!IsLoadedLocation(cropToken.Location))return false;
            if(!cropToken.Location.terrainFeatures.TryGetValue(cropToken.Crop.tilePosition,out var feature)||
                !ReferenceEquals(feature,cropToken.Dirt))return false;
            if(cropToken.Dirt.crop!=null&&!ReferenceEquals(cropToken.Dirt.crop,cropToken.Crop))
                return false;
            if(cropToken.Dirt.crop==null)cropToken.Dirt.crop=cropToken.Crop;
            cropToken.Dirt.nearWaterForPaddy.Value=cropOriginalPaddy;
            cropToken.Dirt.updateNeighbors();
            bool ok=ReferenceEquals(cropToken.Dirt.crop,cropToken.Crop)&&
                cropToken.Dirt.nearWaterForPaddy.Value==cropOriginalPaddy;
            if(ok)applied=false;
            return ok;
        }

        private RemoteFieldMutationStatus ApplyGround()
        {
            if(plan.Ground?.WorldToken is not GroundToken token||!GroundTokenMatches(token,plan))
                return RemoteFieldMutationStatus.Rejected;
            groundToken=token;
            token.Debris.item=null!;
            if(token.Debris.item!=null)return RemoteFieldMutationStatus.Rejected;
            return RemoteFieldMutationStatus.Applied;
        }

        private bool VerifyGroundAfter()
        {
            if(groundToken==null||!IsLoadedLocation(groundToken.Location)||
                !groundToken.Location.debris.Any(value=>ReferenceEquals(value,groundToken.Debris))||
                groundToken.Debris.item!=null)return false;
            string saveId=plan.SaveId;
            foreach(var debris in groundToken.Location.debris)
            {
                if(debris==null||ReferenceEquals(debris,groundToken.Debris)||debris.item is not Item item)
                    continue;
                if(!item.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw)||
                    !MaterialBindingCodec.TryDecode(raw,out var binding)||binding==null)continue;
                if(binding.SaveId==saveId&&binding.MaterialId==plan.Ground!.MaterialId)return false;
            }
            return true;
        }

        private bool RollbackGround()
        {
            if(groundToken==null)return true;
            if(!IsLoadedLocation(groundToken.Location)||
                !groundToken.Location.debris.Any(value=>ReferenceEquals(value,groundToken.Debris)))
                return false;
            if(groundToken.Debris.item==null)groundToken.Debris.item=groundToken.Item;
            bool restored=ReferenceEquals(groundToken.Debris.item,groundToken.Item);
            if(restored)applied=false;
            return restored&&GroundTokenMatches(groundToken,plan);
        }

        private bool VerifiesCreatedDebris(GameLocation location)
        {
            foreach(var created in createdGround)
            {
                if(!location.debris.Any(value=>ReferenceEquals(value,created.Debris))||
                    !ReferenceEquals(created.Debris.item,created.Item)||
                    SmapiItemFingerprint.Compute(created.Item)!=created.Fingerprint||
                    SmapiItemFingerprint.Compute(created.Item,true)!=created.StableFingerprint)
                    return false;
            }
            foreach(var created in createdOrdinary)
                if(!location.debris.Any(value=>ReferenceEquals(value,created.Debris))||
                    !ReferenceEquals(created.Debris.item,created.Item)||
                    SmapiItemFingerprint.Compute(created.Item)!=created.Fingerprint||
                    SmapiItemFingerprint.Compute(created.Item,true)!=created.StableFingerprint)
                    return false;
            return true;
        }

        private bool RemoveCreatedDebris(GameLocation location)
        {
            bool ok=true;
            foreach(var created in createdOrdinary.AsEnumerable().Reverse())
            {
                if(!RemoveDebris(location,created,checkBinding:false))ok=false;
            }
            foreach(var created in createdGround.AsEnumerable().Reverse())
            {
                if(!RemoveDebris(location,created,checkBinding:true))ok=false;
            }
            createdOrdinary.Clear();
            createdGround.Clear();
            return ok;
        }

        private static bool RemoveDebris(GameLocation location,CreatedDebris created,bool checkBinding)
        {
            int index=-1;
            for(int i=0;i<location.debris.Count;i++)
                if(ReferenceEquals(location.debris[i],created.Debris)){index=i;break;}
            if(index<0)return false;
            if(!ReferenceEquals(created.Debris.item,created.Item)||
                SmapiItemFingerprint.Compute(created.Item)!=created.Fingerprint)return false;
            if(checkBinding&&!created.Item.modData.ContainsKey(SmapiMaterialBinding.Key))return false;
            location.debris.RemoveAt(index);
            return true;
        }

        private static bool TryGetGroundLocationName(InventoryAddress address,out string name)
        {
            name=string.Empty;
            if(!address.ContainerId.StartsWith("location:",StringComparison.Ordinal))return false;
            try
            {
                name=Uri.UnescapeDataString(address.ContainerId["location:".Length..]);
                return name.Length>0;
            }
            catch{return false;}
        }

        private static bool CropTokenMatches(CropToken token,RemoteFieldMutationPlan plan)
        {
            if(plan.Crop==null||!IsLoadedLocation(token.Location)||
                !ReferenceEquals(token.Location.terrainFeatures.GetValueOrDefault(token.Crop.tilePosition),token.Dirt)||
                !ReferenceEquals(token.Dirt.crop,token.Crop)||
                !ReferenceEquals(token.Crop.Dirt,token.Dirt)||
                !ReferenceEquals(token.Crop.currentLocation,token.Location)||
                token.Location.NameOrUniqueName!=plan.Location||
                (int)token.Dirt.Tile.X!=plan.TileX||(int)token.Dirt.Tile.Y!=plan.TileY)
                return false;
            string seedId=token.Crop.netSeedIndex.Value;
            if(seedId!=plan.Crop.SeedPlantObjectId||"(O)"+token.Crop.indexOfHarvest.Value!=plan.Crop.HarvestObjectId)
                return false;
            if(!token.Crop.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw)||
                raw!=plan.Crop.CropBinding)return false;
            string fingerprint=SmapiCropInventoryScanner.Fingerprint(
                token.Location,plan.TileX,plan.TileY,seedId,token.Crop);
            return fingerprint==plan.Crop.CropFingerprint;
        }

        private static bool GroundTokenMatches(GroundToken token,RemoteFieldMutationPlan plan)
        {
            if(plan.Ground==null||!IsLoadedLocation(token.Location)||
                !token.Location.debris.Any(value=>ReferenceEquals(value,token.Debris))||
                !ReferenceEquals(token.Debris.item,token.Item))return false;
            var item=token.Item;
            if(!item.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw)||
                raw!=plan.Ground.Binding||item.Stack!=plan.Ground.Quantity||
                item.QualifiedItemId!=plan.Ground.QualifiedItemId||
                SmapiItemFingerprint.Compute(item)!=plan.Ground.Fingerprint||
                SmapiItemFingerprint.Compute(item,true)!=plan.Ground.StableFingerprint)
                return false;
            return MaterialBindingCodec.TryDecode(raw,out var binding)&&binding!=null&&
                binding.SaveId==plan.SaveId&&binding.MaterialId==plan.Ground.MaterialId;
        }
    }
}
