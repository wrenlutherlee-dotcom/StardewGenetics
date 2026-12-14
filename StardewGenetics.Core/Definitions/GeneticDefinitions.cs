using StardewGenetics.Core.Contracts;

namespace StardewGenetics.Core.Definitions;

/// <summary>稳定标识与遗传属性；显示文本由所属内容包提供。</summary>
public sealed record AlleleSpec(string Id, int Dominance);
public sealed record ChromosomeSpec(int Number, int Length);
public sealed record LocusSpec(string Id, int Chromosome, int Position, IReadOnlyList<AlleleSpec> Alleles);
public sealed record GenomeSchema(SchemaReference Identity, IReadOnlyList<ChromosomeSpec> Chromosomes,
    IReadOnlyList<LocusSpec> Loci);

/// <summary>物种引用独立结构规范，初始模板不是结构定义的一部分。</summary>
public sealed record SpeciesDefinition(string Id, SchemaReference Schema, int InitialPloidy,
    IReadOnlyDictionary<string,IReadOnlyList<string>> InitialGenes)
{
    public IReadOnlyList<InitialPopulationEntry> InitialPopulation { get; init; } = Array.Empty<InitialPopulationEntry>();
}

/// <summary>Relative positive weight and phased alleles of a founder candidate.</summary>
public sealed record InitialPopulationEntry(int Weight, IReadOnlyDictionary<string,IReadOnlyList<string>> Genes);
