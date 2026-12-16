using StardewGenetics.Core.Integration;
using StardewGenetics.Host;

namespace StardewGenetics.Tests;

public sealed class HostJointInventoryAdapterTests
{
    private static readonly InventoryAddress SeedAddress=new("stardew.inventory","player:1","0");
    private static readonly InventoryAddress CropAddress=new("stardew.inventory","location:Farm","crop:4,5");

    private static (GeneticInventorySnapshot Baseline,GeneticInventoryPlan Plan,GeneticInventorySnapshot After)
        CreatePlan()
    {
        var baseline=new GeneticInventorySnapshot("stardew.inventory",4,
            new[]{new GeneticInventorySlot(SeedAddress,"seed-material",2)});
        var plan=new GeneticInventoryPlan("plant-tx",baseline.AdapterId,baseline.Revision,
            new[]{
                new InventorySlotChange(SeedAddress,
                    new GeneticInventorySlot(SeedAddress,"seed-material",2),
                    new GeneticInventorySlot(SeedAddress,"seed-material",1)),
                new InventorySlotChange(CropAddress,null,
                    new GeneticInventorySlot(CropAddress,"plant-material",1))
            });
        Assert.True(GeneticInventoryValidation.TryProject(baseline,plan,out var after));
        return (baseline,plan,after!);
    }

    [Fact]
    public void AppliesPhysicalPlantingOnceAndVerifiesSeedAndCropProjection()
    {
        var (baseline,plan,after)=CreatePlan();
        var journal=new FakeJournal(plan);
        var actual=baseline;
        int calls=0;
        var adapter=new HostJointInventoryAdapter(baseline,plan,"checkpoint",journal,
            ()=>actual,p=>
            {
                calls++;
                actual=after;
                return PlayerSlotWriteStatus.Applied;
            });

        Assert.Equal(InventoryApplyState.NotApplied,adapter.GetApplyState(plan.TransactionId));
        Assert.True(adapter.TryApply(plan));
        Assert.Equal(1,calls);
        Assert.Equal(InventoryApplyState.Applied,adapter.GetApplyState(plan.TransactionId));
        Assert.True(adapter.Read().Slots.ToHashSet().SetEquals(after.Slots));
        Assert.False(adapter.TryApply(plan));
        Assert.Equal(1,calls);
    }

    [Fact]
    public void RejectsPlanThatDiffersFromThePersistedIntent()
    {
        var (baseline,plan,_)=CreatePlan();
        var journal=new FakeJournal(plan);
        int calls=0;
        var adapter=new HostJointInventoryAdapter(baseline,plan,"checkpoint",journal,
            ()=>baseline,_=>{calls++;return PlayerSlotWriteStatus.Applied;});
        var altered=plan with {Changes=Array.Empty<InventorySlotChange>()};

        Assert.False(adapter.TryApply(altered));
        Assert.Equal(0,calls);
        Assert.Equal(InventoryApplyState.NotApplied,adapter.GetApplyState(plan.TransactionId));
    }

    [Fact]
    public void RefusesToApplyWithoutMatchingDurableIntent()
    {
        var (baseline,plan,_)=CreatePlan();
        var journal=new FakeJournal(plan){HasIntent=false};
        int calls=0;
        var adapter=new HostJointInventoryAdapter(baseline,plan,"checkpoint",journal,
            ()=>baseline,_=>{calls++;return PlayerSlotWriteStatus.Applied;});

        Assert.False(adapter.TryApply(plan));
        Assert.Equal(0,calls);
        Assert.Equal(InventoryApplyState.NotApplied,adapter.GetApplyState(plan.TransactionId));
    }

    [Fact]
    public void RejectedPhysicalPreparationDoesNotMarkIntentApplyingOrWriteSlots()
    {
        var (baseline,plan,_)=CreatePlan();
        var journal=new FakeJournal(plan);
        int preparations=0,writes=0;
        var adapter=new HostJointInventoryAdapter(baseline,plan,"checkpoint",journal,
            ()=>baseline,_=>{writes++;return PlayerSlotWriteStatus.Applied;},
            _=>{preparations++;return false;});

        Assert.False(adapter.TryApply(plan));
        Assert.Equal(1,preparations);
        Assert.Equal(0,writes);
        Assert.Equal(InventoryApplyState.NotApplied,adapter.GetApplyState(plan.TransactionId));
        Assert.True(adapter.Read().Slots.SequenceEqual(baseline.Slots));
    }

    [Fact]
    public void PreparesBeforeApplyingAndNeverPreparesAgainAfterSuccessfulWrite()
    {
        var (baseline,plan,after)=CreatePlan();
        var journal=new FakeJournal(plan);
        var actual=baseline;
        int preparations=0,writes=0;
        var adapter=new HostJointInventoryAdapter(baseline,plan,"checkpoint",journal,
            ()=>actual,_=>
            {
                Assert.Equal(InventoryApplyState.Unknown,journal.GetApplyStateForNext(plan.TransactionId,"checkpoint"));
                Assert.Equal(1,preparations);
                writes++;
                actual=after;
                return PlayerSlotWriteStatus.Applied;
            },_=>
            {
                Assert.Equal(InventoryApplyState.NotApplied,journal.GetApplyStateForNext(plan.TransactionId,"checkpoint"));
                preparations++;
                return true;
            });

        Assert.True(adapter.TryApply(plan));
        Assert.False(adapter.TryApply(plan));
        Assert.Equal(1,preparations);
        Assert.Equal(1,writes);
        Assert.Equal(InventoryApplyState.Applied,adapter.GetApplyState(plan.TransactionId));
    }

    [Fact]
    public void PhysicalMutationFailureLeavesAdapterQuarantinedAndNeverRetries()
    {
        var (baseline,plan,_)=CreatePlan();
        var journal=new FakeJournal(plan);
        int calls=0;
        var adapter=new HostJointInventoryAdapter(baseline,plan,"checkpoint",journal,
            ()=>baseline,_=>{calls++;return PlayerSlotWriteStatus.RecoveryRequired;});

        Assert.False(adapter.TryApply(plan));
        Assert.Equal(InventoryApplyState.Unknown,adapter.GetApplyState(plan.TransactionId));
        Assert.False(adapter.TryApply(plan));
        Assert.Equal(1,calls);
    }

    [Fact]
    public void PhysicalMutationExceptionLeavesIntentUnknownAndCannotBeRetried()
    {
        var (baseline,plan,_)=CreatePlan();
        var journal=new FakeJournal(plan);
        int calls=0;
        var adapter=new HostJointInventoryAdapter(baseline,plan,"checkpoint",journal,
            ()=>baseline,_=>{calls++;throw new IOException("Injected physical mutation failure.");});

        Assert.Throws<IOException>(()=>adapter.TryApply(plan));
        Assert.Equal(InventoryApplyState.Unknown,adapter.GetApplyState(plan.TransactionId));
        Assert.False(adapter.TryApply(plan));
        Assert.Equal(1,calls);
    }

    [Fact]
    public void JournalAppliedFailureCannotReplayPhysicalPlantingAfterAdapterRecreation()
    {
        var (baseline,plan,after)=CreatePlan();
        var journal=new FakeJournal(plan){ThrowOnMarkApplied=true};
        var actual=baseline;
        int calls=0;
        var first=new HostJointInventoryAdapter(baseline,plan,"checkpoint",journal,
            ()=>actual,_=>{calls++;actual=after;return PlayerSlotWriteStatus.Applied;});

        Assert.Throws<IOException>(()=>first.TryApply(plan));
        Assert.Equal(InventoryApplyState.Unknown,first.GetApplyState(plan.TransactionId));

        var reopened=new HostJointInventoryAdapter(baseline,plan,"checkpoint",journal,
            ()=>actual,_=>{calls++;return PlayerSlotWriteStatus.Applied;});
        Assert.Equal(InventoryApplyState.Unknown,reopened.GetApplyState(plan.TransactionId));
        Assert.False(reopened.TryApply(plan));
        Assert.Equal(1,calls);
        Assert.True(actual.Slots.ToHashSet().SetEquals(after.Slots));
    }

    [Fact]
    public void UnexpectedPhysicalProjectionRequiresRecovery()
    {
        var (baseline,plan,_)=CreatePlan();
        var journal=new FakeJournal(plan);
        var wrong=new GeneticInventorySnapshot(baseline.AdapterId,baseline.Revision+1,
            new[]{new GeneticInventorySlot(SeedAddress,"seed-material",1)});
        var actual=baseline;
        var adapter=new HostJointInventoryAdapter(baseline,plan,"checkpoint",journal,
            ()=>actual,_=>{actual=wrong;return PlayerSlotWriteStatus.Applied;});

        Assert.False(adapter.TryApply(plan));
        Assert.Equal(InventoryApplyState.Unknown,adapter.GetApplyState(plan.TransactionId));
    }

    [Fact]
    public void RejectsBaselineDriftBeforeStartingPhysicalMutation()
    {
        var (baseline,plan,_)=CreatePlan();
        var journal=new FakeJournal(plan);
        var drifted=new GeneticInventorySnapshot(baseline.AdapterId,baseline.Revision,
            new[]{new GeneticInventorySlot(SeedAddress,"seed-material",1)});
        int calls=0;
        var adapter=new HostJointInventoryAdapter(baseline,plan,"checkpoint",journal,
            ()=>drifted,_=>{calls++;return PlayerSlotWriteStatus.Applied;});

        Assert.False(adapter.TryApply(plan));
        Assert.Equal(0,calls);
        Assert.Equal(InventoryApplyState.NotApplied,adapter.GetApplyState(plan.TransactionId));
    }


    [Fact]
    public void AppliesCropRemovalPlanThroughTheSameJointInventoryAdapter()
    {
        var address=new InventoryAddress("stardew.inventory","location:Farm","crop:4,5");
        var baseline=new GeneticInventorySnapshot("stardew.inventory",7,
            new[]{new GeneticInventorySlot(address,"plant-material",1)});
        var plan=new GeneticInventoryPlan("remove-tx",baseline.AdapterId,baseline.Revision,
            new[]{new InventorySlotChange(address,
                new GeneticInventorySlot(address,"plant-material",1),null)});
        Assert.True(GeneticInventoryValidation.TryProject(baseline,plan,out var after));
        var journal=new FakeJournal(plan);
        var actual=baseline;
        int calls=0;
        var adapter=new HostJointInventoryAdapter(baseline,plan,"checkpoint",journal,
            ()=>actual,_=>{calls++;actual=after!;return PlayerSlotWriteStatus.Applied;});

        Assert.True(adapter.TryApply(plan));
        Assert.Equal(1,calls);
        Assert.Empty(adapter.Read().Slots);
        Assert.Equal(InventoryApplyState.Applied,adapter.GetApplyState(plan.TransactionId));
    }

    [Fact]
    public void RejectsCallerMutationOfPlanAfterProjection()
    {
        var (baseline,plan,_)=CreatePlan();
        var changes=plan.Changes.ToArray();
        plan=plan with {Changes=changes};
        var journal=new FakeJournal(plan);
        int calls=0;
        var adapter=new HostJointInventoryAdapter(baseline,plan,"checkpoint",journal,
            ()=>baseline,_=>{calls++;return PlayerSlotWriteStatus.Applied;});

        changes[0]=changes[0] with {After=null};

        Assert.False(adapter.TryApply(plan));
        Assert.Equal(0,calls);
        Assert.Equal(InventoryApplyState.NotApplied,adapter.GetApplyState(plan.TransactionId));
    }

    private sealed class FakeJournal : IHostPlantingJournal
    {
        private readonly GeneticInventoryPlan expected;
        private InventoryApplyState state=InventoryApplyState.NotApplied;
        internal bool HasIntent=true;
        internal bool ThrowOnMarkApplied;
        internal FakeJournal(GeneticInventoryPlan expected)=>this.expected=expected;
        public bool MatchesIntent(GeneticInventoryPlan plan)=>HasIntent&&
            plan.TransactionId==expected.TransactionId&&plan.AdapterId==expected.AdapterId&&
            plan.ExpectedRevision==expected.ExpectedRevision&&
            plan.Changes.SequenceEqual(expected.Changes);
        public InventoryApplyState GetApplyStateForNext(string id,string checkpoint)
            =>id==expected.TransactionId?state:InventoryApplyState.Unknown;
        public void MarkApplying(string id)
        {
            if(id!=expected.TransactionId||state!=InventoryApplyState.NotApplied)
                throw new InvalidOperationException();
            state=InventoryApplyState.Unknown;
        }
        public void MarkApplied(string id)
        {
            if(id!=expected.TransactionId||state!=InventoryApplyState.Unknown)
                throw new InvalidOperationException();
            if(ThrowOnMarkApplied)throw new IOException("Injected journal completion failure.");
            state=InventoryApplyState.Applied;
        }
    }
}