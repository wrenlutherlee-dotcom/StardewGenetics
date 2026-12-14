using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Engineering;
using StardewGenetics.Core.Operations;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Core.History;
namespace StardewGenetics.Tests;
public sealed class CalculationFulfillmentTests
{
    [Fact]
    public void SuccessfulCopyCanBeFulfilledOnlyOnceAcrossRestore()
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
        var store=new InMemoryCoreTransactionStore(core.CreateSave("save").Export(0));
        var calc=new CommittedCalculations(store,Restore,()=>false);
        var result=calc.Engineering("copy","rules",new(BasicOperations.Copy,new[]{source}));
        Assert.Equal(CalculationStatus.Calculated,result.Status);
        Assert.True(result.Entry!.Result.Success);
        var fp=result.Entry.RequestFingerprint;
        var tx=new CoreTransactions(store,Restore);
        var fulfillment=new FulfillmentTransactions(tx);
        bool Apply(CoreSaveState state,OperationResult output)
        {
            state.Lifecycle.Track(Assert.Single(output.Products),"product",1,new GeneticTime("game",1),"created");
            return state.Lifecycle.Find("product")!=null;
        }
        Assert.Equal(TransactionStatus.Rejected,fulfillment.PrepareEngineering("bad","bad",1,"copy","wrong",Apply,out _).Status);
        Assert.Equal(TransactionStatus.Rejected,fulfillment.PrepareEngineering("failed","failed",1,"copy",fp,(_,_)=>false,out _).Status);
        Assert.Equal(TransactionStatus.Prepared,fulfillment.PrepareEngineering("first","first",1,"copy",fp,Apply,out var first).Status);
        Assert.Equal(TransactionStatus.Prepared,fulfillment.PrepareEngineering("second","second",1,"copy",fp,Apply,out var second).Status);
        Assert.Equal(TransactionStatus.Committed,tx.Commit(first!).Status);
        Assert.Equal(TransactionStatus.Conflict,tx.Commit(second!).Status);
        var restored=Restore(store.Read())!;
        Assert.Equal("first",restored.Fulfillments.Find(CalculationDomain.Engineering,"copy")!.TransactionId);
        Assert.Equal(1,restored.Lifecycle.Find("product")!.Quantity);
        fulfillment=new FulfillmentTransactions(new CoreTransactions(store,Restore));
        Assert.Equal(TransactionStatus.Rejected,fulfillment.PrepareEngineering("third","third",2,"copy",fp,Apply,out _).Status);
        Assert.Null(Restore(store.Read() with {Fulfillments=new[]{new FulfillmentReceipt(CalculationDomain.Engineering,"copy","wrong","first")}}));
    }
}
