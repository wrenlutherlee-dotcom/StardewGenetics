using StardewGenetics.Core;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;

namespace StardewGenetics.Tests;

public sealed class MaterialValidationTests
{
    private static (DefinitionRegistry Registry, GenomeSchema Schema, SpeciesDefinition Species, GeneticRecord Record) Sample()
    {
        var id = new SchemaReference("Pack.Schema", 1);
        var schema = new GenomeSchema(id, new[] { new ChromosomeSpec(1, 100) },
            new[] { new LocusSpec("Color", 1, 10, new[] { new AlleleSpec("A", 1), new AlleleSpec("a", 0) }) });
        var genes = new Dictionary<string,IReadOnlyList<string>> { ["Color"] = new[] { "A", "a" } };
        var species = new SpeciesDefinition("Pack.Plant", id, 2, genes);
        var registry = new DefinitionRegistry();
        Assert.Empty(registry.RegisterSchema(schema));
        Assert.Empty(registry.RegisterSpecies(species));
        var material = new GeneticMaterial(new GeneticIdentity(species.Id, id),
            GeneticMaterialKind.Individual, 2, new Dictionary<int,int> { [1] = 2 }, genes);
        return (registry, schema, species, new GeneticRecord(1, material));
    }

    [Fact]
    public void OptionalFingerprintAndStrictPolicy()
    {
        var (registry, schema, species, record) = Sample();
        var validator = new MaterialValidation(registry);
        Assert.Empty(validator.Validate(record));
        Assert.Contains(MaterialError.FingerprintMismatch, validator.Validate(record, RuleCompatibility.Strict));
        var identity = record.Material.Identity with { RuleFingerprint = DefinitionFingerprint.Compute(schema, species) };
        Assert.Empty(validator.Validate(record with { Material = record.Material with { Identity = identity } }, RuleCompatibility.Strict));
    }

    [Fact]
    public void IgnoreCannotBypassAlleleAndCopyValidation()
    {
        var (registry, _, _, record) = Sample();
        var invalid = record.Material with { Genes = new Dictionary<string,IReadOnlyList<string>> { ["Color"] = new[] { "bad" } } };
        var errors = new MaterialValidation(registry).Validate(record with { Material = invalid }, RuleCompatibility.Ignore);
        Assert.Contains(MaterialError.UnknownAllele, errors);
        Assert.Contains(MaterialError.CopyCountMismatch, errors);
    }

    [Fact]
    public void FingerprintIgnoresDefinitionOrderingButDetectsDominance()
    {
        var (_, schema, species, _) = Sample();
        var locus = schema.Loci[0];
        var reordered = schema with { Loci = new[] { locus with { Alleles = locus.Alleles.Reverse().ToArray() } } };
        Assert.Equal(DefinitionFingerprint.Compute(schema, species), DefinitionFingerprint.Compute(reordered, species));
        var changed = schema with { Loci = new[] { locus with { Alleles = new[] { new AlleleSpec("A", 2), new AlleleSpec("a", 0) } } } };
        Assert.NotEqual(DefinitionFingerprint.Compute(schema, species), DefinitionFingerprint.Compute(changed, species));
    }
}
