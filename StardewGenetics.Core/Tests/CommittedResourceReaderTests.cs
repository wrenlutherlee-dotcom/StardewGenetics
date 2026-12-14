using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Core.Api;
namespace StardewGenetics.Tests;
public sealed class CommittedResourceReaderTests
{
    [Fact]
    public void ExistingResourceCapabilityReadsNewCommit()
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        var save=core.CreateSave("save");
        var time=new GeneticTime("game",1);
        save.Lifecycle.Track(core.InitialMaterials.Create("pack.plant"),"a",10,time,"e0");
        CoreSaveState? Restore(CoreSaveSnapshot s)=>core.TryRestoreSave("save",s,out var state)?state:null;
        var store=new InMemoryCoreTransactionStore(save.Export(0));
        var reader=new CommittedResourceReader(store,Restore);
        var session=new ResourceSession(reader.Read,(_,_,_)=>true);
        var resources=session.ForOwner("pack");
        Assert.Equal(10,resources.FindMaterial("a")!.Quantity);
        var tx=new CoreTransactions(store,Restore);
        Assert.Equal(TransactionStatus.Prepared,tx.Prepare("tx","fp",0,
            state=>state.Lifecycle.ConsumeBatch("a",4,time,"e1"),out var prepared).Status);
        Assert.Equal(TransactionStatus.Committed,tx.Commit(prepared!).Status);
        Assert.Equal(6,resources.FindMaterial("a")!.Quantity);
        session.Close();
        Assert.Throws<InvalidOperationException>(()=>resources.FindMaterial("a"));
    }
}
