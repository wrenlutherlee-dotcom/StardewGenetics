using System.Collections.ObjectModel;
using StardewGenetics.Core.Contracts;

namespace StardewGenetics.Core.Definitions;

public enum DefinitionError
{
    InvalidIdentity, DuplicateIdentity, InvalidChromosome, InvalidLocus,
    DuplicateLocusAddress, InvalidAllele, MissingSchema, InvalidTemplate, Frozen
}

/// <summary>注册时复制定义；查询返回不可修改的集合。注册阶段由宿主串行执行。</summary>
public sealed class DefinitionRegistry
{
    public bool IsFrozen {get;private set;}
    public void Freeze()=>IsFrozen=true;
    private readonly Dictionary<SchemaReference,GenomeSchema> schemas = new();
    private readonly Dictionary<string,SpeciesDefinition> species = new(StringComparer.Ordinal);

    public IReadOnlyList<GenomeSchema> ExportSchemas()=>Array.AsReadOnly(schemas.Values.OrderBy(x=>x.Identity.Id,StringComparer.Ordinal).ThenBy(x=>x.Identity.Version).ToArray());
    public IReadOnlyList<SpeciesDefinition> ExportSpecies()=>Array.AsReadOnly(species.Values.OrderBy(x=>x.Id,StringComparer.Ordinal).ToArray());
    public bool TryGetSchema(SchemaReference id, out GenomeSchema? schema)
    {
        if (id is null) { schema = null; return false; }
        return schemas.TryGetValue(id, out schema);
    }
    public bool TryGetSpecies(string id, out SpeciesDefinition? definition)
    {
        if (id is null) { definition = null; return false; }
        return species.TryGetValue(id, out definition);
    }

    public IReadOnlyList<DefinitionError> RegisterSchema(GenomeSchema? schema)
    {
        if(IsFrozen)return new[]{DefinitionError.Frozen};
        if (schema?.Identity is not { IsValid: true }) return new[] { DefinitionError.InvalidIdentity };
        if (schemas.ContainsKey(schema.Identity)) return new[] { DefinitionError.DuplicateIdentity };
        if (schema.Chromosomes == null || schema.Chromosomes.Count == 0 ||
            schema.Chromosomes.Any(c => c == null || c.Number <= 0 || c.Length <= 0) ||
            schema.Chromosomes.Select(c => c.Number).Distinct().Count() != schema.Chromosomes.Count)
            return new[] { DefinitionError.InvalidChromosome };
        var chromosomes = schema.Chromosomes.ToDictionary(c => c.Number);
        if (schema.Loci == null || schema.Loci.Count == 0 ||
            schema.Loci.Any(l => l == null || string.IsNullOrWhiteSpace(l.Id) ||
                !chromosomes.TryGetValue(l.Chromosome, out var c) || l.Position < 0 || l.Position > c.Length) ||
            schema.Loci.Select(l => l.Id).Distinct(StringComparer.Ordinal).Count() != schema.Loci.Count)
            return new[] { DefinitionError.InvalidLocus };
        if (schema.Loci.Select(l => (l.Chromosome, l.Position)).Distinct().Count() != schema.Loci.Count)
            return new[] { DefinitionError.DuplicateLocusAddress };
        if (schema.Loci.Any(l => l.Alleles == null || l.Alleles.Count == 0 ||
            l.Alleles.Any(a => a == null || string.IsNullOrWhiteSpace(a.Id)) ||
            l.Alleles.Select(a => a.Id).Distinct(StringComparer.Ordinal).Count() != l.Alleles.Count))
            return new[] { DefinitionError.InvalidAllele };
        var snapshot = schema with
        {
            Chromosomes = Array.AsReadOnly(schema.Chromosomes.ToArray()),
            Loci = Array.AsReadOnly(schema.Loci.Select(l => l with
            { Alleles = Array.AsReadOnly(l.Alleles.ToArray()) }).ToArray())
        };
        schemas.Add(snapshot.Identity, snapshot);
        return Array.Empty<DefinitionError>();
    }

    public IReadOnlyList<DefinitionError> RegisterSpecies(SpeciesDefinition? definition)
    {
        if(IsFrozen)return new[]{DefinitionError.Frozen};
        if (definition == null || string.IsNullOrWhiteSpace(definition.Id) ||
            definition.Schema is not { IsValid: true })
            return new[] { DefinitionError.InvalidIdentity };
        if (species.ContainsKey(definition.Id)) return new[] { DefinitionError.DuplicateIdentity };
        if (!schemas.TryGetValue(definition.Schema, out var schema)) return new[] { DefinitionError.MissingSchema };
        if (definition.InitialPloidy <= 0 || definition.InitialGenes == null || definition.InitialGenes.Count == 0)
            return new[] { DefinitionError.InvalidTemplate };
        var loci = schema.Loci.ToDictionary(l => l.Id, StringComparer.Ordinal);
        foreach (var (id, copies) in definition.InitialGenes)
            if (string.IsNullOrWhiteSpace(id) || !loci.TryGetValue(id, out var locus) || copies == null ||
                copies.Count != definition.InitialPloidy ||
                copies.Any(a => !locus.Alleles.Any(x => x.Id == a)))
                return new[] { DefinitionError.InvalidTemplate };
        if (definition.InitialPopulation == null || definition.InitialPopulation.Count > 10000)
            return new[] { DefinitionError.InvalidTemplate };
        foreach (var entry in definition.InitialPopulation)
        {
            if (entry == null || entry.Weight <= 0 || entry.Genes == null ||
                entry.Genes.Count != definition.InitialGenes.Count ||
                entry.Genes.Keys.Any(id => string.IsNullOrWhiteSpace(id) ||
                    !definition.InitialGenes.ContainsKey(id)))
                return new[] { DefinitionError.InvalidTemplate };
            foreach (var (id, copies) in entry.Genes)
                if (string.IsNullOrWhiteSpace(id) || !loci.TryGetValue(id, out var locus) || copies == null ||
                    copies.Count != definition.InitialPloidy ||
                    copies.Any(a => !locus.Alleles.Any(x => x.Id == a)))
                    return new[] { DefinitionError.InvalidTemplate };
        }
        static IReadOnlyDictionary<string,IReadOnlyList<string>> SnapshotGenes(
            IReadOnlyDictionary<string,IReadOnlyList<string>> source) =>
            new ReadOnlyDictionary<string,IReadOnlyList<string>>(source.ToDictionary(p => p.Key,
                p => (IReadOnlyList<string>)Array.AsReadOnly(p.Value.ToArray()), StringComparer.Ordinal));
        species.Add(definition.Id, definition with
        {
            InitialGenes = SnapshotGenes(definition.InitialGenes),
            InitialPopulation = Array.AsReadOnly(definition.InitialPopulation.Select(entry =>
                entry with { Genes = SnapshotGenes(entry.Genes) }).ToArray())
        });
        return Array.Empty<DefinitionError>();
    }
}
