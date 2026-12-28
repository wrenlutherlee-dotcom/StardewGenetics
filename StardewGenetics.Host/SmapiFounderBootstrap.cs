using System.Text.Json;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Objects;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Events;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Operations;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Host;

internal sealed record FounderBootstrapReport(
    int Registered,
    JointCommitStatus? LastStatus,
    IReadOnlyList<InventoryScanIssue> Issues);

/// <summary>
/// 对实际已存在且明确映射的未绑定种子、普通作物产物及植株统一登记；来源只决定初始化方式。
/// </summary>
internal sealed class SmapiFounderBootstrap
{
    private readonly GeneticsCore core;
    private readonly HostSaveSession session;
    private readonly HostJointTransactionExecutor transactions;
    private readonly byte[] secret;
    private readonly CalculationRandom random;
    private readonly HashSet<string> cultivatedSpecies;
    private readonly Func<HostFounderSourceRequest,HostFounderSourceResolution>? resolveFounderSource;

    internal SmapiFounderBootstrap(GeneticsCore core,HostSaveSession session,
        HostJointTransactionExecutor transactions,byte[] secret,
        Func<HostFounderSourceRequest,HostFounderSourceResolution>? resolveFounderSource=null)
    {
        this.core=core;
        this.session=session;
        this.transactions=transactions;
        this.secret=secret.ToArray();
        this.resolveFounderSource=resolveFounderSource;
        random=new CalculationRandom(this.secret);
        cultivatedSpecies=core.Query.GetCatalog().Bindings.Where(binding=>binding.AdapterId=="stardew"&&
            binding.Role==MaterialRoles.Plant&&binding.CarrierDefinitionId==null&&
            !string.IsNullOrWhiteSpace(binding.SpeciesId))
            .Select(binding=>binding.SpeciesId!).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// 一次性补登记读档后同一库存范围内所有可证明缺失的普通种子始祖。
    /// 仅生成不存在的 Core 记录，保留所有原物品、数量和绑定；任一异常无法证明则整批拒绝。
    /// </summary>
    internal FounderBootstrapReport RecoverMissingPlainFounder(Farmer player)
    {
        FounderBootstrapReport None()=>new(0,null,Array.Empty<InventoryScanIssue>());
        FounderBootstrapReport Reject(InventoryAddress address,string code)=>
            new(0,JointCommitStatus.Rejected,new[]{new InventoryScanIssue(address,code)});
        if(!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player)||
            !session.CanBeginTransaction||!core.RulesFrozen)return None();
        // 联合扫描覆盖普通持久箱子，因此补登记候选也必须覆盖同一范围内的普通种子。
        // 仅重建 Core 记录，不调用任何物理槽位 Write。
        var slots=Enumerable.Range(0,player.Items.Count)
            .Select(index=>SmapiPhysicalItemSlot.Player(player,index))
            .Concat(SmapiContainerDiscovery.PlainFounderChestSlots(player));
        var seeds=slots.Where(slot=>slot.Available())
            .Select(slot=>(Slot:slot,Item:slot.Read()))
            .Where(x=>x.Item is StardewValley.Object seed&&
                seed.GetType()==typeof(StardewValley.Object)&&!seed.bigCraftable.Value&&
                seed.Category==-74&&seed.modData.ContainsKey(SmapiMaterialBinding.Key))
            .ToArray();
        if(seeds.Length==0)return None();
        var snapshot=session.Store.Read();
        var saveId=snapshot.SaveId;
        CoreSaveState? Restore(CoreSaveSnapshot value)=>
            core.TryRestoreSave(saveId,value,out var restored)?restored:null;
        var current=Restore(snapshot);
        if(current==null)return new(0,JointCommitStatus.RecoveryRequired,Array.Empty<InventoryScanIssue>());
        var missing=seeds.Where(x=>SmapiMaterialBinding.Resolve(x.Item!,saveId,
            current.Lifecycle.Find).Status==MaterialBindingStatus.Missing).ToArray();
        if(missing.Length==0)return None();

        string checkpoint=session.Capture();
        var candidates=new List<(SmapiPhysicalItemSlot Slot,Item Item,ObservedInventorySlot Original,
            ObservedInventorySlot Unbound,HostFounderInitializationPlan Initialization)>();
        foreach(var entry in missing)
        {
            var item=entry.Item!;
            var address=entry.Slot.Address;
            var original=SmapiItemContainer.ObserveItem(address,item,core.Bindings);
            var view=SmapiItemFingerprint.View(item);
            if(view.ModData.Count!=1||original.Binding==null||
                !MaterialBindingCodec.TryDecode(original.Binding,out var binding)||binding==null||
                original.Binding!=MaterialBindingCodec.Encode(binding)||
                original.InheritanceCarrierBinding!=null||original.CarrierDefinitionId!=null||
                original.Quantity<=0||original.SpeciesId==null||
                !HostFounderCandidateSelection.IsEligibleSeed(true,
                    core.Bindings.Find("stardew",item.QualifiedItemId,MaterialRoles.Item),
                    core.Bindings.Find("stardew",item.QualifiedItemId,MaterialRoles.Seed),
                    original.SpeciesId)||
                core.Bindings.Find("stardew",item.QualifiedItemId,HostBreeding.SeedlingRole)!=null||
                !core.Definitions.TryGetSpecies(original.SpeciesId,out var species)||species==null)
                return Reject(address,"missing-founder-not-plain-seed");
            var unbound=original with {Binding=null,PhysicalFingerprint=SmapiItemFingerprint.Compute(item,true)};
            var initialization=HostFounderBootstrapPlanner.PlanReconstruction(secret,saveId,
                core.EffectiveRuleFingerprint!,address,original.SpeciesId,unbound.PhysicalFingerprint!,
                original.Quantity,binding,species,checkpoint,current.Lifecycle.Find,
                current.Lifecycle.FindCarrier,session.Store.Find);
            if(initialization.Status!=HostFounderPlanStatus.Prepared)
                return Reject(address,initialization.ErrorCode!);
            candidates.Add((entry.Slot,item,original,unbound,initialization));
        }

        // 多个缺失槽必须作为一个联合事务兑现；逐个登记会被其他孤儿导致的全库存扫描拒绝。
        var proofs=candidates.Select(c=>(c.Original,c.Unbound,c.Initialization.MaterialId!)).ToArray();
        var firstAddress=candidates[0].Original.Address;
        bool PhysicalItemsUnchanged()=>candidates.All(c=>c.Slot.Available()&&
            ReferenceEquals(c.Slot.Read(),c.Item)&&
            SmapiItemContainer.ObserveItem(c.Original.Address,c.Item,core.Bindings)==c.Original);
        IReadOnlyList<InventoryScanIssue> proofIssues=Array.Empty<InventoryScanIssue>();
        InventoryScanResult? ReadBefore(Func<string,TrackedMaterial?> find,
            Func<string,TrackedCarrier?>? findCarrier,out IReadOnlyList<ObservedInventorySlot> normalized)
        {
            normalized=Array.Empty<ObservedInventorySlot>();
            if(!PhysicalItemsUnchanged())
            {
                proofIssues=new[]{new InventoryScanIssue(firstAddress,"missing-founder-physical-slot-changed")};
                return null;
            }
            var scan=SmapiJointInventoryScanner.Scan(player,saveId,0,core.Bindings,find,
                out var observations,null,findCarrier,core.InheritanceDefinitions);
            proofIssues=scan.Issues;
            var verified=HostFounderBootstrapPlanner.NormalizeMissingPlainFounders(scan,observations,proofs);
            if(verified==null)return null;
            normalized=verified;
            var normalizedScan=InventoryScan.Scan(SmapiInventoryScanner.AdapterId,0,saveId,normalized,
                find,null,findCarrier,core.InheritanceDefinitions);
            proofIssues=normalizedScan.Issues;
            return normalizedScan;
        }
        var before=ReadBefore(current.Lifecycle.Find,current.Lifecycle.FindCarrier,out var observations);
        if(before?.Snapshot==null)
            return new(0,JointCommitStatus.Rejected,new[]{
                new InventoryScanIssue(firstAddress,"missing-founder-inventory-proof-rejected")
            }.Concat(proofIssues.Take(16)).ToArray());
        var baseline=before.Snapshot;
        var ids=candidates.Select(c=>c.Initialization.MaterialId!).OrderBy(id=>id,StringComparer.Ordinal).ToArray();
        string transactionId=HostStableIdentity.Derive(secret,"founder-reconstruction-transaction",
            new[]{saveId}.Concat(ids).ToArray());
        string fingerprint=HostStableIdentity.Fingerprint(new[]{"core.founder.reconstruction.v1",saveId,
            core.EffectiveRuleFingerprint!}.Concat(candidates.OrderBy(c=>c.Initialization.MaterialId,
                StringComparer.Ordinal).Select(c=>c.Initialization.Fingerprint!)).ToArray());
        if(session.Store.Find(transactionId)!=null)
            return Reject(firstAddress,"missing-founder-receipt-already-present");
        var changes=new List<InventorySlotChange>();
        foreach(var c in candidates)
        {
            var single=FounderInventoryPlan.Register(transactionId,baseline,c.Unbound,
                c.Initialization.MaterialId!);
            if(single==null)return Reject(c.Original.Address,"missing-founder-plan-rejected");
            changes.AddRange(single.Changes);
        }
        var plan=new GeneticInventoryPlan(transactionId,baseline.AdapterId,baseline.Revision,changes.ToArray());
        var guard=PhysicalInventoryGuard.ForPlan(baseline,plan,observations);
        if(guard==null||!GeneticInventoryValidation.TryProject(baseline,plan,out var projected)||
            projected==null)return Reject(firstAddress,"missing-founder-guard-rejected");

        var time=new GeneticTime("stardew:"+saveId,checked(Game1.stats.DaysPlayed*10000L+Game1.timeOfDay));
        var events=candidates.Select(c=>new GeneticEventDraft("core.material.founder.registered",
            c.Initialization.MaterialId!,JsonSerializer.Serialize(new {
                SpeciesId=c.Original.SpeciesId,Address=c.Original.Address,
                Quantity=c.Original.Quantity,PhysicalFingerprint=c.Unbound.PhysicalFingerprint,
                MissingFounderReconstruction=true}))).ToArray();
        var result=new CoreTransactions(session.Store,Restore).Prepare(
            transactionId,fingerprint,snapshot.Revision,state=>
            {
                try
                {
                    foreach(var c in candidates)
                    {
                        string materialId=c.Initialization.MaterialId!;
                        var founderRandom=random.Create(saveId,"founder",materialId,c.Initialization.Fingerprint!);
                        var founder=core.InitialMaterials.CreateTrackedFounder(state,c.Original.SpeciesId!,
                            materialId,c.Original.Quantity,time,
                            HostStableIdentity.Derive(secret,"founder-event",materialId),
                            HostStableIdentity.Derive(secret,"founder-node",materialId),
                            HostStableIdentity.Derive(secret,"founder-family",materialId),
                            founderRandom,null,HistoryLevel.Basic,null);
                        if(founder.Material.Kind!=GeneticMaterialKind.Individual||
                            founder.Material.Identity.SpeciesId!=c.Original.SpeciesId)return false;
                    }
                    return true;
                }
                catch(ArgumentException){return false;}
                catch(InvalidOperationException){return false;}
            },out var prepared,events);
        if(result.Status!=TransactionStatus.Prepared||prepared==null)
            return Reject(firstAddress,"missing-founder-core-prepare-rejected");

        var status=transactions.Execute(player,prepared,baseline,plan,guard,_=>null,
            HostJointRecoveryJournal.IsMissingFounderReconstruction,context=>
            {
                bool applied=false;
                GeneticInventorySnapshot? Before()=>ReadBefore(context.Current,context.CurrentCarrier,
                    out _)?.Snapshot;
                GeneticInventorySnapshot? After()=>!PhysicalItemsUnchanged()?null:
                    SmapiJointInventoryScanner.Scan(player,saveId,projected.Revision,core.Bindings,
                        context.Candidate,out _,null,context.CandidateCarrier,core.InheritanceDefinitions).Snapshot;
                bool Matches(GeneticInventorySnapshot? value,GeneticInventorySnapshot expected)=>
                    value!=null&&value.Revision==expected.Revision&&value.AdapterId==expected.AdapterId&&
                    value.Slots.ToHashSet().SetEquals(expected.Slots);
                return new HostJointInventoryAdapter(baseline,plan,context.Checkpoint,context.Journal,
                    ()=>(applied?After():Before())??throw new InvalidOperationException("Missing founder evidence changed."),
                    _=>
                    {
                        if(!Matches(Before(),baseline)||!Matches(After(),projected))
                            return PlayerSlotWriteStatus.Rejected;
                        applied=true;
                        return PlayerSlotWriteStatus.Applied;
                    },_=>Matches(Before(),baseline));
            });
        return status==JointCommitStatus.Committed
            ?new(candidates.Count,status,Array.Empty<InventoryScanIssue>())
            :new(0,status,new[]{new InventoryScanIssue(firstAddress,"missing-founder-transaction-"+status)});
    }

    /// <summary>
    /// 在存档边界补救“有绑定但材料记录缺失”的实体。仅当扫描异常全部是 Missing、
    /// 所有受影响实体均有明确映射且当前无待恢复日志时，才保持物理槽位不变，
    /// 以新的默认始祖事务重建缺失材料；不宣称恢复原基因型，也不覆盖已有材料或回执。
    /// </summary>
    internal FounderBootstrapReport RecoverOrphanedBindings(Farmer player)
    {
        FounderBootstrapReport None()=>new(0,null,Array.Empty<InventoryScanIssue>());
        if(!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player)||
            !session.CanBeginTransaction||!core.RulesFrozen||
            string.IsNullOrWhiteSpace(core.EffectiveRuleFingerprint))return None();
        var snapshot=session.Store.Read();
        string saveId=snapshot.SaveId;
        var state=session.Restore(snapshot);
        if(state==null)return new(0,JointCommitStatus.RecoveryRequired,Array.Empty<InventoryScanIssue>());
        var scan=SmapiJointInventoryScanner.Scan(player,saveId,0,core.Bindings,state.Lifecycle.Find,
            out var observations,null,state.Lifecycle.FindCarrier,core.InheritanceDefinitions);
        if(scan.Issues.Count==0)return None();
        if(scan.Issues.Any(issue=>issue.Code!=MaterialBindingStatus.Missing.ToString()))
            return new(0,JointCommitStatus.Rejected,scan.Issues);
        var byAddress=new Dictionary<InventoryAddress,ObservedInventorySlot>();
        foreach(var observation in observations)
            if(observation?.Address==null||!byAddress.TryAdd(observation.Address,observation))
                return new(0,JointCommitStatus.Rejected,scan.Issues);
        bool IsMissing(ObservedInventorySlot observation)
            =>observation?.Address!=null&&!string.IsNullOrWhiteSpace(observation.Binding)&&
                MaterialBindingCodec.TryDecode(observation.Binding,out var binding)&&binding!=null&&
                binding.SaveId==saveId&&state.Lifecycle.Find(binding.MaterialId)==null&&
                state.Lifecycle.FindCarrier(binding.MaterialId)==null;
        var candidates=new List<HostOrphanBindingRepairCandidate>();
        var addresses=new HashSet<InventoryAddress>();
        bool Collect(ObservedInventorySlot observation,bool plant,string qualifiedItemId)
        {
            if(observation?.Address==null||!addresses.Add(observation.Address)||
                string.IsNullOrWhiteSpace(observation.Binding)||
                !MaterialBindingCodec.TryDecode(observation.Binding,out var binding)||binding==null||
                binding.SaveId!=saveId||string.IsNullOrWhiteSpace(observation.SpeciesId)||
                observation.Quantity<=0||string.IsNullOrWhiteSpace(observation.PhysicalFingerprint)||
                !byAddress.TryGetValue(observation.Address,out var actual)||actual!=observation||
                state.Lifecycle.Find(binding.MaterialId)!=null||state.Lifecycle.FindCarrier(binding.MaterialId)!=null||
                !scan.Issues.Contains(new InventoryScanIssue(observation.Address,MaterialBindingStatus.Missing.ToString())))
                return false;
            if(plant)
            {
                if(observation.Quantity!=1||
                    !HostFounderCandidateSelection.TryGetAdoptedPlantTransaction(binding.MaterialId,out _))return false;
            }
            else if(!HostFounderBootstrapPlanner.IsCanonicalFounderId(binding.MaterialId))return false;
            candidates.Add(new(observation,binding.MaterialId,plant,qualifiedItemId));
            return true;
        }
        bool CollectItem(SmapiPhysicalItemSlot slot)
        {
            if(!slot.Available()||slot.Read() is not Item item||!SmapiBatchHook.IsManaged(item))return true;
            var observation=SmapiItemContainer.ObserveItem(slot.Address,item,core.Bindings);
            return !IsMissing(observation)||Collect(observation,false,item.QualifiedItemId);
        }
        for(int i=0;i<player.Items.Count;i++)
            if(!CollectItem(SmapiPhysicalItemSlot.Player(player,i)))
                return new(0,JointCommitStatus.Rejected,scan.Issues);
        foreach(var slot in SmapiContainerDiscovery.PlainFounderChestSlots(player,includeUnbound:true))
            if(!CollectItem(slot))return new(0,JointCommitStatus.Rejected,scan.Issues);
        foreach(var slot in SmapiContainerDiscovery.ShippingSlots(player))
            if(!CollectItem(slot))return new(0,JointCommitStatus.Rejected,scan.Issues);
        foreach(var plant in HostPlantSite.LoadedLocations().SelectMany(HostPlantSite.Enumerate))
        {
            var crop=plant.Crop;
            if(!crop.modData.TryGetValue(SmapiMaterialBinding.Key,out var rawBinding))continue;
            string seedId=crop.netSeedIndex.Value;
            var rawObservation=HostCropInventoryObservation.Create(plant.Location.NameOrUniqueName,
                (int)plant.Tile.X,(int)plant.Tile.Y,seedId,rawBinding,
                SmapiCropInventoryScanner.Fingerprint(plant.Location,(int)plant.Tile.X,(int)plant.Tile.Y,seedId,crop),
                core.Bindings,plant.IsPot);
            if(!IsMissing(rawObservation))continue;
            if(!IsEligibleRepairPlant(crop)||!PlantAvailable(plant)||!Collect(rawObservation,true,seedId))
                return new(0,JointCommitStatus.Rejected,scan.Issues);
        }
        if(candidates.Count!=scan.Issues.Count||
            !candidates.Select(candidate=>candidate.Observed.Address).ToHashSet().SetEquals(
                scan.Issues.Select(issue=>issue.Address)))
            return new(0,JointCommitStatus.Rejected,scan.Issues);
        var time=new GeneticTime("stardew:"+saveId,checked(Game1.stats.DaysPlayed*10000L+Game1.timeOfDay));
        var repaired=HostOrphanBindingRepair.Commit(core,session,secret,time,candidates,
            (candidateSnapshot,candidateState,remaining)=>{
                if(candidateSnapshot==null||candidateState==null)return "inventory-proof-unavailable";
                var after=SmapiJointInventoryScanner.Scan(player,saveId,candidateSnapshot.Revision,core.Bindings,
                    candidateState.Lifecycle.Find,out _,null,candidateState.Lifecycle.FindCarrier,core.InheritanceDefinitions);
                var expected=remaining.Select(candidate=>new InventoryScanIssue(candidate.Observed.Address,
                    MaterialBindingStatus.Missing.ToString())).ToHashSet();
                if(!after.Issues.ToHashSet().SetEquals(expected))
                    return "inventory-issues:"+string.Join(";",after.Issues.Take(4).Select(issue=>
                        issue.Code+"@"+issue.Address.ContainerId+":"+issue.Address.SlotId));
                if(remaining.Count!=0)return after.Snapshot==null?null:"unexpected-snapshot";
                if(after.Snapshot==null)return "inventory-snapshot-unavailable";
                var slots=after.Snapshot.Slots.ToDictionary(slot=>slot.Address);
                foreach(var candidate in candidates)
                {
                    if(!slots.TryGetValue(candidate.Observed.Address,out var slot)||
                        slot.MaterialId!=candidate.MaterialId||slot.Quantity!=candidate.Observed.Quantity)
                        return "repaired-slot-missing@"+candidate.Observed.Address.ContainerId+":"+
                            candidate.Observed.Address.SlotId;
                }
                return null;
            });
        if(repaired.Repaired>0)
            return new(repaired.Repaired,
                repaired.ErrorCode==null?JointCommitStatus.Committed:JointCommitStatus.Rejected,
                repaired.ErrorCode==null?Array.Empty<InventoryScanIssue>():
                    new[]{new InventoryScanIssue(candidates[0].Observed.Address,repaired.ErrorCode)});
        if(repaired.ErrorCode!=null)
            return new(0,JointCommitStatus.Rejected,
                new[]{new InventoryScanIssue(candidates[0].Observed.Address,repaired.ErrorCode)});
        return None();
    }

    /// <summary>
    /// 加载期一次性的显式物理对账：数量以当前物理槽位为准写回 Core，缺失绑定按当前默认材料规则重建，
    /// active 但无物理载体的记录标记为 lost。普通扫描保持只读；不写物品、箱子或作物槽位。
    /// </summary>
    internal FounderBootstrapReport ReconcilePhysicalInventory(Farmer player)
    {
        FounderBootstrapReport None()=>new(0,null,Array.Empty<InventoryScanIssue>());
        FounderBootstrapReport Failed(string code)=>new(0,JointCommitStatus.Rejected,
            new[]{new InventoryScanIssue(new("stardew.inventory","physical-reconciliation","0"),code)});
        if(!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player)||
            !session.CanBeginTransaction||!core.RulesFrozen||
            string.IsNullOrWhiteSpace(core.EffectiveRuleFingerprint))return None();
        var snapshot=session.Store.Read();
        string saveId=snapshot.SaveId;
        var state=session.Restore(snapshot);
        if(state==null)return new(0,JointCommitStatus.RecoveryRequired,Array.Empty<InventoryScanIssue>());
        var virtualSlots=HostPhysicalInventoryReconciliation.ReadVirtualSlots(core,state,saveId);
        if(virtualSlots==null)return Failed("host.physical-reconciliation.virtual-state");
        var scan=SmapiJointInventoryScanner.Scan(player,saveId,0,core.Bindings,state.Lifecycle.Find,
            out var observations,virtualSlots,state.Lifecycle.FindCarrier,core.InheritanceDefinitions);
        if(scan.Snapshot==null&&scan.Issues.Count==0)return Failed("host.physical-reconciliation.invalid-snapshot");
        var analysis=HostPhysicalInventoryReconciliation.Analyze(core,state,saveId,observations,scan.Issues);
        if(analysis.Plan==null)
            return analysis.ErrorCode==null?None():Failed(analysis.ErrorCode);
        var time=new GeneticTime("stardew:"+saveId,
            checked(Game1.stats.DaysPlayed*10000L+Game1.timeOfDay));
        var report=HostPhysicalInventoryReconciliation.Commit(core,session,secret,time,analysis.Plan,
            (candidateSnapshot,candidate)=>{
                var afterVirtual=HostPhysicalInventoryReconciliation.ReadVirtualSlots(core,candidate,saveId);
                if(afterVirtual==null)return "virtual-state";
                var after=SmapiJointInventoryScanner.Scan(player,saveId,candidateSnapshot.Revision,
                    core.Bindings,candidate.Lifecycle.Find,out var afterObs,afterVirtual,
                    candidate.Lifecycle.FindCarrier,core.InheritanceDefinitions);
                if(after.Snapshot==null||after.Issues.Count!=0)
                    return "inventory-not-clean:"+string.Join(";",after.Issues.Take(4).Select(issue=>
                        issue.Code+"@"+issue.Address.ContainerId+":"+issue.Address.SlotId));
                var check=HostPhysicalInventoryReconciliation.Analyze(core,candidate,saveId,afterObs,after.Issues);
                if(check.ErrorCode!=null)return "post-analysis:"+check.ErrorCode;
                return check.Plan==null?null:"post-plan-not-empty";
            });
        return report.Repaired>0
            ?new(report.Repaired,JointCommitStatus.Committed,Array.Empty<InventoryScanIssue>())
            :report.ErrorCode==null?None():Failed(report.ErrorCode);
    }

    private sealed record BindingTarget(ObservedInventorySlot Observed,string ObjectId,
        Item? Item,SmapiPhysicalItemSlot? Slot,HostPlant? Plant,
        IReadOnlyDictionary<string,string>? CropModData,bool Additional,string? StableItemFingerprint=null)
    {
        internal bool IsPlant=>Plant.HasValue;
    }

    private sealed record BindingCandidate(BindingTarget Target,string MaterialId,string Fingerprint,
        string? Population,TrackedMaterial? Parent,SmapiHarvestSupplementHook.Source? Source,
        GeneticRecord? Selected);

    /// <summary>判断现有普通植株是否具有明确的植物及对应收获物映射；野种与非作物仍沿用原版。</summary>
    internal bool IsEligibleUnboundPlant(Crop crop)=>
        crop!=null&&!crop.modData.ContainsKey(SmapiMaterialBinding.Key)&&IsEligiblePlantMappings(crop);

    private bool IsEligibleRepairPlant(Crop crop)=>
        crop!=null&&crop.modData.ContainsKey(SmapiMaterialBinding.Key)&&IsEligiblePlantMappings(crop);

    private bool IsEligiblePlantMappings(Crop crop)
    {
        if(crop==null||crop.dead.Value||crop.isWildSeedCrop()||crop.IsErrorCrop()||
            !HostPlantSite.TryGetRegularSeedId(crop,out var seedId)||
            crop.modData.ContainsKey(SmapiPlantingInputHook.UnmanagedSeedOriginKey)||
            crop.modData.ContainsKey(SmapiMaturityCycleStateCodec.Key)||
            crop.modData.ContainsKey(HarvestCropMutationMarkerCodec.Key)||
            core.Bindings.Find("stardew","(O)"+seedId,HostBreeding.SeedlingRole)!=null)
            return false;
        var plant=core.Bindings.Find("stardew",seedId,MaterialRoles.Plant);
        string harvestId="(O)"+crop.indexOfHarvest.Value;
        if(plant==null||plant.CarrierDefinitionId!=null||!cultivatedSpecies.Contains(plant.SpeciesId)||
            !core.Definitions.TryGetSpecies(plant.SpeciesId,out _))return false;
        return HostFounderCandidateSelection.IsEligibleMappedHarvest(
            core.Bindings.Find("stardew",harvestId,MaterialRoles.Item),
            core.Bindings.Find("stardew",harvestId,MaterialRoles.Harvest),plant.SpeciesId,true,false);
    }

    private string? ResolveItemSpecies(Item? item,bool explicitHarvestInput)
    {
        if(item is not StardewValley.Object obj||obj.bigCraftable.Value||item.Stack<=0||
            item.Stack>item.maximumStackSize()||SmapiBatchHook.IsManaged(item)||
            core.Bindings.Find("stardew",item.QualifiedItemId,HostBreeding.SeedlingRole)!=null)return null;
        string id=item.QualifiedItemId;
        if(id is "(O)770" or "(O)MixedFlowerSeeds" or "(O)495" or "(O)496" or "(O)497" or "(O)498")return null;
        var itemMap=core.Bindings.Find("stardew",id,MaterialRoles.Item);
        if(itemMap==null||string.IsNullOrWhiteSpace(itemMap.SpeciesId)||
            !core.Definitions.TryGetSpecies(itemMap.SpeciesId,out _))return null;
        string species=itemMap.SpeciesId;
        if(HostFounderCandidateSelection.IsEligibleSeed(true,itemMap,
            core.Bindings.Find("stardew",id,MaterialRoles.Seed),species))return species;
        var rules=core.ReproductionRules.ForSpecies(species);
        bool clonalOnly=rules.Count>0&&rules.All(rule=>rule.Mode==ReproductionMode.Clonal);
        return HostFounderCandidateSelection.IsEligibleMappedHarvest(itemMap,
            core.Bindings.Find("stardew",id,MaterialRoles.Harvest),species,
            cultivatedSpecies.Contains(species),clonalOnly,explicitHarvestInput)?species:null;
    }

    /// <summary>机器输入同样使用统一登记；只接受调用方确认的准确物品实例。</summary>
    internal bool TryRegisterMappedHarvestInput(Farmer player,int index,Item expected)
    {
        if(player==null||expected==null||index<0||index>=player.Items.Count||
            !ReferenceEquals(player.Items[index],expected)||SmapiBatchHook.IsManaged(expected)||
            !session.CanBeginTransaction)return false;
        var report=RegisterMappedPlayerItems(player,allowMappedHarvest:true,onlyIndex:index);
        return report.Issues.Count==0&&report.Registered==1&&
            report.LastStatus==JointCommitStatus.Committed&&
            ReferenceEquals(player.Items[index],expected)&&SmapiBatchHook.IsManaged(expected);
    }

    /// <summary>
    /// 一个稳定观察、一个候选、一个联合事务。背包入口与来源无关，只有显式世界边界才扫描普通箱子和植株。
    /// 可信同种收获亲本优先；无可信来源使用现有默认始祖群体。已有身份不修写、不覆盖。
    /// </summary>
    internal FounderBootstrapReport RegisterMappedPlayerItems(Farmer player,
        bool allowMappedHarvest=false,int? onlyIndex=null,string? populationName=null,
        string? sourceType=null,string? sourceId=null,bool includeWorld=false)
    {
        FounderBootstrapReport None()=>new(0,null,Array.Empty<InventoryScanIssue>());
        FounderBootstrapReport Reject()=>new(0,JointCommitStatus.Rejected,Array.Empty<InventoryScanIssue>());
        if(!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player)||
            !session.CanBeginTransaction||!core.RulesFrozen||string.IsNullOrWhiteSpace(core.EffectiveRuleFingerprint))
            return Reject();
        if((sourceType!=null||sourceId!=null)&&
            !HostFounderSourceIdentifier.TryNormalizeOptional(sourceType,sourceId,out sourceType,out sourceId))
            return Reject();
        if(onlyIndex.HasValue&&(onlyIndex.Value<0||onlyIndex.Value>=player.Items.Count))return None();
        includeWorld=includeWorld&&onlyIndex==null;

        // 真实对象引用只是本次同步调用的证据，不保存第二份库存。
        var targets=CollectUnboundBindingTargets(player,allowMappedHarvest,onlyIndex,includeWorld);

        if(targets.Count==0)
        {
            SmapiHarvestSupplementHook.CompleteInventoryCandidates(Array.Empty<Item>(),resetFlag:onlyIndex==null);
            return None();
        }
        if(targets.Select(target=>target.Observed.Address).Distinct().Count()!=targets.Count||
            targets.Where(target=>target.Item!=null).Select(target=>target.Item!).Distinct(ReferenceEqualityComparer.Instance).Count()
                !=targets.Count(target=>target.Item!=null))return Reject();

        var pending=SmapiHarvestSupplementHook.InventoryCandidates(player)
            .ToDictionary(entry=>entry.Item,entry=>entry.Proof,(IEqualityComparer<Item>)ReferenceEqualityComparer.Instance);
        var snapshot=session.Store.Read();
        var saveId=snapshot.SaveId;
        var current=TransactionStateCache.ReadOnlyState(snapshot,session.Restore);
        if(current==null)return new(0,JointCommitStatus.RecoveryRequired,Array.Empty<InventoryScanIssue>());
        var fingerprints=new HostCropFingerprintCache();
        var scan=SmapiJointInventoryScanner.Scan(player,saveId,0,core.Bindings,current.Lifecycle.Find,
            out var observations,targets.Where(target=>target.Additional).Select(target=>target.Observed).ToArray(),
            current.Lifecycle.FindCarrier,core.InheritanceDefinitions,fingerprints);
        if(scan.Snapshot==null||scan.Issues.Count!=0)return new(0,JointCommitStatus.Rejected,scan.Issues);
        var baseline=scan.Snapshot;
        var observedByAddress=observations.ToDictionary(slot=>slot.Address);
        if(targets.Any(target=>!observedByAddress.TryGetValue(target.Observed.Address,out var actual)||
            actual!=target.Observed||!MatchesTarget(target)))return Reject();
        // 存在未绑定的活跃材料时，不为同物种同数量的未绑定实体生成新始祖；
        // 优先等待绑定恢复证据，避免把“仅绑定失败”误变成重复遗传记录。
        var orphanCandidates=snapshot.Lifecycle.Materials.Where(material=>
            material.State=="core.active"&&material.Record.MaterialId!=null&&
            !baseline.Slots.Any(slot=>slot.MaterialId==material.Record.MaterialId)).ToArray();
        if(orphanCandidates.Length>0)
        {
            targets=targets.Where(target=>!orphanCandidates.Any(material=>
                material.Record.Material.Identity.SpeciesId==target.Observed.SpeciesId&&
                material.Quantity==target.Observed.Quantity)).ToList();
            if(targets.Count==0)
            {
                SmapiHarvestSupplementHook.CompleteInventoryCandidates(Array.Empty<Item>(),resetFlag:onlyIndex==null);
                return new(0,JointCommitStatus.Rejected,Array.Empty<InventoryScanIssue>());
            }
        }

        targets=targets.OrderBy(target=>target.Observed.Address.ContainerId,StringComparer.Ordinal)
            .ThenBy(target=>target.Observed.Address.SlotId,StringComparer.Ordinal).ToList();
        string transactionId=HostStableIdentity.Derive(secret,"unified-binding-transaction",new[]{
            saveId,snapshot.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture)
        }.Concat(targets.SelectMany(target=>new[]{target.Observed.Address.ContainerId,
            target.Observed.Address.SlotId,target.Observed.PhysicalFingerprint!,
            target.Observed.Quantity.ToString(System.Globalization.CultureInfo.InvariantCulture)})).ToArray());
        if(session.Store.Find(transactionId)!=null)return Reject();

        var candidates=new List<BindingCandidate>(targets.Count);
        foreach(var target in targets)
        {
            var observed=target.Observed;
            string species=observed.SpeciesId!;
            string materialId,fingerprint;
            string? population=null;
            TrackedMaterial? parent=null;
            SmapiHarvestSupplementHook.Source? source=null;
            if(target.Item is { } item&&pending.TryGetValue(item,out var proof)&&
                proof.Source.SaveId==saveId&&proof.Source.Cycle>=0&&proof.QualifiedItemId==target.ObjectId&&
                proof.SpeciesId==species&&proof.Quantity==observed.Quantity&&proof.Fingerprint==observed.PhysicalFingerprint&&
                HarvestPreparation.HasAnyReceipt(session.Store,proof.Source.ParentId,proof.Source.Cycle))
            {
                source=proof.Source;
                if(source.QualifiedItemId==target.ObjectId&&source.SpeciesId==species&&
                    source.Parent is { } exact&&exact.Record.MaterialId==source.ParentId&&
                    exact.Record.Material.Identity.SpeciesId==species&&
                    exact.Record.Material.Kind==GeneticMaterialKind.Individual)
                    parent=exact;
            }
            if(target.IsPlant)
            {
                materialId=HostFounderCandidateSelection.DeriveAdoptedPlantIdentity(secret,transactionId,observed.Address);
                fingerprint=HostStableIdentity.Fingerprint("host.unified.plant.v1",transactionId,
                    materialId,core.EffectiveRuleFingerprint!,observed.PhysicalFingerprint!);
            }
            else if(parent!=null)
            {
                materialId=HostStableIdentity.Derive(secret,"harvest-supplement-material",transactionId,
                    source!.ParentId,observed.Address.ContainerId,observed.Address.SlotId);
                fingerprint=HostStableIdentity.Fingerprint("host.unified.inherited.v1",transactionId,materialId);
            }
            else
            {
                var definition=core.Definitions.TryGetSpecies(species,out var found)?found:null;
                HostFounderSourceRequest? request=sourceType==null?null:new(species,sourceType,sourceId);
                var initialization=HostFounderBootstrapPlanner.Plan(secret,saveId,core.EffectiveRuleFingerprint!,
                    observed.Address,species,observed.PhysicalFingerprint!,observed.Quantity,populationName,
                    request,definition,resolveFounderSource,current.Lifecycle.Find,current.Lifecycle.FindCarrier,
                    session.Store.Find);
                if(initialization.Status==HostFounderPlanStatus.Rejected)
                    return new(0,JointCommitStatus.Rejected,new[]{new InventoryScanIssue(observed.Address,initialization.ErrorCode!)});
                materialId=initialization.MaterialId!;
                fingerprint=initialization.Fingerprint!;
                population=initialization.Population;
            }
            if(current.Lifecycle.Find(materialId)!=null||current.Lifecycle.FindCarrier(materialId)!=null)return Reject();

            GeneticRecord? selected=null;
            // 优先匹配已观察花色；不存在匹配默认基因型时保留物品原色，按默认群体登记。
            if(parent==null)
            {
                FlowerColor? color=null;
                if(target.Item is ColoredObject colored)
                {
                    var value=colored.color.Value;
                    color=new FlowerColor(value.R,value.G,value.B);
                }
                else if(target.Plant is { } plant&&plant.Crop.programColored.Value)
                {
                    var value=plant.Crop.tintColor.Value;
                    color=new FlowerColor(value.R,value.G,value.B);
                }
                if(color!=null)
                {
                    var founderRandom=random.Create(saveId,"founder",materialId,fingerprint);
                    var selection=new FlowerFounderSelection(core.Validation,core.Phenotypes,core.Effects);
                    selected=selection.Select(core.InitialMaterials,species,color,founderRandom,population);
                    // Unknown third-party color is not evidence of a particular genotype; keep the physical color and use the default founder.
                }
            }
            candidates.Add(new(target,materialId,fingerprint,population,parent,source,selected));
        }
        if(candidates.Count==0)
        {
            SmapiHarvestSupplementHook.CompleteInventoryCandidates(Array.Empty<Item>(),resetFlag:onlyIndex==null);
            return None();
        }
        var plan=FounderInventoryPlan.RegisterMany(transactionId,baseline,
            candidates.Select(candidate=>(candidate.Target.Observed,candidate.MaterialId)).ToArray());
        if(plan==null||!GeneticInventoryValidation.TryProject(baseline,plan,out var projected)||projected==null)return Reject();
        var guard=PhysicalInventoryGuard.ForPlan(baseline,plan,observations);
        if(guard==null)return Reject();
        var events=candidates.Select(candidate=>new GeneticEventDraft(
            candidate.Parent!=null?"core.material.harvest.supplement.registered":"core.material.founder.registered",
            candidate.MaterialId,JsonSerializer.Serialize(new
            {
                UnifiedBinding=true,SaveId=saveId,BindingKind=candidate.Target.IsPlant?"plant":"item",
                SpeciesId=candidate.Target.Observed.SpeciesId,Address=candidate.Target.Observed.Address,
                Quantity=candidate.Target.Observed.Quantity,PhysicalFingerprint=candidate.Target.Observed.PhysicalFingerprint,
                QualifiedItemId=candidate.Target.ObjectId,Inherited=candidate.Parent!=null,
                ParentId=candidate.Parent!=null?candidate.Source?.ParentId:null,
                Cycle=candidate.Parent!=null?candidate.Source?.Cycle:null
            }))).ToArray();
        string transactionFingerprint=HostStableIdentity.Fingerprint(new[]{
            "host.unified.binding.v1",core.EffectiveRuleFingerprint!,transactionId
        }.Concat(candidates.Select(candidate=>candidate.Fingerprint))
            .Concat(events.Select(evt=>evt.Payload)).ToArray());
        var time=new GeneticTime("stardew:"+saveId,checked(Game1.stats.DaysPlayed*10000L+Game1.timeOfDay));
        var result=new CoreTransactions(session.Store,session.Restore).Prepare(
            transactionId,transactionFingerprint,snapshot.Revision,state=>
            {
                try
                {
                    foreach(var candidate in candidates)
                    {
                        var observed=candidate.Target.Observed;
                        if(candidate.Parent is { } parent)
                            state.Lifecycle.Track(parent.Record with {MaterialId=null},candidate.MaterialId,
                                observed.Quantity,time,transactionId+":"+candidate.MaterialId,parent.Level);
                        else
                        {
                            var founder=candidate.Selected!=null
                                ?core.InitialMaterials.CreateTrackedFounder(state,candidate.Selected,observed.SpeciesId!,
                                    candidate.MaterialId,observed.Quantity,time,
                                    HostStableIdentity.Derive(secret,"founder-event",candidate.MaterialId),
                                    HostStableIdentity.Derive(secret,"founder-node",candidate.MaterialId),
                                    HostStableIdentity.Derive(secret,"founder-family",candidate.MaterialId))
                                :core.InitialMaterials.CreateTrackedFounder(state,observed.SpeciesId!,
                                    candidate.MaterialId,observed.Quantity,time,
                                    HostStableIdentity.Derive(secret,"founder-event",candidate.MaterialId),
                                    HostStableIdentity.Derive(secret,"founder-node",candidate.MaterialId),
                                    HostStableIdentity.Derive(secret,"founder-family",candidate.MaterialId),
                                    random.Create(saveId,"founder",candidate.MaterialId,candidate.Fingerprint),
                                    candidate.Population,HistoryLevel.Basic,null);
                            if(founder.Material.Kind!=GeneticMaterialKind.Individual||
                                founder.Material.Identity.SpeciesId!=observed.SpeciesId)return false;
                        }
                    }
                    return true;
                }
                catch(ArgumentException){return false;}
                catch(InvalidOperationException){return false;}
            },out var prepared,events);
        if(result.Status!=TransactionStatus.Prepared||prepared==null)return Reject();

        // 对普通箱子补充未绑定观察（生产扫描本来仅观察已绑定箱子物品）；实际写入后仍由标准扫描确认。
        var status=transactions.Execute(player,prepared,baseline,plan,guard,_=>null,
            HostJointRecoveryJournal.IsUnifiedBindingInventoryOnly,context=>
            {
                bool applied=false;
                GeneticInventorySnapshot? Read(bool after)
                {
                    if(!after&&!candidates.All(candidate=>MatchesTarget(candidate.Target)))return null;
                    var additional=after?Array.Empty<ObservedInventorySlot>():
                        candidates.Where(candidate=>candidate.Target.Additional).Select(candidate=>candidate.Target.Observed).ToArray();
                    var read=SmapiJointInventoryScanner.Scan(player,saveId,
                        after?projected.Revision:baseline.Revision,core.Bindings,
                        after?context.Candidate:context.Current,out var latest,additional,
                        after?context.CandidateCarrier:context.CurrentCarrier,core.InheritanceDefinitions,fingerprints);
                    if(read.Snapshot==null||read.Issues.Count!=0)return null;
                    if(!after&&!guard.Matches(baseline.Revision,latest,
                        latest.Select(slot=>slot.Address.ContainerId).Append(SmapiItemContainer.Player(player).Id)
                            .ToHashSet(StringComparer.Ordinal),baseline.AdapterId))return null;
                    return read.Snapshot;
                }
                bool Verify()=>candidates.All(candidate=>MatchesBoundTarget(candidate,saveId))&&
                    Read(true) is { } actual&&actual.Slots.ToHashSet().SetEquals(projected.Slots);
                PlayerSlotWriteStatus Apply(GeneticInventoryPlan _)
                {
                    if(!candidates.All(candidate=>MatchesTarget(candidate.Target)))return PlayerSlotWriteStatus.Rejected;
                    var mutations=candidates.Select(candidate=>BuildMutation(candidate,context,saveId)).ToList();
                    mutations.Add(new HostSlotMutation(Verify,()=>true));
                    var appliedStatus=HostSlotMutationBatch.Apply(mutations);
                    if(appliedStatus==PlayerSlotWriteStatus.Applied)applied=true;
                    return appliedStatus;
                }
                return new HostJointInventoryAdapter(baseline,plan,context.Checkpoint,context.Journal,
                    ()=>Read(applied)??throw new InvalidOperationException("Unified binding evidence changed."),
                    Apply,_=>candidates.All(candidate=>MatchesTarget(candidate.Target)));
            });
        if(status==JointCommitStatus.Committed)
            SmapiHarvestSupplementHook.CompleteInventoryCandidates(candidates.Select(candidate=>candidate.Target.Item).OfType<Item>(),
                resetFlag:onlyIndex==null);
        return new(status==JointCommitStatus.Committed?candidates.Count:0,status,Array.Empty<InventoryScanIssue>());
    }

    /// <summary>
    /// 在生成新始祖前，先按已提交的 UnifiedBinding 回执恢复未绑定实体与既有活跃材料的精确关系。
    /// 仅接受地址、物种、数量、物品 ID 与物理指纹全部一致且唯一匹配的回执；不覆盖损坏绑定，
    /// 也不修改既有 Core 材料，只通过联合库存事务恢复实体绑定。
    /// </summary>
    internal FounderBootstrapReport RecoverProvenBindings(Farmer player)
    {
        FounderBootstrapReport None()=>new(0,null,Array.Empty<InventoryScanIssue>());
        if(!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player)||
            !session.CanBeginTransaction||!core.RulesFrozen||
            string.IsNullOrWhiteSpace(core.EffectiveRuleFingerprint))return None();
        var targets=CollectUnboundBindingTargets(player,false,null,true);
        if(targets.Count==0)return None();
        FounderBootstrapReport Reject(string code)=>new(0,JointCommitStatus.Rejected,
            new[]{new InventoryScanIssue(targets[0].Observed.Address,code)});
        if(targets.Select(target=>target.Observed.Address).Distinct().Count()!=targets.Count)
            return Reject("binding-recovery-duplicate-target");
        var snapshot=session.Store.Read();
        string saveId=snapshot.SaveId;
        var current=TransactionStateCache.ReadOnlyState(snapshot,session.Restore);
        if(current==null)return new(0,JointCommitStatus.RecoveryRequired,Array.Empty<InventoryScanIssue>());
        var fingerprints=new HostCropFingerprintCache();
        var scan=SmapiJointInventoryScanner.Scan(player,saveId,0,core.Bindings,current.Lifecycle.Find,
            out var observations,targets.Where(target=>target.Additional).Select(target=>target.Observed).ToArray(),
            current.Lifecycle.FindCarrier,core.InheritanceDefinitions,fingerprints);
        if(scan.Snapshot==null||scan.Issues.Count!=0)return new(0,JointCommitStatus.Rejected,scan.Issues);
        var baseline=scan.Snapshot;
        var observedByAddress=observations.ToDictionary(slot=>slot.Address);
        if(targets.Any(target=>!observedByAddress.TryGetValue(target.Observed.Address,out var actual)||
            actual!=target.Observed||!MatchesTarget(target)))return Reject("binding-recovery-target-changed");
        var bound=baseline.Slots.Select(slot=>slot.MaterialId).ToHashSet(StringComparer.Ordinal);
        var matches=new List<(BindingTarget Target,HostBindingRecoveryCandidate Candidate)>();
        foreach(var target in targets.OrderBy(target=>target.Observed.Address.ContainerId,StringComparer.Ordinal)
            .ThenBy(target=>target.Observed.Address.SlotId,StringComparer.Ordinal))
        {
            if(!HostBindingRecovery.TryFindProvenMaterial(target.Observed,target.ObjectId,target.IsPlant,saveId,
                current,session.Receipts,bound,out var found)||found==null||
                !bound.Add(found.MaterialId))continue;
            matches.Add((target,found));
        }
        if(matches.Count==0)return None();
        string transactionId=HostStableIdentity.Derive(secret,"binding-recovery-transaction",
            new[]{saveId,snapshot.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture)}
                .Concat(matches.SelectMany(match=>new[]{match.Target.Observed.Address.ContainerId,
                    match.Target.Observed.Address.SlotId,match.Candidate.MaterialId,
                    match.Candidate.SourceReceiptId})).ToArray());
        if(session.Store.Find(transactionId)!=null)return Reject("binding-recovery-transaction-exists");
        var plan=FounderInventoryPlan.RegisterMany(transactionId,baseline,
            matches.Select(match=>(match.Target.Observed,match.Candidate.MaterialId)).ToArray());
        if(plan==null||!GeneticInventoryValidation.TryProject(baseline,plan,out var projected)||projected==null)
            return Reject("binding-recovery-plan-rejected");
        var guard=PhysicalInventoryGuard.ForPlan(baseline,plan,observations);
        if(guard==null)return Reject("binding-recovery-guard-rejected");
        var candidates=matches.Select(match=>new BindingCandidate(match.Target,match.Candidate.MaterialId,
            string.Empty,null,null,null,null)).ToList();
        var events=matches.Select(match=>new GeneticEventDraft("core.material.binding.recovered",
            match.Candidate.MaterialId,JsonSerializer.Serialize(new {
                BindingRecovered=true,SaveId=saveId,BindingKind=match.Candidate.IsPlant?"plant":"item",
                SpeciesId=match.Candidate.Observed.SpeciesId,Address=match.Candidate.Observed.Address,
                Quantity=match.Candidate.Observed.Quantity,
                PhysicalFingerprint=match.Candidate.Observed.PhysicalFingerprint,
                QualifiedItemId=match.Candidate.QualifiedItemId,
                SourceReceiptId=match.Candidate.SourceReceiptId
            }))).ToArray();
        string transactionFingerprint=HostStableIdentity.Fingerprint(new[]{
            "host.binding.recovery.v1",core.EffectiveRuleFingerprint!,transactionId
        }.Concat(matches.Select(match=>match.Candidate.MaterialId+"|"+match.Candidate.SourceReceiptId+"|"+
            match.Target.Observed.Binding+"|"+match.Target.Observed.PhysicalFingerprint)).ToArray());
        var result=new CoreTransactions(session.Store,session.Restore).Prepare(
            transactionId,transactionFingerprint,snapshot.Revision,_=>true,out var prepared,events);
        if(result.Status!=TransactionStatus.Prepared||prepared==null)
            return Reject("binding-recovery-prepare-failed");
        if(!CoreSaveCodec.TryDecode(prepared.CandidateJson,out var afterSnapshot)||
            afterSnapshot==null||!core.TryRestoreSave(saveId,afterSnapshot,out var afterState)||afterState==null)
            return Reject("binding-recovery-candidate-unavailable");
        var afterScan=SmapiJointInventoryScanner.Scan(player,saveId,afterSnapshot.Revision,core.Bindings,
            afterState.Lifecycle.Find,out _,null,afterState.Lifecycle.FindCarrier,core.InheritanceDefinitions);
        if(afterScan.Snapshot==null||afterScan.Issues.Count!=0||
            !afterScan.Snapshot.Slots.ToHashSet().SetEquals(projected.Slots))
            return Reject("binding-recovery-inventory-proof-failed");
        var status=transactions.Execute(player,prepared,baseline,plan,guard,_=>null,
            HostJointRecoveryJournal.IsBindingRecoveryInventoryOnly,context=>
            {
                bool applied=false;
                GeneticInventorySnapshot? Read(bool after)
                {
                    if(!after&&!candidates.All(candidate=>MatchesTarget(candidate.Target)))return null;
                    var additional=after?Array.Empty<ObservedInventorySlot>():
                        candidates.Where(candidate=>candidate.Target.Additional).Select(candidate=>candidate.Target.Observed).ToArray();
                    var read=SmapiJointInventoryScanner.Scan(player,saveId,
                        after?projected.Revision:baseline.Revision,core.Bindings,
                        after?context.Candidate:context.Current,out var latest,additional,
                        after?context.CandidateCarrier:context.CurrentCarrier,core.InheritanceDefinitions,fingerprints);
                    if(read.Snapshot==null||read.Issues.Count!=0)return null;
                    if(!after&&!guard.Matches(baseline.Revision,latest,
                        latest.Select(slot=>slot.Address.ContainerId).Append(SmapiItemContainer.Player(player).Id)
                            .ToHashSet(StringComparer.Ordinal),baseline.AdapterId))return null;
                    return read.Snapshot;
                }
                bool Verify()=>candidates.All(candidate=>MatchesBoundTarget(candidate,saveId))&&
                    Read(true) is { } actual&&actual.Slots.ToHashSet().SetEquals(projected.Slots);
                PlayerSlotWriteStatus Apply(GeneticInventoryPlan _)
                {
                    if(!candidates.All(candidate=>MatchesTarget(candidate.Target)))return PlayerSlotWriteStatus.Rejected;
                    var mutations=candidates.Select(candidate=>BuildMutation(candidate,context,saveId)).ToList();
                    mutations.Add(new HostSlotMutation(Verify,()=>true));
                    var appliedStatus=HostSlotMutationBatch.Apply(mutations);
                    if(appliedStatus==PlayerSlotWriteStatus.Applied)applied=true;
                    return appliedStatus;
                }
                return new HostJointInventoryAdapter(baseline,plan,context.Checkpoint,context.Journal,
                    ()=>Read(applied)??throw new InvalidOperationException("Recovered binding evidence changed."),
                    Apply,_=>candidates.All(candidate=>MatchesTarget(candidate.Target)));
            });
        return new(status==JointCommitStatus.Committed?matches.Count:0,status,Array.Empty<InventoryScanIssue>());
    }

    private List<BindingTarget> CollectUnboundBindingTargets(Farmer player,bool allowMappedHarvest,
        int? onlyIndex,bool includeWorld)
    {
        var targets=new List<BindingTarget>();
        void CollectItem(SmapiPhysicalItemSlot slot,bool additional)
        {
            if(!slot.Available()||slot.Read() is not Item item)return;
            string? species=ResolveItemSpecies(item,allowMappedHarvest&&onlyIndex!=null);
            if(species==null)return;
            var observed=SmapiItemContainer.ObserveItem(slot.Address,item,core.Bindings);
            if(observed.Binding==null&&observed.InheritanceCarrierBinding==null&&
                observed.SpeciesId==species&&observed.CarrierDefinitionId==null&&
                !string.IsNullOrWhiteSpace(observed.PhysicalFingerprint))
                targets.Add(new(observed,item.QualifiedItemId,item,slot,null,null,additional,SmapiItemFingerprint.Compute(item,true)));
        }
        for(int i=onlyIndex??0;i<(onlyIndex.HasValue?onlyIndex.Value+1:player.Items.Count);i++)
            CollectItem(SmapiPhysicalItemSlot.Player(player,i),false);
        if(includeWorld)
        {
            foreach(var slot in SmapiContainerDiscovery.PlainFounderChestSlots(player,includeUnbound:true))
                CollectItem(slot,true);
            foreach(var plant in HostPlantSite.LoadedLocations().SelectMany(HostPlantSite.Enumerate))
            {
                if(!IsEligibleUnboundPlant(plant.Crop)||!PlantAvailable(plant))continue;
                string seedId=plant.Crop.netSeedIndex.Value;
                var original=SmapiCropMaterialBinding.ReadModData(plant.Crop);
                var observed=HostCropInventoryObservation.Create(plant.Location.NameOrUniqueName,
                    (int)plant.Tile.X,(int)plant.Tile.Y,seedId,null,
                    SmapiCropInventoryScanner.Fingerprint(plant.Location,(int)plant.Tile.X,(int)plant.Tile.Y,seedId,plant.Crop),
                    core.Bindings,plant.IsPot);
                targets.Add(new(observed,seedId,null,null,plant,original,false));
            }
        }
        return targets;
    }

    private static bool PlantAvailable(HostPlant plant)
        =>ReferenceEquals(HostPlantSite.FindUniqueLoaded(plant.Location.NameOrUniqueName),plant.Location)&&
            HostPlantSite.Matches(plant.Location,plant.Tile,plant.Dirt,plant.IsPot)&&
            ReferenceEquals(plant.Dirt.crop,plant.Crop)&&ReferenceEquals(plant.Crop.Dirt,plant.Dirt)&&
            ReferenceEquals(plant.Crop.currentLocation,plant.Location)&&plant.Crop.tilePosition==plant.Tile&&
            !plant.Crop.dead.Value&&!plant.Dirt.modData.ContainsKey(HarvestCropMutationMarkerCodec.RemovalKey);

    private bool MatchesTarget(BindingTarget target)
    {
        if(target.Plant is { } plant)
            return PlantAvailable(plant)&&plant.Crop.netSeedIndex.Value==target.ObjectId&&
                IsEligibleUnboundPlant(plant.Crop)&&
                HostCropBindingGuard.MatchesOriginal(target.CropModData!,SmapiCropMaterialBinding.ReadModData(plant.Crop));
        return target.Slot is { } slot&&slot.Available()&&target.Item is { } item&&
            ReferenceEquals(slot.Read(),item)&&item.QualifiedItemId==target.ObjectId&&
            !SmapiBatchHook.IsManaged(item)&&
            SmapiItemContainer.ObserveItem(slot.Address,item,core.Bindings)==target.Observed;
    }

    private static bool MatchesBoundTarget(BindingCandidate candidate,string saveId)
    {
        var target=candidate.Target;
        string encoded=MaterialBindingCodec.Encode(new(1,saveId,candidate.MaterialId));
        if(target.Plant is { } plant)
            return PlantAvailable(plant)&&plant.Crop.netSeedIndex.Value==target.ObjectId&&
                HostCropBindingGuard.MatchesNewBinding(target.CropModData!,SmapiCropMaterialBinding.ReadModData(plant.Crop),
                    SmapiMaterialBinding.Key,encoded);
        return target.Item is { } item&&target.Slot is { } slot&&slot.Available()&&
            ReferenceEquals(slot.Read(),item)&&item.Stack==target.Observed.Quantity&&
            item.QualifiedItemId==target.ObjectId&&
            item.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw)&&raw==encoded&&
            SmapiItemFingerprint.Compute(item,true)==target.StableItemFingerprint;
    }

    private HostSlotMutation BuildMutation(BindingCandidate candidate,HostJointInventoryContext context,string saveId)
    {
        var target=candidate.Target;
        var observed=target.Observed;
        if(target.Plant is { } plant)
        {
            SmapiCropBindingAttempt? attempt=null;
            bool Apply()=>MatchesTarget(target)&&SmapiCropMaterialBinding.TryBind(plant.Location,plant.Tile,
                plant.Crop,target.ObjectId,saveId,candidate.MaterialId,observed.SpeciesId!,
                target.CropModData!,core.Bindings,context.Candidate,out attempt,allowLoadedLocation:true)==SmapiCropBindingStatus.Applied;
            bool Rollback()=>attempt!=null?attempt.TryRollback():MatchesTarget(target);
            return new(Apply,Rollback);
        }
        var item=target.Item!;
        bool SameSlot()=>target.Slot!.Available()&&ReferenceEquals(target.Slot.Read(),item);
        return new HostSlotMutation(
            ()=>MatchesTarget(target)&&SmapiMaterialBinding.TryBind(item,saveId,candidate.MaterialId,observed.Quantity,
                observed.PhysicalFingerprint!,null,context.Candidate,observed.SpeciesId!,GeneticMaterialKind.Individual),
            ()=>SameSlot()&&SmapiMaterialBinding.TryRollbackNewBinding(item,saveId,candidate.MaterialId,null,
                observed.PhysicalFingerprint!));
    }
}
