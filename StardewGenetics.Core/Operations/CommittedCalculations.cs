using StardewGenetics.Core.Engineering;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Core.Operations;

/// <summary>可信宿主串行调用；计算日志与核心快照一起提交，不消耗实际资源。</summary>
public sealed class CommittedCalculations
{
    private readonly ICoreTransactionStore store;
    private readonly CoreTransactions transactions;
    private readonly Func<CoreSaveSnapshot,CoreSaveState?> restore;
    private readonly Func<bool> recoveryPending;
    public CommittedCalculations(ICoreTransactionStore store,Func<CoreSaveSnapshot,CoreSaveState?> restore,Func<bool> recoveryPending)
    {this.store=store;this.restore=restore;this.recoveryPending=recoveryPending;transactions=new(store,restore);}
    public CalculationReceipt<OperationResult> Engineering(string id,string revision,OperationRequest request)=>
        Execute("engineering",id,s=>s.Operations!.CalculateCanonical(id,revision,request));
    public CalculationReceipt<ReproductionOutcome> Reproduction(string id,string revision,string ruleId,
        ReproductionParent first,ReproductionParent? second=null)=>
        Execute("reproduction",id,s=>s.Reproduction!.Calculate(id,revision,ruleId,first,second));
    private CalculationReceipt<T> Execute<T>(string domain,string id,Func<CoreSaveState,CalculationReceipt<T>> calculate)
    {
        if(recoveryPending())return new(CalculationStatus.InProgress);
        var current=store.Read();
        var state=restore(current)??throw new InvalidOperationException("Invalid committed state.");
        var result=calculate(state);
        if(result.Status!=CalculationStatus.Calculated)return result;
        var entry=result.Entry??throw new InvalidOperationException("Missing calculation entry.");
        var txId="calculation:"+domain+":"+id;
        CalculationReceipt<T>? candidateResult=null;
        // 将首次计算的完整候选快照提交，避免准备阶段再次抽取随机数。
        var next=state.Export(checked(current.Revision+1));
        if(restore(next)==null)return new(CalculationStatus.Conflict);
        var prepared=new PreparedTransaction(txId,entry.RequestFingerprint,current.Revision,CoreSaveCodec.Encode(next));
        var committed=transactions.Commit(prepared);
        if(committed.Status==TransactionStatus.Committed)return result;
        if(committed.Status==TransactionStatus.Reused)
        {
            var latest=restore(store.Read());
            if(latest!=null)candidateResult=calculate(latest);
            if(candidateResult?.Status==CalculationStatus.Reused)return candidateResult;
        }
        return new(CalculationStatus.Conflict);
    }
}
