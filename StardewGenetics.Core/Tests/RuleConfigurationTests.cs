using StardewGenetics.Core;
using StardewGenetics.Core.Data;
using StardewGenetics.Persistence;

namespace StardewGenetics.Tests;

public sealed class RuleConfigurationTests
{
    [Fact]
    public void DisplayTextDoesNotChangeSchemaOrEncodedGenome()
    {
        var config = TestConfig.Load();
        var first = new GeneticsService(config);
        string raw = new GenomeBinding(first).Initial("472");
        config.Global.Name = "Other language";
        foreach (var locus in config.Loci.Values)
            locus.Alleles = locus.Alleles.Select(a => a with { Name = "Translated", Description = "Translated description" }).ToList();
        var second = new GeneticsService(config);
        Assert.Equal(first.SchemaId, second.SchemaId);
        Assert.Equal(raw, new GenomeBinding(second).Initial("472"));
    }

    [Fact]
    public void AsexualSourceCannotBreedSexuallyUnderLegacyRules()
    {
        var config = TestConfig.Load();
        config.AsexualSources.Add("472");
        var service = new GeneticsService(config);
        var parent = service.CreateInitialGenome("472");
        Assert.True(service.IsAsexual("472"));
        Assert.False(service.CanBreed(parent, parent));
        Assert.Equal(BreedingResult.Incompatible, service.TryBreed(parent, parent, out var child));
        Assert.Null(child);
    }
}
