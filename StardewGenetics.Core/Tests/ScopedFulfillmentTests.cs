using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Engineering;
using StardewGenetics.Core.Operations;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;
namespace StardewGenetics.Tests;
public sealed class ScopedFulfillmentTests
{
    [Fact]
    public void OwnerScopeAndAuthorizationAreRequired()
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        var source=new GeneticRecord(1,new GeneticMaterial(new GeneticIdentity("pack.plant",schema),
            GeneticMaterialKind.Gamete,1,new Dictionary<int,int>{[1]=1},
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a"}}));
        CoreSaveState? Restore(CoreSaveSnapshot s)=>core.TryRestoreSave("save",s,out var state)?state:null;
        var save=core.CreateSave("save");
        var store=new InMemoryCoreTransactionStore(save.Export(0));
        var operations=new OperationSession(core,save,"rules",(_,_)=>true,
            committed:new CommittedCalculations(store,Restore,()=>false));
        var result=operations.ForOwner("alice").CalculateEngineering("copy",new(BasicOperations.Copy,new[]{source}));
        Assert.True(result.Entry!.Result.Success);
        var tx=new CoreTransactions(store,Restore);
        var session=new ScopedFulfillmentSession(new FulfillmentTransactions(tx),(owner,_,_)=>owner!="denied");
        var fp=result.Entry.RequestFingerprint;
        Assert.Equal(TransactionStatus.Rejected,session.PrepareEngineering("bob","tx","fp",1,"copy",fp,(_,_)=>true,out _).Status);
        Assert.Equal(TransactionStatus.Rejected,session.PrepareEngineering("denied","tx","fp",1,"copy",fp,(_,_)=>true,out _).Status);
        Assert.Equal(TransactionStatus.Prepared,session.PrepareEngineering("alice","tx","fp",1,"copy",fp,(_,_)=>true,out var prepared).Status);
        Assert.Equal(TransactionStatus.Committed,tx.Commit(prepared!).Status);
        session.Close();
        Assert.Equal(TransactionStatus.Rejected,session.PrepareEngineering("alice","other","fp",2,"copy",fp,(_,_)=>true,out _).Status);
    }
}
