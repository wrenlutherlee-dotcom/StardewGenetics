using System.Globalization;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Events;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Operations;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Host;

/// <summary>Host 处理普通田间意图后的裁决结果；授权、Core 候选及新材料身份均由 Host 生成。</summary>
internal sealed record HostFieldRequestOutcome(RemoteTransactionStatus Status,
    HostFieldAuthorization? Authorization=null);

/// <summary>
/// Host 侧普通田间生命周期处理链：验证认证行动者意图与真实观察，复用 Core 候选准备逻辑，
/// 通过既能统一串行又保留 A3.3-B 安全语义的协调器签发受控授权或执行 Host 权威变更。
/// </summary>
internal sealed class HostRemoteFieldService
{
    private readonly GeneticsCore core;
    private readonly ICoreTransactionStore store;
    private readonly Func<CoreSaveSnapshot,CoreSaveState?> restore;
    private readonly Func<string,TrackedMaterial?> find;
    private readonly string adapterId;
    private readonly string saveId;
    private readonly Func<GeneticTime> time;
    private readonly HostRemoteTransactionCoordinator coordinator;
    private readonly IHostRemoteFieldWorld world;
    private readonly byte[] secret;
    private readonly CalculationRandom random;

    private sealed class NullDriver : IRemoteFieldDriver
    {
        internal static readonly NullDriver Instance=new();
        public RemoteFieldMutationStatus ApplyHostField()=>RemoteFieldMutationStatus.Applied;
        public bool VerifyHostAfter()=>true;
        public bool TryRollbackHost()=>true;
        public bool Complete()=>true;
    }

    internal HostRemoteFieldService(GeneticsCore core,ICoreTransactionStore store,
        Func<CoreSaveSnapshot,CoreSaveState?> restore,Func<string,TrackedMaterial?> find,
        string adapterId,string saveId,Func<GeneticTime> time,
        HostRemoteTransactionCoordinator coordinator,IHostRemoteFieldWorld world,byte[] secret)
    {
        this.core=core??throw new ArgumentNullException(nameof(core));
        this.store=store??throw new ArgumentNullException(nameof(store));
        this.restore=restore??throw new ArgumentNullException(nameof(restore));
        this.find=find??throw new ArgumentNullException(nameof(find));
        this.adapterId=adapterId??throw new ArgumentNullException(nameof(adapterId));
        this.saveId=saveId??throw new ArgumentNullException(nameof(saveId));
        this.time=time??throw new ArgumentNullException(nameof(time));
        this.coordinator=coordinator??throw new ArgumentNullException(nameof(coordinator));
        this.world=world??throw new ArgumentNullException(nameof(world));
        this.secret=secret?.ToArray()??throw new ArgumentNullException(nameof(secret));
        if(this.secret.Length<32)throw new ArgumentException("Host secret is too short.",nameof(secret));
        random=new CalculationRandom(this.secret);
    }

    /// <summary>传输回调：解析严格规范请求并返回授权封包或裁决结果；查询只读取既有状态。</summary>
    internal NetworkPacket? HandlePacket(long actor,NetworkPacket? packet,long now)
    {
        if(packet==null||(packet.Kind!="request"&&packet.Kind!="query")||
            !HostRemoteFieldOperations.Allowed(packet.Operation)||packet.Status!=""||
            !HostNetworkWire.Token(packet.RequestId)||
            RemoteFieldRequest.Decode(packet.Payload) is not { } request)return null;
        // 外层封包 Operation 必须与内部规范请求一致；不一致在候选准备、账本登记、
        // 授权签发及任何物理变更之前拒绝，不得因外层路由与内部操作不同而侧效应泄漏。
        if(request.Operation!=packet.Operation)
            return packet.Reply("result",NetworkStatus.Rejected) with {Payload=""};
        return ToPacket(packet,Handle(actor,packet.RequestId,request,now,queryOnly:packet.Kind=="query"));
    }

    internal static NetworkPacket? ToPacket(NetworkPacket? request,HostFieldRequestOutcome? outcome)
    {
        if(request==null||outcome==null)return null;
        if(outcome.Status==RemoteTransactionStatus.Authorized&&outcome.Authorization!=null&&
            request.Kind!="query")
        {
            string? payload=outcome.Authorization.Encode();
            if(payload==null)return request.Reply("result",NetworkStatus.Unavailable) with {Payload=""};
            return request with
            {
                Kind="authorization",
                Status=NetworkStatus.Authorized.ToString(),
                Operation=outcome.Authorization.Operation,
                Payload=payload
            };
        }
        var status=outcome.Status switch
        {
            RemoteTransactionStatus.Committed=>NetworkStatus.Committed,
            RemoteTransactionStatus.Rejected=>NetworkStatus.Rejected,
            RemoteTransactionStatus.PendingConfirmation=>NetworkStatus.Pending,
            RemoteTransactionStatus.Quarantined=>NetworkStatus.Quarantined,
            RemoteTransactionStatus.Authorized=>NetworkStatus.Pending,
            _=>NetworkStatus.Unavailable
        };
        return request.Reply("result",status) with {Payload=""};
    }

    internal HostFieldRequestOutcome Handle(long actor,string requestId,RemoteFieldRequest? request,long now,
        bool queryOnly=false)
    {
        if(actor<=0||!HostNetworkWire.Token(requestId)||request==null||!request.Valid())
            return new(RemoteTransactionStatus.Rejected);
        string? requestHash=request.ContentHash();
        if(requestHash==null)return new(RemoteTransactionStatus.Rejected);
        var lookup=coordinator.LookupField(actor,requestId,request.Operation,requestHash,now);
        if(lookup.Status is { } existing)
        {
            if(queryOnly)
            {
                var status=existing is RemoteTransactionStatus.Authorized or RemoteTransactionStatus.Executed
                    or RemoteTransactionStatus.PendingConfirmation
                    ?RemoteTransactionStatus.PendingConfirmation:existing;
                return new(status);
            }
            if(existing==RemoteTransactionStatus.Authorized&&lookup.Authorization!=null)
            {
                var authorization=lookup.Authorization;
                if(authorization.Actor!=actor||authorization.RequestId!=requestId||
                    authorization.Operation!=request.Operation||authorization.RequestHash!=requestHash)
                    return new(RemoteTransactionStatus.Rejected);
                return new(existing,authorization);
            }
            if(existing is RemoteTransactionStatus.Executed or RemoteTransactionStatus.PendingConfirmation)
                return new(coordinator.Verify(HostInventoryAuthorization.TransactionIdOf(actor,requestId),now));
            return new(existing);
        }
        if(queryOnly)return new(RemoteTransactionStatus.Rejected);
        if(!core.RulesFrozen||string.IsNullOrWhiteSpace(core.EffectiveRuleFingerprint))
            return new(RemoteTransactionStatus.Rejected);
        return request.Operation switch
        {
            HostRemoteFieldOperations.FounderRegister=>HandleFounder(actor,requestId,request,requestHash,now),
            HostRemoteFieldOperations.Plant=>HandlePlant(actor,requestId,request,requestHash,now),
            HostRemoteFieldOperations.Harvest=>HandleHarvest(actor,requestId,request,requestHash,now),
            HostRemoteFieldOperations.Remove=>HandleRemoval(actor,requestId,request,requestHash,now),
            HostRemoteFieldOperations.GroundPickup=>HandleGroundPickup(actor,requestId,request,requestHash,now),
            HostRemoteFieldOperations.GroundDestroy=>HandleGroundDestroy(actor,requestId,request,requestHash,now),
            _=>new(RemoteTransactionStatus.Rejected)
        };
    }

    private HostFieldRequestOutcome HandleFounder(long actor,string requestId,RemoteFieldRequest request,
        string requestHash,long now)
    {
        if(!TryObservePlayer(actor,out var player))return new(RemoteTransactionStatus.Rejected);
        var slot=player.FindSlot(request.SourceIndex);
        if(slot==null||slot.IsEmpty||slot.Binding!=null||slot.Quantity!=request.SourceQuantity||
            slot.Fingerprint!=request.SourceFingerprint||slot.Category!=-74)return new(RemoteTransactionStatus.Rejected);
        var itemMapping=core.Bindings.Find("stardew",slot.QualifiedItemId!,MaterialRoles.Item);
        var seedMapping=core.Bindings.Find("stardew",slot.QualifiedItemId!,MaterialRoles.Seed);
        string speciesId=seedMapping?.SpeciesId??string.Empty;
        if(!HostFounderCandidateSelection.IsEligibleSeed(true,itemMapping,seedMapping,speciesId)||
            !core.Definitions.TryGetSpecies(speciesId,out _))return new(RemoteTransactionStatus.Rejected);

        var current=store.Read();
        if(current.SaveId!=saveId||restore(current) is not { } state)
            return new(RemoteTransactionStatus.Rejected);
        string playerContainer=PlayerContainer(actor);
        var observed=new ObservedInventorySlot(
            new(adapterId,playerContainer,request.SourceIndex.ToString(CultureInfo.InvariantCulture)),
            null,slot.Quantity,SpeciesId:speciesId,Kind:GeneticMaterialKind.Individual,
            PhysicalFingerprint:slot.Fingerprint,RequireSpeciesMapping:true);
        var observations=PlayerBoundObservations(player);
        if(!TryScan(current,observations,out var baseline))return new(RemoteTransactionStatus.Rejected);
        if(baseline.Slots.Any(s=>s.Address==observed.Address))return new(RemoteTransactionStatus.Rejected);
        string materialId=HostStableIdentity.Derive(secret,"founder-material",saveId,
            observed.Address.AdapterId,observed.Address.ContainerId,observed.Address.SlotId,
            speciesId,slot.Fingerprint!,slot.Quantity.ToString(CultureInfo.InvariantCulture));
        string coreTransactionId=HostStableIdentity.Derive(secret,"founder-transaction",materialId);
        string nodeId=HostStableIdentity.Derive(secret,"founder-node",materialId);
        string familyId=HostStableIdentity.Derive(secret,"founder-family",materialId);
        string eventId=HostStableIdentity.Derive(secret,"founder-event",materialId);
        string transactionFingerprint=HostStableIdentity.Fingerprint(
            "core.founder.registration.v1",saveId,core.EffectiveRuleFingerprint!,
            materialId,speciesId,slot.Fingerprint!,
            slot.Quantity.ToString(CultureInfo.InvariantCulture));
        var plan=FounderInventoryPlan.Register(coreTransactionId,baseline,observed,materialId);
        if(plan==null)return new(RemoteTransactionStatus.Rejected);
        var guard=PhysicalInventoryGuard.ForPlan(baseline,plan,observations);
        if(guard==null||!guard.Matches(current.Revision,observations,new[]{playerContainer},adapterId))
            return new(RemoteTransactionStatus.Rejected);

        var geneticTime=time();
        if(geneticTime==null)return new(RemoteTransactionStatus.Rejected);
        var founderRandom=random.Create(saveId,"founder",materialId,transactionFingerprint);
        Func<GeneticRecord,bool>? founderPredicate=null;
        if(slot.PackedColor is { } packed)
        {
            var flowerColor=new FlowerColor((byte)(packed&0xFF),(byte)((packed>>8)&0xFF),(byte)((packed>>16)&0xFF));
            var selected=new FlowerFounderSelection(core.Validation,core.Phenotypes,core.Effects)
                .Select(core.InitialMaterials,speciesId,flowerColor,founderRandom);
            if(selected==null)return new(RemoteTransactionStatus.Rejected);
            founderPredicate=candidate=>
                candidate.Material.Identity.SpeciesId==selected.Material.Identity.SpeciesId&&
                candidate.Material.Genes.Count==selected.Material.Genes.Count&&
                candidate.Material.Genes.All(pair=>
                    selected.Material.Genes.TryGetValue(pair.Key,out var alleles)&&
                    pair.Value.SequenceEqual(alleles));
        }
        var preparedResult=new CoreTransactions(store,restore).Prepare(
            coreTransactionId,transactionFingerprint,current.Revision,restoreState=>
            {
                try
                {
                    var founder=core.InitialMaterials.CreateTrackedFounder(restoreState,
                        speciesId,materialId,slot.Quantity,geneticTime,eventId,nodeId,familyId,
                        founderRandom,HistoryLevel.Basic,founderPredicate);
                    return founder.Material.Kind==GeneticMaterialKind.Individual&&
                        founder.Material.Identity.SpeciesId==speciesId;
                }
                catch(ArgumentException){return false;}
                catch(InvalidOperationException){return false;}
            },out var prepared,new[]
            {
                new GeneticEventDraft("core.material.founder.registered",materialId,
                    System.Text.Json.JsonSerializer.Serialize(new
                    {
                        SpeciesId=speciesId,
                        Address=observed.Address,
                        Quantity=slot.Quantity,
                        PhysicalFingerprint=slot.Fingerprint
                    }))
            });
        if(preparedResult.Status!=TransactionStatus.Prepared||prepared==null||
            !InventoryTransactionValidation.TryValidate(current,prepared,baseline,plan,restore,out _))
            return new(RemoteTransactionStatus.Rejected);

        string transactionId=HostInventoryAuthorization.TransactionIdOf(actor,requestId);
        string binding=MaterialBindingCodec.Encode(new(1,saveId,materialId));
        var before=new[]{slot.ToExpectation()};
        var after=new[]{new RemoteSlotExpectation(slot.Index,binding,slot.Quantity,null,slot.StableFingerprint)};
        var authorization=new HostFieldAuthorization(transactionId,requestId,
            HostRemoteFieldOperations.FounderRegister,actor,requestHash,
            "",-1,-1,"","","",0,"",
            Array.AsReadOnly(before),Array.AsReadOnly(after),
            Array.AsReadOnly(Array.Empty<RemoteFieldCreatedItem>()));
        return FieldOutcome(coordinator.IssueField(authorization,prepared,NullDriver.Instance,now));
    }

    private HostFieldRequestOutcome HandlePlant(long actor,string requestId,RemoteFieldRequest request,
        string requestHash,long now)
    {
        if(!TryObservePlayer(actor,out var player))return new(RemoteTransactionStatus.Rejected);
        if(!SamePlayerLocation(player,request.Location,request.TileX,request.TileY))
            return new(RemoteTransactionStatus.Rejected);
        var slot=player.FindSlot(request.SourceIndex);
        if(slot==null||slot.IsEmpty||slot.Binding!=request.SourceBinding||
            slot.Quantity!=request.SourceQuantity||slot.Fingerprint!=request.SourceFingerprint||
            slot.Category!=-74||!TryDecodeBinding(slot.Binding,out var binding))return new(RemoteTransactionStatus.Rejected);
        var seedMapping=core.Bindings.Find("stardew",slot.QualifiedItemId!,MaterialRoles.Seed);
        var plantMapping=core.Bindings.Find("stardew",slot.ItemId!,MaterialRoles.Plant);
        if(seedMapping==null||plantMapping==null||seedMapping.CarrierDefinitionId!=null||
            plantMapping.CarrierDefinitionId!=null||seedMapping.SpeciesId!=plantMapping.SpeciesId||
            !core.Definitions.TryGetSpecies(seedMapping.SpeciesId,out _))return new(RemoteTransactionStatus.Rejected);
        var resolved=MaterialBindingCodec.Resolve(slot.Binding,saveId,slot.Quantity,find,
            seedMapping.SpeciesId,GeneticMaterialKind.Individual);
        if(resolved.Status!=MaterialBindingStatus.Resolved||resolved.Material?.State!="core.active")
            return new(RemoteTransactionStatus.Rejected);
        var site=world.ObservePlantSite(request.Location,request.TileX,request.TileY);
        if(site==null||!site.Valid||!site.LocationLoaded||!site.SiteExists||!site.IsHoeDirt||
            site.HasCrop||string.IsNullOrWhiteSpace(site.DirtFingerprint)||
            site.LocationName!=request.Location||site.TileX!=request.TileX||site.TileY!=request.TileY)
            return new(RemoteTransactionStatus.Rejected);

        var current=store.Read();
        if(current.SaveId!=saveId||restore(current) is not { } state)
            return new(RemoteTransactionStatus.Rejected);
        string playerContainer=PlayerContainer(actor);
        string seedSlotId=request.SourceIndex.ToString(CultureInfo.InvariantCulture);
        var seedAddress=new InventoryAddress(adapterId,playerContainer,seedSlotId);
        var plantAddress=HostPlantSlotAddress.Create(request.Location,request.TileX,request.TileY);
        var observations=PlayerBoundObservations(player);
        if(!TryScan(current,observations,out var baseline))return new(RemoteTransactionStatus.Rejected);
        if(!baseline.Slots.Any(s=>s.Address==seedAddress)||baseline.Slots.Any(s=>s.Address==plantAddress))
            return new(RemoteTransactionStatus.Rejected);
        string plantMaterialId=slot.Quantity==1?resolved.Material!.Record.MaterialId!:
            HostStableIdentity.Derive(secret,"planting-material",
                HostInventoryAuthorization.TransactionIdOf(actor,requestId),resolved.Material!.Record.MaterialId!);
        var geneticTime=time();
        if(geneticTime==null)return new(RemoteTransactionStatus.Rejected);
        var prepared=new PlantingPreparation(store,restore,core.Bindings).Prepare(
            HostInventoryAuthorization.TransactionIdOf(actor,requestId),core.EffectiveRuleFingerprint!,
            current.Revision,baseline,seedAddress,plantAddress,slot.QualifiedItemId!,slot.ItemId!,
            "stardew",plantMaterialId,geneticTime);
        if(prepared==null)return new(RemoteTransactionStatus.Rejected);
        var guard=PhysicalInventoryGuard.ForPlan(baseline,prepared.Inventory,observations);
        if(guard==null||!guard.Matches(current.Revision,observations,
            new[]{playerContainer,plantAddress.ContainerId},adapterId)||
            !InventoryTransactionValidation.TryValidate(current,prepared.Core,baseline,prepared.Inventory,restore,out _))
            return new(RemoteTransactionStatus.Rejected);
        if(!TryRestoreCandidate(prepared.Core,out var candidateState))
            return new(RemoteTransactionStatus.Rejected);

        string transactionId=HostInventoryAuthorization.TransactionIdOf(actor,requestId);
        var before=new[]{slot.ToExpectation()};
        var after=new[]
        {
            slot.Quantity==1
                ?new RemoteSlotExpectation(slot.Index,null,0,null,null)
                :new RemoteSlotExpectation(slot.Index,slot.Binding,slot.Quantity-1,slot.Fingerprint,slot.StableFingerprint)
        };
        string plantBinding=MaterialBindingCodec.Encode(new(1,saveId,plantMaterialId));
        var authorization=new HostFieldAuthorization(transactionId,requestId,
            HostRemoteFieldOperations.Plant,actor,requestHash,
            request.Location,request.TileX,request.TileY,"","",
            plantBinding,1,site.DirtFingerprint!,
            Array.AsReadOnly(before),Array.AsReadOnly(after),
            Array.AsReadOnly(Array.Empty<RemoteFieldCreatedItem>()));
        var plan=new RemoteFieldMutationPlan(HostRemoteFieldOperations.Plant,saveId,player,site,null,null,
            request.Location,request.TileX,request.TileY,plantMaterialId,seedMapping.SpeciesId,0,
            false,0,slot.ItemId!,slot.QualifiedItemId!,null,
            Array.AsReadOnly(Array.Empty<RemoteFieldGroundOutput>()),null,
            state.Lifecycle.Find,candidateState.Lifecycle.Find);
        var driver=world.CreateDriver(plan);
        if(driver==null)return new(RemoteTransactionStatus.Rejected);
        return FieldOutcome(coordinator.IssueField(authorization,prepared.Core,driver,now));
    }

    private HostFieldRequestOutcome HandleHarvest(long actor,string requestId,RemoteFieldRequest request,
        string requestHash,long now)
    {
        if(!TryObservePlayer(actor,out var player))return new(RemoteTransactionStatus.Rejected);
        if(!SamePlayerLocation(player,request.Location,request.TileX,request.TileY))
            return new(RemoteTransactionStatus.Rejected);
        var crop=world.ObserveCrop(actor,request.Location,request.TileX,request.TileY,request.Mode=="scythe.forced");
        if(!RemoteFieldObservationRules.ValidCrop(crop,request.Location,request.TileX,request.TileY)||
            !MatchesCropRequest(crop!,request)||crop!.Dead||!crop.Mature||
            crop.OutputQuantity<1||crop.OutputQuantity>RemoteInventoryView.MaxSlots||
            crop.OutputQuality is not (0 or 1 or 2 or 4)||crop.MaximumStackSize<=0)
            return new(RemoteTransactionStatus.Rejected);
        bool scytheRoute=request.Mode!="grab";
        bool forced=request.Mode=="scythe.forced";
        if(request.ToolId!=(player.HeldToolId??""))return new(RemoteTransactionStatus.Rejected);
        if(!scytheRoute)
        {
            if(player.HeldToolIsScythe||crop.ScytheCrop)return new(RemoteTransactionStatus.Rejected);
        }
        else
        {
            if(!player.HeldToolIsScythe||request.ToolId.Length==0)return new(RemoteTransactionStatus.Rejected);
            if(!forced&&!crop.ScytheCrop)return new(RemoteTransactionStatus.Rejected);
        }
        var initial=crop;
        if(!world.EnsureHarvestCycle(actor,crop))return new(RemoteTransactionStatus.Rejected);
        var refreshed=world.ObserveCrop(actor,request.Location,request.TileX,request.TileY,request.Mode=="scythe.forced");
        if(!RemoteFieldObservationRules.ValidCrop(refreshed,request.Location,request.TileX,request.TileY)||
            refreshed!.CropBinding!=request.SourceBinding||
            refreshed.SeedPlantObjectId!=initial!.SeedPlantObjectId||
            refreshed.HarvestObjectId!=initial.HarvestObjectId||
            refreshed.SpeciesId!=initial.SpeciesId||
            refreshed.Dead||!refreshed.Mature||refreshed.MaturityCycle<0||
            (initial.MaturityCycle>=0&&refreshed.MaturityCycle!=initial.MaturityCycle)||
            refreshed.OutputQuantity<1||refreshed.OutputQuantity>RemoteInventoryView.MaxSlots||
            refreshed.OutputQuality is not (0 or 1 or 2 or 4)||refreshed.MaximumStackSize<=0)
            return new(RemoteTransactionStatus.Rejected);
        crop=refreshed;
        if(!MatchesCropRoute(crop,scytheRoute,forced))return new(RemoteTransactionStatus.Rejected);

        if(!TryDecodeBinding(crop.CropBinding,out var binding))
            return new(RemoteTransactionStatus.Rejected);
        string materialId=binding.MaterialId;
        var current=store.Read();
        if(current.SaveId!=saveId||restore(current) is not { } state)
            return new(RemoteTransactionStatus.Rejected);
        var material=state.Lifecycle.Find(materialId);
        if(material==null||material.State!="core.active"||material.Quantity!=1||
            material.Record.Material.Kind!=GeneticMaterialKind.Individual||
            material.Record.Material.Identity.SpeciesId!=crop.SpeciesId||
            material.BiologicalStatus==BiologicalStatus.Dead)
            return new(RemoteTransactionStatus.Rejected);
        var plantMapping=core.Bindings.Find("stardew",crop.SeedPlantObjectId!,MaterialRoles.Plant);
        var harvestMapping=core.Bindings.Find("stardew",crop.HarvestObjectId!,MaterialRoles.Harvest);
        if(plantMapping==null||harvestMapping==null||plantMapping.CarrierDefinitionId!=null||
            harvestMapping.CarrierDefinitionId!=null||plantMapping.SpeciesId!=crop.SpeciesId||
            harvestMapping.SpeciesId!=crop.SpeciesId)return new(RemoteTransactionStatus.Rejected);
        long cycle=crop.MaturityCycle;
        if(!MaturityPreparation.TryGetReceiptRevision(store,materialId,cycle,out var maturityRevision)||
            maturityRevision>current.Revision||
            HarvestPreparation.HasAnyReceipt(store,materialId,cycle))
            return new(RemoteTransactionStatus.Rejected);

        string pollinationId=PollinationCycleIdentity.Create(materialId,cycle);
        bool hasPollination=store.Find(pollinationId)!=null||store.Find(pollinationId+":fertilize")!=null;
        bool hasReceipt=PollinationOffspringReceipt.TryRead(store,materialId,cycle,out var offspring);
        if(hasPollination&&!hasReceipt&&
            !PollinationOffspringReceipt.IsTerminalWithoutTransfer(store,materialId,cycle))
            return new(RemoteTransactionStatus.Rejected);
        string? offspringMaterialId=null;
        if(hasReceipt&&offspring?.Status==ReproductionStatus.Formed)
        {
            if(offspring.Offspring==null||offspring.Offspring.Material.Identity.SpeciesId!=crop.SpeciesId)
                return new(RemoteTransactionStatus.Rejected);
            offspringMaterialId=PollinationOffspringRegistration.MaterialId(materialId,cycle);
        }

        string playerContainer=PlayerContainer(actor);
        int guestSlot=-1;
        InventoryAddress? guestAddress=null;
        if(!scytheRoute)
        {
            var empty=player.Slots.FirstOrDefault(s=>s.IsEmpty&&s.Index<RemoteInventoryView.MaxSlots);
            if(empty==null)return new(RemoteTransactionStatus.Rejected);
            guestSlot=empty.Index;
            guestAddress=new InventoryAddress(adapterId,playerContainer,
                guestSlot.ToString(CultureInfo.InvariantCulture));
        }
        int count=crop.OutputQuantity;
        string cycleText=cycle.ToString(CultureInfo.InvariantCulture);
        string DeriveOutputId(int index)=>count==1
            ?HostStableIdentity.Derive(secret,"harvest-material",saveId,materialId,cycleText)
            :HostStableIdentity.Derive(secret,"harvest-material",saveId,materialId,cycleText,
                index.ToString(CultureInfo.InvariantCulture));
        var outputs=new List<RemoteHarvestOutput>(count);
        for(int index=0;index<count;index++)
        {
            string outputId=DeriveOutputId(index);
            bool guest=!scytheRoute&&index==0;
            var address=guest?guestAddress!:
                HostGroundSlotAddress.Create(request.Location,outputId);
            int quality=index==0?crop.OutputQuality:0;
            if(!guest&&!world.GroundSlotAvailable(address)
                ||guest&&player.FindSlot(guestSlot)?.IsEmpty!=true)
                return new(RemoteTransactionStatus.Rejected);
            outputs.Add(new(index,address,outputId,crop.HarvestObjectId!,1,quality,guest));
        }
        if(outputs.Select(o=>o.Address).Distinct().Count()!=outputs.Count||
            outputs.Select(o=>o.MaterialId).Distinct(StringComparer.Ordinal).Count()!=outputs.Count)
            return new(RemoteTransactionStatus.Rejected);

        InventoryAddress? offspringAddress=null;
        if(offspringMaterialId!=null)
        {
            offspringAddress=HostGroundSlotAddress.Create(request.Location,offspringMaterialId);
            if(outputs.Any(o=>o.Address==offspringAddress||o.MaterialId==offspringMaterialId)||
                !world.GroundSlotAvailable(offspringAddress))
                return new(RemoteTransactionStatus.Rejected);
        }
        InventoryAddress? ordinaryAddress=null;
        if(crop.OrdinarySideProductId is { } sideProduct)
        {
            if(core.Bindings.Find("stardew",sideProduct,MaterialRoles.Item)!=null)
                return new(RemoteTransactionStatus.Rejected);
            ordinaryAddress=HostOrdinaryHarvestOutputEvidence.CreateGroundAddress(
                request.Location,materialId,cycle,sideProduct);
            if(!world.GroundSlotAvailable(ordinaryAddress))
                return new(RemoteTransactionStatus.Rejected);
        }

        var cropAddress=HostPlantSlotAddress.Create(request.Location,request.TileX,request.TileY);
        var observations=new List<ObservedInventorySlot>(PlayerBoundObservations(player))
        {
            HostPlantSlotAddress.Observe(cropAddress,crop.CropBinding!,crop.SpeciesId!,crop.CropFingerprint!)
        };
        if(!TryScan(current,observations,out var baseline))return new(RemoteTransactionStatus.Rejected);
        if(!baseline.Slots.Any(s=>s.Address==cropAddress&&s.MaterialId==materialId&&s.Quantity==1)||
            outputs.Any(o=>baseline.Slots.Any(s=>s.Address==o.Address||s.MaterialId==o.MaterialId)))
            return new(RemoteTransactionStatus.Rejected);
        var geneticTime=time();
        if(geneticTime==null)return new(RemoteTransactionStatus.Rejected);
        var preparation=new HarvestPreparation(store,restore,core.Bindings);
        var outputRequests=outputs.Select(o=>new HarvestOutputRequest(o.Address,o.MaterialId,1,
            crop.MaximumStackSize,o.Quality)).ToArray();
        var outputIds=outputs.Select(o=>o.MaterialId).ToArray();
        HarvestFlowerColorPlanning? colors=null;
        JointInventoryIntent? intent;
        if(outputRequests.Length>1||offspringAddress!=null)
        {
            intent=preparation.PrepareMany(core.EffectiveRuleFingerprint!,current.Revision,baseline,
                cropAddress,"stardew",crop.SeedPlantObjectId!,crop.HarvestObjectId!,outputRequests,
                cycle,crop.Regrows,geneticTime,crop.IsFlower,offspringAddress,
                offspringMaterialId==null?null:"(O)"+crop.SeedPlantObjectId);
            if(intent!=null&&crop.IsFlower)
            {
                colors=new HarvestFlowerColorPlanning(
                    new PhenotypeEffectPlanning(core.Phenotypes,core.Effects),restore);
                intent=outputIds.Length>1?colors.BindMany(intent,outputIds):colors.Bind(intent,outputIds[0]);
            }
        }
        else if(crop.IsFlower)
        {
            colors=new HarvestFlowerColorPlanning(
                new PhenotypeEffectPlanning(core.Phenotypes,core.Effects),restore);
            intent=preparation.PrepareFlower(colors,core.EffectiveRuleFingerprint!,current.Revision,baseline,
                cropAddress,outputs[0].Address,"stardew",crop.SeedPlantObjectId!,crop.HarvestObjectId!,
                outputs[0].MaterialId,cycle,outputRequests[0].Quantity,crop.MaximumStackSize,
                crop.Regrows,geneticTime,outputRequests[0].Quality);
        }
        else
        {
            intent=preparation.Prepare(core.EffectiveRuleFingerprint!,current.Revision,baseline,
                cropAddress,outputs[0].Address,"stardew",crop.SeedPlantObjectId!,crop.HarvestObjectId!,
                outputs[0].MaterialId,cycle,outputRequests[0].Quantity,crop.MaximumStackSize,
                crop.Regrows,geneticTime,requiresFlowerColor:false,quality:outputRequests[0].Quality);
        }
        if(intent==null)return new(RemoteTransactionStatus.Rejected);
        if(colors!=null&&(outputIds.Length>1
            ?!colors.ValidateMany(intent,outputIds):!colors.Validate(intent,outputIds[0])))
            return new(RemoteTransactionStatus.Rejected);
        if(!crop.IsFlower&&intent.Inventory.Changes.Any(c=>c.OutputFlowerColor!=null))
            return new(RemoteTransactionStatus.Rejected);
        var physicalGuard=PhysicalInventoryGuard.ForPlan(baseline,intent.Inventory,observations);
        var covered=new HashSet<string>(StringComparer.Ordinal){playerContainer,request.Location};
        covered.Add("location:"+Uri.EscapeDataString(request.Location));
        if(physicalGuard==null||!physicalGuard.Matches(current.Revision,observations,covered,adapterId)||
            !InventoryTransactionValidation.TryValidate(current,intent.Core,baseline,intent.Inventory,restore,out _))
            return new(RemoteTransactionStatus.Rejected);
        if(!TryRestoreCandidate(intent.Core,out var candidateState))
            return new(RemoteTransactionStatus.Rejected);

        string transactionId=HostInventoryAuthorization.TransactionIdOf(actor,requestId);
        IReadOnlyList<RemoteSlotExpectation> before,after;
        RemoteFieldCreatedItem[] items;
        if(scytheRoute)
        {
            before=Array.Empty<RemoteSlotExpectation>();
            after=Array.Empty<RemoteSlotExpectation>();
            items=Array.Empty<RemoteFieldCreatedItem>();
        }
        else
        {
            var guestChange=intent.Inventory.Changes.SingleOrDefault(c=>c.Address==guestAddress)??null;
            if(guestChange==null||guestChange.Before!=null||guestChange.After==null||
                guestChange.After.MaterialId!=outputs[0].MaterialId||guestChange.After.Quantity!=outputs[0].Quantity)
                return new(RemoteTransactionStatus.Rejected);
            int quality=guestChange.OutputQuality??outputs[0].Quality;
            uint? packed=guestChange.OutputFlowerColor is { } color
                ?PackColor(color):null;
            string bindingRaw=MaterialBindingCodec.Encode(new(1,saveId,outputs[0].MaterialId));
            string stable=RemoteFieldStableFingerprint.ComputeItem(
                crop.HarvestObjectId!,quality,packed);
            var item=new RemoteFieldCreatedItem(guestSlot,crop.HarvestObjectId!,
                guestChange.After.Quantity,quality,packed,bindingRaw);
            before=new[]{new RemoteSlotExpectation(guestSlot,null,0,null,null)};
            after=new[]{new RemoteSlotExpectation(guestSlot,bindingRaw,guestChange.After.Quantity,null,stable)};
            items=new[]{item};
        }
        var authorization=new HostFieldAuthorization(transactionId,requestId,
            HostRemoteFieldOperations.Harvest,actor,requestHash,request.Location,request.TileX,request.TileY,
            request.Mode,request.ToolId,crop.CropBinding!,1,crop.CropFingerprint!,
            Array.AsReadOnly(before.ToArray()),Array.AsReadOnly(after.ToArray()),
            Array.AsReadOnly(items));

        var groundOutputs=new List<RemoteFieldGroundOutput>();
        foreach(var output in outputs.Where(o=>!o.IsGuest))
        {
            var change=intent.Inventory.Changes.SingleOrDefault(c=>c.Address==output.Address);
            uint? packed=change?.OutputFlowerColor is { } color?PackColor(color):null;
            groundOutputs.Add(new(output.Address,output.MaterialId,output.QualifiedItemId,
                output.Quantity,output.Quality,packed));
        }
        if(offspringAddress!=null&&offspringMaterialId!=null)
            groundOutputs.Add(new(offspringAddress,offspringMaterialId,
                "(O)"+crop.SeedPlantObjectId,1,0,null));
        var ordinary=ordinaryAddress==null?null:new RemoteFieldOrdinaryOutput(
            ordinaryAddress,crop.OrdinarySideProductId!,1);
        var plan=new RemoteFieldMutationPlan(HostRemoteFieldOperations.Harvest,saveId,player,null,crop,null,
            request.Location,request.TileX,request.TileY,materialId,crop.SpeciesId,cycle,
            crop.Regrows,crop.RegrowDays,crop.SeedPlantObjectId,crop.SeedPlantObjectId,crop.HarvestObjectId,
            groundOutputs.AsReadOnly(),ordinary,state.Lifecycle.Find,candidateState.Lifecycle.Find);
        var driver=world.CreateDriver(plan);
        if(driver==null)return new(RemoteTransactionStatus.Rejected);
        if(scytheRoute)
            return new(coordinator.ExecuteHostOnlyField(authorization,intent.Core,driver,now));
        return FieldOutcome(coordinator.IssueField(authorization,intent.Core,driver,now));
    }

    private sealed record RemoteHarvestOutput(int Index,InventoryAddress Address,string MaterialId,
        string QualifiedItemId,int Quantity,int Quality,bool IsGuest);

    private HostFieldRequestOutcome HandleRemoval(long actor,string requestId,RemoteFieldRequest request,
        string requestHash,long now)
    {
        if(!TryObservePlayer(actor,out var player))return new(RemoteTransactionStatus.Rejected);
        if(!SamePlayerLocation(player,request.Location,request.TileX,request.TileY))
            return new(RemoteTransactionStatus.Rejected);
        var crop=world.ObserveCrop(actor,request.Location,request.TileX,request.TileY,request.Mode=="scythe.forced");
        if(!RemoteFieldObservationRules.ValidCrop(crop,request.Location,request.TileX,request.TileY)||
            !MatchesCropRequest(crop!,request))return new(RemoteTransactionStatus.Rejected);
        if(request.ToolId!=(player.HeldToolId??"")||request.ToolId.Length==0)
            return new(RemoteTransactionStatus.Rejected);
        PlantRemovalReason reason;
        if(crop!.Dead)
        {
            if(request.Mode!="death"||(!player.HeldToolIsScythe&&!player.HeldToolDestructive))
                return new(RemoteTransactionStatus.Rejected);
            reason=PlantRemovalReason.Death;
        }
        else
        {
            if(request.Mode!="destruction"||!player.HeldToolDestructive)
                return new(RemoteTransactionStatus.Rejected);
            reason=PlantRemovalReason.Destruction;
        }
        if(!TryDecodeBinding(crop.CropBinding,out var binding))
            return new(RemoteTransactionStatus.Rejected);
        string materialId=binding.MaterialId;
        var current=store.Read();
        if(current.SaveId!=saveId||restore(current) is not { } state)
            return new(RemoteTransactionStatus.Rejected);
        var material=state.Lifecycle.Find(materialId);
        if(material==null||material.State!="core.active"||material.Quantity!=1||
            material.Record.Material.Kind!=GeneticMaterialKind.Individual||
            material.Record.Material.Identity.SpeciesId!=crop.SpeciesId)
            return new(RemoteTransactionStatus.Rejected);
        var mapping=core.Bindings.Find("stardew",crop.SeedPlantObjectId!,MaterialRoles.Plant);
        if(mapping==null||mapping.CarrierDefinitionId!=null||mapping.SpeciesId!=crop.SpeciesId)
            return new(RemoteTransactionStatus.Rejected);
        var cropAddress=HostPlantSlotAddress.Create(request.Location,request.TileX,request.TileY);
        var observations=new List<ObservedInventorySlot>(PlayerBoundObservations(player))
        {
            HostPlantSlotAddress.Observe(cropAddress,crop.CropBinding!,crop.SpeciesId!,crop.CropFingerprint!)
        };
        if(!TryScan(current,observations,out var baseline))return new(RemoteTransactionStatus.Rejected);
        if(!baseline.Slots.Any(s=>s.Address==cropAddress&&s.MaterialId==materialId&&s.Quantity==1))
            return new(RemoteTransactionStatus.Rejected);
        var geneticTime=time();
        if(geneticTime==null)return new(RemoteTransactionStatus.Rejected);
        string eventId=HostStableIdentity.Derive(secret,"plant-removal-event",saveId,materialId,
            cropAddress.ContainerId,cropAddress.SlotId,reason.ToString(),
            geneticTime.Tick.ToString(CultureInfo.InvariantCulture));
        var prepared=new PlantRemovalPreparation(store,restore,core.Bindings).Prepare(
            eventId,core.EffectiveRuleFingerprint!,current.Revision,baseline,cropAddress,"stardew",
            crop.SeedPlantObjectId!,reason,geneticTime);
        if(prepared==null)return new(RemoteTransactionStatus.Rejected);
        var guard=PhysicalInventoryGuard.ForPlan(baseline,prepared.Inventory,observations);
        var covered=new HashSet<string>(StringComparer.Ordinal){PlayerContainer(actor),cropAddress.ContainerId};
        if(guard==null||!guard.Matches(current.Revision,observations,covered,adapterId)||
            !InventoryTransactionValidation.TryValidate(current,prepared.Core,baseline,prepared.Inventory,restore,out _))
            return new(RemoteTransactionStatus.Rejected);
        if(!TryRestoreCandidate(prepared.Core,out var candidateState))
            return new(RemoteTransactionStatus.Rejected);
        string transactionId=HostInventoryAuthorization.TransactionIdOf(actor,requestId);
        var authorization=new HostFieldAuthorization(transactionId,requestId,
            HostRemoteFieldOperations.Remove,actor,requestHash,request.Location,request.TileX,request.TileY,
            request.Mode,request.ToolId,crop.CropBinding!,1,crop.CropFingerprint!,
            Array.AsReadOnly(Array.Empty<RemoteSlotExpectation>()),
            Array.AsReadOnly(Array.Empty<RemoteSlotExpectation>()),
            Array.AsReadOnly(Array.Empty<RemoteFieldCreatedItem>()));
        var plan=new RemoteFieldMutationPlan(HostRemoteFieldOperations.Remove,saveId,player,null,crop,null,
            request.Location,request.TileX,request.TileY,materialId,crop.SpeciesId,crop.MaturityCycle,
            false,0,crop.SeedPlantObjectId,crop.SeedPlantObjectId,null,
            Array.AsReadOnly(Array.Empty<RemoteFieldGroundOutput>()),null,
            state.Lifecycle.Find,candidateState.Lifecycle.Find);
        var driver=world.CreateDriver(plan);
        if(driver==null)return new(RemoteTransactionStatus.Rejected);
        return new(coordinator.ExecuteHostOnlyField(authorization,prepared.Core,driver,now));
    }

    private HostFieldRequestOutcome HandleGroundPickup(long actor,string requestId,RemoteFieldRequest request,
        string requestHash,long now)
    {
        if(!TryObservePlayer(actor,out var player))return new(RemoteTransactionStatus.Rejected);
        if(!SameLocationMap(player,request.Location))return new(RemoteTransactionStatus.Rejected);
        if(!TryDecodeBinding(request.SourceBinding,out var binding))
            return new(RemoteTransactionStatus.Rejected);
        var ground=world.ObserveGround(request.Location,binding.MaterialId);
        if(ground==null||!ground.Valid||ground.LocationName!=request.Location||
            ground.MaterialId!=binding.MaterialId||ground.Binding!=request.SourceBinding||
            ground.Quantity!=request.SourceQuantity||ground.Fingerprint!=request.SourceFingerprint||
            string.IsNullOrEmpty(ground.QualifiedItemId)||
            !RemoteSlotExpectation.IsFingerprint(ground.StableFingerprint))
            return new(RemoteTransactionStatus.Rejected);
        int target;
        if(request.TargetIndex>=0)
        {
            var selected=player.FindSlot(request.TargetIndex);
            if(selected==null||!selected.IsEmpty)return new(RemoteTransactionStatus.Rejected);
            target=request.TargetIndex;
        }
        else
        {
            var empty=player.Slots.FirstOrDefault(s=>s.IsEmpty&&s.Index<RemoteInventoryView.MaxSlots);
            if(empty==null)return new(RemoteTransactionStatus.Rejected);
            target=empty.Index;
        }
        var current=store.Read();
        if(current.SaveId!=saveId||restore(current) is not { } state)
            return new(RemoteTransactionStatus.Rejected);
        string playerContainer=PlayerContainer(actor);
        var groundAddress=HostGroundSlotAddress.Create(request.Location,binding.MaterialId);
        var observations=new List<ObservedInventorySlot>(PlayerBoundObservations(player))
        {
            new(groundAddress,ground.Binding,ground.Quantity,PhysicalFingerprint:ground.Fingerprint)
        };
        if(!TryScan(current,observations,out var baseline))return new(RemoteTransactionStatus.Rejected);
        if(!baseline.Slots.Any(s=>s.Address==groundAddress&&s.MaterialId==binding.MaterialId&&
                s.Quantity==ground.Quantity)||
            baseline.Slots.Any(s=>s.Address==new InventoryAddress(adapterId,playerContainer,
                target.ToString(CultureInfo.InvariantCulture))))
            return new(RemoteTransactionStatus.Rejected);
        string transactionId=HostInventoryAuthorization.TransactionIdOf(actor,requestId);
        var before=new[]{new RemoteSlotExpectation(target,null,0,null,null)};
        var after=new[]{new RemoteSlotExpectation(target,ground.Binding,ground.Quantity,
            ground.Fingerprint,ground.StableFingerprint)};
        var authorization=new HostFieldAuthorization(transactionId,requestId,
            HostRemoteFieldOperations.GroundPickup,actor,requestHash,request.Location,-1,-1,"","",
            ground.Binding,ground.Quantity,ground.Fingerprint,
            Array.AsReadOnly(before),Array.AsReadOnly(after),
            Array.AsReadOnly(Array.Empty<RemoteFieldCreatedItem>()));
        var plan=new RemoteFieldMutationPlan(HostRemoteFieldOperations.GroundPickup,saveId,player,null,null,ground,
            request.Location,-1,-1,binding.MaterialId,null,0,false,0,null,null,null,
            Array.AsReadOnly(Array.Empty<RemoteFieldGroundOutput>()),null,
            state.Lifecycle.Find,state.Lifecycle.Find);
        var driver=world.CreateDriver(plan);
        if(driver==null)return new(RemoteTransactionStatus.Rejected);
        return FieldOutcome(coordinator.IssueField(authorization,null,driver,now));
    }

    private HostFieldRequestOutcome HandleGroundDestroy(long actor,string requestId,RemoteFieldRequest request,
        string requestHash,long now)
    {
        if(!TryObservePlayer(actor,out var player))return new(RemoteTransactionStatus.Rejected);
        if(!SameLocationMap(player,request.Location))return new(RemoteTransactionStatus.Rejected);
        if(!TryDecodeBinding(request.SourceBinding,out var binding))
            return new(RemoteTransactionStatus.Rejected);
        var ground=world.ObserveGround(request.Location,binding.MaterialId);
        if(ground==null||!ground.Valid||ground.LocationName!=request.Location||
            ground.MaterialId!=binding.MaterialId||ground.Binding!=request.SourceBinding||
            ground.Quantity!=request.SourceQuantity||ground.Fingerprint!=request.SourceFingerprint||
            string.IsNullOrEmpty(ground.QualifiedItemId))
            return new(RemoteTransactionStatus.Rejected);
        var current=store.Read();
        if(current.SaveId!=saveId||restore(current) is not { } state)
            return new(RemoteTransactionStatus.Rejected);
        var groundAddress=HostGroundSlotAddress.Create(request.Location,binding.MaterialId);
        var observations=new List<ObservedInventorySlot>(PlayerBoundObservations(player))
        {
            new(groundAddress,ground.Binding,ground.Quantity,PhysicalFingerprint:ground.Fingerprint)
        };
        if(!TryScan(current,observations,out var baseline))return new(RemoteTransactionStatus.Rejected);
        if(!baseline.Slots.Any(s=>s.Address==groundAddress&&s.MaterialId==binding.MaterialId&&
                s.Quantity==ground.Quantity))
            return new(RemoteTransactionStatus.Rejected);
        var geneticTime=time();
        if(geneticTime==null)return new(RemoteTransactionStatus.Rejected);
        var prepared=new MaterialDestructionPreparation(store,restore,core.Bindings).Prepare(
            core.EffectiveRuleFingerprint!,current.Revision,baseline,groundAddress,"stardew",
            ground.QualifiedItemId,"ground-expired",geneticTime);
        if(prepared==null)return new(RemoteTransactionStatus.Rejected);
        var guard=PhysicalInventoryGuard.ForPlan(baseline,prepared.Inventory,observations);
        var covered=new HashSet<string>(StringComparer.Ordinal){PlayerContainer(actor),groundAddress.ContainerId};
        if(guard==null||!guard.Matches(current.Revision,observations,covered,adapterId)||
            !InventoryTransactionValidation.TryValidate(current,prepared.Core,baseline,prepared.Inventory,restore,out _))
            return new(RemoteTransactionStatus.Rejected);
        if(!TryRestoreCandidate(prepared.Core,out var candidateState))
            return new(RemoteTransactionStatus.Rejected);
        string transactionId=HostInventoryAuthorization.TransactionIdOf(actor,requestId);
        var authorization=new HostFieldAuthorization(transactionId,requestId,
            HostRemoteFieldOperations.GroundDestroy,actor,requestHash,request.Location,-1,-1,"","",
            ground.Binding,ground.Quantity,ground.Fingerprint,
            Array.AsReadOnly(Array.Empty<RemoteSlotExpectation>()),
            Array.AsReadOnly(Array.Empty<RemoteSlotExpectation>()),
            Array.AsReadOnly(Array.Empty<RemoteFieldCreatedItem>()));
        var plan=new RemoteFieldMutationPlan(HostRemoteFieldOperations.GroundDestroy,saveId,player,null,null,ground,
            request.Location,-1,-1,binding.MaterialId,null,0,false,0,null,null,null,
            Array.AsReadOnly(Array.Empty<RemoteFieldGroundOutput>()),null,
            state.Lifecycle.Find,candidateState.Lifecycle.Find);
        var driver=world.CreateDriver(plan);
        if(driver==null)return new(RemoteTransactionStatus.Rejected);
        return new(coordinator.ExecuteHostOnlyField(authorization,prepared.Core,driver,now));
    }

    private static HostFieldRequestOutcome FieldOutcome(HostRemoteTransactionCoordinator.FieldIssueResult result)
        =>new(result.Status,result.Authorization);

    private static bool SamePlayerLocation(RemoteFieldPlayerSnapshot player,string location,
        int tileX,int tileY)
        =>player.Valid&&player.LocationName==location&&player.TileX>=0&&player.TileY>=0&&
            RemoteFieldObservationRules.WithinRange(player,tileX,tileY);

    private static bool SameLocationMap(RemoteFieldPlayerSnapshot player,string location)
        =>player.Valid&&player.LocationName==location;

    private static bool MatchesCropRequest(RemoteFieldCropSnapshot crop,RemoteFieldRequest request)
        =>crop.CropBinding==request.SourceBinding&&crop.CropFingerprint==request.SourceFingerprint;

    private static bool MatchesCropRoute(RemoteFieldCropSnapshot crop,bool scytheRoute,bool forced)
        =>!scytheRoute?!crop.ScytheCrop:forced||crop.ScytheCrop;

    private bool TryObservePlayer(long actor,out RemoteFieldPlayerSnapshot player)
    {
        var observed=world.ObservePlayer(actor);
        if(observed==null||!RemoteFieldObservationRules.ValidPlayer(observed,actor))
        {
            player=null!;
            return false;
        }
        player=observed;
        return true;
    }

    private string PlayerContainer(long actor)
        =>"player:"+actor.ToString(CultureInfo.InvariantCulture);

    private List<ObservedInventorySlot> PlayerBoundObservations(RemoteFieldPlayerSnapshot player)
        =>player.Slots.Where(s=>!s.IsEmpty&&s.Binding!=null).Select(s=>
            new ObservedInventorySlot(new(adapterId,PlayerContainer(player.Actor),
                s.Index.ToString(CultureInfo.InvariantCulture)),s.Binding,s.Quantity,
                PhysicalFingerprint:s.Fingerprint)).ToList();

    private bool TryScan(CoreSaveSnapshot current,IEnumerable<ObservedInventorySlot> observations,
        out GeneticInventorySnapshot baseline)
    {
        baseline=null!;
        var scan=InventoryScan.Scan(adapterId,current.Revision,saveId,observations,find);
        if(scan.Snapshot==null)return false;
        baseline=scan.Snapshot;
        return true;
    }

    private bool TryDecodeBinding(string? raw,out MaterialBinding binding)
    {
        binding=null!;
        if(!MaterialBindingCodec.TryDecode(raw,out var decoded)||decoded==null||
            decoded.SaveId!=saveId||string.IsNullOrWhiteSpace(decoded.MaterialId))return false;
        binding=decoded;
        return true;
    }

    private bool TryRestoreCandidate(PreparedTransaction prepared,out CoreSaveState state)
    {
        state=null!;
        if(!CoreSaveCodec.TryDecode(prepared.CandidateJson,out var snapshot)||snapshot==null)return false;
        var restored=restore(snapshot);
        if(restored==null)return false;
        state=restored;
        return true;
    }

    private static uint PackColor(FlowerColor color)
        =>(uint)(color.Red|(color.Green<<8)|(color.Blue<<16)|(255<<24));
}

