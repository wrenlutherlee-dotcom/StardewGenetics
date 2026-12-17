using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Tests;

public sealed class ClonalProductionPreparationTests
{
    private sealed class Fixture
    {
        internal readonly GeneticsCore Core=new();
        internal readonly InMemoryCoreTransactionStore Store;
        internal readonly Func<CoreSaveSnapshot,CoreSaveState?> Restore;
        internal readonly ClonalProductionPreparation Preparation;
        internal readonly InventoryAddress Source=new("game","player","0");
        internal readonly InventoryAddress Output=new("game","machine","0");
        internal const string InputObject="(O)400";
        internal const string OutputObject="(O)472";

        internal Fixture(bool clonalRule=true,int sourceQuantity=3)
        {
            var schema=new SchemaReference("pack.schema",1);
            Assert.Empty(Core.Definitions.RegisterSchema(new GenomeSchema(schema,
                new[]{new ChromosomeSpec(1,100)},
                new[]{new LocusSpec("Color",1,10,new[]{new AlleleSpec("a",0),new AlleleSpec("A",1)})})));
            Assert.Empty(Core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
                new Dictionary<string,IReadOnlyList<string>>{["Color"]=new[]{"A","a"}})));
            Assert.True(Core.Bindings.Register(new("game",InputObject,MaterialRoles.Harvest,"pack.plant")));
            Assert.True(Core.Bindings.Register(new("game",OutputObject,MaterialRoles.Seed,"pack.plant")));
            if(clonalRule)
                Assert.Empty(Core.ReproductionRules.Register(new("pack.clone","pack.plant",
                    ReproductionMode.Clonal,TransferMode.Direct,Array.Empty<string>())));
            Assert.True(Core.Development.Register(new("pack.plant",2,4,2,4,new[]{"Color"},
                Array.Empty<string>(),Array.Empty<string>())));
            Core.FreezeRules();
            var save=Core.CreateSave("save");
            var time=new GeneticTime("game",1);
            var record=save.Lineage.Found(Core.InitialMaterials.Create("pack.plant"),"source-node","source-family");
            save.Lifecycle.Track(record,"source",sourceQuantity,time,"source-created");
            Store=new InMemoryCoreTransactionStore(save.Export(0));
            Restore=snapshot=>Core.TryRestoreSave("save",snapshot,out var state)?state:null;
            Preparation=new ClonalProductionPreparation(Store,Restore,Core.Bindings,
                (rule,saveId,id,fingerprint,individual,parent)=>Core.CreateClonalOutcome(
                    saveId,id,fingerprint,rule,individual,parent));
        }

        internal GeneticInventorySnapshot Inventory(int sourceQuantity=3)
            =>new("game",0,new[]{new GeneticInventorySlot(Source,"source",sourceQuantity)});
    }

    [Fact]
    public void ClonalProductionConsumesInputAndCreatesIndependentCloneBatch()
    {
        var fixture=new Fixture();
        var inventory=fixture.Inventory();
        var intent=fixture.Preparation.Prepare("rules",0,inventory,fixture.Source,1,
            fixture.Output,"clone",3,"game",Fixture.InputObject,MaterialRoles.Harvest,
            Fixture.OutputObject,MaterialRoles.Seed,"pack.clone",new("game",1));
        Assert.NotNull(intent);
        Assert.Equal(2,intent!.Inventory.Changes.Count);
        var sourceChange=intent.Inventory.Changes.Single(change=>change.Address==fixture.Source);
        Assert.Equal(2,sourceChange.After!.Quantity);
        Assert.Equal("source",sourceChange.After.MaterialId);
        var outputChange=intent.Inventory.Changes.Single(change=>change.Address==fixture.Output);
        Assert.Null(outputChange.Before);
        Assert.Equal("clone",outputChange.After!.MaterialId);
        Assert.Equal(3,outputChange.After.Quantity);

        var commit=new CoreTransactions(fixture.Store,fixture.Restore).Commit(intent.Core);
        Assert.Equal(TransactionStatus.Committed,commit.Status);
        var state=fixture.Restore(fixture.Store.Read())!;
        var source=state.Lifecycle.Find("source")!;
        var clone=state.Lifecycle.Find("clone")!;
        Assert.Equal(2,source.Quantity);
        Assert.Equal("core.active",source.State);
        Assert.Equal(3,clone.Quantity);
        Assert.Equal("core.active",clone.State);
        Assert.Equal(source.Record.Material.Genes["Color"].ToArray(),
            clone.Record.Material.Genes["Color"].ToArray());
        Assert.NotNull(clone.Record.Lineage);
        Assert.Equal(source.Record.Lineage!.FamilyId,clone.Record.Lineage!.FamilyId);
        Assert.Equal(source.Record.Lineage.Generation,clone.Record.Lineage.Generation);
        Assert.Equal("pack.clone",clone.Record.Annotations.Origin!.OperationId);

    }

    [Fact]
    public void FullInputConsumptionTerminatesSourceAndCreatesOutput()
    {
        var fixture=new Fixture(sourceQuantity:1);
        var inventory=fixture.Inventory(1);
        var intent=fixture.Preparation.Prepare("rules",0,inventory,fixture.Source,1,
            fixture.Output,"clone",2,"game",Fixture.InputObject,MaterialRoles.Harvest,
            Fixture.OutputObject,MaterialRoles.Seed,"pack.clone",new("game",1));
        Assert.NotNull(intent);
        Assert.Null(intent!.Inventory.Changes.Single(change=>change.Address==fixture.Source).After);
        Assert.Equal(TransactionStatus.Committed,
            new CoreTransactions(fixture.Store,fixture.Restore).Commit(intent.Core).Status);
        var state=fixture.Restore(fixture.Store.Read())!;
        Assert.Equal("core.consumed",state.Lifecycle.Find("source")!.State);
        Assert.Equal(1,state.Lifecycle.Find("source")!.Quantity);
        Assert.Equal("core.active",state.Lifecycle.Find("clone")!.State);
        Assert.Equal(2,state.Lifecycle.Find("clone")!.Quantity);
    }

    [Fact]
    public void RejectsMissingClonalRuleAndWrongSpeciesMapping()
    {
        var fixture=new Fixture(clonalRule:false);
        var inventory=fixture.Inventory();
        Assert.Null(fixture.Preparation.Prepare("rules",0,inventory,fixture.Source,1,
            fixture.Output,"clone",1,"game",Fixture.InputObject,MaterialRoles.Harvest,
            Fixture.OutputObject,MaterialRoles.Seed,"pack.clone",new("game",1)));

        var validRule=new Fixture();
        Assert.Null(validRule.Preparation.Prepare("rules",0,validRule.Inventory(),validRule.Source,1,
            validRule.Output,"clone",1,"game",Fixture.InputObject,MaterialRoles.Harvest,
            "(O)999",MaterialRoles.Seed,"pack.clone",new("game",1)));
        Assert.Null(validRule.Preparation.Prepare("rules",0,validRule.Inventory(),validRule.Source,0,
            validRule.Output,"clone",1,"game",Fixture.InputObject,MaterialRoles.Harvest,
            Fixture.OutputObject,MaterialRoles.Seed,"pack.clone",new("game",1)));
        Assert.Null(validRule.Preparation.Prepare("rules",0,validRule.Inventory(),validRule.Source,1,
            validRule.Source,"clone",1,"game",Fixture.InputObject,MaterialRoles.Harvest,
            Fixture.OutputObject,MaterialRoles.Seed,"pack.clone",new("game",1)));
    }

    [Fact]
    public void RejectsOccupiedOutputSlotOrExistingOutputMaterialIdentity()
    {
        var fixture=new Fixture();
        var occupied=new GeneticInventorySnapshot("game",0,new[]{
            new GeneticInventorySlot(fixture.Source,"source",3),
            new GeneticInventorySlot(fixture.Output,"existing",1)});
        Assert.Null(fixture.Preparation.Prepare("rules",0,occupied,fixture.Source,1,
            fixture.Output,"clone",1,"game",Fixture.InputObject,MaterialRoles.Harvest,
            Fixture.OutputObject,MaterialRoles.Seed,"pack.clone",new("game",1)));
        var existingMaterial=new GeneticInventorySnapshot("game",0,new[]{
            new GeneticInventorySlot(fixture.Source,"source",3),
            new GeneticInventorySlot(new("game","player","1"),"clone",1)});
        Assert.Null(fixture.Preparation.Prepare("rules",0,existingMaterial,fixture.Source,1,
            fixture.Output,"clone",1,"game",Fixture.InputObject,MaterialRoles.Harvest,
            Fixture.OutputObject,MaterialRoles.Seed,"pack.clone",new("game",1)));
    }

    [Fact]
    public void InvalidClockTimeIsRejectedWithoutPreparingTransaction()
    {
        var fixture=new Fixture();
        Assert.Null(fixture.Preparation.Prepare("rules",0,fixture.Inventory(),fixture.Source,1,
            fixture.Output,"clone",1,"game",Fixture.InputObject,MaterialRoles.Harvest,
            Fixture.OutputObject,MaterialRoles.Seed,"pack.clone",new("game",-1)));
        Assert.Null(fixture.Preparation.Prepare("rules",0,fixture.Inventory(),fixture.Source,1,
            fixture.Output,"clone",1,"game",Fixture.InputObject,MaterialRoles.Harvest,
            Fixture.OutputObject,MaterialRoles.Seed,"pack.clone",new("",1)));
        Assert.Equal(0L,fixture.Store.Read().Revision);
        Assert.NotNull(fixture.Preparation.Prepare("rules",0,fixture.Inventory(),fixture.Source,1,
            fixture.Output,"clone",1,"game",Fixture.InputObject,MaterialRoles.Harvest,
            Fixture.OutputObject,MaterialRoles.Seed,"pack.clone",new("game",1)));
    }

    [Fact]
    public void PreparedTransactionIsIdempotentAndConflictingReplayIsRejected()
    {
        var fixture=new Fixture();
        var inventory=fixture.Inventory();
        var first=fixture.Preparation.Prepare("rules",0,inventory,fixture.Source,1,
            fixture.Output,"clone",1,"game",Fixture.InputObject,MaterialRoles.Harvest,
            Fixture.OutputObject,MaterialRoles.Seed,"pack.clone",new("game",1));
        Assert.NotNull(first);
        var second=fixture.Preparation.Prepare("rules",0,inventory,fixture.Source,1,
            fixture.Output,"clone",1,"game",Fixture.InputObject,MaterialRoles.Harvest,
            Fixture.OutputObject,MaterialRoles.Seed,"pack.clone",new("game",1));
        Assert.NotNull(second);
        Assert.Equal(first!.Core.Id,second!.Core.Id);
        Assert.Equal(first.Core.Fingerprint,second.Core.Fingerprint);
        Assert.Equal(TransactionStatus.Committed,
            new CoreTransactions(fixture.Store,fixture.Restore).Commit(first.Core).Status);
        var replay=new CoreTransactions(fixture.Store,fixture.Restore).Commit(first.Core);
        Assert.Equal(TransactionStatus.Reused,replay.Status);
        var conflict=fixture.Preparation.Prepare("rules",1,fixture.Inventory(),fixture.Source,1,
            fixture.Output,"clone",1,"game",Fixture.InputObject,MaterialRoles.Harvest,
            Fixture.OutputObject,MaterialRoles.Seed,"pack.clone",new("game",1));
        Assert.Null(conflict);
    }
}
