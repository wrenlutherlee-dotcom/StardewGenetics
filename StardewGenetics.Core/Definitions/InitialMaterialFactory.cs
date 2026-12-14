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

    public GeneticRecord Create(string speciesId) => CreateTemplate(speciesId, null);

    /// <summary>Choose an untracked founder using relative weights after optional filtering.</summary>
    public GeneticRecord? Select(string speciesId, Random random, Func<GeneticRecord,bool>? predicate = null)
    {
        ArgumentNullException.ThrowIfNull(random);
        if (!definitions.TryGetSpecies(speciesId, out var species))
            throw new ArgumentException("Unknown species.", nameof(speciesId));
        if (species!.InitialPopulation.Count == 0)
        {
            var fallback = Create(speciesId);
            return predicate == null || predicate(fallback) ? fallback : null;
        }
        var candidates = new List<(GeneticRecord Record, int Weight)>();
        long total = 0;
        foreach (var entry in species.InitialPopulation)
        {
            var record = CreateTemplate(speciesId, entry.Genes);
            if (predicate != null && !predicate(record)) continue;
            candidates.Add((record, entry.Weight));
            total += entry.Weight;
        }
        if (candidates.Count == 0) return null;
        if (candidates.Count == 1) return candidates[0].Record;
        long ticket = random.NextInt64(total);
        foreach (var candidate in candidates)
        {
            if (ticket < candidate.Weight) return candidate.Record;
            ticket -= candidate.Weight;
        }
        throw new InvalidOperationException("Invalid population weight.");
    }

    private GeneticRecord CreateTemplate(string speciesId,
        IReadOnlyDictionary<string,IReadOnlyList<string>>? template)
    {
        if(string.IsNullOrWhiteSpace(speciesId) ||
            !definitions.TryGetSpecies(speciesId,out var species) ||
            !definitions.TryGetSchema(species!.Schema,out var schema))
            throw new ArgumentException("Unknown species or schema.",nameof(speciesId));
        var counts=schema!.Chromosomes.ToDictionary(c=>c.Number,c=>species.InitialPloidy);
        var genes=(template ?? species.InitialGenes).ToDictionary(p=>p.Key,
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
