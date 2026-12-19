using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Materials;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Host;
using Xunit;

namespace StardewGenetics.Production.Tests;

public sealed class AlphaR03R1MaterialEligibilityTests
{
    private static readonly GeneticTime MutationTime=new("game:b4",30);
    private const string PlayerContainer="player:42";

    private static BreedingTestEnv DualRoleEnv()
    {
        return new BreedingTestEnv(dualRole:true,seed:(core,save)=>{
            var found=save.Lineage.Found(BreedingTestEnv.Record(core),"node-plant","family-plant");
            save.Lifecycle.Track(found,"plant-1",1,BreedingTestEnv.Time,"create-plant");
        });
    }

    private static TransactionReceipt CommitHarvest(BreedingTestEnv env,string plantId,string outputId,
        string harvestObjectId=BreedingTestEnv.SeedItemId,int quantity=3)
    {
        var snapshot=env.Store.Read();
        var plantAddress=new InventoryAddress("stardew","field","0");
        var outputAddress=new InventoryAddress("stardew","player","0");
        var inventory=new GeneticInventorySnapshot("stardew",snapshot.Revision,
            new[]{new GeneticInventorySlot(plantAddress,plantId,1)});
        var preparation=new HarvestPreparation(env.Store,env.Restore,env.Core.Bindings);
        var intent=preparation.Prepare(env.Core.EffectiveRuleFingerprint??"rules",snapshot.Revision,inventory,
            plantAddress,outputAddress,"stardew","100",harvestObjectId,outputId,0,quantity,999,false,MutationTime);
        Assert.NotNull(intent);
        var result=new CoreTransactions(env.Store,env.Restore).Commit(intent!.Core);
        Assert.Equal(TransactionStatus.Committed,result.Status);
        Assert.NotNull(result.Receipt);
        return result.Receipt!;
    }

    private static TransactionReceipt CommitSplit(BreedingTestEnv env,string sourceId,string childId,int quantity)
    {
        string txId="split:"+Guid.NewGuid().ToString("N");
        var snapshot=env.Store.Read();
        var preparedResult=new CoreTransactions(env.Store,env.Restore).Prepare(txId,txId,snapshot.Revision,
            state=>state.Lifecycle.SplitBatch(sourceId,childId,quantity,MutationTime,txId+":0",txId+":1")!=null,
            out var prepared);
        Assert.Equal(TransactionStatus.Prepared,preparedResult.Status);
        var committed=new CoreTransactions(env.Store,env.Restore).Commit(prepared!);
        Assert.Equal(TransactionStatus.Committed,committed.Status);
        return committed.Receipt!;
    }

    private static TransactionReceipt CommitMerge(BreedingTestEnv env,string firstId,string secondId,string outputId)
    {
        string txId="merge:"+Guid.NewGuid().ToString("N");
        var snapshot=env.Store.Read();
        var preparedResult=new CoreTransactions(env.Store,env.Restore).Prepare(txId,txId,snapshot.Revision,
            state=>state.Lifecycle.MergeBatches(firstId,secondId,outputId,env.Core.Merge,MergePolicy.SameGenotype,
                MutationTime,txId+":0",txId+":1",txId+":2")!=null,out var prepared);
        Assert.Equal(TransactionStatus.Prepared,preparedResult.Status);
        var committed=new CoreTransactions(env.Store,env.Restore).Commit(prepared!);
        Assert.Equal(TransactionStatus.Committed,committed.Status);
        return committed.Receipt!;
    }

    private static TransactionReceipt Consume(BreedingTestEnv env,string materialId)
    {
        string txId="consume:"+Guid.NewGuid().ToString("N");
        var snapshot=env.Store.Read();
        var preparedResult=new CoreTransactions(env.Store,env.Restore).Prepare(txId,txId,snapshot.Revision,
            state=>state.Lifecycle.ChangeState(materialId,"core.consumed",MutationTime,txId+":0","test.consume")==true,
            out var prepared);
        Assert.Equal(TransactionStatus.Prepared,preparedResult.Status);
        var committed=new CoreTransactions(env.Store,env.Restore).Commit(prepared!);
        Assert.Equal(TransactionStatus.Committed,committed.Status);
        return committed.Receipt!;
    }

    private static HostMaterialEligibility Evaluate(BreedingTestEnv env,CoreSaveState state,
        Func<string,TransactionReceipt?> findReceipt,string itemId,string materialId,int quantity,HostMaterialUse use)
    {
        var binding=MaterialBindingCodec.Encode(new MaterialBinding(1,BreedingTestEnv.SaveId,materialId));
        var lookup=HostMaterialEntityLookupLogic.ResolveItem(binding,itemId,quantity,BreedingTestEnv.SaveId,
            env.Core.Bindings,state.Lifecycle.Find);
        var catalog=env.Core.Query.GetCatalog();
        var environment=new HostMaterialEligibilityEnvironment(catalog,env.Core.Query,env.Mappings,
            id=>state.Lifecycle.History(id),state.Lifecycle.FindBatchOrigin,findReceipt);
        return HostMaterialEligibilityLogic.Evaluate(use,itemId,lookup,environment);
    }

    [Fact]
    public void DualRoleHarvestReceiptProvesHarvestRoleAndNurseryEligibility()
    {
        var env=DualRoleEnv();
        var receipt=CommitHarvest(env,"plant-1","dual-harvest");
        var state=env.Current();
        Assert.StartsWith("core.harvest",receipt.Id,StringComparison.Ordinal);
        Assert.Contains("dual-harvest",receipt.Events.Single(evt=>evt.Type=="core.harvest").Payload,
            StringComparison.Ordinal);
        var history=state.Lifecycle.History("dual-harvest");
        Assert.Contains(history,entry=>entry.EventId.EndsWith(":output",StringComparison.Ordinal));

        var nursery=Evaluate(env,state,env.Store.Find,BreedingTestEnv.SeedItemId,"dual-harvest",3,
            HostMaterialUse.BreedingNursery);
        Assert.Equal(HostMaterialLookupStatus.Available,nursery.Status);
        Assert.True(nursery.Relevant);
        Assert.True(nursery.Eligible);
        Assert.Null(nursery.ReasonCode);
        Assert.Equal(MaterialRoles.Harvest,nursery.OperationRole);
        Assert.Contains(MaterialRoles.Seed,nursery.ProvenRoles);
        Assert.Contains(MaterialRoles.Harvest,nursery.ProvenRoles);
        Assert.Contains(MaterialRoles.Item,nursery.ProvenRoles);

        var parent=Evaluate(env,state,env.Store.Find,BreedingTestEnv.SeedItemId,"dual-harvest",3,
            HostMaterialUse.BreedingParent);
        Assert.True(parent.Relevant);
        Assert.False(parent.Eligible);
        Assert.Equal("host.breeding.seedling_required",parent.ReasonCode);
        Assert.Contains(MaterialRoles.Harvest,parent.ProvenRoles);

        var material=state.Lifecycle.Find("dual-harvest")!;
        Assert.True(HostBreedingEligibility.IsHarvestItem(BreedingTestEnv.SeedItemId,BreedingTestEnv.SpeciesId,
            env.Mappings,material,history,env.Store.Find,out var error,state.Lifecycle.History,
            state.Lifecycle.FindBatchOrigin));
        Assert.Null(error);
    }

    [Fact]
    public void DualRoleSeedWithoutHarvestProofCannotImpersonateHarvestButRemainsPlantable()
    {
        var env=new BreedingTestEnv(dualRole:true,seed:(core,save)=>{
            var record=BreedingTestEnv.Record(core) with {MaterialId=null};
            save.Lifecycle.Track(record,"dual-seed",2,BreedingTestEnv.Time,"seed-maker-output");
        });
        var state=env.Current();
        var material=state.Lifecycle.Find("dual-seed")!;
        Assert.False(HostBreedingEligibility.IsHarvestItem(BreedingTestEnv.SeedItemId,BreedingTestEnv.SpeciesId,
            env.Mappings,material,state.Lifecycle.History("dual-seed"),env.Store.Find,out var error,
            state.Lifecycle.History,state.Lifecycle.FindBatchOrigin));
        Assert.Equal("host.breeding.harvest_role_unproven",error);

        var nursery=Evaluate(env,state,env.Store.Find,BreedingTestEnv.SeedItemId,"dual-seed",2,
            HostMaterialUse.BreedingNursery);
        Assert.True(nursery.Relevant);
        Assert.False(nursery.Eligible);
        Assert.Equal("host.breeding.harvest_role_unproven",nursery.ReasonCode);
        Assert.Contains(MaterialRoles.Seed,nursery.ProvenRoles);
        Assert.DoesNotContain(MaterialRoles.Harvest,nursery.ProvenRoles);

        var geneBank=Evaluate(env,state,env.Store.Find,BreedingTestEnv.SeedItemId,"dual-seed",2,
            HostMaterialUse.GeneBankDeposit);
        Assert.True(geneBank.Relevant);
        Assert.True(geneBank.Eligible);
        Assert.Equal(MaterialRoles.Item,geneBank.OperationRole);

        var seedAddress=new InventoryAddress("stardew","player","0");
        var plantAddress=new InventoryAddress("stardew","field","0");
        var inventory=new GeneticInventorySnapshot("stardew",env.Store.Read().Revision,
            new[]{new GeneticInventorySlot(seedAddress,"dual-seed",2)});
        var planting=new PlantingPreparation(env.Store,env.Restore,env.Core.Bindings,env.Core.Development);
        var intent=planting.Prepare("planting:dual-seed","rules",env.Store.Read().Revision,inventory,
            seedAddress,plantAddress,BreedingTestEnv.SeedItemId,"100","stardew","dual-plant",
            new GeneticTime("game:b4",30));
        Assert.NotNull(intent);
        var committed=new CoreTransactions(env.Store,env.Restore).Commit(intent!.Core);
        Assert.Equal(TransactionStatus.Committed,committed.Status);
        var after=env.Current();
        Assert.Equal("core.active",after.Lifecycle.Find("dual-plant")!.State);
        Assert.Equal(1,after.Lifecycle.Find("dual-plant")!.Quantity);
    }

    [Fact]
    public void ProvenanceSurvivesSplitMergeAndRejectsMixedLaundering()
    {
        var env=DualRoleEnv();
        CommitHarvest(env,"plant-1","dual-harvest",quantity:4);
        CommitSplit(env,"dual-harvest","dual-split",2);

        var splitState=env.Current();
        var splitEligibility=Evaluate(env,splitState,env.Store.Find,BreedingTestEnv.SeedItemId,"dual-split",2,
            HostMaterialUse.BreedingNursery);
        Assert.True(splitEligibility.Eligible);
        Assert.Contains(MaterialRoles.Harvest,splitEligibility.ProvenRoles);
        Assert.NotNull(splitState.Lifecycle.FindBatchOrigin("dual-split"));

        CommitMerge(env,"dual-harvest","dual-split","dual-merged");
        var mergedState=env.Current();
        Assert.Equal(4,mergedState.Lifecycle.Find("dual-merged")!.Quantity);
        var mergedEligibility=Evaluate(env,mergedState,env.Store.Find,BreedingTestEnv.SeedItemId,"dual-merged",4,
            HostMaterialUse.BreedingNursery);
        Assert.True(mergedEligibility.Eligible);
        Assert.Contains(MaterialRoles.Harvest,mergedEligibility.ProvenRoles);

        CommitSplit(env,"dual-merged","dual-proven-piece",2);
        string txId="track:unproven";
        var snapshot=env.Store.Read();
        var preparedResult=new CoreTransactions(env.Store,env.Restore).Prepare(txId,txId,snapshot.Revision,
            state=>{
                var record=BreedingTestEnv.Record(env.Core) with
                {
                    MaterialId=null,
                    Lineage=state.Lifecycle.Find("dual-merged")!.Record.Lineage
                };
                return state.Lifecycle.Track(record,"dual-unproven",2,MutationTime,"track:dual-unproven")!=null;
            },out var prepared);
        Assert.Equal(TransactionStatus.Prepared,preparedResult.Status);
        Assert.Equal(TransactionStatus.Committed,new CoreTransactions(env.Store,env.Restore).Commit(prepared!).Status);

        Assert.NotNull(env.Current().Lifecycle.FindBatchOrigin("dual-proven-piece"));
        var mergedReceipt=CommitMerge(env,"dual-proven-piece","dual-unproven","dual-mixed");
        Assert.NotNull(mergedReceipt);
        var mixedState=env.Current();
        var mixedEligibility=Evaluate(env,mixedState,env.Store.Find,BreedingTestEnv.SeedItemId,"dual-mixed",4,
            HostMaterialUse.BreedingNursery);
        Assert.True(mixedEligibility.Relevant);
        Assert.False(mixedEligibility.Eligible);
        Assert.Equal("host.breeding.harvest_role_unproven",mixedEligibility.ReasonCode);
        Assert.Contains(MaterialRoles.Seed,mixedEligibility.ProvenRoles);
        Assert.DoesNotContain(MaterialRoles.Harvest,mixedEligibility.ProvenRoles);
    }

    [Fact]
    public void ProvenanceSurvivesHostSaveReloadCheckpointAndReceipts()
    {
        var env=DualRoleEnv();
        var receipt=CommitHarvest(env,"plant-1","dual-harvest",quantity:2);
        string checkpoint=TransactionCheckpointCodec.Encode(env.Store.Export());
        using var session=HostSaveSession.Open(env.Core,BreedingTestEnv.SaveId,checkpoint);
        Assert.NotNull(session.Store.Find(receipt.Id));
        var state=env.Restore(session.Store.Read())!;
        Assert.Contains(state.Lifecycle.History("dual-harvest"),
            entry=>entry.EventId.EndsWith(":output",StringComparison.Ordinal));
        var eligibility=Evaluate(env,state,session.Store.Find,BreedingTestEnv.SeedItemId,"dual-harvest",2,
            HostMaterialUse.BreedingNursery);
        Assert.True(eligibility.Eligible);
        Assert.Contains(MaterialRoles.Harvest,eligibility.ProvenRoles);
        Assert.NotNull(session.Store.Find(receipt.Id));
    }

    private static (HostGeneBankState Bank,int Revision) Bank(BreedingTestEnv env)
    {
        var state=env.Current();
        if(!HostGeneBankStateCodec.TryReadExtension(state,out var bank,out int revision,out var error)||bank==null)
            throw new InvalidOperationException(error);
        return (bank,revision);
    }

    private static GeneticInventorySnapshot BankSnapshot(BreedingTestEnv env,params GeneticInventorySlot[] physical)
    {
        var (bank,_)=Bank(env);
        var slots=physical.ToList();
        foreach(var record in bank.Records)
            slots.Add(new GeneticInventorySlot(HostGeneBankAddress.Create(record.RecordId),record.MaterialId,
                record.Quantity));
        var ordered=slots.OrderBy(slot=>slot.Address.ContainerId,StringComparer.Ordinal)
            .ThenBy(slot=>slot.Address.SlotId,StringComparer.Ordinal).ToArray();
        var snapshot=new GeneticInventorySnapshot(HostGeneBank.AdapterId,0,ordered);
        Assert.True(GeneticInventoryValidation.Valid(snapshot));
        return snapshot;
    }

    private static HostGeneBankIds BankIds(string prefix)=>new(prefix,prefix+":op",prefix+":e0",prefix+":e1",
        prefix+":e2",prefix+":e3",prefix+":e4",prefix+":new","mixed-family");

    [Fact]
    public void GeneBankPartialDepositAndWithdrawPreserveProvenanceAndEligibility()
    {
        var env=DualRoleEnv();
        CommitHarvest(env,"plant-1","dual-harvest",quantity:3);
        var template=new HostGeneBankTemplate(BreedingTestEnv.SeedItemId,0,null,null);
        var playerSlot=new InventoryAddress(HostGeneBank.AdapterId,PlayerContainer,"0");
        var materialSlot=new GeneticInventorySlot(playerSlot,"dual-harvest",3);
        var planner=new HostGeneBankPlanner(env.Store,env.Restore,env.Core.Bindings,env.Core.Merge,
            env.Core.EffectiveRuleFingerprint!,BreedingTestEnv.SaveId,PlayerContainer,_=>999);
        var (_,bankRevision)=Bank(env);
        var depositRequest=new HostGeneBankRequest("r03r1-deposit",HostGeneBankAction.DepositInventory,
            env.Store.Read().Revision,bankRevision,SourceSlot:0,Quantity:2,
            ExpectedMaterialId:"dual-harvest",ExpectedQuantity:3);
        var source=new HostGeneBankSourceSlot(playerSlot,0,"dual-harvest",3,template,999,
            template.Fingerprint(),MaterialBindingCodec.Encode(new MaterialBinding(1,BreedingTestEnv.SaveId,"dual-harvest")));
        var deposit=planner.PlanDeposit(depositRequest,source,BankSnapshot(env,materialSlot),
            BankIds("deposit"),MutationTime);
        Assert.True(deposit.Status==HostGeneBankPlanStatus.Prepared,deposit.ErrorCode);
        Assert.Equal(TransactionStatus.Committed,new CoreTransactions(env.Store,env.Restore).Commit(deposit.Core!).Status);

        var afterDeposit=env.Current();
        Assert.Equal("core.active",afterDeposit.Lifecycle.Find("dual-harvest")!.State);
        Assert.Equal(1,afterDeposit.Lifecycle.Find("dual-harvest")!.Quantity);
        var stored=Assert.Single(Bank(env).Bank.Records);
        Assert.Equal("deposit:new",stored.RecordId);
        Assert.Equal("core.stored",afterDeposit.Lifecycle.Find(stored.RecordId)!.State);
        Assert.NotNull(afterDeposit.Lifecycle.FindBatchOrigin(stored.RecordId));
        var storedMaterial=afterDeposit.Lifecycle.Find(stored.RecordId)!;
        var storedHistory=afterDeposit.Lifecycle.History(stored.RecordId);
        Assert.True(HostBreedingEligibility.HasHarvestProvenance(stored.RecordId,storedHistory,env.Store.Find,
            afterDeposit.Lifecycle.History,afterDeposit.Lifecycle.FindBatchOrigin));
        Assert.False(HostBreedingEligibility.IsHarvestItem(BreedingTestEnv.SeedItemId,BreedingTestEnv.SpeciesId,
            env.Mappings,storedMaterial,storedHistory,env.Store.Find,out var storedError,
            afterDeposit.Lifecycle.History,afterDeposit.Lifecycle.FindBatchOrigin));
        Assert.Equal("host.breeding.source_changed",storedError);

        var (_,withdrawBankRevision)=Bank(env);
        var target=new HostGeneBankTargetSlot(playerSlot,0,true,null,0,null,0,null,null);
        var withdrawRequest=new HostGeneBankRequest("r03r1-withdraw",HostGeneBankAction.WithdrawToInventory,
            env.Store.Read().Revision,withdrawBankRevision,RecordId:stored.RecordId,TargetSlot:0,Quantity:2,
            ExpectedQuantity:2);
        var withdraw=planner.PlanWithdraw(withdrawRequest,new[]{target},BankSnapshot(env),
            BankIds("withdraw"),MutationTime);
        Assert.True(withdraw.Status==HostGeneBankPlanStatus.Prepared,withdraw.ErrorCode);
        Assert.Equal(TransactionStatus.Committed,new CoreTransactions(env.Store,env.Restore).Commit(withdraw.Core!).Status);

        var afterWithdraw=env.Current();
        Assert.Empty(Bank(env).Bank.Records);
        Assert.Equal("core.active",afterWithdraw.Lifecycle.Find(stored.RecordId)!.State);
        Assert.Equal(2,afterWithdraw.Lifecycle.Find(stored.RecordId)!.Quantity);
        Assert.Equal(1,afterWithdraw.Lifecycle.Find("dual-harvest")!.Quantity);
        var restoredEligibility=Evaluate(env,afterWithdraw,env.Store.Find,BreedingTestEnv.SeedItemId,
            stored.RecordId,2,HostMaterialUse.BreedingNursery);
        Assert.True(restoredEligibility.Eligible);
        Assert.Contains(MaterialRoles.Harvest,restoredEligibility.ProvenRoles);
    }

    [Fact]
    public void EligibilityQueryIsReadOnlyAndHostExecutionRevalidatesCurrentState()
    {
        var env=DualRoleEnv();
        CommitHarvest(env,"plant-1","dual-harvest",quantity:2);
        var before=TransactionCheckpointCodec.Encode(env.Store.Export());
        var state=env.Current();
        var eligibility=Evaluate(env,state,env.Store.Find,BreedingTestEnv.SeedItemId,"dual-harvest",2,
            HostMaterialUse.BreedingNursery);
        Assert.True(eligibility.Eligible);
        Assert.Equal(before,TransactionCheckpointCodec.Encode(env.Store.Export()));
        Assert.Equal(state.Lifecycle.Find("dual-harvest")!.Record.MaterialId,
            state.Lifecycle.Find("dual-harvest")!.Record.MaterialId);
        Assert.Equal(2,state.Lifecycle.Find("dual-harvest")!.Quantity);

        // Missing receipt makes the authoritative check fail even though item id/species are unchanged.
        var material=state.Lifecycle.Find("dual-harvest")!;
        Assert.False(HostBreedingEligibility.IsHarvestItem(BreedingTestEnv.SeedItemId,BreedingTestEnv.SpeciesId,
            env.Mappings,material,state.Lifecycle.History("dual-harvest"),_=>null,out var missingReceipt,
            state.Lifecycle.History,state.Lifecycle.FindBatchOrigin));
        Assert.Equal("host.breeding.harvest_role_unproven",missingReceipt);

        Consume(env,"dual-harvest");
        var after=env.Current();
        var rechecked=Evaluate(env,after,env.Store.Find,BreedingTestEnv.SeedItemId,"dual-harvest",2,
            HostMaterialUse.BreedingNursery);
        Assert.True(rechecked.Relevant);
        Assert.False(rechecked.Eligible);
        Assert.Equal("host.material.inactive",rechecked.ReasonCode);
        Assert.False(HostBreedingEligibility.IsHarvestItem(BreedingTestEnv.SeedItemId,BreedingTestEnv.SpeciesId,
            env.Mappings,after.Lifecycle.Find("dual-harvest")!,after.Lifecycle.History("dual-harvest"),env.Store.Find,
            out var stale,after.Lifecycle.History,after.Lifecycle.FindBatchOrigin));
        Assert.Equal("host.breeding.source_changed",stale);
    }

    [Fact]
    public void StartupMaterialEligibilityApiPreservesPermissionsCapabilitiesAndCompatibility()
    {
        const string owner="Demo.R03R1Owner";
        var expected=HostMaterialEligibilityLogic.Fail(
            new HostMaterialEntityLookup(HostMaterialLookupStatus.Unavailable),true,"host.material.unavailable");
        int entityCalls=0,geneBankCalls=0;
        var api=new StartupApi(id=>id==owner,
            isInitialized:()=>true,saveSessionAvailable:()=>true,
            materialEligibility:(id,entity,use)=>{
                entityCalls++;
                Assert.Equal(owner,id);
                Assert.Equal(HostMaterialUse.BreedingNursery,use);
                return expected;
            },
            geneBankMaterialEligibility:(id,recordId,use)=>{
                geneBankCalls++;
                Assert.Equal(owner,id);
                Assert.Equal("record-1",recordId);
                Assert.Equal(HostMaterialUse.EngineeringExtraction,use);
                return expected;
            });
        api.RegisterStartup(owner,_=>{ });
        api.Complete(new GeneticsCore());
        Assert.True(api.GetStatus().Capabilities.HasFlag(HostApiCapabilities.MaterialEligibility));
        Assert.True(api.GetStatus().Capabilities.HasFlag(HostApiCapabilities.EntityInspection));
        Assert.False(api.GetStatus().RemoteWritesEnabled);
        Assert.Equal(GeneticsApiVersion.Current,api.ApiVersion);
        Assert.Equal(expected,api.QueryMaterialEligibility(owner,new object(),HostMaterialUse.BreedingNursery));
        Assert.Equal(1,entityCalls);
        Assert.Equal(expected,api.QueryGeneBankMaterialEligibility(owner,"record-1",
            HostMaterialUse.EngineeringExtraction));
        Assert.Equal(1,geneBankCalls);
        Assert.Equal(HostMaterialLookupStatus.Unauthorized,
            api.QueryMaterialEligibility("Missing.Owner",new object(),HostMaterialUse.BreedingNursery).Status);
        Assert.Equal(HostMaterialLookupStatus.Unauthorized,
            api.QueryGeneBankMaterialEligibility("Missing.Owner","record-1",
                HostMaterialUse.EngineeringExtraction).Status);
        Assert.Equal("host.material.invalid_request",
            api.QueryMaterialEligibility(owner,new object(),(HostMaterialUse)999).ReasonCode);
        Assert.Equal("host.material.invalid_request",
            api.QueryGeneBankMaterialEligibility(owner," ",HostMaterialUse.EngineeringExtraction).ReasonCode);
        Assert.Equal(HostMaterialLookupStatus.UnsupportedEntity,
            api.InspectEntity(owner,new object()).Status);
    }
}
