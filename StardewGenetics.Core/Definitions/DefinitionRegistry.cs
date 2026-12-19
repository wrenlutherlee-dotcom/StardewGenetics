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
    private const int MaxFounderPopulations=256;
    private const int MaxFounderPopulationNameLength=128;
    private const int MaxPopulationEntries=10000;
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
            if (!ValidCopies(id, copies, definition.InitialPloidy, loci))
                return new[] { DefinitionError.InvalidTemplate };
        if (definition.InitialPopulation == null || definition.InitialPopulation.Count > MaxPopulationEntries)
            return new[] { DefinitionError.InvalidTemplate };
        long initialTotal = 0;
        foreach (var entry in definition.InitialPopulation)
        {
            if (entry == null || !TryAddWeight(ref initialTotal, entry.Weight) ||
                !ValidPopulationGenes(entry.Genes, definition, loci))
                return new[] { DefinitionError.InvalidTemplate };
        }
        IReadOnlyList<FounderPopulationDefinition>? founderPopulations = null;
        if (definition.FounderPopulations is { Count: > 0 } populations)
        {
            if (populations.Count > MaxFounderPopulations)
                return new[] { DefinitionError.InvalidTemplate };
            var names = new HashSet<string>(StringComparer.Ordinal);
            var snapshot = new List<FounderPopulationDefinition>(populations.Count);
            foreach (var population in populations)
            {
                if (population == null || !ValidPopulationName(population.Name) ||
                    !names.Add(population.Name))
                    return new[] { DefinitionError.InvalidTemplate };
                bool hasPool = population.WeightedGenotypes != null;
                bool hasDistribution = population.AlleleDistribution != null;
                if (hasPool == hasDistribution)
                    return new[] { DefinitionError.InvalidTemplate };
                if (hasPool && !ValidWeightedPool(population.WeightedGenotypes!, definition, loci))
                    return new[] { DefinitionError.InvalidTemplate };
                if (hasDistribution &&
                    !ValidAlleleDistribution(population.AlleleDistribution!, definition, loci))
                    return new[] { DefinitionError.InvalidTemplate };
                snapshot.Add(SnapshotPopulation(population));
            }
            founderPopulations = Array.AsReadOnly(snapshot.ToArray());
        }
        species.Add(definition.Id, definition with
        {
            InitialGenes = SnapshotGenes(definition.InitialGenes),
            InitialPopulation = Array.AsReadOnly(definition.InitialPopulation.Select(entry =>
                entry with { Genes = SnapshotGenes(entry.Genes) }).ToArray()),
            FounderPopulations = founderPopulations
        });
        return Array.Empty<DefinitionError>();
    }

    private static IReadOnlyDictionary<string,IReadOnlyList<string>> SnapshotGenes(
        IReadOnlyDictionary<string,IReadOnlyList<string>> source) =>
        new ReadOnlyDictionary<string,IReadOnlyList<string>>(source.ToDictionary(p => p.Key,
            p => (IReadOnlyList<string>)Array.AsReadOnly(p.Value.ToArray()), StringComparer.Ordinal));

    private static FounderPopulationDefinition SnapshotPopulation(FounderPopulationDefinition population)
    {
        if (population.WeightedGenotypes != null)
            return new FounderPopulationDefinition(population.Name,
                Array.AsReadOnly(population.WeightedGenotypes.Select(entry =>
                    new InitialPopulationEntry(entry.Weight, SnapshotGenes(entry.Genes))).ToArray()));
        return new FounderPopulationDefinition(population.Name, null,
            new ReadOnlyDictionary<string,IReadOnlyList<AlleleWeightEntry>>(
                population.AlleleDistribution!.ToDictionary(pair => pair.Key,
                    pair => (IReadOnlyList<AlleleWeightEntry>)Array.AsReadOnly(pair.Value.ToArray()),
                    StringComparer.Ordinal)));
    }

    private static bool ValidCopies(string? id, IReadOnlyList<string>? copies, int ploidy,
        Dictionary<string,LocusSpec> loci)
    {
        if (string.IsNullOrWhiteSpace(id) || !loci.TryGetValue(id, out var locus) ||
            copies == null || copies.Count != ploidy)
            return false;
        foreach (var allele in copies)
            if (allele == null || !locus.Alleles.Any(x => x.Id == allele))
                return false;
        return true;
    }

    private static bool ValidPopulationGenes(IReadOnlyDictionary<string,IReadOnlyList<string>>? genes,
        SpeciesDefinition definition, Dictionary<string,LocusSpec> loci)
    {
        if (genes == null || genes.Count != definition.InitialGenes.Count)
            return false;
        foreach (var (id, copies) in genes)
            if (string.IsNullOrWhiteSpace(id) || !definition.InitialGenes.ContainsKey(id) ||
                !ValidCopies(id, copies, definition.InitialPloidy, loci))
                return false;
        return true;
    }

    private static bool TryAddWeight(ref long total, int weight)
    {
        if (weight <= 0 || total > long.MaxValue - weight)
            return false;
        total += weight;
        return true;
    }

    private static bool ValidPopulationName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > MaxFounderPopulationNameLength ||
            name[0] == '.' || name[^1] == '.')
            return false;
        foreach (var segment in name.Split('.'))
        {
            if (segment.Length == 0)
                return false;
            foreach (var c in segment)
                if (!((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') ||
                    (c >= '0' && c <= '9') || c == '_' || c == '-'))
                    return false;
        }
        return true;
    }

    private static bool ValidWeightedPool(IReadOnlyList<InitialPopulationEntry> pool,
        SpeciesDefinition definition, Dictionary<string,LocusSpec> loci)
    {
        if (pool == null || pool.Count == 0 || pool.Count > MaxPopulationEntries)
            return false;
        long total = 0;
        foreach (var entry in pool)
            if (entry == null || !TryAddWeight(ref total, entry.Weight) ||
                !ValidPopulationGenes(entry.Genes, definition, loci))
                return false;
        return true;
    }

    private static bool ValidAlleleDistribution(
        IReadOnlyDictionary<string,IReadOnlyList<AlleleWeightEntry>> distribution,
        SpeciesDefinition definition, Dictionary<string,LocusSpec> loci)
    {
        if (distribution == null || distribution.Count == 0)
            return false;
        foreach (var (id, alleles) in distribution)
        {
            if (string.IsNullOrWhiteSpace(id) || !definition.InitialGenes.ContainsKey(id) ||
                !loci.TryGetValue(id, out var locus) || alleles == null ||
                alleles.Count == 0 || alleles.Count > MaxPopulationEntries)
                return false;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            long total = 0;
            foreach (var entry in alleles)
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.Allele) ||
                    !seen.Add(entry.Allele) || !locus.Alleles.Any(x => x.Id == entry.Allele) ||
                    !TryAddWeight(ref total, entry.Weight))
                    return false;
            }
        }
        return true;
    }
}
