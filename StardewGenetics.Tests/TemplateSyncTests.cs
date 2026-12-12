using System.Text.Json;
using StardewGenetics.Core;
using StardewGenetics.Core.Data;
using StardewGenetics.Game;
using StardewGenetics.Persistence;

namespace StardewGenetics.Tests;

/// <summary>覆盖扩展等位基因、剂量、旧存档和模板刷新。</summary>
public sealed class TemplateSyncTests
{
    private static GeneticsConfig Load() => JsonSerializer.Deserialize<GeneticsConfig>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "genetics.json")),
        new JsonSerializerOptions { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip })!;

    /// <summary>一个显性副本保持原值，从第二个起增加剂量效果。</summary>
    [Theory]
    [InlineData("a", "a", 0)]
    [InlineData("A-", "a", .21)]
    [InlineData("A", "a", .22)]
    [InlineData("A", "A", .36)]
    [InlineData("A+", "A", .46)]
    [InlineData("A+", "A+", .56)]
    public void Growth(string first, string second, double expected)
    {
        var config = Load();
        config.Global.Genes["GrowthRate"] = new() { first, second };
        var genetics = new GeneticsService(config);
        Assert.Equal(expected, genetics.GetCropTraits(genetics.CreateInitialGenome("example")).Growth, 8);
    }

    /// <summary>调参不改变指纹，图鉴显示带符号的等位基因与实际效果。</summary>
    [Fact]
    public void DoseAndGuide()
    {
        var config = Load();
        var service = new GeneticsService(config);
        var tabs = new GeneticDisplay(service, new ModConfig()).Guide(config).ToList();
        Assert.Contains("A+/A+    缩短 56%", tabs[0]);
        Assert.Contains("R-/R-", tabs[1]);
        Assert.Contains("B+/B+", tabs[2]);
        Assert.Equal(0, service.GetCropTraits(service.CreateInitialGenome("481")).Growth);
        config.Crops["481"].Genes["GrowthRate"] = new() { "A", "A" };
        service = new GeneticsService(config);
        Assert.Equal(.36, service.GetCropTraits(service.CreateInitialGenome("481")).Growth, 8);
        new ModConfig { ExtraDominantBonuses = new() { ["GrowthRate"] = 0 } }.ApplyTo(config);
        var classic = new GeneticsService(config);
        Assert.Equal(service.SchemaId, classic.SchemaId);
        Assert.Equal(.24, classic.GetCropTraits(classic.CreateInitialGenome("481")).Growth, 8);
        config.Loci["GrowthRate"].ExtraDominantBonus = -1;
        Assert.Throws<ArgumentException>(() => new GeneticsService(config));
    }

    /// <summary>新增作物和后续覆盖能刷新初始材料，固定品系、损坏和异源记录不重置。</summary>
    [Fact]
    public void TemplatesFollowOnlyInitialItems()
    {
        const string id = "Example.Seed";
        var config = Load();
        var service = new GeneticsService(config);
        var previous = new GenomeBinding(service);
        string global = previous.Initial(id);
        var options = new ModConfig { InitialCrops = new() { [id] = config.Crops["475"] } };
        JsonSerializer.Deserialize<ModConfig>(JsonSerializer.Serialize(options))!.ApplyTo(config);
        var binding = new GenomeBinding(new GeneticsService(config));
        string refreshed = binding.SyncTemplate(global, id, null, out var follows);
        Assert.True(follows);
        Assert.Equal(binding.Initial(id), refreshed);
        Assert.NotEqual(global, refreshed);
        Assert.Equal(global, binding.SyncTemplate(global, id, false, out var locked));
        Assert.False(locked);
        Assert.Equal(global, binding.SyncTemplate(global, "745", true, out _));
        Assert.Equal("broken", binding.SyncTemplate("broken", id, true, out _));
        var custom = service.CreateInitialGenome(id);
        custom.RemoveGene("GrowthRate");
        string bred = previous.Encode(custom);
        Assert.Equal(bred, binding.SyncTemplate(bred, id, null, out var inferred));
        Assert.False(inferred);
        custom.IsAbnormalSeed = true;
        string abnormal = previous.Encode(custom);
        Assert.Equal(abnormal, binding.SyncTemplate(abnormal, id, true, out _));
        config.Crops[id] = config.Crops["473"];
        var next = new GenomeBinding(new GeneticsService(config));
        Assert.Equal(next.Initial(id), next.SyncTemplate(refreshed, id, follows, out _));
    }

    /// <summary>旧版配子及种子按原结构迁移，原有方向变化时拒绝迁移。</summary>
    [Fact]
    public void ExpandWithoutLosingOldData()
    {
        var old = Load();
        old.Crops.Clear();
        foreach (string id in new[] { "Quality", "Value", "Nutrition", "Healing" }) old.Loci.Remove(id);
        old.Global.Genes["GrowthRate"] = new() { "A", "a" };
        old.Global.Genes["Yield"] = new() { "B", "B" };
        old.Global.Genes["RegrowthRate"] = new() { "r", "r" };
        foreach (var locus in old.Loci.Values) locus.Alleles.RemoveAll(a => a.Id.Length > 1);
        old.AbnormalSegregationChance = 0;
        var service = new GeneticsService(old);
        var harvest = service.CreateInitialGenome("475");
        var seed = new GenomeBinding(service).Initial("475");
        var gamete = new GameteBinding(service).Encode(service.ExtractGamete(harvest));
        var current = Load();
        var next = new GeneticsService(current);
        var binding = new GenomeBinding(next);
        Assert.NotEqual(service.SchemaId, next.SchemaId);
        Assert.True(binding.TryDecode(seed, out var recovered));
        Assert.Equal(next.SchemaId, recovered.SchemaId);
        Assert.Equal("A", recovered.Genes["GrowthRate"].Alleles[0].Id);
        Assert.Equal(binding.Initial("475"), binding.SyncTemplate(seed, "475", null, out _));
        Assert.True(new GameteBinding(next).TryDecode(gamete, out var g));
        Assert.Equal(next.SchemaId, g.SchemaId);
        current.Loci["Yield"].Mutations.RemoveAt(0);
        var incompatible = new GeneticsService(current);
        Assert.False(new GenomeBinding(incompatible).TryDecode(seed, out _));
        Assert.False(new GameteBinding(incompatible).TryDecode(gamete, out _));
    }
}
