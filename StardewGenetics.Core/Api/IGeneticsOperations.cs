using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Core.Engineering;
using StardewGenetics.Core.Operations;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Runtime;

namespace StardewGenetics.Core.Api;

/// <summary>存档级计算能力；结果仅供宿主验证和提交，不代表资源已消耗。</summary>
public interface IGeneticsOperations
{
    TransactionResult ExecuteBatch(string requestId,long expectedRevision,BatchRequest request);
    CalculationReceipt<OperationResult> CalculateEngineering(string requestId,OperationRequest request);
    CalculationReceipt<ReproductionOutcome> CalculateReproduction(string requestId,string ruleId,
        ReproductionParent first,ReproductionParent? second=null);
}

/// <summary>可信宿主绑定存档、调用者及规则修订号；不向拓展公开事务候选状态。</summary>
public sealed class OperationSession
{
    private readonly GeneticsCore core;
    private readonly CoreSaveState save;
    private readonly string revision;
    private readonly BatchTransactionSession? batches;
    private readonly CommittedCalculations? committed;
    private readonly Func<string,string,bool> authorize;
    private readonly Func<string,GeneticRecord,bool>? authorizeMaterial;
    public bool IsClosed {get;private set;}

    public OperationSession(GeneticsCore core,CoreSaveState save,string rulesRevision,
        Func<string,string,bool> authorize,BatchTransactionSession? batches=null,CommittedCalculations? committed=null,Func<string,GeneticRecord,bool>? authorizeMaterial=null)
    {
        if(string.IsNullOrWhiteSpace(rulesRevision)) throw new ArgumentException("Rules revision required.");
        this.core=core;this.save=save;revision=rulesRevision;this.batches=batches;this.committed=committed;
        this.authorizeMaterial=authorizeMaterial;
        this.authorize=authorize??throw new ArgumentNullException(nameof(authorize));
        if(save.Operations==null || save.Reproduction==null)
            throw new ArgumentException("Calculation services required.");
    }
    public void Close(){IsClosed=true;batches?.Close();}
    public IGeneticsOperations ForOwner(string ownerId)
    {
        if(IsClosed) throw new InvalidOperationException("Operation session closed.");
        if(string.IsNullOrWhiteSpace(ownerId)) throw new ArgumentException("Owner required.");
        return new Scoped(this,ownerId);
    }

    private sealed class Scoped : IGeneticsOperations
    {
        private readonly OperationSession session;
        private readonly string owner;
        internal Scoped(OperationSession session,string owner){this.session=session;this.owner=owner;}
        private string Check(string requestId,string operationId)
        {
            if(session.IsClosed) throw new InvalidOperationException("Operation session closed.");
            if(string.IsNullOrWhiteSpace(requestId)||string.IsNullOrWhiteSpace(operationId))
                throw new ArgumentException("Request and operation IDs required.");
            if(!session.authorize(owner,operationId)) throw new UnauthorizedAccessException();
            // 长度前缀防止不同所有者的请求 ID 拼接冲突。
            return owner.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)+":"+owner+requestId;
        }
        private void Validate(GeneticRecord record)
        {
            if(session.core.Validation.Validate(record).Count!=0)
                throw new ArgumentException("Invalid genetic material.");
            if(session.authorizeMaterial!=null && !session.authorizeMaterial(owner,record))
                throw new UnauthorizedAccessException("Material access denied.");
        }
        public TransactionResult ExecuteBatch(string requestId,long expectedRevision,BatchRequest request)
        {
            if(session.IsClosed)throw new InvalidOperationException("Operation session closed.");
            if(request==null)return new(TransactionStatus.Rejected);
            Check(requestId,"core.batch."+request.Action.ToString().ToLowerInvariant());
            if(session.batches==null)return new(TransactionStatus.Rejected);
            return session.batches.ForOwner(owner).Execute(requestId,expectedRevision,request);
        }
        public CalculationReceipt<OperationResult> CalculateEngineering(string requestId,OperationRequest request)
        {
            if(request==null || request.Inputs==null) throw new ArgumentException("Invalid request.");
            var id=Check(requestId,request.OperationId);
            foreach(var input in request.Inputs) Validate(input);
            return session.committed!=null?session.committed.Engineering(id,session.revision,request):session.save.Operations!.CalculateCanonical(id,session.revision,request);
        }
        public CalculationReceipt<ReproductionOutcome> CalculateReproduction(string requestId,string ruleId,
            ReproductionParent first,ReproductionParent? second=null)
        {
            if(first==null || string.IsNullOrWhiteSpace(ruleId)) throw new ArgumentException("Invalid parents or rule.");
            var id=Check(requestId,"core.reproduction."+ruleId);
            Validate(first.Record);
            if(second!=null) Validate(second.Record);
            return session.committed!=null?session.committed.Reproduction(id,session.revision,ruleId,first,second):session.save.Reproduction!.Calculate(id,session.revision,ruleId,first,second);
        }
    }
}
