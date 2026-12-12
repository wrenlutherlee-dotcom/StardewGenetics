using System.Text.Json;
using StardewGenetics.Core;
using StardewGenetics.Core.Data;
using StardewGenetics.Game;
using StardewGenetics.Persistence;

namespace StardewGenetics.Tests;

/// <summary>验证游戏育种流程的配子存储、组合结果与背包扣料。</summary>
public sealed class BreedingTests
{
    private static GeneticsConfig Load() => JsonSerializer.Deserialize<GeneticsConfig>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "genetics.json")),
        new JsonSerializerOptions { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip })!;

    /// <summary>提取、换配置重载和组合后，普通种子可种植，异常种子始终被拦截。</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HarvestToSeed(bool abnormal)
    {
        var config = Load();
        config.AbnormalSegregationChance = 0;
        var service = new GeneticsService(config, new Random(31));
        var storage = new GameteBinding(service);
        var harvest = service.ApplyMaturityMutation(service.CreateInitialGenome("472"));
        var first = storage.Encode(service.ExtractGamete(harvest));
        var second = storage.Encode(service.ExtractGamete(harvest));
        config.AbnormalSeedChance = abnormal ? 1 : 0;
        var next = new GeneticsService(config);
        var loaded = new GameteBinding(next);
        Assert.True(loaded.TryDecode(first, out var a));
        Assert.True(loaded.TryDecode(second, out var b));
        Assert.True(next.TryCombineGametes(a, b, out var child));
        Assert.Equal(abnormal, child.IsAbnormalSeed);
        var seeds = new GenomeBinding(next);
        var text = seeds.Encode(child);
        Assert.Equal(!abnormal, seeds.CanPlant("472", text));
        Assert.False(seeds.CanPlant("745", text));
        foreach (var locus in child.Genes)
            Assert.Equal(new[] { a.Genes[locus.Key][0].Id, b.Genes[locus.Key][0].Id },
                locus.Value.Alleles.Select(x => x.Id));
    }

    /// <summary>保留异常状态，同源非空异常配子可以互补，双空仍失败。</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void AbnormalGameteIsPreserved(int ploidy)
    {
        var service = new GeneticsService(Load());
        var storage = new GameteBinding(service);
        var gamete = new GameteData { SchemaId = service.SchemaId, SourceId = "745", Ploidy = ploidy };
        if (ploidy > 0)
            gamete.Genes["GrowthRate"] = service.CreateInitialGenome("745").Genes["GrowthRate"].Alleles;
        string text = storage.Encode(gamete);
        Assert.True(storage.TryDecode(text, out var restored));
        Assert.Equal(ploidy, restored.Ploidy);
        Assert.False(service.ValidateGamete(restored));
        if (ploidy == 0)
            Assert.False(service.TryCombineGametes(restored, restored, out _));
        else
        {
            Assert.True(service.TryCombineGametes(restored, restored, out var child));
            Assert.Equal(4, child.Ploidy);
            Assert.Equal(SeedStatus.Abnormal, service.GetSeedStatus(child));
        }
        Assert.Equal(text, storage.Encode(restored));
    }

    /// <summary>异源组合失败不改变输入，拒绝损坏数据和错误指纹。</summary>
    [Fact]
    public void RejectsCorruptionAndIncompatiblePair()
    {
        var config = Load();
        config.AbnormalSegregationChance = 0;
        var service = new GeneticsService(config);
        var storage = new GameteBinding(service);
        var a = service.ExtractGamete(service.CreateInitialGenome("472"));
        var b = service.ExtractGamete(service.CreateInitialGenome("745"));
        string first = storage.Encode(a), second = storage.Encode(b);
        Assert.False(service.TryCombineGametes(a, b, out _));
        Assert.Equal(first, storage.Encode(a));
        Assert.Equal(second, storage.Encode(b));
        foreach (var invalid in new[] { "{}", "{", first.Replace(service.SchemaId, "bad"),
            first.Replace("GrowthRate", "missing"), first.Replace("\"Ploidy\":1", "\"Ploidy\":2"),
            first.Replace("\"Modifications\":0", "\"Modifications\":16") })
            Assert.False(storage.TryDecode(invalid, out _));
    }

    /// <summary>核对同堆扣料、满包替换及空间不足的拒绝路径。</summary>
    [Theory]
    [InlineData(1, 4, null, 0, 1, 0)]
    [InlineData(3, 0, null, 1, 1, 0)]
    [InlineData(3, 4, null, -1, 0, 0)]
    [InlineData(1, 4, 0, -1, 0, 0)]
    [InlineData(2, 4, 0, 0, 2, 0)]
    [InlineData(3, 0, 0, 1, 2, 0)]
    [InlineData(3, 1, 1, 1, 1, 1)]
    [InlineData(1, 1, 1, 0, 1, 1)]
    [InlineData(3, 4, 1, -1, 0, 0)]
    public void InventoryPlan(int a, int b, int? second, int output, int cost, int other)
    {
        int[] stacks = { a, b };
        Assert.Equal(output >= 0, BreedingSlots.TryPlan(stacks, 0, second, out var plan));
        if (output >= 0)
            Assert.Equal(new BreedingSlots(output, cost, other), plan);
        Assert.Equal(new[] { a, b }, stacks);
    }
}