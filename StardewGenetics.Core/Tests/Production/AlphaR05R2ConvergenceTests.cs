using System.Globalization;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Lineage;
using StardewGenetics.Core.Materials;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Host;
using Xunit;

namespace StardewGenetics.Production.Tests;

/// <summary>
/// Alpha R05-R2 专项回归：人工育种产物收敛为子代种子与分批领取、实验植株种质库存取、
/// 等价实验植株全链堆叠/家系保留及终结批次后台记录。
/// </summary>
public sealed class AlphaR05R2ConvergenceTests
{
    private static readonly GeneticTime StartTime=new("game:b4",10);
    private static readonly GeneticTime ClaimTime=new("game:b4",30);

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

    private static string ReadHost(params string[] parts)=>
        File.ReadAllText(Path.Combine(new[]{RepoRoot(),"StardewGenetics.Host"}.Concat(parts).ToArray()))
            .Replace("\r\n","\n");

    private static string ReadBase(params string[] parts)=>
        File.ReadAllText(Path.Combine(new[]{RepoRoot(),"StardewGenetics.Base"}.Concat(parts).ToArray()))
            .Replace("\r\n","\n");

    private static BreedingTestEnv TwoParentEnv()=>new(seed:(core,save)=>{
        foreach(string id in new[]{"p1","p2"})
        {
            var found=save.Lineage.Found(BreedingTestEnv.Record(core),"node-"+id,"family-"+id);
            save.Lifecycle.Track(found,id,1,BreedingTestEnv.Time,"create-"+id);
        }
    });

    private static HostBreedingRequest StartRequest(string requestId,HostBreedingAction action,long coreRevision,
        int breedingRevision,int firstSlot,int secondSlot,string firstMaterial,string? secondMaterial,
        int quantity)=>
        new(requestId,action,coreRevision,breedingRevision,SourceSlot:firstSlot,SecondSlot:secondSlot,
            Quantity:quantity,ExpectedSourceQuantity:1,ExpectedSecondQuantity:secondSlot>=0?1:0,
            ExpectedMaterialId:firstMaterial,ExpectedSecondMaterialId:secondMaterial,
            FeePerItem:0,DurationDays:1,TransplantReductionDays:1,
            RuleId:action==HostBreedingAction.StartSelfBatch?BreedingTestEnv.SelfRule:BreedingTestEnv.CrossRule);

    private static HostBreedingRequest ClaimRequest(string requestId,long coreRevision,int breedingRevision,
        string batchId)=>
        new(requestId,HostBreedingAction.ClaimBatch,coreRevision,breedingRevision,Quantity:1,BatchId:batchId);

    [Fact]
    public void SelfAndCrossBreedingDeliverOnlyOffspringSeedsAndPartialClaimsStayRetryable()
    {
        // 自交：先部分领取 1 颗子代种子，再因空槽不足拒绝，最后补齐空槽领取剩余种子并返还亲本。
        var env=TwoParentEnv();
        var record=env.Current().Lifecycle.Find("p1")!.Record;
        var first=new ReproductionParent("p1",record);
        var attempts=env.ComputeAttempts(first,first,BreedingTestEnv.SelfRule,2);
        var baseline=env.Snapshot(HostBreedingState.Empty,new GeneticInventorySlot(env.PlayerSlot(0),"p1",1));
        var ids=env.Ids("self-r2",attempts.Length);
        var start=env.Planner().PlanStart(StartRequest("start-self",HostBreedingAction.StartSelfBatch,0,0,0,-1,"p1",null,2),
            HostBreedingBatchKind.Self,new[]{env.SourceItem(0,"p1",1,999,BreedingTestEnv.SeedlingItemId)},
            attempts,baseline,ids,StartTime,currentDay:1);
        Assert.Equal(HostBreedingPlanStatus.Prepared,start.Status);
        Assert.True(HostBreedingIntentValidation.IsBreedingInventoryOnly(new JointInventoryIntent(start.Core!,start.Inventory!)));
        env.Commit(start);
        var batch=env.Breeding().Find(ids.BatchId)!;
        Assert.Equal(HostBreedingPersistedStatus.InProgress,batch.Status);
        Assert.Equal(2,batch.Outputs.Count);
        Assert.All(batch.Outputs,output=>Assert.False(output.Claimed));
        var parentFamily=record.Lineage!.FamilyId;
        foreach(var output in batch.Outputs)
        {
            var child=env.Current().Lifecycle.Find(output.MaterialId)!.Record;
            Assert.Equal(BreedingTestEnv.SpeciesId,child.Material.Identity.SpeciesId);
            Assert.Equal(1,child.Lineage!.Generation);
            Assert.Equal(parentFamily,child.Lineage.FamilyId);
            Assert.Equal(new[]{"p1","p1"},child.Annotations.Origin!.ParentRecordIds);
            Assert.Equal(BreedingTestEnv.SeedItemId,output.Template.QualifiedItemId);
        }
        Assert.Equal(2,HostBreedingObservation.Build(BreedingTestEnv.SaveId,env.Breeding(),env.Mappings,env.Core.Bindings).Count);
        // 成功育种开始时即消耗投入亲本：仅保留遗传历史/家系记录，不再作为虚拟槽或返还物品存在。
        Assert.Equal("core.consumed",env.Current().Lifecycle.Find("p1")!.State);
        Assert.Equal(1,env.Current().Lifecycle.Find("p1")!.Quantity);
        Assert.Equal(parentFamily,env.Current().Lifecycle.Find("p1")!.Record.Lineage!.FamilyId);
        Assert.True(batch.ParentsConsumed);

        long revision=env.Store.Read().Revision;
        int breedingRevision=ReadBreedingRevision(env);
        var claimInventory=env.Snapshot(env.Breeding());
        var partialSlots=new[]{new HostBreedingEmptySlot(env.PlayerSlot(0),0)};
        var partial=env.Planner().PlanClaim(ClaimRequest("claim-partial",revision,breedingRevision,batch.BatchId),
            partialSlots,claimInventory,env.Ids("claim-partial",0),ClaimTime,currentDay:2);
        Assert.Equal(HostBreedingPlanStatus.Prepared,partial.Status);
        Assert.Equal(1,partial.CreatedCount);
        Assert.Equal(1,partial.OutputCount);
        Assert.Equal(new[]{batch.Outputs[0].MaterialId},partial.OutputMaterialIds);
        Assert.DoesNotContain("p1",partial.OutputMaterialIds);
        env.Commit(partial);
        var afterPartial=env.Breeding().Find(batch.BatchId)!;
        Assert.Equal(HostBreedingPersistedStatus.InProgress,afterPartial.Status);
        Assert.True(afterPartial.Outputs[0].Claimed);
        Assert.False(afterPartial.Outputs[1].Claimed);
        Assert.True(afterPartial.ParentsConsumed);
        Assert.Equal(1,HostBreedingObservation.Build(BreedingTestEnv.SaveId,env.Breeding(),env.Mappings,env.Core.Bindings).Count);

        long partialRevision=env.Store.Read().Revision;
        int partialBreedingRevision=ReadBreedingRevision(env);
        var noSpace=env.Planner().PlanClaim(ClaimRequest("claim-nospace",partialRevision,partialBreedingRevision,batch.BatchId),
            Array.Empty<HostBreedingEmptySlot>(),env.Snapshot(env.Breeding()),
            env.Ids("claim-nospace",0),ClaimTime,currentDay:2);
        Assert.Equal(HostBreedingPlanStatus.Rejected,noSpace.Status);
        Assert.Equal("host.breeding.no_space",noSpace.ErrorCode);
        Assert.Equal(partialRevision,env.Store.Read().Revision);
        Assert.False(env.Breeding().Find(batch.BatchId)!.Outputs[1].Claimed);

        var completeSlots=new[]{
            new HostBreedingEmptySlot(env.PlayerSlot(1),1)
        };
        var complete=env.Planner().PlanClaim(ClaimRequest("claim-complete",partialRevision,partialBreedingRevision,batch.BatchId),
            completeSlots,env.Snapshot(env.Breeding()),env.Ids("claim-complete",0),ClaimTime,currentDay:2);
        Assert.Equal(HostBreedingPlanStatus.Prepared,complete.Status);
        Assert.Equal(1,complete.CreatedCount);
        Assert.Equal(new[]{batch.Outputs[1].MaterialId},complete.OutputMaterialIds);
        Assert.Contains(complete.Projected!.Slots,slot=>slot.Address==env.PlayerSlot(1)&&slot.MaterialId==batch.Outputs[1].MaterialId);
        Assert.DoesNotContain(complete.Projected.Slots,slot=>slot.MaterialId=="p1");
        Assert.DoesNotContain(complete.Projected.Slots,slot=>HostBreedingAddress.IsCanonical(slot.Address));
        env.Commit(complete);
        var claimed=env.Breeding().Find(batch.BatchId)!;
        Assert.Equal(HostBreedingPersistedStatus.Claimed,claimed.Status);
        Assert.All(claimed.Outputs,output=>Assert.True(output.Claimed));
        var finalState=env.Current();
        Assert.Equal("core.consumed",finalState.Lifecycle.Find("p1")!.State);
        Assert.Equal(1,finalState.Lifecycle.Find("p1")!.Quantity);
        foreach(var output in claimed.Outputs)
            Assert.Equal("core.active",finalState.Lifecycle.Find(output.MaterialId)!.State);

        long finalRevision=env.Store.Read().Revision;
        int finalBreedingRevision=ReadBreedingRevision(env);
        var repeat=env.Planner().PlanClaim(ClaimRequest("claim-repeat",finalRevision,finalBreedingRevision,batch.BatchId),
            new[]{new HostBreedingEmptySlot(env.PlayerSlot(3),3)},env.Snapshot(HostBreedingState.Empty),
            env.Ids("claim-repeat",0),ClaimTime,currentDay:2);
        Assert.Equal("host.breeding.already_claimed",repeat.ErrorCode);

        // 保存/重载编码保留后台终结批次与已领取标记，不变量通过。
        string encoded=HostBreedingStateCodec.Encode(env.Breeding());
        Assert.True(HostBreedingStateCodec.TryDecode(encoded,out var decoded,out var decodeError),decodeError);
        Assert.NotNull(decoded);
        Assert.Equal(HostBreedingPersistedStatus.Claimed,decoded!.Find(batch.BatchId)!.Status);
        Assert.All(decoded.Find(batch.BatchId)!.Outputs,output=>Assert.True(output.Claimed));
        Assert.True(HostBreedingInvariant.Validate(decoded,env.Restore(env.Store.Read())!,env.Mappings,out var invariantError),
            invariantError);

        // 杂交：产物仅子代种子；领取完毕后两名亲本同事务返还且不计入 OutputMaterialIds。
        var crossEnv=TwoParentEnv();
        var crossSources=new[]{
            crossEnv.SourceItem(0,"p1",1,999,BreedingTestEnv.SeedlingItemId),
            crossEnv.SourceItem(1,"p2",1,999,BreedingTestEnv.SeedlingItemId)
        };
        var crossInventory=crossEnv.Snapshot(HostBreedingState.Empty,
            new GeneticInventorySlot(crossEnv.PlayerSlot(0),"p1",1),
            new GeneticInventorySlot(crossEnv.PlayerSlot(1),"p2",1));
        var p1Record=crossEnv.Current().Lifecycle.Find("p1")!.Record;
        var p2Record=crossEnv.Current().Lifecycle.Find("p2")!.Record;
        var crossAttempts=crossEnv.ComputeAttempts(new ReproductionParent("p1",p1Record),
            new ReproductionParent("p2",p2Record),BreedingTestEnv.CrossRule,1);
        var crossIds=crossEnv.Ids("cross-r2",1);
        var crossStart=crossEnv.Planner().PlanStart(
            StartRequest("start-cross",HostBreedingAction.StartCrossBatch,0,0,0,1,"p1","p2",1),
            HostBreedingBatchKind.Cross,crossSources,crossAttempts,crossInventory,crossIds,StartTime,currentDay:1);
        Assert.Equal(HostBreedingPlanStatus.Prepared,crossStart.Status);
        crossEnv.Commit(crossStart);
        var crossBatch=crossEnv.Breeding().Find(crossIds.BatchId)!;
        Assert.Equal(1,crossBatch.Outputs.Count);
        var crossChild=crossEnv.Current().Lifecycle.Find(crossBatch.Outputs[0].MaterialId)!.Record;
        Assert.Equal(1,crossChild.Lineage!.Generation);
        Assert.Equal(crossIds.OutputFamilyIds[0],crossChild.Lineage.FamilyId);
        Assert.Equal(new[]{"p1","p2"},crossChild.Annotations.Origin!.ParentRecordIds);
        Assert.Equal(1,HostBreedingObservation.Build(BreedingTestEnv.SaveId,crossEnv.Breeding(),crossEnv.Mappings,crossEnv.Core.Bindings).Count);
        Assert.Equal("core.consumed",crossEnv.Current().Lifecycle.Find("p1")!.State);
        Assert.Equal("core.consumed",crossEnv.Current().Lifecycle.Find("p2")!.State);

        long crossRevision=crossEnv.Store.Read().Revision;
        int crossBreedingRevision=ReadBreedingRevision(crossEnv);
        var tooSmall= crossEnv.Planner().PlanClaim(ClaimRequest("claim-cross-small",crossRevision,crossBreedingRevision,crossBatch.BatchId),
            Array.Empty<HostBreedingEmptySlot>(),
            crossEnv.Snapshot(crossEnv.Breeding()),crossEnv.Ids("claim-cross-small",0),ClaimTime,currentDay:2);
        Assert.Equal("host.breeding.no_space",tooSmall.ErrorCode);
        var crossComplete=crossEnv.Planner().PlanClaim(ClaimRequest("claim-cross",crossRevision,crossBreedingRevision,crossBatch.BatchId),
            new[]{
                new HostBreedingEmptySlot(crossEnv.PlayerSlot(2),2)
            },crossEnv.Snapshot(crossEnv.Breeding()),crossEnv.Ids("claim-cross",0),ClaimTime,currentDay:2);
        Assert.Equal(HostBreedingPlanStatus.Prepared,crossComplete.Status);
        Assert.Equal(1,crossComplete.CreatedCount);
        Assert.Equal(new[]{crossBatch.Outputs[0].MaterialId},crossComplete.OutputMaterialIds);
        Assert.Contains(crossComplete.Projected!.Slots,slot=>slot.Address==crossEnv.PlayerSlot(2)&&slot.MaterialId==crossBatch.Outputs[0].MaterialId);
        Assert.DoesNotContain(crossComplete.Projected.Slots,slot=>slot.MaterialId=="p1");
        Assert.DoesNotContain(crossComplete.Projected.Slots,slot=>slot.MaterialId=="p2");
        Assert.DoesNotContain(crossComplete.Projected.Slots,slot=>HostBreedingAddress.IsCanonical(slot.Address));
        crossEnv.Commit(crossComplete);
        Assert.Equal(HostBreedingPersistedStatus.Claimed,crossEnv.Breeding().Find(crossBatch.BatchId)!.Status);
        Assert.Equal("core.consumed",crossEnv.Current().Lifecycle.Find("p1")!.State);
        Assert.Equal("core.consumed",crossEnv.Current().Lifecycle.Find("p2")!.State);
        Assert.Equal(1,crossEnv.Current().Lifecycle.Find("p1")!.Quantity);
        Assert.Equal(1,crossEnv.Current().Lifecycle.Find("p2")!.Quantity);
        Assert.NotNull(crossEnv.Current().Lifecycle.Find("p2")!.Record.Lineage);
    }

    private static (HostBreedingState State,int Revision) ReadBreeding(BreedingTestEnv env)
    {
        Assert.True(HostBreedingStateCodec.TryReadExtension(env.Current(),out var state,out int revision,out var error),error);
        Assert.NotNull(state);
        return (state!,revision);
    }

    private static int ReadBreedingRevision(BreedingTestEnv env)=>ReadBreeding(env).Revision;

    private static string Binding(string materialId)=>
        MaterialBindingCodec.Encode(new MaterialBinding(1,BreedingTestEnv.SaveId,materialId));

    private static (HostGeneBankPlanOutcome Outcome,HostGeneBankIds Ids) PlanSeedlingDeposit(BreedingTestEnv env,
        string materialId,int sourceSlot,string prefix,int quantity=1)
    {
        var template=new HostGeneBankTemplate(BreedingTestEnv.SeedlingItemId,0,null,new[]{
            new KeyValuePair<string,string>(HostBreeding.TransplantDaysKey,"1")
        });
        var slot=new GeneticInventorySlot(env.PlayerSlot(sourceSlot),materialId,quantity);
        var current=env.Current();
        Assert.True(HostGeneBankStateCodec.TryReadExtension(current,out var bank,out int bankRevision,out var error),error);
        Assert.NotNull(bank);
        var slots=new List<GeneticInventorySlot>{slot};
        foreach(var record in bank!.Records)
            slots.Add(new GeneticInventorySlot(HostGeneBankAddress.Create(record.RecordId),record.MaterialId,record.Quantity));
        var inventory=new GeneticInventorySnapshot(HostGeneBank.AdapterId,0,slots
            .OrderBy(item=>item.Address.ContainerId,StringComparer.Ordinal)
            .ThenBy(item=>item.Address.SlotId,StringComparer.Ordinal).ToArray());
        Assert.True(GeneticInventoryValidation.Valid(inventory));
        var source=new HostGeneBankSourceSlot(slot.Address,sourceSlot,materialId,quantity,template,999,
            template.Fingerprint(),Binding(materialId));
        var request=new HostGeneBankRequest(prefix+"-req",HostGeneBankAction.DepositInventory,
            env.Store.Read().Revision,bankRevision,SourceSlot:sourceSlot,Quantity:quantity,
            ExpectedMaterialId:materialId,ExpectedQuantity:quantity);
        var ids=new HostGeneBankIds(prefix+"-tx",prefix+"-op",prefix+"-e0",prefix+"-e1",prefix+"-e2",
            prefix+"-e3",prefix+"-e4",prefix+"-new","family-shared");
        var planner=new HostGeneBankPlanner(env.Store,env.Restore,env.Core.Bindings,env.Core.Merge,
            env.Core.EffectiveRuleFingerprint!,BreedingTestEnv.SaveId,BreedingTestEnv.PlayerContainer,_=>999,
            env.Core.InheritanceDefinitions);
        return (planner.PlanDeposit(request,source,inventory,ids,ClaimTime),ids);
    }

    [Fact]
    public void SeedlingDepositsWithdrawsRepeatedlyAndSurvivesReloadInGeneBank()
    {
        var env=new BreedingTestEnv(seed:(core,save)=>{
            var found=save.Lineage.Found(BreedingTestEnv.Record(core),"node-seedling","family-seedling");
            save.Lifecycle.Track(found,"seedling-1",1,BreedingTestEnv.Time,"create-seedling");
        });
        // 官方实验植株仅有显式 seedling 角色，不存在 item 角色映射。
        Assert.Null(env.Core.Bindings.Find("stardew",BreedingTestEnv.SeedlingItemId,HostGeneBank.ItemRole));
        Assert.NotNull(HostGeneBank.FindItemMapping(env.Core.Bindings,BreedingTestEnv.SeedlingItemId));
        var template=new HostGeneBankTemplate(BreedingTestEnv.SeedlingItemId,0,null,new[]{
            new KeyValuePair<string,string>(HostBreeding.TransplantDaysKey,"1")
        });
        var lookup=HostMaterialEntityLookupLogic.ResolveItem(Binding("seedling-1"),BreedingTestEnv.SeedlingItemId,1,
            BreedingTestEnv.SaveId,env.Core.Bindings,env.Current().Lifecycle.Find);
        var eligibility=new HostMaterialEligibilityEnvironment(env.Core.Query.GetCatalog(),env.Core.Query,
            env.Mappings,id=>env.Current().Lifecycle.History(id),
            id=>env.Current().Lifecycle.FindBatchOrigin(id),id=>env.Store.Find(id));
        var bankEligibility=HostMaterialEligibilityLogic.Evaluate(HostMaterialUse.GeneBankDeposit,
            BreedingTestEnv.SeedlingItemId,lookup,eligibility);
        Assert.True(bankEligibility.Relevant);
        Assert.True(bankEligibility.Eligible);
        Assert.Equal(HostBreeding.SeedlingRole,bankEligibility.OperationRole);

        var (deposit,depositIds)=PlanSeedlingDeposit(env,"seedling-1",0,"dep1");
        Assert.Equal(HostGeneBankPlanStatus.Prepared,deposit.Status);
        Assert.NotNull(deposit.Core);
        Assert.Equal(TransactionStatus.Committed,
            new CoreTransactions(env.Store,env.Restore).Commit(deposit.Core!).Status);
        var storedState=env.Current();
        Assert.Equal("core.stored",storedState.Lifecycle.Find("seedling-1")!.State);
        Assert.True(HostGeneBankStateCodec.TryReadExtension(storedState,out var bank,out _,out var bankError),bankError);
        var record=Assert.Single(bank!.Records);
        Assert.Equal(template,record.Template);
        Assert.Equal(BreedingTestEnv.SeedlingItemId,record.Template.QualifiedItemId);
        Assert.True(HostGeneBankInvariant.Validate(bank,storedState,env.Core.Bindings,out var invariantError,
            env.Core.InheritanceDefinitions),invariantError);
        var bankSlot=Assert.Single(HostGeneBankObservation.Build(BreedingTestEnv.SaveId,bank,env.Core.Bindings));
        Assert.Equal(BreedingTestEnv.SpeciesId,bankSlot.SpeciesId);
        Assert.True(bankSlot.RequireSpeciesMapping);

        // 取出到空背包槽：模板/ModData/绑定保持，材料回 core.active，数量守恒。
        int bankRevision=ReadBankRevision(env);
        var bankVirtual=HostGeneBankObservation.Build(BreedingTestEnv.SaveId,bank,env.Core.Bindings)
            .Select(observed=>new GeneticInventorySlot(observed.Address,record.MaterialId,observed.Quantity));
        var withdrawInventory=new GeneticInventorySnapshot(HostGeneBank.AdapterId,0,Array.AsReadOnly(bankVirtual.ToArray()));
        var targetSlot=new HostGeneBankTargetSlot(env.PlayerSlot(2),2,true,null,0,null,0,null,null);
        var withdrawRequest=new HostGeneBankRequest("withdraw-1",HostGeneBankAction.WithdrawToInventory,
            env.Store.Read().Revision,bankRevision,RecordId:record.RecordId,TargetSlot:2,Quantity:1,
            ExpectedQuantity:1);
        var withdrawIds=new HostGeneBankIds("withdraw-1-tx","withdraw-1-op","withdraw-1-e0","withdraw-1-e1",
            "withdraw-1-e2","withdraw-1-e3","withdraw-1-e4","withdraw-1-new","family-shared");
        var withdrawPlanner=new HostGeneBankPlanner(env.Store,env.Restore,env.Core.Bindings,env.Core.Merge,
            env.Core.EffectiveRuleFingerprint!,BreedingTestEnv.SaveId,BreedingTestEnv.PlayerContainer,_=>999,
            env.Core.InheritanceDefinitions);
        var withdraw=withdrawPlanner.PlanWithdraw(withdrawRequest,new[]{targetSlot},withdrawInventory,
            withdrawIds,ClaimTime);
        Assert.Equal(HostGeneBankPlanStatus.Prepared,withdraw.Status);
        Assert.NotNull(withdraw.Core);
        Assert.Equal(TransactionStatus.Committed,
            new CoreTransactions(env.Store,env.Restore).Commit(withdraw.Core!).Status);
        var withdrawnState=env.Current();
        Assert.Equal("core.active",withdrawnState.Lifecycle.Find("seedling-1")!.State);
        Assert.Equal(1,withdrawnState.Lifecycle.Find("seedling-1")!.Quantity);
        Assert.True(HostGeneBankStateCodec.TryReadExtension(withdrawnState,out var emptyBank,out _,out _));
        Assert.Empty(emptyBank!.Records);
        Assert.Contains(withdraw.Projected!.Slots,slot=>slot.Address==env.PlayerSlot(2)&&slot.MaterialId=="seedling-1");
        Assert.Equal(template,withdraw.OutputTemplate);
        Assert.True(MaterialBindingCodec.Resolve(Binding("seedling-1"),BreedingTestEnv.SaveId,1,
            withdrawnState.Lifecycle.Find,BreedingTestEnv.SpeciesId,GeneticMaterialKind.Individual).Status==
            MaterialBindingStatus.Resolved);

        // 重复存入/取出并模拟保存重载后仍可继续存取且遗传身份不变。
        var (redeposit,redepositIds)=PlanSeedlingDeposit(env,"seedling-1",2,"dep2");
        Assert.True(redeposit.Status==HostGeneBankPlanStatus.Prepared,redeposit.ErrorCode);
        Assert.Equal(TransactionStatus.Committed,
            new CoreTransactions(env.Store,env.Restore).Commit(redeposit.Core!).Status);
        var reloaded=env.Restore(env.Store.Read());
        Assert.NotNull(reloaded);
        Assert.True(HostGeneBankStateCodec.TryReadExtension(reloaded!,out var reloadedBank,out _,out var reloadError),reloadError);
        Assert.Equal(template,Assert.Single(reloadedBank!.Records).Template);
        Assert.True(HostGeneBankInvariant.Validate(reloadedBank,reloaded!,env.Core.Bindings,out var reloadInvariant,
            env.Core.InheritanceDefinitions),reloadInvariant);
        Assert.Equal("seedling-1",reloadedBank.Records.Single().MaterialId);
        Assert.Equal("core.stored",reloaded!.Lifecycle.Find("seedling-1")!.State);
        Assert.Equal(1,reloaded.Lifecycle.Find("seedling-1")!.Quantity);

        // 堆叠实验植株材料（数量 2）整叠存入并整叠取回：模板/数量/绑定守恒。
        var stackEnv=new BreedingTestEnv(seed:(core,save)=>{
            var found=save.Lineage.Found(BreedingTestEnv.Record(core),"node-stack","family-stack");
            save.Lifecycle.Track(found,"seedling-stack",2,BreedingTestEnv.Time,"create-stack");
        });
        var (stackDeposit,_)=PlanSeedlingDeposit(stackEnv,"seedling-stack",0,"dep-stack",2);
        Assert.Equal(HostGeneBankPlanStatus.Prepared,stackDeposit.Status);
        Assert.Equal(TransactionStatus.Committed,
            new CoreTransactions(stackEnv.Store,stackEnv.Restore).Commit(stackDeposit.Core!).Status);
        Assert.True(HostGeneBankStateCodec.TryReadExtension(stackEnv.Current(),out var stackBank,out _,out var stackError),
            stackError);
        var stackRecord=Assert.Single(stackBank!.Records);
        Assert.Equal(2,stackRecord.Quantity);
        Assert.Equal(2,stackEnv.Current().Lifecycle.Find("seedling-stack")!.Quantity);
        Assert.True(HostGeneBankInvariant.Validate(stackBank,stackEnv.Current(),stackEnv.Core.Bindings,
            out var stackInvariant,stackEnv.Core.InheritanceDefinitions),stackInvariant);
        var stackWithdrawInventory=new GeneticInventorySnapshot(HostGeneBank.AdapterId,0,
            HostGeneBankObservation.Build(BreedingTestEnv.SaveId,stackBank,stackEnv.Core.Bindings)
                .Select(observed=>new GeneticInventorySlot(observed.Address,stackRecord.MaterialId,observed.Quantity))
                .ToArray());
        var stackTarget=new HostGeneBankTargetSlot(stackEnv.PlayerSlot(1),1,true,null,0,null,0,null,null);
        var stackPlanner=new HostGeneBankPlanner(stackEnv.Store,stackEnv.Restore,stackEnv.Core.Bindings,
            stackEnv.Core.Merge,stackEnv.Core.EffectiveRuleFingerprint!,BreedingTestEnv.SaveId,
            BreedingTestEnv.PlayerContainer,_=>999,stackEnv.Core.InheritanceDefinitions);
        var stackWithdraw=stackPlanner.PlanWithdraw(new HostGeneBankRequest("withdraw-stack",
                HostGeneBankAction.WithdrawToInventory,stackEnv.Store.Read().Revision,
                ReadBankRevision(stackEnv),RecordId:stackRecord.RecordId,TargetSlot:1,Quantity:2,
                ExpectedQuantity:2),
            new[]{stackTarget},stackWithdrawInventory,
            new HostGeneBankIds("withdraw-stack-tx","withdraw-stack-op","withdraw-stack-e0","withdraw-stack-e1",
                "withdraw-stack-e2","withdraw-stack-e3","withdraw-stack-e4","withdraw-stack-new","family-stack"),
            ClaimTime);
        Assert.Equal(HostGeneBankPlanStatus.Prepared,stackWithdraw.Status);
        Assert.Equal(TransactionStatus.Committed,
            new CoreTransactions(stackEnv.Store,stackEnv.Restore).Commit(stackWithdraw.Core!).Status);
        Assert.Equal("core.active",stackEnv.Current().Lifecycle.Find("seedling-stack")!.State);
        Assert.Equal(2,stackEnv.Current().Lifecycle.Find("seedling-stack")!.Quantity);
        Assert.True(HostGeneBankStateCodec.TryReadExtension(stackEnv.Current(),out var stackEmptyBank,out _,out _));
        Assert.Empty(stackEmptyBank!.Records);
        var restoredSlot=stackWithdraw.Projected!.Slots.Single(slot=>slot.Address==stackEnv.PlayerSlot(1));
        Assert.Equal("seedling-stack",restoredSlot.MaterialId);
        Assert.Equal(2,restoredSlot.Quantity);
        Assert.Equal(stackRecord.Template,stackWithdraw.OutputTemplate);
    }

    private static int ReadBankRevision(BreedingTestEnv env)
    {
        Assert.True(HostGeneBankStateCodec.TryReadExtension(env.Current(),out _,out int revision,out _));
        return revision;
    }

    [Fact]
    public void EquivalentSeedlingsStackChainIgnoresTechnicalMetadataAndPreservesSharedFamily()
    {
        var env=new BreedingTestEnv(seed:(core,save)=>{
            var record=BreedingTestEnv.Record(core);
            var first=save.Lineage.Found(record,"node-stack-a","family-shared");
            var second=save.Lineage.Descend(record with {Lineage=null,Annotations=new GeneticAnnotations()},
                "node-stack-b","rule-clone",LineageOperation.Clonal,new[]{first},"family-shared",
                HybridFamilyPolicy.FirstParent);
            save.Lifecycle.Track(first,"seed-a",1,BreedingTestEnv.Time,"create-a");
            save.Lifecycle.Track(second,"seed-b",1,BreedingTestEnv.Time,"create-b");
        });
        const string itemId=BreedingTestEnv.SeedlingItemId;
        static HostStackView View(string materialId,string days,string? used,string? technical,bool includeTechnical=false)=>
            new(true,"StardewValley.Object",itemId,"Parsnip Seedling",0,null,"",999,new[]{
                new KeyValuePair<string,string>(HostStackContract.MaterialBindingKey,
                    MaterialBindingCodec.Encode(new(1,BreedingTestEnv.SaveId,materialId))),
                new KeyValuePair<string,string>(HostBreeding.TransplantDaysKey,days),
                new KeyValuePair<string,string>(HostBreeding.TransplantUsedKey,used??""),
                new KeyValuePair<string,string>("StardewGenetics.Host/batch-id",technical??"batch-a")
            }.Where(pair=>pair.Key!=HostBreeding.TransplantUsedKey||used!=null).ToArray());
        Assert.True(HostStackContract.IsTechnicalMetadataKey("StardewGenetics.Host/batch-id"));
        Assert.True(HostStackContract.IsTechnicalMetadataKey("StardewGenetics.Host/created-at"));
        Assert.False(HostStackContract.IsTechnicalMetadataKey(HostBreeding.TransplantDaysKey));
        Assert.False(HostStackContract.IsTechnicalMetadataKey(HostBreeding.TransplantUsedKey));
        // 同一玩法属性、不同内部技术标识（批次/创建时间/实体绑定）允许堆叠。
        Assert.True(HostStackContract.IsMergeCompatible(View("seed-a","1",null,"batch-a"),
            View("seed-b","1",null,"batch-b"),vanillaCanStackWith:true));
        // 实际玩法属性不同（移栽减免天数或已使用标记）仍拒绝。
        Assert.False(HostStackContract.IsMergeCompatible(View("seed-a","1",null,"batch-a"),
            View("seed-b","2",null,"batch-a"),vanillaCanStackWith:true));
        Assert.False(HostStackContract.IsMergeCompatible(View("seed-a","1",null,"batch-a"),
            View("seed-b","1","1","batch-a"),vanillaCanStackWith:true));
        Assert.False(HostStackContract.IsMergeCompatible(View("seed-a","1",null,"batch-a"),
            View("seed-b","1",null,"batch-a"),vanillaCanStackWith:false));

        // 不同个体节点但同始祖家系/同基因型/同世代：Core 合并成功、数量守恒、家系标识保留且保留双来源追溯。
        var baseline=new GeneticInventorySnapshot(HostBreeding.AdapterId,0,new[]{
            new GeneticInventorySlot(env.PlayerSlot(0),"seed-a",1),
            new GeneticInventorySlot(env.PlayerSlot(1),"seed-b",1)
        });
        var preparation=new BatchJointPreparation(env.Store,env.Restore,env.Core.Merge);
        var merge=preparation.Prepare("merge-shared","rules",0,baseline,env.PlayerSlot(0),env.PlayerSlot(1),
            "merged-shared",StartTime,null,999,MergePolicy.SameGenotype,"family-shared",1);
        Assert.NotNull(merge);
        Assert.True(HostJointRecoveryJournal.IsBatchInventoryOnly(merge!));
        Assert.Equal(TransactionStatus.Committed,
            new CoreTransactions(env.Store,env.Restore).Commit(merge!.Core).Status);
        var after=env.Restore(env.Store.Read())!;
        var merged=after.Lifecycle.Find("merged-shared")!;
        Assert.Equal("core.active",merged.State);
        Assert.Equal(2,merged.Quantity);
        Assert.Equal("family-shared",merged.Record.Lineage!.FamilyId);
        Assert.Equal(LineageStatus.Mixed,merged.Record.Lineage.Status);
        Assert.Equal("core.consumed",after.Lifecycle.Find("seed-a")!.State);
        Assert.Equal("core.consumed",after.Lifecycle.Find("seed-b")!.State);
        var origin=after.Lifecycle.FindBatchOrigin("merged-shared");
        Assert.NotNull(origin);
        Assert.Equal(BatchOriginKind.Merge,origin!.Kind);
        Assert.Equal(new[]{"seed-a","seed-b"},origin.Sources.Select(source=>source.MaterialId).OrderBy(id=>id).ToArray());
        Assert.Equal(2,merge.Inventory.Changes.Single(change=>change.Address==env.PlayerSlot(1)).After!.Quantity);

        // 生产调用链接线：真实背包点击 -> Harmony 兼容探测 -> Host 联合事务 -> Core 合并。
        string hook=ReadHost("SmapiBatchHook.cs");
        Assert.Contains("Patch(typeof(Item),nameof(Item.canStackWith)",hook,StringComparison.Ordinal);
        Assert.Contains("Patch(typeof(InventoryPage),nameof(InventoryPage.receiveLeftClick)",hook,StringComparison.Ordinal);
        Assert.Contains("VanillaCompatible(slot,cursor)",hook,StringComparison.Ordinal);
        Assert.Contains("batch?.Invoke(player,SmapiItemContainer.CursorIndex,index,quantity,false)",hook,StringComparison.Ordinal);
        string executor=ReadHost("HostJointTransactionExecutor.cs");
        Assert.Contains("HostStackContract.IsMergeCompatible",executor,StringComparison.Ordinal);
        Assert.Contains("SmapiBatchHook.VanillaCompatible(targetItem,sourceItem)",executor,StringComparison.Ordinal);
        Assert.Contains("MergePolicy",executor,StringComparison.Ordinal);
        Assert.Contains("string.Equals(sourceFamily,targetRecord?.Lineage?.FamilyId",executor,StringComparison.Ordinal);
        string preparationFile=ReadHost("SmapiPlayerInventoryPreparation.cs");
        Assert.Contains("HostMaterialEntityLookupLogic.ResolveItem(observed.Binding,old.QualifiedItemId",
            preparationFile,StringComparison.Ordinal);
        Assert.Contains("HostMaterialEntityLookupLogic.ResolveItem(afterBinding,old.QualifiedItemId",
            preparationFile,StringComparison.Ordinal);
        string factory=ReadHost("SmapiGeneticItemFactory.cs");
        Assert.Contains("HostMaterialEntityLookupLogic.ResolvePhysicalItemSpecies(bindings,source.QualifiedItemId)",
            factory,StringComparison.Ordinal);
        string container=ReadHost("SmapiItemContainer.cs");
        Assert.Contains("HostMaterialEntityLookupLogic.ResolvePhysicalItemSpecies(bindings,item.QualifiedItemId)",
            container,StringComparison.Ordinal);
        string content=ReadBase("Gameplay","WorkbenchContent.cs");
        Assert.Contains("Category=-74",content,StringComparison.Ordinal);
        Assert.Contains("Type=\"Seeds\"",content,StringComparison.Ordinal);
        string skillHook=ReadHost("ModEntry.cs");
        Assert.Contains("SmapiBatchHook.Install(harmony,InterceptManagedBatch",skillHook,StringComparison.Ordinal);
        string intent=ReadHost("HostJointRecoveryJournal.cs");
        Assert.Contains("core.batch.merge",intent,StringComparison.Ordinal);
    }
}
