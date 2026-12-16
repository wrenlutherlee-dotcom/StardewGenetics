using StardewModdingAPI;
using StardewValley;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>单笔、同一会话的联合库存适配器；禁止跨会话自动重放。</summary>
internal sealed class SmapiJointPlayerInventory : IRecoverableGeneticInventoryAdapter
{
    private readonly Farmer player;
    private readonly string saveId;
    private readonly string checkpoint;
    private readonly SpeciesBindings bindings;
    private readonly HostJointRecoveryJournal journal;
    private readonly GeneticInventorySnapshot baseline;
    private readonly GeneticInventoryPlan expected;
    private readonly PhysicalInventoryGuard guard;
    private readonly Func<string,TrackedMaterial?> current,candidate;
    private readonly Func<InventorySlotChange,string?> outputItemId;
    private readonly bool cloneSplit;
    private readonly Func<InventoryAddress,SmapiPhysicalItemSlot?>? resolveSlot;
    private readonly Func<InventorySlotChange,Item?>? ordinaryReplacement;
    private readonly HostSlotMutation? sideEffect;
    private bool applied;
    private bool faulted;
    internal SmapiJointPlayerInventory(Farmer player,string saveId,SpeciesBindings bindings,
        HostJointRecoveryJournal journal,GeneticInventorySnapshot baseline,GeneticInventoryPlan expected,
        PhysicalInventoryGuard guard,Func<string,TrackedMaterial?> current,
        Func<string,TrackedMaterial?> candidate,Func<InventorySlotChange,string?> outputItemId,string checkpoint,bool cloneSplit=false,
        Func<InventoryAddress,SmapiPhysicalItemSlot?>? resolveSlot=null,
        Func<InventorySlotChange,Item?>? ordinaryReplacement=null,HostSlotMutation? sideEffect=null)
    {
        this.checkpoint=checkpoint;this.player=player;this.saveId=saveId;this.bindings=bindings;this.journal=journal;
        this.baseline=baseline;this.expected=expected;this.guard=guard;
        this.current=current;this.candidate=candidate;this.outputItemId=outputItemId;this.cloneSplit=cloneSplit;
        this.resolveSlot=resolveSlot;this.ordinaryReplacement=ordinaryReplacement;this.sideEffect=sideEffect;
        if(journal.ForNext(checkpoint).Read()!=null)throw new InvalidOperationException("Existing recovery intent requires reconciliation.");
    }
    public string Id=>SmapiInventoryScanner.AdapterId;
    public InventoryApplyState GetApplyState(string transactionId)
    {
        if(faulted||transactionId!=expected.TransactionId)return InventoryApplyState.Unknown;
        var state=journal.GetApplyStateForNext(transactionId,checkpoint);
        return state==InventoryApplyState.Applied&&!applied?InventoryApplyState.Unknown:state;
    }
    public GeneticInventorySnapshot Read()
    {
        if(faulted||!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player))
            throw new InvalidOperationException("Inventory session unavailable.");
        var scan=SmapiJointInventoryScanner.Scan(player,saveId,
            applied?checked(baseline.Revision+1):baseline.Revision,bindings,
            applied?candidate:current,out _);
        return scan.Snapshot??throw new InvalidOperationException("Invalid physical inventory.");
    }
    public bool TryApply(GeneticInventoryPlan plan)
    {
        if(faulted||plan.TransactionId!=expected.TransactionId||plan.AdapterId!=expected.AdapterId||
            plan.ExpectedRevision!=expected.ExpectedRevision||!plan.Changes.SequenceEqual(expected.Changes))
            return false;
        if(applied)return GetApplyState(plan.TransactionId)==InventoryApplyState.Applied;
        try
        {
            var intent=journal.Read();
            if(intent==null||intent.Inventory.TransactionId!=plan.TransactionId||
                intent.Inventory.AdapterId!=plan.AdapterId||intent.Inventory.ExpectedRevision!=plan.ExpectedRevision||
                !intent.Inventory.Changes.SequenceEqual(plan.Changes)||
                GetApplyState(plan.TransactionId)!=InventoryApplyState.NotApplied)return false;
            var writes=SmapiPlayerInventoryPreparation.Prepare(player,saveId,baseline,plan,guard,
                bindings,current,candidate,outputItemId,cloneSplit,resolveSlot,ordinaryReplacement);
            if(writes==null||!GeneticInventoryValidation.TryProject(baseline,plan,out var projected))return false;
            journal.MarkApplying(plan.TransactionId);
            bool Verify()
            {
                var actual=SmapiJointInventoryScanner.Scan(player,saveId,checked(baseline.Revision+1),
                    bindings,candidate,out _);
                return projected!=null&&actual.Snapshot!=null&&
                    actual.Snapshot.Slots.ToHashSet().SetEquals(projected.Slots);
            }
            if(SmapiWritablePlayerSlots.Apply(player,writes,resolveSlot,Verify,sideEffect)!=PlayerSlotWriteStatus.Applied)
            {faulted=true;return false;}
            applied=true;
            var actual=Read();
            if(projected==null||actual.Revision!=projected.Revision||
                !actual.Slots.ToHashSet().SetEquals(projected.Slots))
            {faulted=true;return false;}
            journal.MarkApplied(plan.TransactionId);
            return true;
        }
        catch{faulted=true;throw;}
    }
}
