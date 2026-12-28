using System.Globalization;
using System.Text.Json;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Events;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Inheritance;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Operations;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Host;

internal sealed record HostPhysicalQuantityRepair(bool IsCarrier,string MaterialId,int PhysicalQuantity,
    int CoreQuantity,InventoryAddress Address);

internal sealed record HostPhysicalMissingRepair(bool IsPlant,ObservedInventorySlot Observed,string SpeciesId,
    string MaterialId);

internal sealed record HostPhysicalExtraRepair(bool IsCarrier,string MaterialId,string CoreState);

internal sealed record HostPhysicalReconciliationPlan(
    IReadOnlyList<HostPhysicalQuantityRepair> Quantities,
    IReadOnlyList<HostPhysicalMissingRepair> Missing,
    IReadOnlyList<HostPhysicalExtraRepair> Extras)
{
    internal int Count=>Quantities.Count+Missing.Count+Extras.Count;
}

internal sealed record HostPhysicalReconciliationAnalysis(HostPhysicalReconciliationPlan? Plan,string? ErrorCode);

internal sealed record HostPhysicalReconciliationReport(int Repaired,string? ErrorCode);

/// <summary>
/// 加载期的显式物理对账：仅修复已绑定物理槽位与 Core 的数量差异、缺失绑定材料及无物理载体的 active 记录。
/// 普通扫描保持只读；修复只提交 Core 生命周期与显式回执，不写物品/箱子/作物槽位或存档文件。
/// </summary>
internal static class HostPhysicalInventoryReconciliation
{
    internal static IReadOnlyList<ObservedInventorySlot>? ReadVirtualSlots(GeneticsCore core,
        CoreSaveState state,string saveId)
    {
        if(core==null||state==null||string.IsNullOrWhiteSpace(saveId))return null;
        if(!HostGeneBankStateCodec.TryReadExtension(state,out var bank,out _,out _)||bank==null)return null;
        if(!HostGeneBankInvariant.Validate(bank,state,core.Bindings,out _,core.InheritanceDefinitions))return null;
        var mappings=new HostBreedingBindingIndex(core.Bindings,core.Query.GetCatalog().Bindings,
            core.ReproductionRules.Export());
        if(!HostBreedingStateCodec.TryReadExtension(state,out var breeding,out _,out _)||breeding==null)return null;
        if(!HostBreedingInvariant.Validate(breeding,state,mappings,out _))return null;
        var slots=new List<ObservedInventorySlot>();
        slots.AddRange(HostGeneBankObservation.Build(saveId,bank,core.Bindings,state.Lifecycle.Find));
        slots.AddRange(HostBreedingObservation.Build(saveId,breeding,mappings,core.Bindings));
        return slots.AsReadOnly();
    }

    internal static HostPhysicalReconciliationAnalysis Analyze(GeneticsCore core,CoreSaveState state,string saveId,
        IReadOnlyList<ObservedInventorySlot> observations,IReadOnlyList<InventoryScanIssue> issues)
    {
        HostPhysicalReconciliationAnalysis Fail(string code)=>new(null,code);
        if(core==null||state==null||string.IsNullOrWhiteSpace(saveId)||observations==null||issues==null)
            return Fail("host.physical-reconciliation.invalid-context");
        var byAddress=new Dictionary<InventoryAddress,ObservedInventorySlot>();
        var boundMaterials=new HashSet<string>(StringComparer.Ordinal);
        var boundCarriers=new HashSet<string>(StringComparer.Ordinal);
        foreach(var observation in observations)
        {
            if(observation?.Address==null||!byAddress.TryAdd(observation.Address,observation))
                return Fail("host.physical-reconciliation.invalid-observation");
            if(observation.Binding!=null)
            {
                if(!MaterialBindingCodec.TryDecode(observation.Binding,out var binding)||binding==null||
                    binding.SaveId!=saveId)return Fail("host.physical-reconciliation.invalid-material-binding");
                boundMaterials.Add(binding.MaterialId);
            }
            if(observation.InheritanceCarrierBinding!=null)
            {
                if(!InheritanceCarrierBindingCodec.TryDecode(observation.InheritanceCarrierBinding,
                    out var binding)||binding==null||binding.SaveId!=saveId)
                    return Fail("host.physical-reconciliation.invalid-carrier-binding");
                boundCarriers.Add(binding.CarrierMaterialId);
            }
        }
        var quantities=new List<HostPhysicalQuantityRepair>();
        var missing=new List<HostPhysicalMissingRepair>();
        foreach(var issue in issues)
        {
            if(issue==null||!byAddress.TryGetValue(issue.Address,out var observation))
                return Fail("host.physical-reconciliation.invalid-issue");
            if(IsVirtual(issue.Address))return Fail("host.physical-reconciliation.virtual-issue");
            if(issue.Code==InheritanceCarrierBindingStatus.QuantityMismatch.ToString()||
                issue.Code==MaterialBindingStatus.QuantityMismatch.ToString())
            {
                if(observation.Quantity<=0)return Fail("host.physical-reconciliation.invalid-quantity");
                if(observation.InheritanceCarrierBinding!=null)
                {
                    if(!InheritanceCarrierBindingCodec.TryDecode(observation.InheritanceCarrierBinding,
                        out var carrierBinding)||carrierBinding==null)return Fail("host.physical-reconciliation.carrier-binding");
                    var carrier=state.Lifecycle.FindCarrier(carrierBinding.CarrierMaterialId);
                    if(carrier==null||carrier.State is not ("core.active" or "core.stored"))
                        return Fail("host.physical-reconciliation.carrier-state");
                    if(quantities.Any(item=>item.IsCarrier&&item.MaterialId==carrierBinding.CarrierMaterialId))
                        return Fail("host.physical-reconciliation.duplicate-quantity-repair");
                    quantities.Add(new(true,carrierBinding.CarrierMaterialId,observation.Quantity,
                        carrier.Quantity,observation.Address));
                    continue;
                }
                if(observation.Binding==null||!MaterialBindingCodec.TryDecode(observation.Binding,
                    out var materialBinding)||materialBinding==null)
                    return Fail("host.physical-reconciliation.material-binding");
                var material=state.Lifecycle.Find(materialBinding.MaterialId);
                if(material==null||material.State is not ("core.active" or "core.stored"))
                    return Fail("host.physical-reconciliation.material-state");
                if(quantities.Any(item=>!item.IsCarrier&&item.MaterialId==materialBinding.MaterialId))
                    return Fail("host.physical-reconciliation.duplicate-quantity-repair");
                quantities.Add(new(false,materialBinding.MaterialId,observation.Quantity,material.Quantity,
                    observation.Address));
                continue;
            }
            if(issue.Code!=MaterialBindingStatus.Missing.ToString())
                return Fail("host.physical-reconciliation.unsupported:"+issue.Code);
            if(observation.InheritanceCarrierBinding!=null)
                return Fail("host.physical-reconciliation.missing-carrier");
            if(observation.InheritanceCarrierBinding!=null||observation.Binding==null||
                !MaterialBindingCodec.TryDecode(observation.Binding,out var binding)||binding==null||
                binding.SaveId!=saveId||observation.CarrierDefinitionId!=null||
                observation.Kind==GeneticMaterialKind.Gamete||observation.Quantity<=0||
                string.IsNullOrWhiteSpace(observation.SpeciesId)||string.IsNullOrWhiteSpace(observation.PhysicalFingerprint)||
                !core.Definitions.TryGetSpecies(observation.SpeciesId,out _)||
                state.Lifecycle.Find(binding.MaterialId)!=null||
                state.Lifecycle.FindCarrier(binding.MaterialId)!=null)
                return Fail("host.physical-reconciliation.missing-material-unsupported");
            if(missing.Any(item=>item.MaterialId==binding.MaterialId))
                return Fail("host.physical-reconciliation.duplicate-missing-repair");
            missing.Add(new(HostPlantSlotAddress.TryParse(observation.Address,out _,out _,out _),
                observation,observation.SpeciesId,binding.MaterialId));
        }
        var extras=new List<HostPhysicalExtraRepair>();
        foreach(var material in state.Lifecycle.Export().Materials)
        {
            string? id=material.Record?.MaterialId;
            if(material.State!="core.active"||string.IsNullOrWhiteSpace(id)||boundMaterials.Contains(id))continue;
            extras.Add(new(false,id,material.State));
        }
        foreach(var carrier in state.Lifecycle.ExportCarriers())
        {
            string? id=carrier.Carrier?.MaterialId;
            if(carrier.State!="core.active"||string.IsNullOrWhiteSpace(id)||boundCarriers.Contains(id))continue;
            extras.Add(new(true,id,carrier.State));
        }
        if(quantities.Count==0&&missing.Count==0&&extras.Count==0)return new(null,null);
        quantities.Sort((left,right)=>StringComparer.Ordinal.Compare(
            (left.IsCarrier?"c:":"m:")+left.MaterialId+":"+left.Address.ContainerId+":"+left.Address.SlotId,
            (right.IsCarrier?"c:":"m:")+right.MaterialId+":"+right.Address.ContainerId+":"+right.Address.SlotId));
        missing.Sort((left,right)=>StringComparer.Ordinal.Compare(
            left.MaterialId+":"+left.Observed.Address.ContainerId+":"+left.Observed.Address.SlotId,
            right.MaterialId+":"+right.Observed.Address.ContainerId+":"+right.Observed.Address.SlotId));
        extras.Sort((left,right)=>StringComparer.Ordinal.Compare(
            (left.IsCarrier?"c:":"m:")+left.MaterialId,(right.IsCarrier?"c:":"m:")+right.MaterialId));
        return new(new(Array.AsReadOnly(quantities.ToArray()),Array.AsReadOnly(missing.ToArray()),
            Array.AsReadOnly(extras.ToArray())),null);
    }

    internal static HostPhysicalReconciliationReport Commit(GeneticsCore core,HostSaveSession session,byte[] secret,
        GeneticTime time,HostPhysicalReconciliationPlan plan,
        Func<CoreSaveSnapshot,CoreSaveState,string?>? validateCandidate=null)
    {
        if(core==null||session==null||secret==null||secret.Length<32||time==null||plan==null||
            plan.Count==0||!core.RulesFrozen||string.IsNullOrWhiteSpace(core.EffectiveRuleFingerprint)||
            !session.CanBeginTransaction)return new(0,"host.physical-reconciliation.invalid-context");
        var snapshot=session.Store.Read();
        if(string.IsNullOrWhiteSpace(snapshot.SaveId))return new(0,"host.physical-reconciliation.save-unavailable");
        var state=session.Restore(snapshot);
        if(state==null)return new(0,"host.physical-reconciliation.state-unavailable");
        string saveId=snapshot.SaveId;
        string revision=snapshot.Revision.ToString(CultureInfo.InvariantCulture);
        foreach(var repair in plan.Quantities)
        {
            if(repair==null)return new(0,"host.physical-reconciliation.invalid-plan");
            if(repair.IsCarrier)
            {
                var carrier=state.Lifecycle.FindCarrier(repair.MaterialId);
                if(carrier==null||carrier.State is not ("core.active" or "core.stored")||
                    carrier.Quantity!=repair.CoreQuantity)return new(0,"host.physical-reconciliation.carrier-changed");
            }
            else
            {
                var material=state.Lifecycle.Find(repair.MaterialId);
                if(material==null||material.State is not ("core.active" or "core.stored")||
                    material.Quantity!=repair.CoreQuantity)return new(0,"host.physical-reconciliation.material-changed");
            }
        }
        foreach(var repair in plan.Missing)
        {
            if(repair?.Observed?.Address==null||string.IsNullOrWhiteSpace(repair.MaterialId)||
                string.IsNullOrWhiteSpace(repair.SpeciesId)||repair.Observed.Quantity<=0||
                state.Lifecycle.Find(repair.MaterialId)!=null||state.Lifecycle.FindCarrier(repair.MaterialId)!=null)
                return new(0,"host.physical-reconciliation.missing-changed");
        }
        foreach(var repair in plan.Extras)
        {
            if(repair==null)return new(0,"host.physical-reconciliation.invalid-plan");
            if(repair.IsCarrier)
            {
                if(state.Lifecycle.FindCarrier(repair.MaterialId)?.State!="core.active")
                    return new(0,"host.physical-reconciliation.carrier-changed");
            }
            else if(state.Lifecycle.Find(repair.MaterialId)?.State!="core.active")
                return new(0,"host.physical-reconciliation.material-changed");
        }
        var identityParts=new List<string>{saveId,revision};
        foreach(var repair in plan.Quantities)
            identityParts.Add("q:"+(repair.IsCarrier?"c:":"m:")+repair.MaterialId+":"+
                repair.CoreQuantity.ToString(CultureInfo.InvariantCulture)+">"+
                repair.PhysicalQuantity.ToString(CultureInfo.InvariantCulture)+":"+
                repair.Address.ContainerId+":"+repair.Address.SlotId);
        foreach(var repair in plan.Missing)
            identityParts.Add("missing:"+repair.MaterialId+":"+
                repair.Observed.Quantity.ToString(CultureInfo.InvariantCulture)+":"+repair.SpeciesId+":"+
                repair.Observed.Address.ContainerId+":"+repair.Observed.Address.SlotId);
        foreach(var repair in plan.Extras)
            identityParts.Add("extra:"+(repair.IsCarrier?"c:":"m:")+repair.MaterialId+":"+repair.CoreState);
        identityParts.Sort(StringComparer.Ordinal);
        string transactionId=HostStableIdentity.Derive(secret,"physical-reconciliation-transaction",
            identityParts.ToArray());
        if(session.Store.Find(transactionId)!=null)
            return new(0,"host.physical-reconciliation.receipt-exists");
        string fingerprint=HostStableIdentity.Fingerprint(new[]{
            "host.physical-reconciliation.v1",core.EffectiveRuleFingerprint!,saveId,revision
        }.Concat(identityParts).ToArray());
        var events=new List<GeneticEventDraft>();
        var eventsLocked=false;
        try
        {
            int index=0;
            foreach(var repair in plan.Quantities)
            {
                events.Add(new(GeneticEventTypes.MaterialChanged,repair.MaterialId,JsonSerializer.Serialize(new {
                    PhysicalReconciliation=true,SaveId=saveId,Kind=repair.IsCarrier?"carrier":"material",
                    Address=repair.Address,PreviousQuantity=repair.CoreQuantity,Quantity=repair.PhysicalQuantity
                })));
                index++;
            }
            foreach(var repair in plan.Missing)
            {
                events.Add(new(GeneticEventTypes.FounderRegistered,repair.MaterialId,JsonSerializer.Serialize(new {
                    PhysicalReconciliation=true,SaveId=saveId,SpeciesId=repair.SpeciesId,
                    Address=repair.Observed.Address,Quantity=repair.Observed.Quantity,
                    PhysicalFingerprint=repair.Observed.PhysicalFingerprint,
                    BindingKind=repair.IsPlant?"plant":"item",RebuiltFromPhysical=true,
                    Inherited=false,ParentId=(string?)null,Cycle=(long?)null
                })));
                index++;
            }
            foreach(var repair in plan.Extras)
            {
                events.Add(new(GeneticEventTypes.MaterialChanged,repair.MaterialId,JsonSerializer.Serialize(new {
                    PhysicalReconciliation=true,SaveId=saveId,Kind=repair.IsCarrier?"carrier":"material",
                    PreviousState=repair.CoreState,State="core.lost",Reason="no-physical-carrier"
                })));
                index++;
            }
            eventsLocked=true;
        }
        catch(JsonException){return new(0,"host.physical-reconciliation.event-failed");}
        var preparedResult=new CoreTransactions(session.Store,session.Restore).Prepare(transactionId,fingerprint,
            snapshot.Revision,candidate=>
            {
                try
                {
                    int index=0;
                    foreach(var repair in plan.Quantities)
                    {
                        string eventId=transactionId+":qty:"+index.ToString(CultureInfo.InvariantCulture);
                        string detail="physical:"+repair.Address.ContainerId+":"+repair.Address.SlotId;
                        bool ok=repair.IsCarrier
                            ?candidate.Lifecycle.ReconcileCarrierQuantity(repair.MaterialId,repair.PhysicalQuantity,
                                time,eventId,"host.physical-reconciliation",detail)
                            :candidate.Lifecycle.ReconcileQuantity(repair.MaterialId,repair.PhysicalQuantity,
                                time,eventId,"host.physical-reconciliation",detail);
                        if(!ok)return false;
                        index++;
                    }
                    foreach(var repair in plan.Missing)
                    {
                        string eventId=transactionId+":missing:"+index.ToString(CultureInfo.InvariantCulture);
                        string materialId=repair.MaterialId;
                        string randomFingerprint=HostStableIdentity.Fingerprint(
                            "host.physical-reconciliation.founder.v1",saveId,materialId,
                            repair.Observed.Quantity.ToString(CultureInfo.InvariantCulture),repair.SpeciesId,
                            repair.Observed.PhysicalFingerprint??string.Empty);
                        var random=new CalculationRandom(secret).Create(saveId,
                            "physical-reconciliation-founder",materialId,randomFingerprint);
                        string nodeId=HostStableIdentity.Derive(secret,"physical-reconciliation-node",
                            saveId,materialId);
                        string familyId=HostStableIdentity.Derive(secret,"physical-reconciliation-family",
                            saveId,materialId);
                        var founder=core.InitialMaterials.CreateTrackedFounder(candidate,repair.SpeciesId,
                            materialId,repair.Observed.Quantity,time,eventId,nodeId,familyId,random,
                            HistoryLevel.Basic,null);
                        if(founder==null||founder.Material.Kind!=GeneticMaterialKind.Individual||
                            founder.Material.Identity.SpeciesId!=repair.SpeciesId)return false;
                        index++;
                    }
                    foreach(var repair in plan.Extras)
                    {
                        string eventId=transactionId+":extra:"+index.ToString(CultureInfo.InvariantCulture);
                        bool ok=repair.IsCarrier
                            ?candidate.Lifecycle.ChangeCarrierState(repair.MaterialId,"core.lost",time,eventId,
                                "host.physical-reconciliation","no-physical-carrier")
                            :candidate.Lifecycle.ChangeState(repair.MaterialId,"core.lost",time,eventId,
                                "host.physical-reconciliation","no-physical-carrier");
                        if(!ok)return false;
                        index++;
                    }
                    return true;
                }
                catch(ArgumentException){return false;}
                catch(InvalidOperationException){return false;}
            },out var prepared,eventsLocked?events.ToArray():Array.Empty<GeneticEventDraft>());
        if(preparedResult.Status!=TransactionStatus.Prepared||prepared==null)
            return new(0,"host.physical-reconciliation.prepare-"+preparedResult.Status);
        if(validateCandidate!=null)
        {
            if(!CoreSaveCodec.TryDecode(prepared.CandidateJson,out var candidateSnapshot)||
                candidateSnapshot==null||!core.TryRestoreSave(saveId,candidateSnapshot,out var candidate)||
                candidate==null)return new(0,"host.physical-reconciliation.candidate-unavailable");
            string? failure=validateCandidate(candidateSnapshot,candidate);
            if(!string.IsNullOrWhiteSpace(failure))
                return new(0,"host.physical-reconciliation."+failure);
        }
        var committed=new CoreTransactions(session.Store,session.Restore).Commit(prepared);
        return committed.Status==TransactionStatus.Committed
            ?new(plan.Count,null)
            :new(0,"host.physical-reconciliation.commit-"+committed.Status);
    }

    private static bool IsVirtual(InventoryAddress address)=>
        HostGeneBankAddress.IsCanonical(address)||HostBreedingAddress.IsCanonical(address);
}
