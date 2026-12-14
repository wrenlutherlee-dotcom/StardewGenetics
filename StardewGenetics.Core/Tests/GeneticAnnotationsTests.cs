using System.Text.Json;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Reproduction;

namespace StardewGenetics.Tests;

public sealed class GeneticAnnotationsTests
{
    private static GeneticRecord Gamete() => new(1,
        new GeneticMaterial(new GeneticIdentity("Pack.Plant", new SchemaReference("Pack.Schema", 1)),
            GeneticMaterialKind.Gamete, 1, new Dictionary<int,int> { [1] = 1 },
            new Dictionary<string,IReadOnlyList<string>> { ["Color"] = new[] { "A" } }));

    [Fact]
    public void PermissionDoesNotChangeGenomeOrAbnormality()
    {
        var original = Gamete() with { Annotations = new GeneticAnnotations
        { Abnormalities = new[] { new GeneticAbnormality("Pack.Rule", "segregation", "meiosis") } }};
        var service = new GametePermissions();
        var changed = service.Set(original, GametePermissions.IgnoreSpeciesRestriction, true, "Pack.Unrestrict");
        Assert.Same(original.Material, changed.Material);
        Assert.Equal(original.Annotations.Abnormalities, changed.Annotations.Abnormalities);
        Assert.False(service.Has(original, GametePermissions.IgnoreSpeciesRestriction));
        Assert.True(service.Has(changed, GametePermissions.IgnoreSpeciesRestriction));
        Assert.Single(changed.Annotations.Modifications);
        var revoked = service.Set(changed, GametePermissions.IgnoreSpeciesRestriction, false, "Pack.Restrict");
        Assert.False(service.Has(revoked, GametePermissions.IgnoreSpeciesRestriction));
        Assert.Equal(2, revoked.Annotations.Modifications.Count);
    }

    [Fact]
    public void RecordedAbnormalitySurvivesSerialization()
    {
        var record = Gamete() with { Annotations = new GeneticAnnotations
        { Abnormalities = new[] { new GeneticAbnormality("Pack.Random", "development", "fusion") } }};
        var decoded = JsonSerializer.Deserialize<GeneticRecord>(JsonSerializer.Serialize(record))!;
        Assert.Empty(ContractValidation.Validate(decoded));
        Assert.Equal(record.Annotations.Abnormalities[0], Assert.Single(decoded.Annotations.Abnormalities));
    }
}
