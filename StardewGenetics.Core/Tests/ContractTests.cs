using StardewGenetics.Core.Contracts;

namespace StardewGenetics.Tests;

public sealed class ContractTests
{
    private static GeneticMaterial Sample() => new(
        new GeneticIdentity("Example.Plant", new SchemaReference("Example.Genome", 1)),
        GeneticMaterialKind.Individual, 2,
        new Dictionary<int,int> { [1] = 2 },
        new Dictionary<string,IReadOnlyList<string>> { ["Example.Color"] = new[] { "A", "a" } });

    [Fact]
    public void FingerprintIsOptional()
    {
        Assert.Empty(ContractValidation.Validate(new GeneticRecord(1, Sample())));
    }

    [Fact]
    public void AbnormalMaterialIsNotAutomaticallyInvalid()
    {
        var sample = Sample() with { Kind = GeneticMaterialKind.Gamete, Ploidy = 1,
            Chromosomes = new Dictionary<int,int> { [1] = 2, [2] = 0 } };
        Assert.Empty(ContractValidation.Validate(new GeneticRecord(1, sample)));
    }

    [Fact]
    public void InvalidIdentityAndMixedGenerationAreRejected()
    {
        var sample = Sample() with { Identity = new GeneticIdentity("", new SchemaReference("Example.Genome", 0)) };
        var errors = ContractValidation.Validate(new GeneticRecord(1, sample,
            new LineageReference("mixed", null, 2, LineageStatus.Mixed)));
        Assert.Contains(ContractError.InvalidIdentity, errors);
        Assert.Contains(ContractError.InvalidLineage, errors);
    }
}
