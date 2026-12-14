using StardewGenetics.Core;
using StardewGenetics.Persistence;
using System.Text.Json.Nodes;

namespace StardewGenetics.Tests;

public sealed class RuleCompatibilityTests
{
    [Theory]
    [InlineData(RuleCompatibility.Strict, false, false)]
    [InlineData(RuleCompatibility.Compatible, true, false)]
    [InlineData(RuleCompatibility.Ignore, true, true)]
    public void GenomePolicyStillValidatesAlleles(RuleCompatibility policy, bool mismatch, bool missing)
    {
        var service = new GeneticsService(TestConfig.Load());
        var binding = new GenomeBinding(service, policy);
        var data = JsonNode.Parse(binding.Initial("472"))!.AsObject();
        data["SchemaId"] = "other";
        Assert.Equal(mismatch, binding.TryDecode(data.ToJsonString(), out _));
        data.Remove("SchemaId");
        Assert.Equal(missing, binding.TryDecode(data.ToJsonString(), out _));
        data["SchemaId"] = service.SchemaId;
        data["Genes"]!["GrowthRate"]![0] = "unknown-allele";
        string raw = data.ToJsonString();
        Assert.False(binding.TryDecode(raw, out _));
        Assert.Equal(raw, binding.Upgrade(raw));
    }

    [Theory]
    [InlineData(RuleCompatibility.Strict, false, false)]
    [InlineData(RuleCompatibility.Compatible, true, false)]
    [InlineData(RuleCompatibility.Ignore, true, true)]
    public void GametePolicyStillValidatesStructure(RuleCompatibility policy, bool mismatch, bool missing)
    {
        var service = new GeneticsService(TestConfig.Load(), new Random(1));
        var binding = new GameteBinding(service, policy);
        var sample = service.ExtractGamete(service.CreateInitialGenome("472"));
        var data = JsonNode.Parse(binding.Encode(sample))!.AsObject();
        data["SchemaId"] = "other";
        Assert.Equal(mismatch, binding.TryDecode(data.ToJsonString(), out _));
        data.Remove("SchemaId");
        Assert.Equal(missing, binding.TryDecode(data.ToJsonString(), out _));
        data["SchemaId"] = service.SchemaId;
        data["Ploidy"] = -1;
        Assert.False(binding.TryDecode(data.ToJsonString(), out _));
    }
}
