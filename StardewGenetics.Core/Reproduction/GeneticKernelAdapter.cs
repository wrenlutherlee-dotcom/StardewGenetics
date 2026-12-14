using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Data;
using StardewGenetics.Core.Definitions;

namespace StardewGenetics.Core.Reproduction;

/// <summary>过渡适配器：复用已有引擎，限制在单物种、可表达的普通材料范围内。</summary>
[Obsolete("Reference implementation only. Use ContractGeneticKernel for new runtime integrations.")]
public sealed class GeneticKernelAdapter : IGeneticKernel
{
    private readonly GeneticsService engine;
    private readonly MaterialValidation validator;
    private readonly SpeciesDefinition species;
    private readonly GenomeSchema schema;

    public GeneticKernelAdapter(DefinitionRegistry registry, string speciesId, Random? random = null,
        double recombinationPer100 = .1, double abnormalSegregationChance = 0)
    {
        if (!registry.TryGetSpecies(speciesId, out var registered) ||
            !registry.TryGetSchema(registered!.Schema, out var structure))
            throw new ArgumentException("Unknown species or schema.", nameof(speciesId));
        species = registered;
        schema = structure!;
        validator = new MaterialValidation(registry);
        if (species.InitialPloidy < 2 ||
            !schema.Chromosomes.Select(c => c.Number).OrderBy(n => n)
                .SequenceEqual(Enumerable.Range(1, schema.Chromosomes.Count)))
            throw new NotSupportedException("Reference kernel requires contiguous chromosomes and initial ploidy >= 2.");
        var config = new GeneticsConfig
        {
            Global = new GenomeDefinition
            {
                Ploidy = species.InitialPloidy,
                ChromosomeCount = schema.Chromosomes.Count,
                Genes = species.InitialGenes.ToDictionary(p => p.Key, p => p.Value.ToList(), StringComparer.Ordinal)
            },
            Positions = schema.Loci.ToDictionary(l => l.Id, l => new LocusAddress(l.Chromosome, l.Position), StringComparer.Ordinal),
            Loci = schema.Loci.ToDictionary(l => l.Id, l => new GeneLocus
            {
                Id = l.Id,
                Alleles = l.Alleles.Select(a => new AlleleDefinition { Id = a.Id, Dominance = a.Dominance }).ToList()
            }, StringComparer.Ordinal),
            RecombinationPer100 = recombinationPer100,
            AbnormalSegregationChance = abnormalSegregationChance
        };
        engine = new GeneticsService(config, random);
    }

    public GeneticRecord CreateInitial() => Export(engine.CreateInitialGenome(species.Id));

    public GeneticRecord Extract(GeneticRecord parent)
    {
        var genome = ImportIndividual(parent);
        var gamete = engine.ExtractGamete(genome);
        return new GeneticRecord(1, Material(GeneticMaterialKind.Gamete, gamete.Ploidy, gamete.Chromosomes,
            gamete.Genes.ToDictionary(p => p.Key, p => (IReadOnlyList<string>)Array.AsReadOnly(p.Value.Select(a => a.Id).ToArray()))));
    }

    /// <summary>仅复制遗传内容；不自动生成家系或执行克隆突变。</summary>
    public GeneticRecord CloneGeneticContent(GeneticRecord parent) => Export(ImportIndividual(parent).Clone());

    private GenomeData ImportIndividual(GeneticRecord record)
    {
        if (validator.Validate(record).Count != 0 || record.Material.Identity.SpeciesId != species.Id ||
            record.Material.Kind != GeneticMaterialKind.Individual || record.Material.Ploidy < 2)
            throw new ArgumentException("Invalid or unsupported parent.", nameof(record));
        var m = record.Material;
        // 旧内核仅接受完整、可明确映射的位点，不能压缩稀疏副本。
        foreach(var locus in schema.Loci)
        {
            int expected=m.Chromosomes.GetValueOrDefault(locus.Chromosome,m.Ploidy);
            if(m.Genes.TryGetValue(locus.Id,out var copies) &&
                (copies.Count!=expected || !CopyPositions.TryGet(m,locus.Id,locus.Chromosome,out _)))
                throw new ArgumentException("Unsupported copy positions.",nameof(record));
        }
        var genome = new GenomeData
        {
            SourceId = species.Id, SchemaId = engine.SchemaId, Ploidy = m.Ploidy,
            Chromosomes = m.Chromosomes.Where(p => p.Value != m.Ploidy).ToDictionary(p => p.Key, p => p.Value),
            Layout = engine.LayoutFor(species.Id)
        };
        foreach (var (id, copies) in m.Genes)
            genome.Genes.Add(id, new Genotype { LocusId = id,
                Alleles = copies.Select(a => engine.ResolveAllele(id, a)!).ToList() });
        if (!engine.ValidateGenome(genome))
            throw new ArgumentException("Parent rejected by reference kernel.", nameof(record));
        return genome;
    }

    private GeneticRecord Export(GenomeData genome) => new(1,
        Material(GeneticMaterialKind.Individual, genome.Ploidy, genome.Chromosomes,
            genome.Genes.ToDictionary(p => p.Key, p => (IReadOnlyList<string>)Array.AsReadOnly(p.Value.Alleles.Select(a => a.Id).ToArray()))));

    private GeneticMaterial Material(GeneticMaterialKind kind, int ploidy, Dictionary<int,int> counts,
        Dictionary<string,IReadOnlyList<string>> genes) => new(
        new GeneticIdentity(species.Id, schema.Identity, DefinitionFingerprint.Compute(schema,species)), kind, ploidy,
        new System.Collections.ObjectModel.ReadOnlyDictionary<int,int>(
            schema.Chromosomes.ToDictionary(c => c.Number, c => counts.GetValueOrDefault(c.Number, ploidy))),
        new System.Collections.ObjectModel.ReadOnlyDictionary<string,IReadOnlyList<string>>(genes));
}
