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
        Func<InventorySlotChange,Item?>? outputItemFactory=null)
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
                null,physicalApplied?carrierCandidate:carrierCurrent,inheritance);
            return scan.Snapshot??throw new InvalidOperationException("Invalid physical inventory.");
        }

        IReadOnlyList<PlayerSlotWrite>? writes=null;
        bool PreparePhysical(GeneticInventoryPlan plan)
        {
            writes=SmapiPlayerInventoryPreparation.Prepare(player,saveId,baseline,plan,guard,
                bindings,current,candidate,outputItemId,cloneSplit,resolveSlot,ordinaryReplacement,
                allowControlledClonalOutputIncrease,carrierCurrent,carrierCandidate,inheritance,
                outputItemFactory);
            return writes!=null;
        }

        PlayerSlotWriteStatus ApplyPhysical(GeneticInventoryPlan plan)
        {
            if(writes==null)return PlayerSlotWriteStatus.Rejected;
            bool Verify()
            {
                var actual=SmapiJointInventoryScanner.Scan(player,saveId,projected.Revision,
                    bindings,candidate,out _,null,carrierCandidate,inheritance);
                return actual.Snapshot!=null&&actual.Snapshot.Slots.ToHashSet().SetEquals(projected.Slots);
            }
            var status=SmapiWritablePlayerSlots.Apply(player,writes,resolveSlot,Verify,sideEffect);
            if(status==PlayerSlotWriteStatus.Applied)physicalApplied=true;
            return status;
        }

        joint=new HostJointInventoryAdapter(baseline,expected,checkpoint,journal,ReadPhysical,ApplyPhysical,PreparePhysical);
    }

    public string Id=>joint.Id;
    public GeneticInventorySnapshot Read()=>joint.Read();
    public InventoryApplyState GetApplyState(string transactionId)=>joint.GetApplyState(transactionId);
    public bool TryApply(GeneticInventoryPlan plan)=>joint.TryApply(plan);
    public bool WasRejectedCleanly(string transactionId)=>joint.WasRejectedCleanly(transactionId);
}
