using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Tests;

public sealed class PollinationTransactionTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FertilizationSurvivesReloadAndRegistersOffspringOnce(bool regrows)
    {
        var defs=new DefinitionRegistry();
        var schema=new SchemaReference("Pack.Schema",1);
        Assert.Empty(defs.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("Color",1,10,new[]{new AlleleSpec("A",1),new AlleleSpec("a",0)})})));
        Assert.Empty(defs.RegisterSpecies(new SpeciesDefinition("Pack.Plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["Color"]=new[]{"A","a"}})));
        var rules=new ReproductionRegistry(defs);
        Assert.Empty(rules.Register(new("Pack.Cross","Pack.Plant",ReproductionMode.CrossFertilization,
            TransferMode.Pollination,Array.Empty<string>())));
        var development=new DevelopmentRules(defs);
        Assert.True(development.Register(new("Pack.Plant",2,4,2,4,new[]{"Color"},Array.Empty<string>(),Array.Empty<string>())));
        var kernel=new ContractGeneticKernel(defs,new ChromosomeSegregation(defs),
            new SegregationOptions(SegregationMode.SingleGamete),new Random(1));
        PollinationService Factory()=>new(defs,rules,development,new GametePermissions(),_=>kernel,new Random(2));
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)=>CoreSaveState.TryRestore(defs,"save",snapshot,out var state,createPollination:Factory)?state:null;
        var save=CoreSaveState.Create(defs,"save",createPollination:Factory);
        var mother=save.Lineage.Found(new InitialMaterialFactory(defs).Create("Pack.Plant"),"mother-node","mother-family");
        var father=save.Lineage.Found(new InitialMaterialFactory(defs).Create("Pack.Plant"),"father-node","father-family");
        var time=new GeneticTime("game",1);
        save.Lifecycle.Track(mother,"mother",1,time,"mother-created");
        save.Lifecycle.Track(father,"father",1,time,"father-created");
        var store=new InMemoryCoreTransactionStore(save.Export(0));
        var transfer=new PollinationPreparation(store,Restore);
        var candidates=new[]{new PollenCandidate(new ReproductionParent("father",father),1)};
        Assert.Equal(TransactionStatus.Rejected,transfer.Prepare("mother",0,"Pack.Cross",0,
            candidates.Concat(candidates).ToArray(),10,20,out var duplicate).Status);
        Assert.Null(duplicate);
        Assert.Equal(0L,store.Read().Revision);
        Assert.Null(store.Find(PollinationCycleIdentity.Create("mother",0)));
        Assert.Equal(TransactionStatus.Prepared,transfer.Prepare("mother",0,"Pack.Cross",0,candidates,10,20,out var p).Status);
        Assert.Equal(TransactionStatus.Committed,transfer.Commit(p!).Status);
        Assert.Equal(TransactionStatus.Reused,transfer.Prepare("mother",0,"Pack.Cross",1,candidates,11,20,out _).Status);
        Assert.True(InMemoryCoreTransactionStore.TryRestore(store.Export(),Restore,out var restored));
        var fertilize=new PollinationFertilizationPreparation(restored!,Restore);
        Assert.Equal(TransactionStatus.Prepared,fertilize.Prepare("mother",0,1,11,out var f).Status);
        Assert.Equal(TransactionStatus.Committed,fertilize.Commit(f!).Status);
        Assert.Equal(TransactionStatus.Reused,fertilize.Prepare("mother",0,2,12,out _).Status);
        Assert.True(InMemoryCoreTransactionStore.TryRestore(restored!.Export(),Restore,out var reloaded));
        Assert.True(PollinationOffspringReceipt.TryRead(reloaded!,"mother",0,out var result));
        Assert.Equal(ReproductionStatus.Formed,result!.Status);
        var candidate=Restore(reloaded!.Read())!;
        Assert.True(PollinationOffspringRegistration.TryRegister(reloaded,candidate,"mother",0,new GeneticTime("game",2)));
        var seed=candidate.Lifecycle.Find(PollinationOffspringRegistration.MaterialId("mother",0));
        Assert.NotNull(seed);
        Assert.Equal(1,seed!.Record.Lineage!.Generation);
        Assert.False(PollinationOffspringRegistration.TryRegister(reloaded,candidate,"mother",0,new GeneticTime("game",2)));
        Assert.NotNull(Restore(candidate.Export(3)));

        var bindings=new SpeciesBindings(defs);
        Assert.True(bindings.Register(new("game","plant",MaterialRoles.Plant,"Pack.Plant")));
        Assert.True(bindings.Register(new("game","plant",MaterialRoles.Seed,"Pack.Plant")));
        Assert.True(bindings.Register(new("game","fruit",MaterialRoles.Harvest,"Pack.Plant")));
        var plant=new InventoryAddress("game","field","0");
        var donor=new InventoryAddress("game","field","1");
        var fruit=new InventoryAddress("game","player","0");
        var seedSlot=new InventoryAddress("game","player","1");
        var inventory=new GeneticInventorySnapshot("game",0,new[]{
            new GeneticInventorySlot(plant,"mother",1),
            new GeneticInventorySlot(donor,"father",1)});
        var harvest=new HarvestPreparation(reloaded,Restore,bindings);
        var outputs=new[]{new HarvestOutputRequest(fruit,"fruit",1,999,2)};
        // Host 可以使用不同的实际种子 ID，不能依赖植株 ID 的种子映射别名。
        Assert.True(bindings.Register(new("game","qualified-seed",MaterialRoles.Seed,"Pack.Plant")));
        Assert.Null(harvest.PrepareMany("rules",2,inventory,plant,"game","plant","fruit",
            outputs,0,regrows,new GeneticTime("game",2),offspringOutput:seedSlot,
            offspringObjectId:"missing-seed"));
        var intent=harvest.PrepareMany("rules",2,inventory,plant,"game","plant","fruit",
            outputs,0,regrows,new GeneticTime("game",2),offspringOutput:seedSlot,
            offspringObjectId:"qualified-seed");
        Assert.NotNull(intent);
        Assert.True(InventoryTransactionValidation.TryValidate(reloaded.Read(),intent!.Core,
            inventory,intent.Inventory,Restore,out var projected));
        var seedChange=Assert.Single(intent.Inventory.Changes.Where(x=>x.Address==seedSlot));
        Assert.Equal(0,seedChange.OutputQuality);
        Assert.Equal(seed.Record.MaterialId,seedChange.After!.MaterialId);
        Assert.Equal(1,seedChange.After.Quantity);
        Assert.Single(intent.Inventory.Changes.Where(x=>x.After?.MaterialId==
            PollinationOffspringRegistration.MaterialId("mother",0)));
        Assert.True(CoreSaveCodec.TryDecode(intent.Core.CandidateJson,out var next));
        var after=Restore(next!)!;
        Assert.Equal(regrows?"core.active":"core.consumed",after.Lifecycle.Find("mother")!.State);
        Assert.Equal(1,after.Lifecycle.Find(seedChange.After.MaterialId)!.Record.Lineage!.Generation);
        Assert.Equal(TransactionStatus.Committed,new CoreTransactions(reloaded,Restore).Commit(intent.Core).Status);
        Assert.Null(harvest.PrepareMany("rules",3,projected!,plant,"game","plant","fruit",
            new[]{new HarvestOutputRequest(new("game","player","2"),"fruit2",1,999,0)},
            0,regrows,new GeneticTime("game",3),offspringOutput:new("game","player","3")));
        Assert.False(PollinationOffspringReceipt.TryRead(reloaded,"mother",1,out _));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ExpiredTransferSurvivesReloadAndAllowsHarvestWithoutSeed(bool regrows)
    {
        var defs=new DefinitionRegistry();
        var schema=new SchemaReference("Pack.Schema",1);
        Assert.Empty(defs.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("Color",1,10,new[]{new AlleleSpec("A",1),new AlleleSpec("a",0)})})));
        Assert.Empty(defs.RegisterSpecies(new SpeciesDefinition("Pack.Plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["Color"]=new[]{"A","a"}})));
        var rules=new ReproductionRegistry(defs);
        Assert.Empty(rules.Register(new("Pack.Cross","Pack.Plant",ReproductionMode.CrossFertilization,
            TransferMode.Pollination,Array.Empty<string>())));
        var development=new DevelopmentRules(defs);
        Assert.True(development.Register(new("Pack.Plant",2,4,2,4,new[]{"Color"},Array.Empty<string>(),Array.Empty<string>())));
        var kernel=new ContractGeneticKernel(defs,new ChromosomeSegregation(defs),
            new SegregationOptions(SegregationMode.SingleGamete),new Random(1));
        PollinationService Factory()=>new(defs,rules,development,new GametePermissions(),_=>kernel,new Random(2));
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)=>CoreSaveState.TryRestore(defs,"save",snapshot,out var state,createPollination:Factory)?state:null;
        var save=CoreSaveState.Create(defs,"save",createPollination:Factory);
        var mother=save.Lineage.Found(new InitialMaterialFactory(defs).Create("Pack.Plant"),"mother-node","mother-family");
        var father=save.Lineage.Found(new InitialMaterialFactory(defs).Create("Pack.Plant"),"father-node","father-family");
        var time=new GeneticTime("game",1);
        save.Lifecycle.Track(mother,"mother",1,time,"mother-created");
        save.Lifecycle.Track(father,"father",1,time,"father-created");
        var store=new InMemoryCoreTransactionStore(save.Export(0));
        var transfer=new PollinationPreparation(store,Restore);
        var candidates=new[]{new PollenCandidate(new ReproductionParent("father",father),1)};
        Assert.Equal(TransactionStatus.Prepared,transfer.Prepare("mother",0,"Pack.Cross",0,candidates,10,20,out var p).Status);
        Assert.Equal(TransactionStatus.Committed,transfer.Commit(p!).Status);
        Assert.Equal(TransactionStatus.Reused,transfer.Prepare("mother",0,"Pack.Cross",1,candidates,11,20,out _).Status);
        Assert.True(InMemoryCoreTransactionStore.TryRestore(store.Export(),Restore,out var restored));
        var fertilize=new PollinationFertilizationPreparation(restored!,Restore);
        Assert.Equal(TransactionStatus.Prepared,fertilize.Prepare("mother",0,1,20,out var f).Status);
        Assert.Equal(TransactionStatus.Committed,fertilize.Commit(f!).Status);
        Assert.Equal(TransactionStatus.Reused,fertilize.Prepare("mother",0,2,21,out _).Status);
        Assert.True(InMemoryCoreTransactionStore.TryRestore(restored!.Export(),Restore,out var reloaded));
        Assert.True(PollinationOffspringReceipt.TryRead(reloaded!,"mother",0,out var result));
        Assert.Equal(ReproductionStatus.Rejected,result!.Status);
        var bindings=new SpeciesBindings(defs);
        Assert.True(bindings.Register(new("game","plant",MaterialRoles.Plant,"Pack.Plant")));
        Assert.True(bindings.Register(new("game","plant",MaterialRoles.Seed,"Pack.Plant")));
        Assert.True(bindings.Register(new("game","fruit",MaterialRoles.Harvest,"Pack.Plant")));
        var plant=new InventoryAddress("game","field","0");
        var donor=new InventoryAddress("game","field","1");
        var fruit=new InventoryAddress("game","player","0");
        var seedSlot=new InventoryAddress("game","player","1");
        var inventory=new GeneticInventorySnapshot("game",0,new[]{
            new GeneticInventorySlot(plant,"mother",1),
            new GeneticInventorySlot(donor,"father",1)});
        var harvest=new HarvestPreparation(reloaded,Restore,bindings);
        var outputs=new[]{new HarvestOutputRequest(fruit,"fruit",1,999,2)};
        var intent=harvest.Prepare("rules",2,inventory,plant,fruit,"game","plant","fruit",
            "fruit",0,1,999,regrows,new GeneticTime("game",2),quality:2);
        Assert.NotNull(harvest.PrepareMany("rules",2,inventory,plant,"game","plant","fruit",
            outputs.Concat(new[]{new HarvestOutputRequest(new("game","player","2"),"fruit2",1,999,0)}).ToArray(),
            0,regrows,new GeneticTime("game",2)));
        Assert.NotNull(intent);
        Assert.True(InventoryTransactionValidation.TryValidate(reloaded.Read(),intent!.Core,
            inventory,intent.Inventory,Restore,out var projected));
        Assert.Null(result.Offspring);
        Assert.False(PollinationOffspringRegistration.TryRegister(reloaded,Restore(reloaded.Read())!,
            "mother",0,new GeneticTime("game",2)));
        Assert.Null(harvest.PrepareMany("rules",2,inventory,plant,"game","plant","fruit",
            outputs,0,regrows,new GeneticTime("game",2),offspringOutput:seedSlot));
        Assert.Single(intent!.Inventory.Changes.Where(x=>x.Address==fruit));
        Assert.DoesNotContain(intent.Inventory.Changes,x=>x.Address==seedSlot);
        Assert.Equal(TransactionStatus.Committed,new CoreTransactions(reloaded,Restore).Commit(intent.Core).Status);
        var after=Restore(reloaded.Read())!;
        Assert.Equal(regrows?"core.active":"core.consumed",after.Lifecycle.Find("mother")!.State);
        Assert.Null(after.Lifecycle.Find(PollinationOffspringRegistration.MaterialId("mother",0)));
        Assert.False(PollinationOffspringReceipt.TryRead(reloaded,"mother",1,out _));
    }
}
