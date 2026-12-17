using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Host;
using Xunit;

namespace StardewGenetics.Production.Tests;

public sealed class B3R1GeneBankSlotPreparationTests
{
    private sealed record Setup(GeneBankTestEnv Env,HostGeneBankTemplate Template,
        GeneticInventorySnapshot Baseline,IReadOnlyList<ObservedInventorySlot> Observations,
        CoreSaveState Candidate,HostGeneBankPlanOutcome Outcome);

    private static GeneticInventorySnapshot Baseline(GeneBankTestEnv env,params GeneticInventorySlot[] physical)=>
        env.Snapshot(physical);

    private static ObservedInventorySlot Observe(GeneticInventorySlot slot,HostGeneBankTemplate template,
        string saveId,string? binding=null,string? fingerprint=null,int? quantity=null)
    {
        string raw=binding??MaterialBindingCodec.Encode(new MaterialBinding(1,saveId,slot.MaterialId));
        return new ObservedInventorySlot(slot.Address,raw,quantity??slot.Quantity,SpeciesId:"unused",
            PhysicalFingerprint:fingerprint??template.Fingerprint());
    }

    private static IReadOnlyList<ObservedInventorySlot> ObservationsWithBank(GeneBankTestEnv env,
        HostGeneBankState bank,params ObservedInventorySlot[] physical) =>
        HostGeneBankObservation.Build(GeneBankTestEnv.SaveId,bank,env.Core.Bindings).Concat(physical).ToArray();

    private static List<HostGeneBankPhysicalSlotState?> Grid(int count)
    {
        var slots=new List<HostGeneBankPhysicalSlotState?>(count);
        for(int i=0;i<count;i++)
            slots.Add(new HostGeneBankPhysicalSlotState(i,true,false,null,0,0,null,null,null,false));
        return slots;
    }

    private static HostGeneBankPhysicalSlotState Occupied(int index,string itemId,int stack,int maximumStack,
        HostGeneBankTemplate template,string binding,string fingerprint)=>
        new(index,true,true,itemId,stack,maximumStack,template,binding,fingerprint,true);

    private static CoreSaveState CandidateOf(GeneBankTestEnv env,HostGeneBankPlanOutcome outcome)
    {
        Assert.NotNull(outcome.Core);
        Assert.True(CoreSaveCodec.TryDecode(outcome.Core!.CandidateJson,out var snapshot));
        Assert.NotNull(snapshot);
        return env.Restore(snapshot!)??throw new InvalidOperationException("Missing candidate state.");
    }

    private static IReadOnlyList<HostGeneBankSlotWriteSpec>? Prepare(GeneBankTestEnv env,Setup setup,
        IReadOnlyList<HostGeneBankPhysicalSlotState?> grid,HostGeneBankTemplate? outputTemplate=null,
        Func<string,TrackedMaterial?>? candidate=null,IReadOnlyList<ObservedInventorySlot>? observations=null,
        int slotCount=8,bool nullTemplate=false)=>
        HostGeneBankSlotWriteRules.Prepare(setup.Baseline,setup.Outcome.Inventory,observations??setup.Observations,
            GeneBankTestEnv.PlayerContainer,slotCount,index=>index>=0&&index<grid.Count?grid[index]:null,
            env.Core.Bindings,candidate??setup.Candidate.Lifecycle.Find,GeneBankTestEnv.SaveId,
            nullTemplate?null:outputTemplate??setup.Outcome.OutputTemplate);

    private static Setup PrepareWholeEmptyWithdraw(int quantity=5,string materialId="mat-a")
    {
        var template=new GeneBankTestEnv().SeedTemplate(2,new HostGeneBankColor(11,22,33),
            new[]{new KeyValuePair<string,string>("note","kept")});
        var env=new GeneBankTestEnv(maxStack:10,seed:(core,save)=>
        {
            var record=core.InitialMaterials.Create(GeneBankTestEnv.SpeciesId) with {MaterialId=null};
            save.Lifecycle.Track(record,materialId,quantity,GeneBankTestEnv.Time,"e0");
        });
        env.Commit(env.DepositWhole(0,materialId,quantity,template,"dep"));
        var baseline=Baseline(env);
        var (bank,_)=env.Bank();
        var observations=ObservationsWithBank(env,bank);
        var outcome=env.Planner().PlanWithdraw(
            env.WithdrawRequest(materialId,quantity,quantity,1,1,3),new[]{env.EmptyTarget(3)},
            baseline,env.Ids("wd-empty"),GeneBankTestEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.Prepared,outcome.Status);
        return new(env,template,baseline,observations,CandidateOf(env,outcome),outcome);
    }

    [Fact]
    public void WholeEmptySlotWithdrawPreparesCreateOutputWithoutBaselineSlot()
    {
        var setup=PrepareWholeEmptyWithdraw();
        var grid=Grid(8);
        var specs=Prepare(setup.Env,setup,grid);
        Assert.NotNull(specs);
        var spec=Assert.Single(specs!);
        Assert.Equal(HostGeneBankSlotWriteKind.CreateOutput,spec.Kind);
        Assert.Equal(setup.Env.PlayerSlot(3),spec.Address);
        Assert.Null(spec.BeforeBinding);
        Assert.Null(spec.AfterBinding);
        Assert.Equal("mat-a",spec.AfterMaterialId);
        Assert.Equal(5,spec.AfterQuantity);
        Assert.Equal(setup.Template,spec.OutputTemplate);
        Assert.DoesNotContain(setup.Baseline.Slots,slot=>slot.Address==setup.Env.PlayerSlot(3));
    }

    [Fact]
    public void PartialEmptySlotWithdrawPreparesCreateOutputForSplitChild()
    {
        var template=new GeneBankTestEnv().SeedTemplate(2,new HostGeneBankColor(7,8,9,200));
        var env=new GeneBankTestEnv(maxStack:10,seed:(core,save)=>
        {
            var record=core.InitialMaterials.Create(GeneBankTestEnv.SpeciesId) with {MaterialId=null};
            save.Lifecycle.Track(record,"mat-a",5,GeneBankTestEnv.Time,"e0");
        });
        env.Commit(env.DepositWhole(0,"mat-a",5,template,"dep"));
        var baseline=Baseline(env);
        var (bank,_)=env.Bank();
        var observations=ObservationsWithBank(env,bank);
        var ids=env.Ids("wd-part");
        var outcome=env.Planner().PlanWithdraw(
            env.WithdrawRequest("mat-a",2,5,1,1,2),new[]{env.EmptyTarget(2)},baseline,ids,GeneBankTestEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.Prepared,outcome.Status);
        var candidate=CandidateOf(env,outcome);
        var setup=new Setup(env,template,baseline,observations,candidate,outcome);
        var specs=Prepare(env,setup,Grid(8));
        Assert.NotNull(specs);
        var spec=Assert.Single(specs!);
        Assert.Equal(HostGeneBankSlotWriteKind.CreateOutput,spec.Kind);
        Assert.Equal(ids.NewMaterialId,spec.AfterMaterialId);
        Assert.Equal(2,spec.AfterQuantity);
        Assert.Equal(template,spec.OutputTemplate);
        Assert.Equal(2,spec.OutputTemplate!.Quality);
        Assert.Equal(new HostGeneBankColor(7,8,9,200),spec.OutputTemplate.Color);
    }

    [Fact]
    public void OccupiedTargetMergePreparesMergeBindingWrite()
    {
        var template=new GeneBankTestEnv().SeedTemplate(0);
        var env=new GeneBankTestEnv(maxStack:10,seed:(core,save)=>
        {
            var record=core.InitialMaterials.Create(GeneBankTestEnv.SpeciesId) with
            {
                MaterialId=null,
                Lineage=new LineageReference("family-a",null,null,LineageStatus.Unknown)
            };
            save.Lifecycle.Track(record,"mat-2",2,GeneBankTestEnv.Time,"e1");
            save.Lifecycle.Track(record,"mat-1",3,GeneBankTestEnv.Time,"e0");
        });
        env.Commit(env.DepositWhole(0,"mat-1",3,template,"dep"));
        var physical=new GeneticInventorySlot(env.PlayerSlot(1),"mat-2",2);
        var baseline=Baseline(env,physical);
        var (bank,_)=env.Bank();
        var oldBinding=MaterialBindingCodec.Encode(new MaterialBinding(1,GeneBankTestEnv.SaveId,"mat-2"));
        var observations=ObservationsWithBank(env,bank,Observe(physical,template,GeneBankTestEnv.SaveId,
            oldBinding,"fp-target"));
        var outcome=env.Planner().PlanWithdraw(
            env.WithdrawRequest("mat-1",3,3,1,1,1,"mat-2",2),new[]{env.OccupiedTarget(1,physical,template)},
            baseline,env.Ids("wd-merge"),GeneBankTestEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.Prepared,outcome.Status);
        var candidate=CandidateOf(env,outcome);
        var setup=new Setup(env,template,baseline,observations,candidate,outcome);
        var grid=Grid(8);
        grid[1]=Occupied(1,"(O)100",2,10,template,oldBinding,"fp-target");
        var specs=Prepare(env,setup,grid);
        Assert.NotNull(specs);
        var spec=Assert.Single(specs!);
        Assert.Equal(HostGeneBankSlotWriteKind.MergeIntoStack,spec.Kind);
        Assert.Equal(env.PlayerSlot(1),spec.Address);
        Assert.Equal("(O)100",spec.ExpectedItemId);
        Assert.Equal(2,spec.ExpectedQuantity);
        Assert.Equal("fp-target",spec.ExpectedFingerprint);
        Assert.Equal(oldBinding,spec.BeforeBinding);
        Assert.Equal(MaterialBindingCodec.Encode(new MaterialBinding(1,GeneBankTestEnv.SaveId,"wd-merge:new")),
            spec.AfterBinding);
        Assert.Equal("wd-merge:new",spec.AfterMaterialId);
        Assert.Equal(5,spec.AfterQuantity);
    }

    [Fact]
    public void ExistingSlotDriftAndWrongBindingAreRejected()
    {
        var template=new GeneBankTestEnv().SeedTemplate(0);
        var env=new GeneBankTestEnv(maxStack:10,seed:(core,save)=>
        {
            var record=core.InitialMaterials.Create(GeneBankTestEnv.SpeciesId) with
            {
                MaterialId=null,
                Lineage=new LineageReference("family-a",null,null,LineageStatus.Unknown)
            };
            save.Lifecycle.Track(record,"mat-2",2,GeneBankTestEnv.Time,"e1");
            save.Lifecycle.Track(record,"mat-1",3,GeneBankTestEnv.Time,"e0");
        });
        env.Commit(env.DepositWhole(0,"mat-1",3,template,"dep"));
        var physical=new GeneticInventorySlot(env.PlayerSlot(1),"mat-2",2);
        var baseline=Baseline(env,physical);
        var (bank,_)=env.Bank();
        var binding=MaterialBindingCodec.Encode(new MaterialBinding(1,GeneBankTestEnv.SaveId,"mat-2"));
        var observations=ObservationsWithBank(env,bank,Observe(physical,template,GeneBankTestEnv.SaveId,
            binding,"fp-target"));
        var outcome=env.Planner().PlanWithdraw(
            env.WithdrawRequest("mat-1",3,3,1,1,1,"mat-2",2),new[]{env.OccupiedTarget(1,physical,template)},
            baseline,env.Ids("wd-merge"),GeneBankTestEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.Prepared,outcome.Status);
        var candidate=CandidateOf(env,outcome);
        var setup=new Setup(env,template,baseline,observations,candidate,outcome);
        var good=Grid(8);
        good[1]=Occupied(1,"(O)100",2,10,template,binding,"fp-target");
        Assert.NotNull(Prepare(env,setup,good));

        var quantityDrift=Grid(8);
        quantityDrift[1]=Occupied(1,"(O)100",3,10,template,binding,"fp-target");
        Assert.Null(Prepare(env,setup,quantityDrift));

        var fingerprintDrift=Grid(8);
        fingerprintDrift[1]=Occupied(1,"(O)100",2,10,template,binding,"fp-other");
        Assert.Null(Prepare(env,setup,fingerprintDrift));

        var wrongBinding=Grid(8);
        wrongBinding[1]=Occupied(1,"(O)100",2,10,template,
            MaterialBindingCodec.Encode(new MaterialBinding(1,GeneBankTestEnv.SaveId,"other-material")),
            "fp-target");
        Assert.Null(Prepare(env,setup,wrongBinding));

        var wrongItem=Grid(8);
        wrongItem[1]=Occupied(1,"(O)101",2,10,template,binding,"fp-target");
        Assert.Null(Prepare(env,setup,wrongItem));

        var missingBaseline=new Setup(env,template,Baseline(env),observations,candidate,outcome);
        Assert.Null(Prepare(env,missingBaseline,good));

        Assert.Null(Prepare(env,setup,good,candidate:id=>id=="wd-merge:new"?null:
            setup.Candidate.Lifecycle.Find(id)));
    }

    [Fact]
    public void EmptySlotRequiresNoConflictObservationValidTemplateAndCandidateMaterial()
    {
        var setup=PrepareWholeEmptyWithdraw();
        var grid=Grid(8);
        Assert.NotNull(Prepare(setup.Env,setup,grid));

        var occupied=Grid(8);
        occupied[3]=Occupied(3,"(O)100",5,10,setup.Template,
            MaterialBindingCodec.Encode(new MaterialBinding(1,GeneBankTestEnv.SaveId,"mat-a")),"fp");
        Assert.Null(Prepare(setup.Env,setup,occupied));

        var conflictingObservation=setup.Observations.Append(new ObservedInventorySlot(
            setup.Env.PlayerSlot(3),null,1,PhysicalFingerprint:"stale")).ToArray();
        Assert.Null(Prepare(setup.Env,setup,grid,observations:conflictingObservation));

        Assert.Null(Prepare(setup.Env,setup,grid,outputTemplate:new HostGeneBankTemplate("(O)999",0,null,null)));
        Assert.Null(Prepare(setup.Env,setup,grid,nullTemplate:true));
        Assert.Null(Prepare(setup.Env,setup,grid,outputTemplate:new HostGeneBankTemplate("(O)100",3,null,null)));
        Assert.Null(Prepare(setup.Env,setup,grid,candidate:_=>null));
        Assert.Null(Prepare(setup.Env,setup,grid,candidate:id=>
            setup.Candidate.Lifecycle.Find(id) is { } material?material with {Quantity=4}:null));
    }

    [Fact]
    public void EmptySlotCreateOutputWriteFailureCompensatesAndFailsClosedOnUnrecoverableDrift()
    {
        var setup=PrepareWholeEmptyWithdraw();
        var specs=Prepare(setup.Env,setup,Grid(8));
        Assert.NotNull(specs);
        var spec=Assert.Single(specs!);
        var slot=new FakeSlot(null);
        bool available=true;
        var replacement=SlotItem.FromSpec(spec);
        var mutations=new List<HostSlotMutation>
        {
            HostSlotMutationBatch.CreateExactReplacement<SlotItem>(
                ()=>available,()=>slot.Value,value=>slot.Value=value,
                null,replacement,
                item=>item==null,item=>item!=null&&item.Matches(replacement)),
            new HostSlotMutation(()=>false,()=>true)
        };
        Assert.Equal(PlayerSlotWriteStatus.Rejected,HostSlotMutationBatch.Apply(mutations));
        Assert.Null(slot.Value);

        // 写入前目标槽被占用：精确替换拒绝且不覆盖现有物品。
        var foreign=new SlotItem("(O)999",1,"foreign","fp");
        slot=new FakeSlot(foreign);
        mutations=new List<HostSlotMutation>
        {
            HostSlotMutationBatch.CreateExactReplacement<SlotItem>(
                ()=>available,()=>slot.Value,value=>slot.Value=value,
                null,replacement,
                item=>item==null,item=>item!=null&&item.Matches(replacement)),
            new HostSlotMutation(()=>true,()=>true)
        };
        Assert.Equal(PlayerSlotWriteStatus.Rejected,HostSlotMutationBatch.Apply(mutations));
        Assert.Same(foreign,slot.Value);

        // 补偿时槽位已不可用：无法证明恢复，返回 RecoveryRequired 供宿主隔离。
        slot=new FakeSlot(null);
        var failVerification=new HostSlotMutation(()=>
        {
            var applied=slot.Value!=null&&slot.Value.Matches(replacement);
            if(applied)available=false;
            return false;
        },()=>true);
        mutations=new List<HostSlotMutation>
        {
            HostSlotMutationBatch.CreateExactReplacement<SlotItem>(
                ()=>available,()=>slot.Value,value=>slot.Value=value,
                null,replacement,
                item=>item==null,item=>item!=null&&item.Matches(replacement)),
            failVerification
        };
        Assert.Equal(PlayerSlotWriteStatus.RecoveryRequired,HostSlotMutationBatch.Apply(mutations));
        Assert.NotNull(slot.Value);
    }

    private sealed class FakeSlot
    {
        internal SlotItem? Value {get;set;}
        internal FakeSlot(SlotItem? value)=>Value=value;
    }

    private sealed record SlotItem(string QualifiedItemId,int Stack,string? Binding,string Fingerprint)
    {
        internal bool Matches(SlotItem other)=>QualifiedItemId==other.QualifiedItemId&&Stack==other.Stack&&
            Binding==other.Binding&&Fingerprint==other.Fingerprint;
        internal static SlotItem FromSpec(HostGeneBankSlotWriteSpec spec)=>
            new(spec.OutputTemplate?.QualifiedItemId??string.Empty,spec.AfterQuantity,
                spec.AfterMaterialId,spec.OutputTemplate?.Fingerprint()??string.Empty);
    }
}
