using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Host;
using Xunit;

namespace StardewGenetics.Production.Tests;

public sealed class B3GeneBankPlannerTests
{
    private static (GeneBankTestEnv Env,HostGeneBankTemplate Template,GeneticInventorySlot Slot)
        OneMaterial(int quantity=5,HostGeneBankTemplate? template=null,string family="family-a")
    {
        var templateValue=template??new GeneBankTestEnv().SeedTemplate(2,new HostGeneBankColor(11,22,33),
            new[]{new KeyValuePair<string,string>("note","preserved")});
        var env=new GeneBankTestEnv(maxStack:10,seed:(core,save)=>
        {
            var record=core.InitialMaterials.Create(GeneBankTestEnv.SpeciesId) with
            {
                MaterialId=null,
                Lineage=new LineageReference(family,null,null,LineageStatus.Unknown)
            };
            save.Lifecycle.Track(record,"mat-a",quantity,GeneBankTestEnv.Time,"e0");
        });
        var slot=new GeneticInventorySlot(env.PlayerSlot(0),"mat-a",quantity);
        return (env,templateValue,slot);
    }

    private static HostGeneBankPlanOutcome DepositWhole(GeneBankTestEnv env,GeneticInventorySlot slot,
        HostGeneBankTemplate template,string prefix="dep")
    {
        var (_,bankRevision)=env.Bank();
        return env.DepositWhole(slot.Address.SlotId=="0"?int.Parse(slot.Address.SlotId):0,slot.MaterialId,
            slot.Quantity,template,prefix,env.Store.Read().Revision,bankRevision);
    }

    [Fact]
    public void DepositWholeStackPreservesMaterialIdentityTemplateAndQuantity()
    {
        var (env,template,slot)=OneMaterial(5);
        var (beforeBank,bankRevision)=env.Bank();
        Assert.Empty(beforeBank.Records);
        var outcome=DepositWhole(env,slot,template);
        Assert.Equal(HostGeneBankPlanStatus.Prepared,outcome.Status);
        Assert.Equal(2,outcome.Inventory!.Changes.Count);
        Assert.Equal(HostGeneBankPlanStatus.Prepared,outcome.Status);
        env.Commit(outcome);

        var state=env.Current();
        var material=state.Lifecycle.Find("mat-a")!;
        Assert.Equal("core.stored",material.State);
        Assert.Equal(5,material.Quantity);
        var (bank,revision)=env.Bank();
        var record=Assert.Single(bank.Records);
        Assert.Equal("mat-a",record.RecordId);
        Assert.Equal("mat-a",record.MaterialId);
        Assert.Equal(5,record.Quantity);
        Assert.False(record.Protected);
        Assert.Equal(template,record.Template);
        Assert.Equal(new HostGeneBankColor(11,22,33),record.Template.Color);
        Assert.Equal("preserved",record.Template.ModData.Single(pair=>pair.Key=="note").Value);
        Assert.Equal(bankRevision+1,revision);
        Assert.Equal(1,env.Store.Read().Revision);
        var receipt=Assert.Single(env.Store.Export().Receipts);
        Assert.Equal("core.gene_bank.deposit",receipt.Events[0].Type);
        Assert.Equal("mat-a",receipt.Events[0].SubjectId);
        Assert.True(HostGeneBankInvariant.Validate(bank,state,env.Core.Bindings,out _));
        var projectedSlot=Assert.Single(outcome.Projected!.Slots);
        Assert.Equal(HostGeneBankAddress.Create("mat-a"),projectedSlot.Address);
        Assert.Equal("mat-a",projectedSlot.MaterialId);
        Assert.Equal(5,projectedSlot.Quantity);
    }

    [Fact]
    public void DepositPartialStackSplitsNewStoredBatchAndKeepsRemainingPhysicalIdentity()
    {
        var (env,template,slot)=OneMaterial(10);
        var (_,bankRevision)=env.Bank();
        var ids=env.Ids("dep-part");
        var request=env.DepositRequest(0,3,"mat-a",10,0,bankRevision);
        var outcome=env.Planner().PlanDeposit(request,env.Source(slot,template),env.Snapshot(slot),ids,
            GeneBankTestEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.Prepared,outcome.Status);
        var changes=outcome.Inventory!.Changes;
        Assert.Equal(2,changes.Count);
        Assert.Equal(7,changes[0].After!.Quantity);
        Assert.Equal("mat-a",changes[0].After!.MaterialId);
        Assert.Equal(ids.NewMaterialId,changes[1].After!.MaterialId);
        Assert.Equal(3,changes[1].After!.Quantity);
        env.Commit(outcome);

        var state=env.Current();
        var source=state.Lifecycle.Find("mat-a")!;
        var child=state.Lifecycle.Find(ids.NewMaterialId)!;
        Assert.Equal("core.active",source.State);
        Assert.Equal(7,source.Quantity);
        Assert.Equal("core.stored",child.State);
        Assert.Equal(3,child.Quantity);
        Assert.NotNull(state.Lifecycle.FindBatchOrigin(ids.NewMaterialId));
        var (bank,_)=env.Bank();
        var record=Assert.Single(bank.Records);
        Assert.Equal(ids.NewMaterialId,record.RecordId);
        Assert.Equal(ids.NewMaterialId,record.MaterialId);
        Assert.Equal(3,record.Quantity);
        Assert.Equal(template,record.Template);
        Assert.Equal(10,source.Quantity+child.Quantity);
    }

    [Fact]
    public void DepositValidatesRequestRevisionSourceAndTemplate()
    {
        var (env,template,slot)=OneMaterial(5);
        var (_,bankRevision)=env.Bank();
        var planner=env.Planner();
        var source=env.Source(slot,template);
        var baseline=env.Snapshot(slot);

        Assert.Equal("host.bank.stale",planner.PlanDeposit(
            env.DepositRequest(0,5,"mat-a",5,1,bankRevision),source,baseline,env.Ids("a"),GeneBankTestEnv.Time).ErrorCode);
        Assert.Equal("host.bank.stale",planner.PlanDeposit(
            env.DepositRequest(0,5,"mat-a",5,0,bankRevision+1),source,baseline,env.Ids("a"),GeneBankTestEnv.Time).ErrorCode);
        Assert.Equal("host.bank.source_changed",planner.PlanDeposit(
            env.DepositRequest(0,5,"other",5,0,bankRevision),source,baseline,env.Ids("a"),GeneBankTestEnv.Time).ErrorCode);
        Assert.Equal("host.bank.source_changed",planner.PlanDeposit(
            env.DepositRequest(0,5,"mat-a",4,0,bankRevision),source,baseline,env.Ids("a"),GeneBankTestEnv.Time).ErrorCode);
        Assert.Equal("host.bank.invalid_quantity",planner.PlanDeposit(
            env.DepositRequest(0,6,"mat-a",5,0,bankRevision),source,baseline,env.Ids("a"),GeneBankTestEnv.Time).ErrorCode);
        Assert.Equal(HostOperationStatus.InvalidRequest,planner.PlanDeposit(
            env.DepositRequest(0,0,"mat-a",5,0,bankRevision),source,baseline,env.Ids("a"),GeneBankTestEnv.Time).OperationStatus);
        Assert.Equal("host.bank.unsupported_item",planner.PlanDeposit(
            env.DepositRequest(0,5,"mat-a",5,0,bankRevision),source with
            {
                Template=new HostGeneBankTemplate("(O)999",0,null,null)
            },baseline,env.Ids("a"),GeneBankTestEnv.Time).ErrorCode);
        Assert.Equal("host.bank.unsupported_item",planner.PlanDeposit(
            env.DepositRequest(0,5,"mat-a",5,0,bankRevision),source with {PhysicalFingerprint="bad"},baseline,
            env.Ids("a"),GeneBankTestEnv.Time).ErrorCode);
        Assert.Equal("host.bank.source_changed",planner.PlanDeposit(
            env.DepositRequest(0,5,"mat-a",5,0,bankRevision),source with
            {
                BindingRaw=MaterialBindingCodec.Encode(new MaterialBinding(1,"other-save","mat-a"))
            },baseline,env.Ids("a"),GeneBankTestEnv.Time).ErrorCode);
        Assert.Equal("host.bank.source_changed",planner.PlanDeposit(
            env.DepositRequest(0,5,"mat-a",5,0,bankRevision),source with {BindingRaw="not-json"},
            baseline,env.Ids("a"),GeneBankTestEnv.Time).ErrorCode);
        Assert.Equal("host.bank.invalid_quantity",planner.PlanDeposit(
            env.DepositRequest(0,5,"mat-a",5,0,bankRevision),source with {MaximumStack=4},
            baseline,env.Ids("a"),GeneBankTestEnv.Time).ErrorCode);
        Assert.Equal("host.bank.plan_invalid",planner.PlanDeposit(
            env.DepositRequest(0,5,"mat-a",5,0,bankRevision),source,
            new GeneticInventorySnapshot(HostGeneBank.AdapterId,0,new[]
            {
                slot,
                new GeneticInventorySlot(HostGeneBankAddress.Create("ghost"),"ghost",1)
            }),env.Ids("a"),GeneBankTestEnv.Time).ErrorCode);
        Assert.Equal("host.bank.plan_invalid",planner.PlanDeposit(
            env.DepositRequest(0,3,"mat-a",5,0,bankRevision),source,baseline,
            env.Ids("a") with {NewMaterialId="mat-a"},GeneBankTestEnv.Time).ErrorCode);
        Assert.Equal(HostOperationStatus.InvalidRequest,planner.PlanDeposit(
            env.DepositRequest(0,3,"mat-a",5,0,bankRevision) with {TargetSlot=1},source,baseline,
            env.Ids("a"),GeneBankTestEnv.Time).OperationStatus);
        Assert.Equal(0,env.Store.Read().Revision);
    }

    [Fact]
    public void DepositRejectsStoredInactiveOrForeignBindingSource()
    {
        var template=new HostGeneBankTemplate("(O)100",0,null,null);
        var env=new GeneBankTestEnv(maxStack:10,seed:(core,save)=>
        {
            var record=core.InitialMaterials.Create(GeneBankTestEnv.SpeciesId) with {MaterialId=null};
            save.Lifecycle.Track(record,"mat-a",5,GeneBankTestEnv.Time,"e0");
            Assert.True(save.Lifecycle.ChangeState("mat-a","core.consumed",new GeneticTime("game:gb",11),"e1","test"));
        });
        var slot=new GeneticInventorySlot(env.PlayerSlot(0),"mat-a",5);
        var outcome=env.DepositWhole(0,"mat-a",5,template,"dep",0,0);
        Assert.Equal("host.bank.source_changed",outcome.ErrorCode);

        var invalidEnv=new GeneBankTestEnv(maxStack:10,seed:(core,save)=>
        {
            var record=core.InitialMaterials.Create(GeneBankTestEnv.SpeciesId) with {MaterialId=null};
            save.Lifecycle.Track(record,"mat-a",5,GeneBankTestEnv.Time,"e0");
        });
        var binding=MaterialBindingCodec.Encode(new MaterialBinding(1,GeneBankTestEnv.SaveId,"mat-a"));
        var wrongSave=new GeneticInventorySlot(invalidEnv.PlayerSlot(0),"mat-a",5);
        var result=invalidEnv.Planner().PlanDeposit(invalidEnv.DepositRequest(0,5,"mat-a",5,0,0),
            invalidEnv.Source(wrongSave,template) with {BindingRaw="bad"},invalidEnv.Snapshot(wrongSave),
            invalidEnv.Ids("bad"),GeneBankTestEnv.Time);
        Assert.Equal("host.bank.source_changed",result.ErrorCode);
        Assert.NotEmpty(binding);
        Assert.Equal(5,slot.Quantity);
    }

    private static (GeneBankTestEnv Env,GeneticInventorySlot BankSlot) SetupBankRecord(
        string materialId="mat-a",int quantity=5,HostGeneBankTemplate? template=null,string family="family-a")
    {
        var templateValue=template??new GeneBankTestEnv().SeedTemplate();
        var env=new GeneBankTestEnv(maxStack:10,seed:(core,save)=>
        {
            var record=core.InitialMaterials.Create(GeneBankTestEnv.SpeciesId) with
            {
                MaterialId=null,
                Lineage=new LineageReference(family,null,null,LineageStatus.Unknown)
            };
            save.Lifecycle.Track(record,materialId,quantity,GeneBankTestEnv.Time,"e-"+materialId);
        });
        var slot=new GeneticInventorySlot(env.PlayerSlot(0),materialId,quantity);
        var deposit=env.DepositWhole(0,materialId,quantity,templateValue,"setup");
        env.Commit(deposit);
        return (env,new GeneticInventorySlot(HostGeneBankAddress.Create(materialId),materialId,quantity));
    }

    [Fact]
    public void WithdrawWholeRecordToEmptySlotPreservesMaterialIdentityAndClearsRecord()
    {
        var (env,recordSlot)=SetupBankRecord("mat-a",5);
        var baseline=env.Snapshot();
        var target=env.EmptyTarget(3);
        var request=env.WithdrawRequest("mat-a",5,5,1,1,targetSlot:3);
        var outcome=env.Planner().PlanWithdraw(request,new[]{target},baseline,env.Ids("wd"),GeneBankTestEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.Prepared,outcome.Status);
        Assert.Equal(3,outcome.TargetSlot);
        Assert.Equal(2,outcome.Inventory!.Changes.Count);
        Assert.Equal(new HostGeneBankTemplate("(O)100",0,null,null),outcome.OutputTemplate);
        env.Commit(outcome);

        var state=env.Current();
        var material=state.Lifecycle.Find("mat-a")!;
        Assert.Equal("core.active",material.State);
        Assert.Equal(5,material.Quantity);
        var (bank,_)=env.Bank();
        Assert.Empty(bank.Records);
        Assert.Empty(recordSlot.MaterialId=="mat-a"?Array.Empty<string>():new[]{"unexpected"});
        var targetSlot=Assert.Single(outcome.Projected!.Slots,slot=>slot.Address==env.PlayerSlot(3));
        Assert.Equal("mat-a",targetSlot.MaterialId);
        Assert.Equal(5,targetSlot.Quantity);
        Assert.DoesNotContain(outcome.Projected!.Slots,slot=>HostGeneBankAddress.IsCanonical(slot.Address));
        Assert.Equal(2,env.Store.Read().Revision);
    }

    [Fact]
    public void WithdrawPartialRecordSplitsChildToInventoryAndKeepsRemainingStoredIdentity()
    {
        var (env,_)=SetupBankRecord("mat-a",10);
        var baseline=env.Snapshot();
        var target=env.EmptyTarget(2);
        var outcome=env.Planner().PlanWithdraw(env.WithdrawRequest("mat-a",4,10,1,1,2),
            new[]{target},baseline,env.Ids("wd-part"),GeneBankTestEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.Prepared,outcome.Status);
        env.Commit(outcome);

        var state=env.Current();
        var source=state.Lifecycle.Find("mat-a")!;
        Assert.Equal("core.stored",source.State);
        Assert.Equal(6,source.Quantity);
        var child=state.Lifecycle.Find("wd-part:new")!;
        Assert.Equal("core.active",child.State);
        Assert.Equal(4,child.Quantity);
        var (bank,_)=env.Bank();
        var record=Assert.Single(bank.Records);
        Assert.Equal("mat-a",record.RecordId);
        Assert.Equal(6,record.Quantity);
        var targetSlot=Assert.Single(outcome.Projected!.Slots,slot=>slot.Address==env.PlayerSlot(2));
        Assert.Equal("wd-part:new",targetSlot.MaterialId);
        Assert.Equal(4,targetSlot.Quantity);
        Assert.Equal(1,outcome.Projected!.Slots.Count(slot=>HostGeneBankAddress.IsCanonical(slot.Address)));
    }

    private static (GeneBankTestEnv Env,HostGeneBankTemplate Template) SetupBankAndPhysical(
        string bankFamily="family-a",string physicalFamily="family-a",int bankQuantity=5,int physicalQuantity=4,
        HostGeneBankTemplate? bankTemplate=null,HostGeneBankTemplate? physicalTemplate=null,
        int maxStack=10)
    {
        var bankTemplateValue=bankTemplate??new GeneBankTestEnv().SeedTemplate();
        var physicalTemplateValue=physicalTemplate??new GeneBankTestEnv().SeedTemplate();
        var env=new GeneBankTestEnv(maxStack:maxStack,seed:(core,save)=>
        {
            var bankRecord=core.InitialMaterials.Create(GeneBankTestEnv.SpeciesId) with
            {
                MaterialId=null,
                Lineage=new LineageReference(bankFamily,null,null,LineageStatus.Unknown)
            };
            var physicalRecord=core.InitialMaterials.Create(GeneBankTestEnv.SpeciesId) with
            {
                MaterialId=null,
                Lineage=new LineageReference(physicalFamily,null,null,LineageStatus.Unknown)
            };
            save.Lifecycle.Track(bankRecord,"mat-1",bankQuantity,GeneBankTestEnv.Time,"e1");
            save.Lifecycle.Track(physicalRecord,"mat-2",physicalQuantity,GeneBankTestEnv.Time,"e2");
        });
        var depositSlot=new GeneticInventorySlot(env.PlayerSlot(0),"mat-1",bankQuantity);
        var deposit=env.DepositWhole(0,"mat-1",bankQuantity,bankTemplateValue,"setup");
        env.Commit(deposit);
        return (env,bankTemplateValue);
    }

    [Fact]
    public void WithdrawIntoCompatibleStackUsesCoreMergeRulesAndPreservesTotals()
    {
        var (env,template)=SetupBankAndPhysical(bankQuantity:5,physicalQuantity:4);
        var physicalSlot=new GeneticInventorySlot(env.PlayerSlot(1),"mat-2",4);
        var baseline=env.Snapshot(physicalSlot);
        var target=env.OccupiedTarget(1,physicalSlot,template);
        var outcome=env.Planner().PlanWithdraw(env.WithdrawRequest("mat-1",5,5,1,1,1,"mat-2",4),
            new[]{target},baseline,env.Ids("wd-merge"),GeneBankTestEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.Prepared,outcome.Status);
        env.Commit(outcome);

        var state=env.Current();
        Assert.Equal("core.consumed",state.Lifecycle.Find("mat-1")!.State);
        Assert.Equal("core.consumed",state.Lifecycle.Find("mat-2")!.State);
        var merged=state.Lifecycle.Find("wd-merge:new")!;
        Assert.Equal("core.active",merged.State);
        Assert.Equal(9,merged.Quantity);
        Assert.Equal("family-a",merged.Record.Lineage?.FamilyId);
        var (bank,_)=env.Bank();
        Assert.Empty(bank.Records);
        var targetSlot=Assert.Single(outcome.Projected!.Slots,slot=>slot.Address==env.PlayerSlot(1));
        Assert.Equal("wd-merge:new",targetSlot.MaterialId);
        Assert.Equal(9,targetSlot.Quantity);
        Assert.Equal(9,merged.Quantity);
    }

    [Fact]
    public void WithdrawPartialIntoCompatibleStackKeepsRemainingBankBatchStored()
    {
        var (env,template)=SetupBankAndPhysical(bankQuantity:6,physicalQuantity:2);
        var physicalSlot=new GeneticInventorySlot(env.PlayerSlot(1),"mat-2",2);
        var baseline=env.Snapshot(physicalSlot);
        var target=env.OccupiedTarget(1,physicalSlot,template);
        var outcome=env.Planner().PlanWithdraw(env.WithdrawRequest("mat-1",2,6,1,1,1,"mat-2",2),
            new[]{target},baseline,env.Ids("wd-part-merge"),GeneBankTestEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.Prepared,outcome.Status);
        env.Commit(outcome);

        var state=env.Current();
        var source=state.Lifecycle.Find("mat-1")!;
        Assert.Equal("core.stored",source.State);
        Assert.Equal(4,source.Quantity);
        Assert.Equal("core.consumed",state.Lifecycle.Find("mat-2")!.State);
        var merged=state.Lifecycle.Find("wd-part-merge:new")!;
        Assert.Equal("core.active",merged.State);
        Assert.Equal(4,merged.Quantity);
        var (bank,_)=env.Bank();
        Assert.Equal(4,Assert.Single(bank.Records).Quantity);
    }

    [Fact]
    public void MixedLineageWithdrawalRequiresBoundConfirmationAndRejectsStaleToken()
    {
        var (env,template)=SetupBankAndPhysical(bankFamily:"family-a",physicalFamily:"family-b",
            bankQuantity:5,physicalQuantity:4);
        var physicalSlot=new GeneticInventorySlot(env.PlayerSlot(1),"mat-2",4);
        var baseline=env.Snapshot(physicalSlot);
        var target=env.OccupiedTarget(1,physicalSlot,template);
        var planner=env.Planner();
        var request=env.WithdrawRequest("mat-1",5,5,1,1,1,"mat-2",4);
        var first=planner.PlanWithdraw(request,new[]{target},baseline,env.Ids("wd-mixed"),GeneBankTestEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.ConfirmationRequired,first.Status);
        Assert.Equal(HostOperationStatus.ConfirmationRequired,first.OperationStatus);
        Assert.Equal(HostGeneBankConfirmationFlags.MixedLineage,first.Confirmations);
        Assert.False(string.IsNullOrWhiteSpace(first.ConfirmationToken));
        Assert.Equal(1,first.TargetSlot);
        Assert.Equal(1,env.Store.Read().Revision);

        var wrong=planner.PlanWithdraw(request with {ConfirmationToken="wrong"},new[]{target},baseline,
            env.Ids("wd-mixed"),GeneBankTestEnv.Time);
        Assert.Equal("host.bank.confirmation_stale",wrong.ErrorCode);
        Assert.Equal(HostGeneBankPlanStatus.Rejected,wrong.Status);
        Assert.Equal(1,env.Store.Read().Revision);

        var confirmed=planner.PlanWithdraw(request with {ConfirmationToken=first.ConfirmationToken},
            new[]{target},baseline,env.Ids("wd-mixed"),GeneBankTestEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.Prepared,confirmed.Status);
        env.Commit(confirmed);
        var state=env.Current();
        var merged=state.Lifecycle.Find("wd-mixed:new")!;
        Assert.Equal(LineageStatus.Mixed,merged.Record.Lineage!.Status);
        Assert.Equal("mixed-family",merged.Record.Lineage.FamilyId);
        Assert.Null(merged.Record.Lineage.Generation);
        Assert.Equal(9,merged.Quantity);
    }

    [Fact]
    public void WithdrawAutoSelectsEmptyThenStrictCompatibleStackAndRejectsWhenNoSpace()
    {
        var (env,template)=SetupBankAndPhysical(bankFamily:"family-a",physicalFamily:"family-b",
            bankQuantity:5,physicalQuantity:4);
        var physicalSlot=new GeneticInventorySlot(env.PlayerSlot(1),"mat-2",4);
        var baseline=env.Snapshot(physicalSlot);
        var planner=env.Planner();
        var request=env.WithdrawRequest("mat-1",5,5,1,1);

        var emptyOutcome=planner.PlanWithdraw(request,new[]{env.EmptyTarget(2),env.OccupiedTarget(1,physicalSlot,template)},
            baseline,env.Ids("auto-empty"),GeneBankTestEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.Prepared,emptyOutcome.Status);
        Assert.Equal(2,emptyOutcome.TargetSlot);

        var mixedOutcome=planner.PlanWithdraw(request,new[]{env.OccupiedTarget(1,physicalSlot,template)},
            baseline,env.Ids("auto-mixed"),GeneBankTestEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.ConfirmationRequired,mixedOutcome.Status);
        Assert.Equal(HostGeneBankConfirmationFlags.MixedLineage,mixedOutcome.Confirmations);
        Assert.Equal(1,mixedOutcome.TargetSlot);

        var full=planner.PlanWithdraw(request with {Quantity=10,ExpectedQuantity=5},new[]{env.EmptyTarget(2)},
            baseline,env.Ids("auto-bad"),GeneBankTestEnv.Time);
        Assert.Equal("host.bank.invalid_quantity",full.ErrorCode);

        var noSpace=planner.PlanWithdraw(request,Array.Empty<HostGeneBankTargetSlot>(),baseline,
            env.Ids("auto-none"),GeneBankTestEnv.Time);
        Assert.Equal("host.bank.no_space",noSpace.ErrorCode);
        Assert.Equal(HostGeneBankPlanStatus.Rejected,noSpace.Status);

        var maxTwo=env.Planner(maxStack:6).PlanWithdraw(request,
            new[]{env.OccupiedTarget(1,physicalSlot,template,maxStack:6)},baseline,
            env.Ids("auto-overflow"),GeneBankTestEnv.Time);
        Assert.Equal("host.bank.no_space",maxTwo.ErrorCode);
        Assert.Equal(HostGeneBankPlanStatus.Rejected,maxTwo.Status);
    }

    [Fact]
    public void WithdrawRejectsMismatchedExplicitTargetAndUnsupportedTemplate()
    {
        var (env,template)=SetupBankAndPhysical(bankQuantity:5,physicalQuantity:4);
        var physicalSlot=new GeneticInventorySlot(env.PlayerSlot(1),"mat-2",4);
        var baseline=env.Snapshot(physicalSlot);
        var planner=env.Planner();
        var target=env.OccupiedTarget(1,physicalSlot,template);
        var request=env.WithdrawRequest("mat-1",5,5,1,1,1,"mat-2",3);
        Assert.Equal("host.bank.target_changed",planner.PlanWithdraw(request,new[]{target},baseline,
            env.Ids("t"),GeneBankTestEnv.Time).ErrorCode);
        var wrongMaterial=planner.PlanWithdraw(request with {ExpectedTargetMaterialId="mat-x"},new[]{target},
            baseline,env.Ids("t"),GeneBankTestEnv.Time);
        Assert.Equal("host.bank.target_changed",wrongMaterial.ErrorCode);
        var emptyExpected=planner.PlanWithdraw(env.WithdrawRequest("mat-1",5,5,1,1,1),
            new[]{target},baseline,env.Ids("t"),GeneBankTestEnv.Time);
        Assert.Equal("host.bank.target_changed",emptyExpected.ErrorCode);

        var differentTemplate=env.OccupiedTarget(1,physicalSlot,
            new HostGeneBankTemplate("(O)100",1,null,null));
        var incompatible=planner.PlanWithdraw(env.WithdrawRequest("mat-1",5,5,1,1,1,"mat-2",4),
            new[]{differentTemplate},baseline,env.Ids("t"),GeneBankTestEnv.Time);
        Assert.Equal("host.bank.target_unavailable",incompatible.ErrorCode);

        var missingRecord=planner.PlanWithdraw(env.WithdrawRequest("missing",5,5,1,1,1),
            new[]{env.EmptyTarget(3)},baseline,env.Ids("t"),GeneBankTestEnv.Time);
        Assert.Equal("host.bank.record_missing",missingRecord.ErrorCode);
    }

    [Fact]
    public void WithdrawFullBagRequiresConfirmationForProtectedRecordAndAllowsManualConfirm()
    {
        var (env,_)=SetupBankRecord("mat-a",5);
        var (_,bankRevision)=env.Bank();
        var protect=env.Planner().PlanSetProtection(env.ProtectionRequest("mat-a",5,true,1,bankRevision),
            env.Ids("protect"));
        env.Commit(protect);
        Assert.Equal(2,env.Store.Read().Revision);
        var (_,newBankRevision)=env.Bank();
        var baseline=env.Snapshot();
        var target=env.EmptyTarget(4);
        var batchAttempt=env.WithdrawRequest("mat-a",5,5,2,newBankRevision,4);
        var planner=env.Planner();
        var rejected=planner.PlanWithdraw(batchAttempt,new[]{target},baseline,env.Ids("wd-batch"),
            GeneBankTestEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.Rejected,rejected.Status);
        Assert.Equal("host.bank.manual_operation_required",rejected.ErrorCode);
        var request=batchAttempt with {ManualOperation=true};
        var first=planner.PlanWithdraw(request,new[]{target},baseline,env.Ids("wd-prot"),GeneBankTestEnv.Time);
        Assert.Equal(HostGeneBankConfirmationFlags.ProtectedRecord,first.Confirmations);
        Assert.Equal(HostGeneBankPlanStatus.ConfirmationRequired,first.Status);
        var confirmed=planner.PlanWithdraw(request with {ConfirmationToken=first.ConfirmationToken},
            new[]{target},baseline,env.Ids("wd-prot"),GeneBankTestEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.Prepared,confirmed.Status);
        env.Commit(confirmed);
        var (bank,_)=env.Bank();
        Assert.Empty(bank.Records);
    }

    [Fact]
    public void PartialWithdrawalFromProtectedRecordKeepsRemainingProtectionAndTemplate()
    {
        var template=new GeneBankTestEnv().SeedTemplate(2,new HostGeneBankColor(9,8,7));
        var env=new GeneBankTestEnv(maxStack:10,seed:(core,save)=>
        {
            var record=core.InitialMaterials.Create(GeneBankTestEnv.SpeciesId) with {MaterialId=null};
            save.Lifecycle.Track(record,"mat-a",5,GeneBankTestEnv.Time,"e0");
        });
        env.Commit(env.DepositWhole(0,"mat-a",5,template,"dep"));
        var (_,bankRevision)=env.Bank();
        env.Commit(env.Planner().PlanSetProtection(env.ProtectionRequest("mat-a",5,true,1,bankRevision),
            env.Ids("prot")));
        var (_,protectedRevision)=env.Bank();
        var baseline=env.Snapshot();
        var target=env.EmptyTarget(4);
        var request=env.WithdrawRequest("mat-a",2,5,2,protectedRevision,4,manualOperation:true);
        var planner=env.Planner();
        var first=planner.PlanWithdraw(request,new[]{target},baseline,env.Ids("partial-prot"),GeneBankTestEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.ConfirmationRequired,first.Status);
        Assert.Equal(HostGeneBankConfirmationFlags.ProtectedRecord,first.Confirmations);
        var confirmed=planner.PlanWithdraw(request with {ConfirmationToken=first.ConfirmationToken},
            new[]{target},baseline,env.Ids("partial-prot"),GeneBankTestEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.Prepared,confirmed.Status);
        Assert.Equal(template,confirmed.OutputTemplate);
        env.Commit(confirmed);
        var (bank,_)=env.Bank();
        var remaining=Assert.Single(bank.Records);
        Assert.Equal("mat-a",remaining.RecordId);
        Assert.Equal(3,remaining.Quantity);
        Assert.True(remaining.Protected);
        Assert.Equal(template,remaining.Template);
        var state=env.Current();
        Assert.Equal("core.stored",state.Lifecycle.Find("mat-a")!.State);
        Assert.Equal(3,state.Lifecycle.Find("mat-a")!.Quantity);
        var child=Assert.Single(state.Lifecycle.Export().Materials,
            material=>material.Record.MaterialId!="mat-a"&&material.State=="core.active");
        Assert.Equal(2,child.Quantity);
        var targetSlot=Assert.Single(confirmed.Projected!.Slots,slot=>slot.Address==env.PlayerSlot(4));
        Assert.Equal(child.Record.MaterialId,targetSlot.MaterialId);
        Assert.Equal(2,targetSlot.Quantity);
    }

    [Fact]
    public void MergeBankRecordsPreservesTotalsTemplateAndProtection()
    {
        var template=new GeneBankTestEnv().SeedTemplate(2,new HostGeneBankColor(5,6,7));
        var env=new GeneBankTestEnv(maxStack:10,seed:(core,save)=>
        {
            var record=core.InitialMaterials.Create(GeneBankTestEnv.SpeciesId) with
            {
                MaterialId=null,
                Lineage=new LineageReference("family-a",null,null,LineageStatus.Unknown)
            };
            save.Lifecycle.Track(record,"mat-1",3,GeneBankTestEnv.Time,"e1");
            save.Lifecycle.Track(record,"mat-2",2,GeneBankTestEnv.Time,"e2");
        });
        var first=env.DepositWhole(0,"mat-1",3,template,"d1");
        env.Commit(first);
        var second=env.DepositWhole(1,"mat-2",2,template,"d2");
        env.Commit(second);
        var (_,bankRevision)=env.Bank();
        var baseline=env.Snapshot();
        var outcome=env.Planner().PlanMergeRecords(env.MergeRequest("mat-1",3,"mat-2",2,2,bankRevision),
            baseline,env.Ids("merge"),GeneBankTestEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.Prepared,outcome.Status);
        Assert.Equal(3,outcome.Inventory!.Changes.Count);
        env.Commit(outcome);

        var state=env.Current();
        Assert.Equal("core.consumed",state.Lifecycle.Find("mat-1")!.State);
        Assert.Equal("core.consumed",state.Lifecycle.Find("mat-2")!.State);
        var merged=state.Lifecycle.Find("merge:new")!;
        Assert.Equal("core.stored",merged.State);
        Assert.Equal(5,merged.Quantity);
        Assert.Equal("family-a",merged.Record.Lineage!.FamilyId);
        var (bank,_)=env.Bank();
        var record=Assert.Single(bank.Records);
        Assert.Equal("merge:new",record.RecordId);
        Assert.Equal(5,record.Quantity);
        Assert.False(record.Protected);
        Assert.Equal(template,record.Template);
        Assert.Equal(5,merged.Quantity);
    }

    [Fact]
    public void MergeBankRecordsRequiresConfirmationForMixedLineageAndRejectsProtectedRecords()
    {
        var template=new GeneBankTestEnv().SeedTemplate();
        var env=new GeneBankTestEnv(maxStack:10,seed:(core,save)=>
        {
            var first=core.InitialMaterials.Create(GeneBankTestEnv.SpeciesId) with
            {
                MaterialId=null,
                Lineage=new LineageReference("family-a",null,null,LineageStatus.Unknown)
            };
            var second=core.InitialMaterials.Create(GeneBankTestEnv.SpeciesId) with
            {
                MaterialId=null,
                Lineage=new LineageReference("family-b",null,null,LineageStatus.Unknown)
            };
            save.Lifecycle.Track(first,"mat-1",3,GeneBankTestEnv.Time,"e1");
            save.Lifecycle.Track(second,"mat-2",2,GeneBankTestEnv.Time,"e2");
        });
        env.Commit(env.DepositWhole(0,"mat-1",3,template,"d1"));
        env.Commit(env.DepositWhole(1,"mat-2",2,template,"d2"));
        var (_,bankRevision)=env.Bank();
        var baseline=env.Snapshot();
        var planner=env.Planner();
        var request=env.MergeRequest("mat-1",3,"mat-2",2,2,bankRevision);
        var first=planner.PlanMergeRecords(request,baseline,env.Ids("merge-confirm"),GeneBankTestEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.ConfirmationRequired,first.Status);
        Assert.Equal(HostGeneBankConfirmationFlags.MixedLineage,first.Confirmations);
        Assert.Equal(2,env.Store.Read().Revision);

        var confirmed=planner.PlanMergeRecords(request with {ConfirmationToken=first.ConfirmationToken},
            baseline,env.Ids("merge-confirm"),GeneBankTestEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.Prepared,confirmed.Status);
        env.Commit(confirmed);
        var state=env.Current();
        var merged=state.Lifecycle.Find("merge-confirm:new")!;
        Assert.Equal(LineageStatus.Mixed,merged.Record.Lineage!.Status);
        Assert.Equal("mixed-family",merged.Record.Lineage.FamilyId);
        Assert.False(Assert.Single(env.Bank().State.Records).Protected);

        var protectedEnv=new GeneBankTestEnv(maxStack:10,seed:(core,save)=>
        {
            var record=core.InitialMaterials.Create(GeneBankTestEnv.SpeciesId) with {MaterialId=null};
            save.Lifecycle.Track(record,"mat-1",3,GeneBankTestEnv.Time,"e1");
            save.Lifecycle.Track(record,"mat-2",2,GeneBankTestEnv.Time,"e2");
        });
        protectedEnv.Commit(protectedEnv.DepositWhole(0,"mat-1",3,template,"d1"));
        protectedEnv.Commit(protectedEnv.DepositWhole(1,"mat-2",2,template,"d2"));
        var (_,protectedBankRevision)=protectedEnv.Bank();
        protectedEnv.Commit(protectedEnv.Planner().PlanSetProtection(
            protectedEnv.ProtectionRequest("mat-1",3,true,2,protectedBankRevision),
            protectedEnv.Ids("protect")));
        var (_,protectedRevision2)=protectedEnv.Bank();
        var protectedBaseline=protectedEnv.Snapshot();
        foreach(var mergeRequest in new[]
        {
            protectedEnv.MergeRequest("mat-1",3,"mat-2",2,3,protectedRevision2),
            protectedEnv.MergeRequest("mat-2",2,"mat-1",3,3,protectedRevision2),
            protectedEnv.MergeRequest("mat-1",3,"mat-2",2,3,protectedRevision2) with {ManualOperation=true}
        })
        {
            var rejected=protectedEnv.Planner().PlanMergeRecords(mergeRequest,protectedBaseline,
                protectedEnv.Ids("merge-protected"),GeneBankTestEnv.Time);
            Assert.Equal(HostGeneBankPlanStatus.Rejected,rejected.Status);
            Assert.Equal("host.bank.protected_merge_forbidden",rejected.ErrorCode);
            Assert.Null(rejected.ConfirmationToken);
        }
        Assert.Equal(3,protectedEnv.Store.Read().Revision);
        var (bankAfter,_)=protectedEnv.Bank();
        Assert.Equal(new[]{"mat-1","mat-2"},bankAfter.Records.Select(record=>record.RecordId).OrderBy(id=>id));
        Assert.Equal("core.stored",protectedEnv.Current().Lifecycle.Find("mat-1")!.State);
        Assert.Equal("core.stored",protectedEnv.Current().Lifecycle.Find("mat-2")!.State);
    }

    [Fact]
    public void MergeBankRecordsRejectsOverflowTemplateMismatchAndGeneticIncompatibility()
    {
        var template=new GeneBankTestEnv().SeedTemplate();
        var env=new GeneBankTestEnv(maxStack:10,seed:(core,save)=>
        {
            var first=core.InitialMaterials.Create(GeneBankTestEnv.SpeciesId) with {MaterialId=null};
            var second=core.InitialMaterials.Create(GeneBankTestEnv.SpeciesId) with {MaterialId=null};
            save.Lifecycle.Track(first,"mat-1",6,GeneBankTestEnv.Time,"e1");
            save.Lifecycle.Track(second,"mat-2",5,GeneBankTestEnv.Time,"e2");
        });
        env.Commit(env.DepositWhole(0,"mat-1",6,template,"d1"));
        env.Commit(env.DepositWhole(1,"mat-2",5,template,"d2"));
        var (_,bankRevision)=env.Bank();
        var baseline=env.Snapshot();
        var planner=env.Planner();
        var overflow=planner.PlanMergeRecords(env.MergeRequest("mat-1",6,"mat-2",5,2,bankRevision),
            baseline,env.Ids("overflow"),GeneBankTestEnv.Time);
        Assert.Equal("host.bank.merge_overflow",overflow.ErrorCode);

        var wrongTemplate=env.Planner().PlanMergeRecords(env.MergeRequest("mat-1",6,"mat-2",5,2,bankRevision),
            baseline,env.Ids("wrong"),GeneBankTestEnv.Time);
        Assert.Equal("host.bank.merge_overflow",wrongTemplate.ErrorCode);

        var incompatibleEnv=new GeneBankTestEnv(maxStack:20,seed:(core,save)=>
        {
            var baseRecord=core.InitialMaterials.Create(GeneBankTestEnv.SpeciesId) with {MaterialId=null};
            var other=env.WithGenes(baseRecord,("A",new[]{"a","a"}));
            save.Lifecycle.Track(baseRecord,"mat-1",2,GeneBankTestEnv.Time,"e1");
            save.Lifecycle.Track(other,"mat-2",2,GeneBankTestEnv.Time,"e2");
        });
        var t=new HostGeneBankTemplate("(O)100",0,null,null);
        incompatibleEnv.Commit(incompatibleEnv.DepositWhole(0,"mat-1",2,t,"x1"));
        incompatibleEnv.Commit(incompatibleEnv.DepositWhole(1,"mat-2",2,t,"x2"));
        var (_,bankRev2)=incompatibleEnv.Bank();
        var incompatible=incompatibleEnv.Planner().PlanMergeRecords(
            incompatibleEnv.MergeRequest("mat-1",2,"mat-2",2,2,bankRev2),
            incompatibleEnv.Snapshot(),incompatibleEnv.Ids("xmerge"),GeneBankTestEnv.Time);
        Assert.Equal("host.bank.merge_incompatible",incompatible.ErrorCode);

        var templateEnv=new GeneBankTestEnv(maxStack:20,seed:(core,save)=>
        {
            var record=core.InitialMaterials.Create(GeneBankTestEnv.SpeciesId) with {MaterialId=null};
            save.Lifecycle.Track(record,"mat-1",2,GeneBankTestEnv.Time,"e1");
            save.Lifecycle.Track(record,"mat-2",2,GeneBankTestEnv.Time,"e2");
        });
        var quality0=new HostGeneBankTemplate("(O)100",0,null,null);
        var quality1=new HostGeneBankTemplate("(O)100",1,null,null);
        templateEnv.Commit(templateEnv.DepositWhole(0,"mat-1",2,quality0,"y1"));
        templateEnv.Commit(templateEnv.DepositWhole(1,"mat-2",2,quality1,"y2"));
        var (_,bankRev3)=templateEnv.Bank();
        var mismatch=templateEnv.Planner().PlanMergeRecords(
            templateEnv.MergeRequest("mat-1",2,"mat-2",2,2,bankRev3),
            templateEnv.Snapshot(),templateEnv.Ids("ymerge"),GeneBankTestEnv.Time);
        Assert.Equal("host.bank.merge_incompatible",mismatch.ErrorCode);
    }

    [Fact]
    public void SetProtectionUpdatesAuthoritativeSharedFlagWithoutChangingLifecycle()
    {
        var (env,_)=SetupBankRecord("mat-a",5);
        var before=env.Current().Lifecycle.Export();
        var (_,bankRevision)=env.Bank();
        var planner=env.Planner();
        var outcome=planner.PlanSetProtection(env.ProtectionRequest("mat-a",5,true,1,bankRevision),
            env.Ids("prot"));
        Assert.Equal(HostGeneBankPlanStatus.Prepared,outcome.Status);
        Assert.True(outcome.CoreOnly);
        Assert.True(outcome.CommitCoreOnly);
        env.Commit(outcome);
        var state=env.Current();
        Assert.Equal(before.Materials.Count,state.Lifecycle.Export().Materials.Count);
        var (bank,revision)=env.Bank();
        var record=Assert.Single(bank.Records);
        Assert.True(record.Protected);
        Assert.Equal(bankRevision+1,revision);
        var receipt=env.Store.Export().Receipts.Last();
        Assert.Equal("core.gene_bank.protection",receipt.Events[0].Type);
        Assert.Equal("mat-a",receipt.Events[0].SubjectId);

        var noChange=planner.PlanSetProtection(env.ProtectionRequest("mat-a",5,true,2,revision,"prot-2"),
            env.Ids("prot-2"));
        Assert.Equal(HostGeneBankPlanStatus.NoChange,noChange.Status);
        Assert.Null(noChange.Core);
        Assert.Equal(2,env.Store.Read().Revision);

        var stale=planner.PlanSetProtection(env.ProtectionRequest("mat-a",5,false,1,revision,"prot-3"),
            env.Ids("prot-3"));
        Assert.Equal("host.bank.stale",stale.ErrorCode);
        var missing=planner.PlanSetProtection(env.ProtectionRequest("missing",5,false,2,revision,"prot-4"),
            env.Ids("prot-4"));
        Assert.Equal("host.bank.record_missing",missing.ErrorCode);
    }

    [Fact]
    public void PlannedCandidatesMatchLifecycleAndPreserveConservationAcrossSequence()
    {
        var template=new GeneBankTestEnv().SeedTemplate();
        var env=new GeneBankTestEnv(maxStack:10,seed:(core,save)=>
        {
            var record=core.InitialMaterials.Create(GeneBankTestEnv.SpeciesId) with {MaterialId=null};
            save.Lifecycle.Track(record,"mat-a",6,GeneBankTestEnv.Time,"e0");
        });
        var slot=new GeneticInventorySlot(env.PlayerSlot(0),"mat-a",6);
        var deposit=DepositWhole(env,slot,template,"seq-dep");
        env.Commit(deposit);
        var remaining=env.Snapshot();
        var withdraw=env.Planner().PlanWithdraw(env.WithdrawRequest("mat-a",6,6,1,1,2),new[]{env.EmptyTarget(2)},
            remaining,env.Ids("seq-wd"),GeneBankTestEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.Prepared,withdraw.Status);
        env.Commit(withdraw);
        var state=env.Current();
        Assert.Equal(6,state.Lifecycle.Find("mat-a")!.Quantity);
        Assert.Equal("core.active",state.Lifecycle.Find("mat-a")!.State);
        Assert.Empty(env.Bank().State.Records);
        var receiptCount=env.Store.Export().Receipts.Count;
        Assert.Equal(2,receiptCount);
        Assert.All(env.Store.Export().Receipts,(receipt)=>Assert.Single(receipt.Events));
    }
}
