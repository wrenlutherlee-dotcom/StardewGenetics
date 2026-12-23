using StardewModdingAPI;
using StardewValley;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>将背包和其他精确物理槽的兑现委托给统一联合库存适配器。</summary>
internal sealed class SmapiJointPlayerInventory : IRecoverableGeneticInventoryAdapter
{
    private readonly HostJointInventoryAdapter joint;

    private readonly Func<string,TrackedCarrier?>? carrierCurrent;
    private readonly Func<string,TrackedCarrier?>? carrierCandidate;
    private readonly StardewGenetics.Core.Inheritance.InheritanceDefinitionRegistry? inheritance;
    private readonly Func<InventorySlotChange,Item?>? outputItemFactory;

    internal SmapiJointPlayerInventory(Farmer player,string saveId,SpeciesBindings bindings,
        HostJointRecoveryJournal journal,GeneticInventorySnapshot baseline,GeneticInventoryPlan expected,
        PhysicalInventoryGuard guard,Func<string,TrackedMaterial?> current,
        Func<string,TrackedMaterial?> candidate,Func<InventorySlotChange,string?> outputItemId,string checkpoint,bool cloneSplit=false,
        Func<InventoryAddress,SmapiPhysicalItemSlot?>? resolveSlot=null,
        Func<InventorySlotChange,Item?>? ordinaryReplacement=null,HostSlotMutation? sideEffect=null,
        bool allowControlledClonalOutputIncrease=false,
        Func<string,TrackedCarrier?>? carrierCurrent=null,Func<string,TrackedCarrier?>? carrierCandidate=null,
        StardewGenetics.Core.Inheritance.InheritanceDefinitionRegistry? inheritance=null,
        Func<InventorySlotChange,Item?>? outputItemFactory=null,HostCropFingerprintCache? cropFingerprints=null)
    {
        this.carrierCurrent=carrierCurrent;
        this.carrierCandidate=carrierCandidate;
        this.inheritance=inheritance;
        this.outputItemFactory=outputItemFactory;
        if(journal.ForNext(checkpoint).Read()!=null)
            throw new InvalidOperationException("Existing recovery intent requires reconciliation.");
        if(!GeneticInventoryValidation.TryProject(baseline,expected,out var projected)||projected==null)
            throw new ArgumentException("Invalid joint player inventory plan.");
        bool physicalApplied=false;

        GeneticInventorySnapshot ReadPhysical()
        {
            if(!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player))
                throw new InvalidOperationException("Inventory session unavailable.");
            var scan=SmapiJointInventoryScanner.Scan(player,saveId,
                physicalApplied?projected.Revision:baseline.Revision,bindings,
                physicalApplied?candidate:current,out _,
                null,physicalApplied?carrierCandidate:carrierCurrent,inheritance,cropFingerprints);
            return scan.Snapshot??throw new InvalidOperationException("Invalid physical inventory.");
        }

        IReadOnlyList<PlayerSlotWrite>? writes=null;
        bool PreparePhysical(GeneticInventoryPlan plan)
        {
            writes=SmapiPlayerInventoryPreparation.Prepare(player,saveId,baseline,plan,guard,
                bindings,current,candidate,outputItemId,cloneSplit,resolveSlot,ordinaryReplacement,
                allowControlledClonalOutputIncrease,carrierCurrent,carrierCandidate,inheritance,
                outputItemFactory,reason=>
                {
                    string changes=string.Join(";",plan.Changes.Select(change=>change.Address.ContainerId+":"+
                        change.Address.SlotId+" "+(change.Before?.MaterialId??"empty")+"->"+
                        (change.After?.MaterialId??"empty")));
                    string slots=string.Join(";",baseline.Slots.Select(slot=>slot.Address.ContainerId+":"+
                        slot.Address.SlotId+"="+slot.MaterialId+":"+slot.Quantity));
                    HostStackDiagnostics.Trace("prepare:"+plan.TransactionId+":"+reason,
                        $"SmapiPlayerInventoryPreparation rejected tx={plan.TransactionId} {reason} "+
                        $"changes=[{changes}] baselineSlots=[{slots}]");
                },cropFingerprints);
            return writes!=null;
        }

        PlayerSlotWriteStatus ApplyPhysical(GeneticInventoryPlan plan)
        {
            if(writes==null)return PlayerSlotWriteStatus.Rejected;
            bool Verify()
            {
                var actual=SmapiJointInventoryScanner.Scan(player,saveId,projected.Revision,
                    bindings,candidate,out _,null,carrierCandidate,inheritance,cropFingerprints);
                return actual.Snapshot!=null&&actual.Snapshot.Slots.ToHashSet().SetEquals(projected.Slots);
            }
            var status=SmapiWritablePlayerSlots.Apply(player,writes,resolveSlot,Verify,sideEffect,reason=>
            {
                string writeList=string.Join(";",writes.Select(write=>write.Address.ContainerId+":"+write.Address.SlotId+
                    " expQty="+write.ExpectedQuantity+" replacement="+(write.Replacement!=null)+
                    " stateChange="+(write.StateChange!=null)));
                HostStackDiagnostics.Trace("apply-line:"+plan.TransactionId+":"+reason,
                    $"SmapiWritablePlayerSlots.Apply tx={plan.TransactionId} {reason} writes={writes.Count} "+
                    $"writes=[{writeList}]");
            });
            if(status!=PlayerSlotWriteStatus.Applied)
                HostStackDiagnostics.Trace("apply:"+plan.TransactionId+":"+status,
                    $"SmapiWritablePlayerSlots.Apply tx={plan.TransactionId} status={status} "+
                    $"writes={writes.Count} verify={SafeVerify(Verify)}.");
            if(status==PlayerSlotWriteStatus.Applied)physicalApplied=true;
            return status;
        }

        joint=new HostJointInventoryAdapter(baseline,expected,checkpoint,journal,ReadPhysical,ApplyPhysical,PreparePhysical);
    }

    private static string SafeVerify(Func<bool> verify)
    {
        try{return verify().ToString();}
        catch(Exception ex){return "exception:"+ex.GetType().Name;}
    }

    public string Id=>joint.Id;
    public GeneticInventorySnapshot Read()=>joint.Read();
    public InventoryApplyState GetApplyState(string transactionId)=>joint.GetApplyState(transactionId);
    public bool TryApply(GeneticInventoryPlan plan)=>joint.TryApply(plan);
    public bool WasRejectedCleanly(string transactionId)=>joint.WasRejectedCleanly(transactionId);
}
