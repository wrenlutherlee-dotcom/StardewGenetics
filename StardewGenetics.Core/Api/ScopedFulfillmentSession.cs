using StardewGenetics.Core.Operations;
using StardewGenetics.Core.Engineering;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Core.Api;

/// <summary>可信宿主使用的兑现准备入口；调用者不能指定其他所有者的计算标识。</summary>
public sealed class ScopedFulfillmentSession
{
    private readonly FulfillmentTransactions fulfillment;
    private readonly Func<string,CalculationDomain,string,bool> authorize;
    public bool IsClosed {get;private set;}
    public ScopedFulfillmentSession(FulfillmentTransactions fulfillment,Func<string,CalculationDomain,string,bool> authorize)
    {
        this.fulfillment=fulfillment??throw new ArgumentNullException(nameof(fulfillment));
        this.authorize=authorize??throw new ArgumentNullException(nameof(authorize));
    }
    public void Close()=>IsClosed=true;
    private static string Scope(string owner,string id)=>owner.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)+":"+owner+id;
    private bool Allowed(string owner,CalculationDomain domain,string id,string transactionId)=>
        !IsClosed&&!string.IsNullOrWhiteSpace(owner)&&!string.IsNullOrWhiteSpace(id)&&
        !string.IsNullOrWhiteSpace(transactionId)&&authorize(owner,domain,id);
    public TransactionResult PrepareEngineering(string owner,string transactionId,string fingerprint,long revision,
        string calculationId,string calculationFingerprint,Func<CoreSaveState,OperationResult,bool> apply,out PreparedTransaction? prepared)
    {
        prepared=null;
        if(!Allowed(owner,CalculationDomain.Engineering,calculationId,transactionId))return new(TransactionStatus.Rejected);
        return fulfillment.PrepareEngineering("fulfillment:"+Scope(owner,transactionId),fingerprint,revision,
            Scope(owner,calculationId),calculationFingerprint,apply,out prepared);
    }
    public TransactionResult PrepareReproduction(string owner,string transactionId,string fingerprint,long revision,
        string calculationId,string calculationFingerprint,Func<CoreSaveState,ReproductionOutcome,bool> apply,out PreparedTransaction? prepared)
    {
        prepared=null;
        if(!Allowed(owner,CalculationDomain.Reproduction,calculationId,transactionId))return new(TransactionStatus.Rejected);
        return fulfillment.PrepareReproduction("fulfillment:"+Scope(owner,transactionId),fingerprint,revision,
            Scope(owner,calculationId),calculationFingerprint,apply,out prepared);
    }
}
