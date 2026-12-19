using System.Text.Json.Serialization;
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
    /// <summary>可选命名始祖群配置；未配置时不序列化并保持既有内容与规则指纹。</summary>
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<FounderPopulationDefinition>? FounderPopulations { get; init; }
}

/// <summary>Relative positive weight and phased alleles of a founder candidate.</summary>
public sealed record InitialPopulationEntry(int Weight, IReadOnlyDictionary<string,IReadOnlyList<string>> Genes);

/// <summary>等位基因相对正权重；同一分布内等位基因标识不可重复。</summary>
public sealed record AlleleWeightEntry(string Allele, int Weight);

/// <summary>
/// 物种内命名的始祖初始遗传配置；加权基因型池与等位基因概率分布二选一。
/// 等位基因分布未覆盖的初始模板位点沿用物种 InitialGenes；不写入材料身份或存档。
/// </summary>
public sealed record FounderPopulationDefinition(
    string Name,
    [property: JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<InitialPopulationEntry>? WeightedGenotypes = null,
    [property: JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyDictionary<string,IReadOnlyList<AlleleWeightEntry>>? AlleleDistribution = null);
