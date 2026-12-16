using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Operations;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;
namespace StardewGenetics.Tests;
public sealed class MaturityPreparationTests
{
    [Theory]
    [InlineData(0.0)]
    [InlineData(1.0)]
    public void MaturityCommitsOnceEvenWithoutMutation(double chance)
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0),new AlleleSpec("A",1)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        Assert.True(core.Mutations.Register(new("pack.mutation",schema,"mature","A","a","A",chance,Array.Empty<AlleleCondition>())));
        var save=core.CreateSave("save");
        save.Lifecycle.Track(core.InitialMaterials.Create("pack.plant"),"plant",1,new GeneticTime("game",1),"created");
        var store=new InMemoryCoreTransactionStore(save.Export(0));
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)=>core.TryRestoreSave("save",snapshot,out var state)?state:null;
        var service=new MaturityPreparation(store,Restore,core.Mutations,new CalculationRandom(new byte[32]));
        var time=new GeneticTime("game",2);
        Assert.Equal(TransactionStatus.Prepared,service.Prepare("plant",0,"rules",0,"mature",time,1,out var prepared).Status);
        Assert.Single(prepared!.Events);
        Assert.Equal(TransactionStatus.Committed,new CoreTransactions(store,Restore).Commit(prepared).Status);
        var plant=Restore(store.Read())!.Lifecycle.Find("plant")!;
        Assert.All(plant.Record.Material.Genes["A"],a=>Assert.Equal(chance==1?"A":"a",a));
        Assert.Equal(TransactionStatus.Reused,service.Prepare("plant",0,"rules",1,"mature",time,1,out _).Status);
        Assert.Equal(TransactionStatus.Conflict,service.Prepare("plant",0,"rules",1,"mature",time,2,out _).Status);
        // 跨日重试不能仅凭稳定事务 ID 认定为同一请求。
        var later=new GeneticTime("game",10002);
        Assert.Equal(TransactionStatus.Conflict,service.Prepare("plant",0,"rules",1,"mature",later,1,out var retry).Status);
        Assert.Null(retry);
        Assert.Equal(1,store.Read().Revision);
        Assert.Equal(TransactionStatus.Prepared,service.Prepare("plant",1,"rules",1,"mature",later,1,out var next).Status);
        Assert.Equal(TransactionStatus.Committed,new CoreTransactions(store,Restore).Commit(next!).Status);
        Assert.Equal(2,store.Read().Revision);
        Assert.True(MaturityPreparation.HasReceipt(store,"plant",0));
        Assert.True(MaturityPreparation.HasReceipt(store,"plant",1));
        Assert.False(MaturityPreparation.HasReceipt(store,"plant",2));
        Assert.False(MaturityPreparation.HasReceipt(store,"other",0));
        var death=new BiologicalDeathPreparation(store,Restore);
        Assert.Equal(TransactionStatus.Prepared,death.Prepare("plant",2,later,"season",out var dying).Status);
        Assert.Equal(TransactionStatus.Committed,death.Commit(dying!).Status);
        Assert.Equal(TransactionStatus.Reused,death.Prepare("plant",3,new("game",20002),"season",out var repeated).Status);
        Assert.Null(repeated);
        var dead=Restore(store.Read())!.Lifecycle.Find("plant")!;
        Assert.Equal(BiologicalStatus.Dead,dead.BiologicalStatus);
        Assert.Equal("core.active",dead.State);
        Assert.Equal(1,dead.Quantity);
        Assert.Equal(later,dead.UpdatedAt);
        Assert.Equal(TransactionStatus.Rejected,service.Prepare("plant",2,"rules",3,"mature",later,1,out _).Status);
        Assert.Equal(3,store.Read().Revision);
    }
}
