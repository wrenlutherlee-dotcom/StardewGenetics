using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Inheritance;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Materials;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Host;
using Xunit;

namespace StardewGenetics.Production.Tests;

public sealed class B63CarrierBatchTests
{
    private sealed class MemoryJournal : IJointInventoryRecoveryStore
    {
        private JointInventoryIntent? intent;
        public JointInventoryIntent? Read()=>intent;
        public bool TryBegin(JointInventoryIntent value)
        {
            if(intent!=null)return false;
            intent=value;
            return true;
        }
        public void Complete(string id)
        {
            if(intent?.Core.Id!=id)throw new InvalidOperationException();
            intent=null;
        }
    }

    private sealed class SimCarrierInventory : IRecoverableGeneticInventoryAdapter
    {
        private readonly bool fail;
        private GeneticInventorySnapshot current;
        private string? appliedId;
        internal SimCarrierInventory(GeneticInventorySnapshot baseline,bool fail=false)
        {current=baseline;this.fail=fail;}
        public string Id=>current.AdapterId;
        public GeneticInventorySnapshot Read()=>current;
        public InventoryApplyState GetApplyState(string transactionId)=>
            appliedId==transactionId?InventoryApplyState.Applied:InventoryApplyState.NotApplied;
        public bool TryApply(GeneticInventoryPlan plan)
        {
            if(fail||plan==null||appliedId!=null||!GeneticInventoryValidation.TryProject(current,plan,out var next)||
                next==null)return false;
            current=next;
            appliedId=plan.TransactionId;
            return true;
        }
    }

    [Fact]
    public void CoreCarrierPartialAndFullMergeOverloadsConserveQuantityAndEnforceEquivalence()
    {
        var env=new B63GeneBankEnv(seed:(core,save)=>{
            B63GeneBankEnv.TrackCarrier(save,"c1",4,trace:"trace-m");
            B63GeneBankEnv.TrackCarrier(save,"c2",2,trace:"trace-m");
            B63GeneBankEnv.TrackCarrier(save,"bad",1,allele:"A",trace:"trace-m");
        });
        var state=env.Current();
        var partial=state.Lifecycle.MergeCarriers("c1","c2","c3",1,B63GeneBankEnv.Time,
            "m-0","m-1","m-2");
        Assert.NotNull(partial);
        Assert.Equal("c3",partial!.MaterialId);
        Assert.Equal(3,state.Lifecycle.FindCarrier("c1")!.Quantity);
        Assert.Equal("core.active",state.Lifecycle.FindCarrier("c1")!.State);
        Assert.Equal("core.consumed",state.Lifecycle.FindCarrier("c2")!.State);
        Assert.Equal(3,state.Lifecycle.FindCarrier("c3")!.Quantity);
        Assert.Equal("trace-m",state.Lifecycle.FindCarrier("c3")!.Carrier.Payload!.TraceId);
        var origins=state.Lifecycle.Export().BatchOrigins;
        Assert.Contains(origins,origin=>origin.MaterialId=="c3"&&origin.Kind==BatchOriginKind.Merge);
        Assert.Equal(3,origins.Single(origin=>origin.MaterialId=="c3").Sources.Sum(source=>source.Quantity));
        // 不兼容载荷/超量/状态不一致拒绝且不改变状态
        Assert.Null(state.Lifecycle.MergeCarriers("c1","bad","c4",1,B63GeneBankEnv.Time,"n-0","n-1","n-2"));
        Assert.Null(state.Lifecycle.MergeCarriers("c1","c3","c5",4,B63GeneBankEnv.Time,"o-0","o-1","o-2"));
        Assert.Null(state.Lifecycle.FindCarrier("c4"));
        Assert.Equal(3,state.Lifecycle.FindCarrier("c1")!.Quantity);
        // 全部合并（旧七参数重载）
        var full=state.Lifecycle.MergeCarriers("c1","c3","c6",B63GeneBankEnv.Time,"p-0","p-1","p-2");
        Assert.NotNull(full);
        Assert.Equal("core.consumed",state.Lifecycle.FindCarrier("c1")!.State);
        Assert.Equal("core.consumed",state.Lifecycle.FindCarrier("c3")!.State);
        Assert.Equal(6,state.Lifecycle.FindCarrier("c6")!.Quantity);
    }

    [Fact]
    public void BatchJointPreparationCarrierSplitAndPartialMergeProduceRecoverablePlans()
    {
        var env=new B63GeneBankEnv(seed:(core,save)=>{
            B63GeneBankEnv.TrackCarrier(save,"c-src",3,trace:"trace-split");
            B63GeneBankEnv.TrackCarrier(save,"m-a",3,trace:"trace-merge");
            B63GeneBankEnv.TrackCarrier(save,"m-b",2,trace:"trace-merge");
        });
        var snapshot=env.Snapshot(
            new GeneticInventorySlot(env.PlayerSlot(0),"c-src",3),
            new GeneticInventorySlot(env.PlayerSlot(1),"m-a",3),
            new GeneticInventorySlot(env.PlayerSlot(2),"m-b",2));
        var preparation=new BatchJointPreparation(env.Store,env.Restore,env.Core.Merge);
        var split=preparation.Prepare("tx-split-carrier",env.Core.EffectiveRuleFingerprint!,0,snapshot,
            env.PlayerSlot(0),env.PlayerSlot(3),"c-child",B63GeneBankEnv.Time,1,999);
        Assert.NotNull(split);
        Assert.True(HostJointRecoveryJournal.IsBatchInventoryOnly(split!));
        // 物理前置守卫必须识别载体绑定（Binding 为空但 InheritanceCarrierBinding 有效）
        var carrierTemplate=new HostGeneBankTemplate(B63GeneBankEnv.LoadedItem,0,null,null);
        var carrierObservations=new[]
        {
            new ObservedInventorySlot(env.PlayerSlot(0),null,3,PhysicalFingerprint:carrierTemplate.Fingerprint(),
                RequireSpeciesMapping:false)
            {
                InheritanceCarrierBinding=InheritanceCarrierBindingCodec.Encode(new(1,B63GeneBankEnv.SaveId,"c-src")),
                CarrierResourceId=B63GeneBankEnv.LoadedItem
            }
        };
        var guard=PhysicalInventoryGuard.ForPlan(snapshot,split!.Inventory,carrierObservations);
        Assert.NotNull(guard);
        Assert.True(guard!.Matches(snapshot.Revision,carrierObservations,
            new[]{env.PlayerSlot(0).ContainerId},snapshot.AdapterId));
        Assert.True(CoreSaveCodec.TryDecode(split!.Core.CandidateJson,out var splitSnapshot));
        var splitState=env.Restore(splitSnapshot!)!;
        Assert.Equal(2,splitState.Lifecycle.FindCarrier("c-src")!.Quantity);
        Assert.Equal("core.active",splitState.Lifecycle.FindCarrier("c-src")!.State);
        Assert.Equal(1,splitState.Lifecycle.FindCarrier("c-child")!.Quantity);
        Assert.Equal("trace-split",splitState.Lifecycle.FindCarrier("c-child")!.Carrier.Payload!.TraceId);
        var splitCommit=new CoreTransactions(env.Store,env.Restore).Commit(split.Core);
        Assert.Equal(TransactionStatus.Committed,splitCommit.Status);

        var snapshot2=env.Snapshot(
            new GeneticInventorySlot(env.PlayerSlot(1),"m-a",3),
            new GeneticInventorySlot(env.PlayerSlot(2),"m-b",2));
        var merge=preparation.Prepare("tx-merge-carrier",env.Core.EffectiveRuleFingerprint!,1,snapshot2,
            env.PlayerSlot(1),env.PlayerSlot(2),"m-merged",B63GeneBankEnv.Time,null,999,
            MergePolicy.SameGenotype,null,1);
        Assert.NotNull(merge);
        Assert.Equal("core.batch.merge",merge!.Core.Events!.Single().Type);
        Assert.True(HostJointRecoveryJournal.IsBatchInventoryOnly(merge));
        Assert.True(CoreSaveCodec.TryDecode(merge.Core.CandidateJson,out var mergeSnapshot));
        var mergeState=env.Restore(mergeSnapshot!)!;
        Assert.Equal(2,mergeState.Lifecycle.FindCarrier("m-a")!.Quantity);
        Assert.Equal("core.active",mergeState.Lifecycle.FindCarrier("m-a")!.State);
        Assert.Equal("core.consumed",mergeState.Lifecycle.FindCarrier("m-b")!.State);
        Assert.Equal(3,mergeState.Lifecycle.FindCarrier("m-merged")!.Quantity);
        Assert.Equal(5,mergeState.Lifecycle.FindCarrier("m-a")!.Quantity+
            mergeState.Lifecycle.FindCarrier("m-merged")!.Quantity);
        // 不兼容载荷合并被 Core 规则拒绝
        var env2=new B63GeneBankEnv(seed:(core,save)=>{
            B63GeneBankEnv.TrackCarrier(save,"x-a",2,allele:"a",trace:"trace-x");
            B63GeneBankEnv.TrackCarrier(save,"x-b",2,allele:"A",trace:"trace-x");
        });
        var snapshotBad=env2.Snapshot(
            new GeneticInventorySlot(env2.PlayerSlot(0),"x-a",2),
            new GeneticInventorySlot(env2.PlayerSlot(1),"x-b",2));
        var rejected=new BatchJointPreparation(env2.Store,env2.Restore,env2.Core.Merge).Prepare(
            "tx-merge-bad",env2.Core.EffectiveRuleFingerprint!,0,snapshotBad,
            env2.PlayerSlot(0),env2.PlayerSlot(1),"x-merged",B63GeneBankEnv.Time,null,999,
            MergePolicy.SameGenotype,null,1);
        Assert.Null(rejected);
        Assert.Equal(0,env2.Raw().Revision);
    }

    [Fact]
    public void CarrierBatchIntentJournalReloadAndJointFaultInjectionRecoveryConserveState()
    {
        var env=new B63GeneBankEnv(seed:(core,save)=>{
            B63GeneBankEnv.TrackCarrier(save,"m-a",3,trace:"trace-recovery");
            B63GeneBankEnv.TrackCarrier(save,"m-b",2,trace:"trace-recovery");
        });
        var baseline=env.Snapshot(
            new GeneticInventorySlot(env.PlayerSlot(0),"m-a",3),
            new GeneticInventorySlot(env.PlayerSlot(1),"m-b",2));
        var intent=new BatchJointPreparation(env.Store,env.Restore,env.Core.Merge).Prepare(
            "tx-recover-carrier",env.Core.EffectiveRuleFingerprint!,0,baseline,
            env.PlayerSlot(0),env.PlayerSlot(1),"m-merged",B63GeneBankEnv.Time,null,999,
            MergePolicy.SameGenotype,null,1);
        Assert.NotNull(intent);
        Assert.True(HostJointRecoveryJournal.IsBatchInventoryOnly(intent!));
        // 持久日志重载：意图保留且应用状态未知直到重新核对
        var directory=Path.Combine(Path.GetTempPath(),"sg-b63-batch-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string path=Path.Combine(directory,"journal.json");
            var persisted=new HostJointRecoveryJournal(path,B63GeneBankEnv.SaveId);
            Assert.True(persisted.TryBegin(intent!));
            persisted.MarkApplying(intent!.Core.Id);
            Assert.Equal(InventoryApplyState.Unknown,persisted.GetApplyState(intent.Core.Id));
            var reloaded=new HostJointRecoveryJournal(path,B63GeneBankEnv.SaveId);
            Assert.Equal(InventoryApplyState.Unknown,reloaded.GetApplyState(intent.Core.Id));
            Assert.NotNull(reloaded.Read());
        }
        finally
        {
            try{Directory.Delete(directory,true);}catch(IOException){}
            catch(UnauthorizedAccessException){}
        }
        // 应用失败：不提交 Core、不丢意图、可重试恢复并仅提交一次
        var journal=new MemoryJournal();
        var failing=new SimCarrierInventory(baseline,fail:true);
        var first=new JointInventoryTransaction(env.Store,failing,journal,env.Restore);
        Assert.Equal(JointCommitStatus.RecoveryRequired,first.Begin(intent.Core,intent.Inventory));
        Assert.Null(env.Store.Find(intent.Core.Id));
        Assert.Equal(0,env.Store.Read().Revision);
        Assert.NotNull(journal.Read());
        var working=new SimCarrierInventory(baseline);
        var retry=new JointInventoryTransaction(env.Store,working,journal,env.Restore);
        Assert.Equal(JointCommitStatus.Committed,retry.Recover());
        Assert.Null(journal.Read());
        Assert.Equal(1,env.Store.Read().Revision);
        Assert.Equal(InventoryApplyState.Applied,working.GetApplyState(intent.Core.Id));
        var state=env.Current();
        Assert.Equal(2,state.Lifecycle.FindCarrier("m-a")!.Quantity);
        Assert.Equal("core.consumed",state.Lifecycle.FindCarrier("m-b")!.State);
        Assert.Equal(3,state.Lifecycle.FindCarrier("m-merged")!.Quantity);
        // 完成后的重复恢复按持久回执幂等，不重复应用或复制数量
        Assert.Equal(JointCommitStatus.Rejected,retry.Recover());
        Assert.Equal(1,env.Store.Read().Revision);
    }

    [Fact]
    public void CarrierBatchEdgeCasesRejectInvalidShapesStackOverflowAndConcurrentDuplicate()
    {
        var env=new B63GeneBankEnv(seed:(core,save)=>{
            B63GeneBankEnv.TrackCarrier(save,"edge-a",3,trace:"trace-edge");
            B63GeneBankEnv.TrackCarrier(save,"edge-b",2,trace:"trace-edge");
            B63GeneBankEnv.TrackCarrier(save,"edge-other",2,allele:"A",trace:"trace-edge");
        });
        var snapshot=env.Snapshot(
            new GeneticInventorySlot(env.PlayerSlot(0),"edge-a",3),
            new GeneticInventorySlot(env.PlayerSlot(1),"edge-b",2),
            new GeneticInventorySlot(env.PlayerSlot(2),"edge-other",2));
        var prep=new BatchJointPreparation(env.Store,env.Restore,env.Core.Merge);
        // 同槽冲突、拆分到占用槽、数量非法、堆叠上限超限全部拒绝且不改变状态
        Assert.Null(prep.Prepare("edge-same-slot",env.Core.EffectiveRuleFingerprint!,0,snapshot,
            env.PlayerSlot(0),env.PlayerSlot(0),"edge-out",B63GeneBankEnv.Time,1,999));
        Assert.Null(prep.Prepare("edge-split-occupied",env.Core.EffectiveRuleFingerprint!,0,snapshot,
            env.PlayerSlot(0),env.PlayerSlot(1),"edge-out",B63GeneBankEnv.Time,1,999));
        Assert.Null(prep.Prepare("edge-split-zero",env.Core.EffectiveRuleFingerprint!,0,snapshot,
            env.PlayerSlot(0),env.PlayerSlot(3),"edge-out",B63GeneBankEnv.Time,0,999));
        Assert.Null(prep.Prepare("edge-split-all",env.Core.EffectiveRuleFingerprint!,0,snapshot,
            env.PlayerSlot(0),env.PlayerSlot(3),"edge-out",B63GeneBankEnv.Time,3,999));
        Assert.Null(prep.Prepare("edge-merge-overflow",env.Core.EffectiveRuleFingerprint!,0,snapshot,
            env.PlayerSlot(0),env.PlayerSlot(1),"edge-out",B63GeneBankEnv.Time,null,4,
            MergePolicy.SameGenotype,null,3));
        // 整叠移动不改变 Core 身份/数量/修订：仅库存地址迁移
        var moved=env.Snapshot(
            new GeneticInventorySlot(env.PlayerSlot(1),"edge-b",2),
            new GeneticInventorySlot(env.PlayerSlot(2),"edge-other",2),
            new GeneticInventorySlot(env.PlayerSlot(3),"edge-a",3));
        Assert.True(GeneticInventoryValidation.Valid(moved));
        Assert.True(GeneticInventoryValidation.MatchesLifecycle(moved,env.Current().Lifecycle));
        Assert.Equal(0,env.Raw().Revision);
        // 并发候选：同一修订的两个拆分计划只有一个能提交，另一个冲突且不双倍生成
        var snapshot2=env.Snapshot(
            new GeneticInventorySlot(env.PlayerSlot(0),"edge-a",3),
            new GeneticInventorySlot(env.PlayerSlot(1),"edge-b",2));
        var first=prep.Prepare("edge-concurrent-a",env.Core.EffectiveRuleFingerprint!,0,snapshot2,
            env.PlayerSlot(0),env.PlayerSlot(3),"edge-child-a",B63GeneBankEnv.Time,1,999);
        var second=prep.Prepare("edge-concurrent-b",env.Core.EffectiveRuleFingerprint!,0,snapshot2,
            env.PlayerSlot(0),env.PlayerSlot(3),"edge-child-b",B63GeneBankEnv.Time,1,999);
        Assert.NotNull(first);Assert.NotNull(second);
        var transactions=new CoreTransactions(env.Store,env.Restore);
        Assert.Equal(TransactionStatus.Committed,transactions.Commit(first!.Core).Status);
        Assert.Equal(TransactionStatus.Conflict,transactions.Commit(second!.Core).Status);
        var state=env.Current();
        Assert.Equal(2,state.Lifecycle.FindCarrier("edge-a")!.Quantity);
        Assert.Equal(1,state.Lifecycle.FindCarrier("edge-child-a")!.Quantity);
        Assert.Null(state.Lifecycle.FindCarrier("edge-child-b"));
        Assert.Equal(1,env.Raw().Revision);
        // 相同已准备交易重放提交返回 Reused，不重复拆分或推进修订
        Assert.Equal(TransactionStatus.Reused,transactions.Commit(first.Core).Status);
        Assert.Equal(TransactionStatus.Conflict,transactions.Commit(second.Core).Status);
        Assert.Equal(1,env.Raw().Revision);
        Assert.Equal(2,env.Current().Lifecycle.FindCarrier("edge-a")!.Quantity);
    }

    [Fact]
    public void CarrierTransferBoundaryAllowsOnlyHostPlayerAndOrdinaryChest()
    {
        const string playerContainer="player:42";
        var playerSlot=new InventoryAddress("stardew.inventory",playerContainer,"5");
        var cursor=new InventoryAddress("stardew.inventory",playerContainer,"cursor");
        var chest=HostInventoryAddressEvidence.ChestSlot("Farm",12,7,0);
        var bigChest=HostInventoryAddressEvidence.ChestSlot("FarmHouse",3,4,10);
        var miniShipping=HostInventoryAddressEvidence.ChestSlot("Farm",12,7,0,true);
        var stockShipping=HostInventoryAddressEvidence.StockSlot("shipping","42",0);
        var shopStock=HostInventoryAddressEvidence.StockSlot("shop-today","SeedShop",0);
        var machine=HostInventoryAddressEvidence.MachineSlot("Farm",2,3);
        var geneBank=HostGeneBankAddress.Create("bank-record");
        var otherPlayer=new InventoryAddress("stardew.inventory","player:7","0");
        var sameSpiritChild=new InventoryAddress("stardew.inventory",playerContainer,"5");
        Assert.True(HostCarrierTransferRules.ValidateTransfer(playerSlot,playerSlot with{SlotId="6"},
            playerContainer,true,false));
        Assert.True(HostCarrierTransferRules.ValidateTransfer(playerSlot,cursor,playerContainer,true,false));
        Assert.True(HostCarrierTransferRules.ValidateTransfer(playerSlot,chest,playerContainer,true,false));
        Assert.True(HostCarrierTransferRules.ValidateTransfer(chest,playerSlot,playerContainer,false,true));
        Assert.True(HostCarrierTransferRules.ValidateTransfer(bigChest,cursor,playerContainer,true,true));
        Assert.True(HostCarrierTransferRules.IsOrdinaryChestAddress(chest));
        Assert.False(HostCarrierTransferRules.IsOrdinaryChestAddress(miniShipping));
        Assert.False(HostCarrierTransferRules.IsOrdinaryChestAddress(stockShipping));
        Assert.False(HostCarrierTransferRules.ValidateTransfer(playerSlot,miniShipping,playerContainer,true,false));
        Assert.False(HostCarrierTransferRules.ValidateTransfer(miniShipping,playerSlot,playerContainer,false,true));
        Assert.False(HostCarrierTransferRules.ValidateTransfer(playerSlot,stockShipping,playerContainer,true,false));
        Assert.False(HostCarrierTransferRules.ValidateTransfer(playerSlot,shopStock,playerContainer,true,false));
        Assert.False(HostCarrierTransferRules.ValidateTransfer(playerSlot,machine,playerContainer,true,false));
        Assert.False(HostCarrierTransferRules.ValidateTransfer(playerSlot,geneBank,playerContainer,true,false));
        Assert.False(HostCarrierTransferRules.ValidateTransfer(playerSlot,otherPlayer,playerContainer,true,false));
        Assert.True(HostCarrierTransferRules.ValidateTransfer(playerSlot,otherPlayer,playerContainer,
            sourceCarrier:false,targetCarrier:false));
        Assert.False(HostCarrierTransferRules.IsAllowedAddress(sameSpiritChild,"player:43"));
    }
}
