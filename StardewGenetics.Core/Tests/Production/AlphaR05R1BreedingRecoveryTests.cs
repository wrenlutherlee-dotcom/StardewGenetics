using System.Collections.ObjectModel;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Materials;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Host;

namespace StardewGenetics.Production.Tests;

/// <summary>
/// Alpha R05-R1 专项回归：实验植株显式角色堆叠/拆分/合并、单人自交杂交与重开/重载、
/// 真实 Host 联合事务门禁下的育种失败收敛、材料资格恢复与有符号玩家 ID。
/// </summary>
public sealed class AlphaR05R1BreedingRecoveryTests:IDisposable
{
    private static readonly GeneticTime StartTime=new("game:b4",100);
    private static readonly GeneticTime ClaimTime=new("game:b4",200);
    private readonly string tempDirectory=Path.Combine(Path.GetTempPath(),
        "sg-r05r1-"+Guid.NewGuid().ToString("N"));
    private int journalCounter;

    public AlphaR05R1BreedingRecoveryTests()=>Directory.CreateDirectory(tempDirectory);

    public void Dispose()
    {
        try{Directory.Delete(tempDirectory,true);}catch(IOException){}catch(UnauthorizedAccessException){}
    }

    private string NewJournalPath()=>Path.Combine(tempDirectory,"journal-"+(journalCounter++)+".json");

    private static string RepoRoot()
    {
        var directory=new DirectoryInfo(AppContext.BaseDirectory);
        while(directory!=null)
        {
            if(File.Exists(Path.Combine(directory.FullName,"AGENTS.md")))return directory.FullName;
            directory=directory.Parent;
        }
        throw new InvalidOperationException("Repository root not found.");
    }

    private static string ReadHostFile(params string[] parts)=>
        File.ReadAllText(Path.Combine(new[]{RepoRoot(),"StardewGenetics.Host"}.Concat(parts).ToArray()))
            .Replace("\r\n","\n");

    private static string ReadBaseFile(params string[] parts)=>
        File.ReadAllText(Path.Combine(new[]{RepoRoot(),"StardewGenetics.Base"}.Concat(parts).ToArray()))
            .Replace("\r\n","\n");

    private static HostGameplayPolicyEngine BreedingPolicyEngine()
    {
        var registry=new HostGameplayPolicyRegistry();
        var scoped=registry.ForOwner("Demo.R05R1");
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,scoped.RegisterBaseRule(
            new HostGameplayBaseRuleDefinition("Demo.R05R1.rule.hybridization.gold_fee",
                HostGameplayPolicyKind.GoldFee,
                new HostGameplayPolicyScope(HostGameplayOperationKind.ArtificialHybridization),
                10,"Hybridization fee")));
        return registry.TryFreeze()!;
    }

    private static HostBreedingPlanner Planner(BreedingTestEnv env,ICoreTransactionStore store,
        HostGameplayPolicyEngine? policies=null)=>new(store,env.Restore,env.Core.Bindings,env.Mappings,
            env.Core.EffectiveRuleFingerprint!,BreedingTestEnv.SaveId,BreedingTestEnv.PlayerContainer,policies);

    private static GeneticInventorySnapshot SnapshotWithBreeding(long revision,BreedingTestEnv env,
        HostBreedingState breeding,params GeneticInventorySlot[] physical)
    {
        var slots=new List<GeneticInventorySlot>(physical);
        foreach(var observed in HostBreedingObservation.Build(BreedingTestEnv.SaveId,breeding,env.Mappings,
            env.Core.Bindings))
        {
            Assert.True(MaterialBindingCodec.TryDecode(observed.Binding,out var binding)&&binding!=null);
            slots.Add(new GeneticInventorySlot(observed.Address,binding!.MaterialId,observed.Quantity));
        }
        var ordered=slots.OrderBy(slot=>slot.Address.ContainerId,StringComparer.Ordinal)
            .ThenBy(slot=>slot.Address.SlotId,StringComparer.Ordinal).ToArray();
        var snapshot=new GeneticInventorySnapshot(HostBreeding.AdapterId,revision,ordered);
        Assert.True(GeneticInventoryValidation.Valid(snapshot));
        return snapshot;
    }

    private static (HostBreedingState State,int Revision) ReadBreeding(BreedingTestEnv env,
        CoreSaveSnapshot snapshot)
    {
        Assert.True(env.Restore(snapshot)!=null);
        var state=env.Restore(snapshot)!;
        Assert.True(HostBreedingStateCodec.TryReadExtension(state,out var breeding,out int revision,out var error),
            error);
        Assert.NotNull(breeding);
        return (breeding!,revision);
    }

    private static HostBreedingRequest SelfStart(string requestId,long coreRevision,int breedingRevision,
        int slot,string materialId,int quantity=1,int fee=10)=>
        new(requestId,HostBreedingAction.StartSelfBatch,coreRevision,breedingRevision,
            SourceSlot:slot,SecondSlot:-1,Quantity:quantity,ExpectedSourceQuantity:quantity,
            ExpectedMaterialId:materialId,FeePerItem:fee,DurationDays:1,TransplantReductionDays:1,
            RuleId:BreedingTestEnv.SelfRule)
        {
            ExpectedGoldCost=fee
        };

    private static HostBreedingRequest CrossStart(string requestId,long coreRevision,int breedingRevision,
        int firstSlot,string firstMaterial,int secondSlot,string secondMaterial,int fee=10)=>
        new(requestId,HostBreedingAction.StartCrossBatch,coreRevision,breedingRevision,
            SourceSlot:firstSlot,SecondSlot:secondSlot,Quantity:1,ExpectedSourceQuantity:1,
            ExpectedSecondQuantity:1,ExpectedMaterialId:firstMaterial,
            ExpectedSecondMaterialId:secondMaterial,FeePerItem:fee,DurationDays:1,
            TransplantReductionDays:1,RuleId:BreedingTestEnv.CrossRule)
        {
            ExpectedGoldCost=fee
        };

    private static BreedingTestEnv ThreeParentEnv(bool includeP4=false)
    {
        var ids=includeP4?new[]{"p1","p2","p3","p4"}:new[]{"p1","p2","p3"};
        return new BreedingTestEnv(seed:(core,save)=>{
            foreach(var id in ids)
            {
                var found=save.Lineage.Found(BreedingTestEnv.Record(core),"node-"+id,"family-"+id);
                save.Lifecycle.Track(found,id,1,BreedingTestEnv.Time,"create-"+id);
            }
        });
    }

    private static JointInventoryIntent StartOutcome(BreedingTestEnv env,ICoreTransactionStore store,
        HostGameplayPolicyEngine policies,GeneticInventorySnapshot baseline,string idsPrefix,
        int slot,string materialId,int coreRevision,int breedingRevision,string requestId)
    {
        var source=env.SourceItem(slot,materialId,1,999,BreedingTestEnv.SeedlingItemId);
        var record=env.Restore(store.Read())!.Lifecycle.Find(materialId)!.Record;
        var attempts=env.ComputeAttempts(new ReproductionParent(materialId,record),
            new ReproductionParent(materialId,record),BreedingTestEnv.SelfRule,1);
        var outcome=Planner(env,store,policies).PlanStart(
            SelfStart(requestId,coreRevision,breedingRevision,slot,materialId),HostBreedingBatchKind.Self,
            new[]{source},attempts,baseline,env.Ids(idsPrefix,1),StartTime,currentDay:1,moneyBefore:100,
            environment:new HostGameplayPolicyEnvironment(1,600,"spring"));
        Assert.Equal(HostBreedingPlanStatus.Prepared,outcome.Status);
        return new JointInventoryIntent(outcome.Core!,outcome.Inventory!);
    }

    [Fact]
    public void EquivalentSeedlingsStackSplitRemergeAndDifferentGenotypeIsRejected()
    {
        var env=new BreedingTestEnv(seed:(core,save)=>{
            var record=save.Lineage.Found(BreedingTestEnv.Record(core),"node-stack","family-stack");
            save.Lifecycle.Track(record,"seed-a",1,BreedingTestEnv.Time,"create-a");
            save.Lifecycle.Track(record,"seed-b",1,BreedingTestEnv.Time,"create-b");
        });
        const string itemId=BreedingTestEnv.SeedlingItemId;
        Assert.Equal(BreedingTestEnv.SpeciesId,
            HostMaterialEntityLookupLogic.ResolvePhysicalItemSpecies(env.Core.Bindings,itemId));
        Assert.True(env.Mappings.IsSeedlingItem(itemId));
        Assert.Equal(BreedingTestEnv.SpeciesId,env.Mappings.UniqueSpeciesForItem(itemId));
        Assert.Null(env.Core.Bindings.Find("stardew",itemId,"item"));

        static HostStackView View(string materialId,string days,int quality=0)=>new(
            true,"StardewValley.Object",itemId,"Parsnip Seedling",quality,null,"",
            999,new[]{
                new KeyValuePair<string,string>(HostStackContract.MaterialBindingKey,
                    MaterialBindingCodec.Encode(new(1,BreedingTestEnv.SaveId,materialId))),
                new KeyValuePair<string,string>(HostBreeding.TransplantDaysKey,days)
            });
        Assert.True(HostStackContract.IsMergeCompatible(View("seed-a","1"),View("seed-b","1"),
            vanillaCanStackWith:true));
        Assert.False(HostStackContract.IsMergeCompatible(View("seed-a","1"),View("seed-b","2"),
            vanillaCanStackWith:true));
        Assert.False(HostStackContract.IsMergeCompatible(View("seed-a","1",quality:1),
            View("seed-b","1",quality:0),vanillaCanStackWith:true));

        var restore=env.Restore;
        var session=SaveBoundCheckpoint.Open(env.Store.Read(),null,restore);
        var slot0=env.PlayerSlot(0);
        var slot1=env.PlayerSlot(1);
        var slot2=env.PlayerSlot(2);
        var baseline=new GeneticInventorySnapshot(HostBreeding.AdapterId,0,new[]{
            new GeneticInventorySlot(slot0,"seed-a",1),new GeneticInventorySlot(slot1,"seed-b",1)
        });
        var preparation=new BatchJointPreparation(session.Store,restore,env.Core.Merge);
        var merge=preparation.Prepare("merge-r1","rules",0,baseline,slot0,slot1,"merged",StartTime,
            null,999,MergePolicy.SameGenotype);
        Assert.NotNull(merge);
        Assert.True(HostJointRecoveryJournal.IsBatchInventoryOnly(merge!));
        var mergeResult=new CoreTransactions(session.Store,restore).Commit(merge!.Core);
        Assert.Equal(TransactionStatus.Committed,mergeResult.Status);
        var mergedState=env.Restore(session.Store.Read())!;
        Assert.Equal("core.consumed",mergedState.Lifecycle.Find("seed-a")!.State);
        Assert.Equal("core.consumed",mergedState.Lifecycle.Find("seed-b")!.State);
        Assert.Equal(2,mergedState.Lifecycle.Find("merged")!.Quantity);
        Assert.True(GeneticInventoryValidation.TryProject(baseline,merge.Inventory,out var afterMerge));

        var splitSnapshot=new GeneticInventorySnapshot(HostBreeding.AdapterId,1,new[]{
            new GeneticInventorySlot(slot1,"merged",2)
        });
        var split=preparation.Prepare("split-r1","rules",1,splitSnapshot,slot1,slot2,"split-child",
            StartTime,1,999);
        Assert.NotNull(split);
        Assert.True(HostJointRecoveryJournal.IsBatchInventoryOnly(split!));
        Assert.Equal(TransactionStatus.Committed,
            new CoreTransactions(session.Store,restore).Commit(split!.Core).Status);
        var splitState=env.Restore(session.Store.Read())!;
        Assert.Equal(1,splitState.Lifecycle.Find("merged")!.Quantity);
        Assert.Equal(1,splitState.Lifecycle.Find("split-child")!.Quantity);

        var remergeSnapshot=new GeneticInventorySnapshot(HostBreeding.AdapterId,2,new[]{
            new GeneticInventorySlot(slot1,"merged",1),
            new GeneticInventorySlot(slot2,"split-child",1)
        });
        var remerge=preparation.Prepare("remerge-r1","rules",2,remergeSnapshot,slot1,slot2,"merged-again",
            StartTime,null,999,MergePolicy.SameGenotype);
        Assert.NotNull(remerge);
        Assert.Equal(TransactionStatus.Committed,
            new CoreTransactions(session.Store,restore).Commit(remerge!.Core).Status);
        var finalState=env.Restore(session.Store.Read())!;
        Assert.Equal(2,finalState.Lifecycle.Find("merged-again")!.Quantity);
        Assert.Equal("core.consumed",finalState.Lifecycle.Find("merged")!.State);
        Assert.Equal("core.consumed",finalState.Lifecycle.Find("split-child")!.State);
        Assert.Equal(2,afterMerge!.Slots.Single(slot=>slot.Address==slot1).Quantity);

        var different=new BreedingTestEnv(seed:(core,save)=>{
            var first=save.Lineage.Found(BreedingTestEnv.Record(core,new[]{"A","A"},new[]{"B","B"}),
                "node-d1","family-d1");
            var second=save.Lineage.Found(BreedingTestEnv.Record(core,new[]{"a","a"},new[]{"b","b"}),
                "node-d2","family-d2");
            save.Lifecycle.Track(first,"diff-a",1,BreedingTestEnv.Time,"create-d1");
            save.Lifecycle.Track(second,"diff-b",1,BreedingTestEnv.Time,"create-d2");
        });
        var diffSession=SaveBoundCheckpoint.Open(different.Store.Read(),null,different.Restore);
        var diffBaseline=new GeneticInventorySnapshot(HostBreeding.AdapterId,0,new[]{
            new GeneticInventorySlot(different.PlayerSlot(0),"diff-a",1),
            new GeneticInventorySlot(different.PlayerSlot(1),"diff-b",1)
        });
        var rejected=new BatchJointPreparation(diffSession.Store,different.Restore,different.Core.Merge)
            .Prepare("reject-diff","rules",0,diffBaseline,different.PlayerSlot(0),different.PlayerSlot(1),
                "diff-merged",StartTime,null,999,MergePolicy.SameGenotype);
        Assert.Null(rejected);

        string preparationSource=ReadHostFile("SmapiPlayerInventoryPreparation.cs");
        string factorySource=ReadHostFile("SmapiGeneticItemFactory.cs");
        Assert.DoesNotContain("bindings.Find(\"stardew\",old.QualifiedItemId,\"item\")",preparationSource,
            StringComparison.Ordinal);
        Assert.DoesNotContain("bindings.Find(\"stardew\",source.QualifiedItemId,\"item\")",factorySource,
            StringComparison.Ordinal);
        Assert.Contains("HostMaterialEntityLookupLogic.ResolvePhysicalItemSpecies(bindings,old.QualifiedItemId)",
            preparationSource,StringComparison.Ordinal);
        Assert.Contains("HostMaterialEntityLookupLogic.ResolvePhysicalItemSpecies(bindings,source.QualifiedItemId)",
            factorySource,StringComparison.Ordinal);
    }

    [Fact]
    public void SignedPlayerIdsAcceptedAcrossSinglePlayerContextRemaindersAndPolicies()
    {
        Assert.True(HostAlphaRuntime.IsSinglePlayerContext(true,0,true,true,false,true,
            -1234567890123L,-1234567890123L,"save-a","save-a"));
        Assert.True(HostAlphaRuntime.IsSinglePlayerContext(true,0,true,true,false,true,
            long.MinValue,long.MinValue,"save-a","save-a"));
        Assert.False(HostAlphaRuntime.IsSinglePlayerContext(true,0,true,true,false,true,
            -1234567890123L,-1234567890124L,"save-a","save-a"));

        var remainder=new HostGameplayRemainderState(new[]{
            new HostGameplayRemainderEntry(-42,HostGameplayOperationKind.Nursery,
                HostGameplayPolicyKind.MaterialConsumption,"resource-key",new string('A',64),1)
        });
        Assert.True(HostGameplayRemainderCodec.TryValidate(remainder,out var validateError),validateError);
        string encoded=HostGameplayRemainderCodec.Encode(remainder);
        Assert.True(HostGameplayRemainderCodec.TryDecode(encoded,out var decoded,out var decodeError),decodeError);
        Assert.Equal(-42,decoded!.Entries.Single().PlayerId);

        var engine=BreedingPolicyEngine();
        var context=new HostGameplayPolicyContext(-42,"save-r1",HostGameplayOperationKind.ArtificialHybridization,
            1,BreedingTestEnv.SpeciesId,"p1",BreedingTestEnv.SeedlingItemId,null,1,600,"spring","self",1,1,null);
        var evaluation=engine.Evaluate(context,10,allowLegacyFallback:false,HostGameplayRemainderState.Empty);
        Assert.True(evaluation.Success,evaluation.ErrorCode);
        Assert.Equal(10,evaluation.GoldCost);

        var unlockContext=new HostEngineeringUnlockContext(-42,"save-r1",HostEngineeringOperation.Extraction,
            BreedingTestEnv.SpeciesId,"p1","(O)24",null,null,1,600,"spring");
        Assert.True(engine.EvaluateEngineeringUnlocks(unlockContext,out var failed,out var unlockError),
            unlockError);
        Assert.Empty(failed);

        var negativeEnv=new BreedingTestEnv(seed:(core,save)=>{
            var found=save.Lineage.Found(BreedingTestEnv.Record(core),"node-neg","family-neg");
            save.Lifecycle.Track(found,"neg-parent",1,BreedingTestEnv.Time,"create-neg");
        });
        var negativeSession=SaveBoundCheckpoint.Open(negativeEnv.Store.Read(),null,negativeEnv.Restore);
        const string negativeContainer="player:-9007199254740993";
        var negativeAddress=new InventoryAddress(HostBreeding.AdapterId,negativeContainer,"0");
        var negativeSnapshot=new GeneticInventorySnapshot(HostBreeding.AdapterId,0,
            new[]{new GeneticInventorySlot(negativeAddress,"neg-parent",1)});
        var negativeSource=new HostBreedingSourceItem(negativeAddress,0,"neg-parent",1,
            new HostGeneBankTemplate(BreedingTestEnv.SeedlingItemId,0,null,null),999,"fp-neg","binding-neg",false);
        var negativeRecord=negativeEnv.Restore(negativeSession.Store.Read())!.Lifecycle.Find("neg-parent")!.Record;
        var negativeAttempts=negativeEnv.ComputeAttempts(new ReproductionParent("neg-parent",negativeRecord),
            new ReproductionParent("neg-parent",negativeRecord),BreedingTestEnv.SelfRule,1);
        var negativePlanner=new HostBreedingPlanner(negativeSession.Store,negativeEnv.Restore,
            negativeEnv.Core.Bindings,negativeEnv.Mappings,negativeEnv.Core.EffectiveRuleFingerprint!,
            BreedingTestEnv.SaveId,negativeContainer,engine);
        var negativeOutcome=negativePlanner.PlanStart(
            SelfStart("req-negative-player",0,0,0,"neg-parent"),HostBreedingBatchKind.Self,
            new[]{negativeSource},negativeAttempts,negativeSnapshot,negativeEnv.Ids("negative-player",1),
            StartTime,1,100,new HostGameplayPolicyEnvironment(1,600,"spring"));
        Assert.Equal(HostBreedingPlanStatus.Prepared,negativeOutcome.Status);
        Assert.True(HostBreedingIntentValidation.IsBreedingInventoryOnly(
            new JointInventoryIntent(negativeOutcome.Core!,negativeOutcome.Inventory!)));
    }

    [Fact]
    public void SinglePlayerBreedingFailureConvergesThenSelfCrossReopenReloadContinue()
    {
        var env=ThreeParentEnv(includeP4:true);
        var policies=BreedingPolicyEngine();
        var initial=env.Store.Read();
        var session=SaveBoundCheckpoint.Open(initial,null,env.Restore);
        var playerSlots=new[]{
            new GeneticInventorySlot(env.PlayerSlot(0),"p1",1),
            new GeneticInventorySlot(env.PlayerSlot(1),"p2",1),
            new GeneticInventorySlot(env.PlayerSlot(2),"p3",1),
            new GeneticInventorySlot(env.PlayerSlot(3),"p4",1)
        };
        var baseline=new GeneticInventorySnapshot(HostBreeding.AdapterId,0,playerSlots);
        Assert.True(GeneticInventoryValidation.Valid(baseline));
        var journal=new HostJointRecoveryJournal(NewJournalPath(),BreedingTestEnv.SaveId);
        var actual=baseline;

        // 第一次合法自交在真实 Host 联合事务门禁内因实体复核失败被完整补偿：可拒绝失败不得冻结会话。
        var firstIntent=StartOutcome(env,session.Store,policies,baseline,"self-fail",0,"p1",0,0,
            "req-self-fail");
        string firstCheckpoint=session.Capture();
        var firstAdapter=new HostJointInventoryAdapter(baseline,firstIntent.Inventory,firstCheckpoint,journal,
            ()=>actual,plan=>{
                Assert.Equal(InventoryApplyState.Unknown,
                    journal.GetApplyStateForNext(plan.TransactionId,firstCheckpoint));
                Assert.True(journal.RecordBreedingMoneyEvidence(plan.TransactionId,100,90));
                return PlayerSlotWriteStatus.Rejected;
            });
        var firstCoordinator=new JointInventoryTransaction(session.Store,firstAdapter,
            journal.ForNext(firstCheckpoint),env.Restore,_=>true);
        Assert.Equal(JointCommitStatus.Rejected,firstCoordinator.Begin(firstIntent.Core,firstIntent.Inventory));
        Assert.True(firstAdapter.WasRejectedCleanly(firstIntent.Core.Id));
        Assert.Null(journal.Read());
        Assert.Equal(0,session.Store.Read().Revision);
        Assert.True(actual.Slots.ToHashSet().SetEquals(baseline.Slots));
        Assert.Equal(firstCheckpoint,session.Capture());

        // 失败后同一亲本数量、绑定与资格仍在，且可在育种/种质资源库列表中继续被识别。
        var afterFailure=env.Restore(session.Store.Read())!;
        Assert.Equal("core.active",afterFailure.Lifecycle.Find("p1")!.State);
        Assert.Equal(1,afterFailure.Lifecycle.Find("p1")!.Quantity);
        var binding=MaterialBindingCodec.Encode(new MaterialBinding(1,BreedingTestEnv.SaveId,"p1"));
        var lookup=HostMaterialEntityLookupLogic.ResolveItem(binding,BreedingTestEnv.SeedlingItemId,1,
            BreedingTestEnv.SaveId,env.Core.Bindings,afterFailure.Lifecycle.Find);
        Assert.Equal(HostMaterialLookupStatus.Available,lookup.Status);
        var eligibilityEnv=new HostMaterialEligibilityEnvironment(env.Core.Query.GetCatalog(),env.Core.Query,
            env.Mappings,id=>afterFailure.Lifecycle.History(id),
            id=>afterFailure.Lifecycle.FindBatchOrigin(id),id=>session.Store.Find(id));
        var parentEligibility=HostMaterialEligibilityLogic.Evaluate(HostMaterialUse.BreedingParent,
            BreedingTestEnv.SeedlingItemId,lookup,eligibilityEnv);
        Assert.True(parentEligibility.Relevant);
        Assert.True(parentEligibility.Eligible);
        Assert.Null(parentEligibility.ReasonCode);
        var bankEligibility=HostMaterialEligibilityLogic.Evaluate(HostMaterialUse.GeneBankDeposit,
            BreedingTestEnv.SeedlingItemId,lookup,eligibilityEnv);
        Assert.True(bankEligibility.Relevant);
        Assert.True(bankEligibility.Eligible);
        Assert.Null(bankEligibility.ReasonCode);
        Assert.Equal(HostBreeding.SeedlingRole,bankEligibility.OperationRole);

        // 重新执行合法自交（新请求）成功，并记录提交与亲本可用性。
        var selfOutcome=Planner(env,session.Store,policies).PlanStart(
            SelfStart("req-self-ok",0,0,0,"p1"),HostBreedingBatchKind.Self,
            new[]{env.SourceItem(0,"p1",1,999,BreedingTestEnv.SeedlingItemId)},
            env.ComputeAttempts(new ReproductionParent("p1",afterFailure.Lifecycle.Find("p1")!.Record),
                new ReproductionParent("p1",afterFailure.Lifecycle.Find("p1")!.Record),
                BreedingTestEnv.SelfRule,1),
            baseline,env.Ids("self-ok2",1),StartTime,1,100,
            new HostGameplayPolicyEnvironment(1,600,"spring"));
        Assert.Equal(HostBreedingPlanStatus.Prepared,selfOutcome.Status);
        var selfCommit=CommitBreeding(session,journal,env,actual,selfOutcome,out actual);
        Assert.Equal(JointCommitStatus.Committed,selfCommit);
        Assert.Equal(1,session.Store.Read().Revision);
        var (selfState,selfBreedingRevision)=ReadBreeding(env,session.Store.Read());
        var selfBatch=Assert.Single(selfState.Batches);
        Assert.Equal(HostBreedingPersistedStatus.InProgress,selfBatch.Status);
        Assert.Equal("p1",selfBatch.Parents.Single().MaterialId);
        Assert.Equal("core.active",env.Restore(session.Store.Read())!.Lifecycle.Find("p1")!.State);

        // 连续执行杂交批次：使用同一 Host 库存、会话与日志链。
        var crossRecord=env.Restore(session.Store.Read())!.Lifecycle;
        var crossSources=new[]{
            env.SourceItem(1,"p2",1,999,BreedingTestEnv.SeedlingItemId),
            env.SourceItem(2,"p3",1,999,BreedingTestEnv.SeedlingItemId)
        };
        var crossAttempts=env.ComputeAttempts(
            new ReproductionParent("p2",crossRecord.Find("p2")!.Record),
            new ReproductionParent("p3",crossRecord.Find("p3")!.Record),BreedingTestEnv.CrossRule,1);
        var crossOutcome=Planner(env,session.Store,policies).PlanStart(
            CrossStart("req-cross-ok",1,selfBreedingRevision,1,"p2",2,"p3"),HostBreedingBatchKind.Cross,
            crossSources,crossAttempts,actual,env.Ids("cross-ok",1),StartTime,1,100,
            new HostGameplayPolicyEnvironment(1,600,"spring"));
        Assert.Equal(HostBreedingPlanStatus.Prepared,crossOutcome.Status);
        Assert.Equal(JointCommitStatus.Committed,
            CommitBreeding(session,journal,env,actual,crossOutcome,out actual));
        Assert.Equal(2,session.Store.Read().Revision);
        var (twoBatches,twoRevision)=ReadBreeding(env,session.Store.Read());
        Assert.Equal(2,twoBatches.Batches.Count);
        Assert.All(twoBatches.Batches,batch=>Assert.Equal(HostBreedingPersistedStatus.InProgress,batch.Status));
        string crossTransactionId=crossOutcome.Core!.Id;

        // 有历史边界时再次失败：必须仅截断未应用的尾项，保留此前已完成事务。
        var failRecord=env.Restore(session.Store.Read())!.Lifecycle.Find("p4")!.Record;
        var failAttempts=env.ComputeAttempts(new ReproductionParent("p4",failRecord),
            new ReproductionParent("p4",failRecord),BreedingTestEnv.SelfRule,1);
        var failOutcome=Planner(env,session.Store,policies).PlanStart(
            SelfStart("req-p4-fail",2,twoRevision,3,"p4"),HostBreedingBatchKind.Self,
            new[]{env.SourceItem(3,"p4",1,999,BreedingTestEnv.SeedlingItemId)},failAttempts,actual,
            env.Ids("p4-fail",1),StartTime,1,100,new HostGameplayPolicyEnvironment(1,600,"spring"));
        Assert.Equal(HostBreedingPlanStatus.Prepared,failOutcome.Status);
        string tailCheckpoint=session.Capture();
        var tailAdapter=new HostJointInventoryAdapter(actual,failOutcome.Inventory!,tailCheckpoint,journal,
            ()=>actual,plan=>{
                Assert.True(journal.RecordBreedingMoneyEvidence(plan.TransactionId,100,90));
                return PlayerSlotWriteStatus.Rejected;
            });
        var tailCoordinator=new JointInventoryTransaction(session.Store,tailAdapter,
            journal.ForNext(tailCheckpoint),env.Restore,_=>true);
        Assert.Equal(JointCommitStatus.Rejected,
            tailCoordinator.Begin(failOutcome.Core!,failOutcome.Inventory!));
        Assert.True(tailAdapter.WasRejectedCleanly(failOutcome.Core!.Id));
        Assert.Equal(crossTransactionId,journal.Read()!.Core.Id);
        Assert.True(journal.MatchesCheckpoint(session.Capture()));
        Assert.Equal(2,session.Store.Read().Revision);

        // 关闭重开工作台等价于重建规划器并继续领取；同一材料/绑定/虚拟槽均保持守恒。
        var emptySlots=Enumerable.Range(0,16)
            .Select(slot=>new HostBreedingEmptySlot(env.PlayerSlot(slot),slot)).ToArray();
        var reopenedPlanner=Planner(env,session.Store,policies);
        var claimOutcome=reopenedPlanner.PlanClaim(
            new HostBreedingRequest("req-claim",HostBreedingAction.ClaimBatch,2,twoRevision,Quantity:1,
                BatchId:selfBatch.BatchId),emptySlots,actual,env.Ids("claim",0),ClaimTime,currentDay:2);
        Assert.Equal(HostBreedingPlanStatus.Prepared,claimOutcome.Status);
        Assert.Equal(JointCommitStatus.Committed,
            CommitBreeding(session,journal,env,actual,claimOutcome,out actual));
        Assert.Equal(3,session.Store.Read().Revision);
        var (claimedState,claimedRevision)=ReadBreeding(env,session.Store.Read());
        Assert.Equal(HostBreedingPersistedStatus.Claimed,claimedState.Find(selfBatch.BatchId)!.Status);
        Assert.Equal(HostBreedingPersistedStatus.InProgress,claimedState.Batches.Single(
            batch=>batch.BatchId!=selfBatch.BatchId).Status);

        // 保存/重载：通过真实 Core 检查点重开后，材料绑定、数量与资格仍可用于下一次合法操作。
        string savedCheckpoint=session.Capture();
        var reloaded=SaveBoundCheckpoint.Open(initial,savedCheckpoint,env.Restore);
        Assert.Equal(3,reloaded.Store.Read().Revision);
        var reloadedState=env.Restore(reloaded.Store.Read())!;
        var claimedParentSlot=claimOutcome.Projected!.Slots.Single(slot=>
            slot.Address.ContainerId==BreedingTestEnv.PlayerContainer&&slot.MaterialId=="p1");
        var reloadedLookup=HostMaterialEntityLookupLogic.ResolveItem(binding,BreedingTestEnv.SeedlingItemId,1,
            BreedingTestEnv.SaveId,env.Core.Bindings,reloadedState.Lifecycle.Find);
        Assert.Equal(HostMaterialLookupStatus.Available,reloadedLookup.Status);
        var reloadedEligibility=new HostMaterialEligibilityEnvironment(env.Core.Query.GetCatalog(),
            env.Core.Query,env.Mappings,id=>reloadedState.Lifecycle.History(id),
            id=>reloadedState.Lifecycle.FindBatchOrigin(id),id=>reloaded.Store.Find(id));
        Assert.True(HostMaterialEligibilityLogic.Evaluate(HostMaterialUse.BreedingParent,
            BreedingTestEnv.SeedlingItemId,reloadedLookup,reloadedEligibility).Eligible);
        var nextPlanner=Planner(env,reloaded.Store,policies);
        var nextAttempts=env.ComputeAttempts(
            new ReproductionParent("p1",reloadedState.Lifecycle.Find("p1")!.Record),
            new ReproductionParent("p1",reloadedState.Lifecycle.Find("p1")!.Record),
            BreedingTestEnv.SelfRule,1);
        int nextSlot=int.Parse(claimedParentSlot.Address.SlotId,System.Globalization.CultureInfo.InvariantCulture);
        var afterReloadOutcome=nextPlanner.PlanStart(
            SelfStart("req-after-reload",3,claimedRevision,nextSlot,"p1"),HostBreedingBatchKind.Self,
            new[]{env.SourceItem(nextSlot,"p1",1,999,BreedingTestEnv.SeedlingItemId)},nextAttempts,
            claimOutcome.Projected!,env.Ids("after-reload",1),ClaimTime,2,100,
            new HostGameplayPolicyEnvironment(2,600,"spring"));
        Assert.Equal(HostBreedingPlanStatus.Prepared,afterReloadOutcome.Status);
    }

    private static JointCommitStatus CommitBreeding(SaveBoundCheckpoint session,HostJointRecoveryJournal journal,
        BreedingTestEnv env,GeneticInventorySnapshot baseline,HostBreedingPlanOutcome outcome,
        out GeneticInventorySnapshot actual)
    {
        Assert.Equal(HostBreedingPlanStatus.Prepared,outcome.Status);
        Assert.True(GeneticInventoryValidation.TryProject(baseline,outcome.Inventory!,out var projected)&&
            projected!=null);
        var next=projected!;
        string checkpoint=session.Capture();
        bool money=outcome.MoneyBefore!=outcome.MoneyAfter;
        var current=baseline;
        var adapter=new HostJointInventoryAdapter(baseline,outcome.Inventory!,checkpoint,journal,
            ()=>current,plan=>{
                if(money&&!journal.RecordBreedingMoneyEvidence(plan.TransactionId,
                    outcome.MoneyBefore,outcome.MoneyAfter))
                    return PlayerSlotWriteStatus.Rejected;
                current=next;
                return PlayerSlotWriteStatus.Applied;
            });
        var coordinator=new JointInventoryTransaction(session.Store,adapter,journal.ForNext(checkpoint),
            env.Restore,_=>true);
        var status=coordinator.Begin(outcome.Core!,outcome.Inventory!);
        actual=current;
        return status;
    }

    [Fact]
    public void NonBreedingRejectedApplyRemainsFailClosedAndKeepsPendingIntent()
    {
        var env=new BreedingTestEnv(seed:(core,save)=>{
            var record=save.Lineage.Found(BreedingTestEnv.Record(core),"node-nb","family-nb");
            save.Lifecycle.Track(record,"nb-a",1,BreedingTestEnv.Time,"create-nb-a");
            save.Lifecycle.Track(record,"nb-b",1,BreedingTestEnv.Time,"create-nb-b");
        });
        var session=SaveBoundCheckpoint.Open(env.Store.Read(),null,env.Restore);
        var baseline=new GeneticInventorySnapshot(HostBreeding.AdapterId,0,new[]{
            new GeneticInventorySlot(env.PlayerSlot(0),"nb-a",1),
            new GeneticInventorySlot(env.PlayerSlot(1),"nb-b",1)
        });
        var preparation=new BatchJointPreparation(session.Store,env.Restore,env.Core.Merge);
        var merge=preparation.Prepare("merge-nb","rules",0,baseline,env.PlayerSlot(0),env.PlayerSlot(1),
            "merged-nb",StartTime,null,999,MergePolicy.SameGenotype);
        Assert.NotNull(merge);
        string checkpoint=session.Capture();
        var journal=new HostJointRecoveryJournal(NewJournalPath(),BreedingTestEnv.SaveId);
        var adapter=new HostJointInventoryAdapter(baseline,merge!.Inventory,checkpoint,
            journal,()=>baseline,_=>PlayerSlotWriteStatus.Rejected);
        var coordinator=new JointInventoryTransaction(session.Store,adapter,journal.ForNext(checkpoint),
            env.Restore,_=>true);
        Assert.Equal(JointCommitStatus.RecoveryRequired,coordinator.Begin(merge.Core,merge.Inventory));
        Assert.False(adapter.WasRejectedCleanly(merge.Core.Id));
        Assert.Equal(InventoryApplyState.Unknown,adapter.GetApplyState(merge.Core.Id));
        Assert.NotNull(journal.Read());
        Assert.Equal(merge.Core.Id,journal.Read()!.Core.Id);
    }

    [Fact]
    public void ProductionWiringUsesCurrentBreedingSlotsAndSinglePlayerGatesOnly()
    {
        string service=ReadHostFile("HostBreedingService.cs");
        Assert.Contains("TryBuildSlots(current,beforeState,afterState",service,StringComparison.Ordinal);
        Assert.Contains("customFactory(context,outcome,afterSlots)",service,StringComparison.Ordinal);
        Assert.Contains("executor.TransactionGateBlocked",service,StringComparison.Ordinal);
        Assert.Contains("NumberStyles.AllowLeadingSign",service,StringComparison.Ordinal);
        Assert.DoesNotContain("TryBuildSlots(current,state,state",service,StringComparison.Ordinal);
        Assert.DoesNotContain("playerId>=0",service,StringComparison.Ordinal);
        Assert.DoesNotContain("HostRemote",service,StringComparison.Ordinal);
        Assert.DoesNotContain("CreateRemoteTransactionCoordinator",service,StringComparison.Ordinal);
        Assert.DoesNotContain("RealRemoteWritesEnabled",service,StringComparison.Ordinal);
        Assert.DoesNotContain("network",service,StringComparison.Ordinal);

        string planner=ReadHostFile("HostBreedingPlanner.cs");
        Assert.Contains("NumberStyles.AllowLeadingSign",planner,StringComparison.Ordinal);
        Assert.DoesNotContain("playerId>=0",planner,StringComparison.Ordinal);
        string alpha=ReadHostFile("HostAlphaRuntime.cs");
        Assert.DoesNotContain("localPlayerId<0",alpha,StringComparison.Ordinal);
        Assert.DoesNotContain("sessionPlayerId<0",alpha,StringComparison.Ordinal);
        string policies=ReadHostFile("HostGameplayPolicies.cs");
        Assert.DoesNotContain("PlayerId<0",policies,StringComparison.Ordinal);
        string engineeringPlanner=ReadHostFile("HostEngineeringPlanner.cs");
        Assert.DoesNotContain("env.PlayerId<0",engineeringPlanner,StringComparison.Ordinal);
        string engineeringService=ReadHostFile("HostEngineeringService.cs");
        Assert.DoesNotContain("id>=0",engineeringService,StringComparison.Ordinal);
        Assert.Contains("NumberStyles.AllowLeadingSign",engineeringService,StringComparison.Ordinal);

        string journal=ReadHostFile("HostJointRecoveryJournal.cs");
        Assert.Contains("TryCancelUnapplied",journal,StringComparison.Ordinal);
        string adapter=ReadHostFile("HostJointInventoryAdapter.cs");
        Assert.Contains("WasRejectedCleanly",adapter,StringComparison.Ordinal);
        Assert.Contains("CancelUnapplied(plan.TransactionId)",adapter,StringComparison.Ordinal);
        string coreJoint=File.ReadAllText(Path.Combine(RepoRoot(),"StardewGenetics.Core","Integration",
            "JointInventoryTransaction.cs"));
        Assert.Contains("WasRejectedCleanly",coreJoint,StringComparison.Ordinal);

        string baseBreeding=ReadBaseFile("BreedingRuntime.cs");
        Assert.Contains("pendingUiRefresh=true;",baseBreeding,StringComparison.Ordinal);
        Assert.Contains("if(!status.IsInitialized||!status.IsSaveSessionAvailable)",baseBreeding,
            StringComparison.Ordinal);
        Assert.Contains("if(!status.CanWrite)",baseBreeding,StringComparison.Ordinal);
    }
}
