using StardewGenetics.Core.History;
using StardewGenetics.Core.Materials;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Core.Events;
using System.Security.Cryptography;
using System.Text.Json;

namespace StardewGenetics.Core.Api;

public enum BatchAction { Split, Merge, Consume }
public sealed record BatchRequest(BatchAction Action,string SourceId,int Quantity,GeneticTime Time,
    string? SecondId=null,string? OutputId=null,MergePolicy Policy=MergePolicy.SameGenotype,string? MixedFamilyId=null);

public interface IGeneticBatchOperations
{
    TransactionResult Execute(string requestId,long expectedRevision,BatchRequest request);
}

/// <summary>宿主授权的批次事务入口；不直接修改游戏物品。</summary>
public sealed class BatchTransactionSession
{
    private readonly CoreTransactions transactions;
    private readonly MaterialMergeService merge;
    private readonly Func<string,BatchRequest,bool> authorize;
    private readonly string rulesRevision;
    private bool closed;
    public BatchTransactionSession(CoreTransactions transactions,MaterialMergeService merge,string rulesRevision,
        Func<string,BatchRequest,bool> authorize)
    {
        this.transactions=transactions??throw new ArgumentNullException(nameof(transactions));
        this.merge=merge??throw new ArgumentNullException(nameof(merge));
        this.authorize=authorize??throw new ArgumentNullException(nameof(authorize));
        if(string.IsNullOrWhiteSpace(rulesRevision))throw new ArgumentException("Rules revision required.");
        this.rulesRevision=rulesRevision;
    }
    public void Close()=>closed=true;
    public IGeneticBatchOperations ForOwner(string owner)
    {
        if(closed)throw new InvalidOperationException("Session closed.");
        if(string.IsNullOrWhiteSpace(owner))throw new ArgumentException("Owner required.");
        return new Scoped(this,owner);
    }
    private sealed class Scoped:IGeneticBatchOperations
    {
        private readonly BatchTransactionSession s;
        private readonly string owner;
        public Scoped(BatchTransactionSession s,string owner){this.s=s;this.owner=owner;}
        public TransactionResult Execute(string requestId,long expectedRevision,BatchRequest request)
        {
            if(s.closed)throw new InvalidOperationException("Session closed.");
            if(request==null||string.IsNullOrWhiteSpace(requestId)||string.IsNullOrWhiteSpace(request.SourceId)||
                request.Time==null||!Enum.IsDefined(typeof(BatchAction),request.Action))
                return new(TransactionStatus.Rejected);
            if(!s.authorize(owner,request))throw new UnauthorizedAccessException();
            var id="batch:"+owner.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)+":"+owner+":"+requestId;
            var payload=JsonSerializer.Serialize(request);
            var fp=Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new[]{s.rulesRevision,payload})));
            var result=s.transactions.Prepare(id,fp,expectedRevision,state=>request.Action switch {
                BatchAction.Split=>request.OutputId!=null&&state.Lifecycle.SplitBatch(request.SourceId,request.OutputId,
                    request.Quantity,request.Time,id+":0",id+":1")!=null,
                BatchAction.Merge=>request.OutputId!=null&&request.SecondId!=null&&state.Lifecycle.MergeBatches(
                    request.SourceId,request.SecondId,request.OutputId,s.merge,request.Policy,request.Time,
                    id+":0",id+":1",id+":2",request.MixedFamilyId)!=null,
                BatchAction.Consume=>state.Lifecycle.ConsumeBatch(request.SourceId,request.Quantity,request.Time,id+":0"),
                _=>false
            },out var prepared,new[]{new GeneticEventDraft("core.batch."+request.Action.ToString().ToLowerInvariant(),
                request.OutputId??request.SourceId,payload)});
            return result.Status==TransactionStatus.Prepared?s.transactions.Commit(prepared!):result;
        }
    }
}
