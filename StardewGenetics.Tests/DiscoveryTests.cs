using System.Text.Json;
using StardewGenetics.Core;
using StardewGenetics.Core.Data;
using StardewGenetics.Game;

namespace StardewGenetics.Tests;

/// <summary>特殊发现依据本次操作，不能仅凭初代模板或子代能否萌发判定。</summary>
public sealed class DiscoveryTests
{
    /// <summary>覆盖零倍、未减数、异常中间值与奇数亲本的两个正常结果。</summary>
    [Theory]
    [InlineData(2, 0, "zero")]
    [InlineData(2, 2, "full")]
    [InlineData(3, 1, null)]
    [InlineData(3, 2, null)]
    [InlineData(4, 2, null)]
    [InlineData(5, 1, "offset")]
    [InlineData(5, 4, "offset")]
    [InlineData(5, 6, null)]
    public void ExtractionUsesActualParent(int parent, int copies, string? expected) =>
        Assert.Equal(expected, GeneticDiscovery.Extraction(parent, copies));

    /// <summary>组合无效或普通自然组合不计互补，空万能需先纯化。</summary>
    [Fact]
    public void DistinguishesComplementTypes()
    {
        var service = new GeneticsService(TestConfig.Load());
        var crop = service.CreateInitialGenome("745");
        GameteData Sample(int a, int b)
        {
            var g = new GameteData { SchemaId = service.SchemaId, SourceId = "745", Ploidy = Math.Max(a, b) };
            if (a > 0) g.Genes["GrowthRate"] = Enumerable.Repeat(crop.Genes["GrowthRate"].Alleles[0], a).ToList();
            if (b > 0) g.Genes["Yield"] = Enumerable.Repeat(crop.Genes["Yield"].Alleles[0], b).ToList();
            return g;
        }
        var normal = Sample(1, 1);
        var empty = Sample(0, 0);
        string? Kind(GameteData first, GameteData second) => GeneticDiscovery.Combination(service, first, second);
        Assert.Null(Kind(normal, normal));
        Assert.Null(Kind(empty, normal));
        Assert.Null(Kind(Sample(1, 2), normal));
        Assert.Equal("window", Kind(Sample(2, 2), normal));
        Assert.Equal("copies", Kind(Sample(1, 2), Sample(2, 1)));
        Assert.Equal("copies", Kind(Sample(1, 0), Sample(0, 1)));
        Assert.True(new GeneEditingService(service).TryEngineer(EngineeringAction.Purify, empty,
            Array.Empty<GeneCopy>(), null, out var products));
        Assert.Equal("empty", Kind(Assert.Single(products), normal));
    }

    /// <summary>旧档自动补空记录，读档后首次证据与奖励均不重复。</summary>
    [Fact]
    public void FirstEvidenceOnly()
    {
        var data = JsonSerializer.Deserialize<ResearchProgress>("{}")!;
        Assert.True(data.Discover("full", "首次"));
        var saved = JsonSerializer.Deserialize<ResearchProgress>(JsonSerializer.Serialize(data))!;
        Assert.False(saved.Discover("full", "再次"));
        Assert.False(saved.Discover("invalid", "未知"));
        Assert.Equal("首次", saved.Discoveries["full"]);
        Assert.Equal(150, saved.Experience);
    }
}
