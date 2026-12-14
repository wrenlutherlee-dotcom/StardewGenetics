using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Engineering;
using StardewGenetics.Core.Operations;

namespace StardewGenetics.Core.Reproduction;

/// <summary>直接生殖的可恢复计算日志；不提交游戏资源事务。</summary>
public sealed class JournaledReproduction
{
    private readonly ReproductionPipeline pipeline;
    private readonly CalculationJournal<ReproductionOutcome> journal=new(Snapshot);
    private readonly Func<string,string,ReproductionPipeline>? requestPipeline;
    public JournaledReproduction(ReproductionPipeline pipeline,Func<string,string,ReproductionPipeline>? requestPipeline=null)
    {this.pipeline=pipeline;this.requestPipeline=requestPipeline;}

    private static ReproductionOutcome Snapshot(ReproductionOutcome result)=>result with {
        Offspring=result.Offspring==null?null:OperationRegistry.Snapshot(result.Offspring),
        Errors=result.Errors==null?null:Array.AsReadOnly(result.Errors.ToArray()),
        Assessment=result.Assessment is {} a?a with {
            Abnormalities=Array.AsReadOnly(a.Abnormalities.ToArray()),
            Reasons=Array.AsReadOnly(a.Reasons.ToArray())
        }:null
    };

    public CalculationReceipt<ReproductionOutcome> Calculate(string id,string rulesRevision,string ruleId,
        ReproductionParent first,ReproductionParent? second=null,bool transferConfirmed=false,
        string? resolverRevision=null,Func<GeneticRecord,GeneticRecord,string?>? resolveOffspring=null)
    {
        if(resolveOffspring!=null && string.IsNullOrWhiteSpace(resolverRevision))
            throw new ArgumentException("Resolver revision required.",nameof(resolverRevision));
        var a=first with { Record=OperationRegistry.Snapshot(first.Record) };
        var b=second==null?null:second with { Record=OperationRegistry.Snapshot(second.Record) };
        var inputs=b==null?new[]{a.Record}:new[]{a.Record,b.Record};
        var identities=b==null?new[]{a.IndividualId}:new[]{a.IndividualId,b.IndividualId};
        var fingerprint=RequestFingerprint.Compute("core.reproduction."+ruleId,rulesRevision,inputs,
            new Dictionary<string,string>{
                ["transferConfirmed"]=transferConfirmed?"true":"false",
                ["resolverRevision"]=resolverRevision??"",
                ["hasResolver"]=resolveOffspring==null?"false":"true"
            },identities);
        return journal.Calculate(id,fingerprint,()=>(requestPipeline?.Invoke(id,fingerprint)??pipeline).Execute(ruleId,a,b,transferConfirmed,resolveOffspring));
    }

    public IReadOnlyList<CalculationEntry<ReproductionOutcome>> Export()=>journal.Export();
    public bool Restore(IEnumerable<CalculationEntry<ReproductionOutcome>> entries)=>journal.Restore(entries);
}
