using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Host;

namespace StardewGenetics.Tests;

/// <summary>P1 性能优化的定向验证：只验证复用边界与失效语义，不模拟真实游戏帧率。</summary>
public sealed class TransactionPerformanceTests
{
    private static (GeneticsCore Core,CoreSaveSnapshot Snapshot) CreateSave(bool freeze=false)
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("perf.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("perf.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        Assert.True(core.Bindings.Register(new("game","plant",MaterialRoles.Plant,"perf.plant")));
        Assert.True(core.Bindings.Register(new("game","fruit",MaterialRoles.Harvest,"perf.plant")));
        if(freeze)core.FreezeRules();
        var save=core.CreateSave("save");
        if(!freeze)
            save.Lifecycle.Track(core.InitialMaterials.Create("perf.plant"),"plant",1,new GeneticTime("game",1),"created");
        return (core,save.Export(0));
    }

    [Fact]
    public void RepeatedValidationAndCommitReuseValidatedCandidateWithoutDuplicateRestores()
    {
        var (core,initial)=CreateSave();
        var store=new InMemoryCoreTransactionStore(initial);
        int restores=0;
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)
        {
            restores++;
            return core.TryRestoreSave("save",snapshot,out var state)?state:null;
        }
        var plant=new InventoryAddress("game","field","0");
        var output=new InventoryAddress("game","player","0");
        var inventory=new GeneticInventorySnapshot("game",0,new[]{new GeneticInventorySlot(plant,"plant",1)});
        var preparation=new HarvestPreparation(store,Restore,core.Bindings);
        var intent=preparation.Prepare("rules",0,inventory,plant,output,"game","plant","fruit","fruit",
            0,1,999,false,new GeneticTime("game",2));
        Assert.NotNull(intent);
        var current=store.Read();
        restores=0;
        Assert.True(InventoryTransactionValidation.TryValidate(current,intent!.Core,inventory,
            intent.Inventory,Restore,out var projected));
        Assert.NotNull(projected);
        int firstValidationRestores=restores;
        Assert.True(firstValidationRestores<=1);
        Assert.True(InventoryTransactionValidation.TryValidate(current,intent.Core,inventory,
            intent.Inventory,Restore,out _));
        // 相同 current 快照引用与相同 PreparedTransaction 的只读验证不再重复恢复。
        Assert.Equal(firstValidationRestores,restores);
        restores=0;
        var commit=new CoreTransactions(store,Restore).Commit(intent.Core);
        Assert.Equal(TransactionStatus.Committed,commit.Status);
        Assert.Equal(0,restores);
        Assert.Equal(1,store.Read().Revision);
    }

    [Fact]
    public void RestoreDoesNotConstructOptionalServicesUntilFirstAccess()
    {
        var (core,snapshot)=CreateSave(freeze:true);
        var withoutServices=snapshot with {Pollination=null,OperationJournal=null,ReproductionJournal=null};
        var template=core.CreateSave("save");
        int pollination=0,operations=0,reproduction=0;
        Assert.True(CoreSaveState.TryRestore(core.Definitions,"save",withoutServices,out var restored,null,
            ()=>{pollination++;return template.Pollination!;},
            ()=>{operations++;return template.Operations!;},
            ()=>{reproduction++;return template.Reproduction!;},null));
        Assert.NotNull(restored);
        Assert.Equal(0,pollination);
        Assert.Equal(0,operations);
        Assert.Equal(0,reproduction);
        Assert.NotNull(restored!.Pollination);
        Assert.NotNull(restored.Operations);
        Assert.NotNull(restored.Reproduction);
        Assert.Equal(1,pollination);
        Assert.Equal(1,operations);
        Assert.Equal(1,reproduction);
    }

    [Fact]
    public void SaveSessionReusesCheckpointWithinRevisionAndRefreshesAfterCommit()
    {
        var (core,_)=CreateSave(freeze:true);
        using var session=HostSaveSession.Open(core,"save",null);
        var first=session.Capture();
        Assert.Same(first,session.Capture());
        var transactions=new CoreTransactions(session.Store,
            value=>core.TryRestoreSave("save",value,out var state)?state:null);
        Assert.Equal(TransactionStatus.Prepared,transactions.Prepare("noop","fp",0,_=>true,out var prepared).Status);
        Assert.Equal(TransactionStatus.Committed,transactions.Commit(prepared!).Status);
        var after=session.Capture();
        Assert.NotSame(first,after);
        Assert.Same(after,session.Capture());
    }

    [Fact]
    public void JointAdapterReusesPhysicalReadUntilAPhysicalWriteInvalidatesIt()
    {
        var address=new InventoryAddress("stardew.inventory","player:1","0");
        var crop=new InventoryAddress("stardew.inventory","location:Farm","crop:4,5");
        var baseline=new GeneticInventorySnapshot("stardew.inventory",4,
            new[]{new GeneticInventorySlot(address,"seed-material",2)});
        var plan=new GeneticInventoryPlan("plant-tx",baseline.AdapterId,baseline.Revision,new[]{
            new InventorySlotChange(address,new(address,"seed-material",2),new(address,"seed-material",1)),
            new InventorySlotChange(crop,null,new(crop,"plant-material",1))
        });
        Assert.True(GeneticInventoryValidation.TryProject(baseline,plan,out var after));
        var journal=new TestPlantingJournal(plan);
        var actual=baseline;
        int reads=0;
        var adapter=new HostJointInventoryAdapter(baseline,plan,"checkpoint",journal,
            ()=>{reads++;return actual;},
            _=>{actual=after!;return PlayerSlotWriteStatus.Applied;});
        Assert.Same(baseline,adapter.Read());
        Assert.Same(baseline,adapter.Read());
        Assert.Equal(1,reads);
        Assert.True(adapter.TryApply(plan));
        Assert.Equal(2,reads);
        Assert.Same(after,adapter.Read());
        Assert.Equal(2,reads);
    }

    [Fact]
    public void RecoveryJournalOperationScopeLoadsOnceAndSeesOwnSuccessfulWrites()
    {
        var files=new CountingRecoveryFileSystem();
        var journal=new HostJointRecoveryJournal("journal","save",files);
        var intent=new JointInventoryIntent(new PreparedTransaction("tx","fp",0,new string('x',5000)),
            new GeneticInventoryPlan("tx","adapter",0,Array.Empty<InventorySlotChange>()));
        Assert.True(journal.TryBegin(intent));
        files.MainReads=0;
        files.SnapshotReads=0;
        using(var scope=journal.BeginOperationScope())
        {
            Assert.NotNull(journal.Read());
            Assert.Equal(1,files.MainReads);
            Assert.Equal(1,files.SnapshotReads);
            Assert.Equal(1,journal.IntentCount);
            Assert.NotNull(journal.Read());
            Assert.Equal(1,files.MainReads);
            journal.MarkApplying("tx");
            Assert.Equal(InventoryApplyState.Unknown,journal.GetApplyState("tx"));
            Assert.Equal(1,files.MainReads);
        }
        Assert.NotNull(journal.Read());
        // 操作域结束后的新读取必须重新读主日志（不复用域内缓存）。
        Assert.Equal(2,files.MainReads);
    }

    private sealed class TestPlantingJournal : IHostPlantingJournal
    {
        private readonly GeneticInventoryPlan expected;
        private InventoryApplyState state=InventoryApplyState.NotApplied;
        internal TestPlantingJournal(GeneticInventoryPlan expected)=>this.expected=expected;
        public bool MatchesIntent(GeneticInventoryPlan plan)=>
            plan.TransactionId==expected.TransactionId&&plan.AdapterId==expected.AdapterId&&
            plan.ExpectedRevision==expected.ExpectedRevision&&plan.Changes.SequenceEqual(expected.Changes);
        public InventoryApplyState GetApplyStateForNext(string id,string checkpoint)=>
            id==expected.TransactionId?state:InventoryApplyState.Unknown;
        public void MarkApplying(string id)=>state=InventoryApplyState.Unknown;
        public void MarkApplied(string id)=>state=InventoryApplyState.Applied;
    }

    private sealed class CountingRecoveryFileSystem : IHostRecoveryFileSystem
    {
        private readonly Dictionary<string,string> contents=new(StringComparer.Ordinal);
        internal int MainReads;
        internal int SnapshotReads;
        public bool Exists(string path)=>contents.ContainsKey(path);
        public string ReadAllText(string path)
        {
            if(path.Contains(".snapshot-",StringComparison.Ordinal))SnapshotReads++;else MainReads++;
            return contents.TryGetValue(path,out var value)?value:throw new FileNotFoundException(path);
        }
        public void WriteTemporaryAndFlush(string path,string value)
        {
            if(contents.ContainsKey(path+".tmp"))throw new IOException("Temporary file already exists.");
            contents[path+".tmp"]=value;
        }
        public void ReplaceTemporary(string path)
        {
            if(!contents.Remove(path+".tmp",out var value))throw new FileNotFoundException(path+".tmp");
            contents[path]=value;
        }
        public void Delete(string path)=>contents.Remove(path);
    }
}
