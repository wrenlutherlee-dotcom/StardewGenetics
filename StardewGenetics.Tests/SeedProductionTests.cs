using System.Text.Json;
using StardewGenetics.Core;
using StardewGenetics.Core.Data;
using StardewGenetics.Game;
using StardewGenetics.Persistence;

namespace StardewGenetics.Tests;

/// <summary>验证制种机的无性扩繁、来源识别以及非制种机器隔离。</summary>
public sealed class SeedProductionTests
{
    private static GeneticsConfig Load() => JsonSerializer.Deserialize<GeneticsConfig>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "genetics.json")),
        new JsonSerializerOptions { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip })!;

    private sealed class NoRoll : Random
    {
        public override int Next(int maxValue) => throw new InvalidOperationException();
        public override double NextDouble() => throw new InvalidOperationException();
    }

    /// <summary>三倍体、部分位点和变体副本连续扩繁后不退回模板，不触发突变、分离或异常种子判定。</summary>
    [Fact]
    public void CloneSelectedLineAcrossGenerations()
    {
        var config = Load();
        config.AbnormalSeedChance = config.AbnormalSegregationChance = config.BaseMutationChance = 1;
        var service = new GeneticsService(config, new NoRoll());
        var binding = new GenomeBinding(service);
        var harvest = service.CreateInitialGenome("472");
        harvest.Ploidy = 3;
        harvest.Genes.Clear();
        harvest.Genes["GrowthRate"] = new Genotype
        {
            LocusId = "GrowthRate",
            Alleles = new() { config.Loci["GrowthRate"].Alleles.Single(a => a.Id == "A+"),
                config.Loci["GrowthRate"].Alleles.Single(a => a.Id == "a"),
                config.Loci["GrowthRate"].Alleles.Single(a => a.Id == "A+") }
        };
        var original = binding.Encode(harvest);
        string current = original;
        for (int i = 0; i < 5; i++)
        {
            var product = SeedProduction.FromHarvest(binding, "24", current, "499", id => id == "472" ? "(O)24" : "454");
            Assert.NotNull(product);
            Assert.Equal("472", product!.SeedId);
            Assert.Equal(original, product.Genome);
            Assert.True(binding.CanPlant(product.SeedId, product.Genome));
            Assert.False(binding.CanStack(binding.Initial("472"), product.Genome));
            Assert.Equal(original, binding.SyncTemplate(product.Genome, "472", false, out _));
            current = product.Genome;
        }
        Assert.True(binding.TryDecode(current, out var restored));
        Assert.Equal(3, restored.Ploidy);
        Assert.True(harvest.IsSameGenotype(restored));
    }

    /// <summary>有收获物数据时保留实际来源，即使另一个作物产出同一物品。</summary>
    [Theory]
    [InlineData("499", "454")]
    [InlineData("433", "433")]
    [InlineData("CarrotSeeds", "Carrot")]
    [InlineData("Mod.Blue", "Mod.Fruit")]
    public void SourceWinsOverFallback(string source, string fruit)
    {
        var binding = new GenomeBinding(new GeneticsService(Load(), new NoRoll()));
        var saved = binding.Initial(source);
        var output = SeedProduction.FromHarvest(binding, fruit, saved, "Other.Seed", _ => fruit);
        Assert.Equal(new SeedProduction(source, saved), output);
    }

    /// <summary>没有绑定的普通产物允许初始化，损坏、失配和异常数据不允许重置。</summary>
    [Fact]
    public void OnlyUnboundProduceUsesDefaults()
    {
        var service = new GeneticsService(Load(), new NoRoll());
        var binding = new GenomeBinding(service);
        SeedProduction? Run(string? data) =>
            SeedProduction.FromHarvest(binding, "24", data, "472", id => id == "472" ? "24" : "400");
        Assert.Equal(binding.Initial("472"), Run(null)!.Genome);
        Assert.Null(Run(""));
        Assert.Null(Run("broken"));
        Assert.Null(Run(binding.Initial("745")));
        Assert.Null(Run(binding.Initial("472").Replace(service.SchemaId, "unknown")));
        var abnormal = service.CreateInitialGenome("472");
        abnormal.IsAbnormalSeed = true;
        Assert.Null(Run(binding.Encode(abnormal)));
        Assert.Null(SeedProduction.FromHarvest(binding, "24", null, null, _ => null));
    }

    /// <summary>通过委托、升级机器名称或玩家指定 ID 识别制种功能。</summary>
    [Fact]
    public void IdentifyUpgradedMachines()
    {
        Assert.True(SeedProduction.IsMaker("(BC)25", null, null));
        Assert.True(SeedProduction.IsMaker("(BC)Any", "StardewValley.Object, Stardew Valley: OutputSeedMaker", null));
        Assert.True(SeedProduction.IsMaker("(BC)Machines.Iridium_Seed_Maker_3", null, null));
        Assert.True(SeedProduction.IsMaker("(BC)Acme.300", null, new[] { "Acme.300" }));
        Assert.True(SeedProduction.IsMaker("Acme.300", null, new[] { "(BC)Acme.300" }));
        Assert.False(SeedProduction.IsMaker("(BC)12", null, null));
    }

    /// <summary>随机种子只在制种场景纠正，非种子和无关配方保持原状。</summary>
    [Fact]
    public void HandleOnlySeedOutputs()
    {
        Assert.True(SeedProduction.HandlesOutput(false, "24", "472", "(O)24"));
        Assert.False(SeedProduction.HandlesOutput(false, "433", "433", "433"));
        Assert.True(SeedProduction.HandlesOutput(true, "433", "433", "433"));
        Assert.True(SeedProduction.HandlesOutput(true, "24", "770", null));
        Assert.True(SeedProduction.HandlesOutput(true, "24", "MixedFlowerSeeds", null));
        Assert.True(SeedProduction.HandlesOutput(true, "24", "499", "454"));
        Assert.False(SeedProduction.HandlesOutput(false, "24", "770", null));
        Assert.False(SeedProduction.HandlesOutput(false, "24", "499", "454"));
        Assert.False(SeedProduction.HandlesOutput(true, "24", "348", null));
    }
}
