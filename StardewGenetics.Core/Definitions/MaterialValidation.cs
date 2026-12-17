using StardewGenetics.Core.Contracts;

namespace StardewGenetics.Core.Definitions;

public enum MaterialError
{
    InvalidContract, InvalidPloidy, UnknownSpecies, UnknownSchema, SpeciesSchemaMismatch,
    UnknownChromosome, UnknownLocus, UnknownAllele, CopyCountMismatch, FingerprintMismatch
}

/// <summary>基础契约、定义及指纹校验。异常配子的编辑资格与繁殖资格分别判断。</summary>
public sealed class MaterialValidation
{
    private readonly DefinitionRegistry registry;
    public MaterialValidation(DefinitionRegistry registry) => this.registry = registry;

    public IReadOnlyList<MaterialError> Validate(GeneticRecord record,
        RuleCompatibility policy = RuleCompatibility.Compatible)
    {
        if (ContractValidation.Validate(record).Count != 0)
            return new[] { MaterialError.InvalidContract };
        var material = record.Material;
        if (!registry.TryGetSpecies(material.Identity.SpeciesId, out var species))
            return new[] { MaterialError.UnknownSpecies };
        if (!registry.TryGetSchema(material.Identity.Schema, out var schema))
            return new[] { MaterialError.UnknownSchema };
        if (species!.Schema != material.Identity.Schema)
            return new[] { MaterialError.SpeciesSchemaMismatch };
        var errors = new HashSet<MaterialError>();
        if (material.Kind == GeneticMaterialKind.Gamete &&
            (material.Ploidy == 0) != (material.Genes.Count == 0))
            errors.Add(MaterialError.InvalidPloidy);
        var chromosomes = schema!.Chromosomes.Select(c => c.Number).ToHashSet();
        var loci = schema.Loci.ToDictionary(l => l.Id, StringComparer.Ordinal);
        if (material.Chromosomes.Keys.Any(c => !chromosomes.Contains(c)))
            errors.Add(MaterialError.UnknownChromosome);
        foreach (var (id, copies) in material.Genes)
        {
            if (!loci.TryGetValue(id, out var locus))
            {
                errors.Add(MaterialError.UnknownLocus);
                continue;
            }
            if (copies.Any(a => !locus.Alleles.Any(x => x.Id == a)))
                errors.Add(MaterialError.UnknownAllele);
            int expected = material.Chromosomes.TryGetValue(locus.Chromosome, out int count)
                ? count : material.Ploidy;
            // 编辑中的配子允许不完整或不均衡，但显式位置仍须合法。
            if (material.Kind == GeneticMaterialKind.Individual && copies.Count != expected &&
                (copies.Count>expected || material.CopyIndices==null || !material.CopyIndices.ContainsKey(id)))
                errors.Add(MaterialError.CopyCountMismatch);
        }
        if(material.CopyIndices==null) errors.Add(MaterialError.CopyCountMismatch);
        else foreach(var (id,indices) in material.CopyIndices)
        {
            if(!loci.TryGetValue(id,out var locus) || !material.Genes.TryGetValue(id,out var copies) ||
                indices==null || indices.Count!=copies.Count ||
                indices.Any(i=>i<0 || i>=material.Chromosomes.GetValueOrDefault(locus.Chromosome,material.Ploidy)) ||
                !indices.SequenceEqual(indices.Distinct().OrderBy(i=>i)))
                errors.Add(MaterialError.CopyCountMismatch);
        }
        if (!Enum.IsDefined(typeof(RuleCompatibility), policy) ||
            policy == RuleCompatibility.Strict &&
            !string.Equals(material.Identity.RuleFingerprint, DefinitionFingerprint.Compute(schema, species), StringComparison.Ordinal))
            errors.Add(MaterialError.FingerprintMismatch);
        return Array.AsReadOnly(errors.OrderBy(e => e).ToArray());
    }
}
