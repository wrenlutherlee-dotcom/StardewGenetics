using StardewGenetics.Core;
using StardewGenetics.Game;
using StardewGenetics.Persistence;

namespace StardewGenetics.Tests;

/// <summary>验证非田间来源的作物默认基因及已有数据保护。</summary>
public sealed class CropItemTemplateTests
{
    private readonly GenomeBinding binding = new(new GeneticsService(TestConfig.Load()));

    /// <summary>商店、箱子和其他来源的裸产物使用种子对应的专属或全局模板。</summary>
    [Theory]
    [InlineData("745", "(O)400", "400", "Aa")]
    [InlineData("472", "24", "24", "aa")]
    [InlineData("Custom.Seed", "(O)Custom.Fruit", "Custom.Fruit", "aa")]
    public void HarvestUsesSeedTemplate(string seed, string harvest, string item, string expected)
    {
        var templates = new CropItemTemplates(binding, new[] { (seed, (string?)harvest) });
        var raw = templates.Initial(item, false, false);
        Assert.Equal(binding.Initial(seed), raw);
        Assert.True(binding.TryDecodeViable(raw!, out var genome));
        Assert.Equal(seed, genome.SourceId);
        Assert.Equal(expected, string.Concat(genome.Genes["GrowthRate"].Alleles.Select(a => a.Id)));
        Assert.Null(templates.Initial(item, false, true));
    }

    /// <summary>共享产物取表中首个来源，已有来源和种子身份优先。</summary>
    [Fact]
    public void SharedHarvestRespectsExistingSourceAndSeedIdentity()
    {
        var templates = new CropItemTemplates(binding, new (string, string?)[]
            { ("Other", "(O)433"), ("433", "433") });
        Assert.Equal("Other", templates.Source("433"));
        Assert.Equal(binding.Initial("433"), templates.Initial("433", true, false));
        Assert.Null(templates.Initial("433", true, true));
        Assert.Null(templates.Initial("433", false, true));
    }

    /// <summary>非作物、混合种子和非普通物品不进入收获物索引。</summary>
    [Fact]
    public void NonCropsAreNotInitialized()
    {
        var templates = new CropItemTemplates(binding, new (string, string?)[]
            { ("770", "24"), ("MixedFlowerSeeds", "Flower"), ("Custom", "(BC)24"), ("Empty", null) });
        Assert.Null(templates.Initial("24", false, false));
        Assert.Null(templates.Initial("Flower", false, false));
        Assert.Null(templates.Initial("Stone", false, false));
    }
}
