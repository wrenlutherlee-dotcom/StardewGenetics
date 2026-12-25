using System.Globalization;
using System.Text.Json;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Events;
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
    private static (GeneticsCore Core,CoreSaveSnapshot Snapshot) CreateSave(bool freeze=false,int quantity=1)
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
            save.Lifecycle.Track(core.InitialMaterials.Create("perf.plant"),"plant",quantity,
                new GeneticTime("game",1),"created");
        return (core,save.Export(0));
    }

    [Fact]
    public void RepeatedValidationAndCommitReuseValidatedCandidateWithoutDuplicateRestores()
    {
        var (core,initial)=CreateSave();
        var store=new InMemoryCoreTransactionStore(initial);
        int restores=0;
        Func<CoreSaveSnapshot,CoreSaveState?> restore=snapshot=>
        {
            restores++;
            return core.TryRestoreSave("save",snapshot,out var state)?state:null;
        };
        var plant=new InventoryAddress("game","field","0");
        var output=new InventoryAddress("game","player","0");
        var inventory=new GeneticInventorySnapshot("game",0,new[]{new GeneticInventorySlot(plant,"plant",1)});
        var preparation=new HarvestPreparation(store,restore,core.Bindings);
        var intent=preparation.Prepare("rules",0,inventory,plant,output,"game","plant","fruit","fruit",
            0,1,999,false,new GeneticTime("game",2));
        Assert.NotNull(intent);
        var current=store.Read();
        restores=0;
        Assert.True(InventoryTransactionValidation.TryValidate(current,intent!.Core,inventory,
            intent.Inventory,restore,out var projected));
        Assert.NotNull(projected);
        int firstValidationRestores=restores;
        Assert.True(firstValidationRestores<=1);
        Assert.True(InventoryTransactionValidation.TryValidate(current,intent.Core,inventory,
            intent.Inventory,restore,out _));
        // 相同 current 快照引用与相同 PreparedTransaction 的只读验证不再重复恢复。
        Assert.Equal(firstValidationRestores,restores);
        int beforeCommit=restores;
        var commit=new CoreTransactions(store,restore).Commit(intent.Core);
        Assert.Equal(TransactionStatus.Committed,commit.Status);
        // 最终提交必须由本次 restore 重新接受候选：只保留这一次真实恢复，不再重复多次恢复。
        Assert.Equal(beforeCommit+1,restores);
        Assert.Equal(1,store.Read().Revision);
    }

    [Fact]
    public void CachedValidationIsIsolatedByRestoreContextAndCommitNeverBypassesRejectingRestore()
    {
        var (core,initial)=CreateSave();
        var store=new InMemoryCoreTransactionStore(initial);
        Func<CoreSaveSnapshot,CoreSaveState?> restore=snapshot=>
            core.TryRestoreSave("save",snapshot,out var state)?state:null;
        Func<CoreSaveSnapshot,CoreSaveState?> rejecting=_=>null;
        var plant=new InventoryAddress("game","field","0");
        var output=new InventoryAddress("game","player","0");
        var inventory=new GeneticInventorySnapshot("game",0,new[]{new GeneticInventorySlot(plant,"plant",1)});
        var preparation=new HarvestPreparation(store,restore,core.Bindings);
        var intent=preparation.Prepare("rules",0,inventory,plant,output,"game","plant","fruit","fruit",
            0,1,999,false,new GeneticTime("game",2));
        Assert.NotNull(intent);
        var current=store.Read();
        Assert.True(InventoryTransactionValidation.TryValidate(current,intent!.Core,inventory,
            intent.Inventory,restore,out _));
        // 不同（拒绝性）restore 委托属于不同验证上下文，不得命中先前缓存。
        Assert.False(InventoryTransactionValidation.TryValidate(current,intent.Core,inventory,
            intent.Inventory,rejecting,out _));
        Assert.Equal(TransactionStatus.Rejected,
            new CoreTransactions(store,rejecting).Commit(intent.Core).Status);
        Assert.Equal(0,store.Read().Revision);

        // 不同 Core/规则集由不同恢复委托表示，同样不得跨上下文复用。
        var other=new GeneticsCore();
        other.FreezeRules();
        Func<CoreSaveSnapshot,CoreSaveState?> otherRestore=snapshot=>
            other.TryRestoreSave("save",snapshot,out var state)?state:null;
        Assert.False(InventoryTransactionValidation.TryValidate(current,intent.Core,inventory,
            intent.Inventory,otherRestore,out _));
        Assert.Equal(TransactionStatus.Rejected,
            new CoreTransactions(store,otherRestore).Commit(intent.Core).Status);
        Assert.Equal(0,store.Read().Revision);

        // 即使同一委托的捕获状态之后改为拒绝，最终 Commit 仍会直接调用 restore 而不因对象缓存通过。
        bool rejectNow=false;
        Func<CoreSaveSnapshot,CoreSaveState?> toggled=snapshot=>rejectNow
            ?null
            :core.TryRestoreSave("save",snapshot,out var state)?state:null;
        var second=new HarvestPreparation(store,toggled,core.Bindings)
            .Prepare("rules",0,inventory,plant,output,"game","plant","fruit","fruit",
                0,1,999,false,new GeneticTime("game",2));
        Assert.NotNull(second);
        rejectNow=true;
        Assert.Equal(TransactionStatus.Rejected,
            new CoreTransactions(store,toggled).Commit(second!.Core).Status);
        Assert.Equal(0,store.Read().Revision);
        rejectNow=false;
        Assert.Equal(TransactionStatus.Committed,
            new CoreTransactions(store,toggled).Commit(second.Core).Status);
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
        Assert.Same(session.Restore,session.Restore);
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
    public void JointAdapterReusesReadsButRevalidatesRealStateBeforeWriteAndAfterWrite()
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
        // TryApply 写入前强制真实读取（Begin/Recover 缓存失效），写后再次真实读取。
        Assert.Equal(3,reads);
        Assert.Same(after,adapter.Read());
        Assert.Equal(3,reads);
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

    [Fact]
    public void ContinuousJointTransactionsAcrossArchiveThresholdKeepHistoryAndRevalidateSnapshotFiles()
    {
        var (core,initial)=CreateSave(quantity:30);
        Func<CoreSaveSnapshot,CoreSaveState?> restore=snapshot=>
            core.TryRestoreSave("save",snapshot,out var state)?state:null;
        var session=SaveBoundCheckpoint.Open(initial,null,restore);
        string directory=Path.Combine(Path.GetTempPath(),"sg-p1r1-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string journalPath=Path.Combine(directory,"journal.json");
        try
        {
            var journal=new HostJointRecoveryJournal(journalPath,"save");
            var preparation=new BatchJointPreparation(session.Store,restore,core.Merge);
            const string adapter="stardew.inventory",player="player:1";
            var source=new InventoryAddress(adapter,player,"0");
            var physical=new GeneticInventorySnapshot(adapter,0,
                new[]{new GeneticInventorySlot(source,"plant",30)});
            const int transactions=11;
            for(int i=0;i<transactions;i++)
            {
                string id="split-"+i.ToString(CultureInfo.InvariantCulture);
                string outputId="child-"+i.ToString(CultureInfo.InvariantCulture);
                var target=new InventoryAddress(adapter,player,(i+1).ToString(CultureInfo.InvariantCulture));
                var intent=preparation.Prepare(id,"rules",session.Store.Read().Revision,physical,source,target,
                    outputId,new GeneticTime("game",2+i),1,999);
                Assert.NotNull(intent);
                string checkpoint=session.Capture();
                using var scope=journal.BeginOperationScope();
                Assert.Null(journal.ForNext(checkpoint).Read());
                var inventory=new HostJointInventoryAdapter(physical,intent!.Inventory,checkpoint,journal,
                    ()=>physical,plan=>
                    {
                        if(!GeneticInventoryValidation.TryProject(physical,plan,out var projected)||projected==null)
                            return PlayerSlotWriteStatus.Rejected;
                        physical=projected;
                        return PlayerSlotWriteStatus.Applied;
                    });
                var coordinator=new JointInventoryTransaction(session.Store,inventory,
                    journal.ForNext(checkpoint),restore);
                Assert.Equal(JointCommitStatus.Committed,coordinator.Begin(intent.Core,intent.Inventory));
                Assert.Equal(i+1,session.Store.Read().Revision);
                Assert.Equal(i+1,journal.IntentCount);
                Assert.True(GeneticInventoryValidation.MatchesLifecycle(physical,
                    restore(session.Store.Read())!.Lifecycle));
            }
            Assert.Equal(transactions-1,File.ReadAllLines(journalPath+".history").Length);

            // 取消未应用意图：归档历史必须回退到上一已完成边界，不得重复追加或丢历史。
            {
                var cancelled=preparation.Prepare("split-cancel","rules",session.Store.Read().Revision,
                    physical,source,new InventoryAddress(adapter,player,"99"),"child-cancel",
                    new GeneticTime("game",2+transactions),1,999);
                Assert.NotNull(cancelled);
                string checkpoint=session.Capture();
                using var scope=journal.BeginOperationScope();
                Assert.True(journal.ForNext(checkpoint).TryBegin(cancelled!));
                Assert.Equal(InventoryApplyState.NotApplied,journal.GetApplyState("split-cancel"));
                Assert.True(journal.TryCancelUnapplied("split-cancel",checkpoint,physical));
                Assert.Equal(transactions,journal.IntentCount);
            }

            // Core-only 后继推进：保留归档历史与游标，最终确认需接受 CoreOnlyAdvances 证明。
            Assert.Equal(TransactionStatus.Prepared,
                new CoreTransactions(session.Store,restore).Prepare("core.maturity:test","fp",
                    session.Store.Read().Revision,_=>true,out var coreOnly,
                    new[]{new GeneticEventDraft("core.maturity","plant","{}")}).Status);
            Assert.Equal(TransactionStatus.Committed,
                new CoreTransactions(session.Store,restore).Commit(coreOnly!).Status);
            string saved=session.Capture();
            using(var scope=journal.BeginOperationScope())
            {
                Assert.True(journal.TryRecordCoreOnlyAdvance(saved));
                Assert.Equal(transactions,journal.IntentCount);
                Assert.Equal(transactions,journal.ReadHistoryEvidence().Count);
            }

            var reopened=new HostJointRecoveryJournal(journalPath,"save");
            Assert.Equal(transactions,reopened.IntentCount);
            Assert.Equal(Enumerable.Range(0,transactions).Select(i=>"split-"+i),
                reopened.ReadHistoryEvidence().Select(item=>item.TransactionId));
            string[] historyLines=File.ReadAllLines(journalPath+".history");
            Assert.True(historyLines.Length>=transactions-1);
            string? snapshotReference=null;
            foreach(string line in historyLines.Take(transactions-1))
            {
                using var frame=JsonDocument.Parse(line);
                string candidate=frame.RootElement.GetProperty("Entry").GetProperty("Intent").GetProperty("Core")
                    .GetProperty("CandidateJson").GetString()!;
                if(candidate.StartsWith("sg.snapshot.",StringComparison.Ordinal))
                {
                    snapshotReference=candidate;
                    break;
                }
            }
            Assert.NotNull(snapshotReference);
            string snapshotPath=journalPath+".snapshot-"+snapshotReference!.Split(':')[1];
            byte[] original=File.ReadAllBytes(snapshotPath);
            File.WriteAllText(snapshotPath,"invalid");
            // 归档历史 Entry 的引用字符串可能来自已验证前缀缓存，但最终确认仍必须重新读取独立快照文件。
            Assert.False(reopened.TryConfirmJournal(saved,_=>true,clearJournal:false));
            Assert.False(journal.TryConfirmJournal(saved,_=>true,clearJournal:false));
            Assert.True(File.Exists(journalPath));
            File.WriteAllBytes(snapshotPath,original);
            Assert.True(reopened.TryConfirmJournal(saved,_=>true,clearJournal:false));
            Assert.True(reopened.TryConfirmJournal(saved,_=>true,clearJournal:true));
            Assert.False(File.Exists(journalPath));
        }
        finally
        {
            try{Directory.Delete(directory,true);}catch{}
        }
    }

    [Fact]
    public void CachedStateEncodingIsBoundToSnapshotInstanceAndTracksNewRevision()
    {
        var (_,initial)=CreateSave(freeze:true);
        string first=CoreSaveCodec.EncodeCached(initial);
        Assert.Same(first,CoreSaveCodec.EncodeCached(initial));
        Assert.Equal(CoreSaveCodec.Encode(initial),first);
        var next=initial with {Revision=1};
        string changed=CoreSaveCodec.EncodeCached(next);
        Assert.NotEqual(first,changed);
        Assert.Equal(CoreSaveCodec.Encode(next),changed);
    }

    [Fact]
    public void SnapshotEncodingComparisonMatchesContentHashAndInlineText()
    {
        var files=new CountingRecoveryFileSystem();
        var store=new HostRecoverySnapshotStore("journal",files);
        string large=new string('a',5000);
        string reference=store.Pack(large);
        Assert.True(store.MatchesEncoded(reference,large));
        Assert.False(store.MatchesEncoded(reference,large+"b"));
        Assert.True(store.MatchesEncoded("inline","inline"));
        Assert.False(store.MatchesEncoded("inline","other"));
    }

    [Fact]
    public void LiveCheckpointRegistrationMatchesSameSessionStateInsideOperationScope()
    {
        var (core,_)=CreateSave(freeze:true);
        Func<CoreSaveSnapshot,CoreSaveState?> restore=snapshot=>
            core.TryRestoreSave("save",snapshot,out var state)?state:null;
        using var session=HostSaveSession.Open(core,"save",null);
        var transactions=new CoreTransactions(session.Store,restore);
        Assert.Equal(TransactionStatus.Prepared,
            transactions.Prepare("perf-live","fp",0,_=>true,out var prepared).Status);
        var plan=new GeneticInventoryPlan("perf-live","adapter",0,
            Array.Empty<InventorySlotChange>());
        var journal=new HostJointRecoveryJournal("journal","save",new CountingRecoveryFileSystem());
        Assert.True(journal.TryBegin(new JointInventoryIntent(prepared!,plan)));
        journal.MarkApplying("perf-live");
        journal.MarkApplied("perf-live");
        Assert.Equal(TransactionStatus.Committed,transactions.Commit(prepared!).Status);
        journal.Complete("perf-live");
        string saved=session.Capture(out var live);
        journal.RememberLiveCheckpoint(saved,live);
        using(var scope=journal.BeginOperationScope())
        {
            Assert.True(journal.MatchesCheckpoint(saved));
            Assert.Same(saved,session.Capture());
            Assert.True(journal.MatchesCheckpoint(saved));
        }
        // 域外确认不享受热路径快捷比较，仍走完整候选读取与编码比对。
        Assert.True(journal.MatchesCheckpoint(saved));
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
