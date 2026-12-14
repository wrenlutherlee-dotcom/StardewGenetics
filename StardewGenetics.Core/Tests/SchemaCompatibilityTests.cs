using System.Text.Json;
using StardewGenetics.Core;
using StardewGenetics.Core.Data;
using StardewGenetics.Persistence;

namespace StardewGenetics.Tests;

/// <summary>验证跨配置恢复时按实际副本校验，保留不可恢复的存档。</summary>
public sealed class SchemaCompatibilityTests
{
    /// <summary>显性等级更新后按当前定义表达，固定品系和配子的缺失位点保持缺失。</summary>
    [Fact]
    public void ChangedDominanceRebindsDefinitionsWithoutAddingLoci()
    {
        var config = TestConfig.Load();
        config.AbnormalSegregationChance = 0;
        var old = new GeneticsService(config);
        var plant = old.CreateInitialGenome("745");
        Assert.True(plant.Genes.Remove("RegrowthRate"));
        var raw = new GenomeBinding(old).Encode(plant);
        var gamete = new GameteBinding(old).Encode(old.ExtractGamete(plant));
        var alleles = config.Loci["GrowthRate"].Alleles;
        int i = alleles.FindIndex(a => a.Id == "A");
        alleles[i] = alleles[i] with { Dominance = alleles[i].Dominance + 1 };
        var current = new GeneticsService(config);
        Assert.NotEqual(old.SchemaId, current.SchemaId);
        var binding = new GenomeBinding(current);
        string upgraded = binding.SyncTemplate(raw, "745", false, out bool follows);
        Assert.False(follows);
        Assert.True(binding.TryDecode(upgraded, out var result));
        Assert.Equal(current.SchemaId, result.SchemaId);
        Assert.DoesNotContain("RegrowthRate", result.Genes.Keys);
        Assert.Equal(alleles[i].Dominance, result.Genes["GrowthRate"].Alleles.Single(a => a.Id == "A").Dominance);
        Assert.True(binding.CanStack(raw, upgraded));
        Assert.Same(upgraded, binding.Upgrade(upgraded));
        var storage = new GameteBinding(current);
        Assert.True(storage.TryDecode(gamete, out var restored));
        Assert.DoesNotContain("RegrowthRate", restored.Genes.Keys);
        Assert.True(storage.CanStack(gamete, storage.Encode(restored)));
    }

    /// <summary>移除扩展等位基因只阻止实际携带它的个体及配子，不能用模板覆盖。</summary>
    [Fact]
    public void OnlyMissingCopiesBlockRecovery()
    {
        var config = TestConfig.Load();
        config.AbnormalSegregationChance = 0;
        var extra = new AlleleDefinition { Id = "custom", Dominance = 2 };
        config.Loci["GrowthRate"].Alleles.Add(extra);
        var old = new GeneticsService(config);
        var seeds = new GenomeBinding(old);
        var ordinary = seeds.Initial("472");
        var plant = old.CreateInitialGenome("472");
        plant.Genes["GrowthRate"].Alleles = new() { extra, extra };
        var raw = seeds.Encode(plant);
        var gamete = new GameteBinding(old).Encode(old.ExtractGamete(plant));
        var current = new GeneticsService(TestConfig.Load());
        var binding = new GenomeBinding(current);
        Assert.True(binding.CanPlant("472", ordinary));
        Assert.True(seeds.TryDecode(raw, out var original));
        Assert.All(original.Genes["GrowthRate"].Alleles, a => Assert.Equal("custom", a.Id));
        Assert.False(binding.TryDecode(raw, out _));
        Assert.Same(raw, binding.Upgrade(raw));
        Assert.Same(raw, binding.SyncTemplate(raw, "472", true, out _));
        Assert.False(new GameteBinding(current).TryDecode(gamete, out _));
    }

    /// <summary>亲本快照、收藏和成熟缓存按旧原文读取，不重新生成家系编号或收获结果。</summary>
    [Fact]
    public void ArchiveAndPendingHarvestKeepOriginalSnapshots()
    {
        var old = new GeneticsService(TestConfig.Load());
        var raw = new GenomeBinding(old).Initial("472");
        var node = new FamilyNode("初始品系", raw, false, "", "春1", 0, Array.Empty<string>());
        var key = node.Key();
        var config = TestConfig.Load();
        config.Loci["Yield"].Mutations.RemoveAt(0);
        var binding = new GenomeBinding(new GeneticsService(config));
        var historic = FamilyNode.Read(key, JsonSerializer.Serialize(node))!;
        Assert.True(binding.TryDecode(historic.Data, out var restored));
        Assert.Equal(key, historic.Key());
        Assert.Equal(raw, historic.Data);
        Assert.Same(raw, binding.PrepareHarvest("472", binding.Upgrade(raw), raw));
        var journal = new BreedingJournal();
        journal.Entries.Add(new Variety("甲", "春1", raw, key));
        Assert.Equal(0, journal.Register(binding, restored, "乙", "春2", key));
        Assert.Equal(raw, Assert.Single(journal.Entries).Genome);
    }
}
