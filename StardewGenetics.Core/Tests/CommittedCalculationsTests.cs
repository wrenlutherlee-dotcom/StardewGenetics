using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Engineering;
using StardewGenetics.Core.Operations;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Core.Api;
namespace StardewGenetics.Tests;
public sealed class CommittedCalculationsTests
{
    private sealed class Store:ICoreTransactionStore
    {
        private readonly InMemoryCoreTransactionStore inner;
        public bool Fail;
        public Store(CoreSaveSnapshot initial)=>inner=new(initial);
        public CoreSaveSnapshot Read()=>inner.Read();
        public TransactionReceipt? Find(string id)=>inner.Find(id);
        public bool TryCommit(long revision,CoreSaveSnapshot next,TransactionReceipt receipt)=>
            !Fail&&inner.TryCommit(revision,next,receipt);
    }
    [Fact]
    public void FailedCommitDoesNotExposeResultAndCommittedEntrySurvivesReconstruction()
    {
        var core=new GeneticsCore();
        var save=core.CreateSave("save");
        CoreSaveState? Restore(CoreSaveSnapshot s)=>core.TryRestoreSave("save",s,out var state)?state:null;
        var store=new Store(save.Export(0)){Fail=true};
        bool recovery=false;
        var service=new CommittedCalculations(store,Restore,()=>recovery);
        var request=new OperationRequest("unknown",Array.Empty<GeneticRecord>());
        var failed=service.Engineering("id","rules",request);
        Assert.Equal(CalculationStatus.Conflict,failed.Status);
        Assert.Null(failed.Entry);
        Assert.Empty(Restore(store.Read())!.Operations!.Export());
        store.Fail=false;
        recovery=true;
        Assert.Equal(CalculationStatus.InProgress,service.Engineering("id","rules",request).Status);
        recovery=false;
        var result=service.Engineering("id","rules",request);
        Assert.Equal(CalculationStatus.Calculated,result.Status);
        Assert.NotNull(result.Entry);
        Assert.Equal(1,store.Read().Revision);
        service=new CommittedCalculations(store,Restore,()=>false);
        var reused=service.Engineering("id","rules",request);
        Assert.Equal(CalculationStatus.Reused,reused.Status);
        Assert.Equal(result.Entry!.RequestFingerprint,reused.Entry!.RequestFingerprint);
        Assert.Equal(result.Entry.Result.Error,reused.Entry.Result.Error);
        Assert.Equal(CalculationStatus.Conflict,service.Engineering("id","changed",request).Status);
        Assert.Equal(1,store.Read().Revision);
        Assert.Single(Restore(store.Read())!.Operations!.Export());
        var session=new OperationSession(core,save,"rules",(owner,op)=>owner=="allowed",committed:service);
        Assert.Throws<UnauthorizedAccessException>(()=>session.ForOwner("denied").CalculateEngineering("2",request));
        var api=session.ForOwner("allowed");
        Assert.Equal(CalculationStatus.Calculated,api.CalculateEngineering("2",request).Status);
        session.Close();
        Assert.Throws<InvalidOperationException>(()=>api.CalculateEngineering("3",request));
        Assert.Equal(2,store.Read().Revision);
    }
}
