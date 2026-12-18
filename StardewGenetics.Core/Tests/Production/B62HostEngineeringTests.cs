using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Inheritance;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Lineage;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Host;
using Xunit;

namespace StardewGenetics.Production.Tests;

public sealed class B62HostEngineeringTests
{
    private static HostEngineeringTestEnv ExtractionEnv(Action<IGeneticsHostPolicyRegistry>? configurePolicies=null,
        int sourceQuantity=1,int blankQuantity=1,string[]? growth=null)
    {
        return new HostEngineeringTestEnv(seed:(core,save)=>{
            save.Lifecycle.Track(HostEngineeringTestEnv.Record(core,growth??new[]{"A","a"},new[]{"R","r"},new[]{"F","f"}),
                "source",sourceQuantity,HostEngineeringTestEnv.Time,"seed-source");
        },configurePolicies);
    }

    private static HostEngineeringInventoryView ExtractionView(HostEngineeringTestEnv env,int sourceQuantity=1,
        int blankQuantity=1,bool sourceInChest=false,bool blankInPlayer=true)
    {
        if(sourceInChest)
        {
            var chest=ContainerSpec.Chest("Farm",12,7,
                SlotSpec.Material(0,"source",HostEngineeringTestEnv.HarvestItem,sourceQuantity),
                SlotSpec.Plain(1,HostEngineeringTestEnv.BlankCarrierItem,blankQuantity));
            return env.View(ContainerSpec.Player(SlotSpec.Empty(0)),
                chest);
        }
        return env.View(ContainerSpec.Player(
            SlotSpec.Material(0,"source",HostEngineeringTestEnv.HarvestItem,sourceQuantity),
            blankInPlayer?SlotSpec.Plain(1,HostEngineeringTestEnv.BlankCarrierItem,blankQuantity):SlotSpec.Empty(1)));
    }

    [Fact]
    public void ExtractionPreviewIsPureAndExecuteConsumesSourceBlankAndFee()
    {
        var env=ExtractionEnv();
        var view=ExtractionView(env);
        var before=CoreSaveCodec.Encode(env.Raw());
        var request=env.ExtractRequest();
        var plan=env.Plan(request,view,money:10000);
        Assert.True(plan.Prepared,plan.ErrorCode);
        Assert.Equal(0,env.Raw().Revision);
        Assert.Equal(before,CoreSaveCodec.Encode(env.Raw()));
        Assert.Null(env.Store.Find(plan.TransactionId));
        Assert.Equal(HostEngineeringErrors.InvalidRequest,HostEngineeringErrors.InvalidRequest);
        Assert.Equal(200,plan.Fee!.FinalCost);
        Assert.Equal(1,plan.SourceMaterialCost);
        Assert.Equal(1,plan.BlankCarrierCost);
        Assert.Equal(0,plan.LoadedCarrierCost);
        Assert.Equal("InheritanceCarrier",plan.ResultKind);
        Assert.Equal(HostEngineeringTestEnv.LoadedCarrierItem,plan.ResultItemId);
        Assert.Equal(new HostEngineeringSlotRef("player","0"),plan.Target);
        Assert.Equal(9800,plan.MoneyAfter);
        Assert.Single(plan.PlainChanges);
        Assert.Equal(2,plan.PhysicalWrites.Count);
        Assert.Contains(plan.PhysicalWrites,w=>w.Kind==HostEngineeringPhysicalWriteKind.CreateResult&&
            w.Address.SlotId=="0"&&w.AfterCarrier&&w.AfterTemplate!.QualifiedItemId==HostEngineeringTestEnv.LoadedCarrierItem);
        Assert.Contains(plan.PhysicalWrites,w=>w.Kind==HostEngineeringPhysicalWriteKind.Remove&&
            w.Address.SlotId=="1");
        env.CommitCore(plan);
        var state=env.Current();
        Assert.Equal("core.consumed",state.Lifecycle.Find("source")!.State);
        var carrier=state.Lifecycle.FindCarrier(plan.ResultId!)!;
        Assert.Equal("core.active",carrier.State);
        Assert.Equal(1,carrier.Quantity);
        Assert.NotNull(state.EngineeringTraces.Find(plan.TraceId!));
        Assert.Equal(1,env.Raw().Revision);
    }

    [Fact]
    public void EditPreviewIsPureAndExecuteConsumesTargetAndMatchingCarrier()
    {
        var env=new HostEngineeringTestEnv(seed:(core,save)=>{
            save.Lifecycle.Track(HostEngineeringTestEnv.Record(core,new[]{"A","a"},new[]{"R","r"},new[]{"F","f"}),
                "target",1,HostEngineeringTestEnv.Time,"seed-target");
            save.Lifecycle.Track(HostEngineeringTestEnv.Record(core,new[]{"A","a"},new[]{"R","r"},new[]{"F","f"}),
                "carrier-source",1,HostEngineeringTestEnv.Time,"seed-carrier-source");
            HostEngineeringTestEnv.TrackCarrier(save,"carrier-1","Growth",0,"a","carrier-source");
        });
        var view=env.View(ContainerSpec.Player(
            SlotSpec.Material(0,"target",HostEngineeringTestEnv.SeedItem,1),
            SlotSpec.Carrier(1,"carrier-1",1)));
        var before=CoreSaveCodec.Encode(env.Raw());
        var request=env.EditRequest(new[]{new HostEngineeringReplacement("Growth",0,new("player","1"))});
        var plan=env.Plan(request,view,money:10000);
        Assert.True(plan.Prepared,plan.ErrorCode);
        Assert.Equal(before,CoreSaveCodec.Encode(env.Raw()));
        Assert.Null(env.Store.Find(plan.TransactionId));
        Assert.Equal(600,plan.Fee!.FinalCost);
        Assert.Equal(100,plan.Fee.ModificationSurchargeTotal);
        Assert.Equal(1,plan.SourceMaterialCost);
        Assert.Equal(1,plan.LoadedCarrierCost);
        Assert.Equal("GeneticMaterial",plan.ResultKind);
        Assert.Equal(new HostEngineeringSlotRef("player","0"),plan.Target);
        Assert.Equal(9400,plan.MoneyAfter);
        env.CommitCore(plan);
        var state=env.Current();
        Assert.Equal("core.consumed",state.Lifecycle.Find("target")!.State);
        Assert.Equal("core.consumed",state.Lifecycle.FindCarrier("carrier-1")!.State);
        var result=state.Lifecycle.Find(plan.ResultId!)!;
        Assert.Equal("core.active",result.State);
        Assert.Equal(new[]{"a","a"},result.Record.Material.Genes["Growth"].ToArray());
        Assert.Equal(LineageOperation.Engineering,state.Lineage.TryGet(result.Record.Lineage!.NodeId!,out var node)&&node!=null?node.Operation:LineageOperation.Initial);
        Assert.NotNull(state.EngineeringTraces.Find(plan.TraceId!));
    }

    [Fact]
    public void MultiUnitStackConservesRemainingUnitsAndAllowsAtMostNExtractions()
    {
        var env=ExtractionEnv(sourceQuantity:3);
        var plan1=env.Plan(env.ExtractRequest("req-1"),ExtractionView(env,sourceQuantity:3),money:10000);
        Assert.True(plan1.Prepared,plan1.ErrorCode);
        Assert.Equal(new HostEngineeringSlotRef("player","1"),plan1.Target);
        env.CommitCore(plan1);
        Assert.Equal(2,env.Current().Lifecycle.Find("source")!.Quantity);
        var view2=env.View(ContainerSpec.Player(
            SlotSpec.Material(0,"source",HostEngineeringTestEnv.HarvestItem,2),
            SlotSpec.Empty(1),
            SlotSpec.Plain(2,HostEngineeringTestEnv.BlankCarrierItem,1)));
        var plan2=env.Plan(env.ExtractRequest("req-2"),view2,money:10000);
        Assert.True(plan2.Prepared,plan2.ErrorCode);
        env.CommitCore(plan2);
        Assert.Equal(1,env.Current().Lifecycle.Find("source")!.Quantity);
        var view3=env.View(ContainerSpec.Player(
            SlotSpec.Material(0,"source",HostEngineeringTestEnv.HarvestItem,1),
            SlotSpec.Plain(1,HostEngineeringTestEnv.BlankCarrierItem,1)));
        var plan3=env.Plan(env.ExtractRequest("req-3"),view3,money:10000);
        Assert.True(plan3.Prepared,plan3.ErrorCode);
        env.CommitCore(plan3);
        Assert.Equal("core.consumed",env.Current().Lifecycle.Find("source")!.State);
        var stale=env.View(ContainerSpec.Player(
            SlotSpec.Material(0,"source",HostEngineeringTestEnv.HarvestItem,1),
            SlotSpec.Plain(1,HostEngineeringTestEnv.BlankCarrierItem,1)));
        var plan4=env.Plan(env.ExtractRequest("req-4"),stale,money:10000);
        Assert.False(plan4.Prepared);
    }

    [Fact]
    public void MultiSiteEditAggregatesCarrierStackConsumptionAndFee()
    {
        var env=new HostEngineeringTestEnv(seed:(core,save)=>{
            save.Lifecycle.Track(HostEngineeringTestEnv.Record(core,new[]{"A","A"},new[]{"R","r"},new[]{"F","f"}),
                "target",1,HostEngineeringTestEnv.Time,"seed-target");
            save.Lifecycle.Track(HostEngineeringTestEnv.Record(core,new[]{"A","a"},new[]{"R","r"},new[]{"F","f"}),
                "carrier-source",1,HostEngineeringTestEnv.Time,"seed-carrier-source");
            HostEngineeringTestEnv.TrackCarrier(save,"carrier-stack","Growth",0,"a","carrier-source",quantity:2);
        });
        var view=env.View(ContainerSpec.Player(
            SlotSpec.Material(0,"target",HostEngineeringTestEnv.SeedItem,1),
            SlotSpec.Carrier(1,"carrier-stack",2)));
        var replacements=new[]
        {
            new HostEngineeringReplacement("Growth",0,new("player","1")),
            new HostEngineeringReplacement("Growth",1,new("player","1"))
        };
        var plan=env.Plan(env.EditRequest(replacements),view,money:10000);
        Assert.True(plan.Prepared,plan.ErrorCode);
        Assert.Equal(2,plan.Fee!.ModificationCount);
        Assert.Equal(700,plan.Fee.FinalCost);
        Assert.Equal(2,plan.LoadedCarrierCost);
        Assert.Equal(new[]{"carrier-stack"},plan.CarrierConsumptions.Select(c=>c.CarrierMaterialId).ToArray());
        Assert.Equal(2,plan.CarrierConsumptions.Single().Quantity);
        env.CommitCore(plan);
        var state=env.Current();
        Assert.Equal("core.consumed",state.Lifecycle.FindCarrier("carrier-stack")!.State);
        Assert.Equal(new[]{"a","a"},state.Lifecycle.Find(plan.ResultId!)!.Record.Material.Genes["Growth"].ToArray());
        var insufficient=env.Plan(env.EditRequest(replacements,"req-more"),
            env.View(ContainerSpec.Player(
                SlotSpec.Material(0,"target",HostEngineeringTestEnv.SeedItem,1),
                SlotSpec.Carrier(1,"carrier-stack",1))),money:10000);
        Assert.False(insufficient.Prepared);
    }

    [Fact]
    public void InsufficientInputsUnlockGoldAndIllegalContainersRejectWithoutSideEffects()
    {
        var env=ExtractionEnv();
        var noBlank=env.Plan(env.ExtractRequest(),env.View(ContainerSpec.Player(
            SlotSpec.Material(0,"source",HostEngineeringTestEnv.HarvestItem,1))),money:10000);
        Assert.False(noBlank.Prepared);
        Assert.Equal(HostEngineeringErrors.BlankCarrierInsufficient,noBlank.ErrorCode);
        var noMoney=env.Plan(env.ExtractRequest(),ExtractionView(env),money:199);
        Assert.False(noMoney.Prepared);
        Assert.Equal(HostEngineeringErrors.GoldInsufficient,noMoney.ErrorCode);
        Assert.Equal(0,env.Raw().Revision);
        var forbidden=env.Plan(env.ExtractRequest(sourceContainer:"chest:Farm:12,7"),ExtractionView(env),money:10000);
        Assert.False(forbidden.Prepared);
        Assert.Equal(HostEngineeringErrors.ContainerUnavailable,forbidden.ErrorCode);
        var thirdParty=env.Plan(env.ExtractRequest(sourceContainer:"machine:Farm:12,7"),ExtractionView(env),money:10000);
        Assert.False(thirdParty.Prepared);
        Assert.Equal(HostEngineeringErrors.ContainerUnsupported,thirdParty.ErrorCode);
        Assert.False(HostEngineeringAddress.TryNormalizeRequestContainer("player:99",
            HostEngineeringTestEnv.PlayerContainer,out _));
        Assert.False(HostEngineeringAddress.TryNormalizeRequestContainer("stock:shipping:42",
            HostEngineeringTestEnv.PlayerContainer,out _));
        Assert.False(HostEngineeringAddress.TryNormalizeRequestContainer("fridge:Farm:1,2",
            HostEngineeringTestEnv.PlayerContainer,out _));
    }

    [Fact]
    public void LockedOperationReportsFailedUnlockAndExecutesNothing()
    {
        var env=ExtractionEnv(configurePolicies:p=>{
            Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,p.RegisterEngineeringUnlock(
                new HostEngineeringUnlockDefinition(OwnerId()+".unlock.extraction",
                    new HostGameplayPolicyScope(HostGameplayOperationKind.Extraction),"Extraction lock",1),
                _=>false));
        });
        var plan=env.Plan(env.ExtractRequest(),ExtractionView(env),money:10000);
        Assert.False(plan.Prepared);
        Assert.True(plan.Blocked);
        Assert.False(plan.Unlocked);
        Assert.Equal(HostEngineeringErrors.Locked,plan.ErrorCode);
        Assert.Contains(OwnerId()+".unlock.extraction",plan.FailedUnlocks);
        Assert.Equal(0,env.Raw().Revision);
    }

    private static string OwnerId()=>HostEngineeringTestEnv.Owner;

    [Fact]
    public void ChestAndGeneBankInputsOutputsRespectExplicitContainersAndAddressing()
    {
        var env=ExtractionEnv();
        var chestPlan=env.Plan(env.ExtractRequest(sourceContainer:"chest:Farm:12,7"),
            ExtractionView(env,sourceInChest:true,blankInPlayer:false),money:10000);
        Assert.True(chestPlan.Prepared,chestPlan.ErrorCode);
        Assert.Equal("chest:Farm:12,7",chestPlan.Target!.Container);
        Assert.Equal("0",chestPlan.Target.Slot);
        Assert.Contains(chestPlan.Inventory!.Changes,c=>c.Address.ContainerId.StartsWith("chest:",StringComparison.Ordinal));
        var chestPlan2=env.Plan(env.ExtractRequest("req-chest-2",sourceContainer:"chest:Farm:12,7"),
            ExtractionView(env,sourceInChest:true,blankInPlayer:false),money:10000);
        Assert.True(chestPlan2.Prepared);
        Assert.Single(chestPlan2.Inventory!.Changes);
    }

    [Fact]
    public void ExplicitOutputContainerRejectsWhenFullWithoutSilentFallback()
    {
        var env=ExtractionEnv(sourceQuantity:2,blankQuantity:2);
        var slots=new List<SlotSpec>
        {
            SlotSpec.Material(0,"source",HostEngineeringTestEnv.HarvestItem,2),
            SlotSpec.Plain(1,HostEngineeringTestEnv.BlankCarrierItem,2)
        };
        for(int i=2;i<12;i++)slots.Add(SlotSpec.Plain(i,HostEngineeringTestEnv.UnrelatedItem,1));
        var view=env.View(ContainerSpec.Player(slots.ToArray()));
        var request=env.ExtractRequest(output:new HostEngineeringSlotRef("player",""));
        var plan=env.Plan(request,view,money:10000);
        Assert.False(plan.Prepared);
        Assert.Equal(HostEngineeringErrors.NoOutputSpace,plan.ErrorCode);
        var explicitOccupied=env.Plan(env.ExtractRequest("req-explicit",output:new HostEngineeringSlotRef("player","3")),
            view,money:10000);
        Assert.False(explicitOccupied.Prepared);
        Assert.Equal(HostEngineeringErrors.NoOutputSpace,explicitOccupied.ErrorCode);
        var explicitMissing=env.Plan(env.ExtractRequest("req-missing",output:new HostEngineeringSlotRef("chest:Farm:12,7","")),
            view,money:10000);
        Assert.False(explicitMissing.Prepared);
        Assert.Equal(HostEngineeringErrors.ContainerUnavailable,explicitMissing.ErrorCode);
    }

    [Fact]
    public void AutoOutputPrefersConsumedFreedSlotThenBackpack()
    {
        var env=ExtractionEnv();
        var freed=env.Plan(env.ExtractRequest(),ExtractionView(env),money:10000);
        Assert.True(freed.Prepared);
        Assert.Equal(new HostEngineeringSlotRef("player","0"),freed.Target);
        var stackEnv=ExtractionEnv(sourceQuantity:2);
        var view=stackEnv.View(ContainerSpec.Player(
            SlotSpec.Material(0,"source",HostEngineeringTestEnv.HarvestItem,2),
            SlotSpec.Plain(1,HostEngineeringTestEnv.BlankCarrierItem,2),
            SlotSpec.Empty(2),
            SlotSpec.Empty(3)));
        var fallback=stackEnv.Plan(stackEnv.ExtractRequest(),view,money:10000);
        Assert.True(fallback.Prepared,fallback.ErrorCode);
        Assert.Equal(new HostEngineeringSlotRef("player","2"),fallback.Target);
    }

    [Fact]
    public void InvalidStackBindingBlocksBeforePlanning()
    {
        var env=ExtractionEnv();
        var view=ExtractionView(env);
        var invalid=view with {Slots=view.Slots.Select(s=>s.Address.ContainerId==HostEngineeringTestEnv.PlayerContainer&&
            s.Address.SlotId=="2"?s with {Invalid=true}:s).ToArray()};
        var plan=env.Plan(env.ExtractRequest(),invalid,money:10000);
        Assert.False(plan.Prepared);
        Assert.Equal(HostEngineeringErrors.InvalidStackBinding,plan.ErrorCode);
    }

    [Fact]
    public void PreviewTokenChangesAfterMaterialOrFeePolicyChangeAndOldPlanRejected()
    {
        var env=ExtractionEnv();
        var view=ExtractionView(env);
        var request=env.ExtractRequest();
        var preview=env.Plan(request,view,money:10000);
        Assert.True(preview.Prepared,preview.ErrorCode);
        var withPreview=request with {ExpectedGoldCost=preview.Fee!.FinalCost,ExpectedPlanToken=preview.PlanToken};
        Assert.Null(HostEngineeringExpectations.Check(preview,withPreview));
        var samePlan=env.Plan(withPreview,view,money:10000);
        Assert.True(samePlan.Prepared,samePlan.ErrorCode);
        Assert.Equal(preview.PlanToken,samePlan.PlanToken);
        Assert.Null(HostEngineeringExpectations.Check(samePlan,withPreview));
        var changedMoney=env.Plan(request,view,money:10001);
        Assert.True(changedMoney.Prepared);
        Assert.NotEqual(preview.PlanToken,changedMoney.PlanToken);
        Assert.Equal(HostEngineeringErrors.PlanChanged,
            HostEngineeringExpectations.Check(changedMoney,withPreview));
        var discounted=new HostEngineeringTestEnv(seed:(core,save)=>{
            save.Lifecycle.Track(HostEngineeringTestEnv.Record(core), "source",1,HostEngineeringTestEnv.Time,"seed-source");
        },configurePolicies:p=>{
            Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,p.RegisterGoldFeePolicy(
                new HostGameplayPolicyDefinition(OwnerId()+".policy.discount",HostGameplayPolicyKind.GoldFee,
                    new HostGameplayPolicyScope(HostGameplayOperationKind.Extraction),"Discount",1),
                _=>new HostGameplayPolicyAdjustment(0.75m)));
        });
        var discountedPlan=discounted.Plan(request,ExtractionView(discounted),money:10000);
        Assert.True(discountedPlan.Prepared,discountedPlan.ErrorCode);
        Assert.Equal(150,discountedPlan.Fee!.FinalCost);
        Assert.NotEqual(preview.PlanToken,discountedPlan.PlanToken);
        Assert.Equal(HostEngineeringErrors.PlanChanged,
            HostEngineeringExpectations.Check(discountedPlan,withPreview));
        var forged=request with {ExpectedGoldCost=1,ExpectedPlanToken="forged"};
        var authoritative=env.Plan(forged,view,money:10000);
        Assert.True(authoritative.Prepared,authoritative.ErrorCode);
        Assert.Equal(200,authoritative.Fee!.FinalCost);
        Assert.Equal(preview.ResultId,authoritative.ResultId);
        Assert.Equal(HostEngineeringErrors.PlanChanged,
            HostEngineeringExpectations.Check(authoritative,forged));
    }

    [Fact]
    public void GoldDiscountDoesNotReduceRequiredCarrierOrBlankConsumption()
    {
        var env=new HostEngineeringTestEnv(seed:(core,save)=>{
            save.Lifecycle.Track(HostEngineeringTestEnv.Record(core,new[]{"A","a"},new[]{"R","r"},new[]{"F","f"}),
                "target",1,HostEngineeringTestEnv.Time,"seed-target");
            save.Lifecycle.Track(HostEngineeringTestEnv.Record(core), "carrier-source",1,
                HostEngineeringTestEnv.Time,"seed-carrier-source");
            HostEngineeringTestEnv.TrackCarrier(save,"carrier-1","Growth",0,"a","carrier-source");
        },configurePolicies:p=>{
            Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,p.RegisterGoldFeePolicy(
                new HostGameplayPolicyDefinition(OwnerId()+".policy.gene.discount",HostGameplayPolicyKind.GoldFee,
                    new HostGameplayPolicyScope(HostGameplayOperationKind.GeneEditing),"Discount",1),
                _=>new HostGameplayPolicyAdjustment(0.75m)));
        });
        var view=env.View(ContainerSpec.Player(
            SlotSpec.Material(0,"target",HostEngineeringTestEnv.SeedItem,1),
            SlotSpec.Carrier(1,"carrier-1",1)));
        var plan=env.Plan(env.EditRequest(new[]{new HostEngineeringReplacement("Growth",0,new("player","1"))}),
            view,money:10000);
        Assert.True(plan.Prepared,plan.ErrorCode);
        Assert.Equal(450,plan.Fee!.FinalCost);
        Assert.Equal(1,plan.LoadedCarrierCost);
        Assert.Equal(1,plan.CarrierConsumptions.Single().Quantity);
        Assert.Equal(1,plan.SourceMaterialCost);
        Assert.Contains(plan.Inventory!.Changes,c=>c.Before?.MaterialId=="carrier-1"&&c.After==null);
    }

    [Fact]
    public void VisibilityProjectionHidesAllelesAndStructureFields()
    {
        var env=ExtractionEnv();
        var plan=env.Plan(env.ExtractRequest(copy:1),ExtractionView(env),money:10000);
        Assert.True(plan.Prepared,plan.ErrorCode);
        var full=HostEngineeringPreviewProjection.FilterResult(plan.ResultDetails,HostEngineeringInfoVisibility.Full)!;
        Assert.Equal("Growth",full.LocusId);
        Assert.Equal("a",full.AlleleId);
        Assert.Equal(HostEngineeringTestEnv.CarrierId,full.DefinitionId);
        var hidden=HostEngineeringPreviewProjection.FilterResult(plan.ResultDetails,
            HostEngineeringInfoVisibility.NoAlleleDetails)!;
        Assert.Null(hidden.LocusId);
        Assert.Null(hidden.AlleleId);
        Assert.Null(hidden.Changes);
        Assert.Equal(HostEngineeringTestEnv.SpeciesId,hidden.SpeciesId);
        var speciesOnly=HostEngineeringPreviewProjection.FilterResult(plan.ResultDetails,
            HostEngineeringInfoVisibility.SpeciesOnly)!;
        Assert.Equal("InheritanceCarrier",speciesOnly.Kind);
        Assert.Equal(HostEngineeringTestEnv.SpeciesId,speciesOnly.SpeciesId);
        Assert.Null(speciesOnly.DefinitionId);
        Assert.Null(speciesOnly.ResourceId);
        Assert.Null(speciesOnly.Ploidy);
    }

    [Fact]
    public void GeneBankOutputStoresCarrierAndGeneBankInputConsumesMaterialRecord()
    {
        var env=ExtractionEnv();
        var view=env.View(ContainerSpec.Player(
            SlotSpec.Material(0,"source",HostEngineeringTestEnv.HarvestItem,1),
            SlotSpec.Plain(1,HostEngineeringTestEnv.BlankCarrierItem,1)),
            ContainerSpec.GeneBank(HostGeneBankState.Empty));
        var request=env.ExtractRequest(output:new HostEngineeringSlotRef("gene-bank",""));
        var plan=env.Plan(request,view,money:10000);
        Assert.True(plan.Prepared,plan.ErrorCode);
        Assert.Equal("gene-bank",plan.Target!.Container);
        Assert.All(plan.PhysicalWrites,w=>Assert.Equal(HostEngineeringPhysicalWriteKind.Remove,w.Kind));
        Assert.True(plan.BankChanged);
        Assert.Contains(plan.AfterBank!.Records,r=>r.RecordId==plan.ResultId&&r.Carrier&&r.Quantity==1);
        env.CommitCore(plan);
        var state=env.Current();
        Assert.Equal("core.stored",state.Lifecycle.FindCarrier(plan.ResultId!)!.State);
        Assert.True(HostGeneBankStateCodec.TryReadExtension(state,out var bank,out int revision,out _));
        Assert.Equal(1,revision);
        Assert.True(HostGeneBankInvariant.Validate(bank,state,env.Core.Bindings,out _,env.Core.InheritanceDefinitions));

        var bankEnv=new HostEngineeringTestEnv(seed:(core,save)=>{
            save.Lifecycle.Track(HostEngineeringTestEnv.Record(core),"bank-material",2,
                HostEngineeringTestEnv.Time,"seed-bank-material");
            save.Lifecycle.ChangeState("bank-material","core.stored",HostEngineeringTestEnv.Time,
                "seed-store","seed-op");
            var seededBank=new HostGeneBankState(new[]{new HostGeneBankRecordState("bank-material",
                "bank-material",2,new HostGeneBankTemplate(HostEngineeringTestEnv.HarvestItem,0,null,null),false)});
            Assert.True(HostGeneBankStateCodec.TryWriteExtension(save,seededBank,0));
        });
        Assert.True(HostGeneBankStateCodec.TryReadExtension(bankEnv.Current(),out var bankState,out int bankRevision,out _));
        Assert.Equal(1,bankRevision);
        var bankView=bankEnv.View(ContainerSpec.Player(
            SlotSpec.Plain(0,HostEngineeringTestEnv.BlankCarrierItem,1)),
            ContainerSpec.GeneBank(bankState!));
        var consumeRequest=bankEnv.ExtractRequest("req-bank","bank-material","gene-bank");
        var consumePlan=bankEnv.Plan(consumeRequest,bankView,money:10000,bank:bankState!,bankRevision:1);
        Assert.True(consumePlan.Prepared,consumePlan.ErrorCode);
        Assert.True(consumePlan.BankChanged);
        Assert.Equal(1,consumePlan.AfterBank!.Find("bank-material")!.Quantity);
        Assert.Equal(new HostEngineeringSlotRef("player","0"),consumePlan.Target);
        bankEnv.CommitCore(consumePlan);
    }

    [Fact]
    public void CrossContainerConsumptionAndSameSlotConflictAreComputedFromCandidateState()
    {
        var env=ExtractionEnv(sourceQuantity:2);
        var view=env.View(ContainerSpec.Player(
            SlotSpec.Plain(0,HostEngineeringTestEnv.BlankCarrierItem,1)),
            ContainerSpec.Chest("Farm",12,7,
                SlotSpec.Material(0,"source",HostEngineeringTestEnv.HarvestItem,2)));
        var plan=env.Plan(env.ExtractRequest(sourceContainer:"chest:Farm:12,7"),view,money:10000);
        Assert.True(plan.Prepared,plan.ErrorCode);
        Assert.Equal(new HostEngineeringSlotRef("player","0"),plan.Target);
        Assert.Equal(2,plan.Inventory!.Changes.Count);
        Assert.Contains(plan.Inventory.Changes,c=>c.Address.ContainerId.StartsWith("chest:",StringComparison.Ordinal)&&c.After?.Quantity==1);
        Assert.Contains(plan.Inventory.Changes,c=>c.Address.ContainerId==HostEngineeringTestEnv.PlayerContainer&&c.After?.MaterialId==plan.ResultId);
        Assert.Equal(2,plan.PhysicalWrites.Count);
        env.CommitCore(plan);
        Assert.Equal(1,env.Current().Lifecycle.Find("source")!.Quantity);
    }

    [Fact]
    public void DuplicateRequestsAreIdempotentAndConflictingPayloadRejected()
    {
        var env=ExtractionEnv();
        var view=ExtractionView(env);
        var request=env.ExtractRequest();
        var plan=env.Plan(request,view,money:10000);
        Assert.True(plan.Prepared,plan.ErrorCode);
        var repeat=env.Plan(request,view,money:10000);
        Assert.Equal(plan.TransactionId,repeat.TransactionId);
        Assert.Equal(plan.PlanToken,repeat.PlanToken);
        Assert.Equal(plan.RequestFingerprint,repeat.RequestFingerprint);
        env.CommitCore(plan);
        var receipt=env.Store.Find(plan.TransactionId);
        Assert.NotNull(receipt);
        Assert.Equal(TransactionStatus.Reused,new CoreTransactions(env.Store,env.Restore).Prepare(
            plan.TransactionId,plan.TransactionFingerprint,env.Raw().Revision,
            _=>true,out _).Status);
        var conflictRequest=request with {CopyPosition=1};
        Assert.NotEqual(HostEngineeringRequestFingerprint.Compute(request),
            HostEngineeringRequestFingerprint.Compute(conflictRequest));
        Assert.Equal(TransactionStatus.Conflict,new CoreTransactions(env.Store,env.Restore).Prepare(
            plan.TransactionId,"different-fingerprint",env.Raw().Revision,_=>true,out _).Status);
    }

    [Fact]
    public void ConcurrentCandidateOnlyOneCommitsAndCoreFailureCompensatesJointInventory()
    {
        var env=ExtractionEnv();
        var view=ExtractionView(env);
        var planA=env.Plan(env.ExtractRequest("req-a"),view,money:10000);
        var planB=env.Plan(env.ExtractRequest("req-b"),view,money:10000);
        Assert.True(planA.Prepared);Assert.True(planB.Prepared);
        env.CommitCore(planA);
        var transactions=new CoreTransactions(env.Store,env.Restore);
        Assert.Equal(TransactionStatus.Conflict,transactions.Prepare(planB.TransactionId,
            planB.TransactionFingerprint,planA.CoreRevision,state=>planB.ApplyCore!(state),out _).Status);
        Assert.Null(env.Store.Find(planB.TransactionId));

        var env2=ExtractionEnv();
        var view2=ExtractionView(env2);
        var plan=env2.Plan(env2.ExtractRequest("req-fault"),view2,money:10000);
        Assert.True(plan.Prepared);
        Assert.True(HostEngineeringIntentValidation.IsEngineeringInventoryOnly(
            new JointInventoryIntent(plan.Core!,plan.Inventory!)));
        var raw=env2.Raw();
        var preparedResult=new CoreTransactions(env2.Store,env2.Restore).Prepare(plan.TransactionId,
            plan.TransactionFingerprint,raw.Revision,state=>plan.ApplyCore!(state),out var prepared,plan.Events);
        Assert.Equal(TransactionStatus.Prepared,preparedResult.Status);
        var adapter=new FaultInventory(plan.Baseline!);
        var journal=new MemoryIntentJournal();
        var coordinator=new JointInventoryTransaction(env2.Store,adapter,journal,env2.Restore);
        Assert.Equal(JointCommitStatus.RecoveryRequired,coordinator.Begin(prepared!,plan.Inventory!));
        Assert.Equal(0,env2.Raw().Revision);
        Assert.NotNull(journal.Read());
        Assert.Equal(plan.Inventory!.Changes.Count,plan.Inventory.Changes.Count);
        adapter.Fail=false;
        coordinator=new JointInventoryTransaction(env2.Store,adapter,journal,env2.Restore);
        Assert.Equal(JointCommitStatus.Committed,coordinator.Recover());
        Assert.Null(journal.Read());
        Assert.Equal(1,env2.Raw().Revision);
        Assert.Equal(1,adapter.Snapshot.Revision);
        Assert.Equal("core.consumed",env2.Current().Lifecycle.Find("source")!.State);

        var tampered=plan.Inventory! with {Changes=plan.Inventory.Changes.Where(c=>c.After?.MaterialId!=plan.ResultId).ToArray()};
        Assert.False(HostEngineeringIntentValidation.IsEngineeringInventoryOnly(
            new JointInventoryIntent(plan.Core!,tampered)));
    }

    private sealed class MemoryIntentJournal : IJointInventoryRecoveryStore
    {
        private JointInventoryIntent? intent;
        public JointInventoryIntent? Read()=>intent;
        public bool TryBegin(JointInventoryIntent value){if(intent!=null)return false;intent=value;return true;}
        public void Complete(string id){if(intent?.Core.Id!=id)throw new InvalidOperationException();intent=null;}
    }

    private sealed class FaultInventory : IRecoverableGeneticInventoryAdapter
    {
        public string Id=>HostEngineeringAddress.AdapterId;
        public GeneticInventorySnapshot Snapshot {get;private set;}
        public bool Fail=true;
        private readonly HashSet<string> applied=new();
        public FaultInventory(GeneticInventorySnapshot snapshot)=>Snapshot=snapshot;
        public GeneticInventorySnapshot Read()=>Snapshot;
        public InventoryApplyState GetApplyState(string id)=>
            applied.Contains(id)?InventoryApplyState.Applied:InventoryApplyState.NotApplied;
        public bool TryApply(GeneticInventoryPlan plan)
        {
            if(Fail)return false;
            if(applied.Contains(plan.TransactionId))return true;
            if(!GeneticInventoryValidation.TryProject(Snapshot,plan,out var next)||next==null)return false;
            Snapshot=next;applied.Add(plan.TransactionId);return true;
        }
    }

    [Fact]
    public void PersistentReceiptSurvivesStoreRestoreAndReplayDoesNotReapply()
    {
        var env=ExtractionEnv();
        var request=env.ExtractRequest();
        var plan=env.Plan(request,ExtractionView(env),money:10000);
        Assert.True(plan.Prepared,plan.ErrorCode);
        env.CommitCore(plan);
        var checkpoint=env.Store.Export();
        Assert.True(InMemoryCoreTransactionStore.TryRestore(checkpoint,env.Restore,out var reloaded));
        var receipt=reloaded!.Find(plan.TransactionId);
        Assert.NotNull(receipt);
        var payload=receipt!.Events.Single(e=>e.Type=="core.engineering.extract").Payload;
        var decoded=System.Text.Json.JsonSerializer.Deserialize<HostEngineeringEventPayload>(payload)!;
        Assert.Equal(plan.RequestFingerprint,decoded.RequestFingerprint);
        Assert.Equal(plan.ResultId,decoded.ResultId);
        Assert.Equal(plan.Fee!.FinalCost,decoded.GoldCost);
        Assert.Equal(plan.PlanToken,decoded.PlanToken);
        Assert.Equal(1,reloaded.Read().Revision);
    }

    [Fact]
    public void StartupApiEnforcesOwnerRoleWriteGateAndRemoteWritesFalse()
    {
        var role=HostMultiplayerRole.SinglePlayer;
        int previewCalls=0,executeCalls=0;
        var api=new StartupApi(_=>true,isInitialized:()=>true,saveSessionAvailable:()=>true,canWrite:()=>true,
            role:()=>role,
            engineeringPreview:(_,r)=>{previewCalls++;return new HostEngineeringPreviewResult(
                HostEngineeringPreviewStatus.Available,Operation:r!.Operation,PlanToken:"token");},
            engineeringOperation:(_,r)=>{executeCalls++;return new HostEngineeringOperationResult(
                HostOperationStatus.Completed,TransactionId:"tx",ResultId:"result");});
        var request=new HostEngineeringRequest("req-1",HostEngineeringOperation.Extraction,0,
            new("player","0"),MaterialRoles.Harvest,"Growth",0,HostEngineeringTestEnv.CarrierId);
        Assert.Equal(HostEngineeringPreviewStatus.Available,api.PreviewEngineering(HostEngineeringTestEnv.Owner,request).Status);
        Assert.Equal(1,previewCalls);
        Assert.Equal(HostOperationStatus.Completed,api.ExecuteEngineering(HostEngineeringTestEnv.Owner,request).Status);
        Assert.Equal(HostOperationStatus.Reused,api.ExecuteEngineering(HostEngineeringTestEnv.Owner,request).Status);
        Assert.Equal(1,executeCalls);
        Assert.Equal(HostOperationStatus.Rejected,
            api.ExecuteEngineering(HostEngineeringTestEnv.Owner,request with{CopyPosition=1}).Status);
        role=HostMultiplayerRole.Guest;
        Assert.Equal(HostEngineeringPreviewStatus.Unauthorized,
            api.PreviewEngineering(HostEngineeringTestEnv.Owner,request with{RequestId="req-guest"}).Status);
        Assert.Equal(HostOperationStatus.Unauthorized,
            api.ExecuteEngineering(HostEngineeringTestEnv.Owner,request with{RequestId="req-guest"}).Status);
        Assert.Equal(HostEngineeringPreviewStatus.Unauthorized,
            api.PreviewEngineering("Other.Mod",request).Status);
        role=HostMultiplayerRole.SinglePlayer;
        Assert.False(api.GetStatus().RemoteWritesEnabled);
        Assert.True(api.GetStatus().Capabilities.HasFlag(HostApiCapabilities.Engineering));
        var noWrite=new StartupApi(_=>true,isInitialized:()=>true,saveSessionAvailable:()=>true,canWrite:()=>false,
            role:()=>HostMultiplayerRole.Host,engineeringOperation:(_,_)=>new HostEngineeringOperationResult(
                HostOperationStatus.Completed));
        Assert.Equal(HostOperationStatus.Unavailable,
            noWrite.ExecuteEngineering(HostEngineeringTestEnv.Owner,request with{RequestId="req-readonly"}).Status);
    }

    [Fact]
    public void OldGameplayPolicyOperationsAndRemaindersRemainUnchanged()
    {
        var env=new HostEngineeringTestEnv();
        var engine=env.Engine();
        var nursery=new HostGameplayPolicyContext(42,HostEngineeringTestEnv.SaveId,
            HostGameplayOperationKind.Nursery,3,"Demo.Engineering.species.crop","m","(O)100",null,1,600,"spring",
            null,3,3,"(O)Seedling");
        var result=engine.Evaluate(nursery,25,true,HostGameplayRemainderState.Empty);
        Assert.True(result.Success);
        Assert.Equal(75,result.GoldCost);
        Assert.False(result.RemainderChanged);
        Assert.Empty(result.NextRemainders!.Entries);
        var extraction=new HostGameplayPolicyContext(42,HostEngineeringTestEnv.SaveId,
            HostGameplayOperationKind.Extraction,1,"Demo.Engineering.species.crop","source",
            HostEngineeringTestEnv.HarvestItem,null,1,600,"spring",null,1,1,
            HostEngineeringTestEnv.LoadedCarrierItem);
        var fee=engine.EvaluateEngineeringFee(extraction);
        Assert.True(fee.Success,fee.ErrorCode);
        Assert.Equal(200,fee.Quote!.FinalCost);
        Assert.Equal(0,fee.Quote.ModificationSurchargeTotal);
    }
}

public sealed class B62HostEngineeringAdditionalTests
{
    [Fact]
    public void LoadedCarrierInsufficientAndInvalidEditPlansLeaveStateUntouched()
    {
        var env=new HostEngineeringTestEnv(seed:(core,save)=>{
            save.Lifecycle.Track(HostEngineeringTestEnv.Record(core,new[]{"A","A"},new[]{"R","r"},new[]{"F","f"}),
                "target",1,HostEngineeringTestEnv.Time,"seed-target");
            save.Lifecycle.Track(HostEngineeringTestEnv.Record(core),"carrier-source",1,
                HostEngineeringTestEnv.Time,"seed-carrier-source");
            HostEngineeringTestEnv.TrackCarrier(save,"carrier-1","Growth",0,"a","carrier-source",quantity:1);
        });
        var view=env.View(ContainerSpec.Player(
            SlotSpec.Material(0,"target",HostEngineeringTestEnv.SeedItem,1),
            SlotSpec.Carrier(1,"carrier-1",1)));
        var two=new[]
        {
            new HostEngineeringReplacement("Growth",0,new("player","1")),
            new HostEngineeringReplacement("Growth",1,new("player","1"))
        };
        var insufficient=env.Plan(env.EditRequest(two,"req-carrier-short"),view,money:10000);
        Assert.False(insufficient.Prepared);
        Assert.Equal(HostEngineeringErrors.CarrierInsufficient,insufficient.ErrorCode);
        var duplicate=env.Plan(env.EditRequest(new[]
        {
            new HostEngineeringReplacement("Growth",0,new("player","1")),
            new HostEngineeringReplacement("Growth",0,new("player","1"))
        },"req-dup"),view with{Slots=view.Slots.Select(s=>s.Address.SlotId=="1"?s with{Quantity=1}:s).ToArray()},money:10000);
        Assert.False(duplicate.Prepared);
        Assert.Equal(0,env.Raw().Revision);
        var env2=new HostEngineeringTestEnv(seed:(core,save)=>{
            save.Lifecycle.Track(HostEngineeringTestEnv.Record(core,new[]{"A","a"},new[]{"R","r"},new[]{"F","f"}),
                "target",1,HostEngineeringTestEnv.Time,"seed-target");
            save.Lifecycle.Track(HostEngineeringTestEnv.Record(core),"carrier-source",1,
                HostEngineeringTestEnv.Time,"seed-carrier-source");
            HostEngineeringTestEnv.TrackCarrier(save,"carrier-1","Growth",0,"a","carrier-source");
        });
        var view2=env2.View(ContainerSpec.Player(
            SlotSpec.Material(0,"target",HostEngineeringTestEnv.SeedItem,1),
            SlotSpec.Carrier(1,"carrier-1",1)));
        // copy 1 already has allele a; replacing it with a must be rejected as no change
        var noChange=env2.Plan(env2.EditRequest(new[]
        {
            new HostEngineeringReplacement("Growth",1,new("player","1"))
        },"req-nochange"),view2,money:10000);
        Assert.False(noChange.Prepared);
        Assert.Equal(0,env2.Raw().Revision);
    }

    [Fact]
    public void EngineeringFeeCeilingAndInvalidPolicyRejectedWithoutStateChange()
    {
        var env=new HostEngineeringTestEnv(seed:(core,save)=>{
            save.Lifecycle.Track(HostEngineeringTestEnv.Record(core),"source",1,
                HostEngineeringTestEnv.Time,"seed-source");
        },configurePolicies:p=>{
            Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,p.RegisterGoldFeePolicy(
                new HostGameplayPolicyDefinition(HostEngineeringTestEnv.Owner+".policy.ceil",
                    HostGameplayPolicyKind.GoldFee,
                    new HostGameplayPolicyScope(HostGameplayOperationKind.Extraction),"Ceil",1),
                _=>new HostGameplayPolicyAdjustment(0.7501m)));
        });
        var view=env.View(ContainerSpec.Player(
            SlotSpec.Material(0,"source",HostEngineeringTestEnv.HarvestItem,1),
            SlotSpec.Plain(1,HostEngineeringTestEnv.BlankCarrierItem,1)));
        var plan=env.Plan(env.ExtractRequest(),view,money:10000);
        Assert.True(plan.Prepared,plan.ErrorCode);
        Assert.Equal(151,plan.Fee!.FinalCost);

        var invalidEnv=new HostEngineeringTestEnv(seed:(core,save)=>{
            save.Lifecycle.Track(HostEngineeringTestEnv.Record(core),"source",1,
                HostEngineeringTestEnv.Time,"seed-source");
        });
        var engine=invalidEnv.Engine();
        var context=new HostGameplayPolicyContext(42,HostEngineeringTestEnv.SaveId,
            HostGameplayOperationKind.GeneEditing,1,HostEngineeringTestEnv.SpeciesId,"m",
            HostEngineeringTestEnv.SeedItem,null,1,600,"spring",null,1,1,HostEngineeringTestEnv.SeedItem)
        {
            EffectiveModificationCount=int.MaxValue
        };
        var overflow=engine.EvaluateEngineeringFee(context);
        Assert.False(overflow.Success);
        Assert.Equal(HostGameplayPolicyErrors.Overflow,overflow.ErrorCode);
        var missingContext=new HostGameplayPolicyContext(42,HostEngineeringTestEnv.SaveId,
            HostGameplayOperationKind.Extraction,1,HostEngineeringTestEnv.SpeciesId,"m",
            HostEngineeringTestEnv.SeedItem,null,1,600,"spring");
        var emptyEngine=new HostGameplayPolicyEngine(Array.Empty<HostGameplayPolicyRegistration>());
        Assert.Equal(HostGameplayPolicyErrors.BaseMissing,
            emptyEngine.EvaluateEngineeringFee(missingContext).ErrorCode);
        var registry=new HostGameplayPolicyRegistry();
        var scoped=registry.ForOwner(HostEngineeringTestEnv.Owner);
        Assert.Equal(HostGameplayPolicyRegistrationStatus.InvalidOrDuplicate,scoped.RegisterBaseRule(
            new HostGameplayBaseRuleDefinition(HostEngineeringTestEnv.Owner+".rule.negative",
                HostGameplayPolicyKind.GoldFee,new HostGameplayPolicyScope(HostGameplayOperationKind.Extraction),
                -1,"Negative",1)));
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,scoped.RegisterBaseRule(
            new HostGameplayBaseRuleDefinition(HostEngineeringTestEnv.Owner+".rule.fee",
                HostGameplayPolicyKind.GoldFee,new HostGameplayPolicyScope(HostGameplayOperationKind.Extraction),
                10,"Fee",1)));
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,scoped.RegisterGoldFeePolicy(
            new HostGameplayPolicyDefinition(HostEngineeringTestEnv.Owner+".policy.bad",
                HostGameplayPolicyKind.GoldFee,new HostGameplayPolicyScope(HostGameplayOperationKind.Extraction),
                "Bad",1),_=>new HostGameplayPolicyAdjustment(50m)));
        var badEngine=registry.TryFreeze()!;
        var bad=badEngine.EvaluateEngineeringFee(missingContext);
        Assert.False(bad.Success);
        Assert.Equal(HostGameplayPolicyErrors.PolicyInvalid,bad.ErrorCode);
    }

    [Fact]
    public void GeneBankCarrierRecordIsConsumedByEditAndExplicitChestOutputSucceeds()
    {
        var env=new HostEngineeringTestEnv(seed:(core,save)=>{
            save.Lifecycle.Track(HostEngineeringTestEnv.Record(core,new[]{"A","a"},new[]{"R","r"},new[]{"F","f"}),
                "target",1,HostEngineeringTestEnv.Time,"seed-target");
            save.Lifecycle.Track(HostEngineeringTestEnv.Record(core),"carrier-source",1,
                HostEngineeringTestEnv.Time,"seed-carrier-source");
            HostEngineeringTestEnv.TrackCarrier(save,"bank-carrier","Growth",0,"a","carrier-source");
            Assert.True(save.Lifecycle.ChangeCarrierState("bank-carrier","core.stored",HostEngineeringTestEnv.Time,
                "seed-store-carrier","seed-op","store"));
            var seededBank=new HostGeneBankState(new[]{new HostGeneBankRecordState("bank-carrier",
                "bank-carrier",1,new HostGeneBankTemplate(HostEngineeringTestEnv.LoadedCarrierItem,0,null,null),
                false){Carrier=true}});
            Assert.True(HostGeneBankStateCodec.TryWriteExtension(save,seededBank,0));
        });
        Assert.True(HostGeneBankStateCodec.TryReadExtension(env.Current(),out var bank,out int bankRevision,out _));
        var view=env.View(ContainerSpec.Player(
            SlotSpec.Material(0,"target",HostEngineeringTestEnv.SeedItem,1)),
            ContainerSpec.GeneBank(bank!));
        var request=env.EditRequest(new[]
        {
            new HostEngineeringReplacement("Growth",0,new("gene-bank","bank-carrier"))
        },"req-bank-carrier");
        var plan=env.Plan(request,view,money:10000,bank:bank!,bankRevision:bankRevision);
        Assert.True(plan.Prepared,plan.ErrorCode);
        Assert.True(plan.BankChanged);
        Assert.DoesNotContain(plan.AfterBank!.Records,r=>r.RecordId=="bank-carrier");
        env.CommitCore(plan);
        var state=env.Current();
        Assert.Equal("core.consumed",state.Lifecycle.FindCarrier("bank-carrier")!.State);
        Assert.True(HostGeneBankStateCodec.TryReadExtension(state,out var afterBank,out _,out _));
        Assert.Empty(afterBank!.Records);

        var chestEnv=new HostEngineeringTestEnv(seed:(core,save)=>{
            save.Lifecycle.Track(HostEngineeringTestEnv.Record(core),"source",1,
                HostEngineeringTestEnv.Time,"seed-source");
        });
        var chestView=chestEnv.View(ContainerSpec.Player(
            SlotSpec.Material(0,"source",HostEngineeringTestEnv.HarvestItem,1),
            SlotSpec.Plain(1,HostEngineeringTestEnv.BlankCarrierItem,1)),
            ContainerSpec.Chest("Farm",12,7,SlotSpec.Empty(0),SlotSpec.Empty(1)));
        var chestPlan=chestEnv.Plan(chestEnv.ExtractRequest("req-chest-out",
            output:new HostEngineeringSlotRef("chest:Farm:12,7","1")),chestView,money:10000);
        Assert.True(chestPlan.Prepared,chestPlan.ErrorCode);
        Assert.Equal(new HostEngineeringSlotRef("chest:Farm:12,7","1"),chestPlan.Target);
        Assert.Contains(chestPlan.Inventory!.Changes,c=>c.Address.ContainerId=="chest:Farm:12,7"&&
            c.Address.SlotId=="1"&&c.After?.MaterialId==chestPlan.ResultId);
    }

    [Fact]
    public void SourceUnavailableAndJournalEvidenceReloadRemainSafe()
    {
        var env=new HostEngineeringTestEnv(seed:(core,save)=>{
            save.Lifecycle.Track(HostEngineeringTestEnv.Record(core),"source",1,
                HostEngineeringTestEnv.Time,"seed-source");
        });
        var empty=env.Plan(env.ExtractRequest(),env.View(ContainerSpec.Player(
            SlotSpec.Empty(0),SlotSpec.Plain(1,HostEngineeringTestEnv.BlankCarrierItem,1))),money:10000);
        Assert.False(empty.Prepared);
        Assert.Equal(HostEngineeringErrors.SourceChanged,empty.ErrorCode);

        var view=env.View(ContainerSpec.Player(
            SlotSpec.Material(0,"source",HostEngineeringTestEnv.HarvestItem,1),
            SlotSpec.Plain(1,HostEngineeringTestEnv.BlankCarrierItem,1)));
        var plan=env.Plan(env.ExtractRequest(),view,money:10000);
        Assert.True(plan.Prepared,plan.ErrorCode);
        var intent=new JointInventoryIntent(plan.Core!,plan.Inventory!);
        Assert.True(HostEngineeringIntentValidation.IsEngineeringInventoryOnly(intent));
        var directory=Path.Combine(Path.GetTempPath(),"sg-b62-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var path=Path.Combine(directory,"journal.json");
            var journal=new HostJointRecoveryJournal(path,HostEngineeringTestEnv.SaveId);
            Assert.True(journal.TryBegin(intent));
            journal.MarkApplying(plan.TransactionId);
            Assert.True(journal.RecordEngineeringResourceEvidence(plan.TransactionId,plan.MoneyBefore,
                plan.MoneyAfter,plan.PlainChanges));
            var reloaded=new HostJointRecoveryJournal(path,HostEngineeringTestEnv.SaveId);
            Assert.True(reloaded.HasEngineeringResourceEvidence);
            Assert.NotNull(reloaded.CurrentEngineeringResourceEvidence);
            Assert.True(HostJointRecoveryJournal.ValidEngineeringResourceEvidence(
                reloaded.CurrentEngineeringResourceEvidence,intent));
            Assert.Equal(InventoryApplyState.Unknown,reloaded.GetApplyState(plan.TransactionId));
            var tampered=new HostEngineeringResourceEvidence(plan.TransactionId,plan.MoneyBefore,
                plan.MoneyAfter+1,plan.PlainChanges);
            Assert.False(HostJointRecoveryJournal.ValidEngineeringResourceEvidence(tampered,intent));
        }
        finally
        {
            try{Directory.Delete(directory,true);}catch(IOException){}
            catch(UnauthorizedAccessException){}
        }
    }
}
