using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;

namespace StardewGenetics.Core.Engineering;

public sealed record CarrierDefinition(string Id,int MaxPloidy,IReadOnlyList<GeneticMaterialKind> AllowedKinds);
public sealed record GeneticCarrier(string Id,string DefinitionId,GeneticRecord? Content=null);

/// <summary>空容器不具有物种或结构身份；装载不改变遗传材料。</summary>
public sealed class CarrierService
{
    public bool IsFrozen {get;private set;}
    public void Freeze()=>IsFrozen=true;
    public IReadOnlyList<CarrierDefinition> Export()=>Array.AsReadOnly(definitions.Values.OrderBy(x=>x.Id,StringComparer.Ordinal).ToArray());
    private readonly MaterialValidation validation;
    private readonly Dictionary<string,CarrierDefinition> definitions=new(StringComparer.Ordinal);
    public CarrierService(DefinitionRegistry registry)=>validation=new(registry);

    public bool Register(CarrierDefinition definition)=>
        !IsFrozen && definition!=null && !string.IsNullOrWhiteSpace(definition.Id) && definition.MaxPloidy>=0 &&
        definition.AllowedKinds!=null && definition.AllowedKinds.Count>0 &&
        definition.AllowedKinds.All(k=>Enum.IsDefined(typeof(GeneticMaterialKind),k)) &&
        definitions.TryAdd(definition.Id,definition with {
            AllowedKinds=Array.AsReadOnly(definition.AllowedKinds.Distinct().ToArray())
        });

    public bool IsValid(GeneticCarrier carrier)=>
        carrier!=null && !string.IsNullOrWhiteSpace(carrier.Id) &&
        definitions.TryGetValue(carrier.DefinitionId,out var definition) &&
        (carrier.Content==null || Fits(definition,carrier.Content));

    private bool Fits(CarrierDefinition definition,GeneticRecord content)=>
        validation.Validate(content).Count==0 &&
        definition.AllowedKinds.Contains(content.Material.Kind) &&
        content.Material.Ploidy<=definition.MaxPloidy &&
        content.Material.Chromosomes.Values.All(n=>n<=definition.MaxPloidy) &&
        content.Material.Genes.Values.All(a=>a.Count<=definition.MaxPloidy);

    public bool TryLoad(GeneticCarrier carrier,GeneticRecord content,out GeneticCarrier result)
    {
        result=carrier;
        if(!IsValid(carrier) || carrier.Content!=null || content==null ||
            !Fits(definitions[carrier.DefinitionId],content)) return false;
        result=carrier with { Content=OperationRegistry.Snapshot(content) };
        return true;
    }

    public bool TryTransfer(GeneticCarrier source,GeneticCarrier target,
        out GeneticCarrier emptied,out GeneticCarrier loaded)
    {
        emptied=source; loaded=target;
        if(!IsValid(source) || !IsValid(target) || source.Id==target.Id || source.Content==null ||
            !TryLoad(target,source.Content,out var next)) return false;
        emptied=source with { Content=null }; loaded=next;
        return true;
    }
}
