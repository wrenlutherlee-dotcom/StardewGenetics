using StardewGenetics.Core;
using StardewGenetics.Game;
using StardewGenetics.Persistence;

namespace StardewGenetics.Tests;

/// <summary>商店变异按件抽样、配置升级及旧品系保护。</summary>
public sealed class ShopVariantTests
{
    private sealed class Rolls : Random
    {
        private readonly Queue<double> numbers;
        internal Rolls(params double[] values) => numbers = new(values);
        public override double NextDouble() => numbers.Dequeue();
    }

    /// <summary>旧配置自动补概率，显式关闭后不消耗随机数，也不改变商店概率。</summary>
    [Fact]
    public void RewardRateIsSeparateFromShops()
    {
        var settings = new ModConfig();
        var config = TestConfig.Load();
        settings.ApplyTo(config);
        Assert.Equal(.05, settings.RewardSeedVariantChance);
        settings.RewardSeedVariantChance = 0;
        settings.ApplyTo(config);
        Assert.Equal(0d, settings.RewardSeedVariantChance);
        Assert.Equal(.25, settings.ShopChance("Traveler"));
        settings.RewardSeedVariantChance = 1.01;
        Assert.Throws<ArgumentException>(() => settings.ApplyTo(config));
    }

    /// <summary>每堆只消耗一次命中判定，成功时再抽一个方向。旧档补录与非种子不抽取。</summary>
    [Fact]
    public void RewardSeedUsesOneRollAndPreservesTemplate()
    {
        var config = TestConfig.Load();
        var service = new GeneticsService(config);
        var binding = new GenomeBinding(service);
        var variants = new ShopVariants(config, service, binding, false);
        string initial = binding.Initial("472");
        Assert.Null(variants.RollReward(initial, false, 1, new Rolls()));
        Assert.Null(variants.RollReward(initial, true, 0, new Rolls()));
        Assert.Null(variants.RollReward(initial, true, .05, new Rolls(.05)));
        var result = variants.RollReward(initial, true, .05, new Rolls(.049, .5));
        Assert.NotNull(result);
        Assert.True(binding.CanPlant("472", result!));
        Assert.False(binding.CanStack(initial, result));
        Assert.Equal(initial, binding.Initial("472"));
    }

    /// <summary>原版商店采用对应概率，支持自定义店铺和显式关闭。</summary>
    [Fact]
    public void DefaultRatesAndCustomShops()
    {
        var options = new ModConfig();
        options.ApplyTo(TestConfig.Load());
        Assert.Equal(1d / 500, options.ShopChance("Joja"));
        Assert.Equal(1d / 300, options.ShopChance("SeedShop"));
        Assert.Equal(.25, options.ShopChance("Traveler"));
        Assert.Equal(1d / 400, options.ShopChance("Custom"));
        options.ShopVariantChances["Custom"] = .7;
        options.ShopVariantChances["SeedShop"] = 0;
        options.ApplyTo(TestConfig.Load());
        Assert.Equal(.7, options.ShopChance("Custom"));
        Assert.Equal(0, options.ShopChance("SeedShop"));
    }

    /// <summary>概率越界会被拒绝。</summary>
    [Theory]
    [InlineData(-.01)]
    [InlineData(1.01)]
    public void RejectInvalidRate(double value)
    {
        var options = new ModConfig();
        options.ShopVariantChances["Traveler"] = value;
        Assert.Throws<ArgumentException>(() => options.ApplyTo(TestConfig.Load()));
    }

    /// <summary>五件中两件命中，各自独立选择方向，原模板、来源与倍性保持不变。</summary>
    [Fact]
    public void OnlyNewlyPurchasedUnitsRoll()
    {
        var config = TestConfig.Load();
        var service = new GeneticsService(config);
        var binding = new GenomeBinding(service);
        var shop = new ShopVariants(config, service, binding, false);
        string initial = binding.Initial("472");
        var groups = shop.Roll(initial, 5, .25, new Rolls(.25, .1, .3, 0, .9, 0, .999));
        Assert.Equal(2, groups.Values.Sum());
        Assert.Equal(2, groups.Count);
        Assert.True(binding.TryDecode(initial, out var original));
        foreach (var raw in groups.Keys)
        {
            Assert.True(binding.TryDecodeViable(raw, out var variant));
            Assert.Equal(original.SourceId, variant.SourceId);
            Assert.Equal(original.Ploidy, variant.Ploidy);
            Assert.False(original.IsSameGenotype(variant));
            Assert.Equal(original.Genes["Stability"].Alleles, variant.Genes["Stability"].Alleles);
        }
        Assert.Equal(initial, binding.Initial("472"));
        Assert.Empty(shop.Roll(initial, 0, 1, new Rolls()));
        Assert.Empty(shop.Roll(initial, 500, 0, new Rolls()));
    }

    /// <summary>没有可用方向时保留普通品，相同变异结果按数量合并。</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void HonorsEnabledLoci(bool enabled)
    {
        var config = TestConfig.Load();
        foreach (var (id, locus) in config.Loci)
            locus.MutationChance = enabled && id == "GrowthRate" ? 1 : 0;
        var service = new GeneticsService(config);
        var binding = new GenomeBinding(service);
        var shop = new ShopVariants(config, service, binding, false);
        var groups = shop.Roll(binding.Initial("472"), 500, 1, new Random(8));
        if (enabled) Assert.Equal(500, Assert.Single(groups).Value);
        else Assert.Empty(groups);
    }
}
