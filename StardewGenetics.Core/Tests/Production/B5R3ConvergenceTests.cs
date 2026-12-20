using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Host;
using Xunit;

namespace StardewGenetics.Production.Tests;

public sealed class B5R3ConvergenceTests
{
    private const string Owner="Demo.R2";

    private static HostGameplayPolicyScope Scope(HostGameplayOperationKind operation)=>new(operation);

    private static (HostGameplayPolicyRegistry Registry,IGeneticsHostPolicyRegistry Scoped) NewRegistry()
    {
        var registry=new HostGameplayPolicyRegistry();
        return (registry,registry.ForOwner(Owner));
    }

    private static HostGameplayPolicyContext NurseryContext(int quantity=1,long playerId=42,long day=1)=>
        new(playerId,"save-b5r3",HostGameplayOperationKind.Nursery,quantity,"species.crop","mat-harvest",
            "(O)101",null,day,1200,"spring",null,quantity,quantity,"(O)Seedling");

    private static HostGameplayPolicyContext ClonalContext(int baseOutput=1,long playerId=42)=>
        new(playerId,"save-b5r3",HostGameplayOperationKind.ClonalProduction,1,"species.crop","mat-harvest",
            "(O)101","(BC)25",4,1200,"spring",null,1,baseOutput,"(O)102");

    private static string ExpectedCombinationKey(HostGameplayOperationKind operation,HostGameplayPolicyKind kind,
        string baseDescriptor,int baseVersion,int baseValue,
        params (string Id,int Version,long Units)[] policies)
    {
        var builder=new StringBuilder();
        builder.Append("stardew-genetics-gameplay-policy-v1|op=").Append((int)operation)
            .Append("|kind=").Append((int)kind)
            .Append("|base=").Append(baseDescriptor)
            .Append("|version=").Append(baseVersion.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .Append("|value=").Append(baseValue.ToString(System.Globalization.CultureInfo.InvariantCulture));
        foreach(var item in policies.OrderBy(entry=>entry.Id,StringComparer.Ordinal))
            builder.Append("|p=").Append(item.Id).Append(':')
                .Append(item.Version.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append(':')
                .Append(item.Units.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString())));
    }

    private static HostGameplayPolicyEngine NurseryEngine(bool withPropagation,Action<string>? log=null)
    {
        var (registry,scoped)=NewRegistry();
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,scoped.RegisterBaseRule(
            new HostGameplayBaseRuleDefinition(Owner+".rule.nursery.fee",HostGameplayPolicyKind.GoldFee,
                Scope(HostGameplayOperationKind.Nursery),20,"nursery fee")));
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,scoped.RegisterBaseRule(
            new HostGameplayBaseRuleDefinition(Owner+".rule.nursery.material",
                HostGameplayPolicyKind.MaterialConsumption,Scope(HostGameplayOperationKind.Nursery),1,
                "nursery material")));
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,scoped.RegisterBaseRule(
            new HostGameplayBaseRuleDefinition(Owner+".rule.nursery.output",
                HostGameplayPolicyKind.OutputQuantity,Scope(HostGameplayOperationKind.Nursery),1,
                "nursery output")));
        if(withPropagation)
            Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,
                scoped.RegisterMaterialConsumptionPolicy(new HostGameplayPolicyDefinition(
                        Owner+".policy.nursery.resource",HostGameplayPolicyKind.MaterialConsumption,
                        Scope(HostGameplayOperationKind.Nursery),"resource -20%",1),
                    _=>new HostGameplayPolicyAdjustment(0.8m)));
        return registry.TryFreeze(log)!;
    }

    [Fact]
    public void RemainderLifecycleClassifiesActiveRecoverableFrozenAndNeverAutoEvicts()
    {
        bool active=true;
        decimal multiplier=1.25m;
        var (registry,scoped)=NewRegistry();
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,scoped.RegisterOutputQuantityPolicy(
            new HostGameplayPolicyDefinition(Owner+".policy.output",HostGameplayPolicyKind.OutputQuantity,
                Scope(HostGameplayOperationKind.ClonalProduction),"output",1),
            _=>active?new HostGameplayPolicyAdjustment(multiplier):new HostGameplayPolicyAdjustment(1m,false)));
        var engine=registry.TryFreeze()!;

        var first=engine.Evaluate(ClonalContext(),0,false,HostGameplayRemainderState.Empty);
        Assert.True(first.Success,first.ErrorCode);
        var state1=first.NextRemainders!;
        Assert.Equal(250_000_000_000L,Assert.Single(state1.Entries).Units);
        string state1Encoded=HostGameplayRemainderCodec.Encode(state1);

        // 职业暂失：活跃组合冻结保留，不参与计算也不被清理。
        active=false;
        var frozen=engine.Evaluate(ClonalContext(),0,false,state1);
        Assert.True(frozen.Success);
        Assert.False(frozen.RemainderChanged);
        Assert.Equal(state1Encoded,HostGameplayRemainderCodec.Encode(frozen.NextRemainders!));
        active=true;
        var resumed=engine.Evaluate(ClonalContext(),0,false,frozen.NextRemainders);
        Assert.Equal(1,resumed.OutputQuantity);
        Assert.Equal(500_000_000_000L,Assert.Single(resumed.NextRemainders!.Entries).Units);

        // 配置倍率改变：生成新组合键，旧组合余额冻结保留；恢复原倍率时旧余额仍可续用。
        multiplier=1.2m;
        var changed=engine.Evaluate(ClonalContext(),0,false,resumed.NextRemainders);
        Assert.Equal(2,changed.NextRemainders!.Entries.Count);
        Assert.Contains(changed.NextRemainders.Entries,entry=>entry.Units==500_000_000_000L);
        Assert.Contains(changed.NextRemainders.Entries,entry=>entry.Units==200_000_000_000L);
        multiplier=1.25m;
        var restored=engine.Evaluate(ClonalContext(),0,false,changed.NextRemainders);
        Assert.Equal(1,restored.OutputQuantity);
        Assert.Equal(2,restored.NextRemainders!.Entries.Count);
        Assert.Contains(restored.NextRemainders.Entries,entry=>entry.Units==750_000_000_000L);
        Assert.Contains(restored.NextRemainders.Entries,entry=>entry.Units==200_000_000_000L);

        // 策略版本升级：新版本组合键不继承旧余额，但旧版本余额继续冻结保留而非判定永久失效。
        var (v2Registry,v2Scoped)=NewRegistry();
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,v2Scoped.RegisterOutputQuantityPolicy(
            new HostGameplayPolicyDefinition(Owner+".policy.output",HostGameplayPolicyKind.OutputQuantity,
                Scope(HostGameplayOperationKind.ClonalProduction),"output",2),
            _=>new HostGameplayPolicyAdjustment(1.25m)));
        var upgraded=v2Registry.TryFreeze()!.Evaluate(ClonalContext(),0,false,restored.NextRemainders);
        Assert.Equal(1,upgraded.OutputQuantity);
        Assert.Equal(3,upgraded.NextRemainders!.Entries.Count);
        Assert.Contains(upgraded.NextRemainders.Entries,entry=>entry.Units==750_000_000_000L);
        Assert.Contains(upgraded.NextRemainders.Entries,entry=>entry.Units==200_000_000_000L);
        Assert.Contains(upgraded.NextRemainders.Entries,entry=>entry.Units==250_000_000_000L);
        Assert.Equal(state1Encoded,HostGameplayRemainderCodec.Encode(state1)); // 输入状态不被改动
    }

    [Fact]
    public void UnmatchedEnginePreservesFrozenRemainderWithoutTreatingItAsPermanent()
    {
        var nurseryEngine=NurseryEngine(withPropagation:false);
        var frozenEntry=new HostGameplayRemainderEntry(42,HostGameplayOperationKind.Nursery,
            HostGameplayPolicyKind.MaterialConsumption,"species:species.crop|resource:(O)101",
            new string('A',64),800_000_000_000L);
        var state=new HostGameplayRemainderState(new[]{frozenEntry});
        string before=HostGameplayRemainderCodec.Encode(state);
        var evaluation=nurseryEngine.Evaluate(NurseryContext(),0,true,state);
        Assert.True(evaluation.Success,evaluation.ErrorCode);
        Assert.Equal(1,evaluation.MaterialConsumption); // 基础 1:1 不触碰旧策略组合
        Assert.Equal(before,HostGameplayRemainderCodec.Encode(evaluation.NextRemainders!));
        Assert.Equal(800_000_000_000L,Assert.Single(evaluation.NextRemainders!.Entries).Units);
    }

    [Fact]
    public void FrozenBaseKeyNonzeroRemainderIsPreservedWhenNoPolicyIsActive()
    {
        const string baseResource="species:species.crop|resource:(O)101";
        string nurseryKey=ExpectedCombinationKey(HostGameplayOperationKind.Nursery,
            HostGameplayPolicyKind.MaterialConsumption,Owner+".rule.nursery.material",1,1);
        var nurseryEntry=new HostGameplayRemainderEntry(42,HostGameplayOperationKind.Nursery,
            HostGameplayPolicyKind.MaterialConsumption,baseResource,nurseryKey,800_000_000_000L);
        var nurseryState=new HostGameplayRemainderState(new[]{nurseryEntry});
        string nurseryBefore=HostGameplayRemainderCodec.Encode(nurseryState);
        var nurseryEvaluation=NurseryEngine(withPropagation:false)
            .Evaluate(NurseryContext(),0,true,nurseryState);
        Assert.True(nurseryEvaluation.Success,nurseryEvaluation.ErrorCode);
        Assert.Equal(1,nurseryEvaluation.MaterialConsumption);
        Assert.False(nurseryEvaluation.RemainderChanged);
        Assert.Equal(nurseryBefore,HostGameplayRemainderCodec.Encode(nurseryEvaluation.NextRemainders!));

        const string outputResource="species:species.crop|output:(O)102";
        string clonalKey=ExpectedCombinationKey(HostGameplayOperationKind.ClonalProduction,
            HostGameplayPolicyKind.OutputQuantity,"host.inherent",1,0);
        var clonalEntry=new HostGameplayRemainderEntry(42,HostGameplayOperationKind.ClonalProduction,
            HostGameplayPolicyKind.OutputQuantity,outputResource,clonalKey,250_000_000_000L);
        var clonalState=new HostGameplayRemainderState(new[]{clonalEntry});
        string clonalBefore=HostGameplayRemainderCodec.Encode(clonalState);
        var clonalEvaluation=new HostGameplayPolicyRegistry().TryFreeze()!
            .Evaluate(ClonalContext(),0,false,clonalState);
        Assert.True(clonalEvaluation.Success,clonalEvaluation.ErrorCode);
        Assert.Equal(1,clonalEvaluation.OutputQuantity);
        Assert.False(clonalEvaluation.RemainderChanged);
        Assert.Equal(clonalBefore,HostGameplayRemainderCodec.Encode(clonalEvaluation.NextRemainders!));
    }

    [Fact]
    public void ZeroRemainderCleanupIsNotPersistedWhenNurseryPlanIsRejected()
    {
        var engine=NurseryEngine(withPropagation:true);
        const string resource="species:"+BreedingTestEnv.SpeciesId+"|resource:(O)101";
        string combination=ExpectedCombinationKey(HostGameplayOperationKind.Nursery,
            HostGameplayPolicyKind.MaterialConsumption,Owner+".rule.nursery.material",1,1,
            (Owner+".policy.nursery.resource",1,8000));
        var remainderEntry=new HostGameplayRemainderEntry(42,HostGameplayOperationKind.Nursery,
            HostGameplayPolicyKind.MaterialConsumption,resource,combination,200_000_000_000L);
        var env=new BreedingTestEnv(seed:(core,save)=>{
            var found=save.Lineage.Found(BreedingTestEnv.Record(core),"node-r2-zero","family-r2-zero");
            save.Lifecycle.Track(found,"harvest-1",1,BreedingTestEnv.Time,"create-r2-zero");
            Assert.True(HostGameplayRemainderCodec.TryWriteExtension(save,
                new HostGameplayRemainderState(new[]{remainderEntry}),0));
        });
        var planner=new HostBreedingPlanner(env.Store,env.Restore,env.Core.Bindings,env.Mappings,
            env.Core.EffectiveRuleFingerprint!,BreedingTestEnv.SaveId,BreedingTestEnv.PlayerContainer,engine);
        var inventory=env.Snapshot(HostBreedingState.Empty,
            new GeneticInventorySlot(env.PlayerSlot(0),"harvest-1",1));
        var source=env.SourceItem(0,"harvest-1",1,999,BreedingTestEnv.HarvestItemId,harvestEligible:true);
        string beforeCore=HostGameplayRemainderCodec.Encode(env.Current().Extensions
            .Read(HostGameplayRemainderCodec.OwnerId,HostGameplayRemainderCodec.ExtensionKey) is { } extension
                ? DecodeRemainders(extension.Payload) : HostGameplayRemainderState.Empty);
        var evaluation=engine.Evaluate(new HostGameplayPolicyContext(42,BreedingTestEnv.SaveId,
            HostGameplayOperationKind.Nursery,1,BreedingTestEnv.SpeciesId,"harvest-1",BreedingTestEnv.HarvestItemId,
            null,10,0,null,null,1,1,BreedingTestEnv.SeedlingItemId),0,false,
            DecodeRemainders(env.Current().Extensions.Read(HostGameplayRemainderCodec.OwnerId,
                HostGameplayRemainderCodec.ExtensionKey)!.Payload));
        Assert.True(evaluation.Success,evaluation.ErrorCode);
        Assert.Equal(1,evaluation.MaterialConsumption);
        Assert.Empty(evaluation.NextRemainders!.Entries); // 本次评估的 0.2+0.8=1.0 会使余数归零

        var request=new HostBreedingRequest("r2-zero-reject",HostBreedingAction.Nursery,0,0,
            SourceSlot:0,Quantity:1,ExpectedSourceQuantity:1,ExpectedMaterialId:"harvest-1",
            FeePerItem:20,DurationDays:1,TransplantReductionDays:1);
        var rejected=planner.PlanNursery(request,source,Array.Empty<HostBreedingEmptySlot>(),
            inventory,env.Ids("r2-zero-reject",1),BreedingTestEnv.Time,0);
        Assert.Equal("host.breeding.insufficient_money",rejected.ErrorCode);
        Assert.Equal(0,env.Store.Read().Revision);
        var stored=env.Current();
        Assert.True(HostGameplayRemainderCodec.TryReadExtension(stored,out var remainders,
            out int revision,out _));
        Assert.Equal(1,revision);
        var kept=Assert.Single(remainders.Entries);
        Assert.Equal(200_000_000_000L,kept.Units);
        Assert.Equal(beforeCore,HostGameplayRemainderCodec.Encode(remainders));

        static HostGameplayRemainderState DecodeRemainders(string payload)
        {
            Assert.True(HostGameplayRemainderCodec.TryDecode(payload,out var decoded,out _));
            return decoded!;
        }
    }

    [Fact]
    public void CapacityBlockageDiagnosesFrozenEntriesWithoutSilentCleanupAndZeroStillCleans()
    {
        var logs=new List<string>();
        var engine=NurseryEngine(withPropagation:true,logs.Add);
        var context=NurseryContext();
        const string resource="species:species.crop|resource:(O)101";
        var entries=new List<HostGameplayRemainderEntry>();
        for(int i=0;i<3;i++)
            entries.Add(new HostGameplayRemainderEntry(42,HostGameplayOperationKind.Nursery,
                HostGameplayPolicyKind.MaterialConsumption,resource,new string((char)('A'+i),64),
                100_000_000_000L));
        for(int i=3;i<HostGameplayRemainderCodec.MaximumEntries;i++)
            entries.Add(new HostGameplayRemainderEntry(1000+i,HostGameplayOperationKind.Nursery,
                HostGameplayPolicyKind.MaterialConsumption,
                "species:other"+i.ToString(System.Globalization.CultureInfo.InvariantCulture)+
                "|resource:(O)101",i.ToString("X64"),100_000_000_000L));
        var full=new HostGameplayRemainderState(entries);
        Assert.Equal(HostGameplayRemainderCodec.MaximumEntries,full.Count);
        Assert.True(HostGameplayRemainderCodec.TryValidate(full,out _));
        string before=HostGameplayRemainderCodec.Encode(full);

        var blocked=engine.Evaluate(context,0,true,full);
        Assert.False(blocked.Success);
        Assert.Equal(HostGameplayPolicyErrors.RemainderCapacity,blocked.ErrorCode);
        Assert.Equal(before,HostGameplayRemainderCodec.Encode(full)); // 不静默清理/不逐出
        var diagnostic=Assert.Single(logs);
        Assert.Contains(HostGameplayPolicyErrors.RemainderCapacity,diagnostic,StringComparison.Ordinal);
        Assert.Contains("capacity 256/256",diagnostic,StringComparison.Ordinal);
        Assert.Contains("sameResourceFrozen=3",diagnostic,StringComparison.Ordinal);
        Assert.Contains("retained nonzero entries=256",diagnostic,StringComparison.Ordinal);
        Assert.Contains("not evicted",diagnostic,StringComparison.Ordinal);
        Assert.Contains("automatic cleanup is disabled",diagnostic,StringComparison.Ordinal);
        Assert.Contains("explicitly authorized maintenance operation",diagnostic,StringComparison.Ordinal);

        // 同组合余数归零时仍按既有语义删除条目并腾出容量，不触发容量拒绝。
        var seed=engine.Evaluate(context,0,true,HostGameplayRemainderState.Empty);
        Assert.True(seed.Success,seed.ErrorCode);
        var key=Assert.Single(seed.NextRemainders!.Entries).CombinationKey;
        var zeroEntries=new List<HostGameplayRemainderEntry>();
        for(int i=0;i<HostGameplayRemainderCodec.MaximumEntries-1;i++)
            zeroEntries.Add(new HostGameplayRemainderEntry(2000+i,HostGameplayOperationKind.Nursery,
                HostGameplayPolicyKind.MaterialConsumption,"species:zero"+i+"|resource:(O)101",
                i.ToString("X64"),100_000_000_000L));
        zeroEntries.Add(new HostGameplayRemainderEntry(42,HostGameplayOperationKind.Nursery,
            HostGameplayPolicyKind.MaterialConsumption,resource,key,200_000_000_000L));
        var fullZero=new HostGameplayRemainderState(zeroEntries);
        Assert.Equal(HostGameplayRemainderCodec.MaximumEntries,fullZero.Count);
        Assert.True(HostGameplayRemainderCodec.TryValidate(fullZero,out _));
        var freed=engine.Evaluate(context,0,true,fullZero);
        Assert.True(freed.Success,freed.ErrorCode);
        Assert.Equal(1,freed.MaterialConsumption); // 0.2 + 0.8 = 1.0 -> 余数归零
        Assert.True(freed.RemainderChanged);
        Assert.Equal(HostGameplayRemainderCodec.MaximumEntries-1,freed.NextRemainders!.Count);
        Assert.DoesNotContain(freed.NextRemainders.Entries,entry=>entry.CombinationKey==key);
    }

    [Fact]
    public void OldSaveWithoutRemainderExtensionReadsEmptyAndRoundTrips()
    {
        var core=new StardewGenetics.Core.Runtime.GeneticsCore();
        var save=core.CreateSave("save-b5r3");
        Assert.True(core.TryRestoreSave("save-b5r3",save.Export(0),out var restored)&&restored!=null);
        var baseState=restored??throw new InvalidOperationException("Save restore failed.");
        Assert.True(HostGameplayRemainderCodec.TryReadExtension(baseState,out var empty,out int revision,
            out var error));
        Assert.Null(error);
        Assert.Equal(0,revision);
        Assert.Empty(empty.Entries);
        var state=new HostGameplayRemainderState(new[]
        {
            new HostGameplayRemainderEntry(42,HostGameplayOperationKind.Nursery,
                HostGameplayPolicyKind.MaterialConsumption,"species:species.crop|resource:(O)101",
                new string('A',64),800_000_000_000L)
        });
        Assert.True(HostGameplayRemainderCodec.TryWriteExtension(baseState,state,0));
        Assert.True(core.TryRestoreSave("save-b5r3",baseState.Export(1),out var written)&&written!=null);
        var writtenState=written??throw new InvalidOperationException("Save restore failed.");
        Assert.True(HostGameplayRemainderCodec.TryReadExtension(writtenState,out var readBack,
            out int readRevision,out error));
        Assert.Null(error);
        Assert.Equal(1,readRevision);
        Assert.Equal(HostGameplayRemainderCodec.Encode(state),HostGameplayRemainderCodec.Encode(readBack));
        Assert.False(HostGameplayRemainderCodec.TryWriteExtension(writtenState,state,0));
    }

    [Fact]
    public void PreviewAndRejectedPlansDoNotMutateRemaindersIncludingFrozenEntries()
    {
        var engine=NurseryEngine(withPropagation:true);
        var env=new BreedingTestEnv(seed:(core,save)=>{
            var found=save.Lineage.Found(BreedingTestEnv.Record(core),"node-r2","family-r2");
            save.Lifecycle.Track(found,"harvest-1",2,BreedingTestEnv.Time,"create-r2");
        });
        var planner=new HostBreedingPlanner(env.Store,env.Restore,env.Core.Bindings,env.Mappings,
            env.Core.EffectiveRuleFingerprint!,BreedingTestEnv.SaveId,BreedingTestEnv.PlayerContainer,engine);
        var inventory=env.Snapshot(HostBreedingState.Empty,
            new GeneticInventorySlot(env.PlayerSlot(0),"harvest-1",2));
        var source=env.SourceItem(0,"harvest-1",2,999,BreedingTestEnv.HarvestItemId,harvestEligible:true);
        var first=planner.PlanNursery(new HostBreedingRequest("r2-preview-first",
                HostBreedingAction.Nursery,0,0,SourceSlot:0,Quantity:2,ExpectedSourceQuantity:2,
                ExpectedMaterialId:"harvest-1",FeePerItem:20,DurationDays:1,TransplantReductionDays:1),
            source,new[]{new HostBreedingEmptySlot(env.PlayerSlot(1),1),
                new HostBreedingEmptySlot(env.PlayerSlot(2),2)},inventory,env.Ids("r2-preview-first",2),
            BreedingTestEnv.Time,100);
        Assert.True(first.Status==HostBreedingPlanStatus.Prepared,first.ErrorCode);
        env.Commit(first);
        var afterFirst=env.Current();
        Assert.True(HostGameplayRemainderCodec.TryReadExtension(afterFirst,out var remainders,
            out int remainderRevision,out _));
        string before=HostGameplayRemainderCodec.Encode(remainders);
        Assert.Equal(1,remainderRevision);
        long coreRevision=env.Store.Read().Revision;

        var inventory2=env.Snapshot(env.Breeding(),
            new GeneticInventorySlot(env.PlayerSlot(0),"harvest-1",1));
        var source2=env.SourceItem(0,"harvest-1",1,999,BreedingTestEnv.HarvestItemId,harvestEligible:true);
        var stale=planner.PlanNursery(new HostBreedingRequest("r2-preview-stale",
                HostBreedingAction.Nursery,coreRevision,1,SourceSlot:0,Quantity:1,ExpectedSourceQuantity:1,
                ExpectedMaterialId:"harvest-1",FeePerItem:20,DurationDays:1,TransplantReductionDays:1)
            {ExpectedGoldCost=999},source2,new[]{new HostBreedingEmptySlot(env.PlayerSlot(1),1)},
            inventory2,env.Ids("r2-preview-stale",1),BreedingTestEnv.Time,1000);
        Assert.Equal("host.breeding.preview_changed",stale.ErrorCode);
        var forged=planner.PlanNursery(new HostBreedingRequest("r2-preview-forged",
                HostBreedingAction.Nursery,coreRevision,1,SourceSlot:0,Quantity:1,ExpectedSourceQuantity:1,
                ExpectedMaterialId:"harvest-1",FeePerItem:1,DurationDays:1,TransplantReductionDays:1),
            source2,new[]{new HostBreedingEmptySlot(env.PlayerSlot(1),1)},inventory2,
            env.Ids("r2-preview-forged",1),BreedingTestEnv.Time,1000);
        Assert.Equal(HostGameplayPolicyErrors.FeeMismatch,forged.ErrorCode);
        Assert.Equal(coreRevision,env.Store.Read().Revision);
        Assert.True(HostGameplayRemainderCodec.TryReadExtension(env.Current(),out var unchanged,
            out int unchangedRevision,out _));
        Assert.Equal(1,unchangedRevision);
        Assert.Equal(before,HostGameplayRemainderCodec.Encode(unchanged));

        // 直接预览/引擎计算无副作用：输入余数状态不可变且不被写入。
        var preview=NurseryEngine(withPropagation:true).Evaluate(
            NurseryContext(quantity:1,day:2),0,false,remainders);
        Assert.True(preview.Success,preview.ErrorCode);
        Assert.Equal(before,HostGameplayRemainderCodec.Encode(remainders));
    }

    [Fact]
    public void NurseryResourceRemainderSequentialConsumptionNeverExceedsRealSource()
    {
        var engine=NurseryEngine(withPropagation:true);
        var env=new BreedingTestEnv(seed:(core,save)=>{
            var found=save.Lineage.Found(BreedingTestEnv.Record(core),"node-r2-seq","family-r2-seq");
            save.Lifecycle.Track(found,"harvest-1",4,BreedingTestEnv.Time,"create-r2-seq");
        });
        var planner=new HostBreedingPlanner(env.Store,env.Restore,env.Core.Bindings,env.Mappings,
            env.Core.EffectiveRuleFingerprint!,BreedingTestEnv.SaveId,BreedingTestEnv.PlayerContainer,engine);
        int totalConsumed=0;
        var outputs=new List<string>();
        for(int step=0;step<5;step++)
        {
            var current=env.Current();
            var sourceState=current.Lifecycle.Find("harvest-1")!;
            Assert.Equal("core.active",sourceState.State);
            int beforeQuantity=sourceState.Quantity;
            var inventory=env.Snapshot(env.Breeding(),
                new GeneticInventorySlot(env.PlayerSlot(0),"harvest-1",beforeQuantity));
            var source=env.SourceItem(0,"harvest-1",beforeQuantity,999,BreedingTestEnv.HarvestItemId,
                harvestEligible:true);
            string prefix="r2-seq-"+step.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var request=new HostBreedingRequest(prefix,HostBreedingAction.Nursery,
                env.Store.Read().Revision,step,SourceSlot:0,Quantity:1,ExpectedSourceQuantity:beforeQuantity,
                ExpectedMaterialId:"harvest-1",FeePerItem:20,DurationDays:1,TransplantReductionDays:1);
            var outcome=planner.PlanNursery(request,source,
                new[]{new HostBreedingEmptySlot(env.PlayerSlot(1),1)},inventory,env.Ids(prefix,1),
                BreedingTestEnv.Time,1000);
            Assert.True(outcome.Status==HostBreedingPlanStatus.Prepared,outcome.ErrorCode);
            Assert.Equal(1,outcome.CreatedCount);
            env.Commit(outcome);
            outputs.Add(Assert.Single(outcome.OutputMaterialIds));
            var after=env.Current();
            var afterSource=after.Lifecycle.Find("harvest-1")!;
            int afterQuantity=afterSource.State=="core.active"?afterSource.Quantity:0;
            int consumed=beforeQuantity-afterQuantity;
            Assert.InRange(consumed,0,beforeQuantity);
            totalConsumed+=consumed;
            if(step==0)
            {
                Assert.Equal(0,consumed); // 单次零消耗保留真实来源
                Assert.Equal("core.active",afterSource.State);
                Assert.True(HostGameplayRemainderCodec.TryReadExtension(after,out var zeroRemainder,
                    out _,out _));
                Assert.Equal(800_000_000_000L,Assert.Single(zeroRemainder.Entries).Units);
            }
        }
        Assert.Equal(4,totalConsumed);
        Assert.Equal(5,outputs.Count);
        Assert.Equal(5,outputs.Distinct(StringComparer.Ordinal).Count());
        var final=env.Current();
        Assert.Equal("core.consumed",final.Lifecycle.Find("harvest-1")!.State);
        Assert.All(outputs,id=>Assert.Equal(1,final.Lifecycle.Find(id)!.Quantity));
        Assert.True(HostGameplayRemainderCodec.TryReadExtension(final,out var finalRemainders,out _,out _));
        Assert.Empty(finalRemainders.Entries);

        // 零消耗计划同样要求真实可培育来源；不满足来源资格时拒绝且不产生副作用。
        var invalidEnv=new BreedingTestEnv(seed:(core,save)=>{
            var found=save.Lineage.Found(BreedingTestEnv.Record(core),"node-r2-invalid","family-r2-invalid");
            save.Lifecycle.Track(found,"harvest-1",1,BreedingTestEnv.Time,"create-r2-invalid");
        });
        var invalidPlanner=new HostBreedingPlanner(invalidEnv.Store,invalidEnv.Restore,invalidEnv.Core.Bindings,
            invalidEnv.Mappings,invalidEnv.Core.EffectiveRuleFingerprint!,BreedingTestEnv.SaveId,
            BreedingTestEnv.PlayerContainer,engine);
        var invalidInventory=invalidEnv.Snapshot(HostBreedingState.Empty,
            new GeneticInventorySlot(invalidEnv.PlayerSlot(0),"harvest-1",1));
        var invalidSource=invalidEnv.SourceItem(0,"harvest-1",1,999,BreedingTestEnv.HarvestItemId,
            harvestEligible:false);
        var rejected=invalidPlanner.PlanNursery(new HostBreedingRequest("r2-invalid-source",
                HostBreedingAction.Nursery,0,0,SourceSlot:0,Quantity:1,ExpectedSourceQuantity:1,
                ExpectedMaterialId:"harvest-1",FeePerItem:20,DurationDays:1,TransplantReductionDays:1),
            invalidSource,new[]{new HostBreedingEmptySlot(invalidEnv.PlayerSlot(1),1)},invalidInventory,
            invalidEnv.Ids("r2-invalid-source",1),BreedingTestEnv.Time,100);
        Assert.Equal("host.breeding.unsupported_item",rejected.ErrorCode);
        Assert.Equal(0,invalidEnv.Store.Read().Revision);
    }
}
