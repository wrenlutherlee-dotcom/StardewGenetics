using System.Text.Json;
using StardewGenetics.Core;
using StardewGenetics.Core.Data;
using StardewGenetics.Game;
using StardewGenetics.Persistence;

namespace StardewGenetics.Tests;

/// <summary>检验原版作物模板分布、缺失位点、特殊性状及扩容前存档。</summary>
public sealed class CropCatalogTests
{
    private static GeneticsConfig Load() => JsonSerializer.Deserialize<GeneticsConfig>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "genetics.json")),
        new JsonSerializerOptions { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip })!;

    /// <summary>常规作物允许部分位点，速生、高产和再生优势只在指定品系出现。</summary>
    [Fact]
    public void CatalogRestrictsAdvantages()
    {
        var config = Load();
        var service = new GeneticsService(config);
        Assert.Equal(46, config.Crops.Count);
        Assert.Equal(8, config.Loci.Count);
        var grades = config.Crops.Keys.ToDictionary(id => id, id =>
        {
            var g = service.CreateInitialGenome(id);
            Assert.True(service.CanSeedGerminate(g));
            Assert.InRange(g.Genes.Count, 1, config.Loci.Count - 1);
            Assert.All(g.Genes.Values, gene => Assert.Equal(g.Ploidy, gene.Alleles.Count));
            return service.GetCropTraits(g);
        });
        string[] With(Func<CropTraits, bool> predicate) =>
            grades.Where(p => predicate(p.Value)).Select(p => p.Key).OrderBy(x => x, StringComparer.Ordinal).ToArray();
        Assert.Equal(new[] { "475", "745", "CarrotSeeds" }, With(t => t.Growth > 0));
        Assert.Equal(new[] { "473", "493" }, With(t => t.ExtraYield > 0));
        Assert.Equal(new[] { "833", "SummerSquashSeeds" }, With(t => t.Regrowth > 0));
        Assert.Equal(default(CropTraits), grades["472"]);
        Assert.Equal(default(CropTraits), grades["481"]);
        Assert.Equal(default(CropTraits), service.GetCropTraits(service.CreateInitialGenome("Mod.Example")));
    }

    /// <summary>缺失的位点在分离、组合和存档往返后保持缺失。</summary>
    [Theory]
    [InlineData("885")]
    [InlineData("347")]
    [InlineData("CarrotSeeds")]
    [InlineData("BroccoliSeeds")]
    public void PartialLociRoundTrip(string id)
    {
        var config = Load();
        config.AbnormalSeedChance = 0;
        var service = new GeneticsService(config, new Random(19));
        var seed = service.CreateInitialGenome(id);
        var pair = service.ExtractGametesSegregation(seed);
        Assert.True(service.TryCombineGametes(pair[0], pair[1], out var child));
        var binding = new GenomeBinding(service);
        Assert.True(binding.TryDecode(binding.Encode(child), out var restored));
        Assert.True(seed.IsSameGenotype(restored));
        Assert.Equal(service.GetCropTraits(seed), service.GetCropTraits(restored));
        Assert.False(restored.Genes.ContainsKey("Yield") && restored.Genes.ContainsKey("GrowthRate") && restored.Genes.ContainsKey("Quality"));
    }

    /// <summary>品质只升不降，最高铱星，不生成不存在的三号品质。</summary>
    [Fact]
    public void QualityFloors()
    {
        var config = Load();
        var service = new GeneticsService(config);
        var silver = service.GetCropTraits(service.CreateInitialGenome("485"));
        var gold = service.GetCropTraits(service.CreateInitialGenome("347"));
        Assert.Equal(1, silver.ApplyQuality(0));
        Assert.Equal(2, gold.ApplyQuality(0));
        Assert.Equal(4, silver.ApplyQuality(4));
        config.Crops["347"].Genes["Quality"] = new() { "Q+", "Q+" };
        var next = new GeneticsService(config);
        Assert.Equal(4, next.GetCropTraits(next.CreateInitialGenome("347")).ApplyQuality(1));
    }

    /// <summary>售价与食用性状独立，不能把不可食物品、负值或零价改为奖励。</summary>
    [Fact]
    public void ProductBonuses()
    {
        var service = new GeneticsService(Load());
        CropTraits Traits(string id) => service.GetCropTraits(service.CreateInitialGenome(id));
        Assert.Equal(132, CropTraits.Boost(100, Traits("486").Value));
        Assert.Equal(103, CropTraits.Boost(63, Traits("BroccoliSeeds").Nutrition));
        Assert.Equal(36, CropTraits.Boost(20, Traits("425").Healing));
        Assert.Equal(0, CropTraits.Boost(0, 2));
        Assert.Equal(-300, CropTraits.Boost(-300, 2));
        Assert.Equal(0, Traits("425").Value);
        Assert.Equal(0, service.GetMaturityMutationChance(service.CreateInitialGenome("499")));
        var ui = new GeneticDisplay(service, new ModConfig());
        Assert.Contains("至少金星", ui.Describe(service.CreateInitialGenome("347"), false));
        Assert.DoesNotContain("首次生长", ui.Describe(service.CreateInitialGenome("885"), false));
    }

    /// <summary>旧品系和配子只升级指纹，跟随模板的同型旧蓝莓才刷新。</summary>
    [Fact]
    public void UpgradeFourLocusSave()
    {
        var old = Load();
        foreach (string id in new[] { "Quality", "Value", "Nutrition", "Healing" }) old.Loci.Remove(id);
        old.Crops.Clear();
        old.Crops["481"] = new GenomeDefinition { Ploidy = 2, Genes = new()
        {
            ["GrowthRate"] = new() { "A", "A" }, ["Yield"] = new() { "B", "b" },
            ["RegrowthRate"] = new() { "R-", "r" }, ["Stability"] = new() { "S", "s" }
        } };
        var previous = new GeneticsService(old, new Random(17));
        var original = previous.CreateInitialGenome("481");
        string saved = new GenomeBinding(previous).Encode(original);
        string gamete = new GameteBinding(previous).Encode(previous.ExtractGametesSegregation(original)[0]);
        var current = new GeneticsService(Load());
        var binding = new GenomeBinding(current);
        Assert.True(new GameteBinding(current).TryDecode(gamete, out var restored));
        Assert.Equal(4, restored.Genes.Count);
        Assert.Equal(binding.Initial("481"), binding.SyncTemplate(saved, "481", null, out var follows));
        Assert.True(follows);
        Assert.True(binding.TryDecode(binding.SyncTemplate(saved, "481", false, out _), out var fixedSeed));
        Assert.Equal(4, fixedSeed.Genes.Count);
        Assert.Equal(.36, current.GetCropTraits(fixedSeed).Growth, 8);
        Assert.Equal(0, current.GetCropTraits(current.CreateInitialGenome("481")).Growth);
    }
}
