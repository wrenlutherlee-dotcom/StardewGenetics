using System.Collections.ObjectModel;
using StardewGenetics.Core.Contracts;

namespace StardewGenetics.Core.Definitions;

/// <summary>从注册模板创建初始个体，不执行突变或生成家系。</summary>
public sealed class InitialMaterialFactory
{
    private readonly DefinitionRegistry definitions;
    private readonly MaterialValidation validation;
    public InitialMaterialFactory(DefinitionRegistry definitions)
    { this.definitions=definitions; validation=new(definitions); }

    public GeneticRecord CreateFounder(string speciesId,Lineage.LineageService lineage,string nodeId,string familyId)
        =>lineage.Found(Create(speciesId),nodeId,familyId);

    public GeneticRecord Create(string speciesId)
    {
        if(string.IsNullOrWhiteSpace(speciesId) ||
            !definitions.TryGetSpecies(speciesId,out var species) ||
            !definitions.TryGetSchema(species!.Schema,out var schema))
            throw new ArgumentException("Unknown species or schema.",nameof(speciesId));
        var counts=schema!.Chromosomes.ToDictionary(c=>c.Number,c=>species.InitialPloidy);
        var genes=species.InitialGenes.ToDictionary(p=>p.Key,
            p=>(IReadOnlyList<string>)Array.AsReadOnly(p.Value.ToArray()),StringComparer.Ordinal);
        var material=new GeneticMaterial(
            new GeneticIdentity(species.Id,species.Schema,DefinitionFingerprint.Compute(schema,species)),
            GeneticMaterialKind.Individual,species.InitialPloidy,
            new ReadOnlyDictionary<int,int>(counts),
            new ReadOnlyDictionary<string,IReadOnlyList<string>>(genes));
        var record=new GeneticRecord(1,material);
        if(validation.Validate(record,RuleCompatibility.Strict).Count!=0)
            throw new InvalidOperationException("Registered template produced invalid material.");
        return record;
    }
}
