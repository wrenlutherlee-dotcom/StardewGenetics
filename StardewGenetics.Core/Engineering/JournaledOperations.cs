using StardewGenetics.Core.Operations;

namespace StardewGenetics.Core.Engineering;

/// <summary>可选计算日志适配器。指纹必须覆盖输入身份、版本、参数及规则版本。</summary>
public sealed class JournaledOperations
{
    private readonly OperationRegistry registry;
    private readonly CalculationJournal<OperationResult> journal;
    public JournaledOperations(OperationRegistry registry)
    {
        this.registry=registry;
        journal=new(result=>result with {
            Products=Array.AsReadOnly(result.Products.Select(OperationRegistry.Snapshot).ToArray())
        });
    }
    public CalculationReceipt<OperationResult> Calculate(string id,string fingerprint,OperationRequest request)
        =>journal.Calculate(id,fingerprint,()=>registry.Execute(request));
    public IReadOnlyList<CalculationEntry<OperationResult>> Export()=>journal.Export();
    public bool Restore(IEnumerable<CalculationEntry<OperationResult>> entries)=>journal.Restore(entries);
}
