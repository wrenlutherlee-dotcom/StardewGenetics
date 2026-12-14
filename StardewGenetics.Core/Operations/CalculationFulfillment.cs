using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Core.Engineering;
using StardewGenetics.Core.Reproduction;

namespace StardewGenetics.Core.Operations;

public enum CalculationDomain { Engineering, Reproduction }
public sealed record FulfillmentReceipt(CalculationDomain Domain,string CalculationId,string Fingerprint,string TransactionId);
/// <summary>仅可信宿主在隔离事务候选状态中调用；不直接操作游戏库存。</summary>
public sealed class CalculationFulfillment
{
    private readonly Dictionary<(CalculationDomain,string),FulfillmentReceipt> entries=new();
    public FulfillmentReceipt? Find(CalculationDomain domain,string id)=>entries.GetValueOrDefault((domain,id));
    public IReadOnlyList<FulfillmentReceipt> Export()=>Array.AsReadOnly(entries.Values.OrderBy(e=>e.Domain)
        .ThenBy(e=>e.CalculationId,StringComparer.Ordinal).ToArray());
    internal static bool Valid(FulfillmentReceipt e,CoreSaveSnapshot snapshot)
    {
        if(e==null||string.IsNullOrWhiteSpace(e.CalculationId)||string.IsNullOrWhiteSpace(e.Fingerprint)||
            string.IsNullOrWhiteSpace(e.TransactionId))return false;
        return e.Domain switch {
            CalculationDomain.Engineering=>snapshot.OperationJournal?.Any(x=>x.Id==e.CalculationId&&
                x.RequestFingerprint==e.Fingerprint&&x.Result.Success)==true,
            CalculationDomain.Reproduction=>snapshot.ReproductionJournal?.Any(x=>x.Id==e.CalculationId&&
                x.RequestFingerprint==e.Fingerprint&&x.Result.Offspring!=null)==true,
            _=>false
        };
    }
    internal bool Restore(CoreSaveSnapshot snapshot)
    {
        if(entries.Count!=0||snapshot.Fulfillments==null)return false;
        var candidate=new Dictionary<(CalculationDomain,string),FulfillmentReceipt>();
        foreach(var e in snapshot.Fulfillments)
            if(!Valid(e,snapshot)||!candidate.TryAdd((e.Domain,e.CalculationId),e))return false;
        foreach(var pair in candidate)entries.Add(pair.Key,pair.Value);
        return true;
    }
    internal bool Mark(FulfillmentReceipt receipt)=>entries.TryAdd((receipt.Domain,receipt.CalculationId),receipt);
}

/// <summary>宿主提供授权及资源变化函数；只准备候选事务，实际库存须经联合事务协调器。</summary>
public sealed class FulfillmentTransactions
{
    private readonly CoreTransactions transactions;
    public FulfillmentTransactions(CoreTransactions transactions)=>this.transactions=transactions;
    public TransactionResult PrepareEngineering(string transactionId,string fingerprint,long revision,
        string calculationId,string calculationFingerprint,Func<CoreSaveState,OperationResult,bool> apply,
        out PreparedTransaction? prepared)=>
        transactions.Prepare(transactionId,fingerprint,revision,state=>{
            var entry=state.Operations?.Export().FirstOrDefault(x=>x.Id==calculationId);
            if(entry==null||entry.RequestFingerprint!=calculationFingerprint||!entry.Result.Success||
                state.Fulfillments.Find(CalculationDomain.Engineering,calculationId)!=null)return false;
            return apply(state,entry.Result)&&state.Fulfillments.Mark(new(CalculationDomain.Engineering,
                calculationId,calculationFingerprint,transactionId));
        },out prepared);
    public TransactionResult PrepareReproduction(string transactionId,string fingerprint,long revision,
        string calculationId,string calculationFingerprint,Func<CoreSaveState,ReproductionOutcome,bool> apply,
        out PreparedTransaction? prepared)=>
        transactions.Prepare(transactionId,fingerprint,revision,state=>{
            var entry=state.Reproduction?.Export().FirstOrDefault(x=>x.Id==calculationId);
            if(entry==null||entry.RequestFingerprint!=calculationFingerprint||entry.Result.Offspring==null||
                state.Fulfillments.Find(CalculationDomain.Reproduction,calculationId)!=null)return false;
            return apply(state,entry.Result)&&state.Fulfillments.Mark(new(CalculationDomain.Reproduction,
                calculationId,calculationFingerprint,transactionId));
        },out prepared);
}
