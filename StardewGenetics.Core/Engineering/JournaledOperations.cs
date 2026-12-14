using StardewGenetics.Core.Operations;

namespace StardewGenetics.Core.Engineering;

/// <summary>可选计算日志适配器。指纹必须覆盖输入身份、版本、参数及规则版本。</summary>
public sealed class JournaledOperations
{
    private readonly OperationRegistry registry;
    private readonly CalculationJournal<OperationResult> journal;
    private readonly Func<Random> randomFactory;
    private readonly Func<string,string,Random>? requestRandom;
    public JournaledOperations(OperationRegistry registry,Func<Random>? randomFactory=null,Func<string,string,Random>? requestRandom=null)
    {
        this.registry=registry;
        this.requestRandom=requestRandom;
        this.randomFactory=randomFactory??(()=>new Random());
        journal=new(result=>result with {
            Products=Array.AsReadOnly(result.Products.Select(OperationRegistry.Snapshot).ToArray())
        });
    }
    public CalculationReceipt<OperationResult> Calculate(string id,string fingerprint,OperationRequest request)
        =>journal.Calculate(id,fingerprint,()=>registry.Execute(request,(requestRandom?.Invoke(id,fingerprint)??randomFactory())));
    /// <summary>从请求快照自动生成指纹；规则修订号由宿主提供。</summary>
    public CalculationReceipt<OperationResult> CalculateCanonical(string id,string rulesRevision,
        OperationRequest request,IReadOnlyList<string>? inputIdentities=null)
    {
        var safe=request with {
            Inputs=Array.AsReadOnly(request.Inputs.Select(OperationRegistry.Snapshot).ToArray()),
            Parameters=request.Parameters?.ToDictionary(p=>p.Key,p=>p.Value,StringComparer.Ordinal)
        };
        var fingerprint=RequestFingerprint.Compute(safe.OperationId,rulesRevision,safe.Inputs,safe.Parameters,inputIdentities);
        return journal.Calculate(id,fingerprint,()=>registry.Execute(safe,(requestRandom?.Invoke(id,fingerprint)??randomFactory())));
    }
    public IReadOnlyList<CalculationEntry<OperationResult>> Export()=>journal.Export();
    public bool Restore(IEnumerable<CalculationEntry<OperationResult>> entries)=>journal.Restore(entries);
}
