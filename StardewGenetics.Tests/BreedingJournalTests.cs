using System.Text.Json;
using StardewGenetics.Core;
using StardewGenetics.Persistence;

namespace StardewGenetics.Tests;

/// <summary>验证收藏去重、存档与委托结算。</summary>
public sealed class BreedingJournalTests
{
    /// <summary>等价副本保留首次登记，不同基因型独立登记。</summary>
    [Fact]
    public void CollectionPreservesFirstEntryAcrossReload()
    {
        var service = new GeneticsService(TestConfig.Load());
        var binding = new GenomeBinding(service);
        var journal = BreedingJournal.Read(null)!;
        var berry = service.CreateInitialGenome("745");
        Assert.Equal(0, journal.Register(binding, berry, "春早", "第一天"));
        var loaded = BreedingJournal.Read(JsonSerializer.Serialize(journal))!;
        var copies = berry.Genes["GrowthRate"].Alleles;
        copies.Reverse();
        Assert.Equal(0, loaded.Register(binding, berry, "重名", "第二天"));
        Assert.Equal("春早", Assert.Single(loaded.Entries).Name);
        copies[0] = copies[1];
        Assert.Equal(1, loaded.Register(binding, berry, "新品", "第三天"));
    }

    /// <summary>初始模板不满足目标，育种后达标且读档不能重复交付。</summary>
    [Theory]
    [InlineData("472", "GrowthRate", "A")]
    [InlineData("487", "Yield", "B")]
    [InlineData("479", "Nutrition", "E")]
    [InlineData("745", "RegrowthRate", "R")]
    public void DeliveryChecksSourceTraitsAndCompletion(string source, string locus, string allele)
    {
        var config = TestConfig.Load();
        var order = BreedingOrder.All.Single(o => o.Source == source);
        var journal = new BreedingJournal();
        var original = new GeneticsService(config);
        Assert.False(journal.TryComplete(order, original, original.CreateInitialGenome(source)));
        config.Crops[source].Genes[locus] = new() { allele, allele };
        var service = new GeneticsService(config);
        var improved = service.CreateInitialGenome(source);
        Assert.False(journal.TryComplete(order with { Source = "other" }, service, improved));
        Assert.True(journal.TryComplete(order, service, improved));
        var loaded = BreedingJournal.Read(JsonSerializer.Serialize(journal))!;
        Assert.False(loaded.TryComplete(order, service, improved));
    }

    /// <summary>损坏记录不能重置成可重新领奖的空记录。</summary>
    [Theory]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("{\"Entries\":[null]}")]
    [InlineData("{\"Completed\":null}")]
    public void InvalidJournalIsRejected(string data) => Assert.Null(BreedingJournal.Read(data));
}
