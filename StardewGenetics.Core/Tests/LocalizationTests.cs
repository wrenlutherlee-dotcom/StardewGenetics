using System.Text.Json;
using StardewGenetics.Persistence;
using StardewGenetics.Localization;

namespace StardewGenetics.Tests;

public sealed class LocalizationTests
{
    private sealed class Resolver : IGeneticTextResolver
    {
        private readonly string value;
        public Resolver(string value) => this.value = value;
        public string? Resolve(string ownerId, string key) => value;
    }

    [Theory]
    [InlineData("组合", "core.reproduction.combine")]
    [InlineData("自然异交", "core.pollination.natural_cross")]
    public void LegacyAndStableIdsHaveSameGenerationSemantics(string legacy, string stable)
    {
        Assert.Equal(stable, LineageOperations.CanonicalId(legacy));
        Assert.True(FamilyTree.Advances(legacy));
        Assert.True(FamilyTree.Advances(stable));
    }

    [Fact]
    public void TranslationDoesNotChangeHistoricalIdentity()
    {
        var node = new FamilyNode("组合", "data", false, "", "", 1, new[] { "a", "b" });
        string raw = JsonSerializer.Serialize(node), key = node.Key();
        Assert.Contains("Cross", LineageText.Describe(key, raw, new Resolver("Cross")));
        Assert.Contains("杂交", LineageText.Describe(key, raw, new Resolver("杂交")));
        Assert.Equal(key, FamilyNode.Read(key, raw)!.Key());
        Assert.Equal(raw, JsonSerializer.Serialize(node));
        Assert.DoesNotContain("OperationId", raw);
    }

    [Fact]
    public void MissingTranslationUsesFallback()
    {
        Assert.Equal("Fallback", new LocalizedText("Example", "missing", "Fallback").Resolve(null));
    }
}
