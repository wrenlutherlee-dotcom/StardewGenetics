using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Tests;
public sealed class JointInventoryRecoveryTests
{
    private sealed class Journal:IJointInventoryRecoveryStore
    {
        private JointInventoryIntent? intent;
        public JointInventoryIntent? Read()=>intent;
        public bool TryBegin(JointInventoryIntent value)
        {if(intent!=null)return false;intent=value;return true;}
        public bool FailComplete { get; set; }
        public void Complete(string id)
        {
            if(intent?.Core.Id!=id)throw new InvalidOperationException();
            if(FailComplete)throw new IOException("Injected interruption after Core commit.");
            intent=null;
        }
    }
    private sealed class Inventory:IRecoverableGeneticInventoryAdapter
    {
        public string Id=>"adapter";
        public GeneticInventorySnapshot Snapshot;
        public int Calls;
        public bool Fail,Unknown;
        private readonly HashSet<string> applied=new();
        public Inventory(GeneticInventorySnapshot snapshot)=>Snapshot=snapshot;
        public GeneticInventorySnapshot Read()=>Snapshot;
        public InventoryApplyState GetApplyState(string id)=>Unknown?InventoryApplyState.Unknown:
            applied.Contains(id)?InventoryApplyState.Applied:InventoryApplyState.NotApplied;
        public bool TryApply(GeneticInventoryPlan plan)
        {
            Calls++;
            if(Fail)return false;
            if(applied.Contains(plan.TransactionId))return true;
            if(!GeneticInventoryValidation.TryProject(Snapshot,plan,out var next))return false;
            Snapshot=next!;applied.Add(plan.TransactionId);return true;
        }
    }
    private sealed class Store:ICoreTransactionStore
    {
        private readonly InMemoryCoreTransactionStore inner;
        public bool Fail;
        public Store(CoreSaveSnapshot initial)=>inner=new(initial);
        public CoreSaveSnapshot Read()=>inner.Read();
        public TransactionReceipt? Find(string id)=>inner.Find(id);
        public bool TryCommit(long revision,CoreSaveSnapshot next,TransactionReceipt receipt)=>
            !Fail&&inner.TryCommit(revision,next,receipt);
    }
    [Theory]
    [InlineData(true,false)]
    [InlineData(false,true)]
    public void RecoversWithoutDoubleConsumption(bool inventoryFailure,bool coreFailure)
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        var save=core.CreateSave("save");
        var time=new GeneticTime("game",1);
        save.Lifecycle.Track(core.InitialMaterials.Create("pack.plant"),"a",10,time,"e0");
        CoreSaveState? Restore(CoreSaveSnapshot state)=>core.TryRestoreSave("save",state,out var result)?result:null;
        var store=new Store(save.Export(0)){Fail=coreFailure};
        var tx=new CoreTransactions(store,Restore);
        Assert.Equal(TransactionStatus.Prepared,tx.Prepare("tx","fp",0,
            state=>state.Lifecycle.ConsumeBatch("a",4,time,"e1"),out var prepared).Status);
        var address=new InventoryAddress("adapter","bag","1");
        var old=new GeneticInventorySlot(address,"a",10);
        var inventory=new Inventory(new("adapter",0,new[]{old})){Fail=inventoryFailure};
        var plan=new GeneticInventoryPlan("tx","adapter",0,new[]{new InventorySlotChange(address,old,old with {Quantity=6})});
        var journal=new Journal();
        var coordinator=new JointInventoryTransaction(store,inventory,journal,Restore);
        Assert.Equal(JointCommitStatus.RecoveryRequired,coordinator.Begin(prepared!,plan));
        Assert.NotNull(journal.Read());
        Assert.Equal(0,store.Read().Revision);
        Assert.Equal(inventoryFailure?10:6,Assert.Single(inventory.Read().Slots).Quantity);
        inventory.Fail=false;store.Fail=false;
        inventory.Unknown=true;
        Assert.Equal(JointCommitStatus.RecoveryRequired,coordinator.Recover());
        Assert.Equal(1,inventory.Calls);
        inventory.Unknown=false;
        coordinator=new JointInventoryTransaction(store,inventory,journal,Restore);
        Assert.Equal(JointCommitStatus.Committed,coordinator.Recover());
        Assert.Null(journal.Read());
        Assert.Equal(1,store.Read().Revision);
        Assert.Equal(6,Restore(store.Read())!.Lifecycle.Find("a")!.Quantity);
        Assert.Equal(6,Assert.Single(inventory.Read().Slots).Quantity);
        Assert.Equal(inventoryFailure?2:1,inventory.Calls);
        Assert.Equal(JointCommitStatus.Rejected,coordinator.Begin(prepared!,plan));
    }

    [Fact]
    public void RecoversAfterCoreCommitWhenJournalCompletionIsInterrupted()
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,
            new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        var save=core.CreateSave("save");
        var time=new GeneticTime("game",1);
        save.Lifecycle.Track(core.InitialMaterials.Create("pack.plant"),"a",10,time,"e0");
        CoreSaveState? Restore(CoreSaveSnapshot state)
            =>core.TryRestoreSave("save",state,out var result)?result:null;

        var store=new Store(save.Export(0));
        var tx=new CoreTransactions(store,Restore);
        Assert.Equal(TransactionStatus.Prepared,tx.Prepare("tx","fp",0,
            state=>state.Lifecycle.ConsumeBatch("a",4,time,"e1"),out var prepared).Status);

        var address=new InventoryAddress("adapter","bag","1");
        var old=new GeneticInventorySlot(address,"a",10);
        var inventory=new Inventory(new("adapter",0,new[]{old}));
        var plan=new GeneticInventoryPlan("tx","adapter",0,new[]{
            new InventorySlotChange(address,old,old with {Quantity=6})});
        var journal=new Journal{FailComplete=true};
        var coordinator=new JointInventoryTransaction(store,inventory,journal,Restore);

        Assert.Throws<IOException>(()=>coordinator.Begin(prepared!,plan));
        Assert.NotNull(journal.Read());
        Assert.Equal(1,store.Read().Revision);
        Assert.Equal(1,inventory.Calls);
        Assert.Equal(6,Restore(store.Read())!.Lifecycle.Find("a")!.Quantity);
        Assert.Equal(6,Assert.Single(inventory.Read().Slots).Quantity);

        journal.FailComplete=false;
        coordinator=new JointInventoryTransaction(store,inventory,journal,Restore);
        Assert.Equal(JointCommitStatus.Committed,coordinator.Recover());
        Assert.Null(journal.Read());
        Assert.Equal(1,store.Read().Revision);
        Assert.Equal(1,inventory.Calls);
        Assert.Equal(6,Restore(store.Read())!.Lifecycle.Find("a")!.Quantity);
        Assert.Equal(6,Assert.Single(inventory.Read().Slots).Quantity);
    }

}
