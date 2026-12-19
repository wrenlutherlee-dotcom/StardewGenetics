using StardewGenetics.Core.Content;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Host;
using Xunit;

namespace StardewGenetics.Production.Tests;

/// <summary>
/// Alpha R05 回归：种质资源库连续取苗事务/守恒与幂等、实验植株库存扫描与只读检视角色修复。
/// </summary>
public sealed class AlphaR05TransactionsAndInspectionTests
{
    private static readonly HostGeneBankTemplate SeedTemplate=
        new(GeneBankTestEnv.SeedItemId,0,null,null);

    private static GeneBankTestEnv CreateBankEnv(params (string Id,int Quantity)[] records)
    {
        return new GeneBankTestEnv(maxStack:10,seed:(core,save)=>
        {
            var bankRecords=new List<HostGeneBankRecordState>();
            foreach(var item in records)
            {
                var record=core.InitialMaterials.Create(GeneBankTestEnv.SpeciesId) with
                {
                    MaterialId=null,
                    Lineage=new LineageReference("family-"+item.Id,null,null,LineageStatus.Unknown)
                };
                save.Lifecycle.Track(record,item.Id,item.Quantity,GeneBankTestEnv.Time,"track-"+item.Id);
                Assert.True(save.Lifecycle.ChangeState(item.Id,"core.stored",GeneBankTestEnv.Time,
                    "store-"+item.Id,"test.store"));
                bankRecords.Add(new HostGeneBankRecordState(item.Id,item.Id,item.Quantity,SeedTemplate,false));
            }
            Assert.True(HostGeneBankStateCodec.TryWriteExtension(save,
                new HostGeneBankState(bankRecords),0));
        });
    }

    private static HostGeneBankPlanOutcome PlanWithdraw(GeneBankTestEnv env,
        IReadOnlyList<GeneticInventorySlot> physical,string recordId,int quantity,int expectedQuantity,
        int targetSlot,string prefix)
    {
        var (bank, bankRevision)=env.Bank();
        var record=bank.Find(recordId)??throw new InvalidOperationException("Missing bank record.");
        Assert.Equal(expectedQuantity,record.Quantity);
        return env.Planner().PlanWithdraw(
            env.WithdrawRequest(recordId,quantity,expectedQuantity,env.Store.Read().Revision,bankRevision,
                targetSlot:targetSlot,requestId:prefix),
            new[]{env.EmptyTarget(targetSlot)},env.Snapshot(physical.ToArray()),env.Ids(prefix),
            GeneBankTestEnv.Time);
    }

    [Fact]
    public void TenConsecutiveWithdrawalsAcrossSameBankPreserveConservationAndBindings()
    {
        var records=Enumerable.Range(0,10).Select(i=>("mat-"+i,1)).ToArray();
        var env=CreateBankEnv(records);
        var physical=new List<GeneticInventorySlot>();
        for(int i=0;i<10;i++)
        {
            string id="mat-"+i;
            var outcome=PlanWithdraw(env,physical,id,1,1,i,"seq-"+i);
            Assert.Equal(HostGeneBankPlanStatus.Prepared,outcome.Status);
            Assert.Equal(i,outcome.TargetSlot);
            Assert.Equal(2,outcome.Inventory!.Changes.Count);
            Assert.Equal(SeedTemplate,outcome.OutputTemplate);
            env.Commit(outcome);

            var state=env.Current();
            var material=state.Lifecycle.Find(id)!;
            Assert.Equal("core.active",material.State);
            Assert.Equal(1,material.Quantity);
            var projected=outcome.Projected!.Slots.Single(slot=>slot.Address==env.PlayerSlot(i));
            Assert.Equal(id,projected.MaterialId);
            Assert.Equal(1,projected.Quantity);
            Assert.DoesNotContain(outcome.Projected.Slots,
                slot=>slot.Address==HostGeneBankAddress.Create(id));
            physical.Add(new GeneticInventorySlot(env.PlayerSlot(i),id,1));

            var (bank,_)=env.Bank();
            Assert.Equal(9-i,bank.Records.Count);
            Assert.DoesNotContain(bank.Records,record=>record.RecordId==id);
            Assert.Equal(records.Sum(record=>record.Item2),
                bank.Records.Sum(record=>record.Quantity)+physical.Sum(slot=>slot.Quantity));
        }
        var finalState=env.Current();
        var finalMaterials=finalState.Lifecycle.Export().Materials;
        Assert.Equal(10,finalMaterials.Count);
        Assert.All(finalMaterials,material=>
        {
            Assert.Equal("core.active",material.State);
            Assert.Equal(1,material.Quantity);
        });
        Assert.Empty(env.Bank().State.Records);
        Assert.Equal(10,physical.Select(slot=>slot.MaterialId).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(10,env.Store.Read().Revision);
    }

    [Fact]
    public void RepeatedPartialWithdrawalsFromSameRecordKeepRemainderStoredAndChildrenDistinct()
    {
        var env=CreateBankEnv(("same",10));
        var physical=new List<GeneticInventorySlot>();
        for(int i=0;i<10;i++)
        {
            int expectedQuantity=10-i;
            var outcome=PlanWithdraw(env,physical,"same",1,expectedQuantity,i,"same-"+i);
            Assert.Equal(HostGeneBankPlanStatus.Prepared,outcome.Status);
            Assert.Equal(SeedTemplate,outcome.OutputTemplate);
            env.Commit(outcome);
            string outputId=expectedQuantity>1?"same-"+i+":new":"same";
            var state=env.Current();
            var output=state.Lifecycle.Find(outputId)!;
            Assert.Equal("core.active",output.State);
            Assert.Equal(1,output.Quantity);
            if(expectedQuantity>1)
            {
                var remainder=state.Lifecycle.Find("same")!;
                Assert.Equal("core.stored",remainder.State);
                Assert.Equal(expectedQuantity-1,remainder.Quantity);
                var (bank,_)=env.Bank();
                var record=Assert.Single(bank.Records);
                Assert.Equal("same",record.RecordId);
                Assert.Equal(expectedQuantity-1,record.Quantity);
            }
            else
            {
                Assert.Equal("core.active",state.Lifecycle.Find("same")!.State);
                Assert.Empty(env.Bank().State.Records);
            }
            physical.Add(new GeneticInventorySlot(env.PlayerSlot(i),outputId,1));
            Assert.Equal(10,physical.Sum(slot=>slot.Quantity)+env.Bank().State.Records.Sum(record=>record.Quantity));
        }
        Assert.Equal(10,physical.Select(slot=>slot.MaterialId).Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void AlternatingMaterialWithdrawalsAndFailuresPreserveStateAndIdempotency()
    {
        var env=CreateBankEnv(("a",5),("b",5));
        var physical=new List<GeneticInventorySlot>();
        for(int i=0;i<10;i++)
        {
            string id=i%2==0?"a":"b";
            int expected=5-i/2;
            var outcome=PlanWithdraw(env,physical,id,1,expected,i,"alt-"+i);
            Assert.Equal(HostGeneBankPlanStatus.Prepared,outcome.Status);
            env.Commit(outcome);
            string outputId=expected>1?"alt-"+i+":new":id;
            physical.Add(new GeneticInventorySlot(env.PlayerSlot(i),outputId,1));
            Assert.Equal(10,physical.Sum(slot=>slot.Quantity)+env.Bank().State.Records.Sum(record=>record.Quantity));
        }
        Assert.Empty(env.Bank().State.Records);
        Assert.Equal(10,physical.Select(slot=>slot.MaterialId).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(10,env.Store.Read().Revision);

        // 资源不足、无空间拒绝后不改变状态；复用同一 Prepared 事务提交保持幂等。
        var failureEnv=CreateBankEnv(("res",2));
        long revisionBefore=failureEnv.Store.Read().Revision;
        var tooMany=failureEnv.Planner().PlanWithdraw(
            failureEnv.WithdrawRequest("res",3,2,revisionBefore,1,targetSlot:0),
            new[]{failureEnv.EmptyTarget(0)},failureEnv.Snapshot(),failureEnv.Ids("too-many"),
            GeneBankTestEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.Rejected,tooMany.Status);
        Assert.Equal("host.bank.invalid_quantity",tooMany.ErrorCode);
        Assert.Equal(revisionBefore,failureEnv.Store.Read().Revision);
        Assert.Single(failureEnv.Bank().State.Records);

        var noSpace=failureEnv.Planner().PlanWithdraw(
            failureEnv.WithdrawRequest("res",2,2,revisionBefore,1),
            Array.Empty<HostGeneBankTargetSlot>(),failureEnv.Snapshot(),failureEnv.Ids("no-space"),
            GeneBankTestEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.Rejected,noSpace.Status);
        Assert.Equal("host.bank.no_space",noSpace.ErrorCode);
        Assert.Equal(revisionBefore,failureEnv.Store.Read().Revision);
        Assert.Single(failureEnv.Bank().State.Records);

        var success=PlanWithdraw(failureEnv,Array.Empty<GeneticInventorySlot>(),"res",2,2,0,"retry");
        Assert.Equal(HostGeneBankPlanStatus.Prepared,success.Status);
        failureEnv.Commit(success);
        long committedRevision=failureEnv.Store.Read().Revision;
        var transactions=new CoreTransactions(failureEnv.Store,failureEnv.Restore);
        var reused=transactions.Commit(success.Core!);
        Assert.Equal(TransactionStatus.Reused,reused.Status);
        Assert.Equal(committedRevision,failureEnv.Store.Read().Revision);
        Assert.Equal("core.active",failureEnv.Current().Lifecycle.Find("res")!.State);
        Assert.Empty(failureEnv.Bank().State.Records);
    }

    [Fact]
    public void WithdrawStateRoundTripsThroughCodecAndContinuesAfterReload()
    {
        var env=CreateBankEnv(("r1",2),("r2",2));
        var physical=new List<GeneticInventorySlot>();
        var first=PlanWithdraw(env,physical,"r1",2,2,0,"reload-first");
        Assert.Equal(HostGeneBankPlanStatus.Prepared,first.Status);
        env.Commit(first);
        physical.Add(new GeneticInventorySlot(env.PlayerSlot(0),"r1",2));

        var snapshot=env.Store.Read();
        string encoded=CoreSaveCodec.Encode(snapshot);
        Assert.True(CoreSaveCodec.TryDecode(encoded,out var decoded));
        Assert.NotNull(decoded);
        Assert.Equal(snapshot.Revision,decoded!.Revision);
        Assert.True(decoded.SaveId==GeneBankTestEnv.SaveId);
        var reloadedStore=new InMemoryCoreTransactionStore(decoded);
        Assert.True(env.Core.TryRestoreSave(GeneBankTestEnv.SaveId,decoded,out var restored));
        Assert.NotNull(restored);
        Assert.True(HostGeneBankStateCodec.TryReadExtension(restored,out var restoredBank,
            out int restoredBankRevision,out var bankError));
        Assert.Null(bankError);
        Assert.NotNull(restoredBank);
        Assert.Equal(2,restoredBankRevision);
        var r2=Assert.Single(restoredBank!.Records);
        Assert.Equal("r2",r2.RecordId);

        var inventory=env.Snapshot(physical.ToArray());
        var planner=new HostGeneBankPlanner(reloadedStore,
            value=>env.Core.TryRestoreSave(GeneBankTestEnv.SaveId,value,out var state)?state:null,
            env.Core.Bindings,env.Core.Merge,env.Core.EffectiveRuleFingerprint!,GeneBankTestEnv.SaveId,
            GeneBankTestEnv.PlayerContainer,_=>10);
        var request=env.WithdrawRequest("r2",2,2,decoded.Revision,restoredBankRevision,
            targetSlot:1,requestId:"reload-second");
        var second=planner.PlanWithdraw(request,new[]{env.EmptyTarget(1)},inventory,
            env.Ids("reload-second"),GeneBankTestEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.Prepared,second.Status);
        var commit=new CoreTransactions(reloadedStore,
            value=>env.Core.TryRestoreSave(GeneBankTestEnv.SaveId,value,out var state)?state:null)
            .Commit(second.Core!);
        Assert.Equal(TransactionStatus.Committed,commit.Status);
        Assert.True(env.Core.TryRestoreSave(GeneBankTestEnv.SaveId,reloadedStore.Read(),out var finalState));
        Assert.NotNull(finalState);
        Assert.Equal("core.active",finalState!.Lifecycle.Find("r1")!.State);
        Assert.Equal("core.active",finalState.Lifecycle.Find("r2")!.State);
        Assert.Equal(4,finalState.Lifecycle.Export().Materials.Sum(material=>material.Quantity));
        Assert.True(HostGeneBankStateCodec.TryReadExtension(finalState,out var finalBank,out _,out _));
        Assert.Empty(finalBank!.Records);
    }

    [Fact]
    public void SeedlingItemScanningAndReadOnlyInspectionResolveExplicitSeedlingRole()
    {
        const string owner="Demo.R05";
        const string speciesId=owner+".species.plant";
        const string seedItemId="(O)DemoSeedling";
        const string plantObjectId="DemoSeedling";
        var schema=new SchemaReference(owner+".schema",1);
        var pack=new GeneticContentPack
        {
            FormatVersion=1,
            OwnerId=owner,
            Version="1.0.0",
            Schemas=new[]
            {
                new GenomeSchema(schema,new[]{new ChromosomeSpec(1,20)},
                    new[]{new LocusSpec("Marker",1,10,new[]{new AlleleSpec("M",1),new AlleleSpec("m",0)})})
            },
            Species=new[]
            {
                new SpeciesDefinition(speciesId,schema,2,
                    new Dictionary<string,IReadOnlyList<string>>{["Marker"]=new[]{"M","m"}})
            },
            Bindings=new[]
            {
                new SpeciesBinding("stardew",seedItemId,MaterialRoles.Seed,speciesId),
                new SpeciesBinding("stardew",plantObjectId,MaterialRoles.Plant,speciesId),
                new SpeciesBinding("stardew",seedItemId,HostBreeding.SeedlingRole,speciesId)
            }
        };
        var loaded=ContentPackLoader.Load(new[]{new ContentPackSource(owner,
            System.Text.Json.JsonSerializer.Serialize(pack))});
        Assert.Empty(loaded.Errors);
        var core=Assert.IsType<GeneticsCore>(loaded.Core);
        core.FreezeRules();
        const string saveId="r05-save";
        var save=core.CreateSave(saveId);
        var record=core.InitialMaterials.Create(speciesId) with {MaterialId=null};
        save.Lifecycle.Track(record,"seedling-material",1,new GeneticTime("game:r05",1),"created");
        var binding=MaterialBindingCodec.Encode(new MaterialBinding(1,saveId,"seedling-material"));
        Func<string,TrackedMaterial?> find=id=>id=="seedling-material"?save.Lifecycle.Find("seedling-material"):null;

        Assert.Equal(speciesId,HostMaterialEntityLookupLogic.ResolvePhysicalItemSpecies(core.Bindings,seedItemId));
        Assert.Null(HostMaterialEntityLookupLogic.ResolvePhysicalItemSpecies(core.Bindings,"(T)Axe"));
        var lookup=HostMaterialEntityLookupLogic.ResolveItem(binding,seedItemId,1,saveId,core.Bindings,find);
        Assert.Equal(HostMaterialLookupStatus.Available,lookup.Status);
        Assert.True(lookup.Resolved);
        Assert.Equal(HostBreeding.SeedlingRole,lookup.Role);
        Assert.Equal(HostMaterialEntityKind.Item,lookup.EntityKind);

        var observed=new ObservedInventorySlot(new InventoryAddress("stardew.inventory","player:1","0"),
            binding,1,SpeciesId:HostMaterialEntityLookupLogic.ResolvePhysicalItemSpecies(core.Bindings,seedItemId),
            Kind:GeneticMaterialKind.Individual,PhysicalFingerprint:"seedling-fp",RequireSpeciesMapping:true);
        var scan=InventoryScan.Scan("stardew.inventory",0,saveId,new[]{observed},find);
        Assert.NotNull(scan.Snapshot);
        Assert.Empty(scan.Issues);
        var slot=Assert.Single(scan.Snapshot!.Slots);
        Assert.Equal("seedling-material",slot.MaterialId);
        var unmapped=InventoryScan.Scan("stardew.inventory",0,saveId,
            new[]{observed with{SpeciesId=null}},find);
        Assert.Null(unmapped.Snapshot);
        Assert.Contains(unmapped.Issues,issue=>issue.Code=="unmapped-species");

        // 种植时使用实验植株植物映射解析同一材料绑定；读档后的生命周期索引同样可解析。
        var plant=PlantBinding.Resolve(binding,saveId,"stardew",plantObjectId,core.Bindings,find);
        Assert.Equal(PlantBindingStatus.Resolved,plant.Status);
        Assert.Equal("seedling-material",plant.Binding?.Material?.Record.MaterialId);
        var exported=save.Export(0);
        Assert.True(core.TryRestoreSave(saveId,exported,out var restored));
        Assert.NotNull(restored);
        var restoredFind=restored!.Lifecycle.Find("seedling-material");
        Assert.NotNull(restoredFind);
        var restoredLookup=HostMaterialEntityLookupLogic.ResolveItem(binding,seedItemId,1,saveId,
            core.Bindings,restored.Lifecycle.Find);
        Assert.Equal(HostMaterialLookupStatus.Available,restoredLookup.Status);

        string container=File.ReadAllText(Path.Combine(RepoRoot(),"StardewGenetics.Host","SmapiItemContainer.cs"));
        Assert.Contains("HostMaterialEntityLookupLogic.ResolvePhysicalItemSpecies(bindings,item.QualifiedItemId)",
            container,StringComparison.Ordinal);
        string lookupLogic=File.ReadAllText(Path.Combine(RepoRoot(),"StardewGenetics.Host",
            "HostMaterialEntityLookupLogic.cs"));
        Assert.Contains("HostBreeding.SeedlingRole",lookupLogic,StringComparison.Ordinal);
        Assert.Contains("ResolvePhysicalItemSpecies",lookupLogic,StringComparison.Ordinal);
    }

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
}
