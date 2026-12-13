using System.Text.Json;
using StardewGenetics.Core;
using StardewGenetics.Persistence;

namespace StardewGenetics.Tests;

/// <summary>验证默认目标可达、配置隔离及周期领奖。</summary>
public sealed class SeasonalOrderTests
{
    /// <summary>四季各有四份限定和四份常驻。</summary>
    [Theory]
    [InlineData("spring")]
    [InlineData("Summer")]
    [InlineData("Fall")]
    [InlineData("winter")]
    public void SeasonalCoverage(string season)
    {
        var active = BreedingOrder.All.Where(o => o.Available(new OrderDate(season, 1, 1))).ToList();
        Assert.Equal(8, active.Count);
        Assert.Equal(4, active.Count(o => o.Seasons.Length > 0));
        Assert.Equal(4, active.Count(o => o.Repeat == "Once"));
    }

    /// <summary>默认作物不能直接领奖，在原有位点改良后都能达标。</summary>
    [Fact]
    public void DefaultOrdersAreReachable()
    {
        var config = TestConfig.Load();
        var original = new GeneticsService(config);
        foreach (var order in BreedingOrder.All)
            Assert.False(order.Accepts(original, original.CreateInitialGenome(order.Source)), order.Id);
        foreach (var crop in config.Crops.Values)
        foreach (var (locus, copies) in crop.Genes)
        {
            string best = locus == "Stability" ? "S" : config.Loci[locus].Alleles.MaxBy(a => a.Dominance)!.Id;
            for (int i = 0; i < copies.Count; i++) copies[i] = best;
        }
        var improved = new GeneticsService(config);
        foreach (var order in BreedingOrder.All)
            Assert.True(order.Accepts(improved, improved.CreateInitialGenome(order.Source)), order.Id);
    }

    private const string Sample = "{\"Id\":\"example\",\"Source\":\"745\",\"Client\":\"甲\",\"Crop\":\"草莓\",\"Gold\":320,\"Seasons\":[\"spring\",\"fall\"],\"Repeat\":\"Week\",\"Requirements\":{\"GrowthRate\":0.2,\"Stability\":0.75}}";

    /// <summary>同一周只核销一次，跨周、换季与次年按游戏日期重新开放。</summary>
    [Theory]
    [InlineData("Week", true)]
    [InlineData("Season", false)]
    public void PeriodicCompletion(string repeat, bool nextWeek)
    {
        var order = Assert.Single(BreedingOrder.Parse("[" + Sample.Replace("Week", repeat) + "]", x => throw new Exception(x)));
        var service = new GeneticsService(TestConfig.Load());
        var crop = service.CreateInitialGenome("745");
        var journal = new BreedingJournal();
        Assert.False(journal.TryComplete(order, service, crop, new OrderDate("summer", 1, 5)));
        Assert.Empty(journal.Completed);
        Assert.True(journal.TryComplete(order, service, crop, new OrderDate("spring", 1, 1)));
        journal = BreedingJournal.Read(JsonSerializer.Serialize(journal))!;
        Assert.False(journal.TryComplete(order, service, crop, new OrderDate("Spring", 1, 7)));
        Assert.Equal(nextWeek, journal.TryComplete(order, service, crop, new OrderDate("spring", 1, 8)));
        Assert.True(journal.TryComplete(order, service, crop, new OrderDate("fall", 1, 1)));
        Assert.True(journal.TryComplete(order, service, crop, new OrderDate("spring", 2, 1)));
        Assert.Contains("草莓", order.Goal());
        Assert.Contains("稳定性", order.Goal());
        var stricter = order with { Requirements = new() { ["GrowthRate"] = .2, ["Stability"] = .76 } };
        Assert.False(stricter.Accepts(service, crop));
    }

    /// <summary>空表合法，错误条目逐条跳过，整份 JSON 损坏时报告错误。</summary>
    [Fact]
    public void BadRowsAndDuplicatesDoNotRemoveGoodOnes()
    {
        var warnings = new List<string>();
        Assert.Empty(BreedingOrder.Parse("[]", warnings.Add));
        string[] rows = { Sample, Sample, Sample.Replace("spring", "other"), Sample.Replace("Week", "Day"),
            Sample.Replace("320", "-1"), Sample.Replace("GrowthRate", "Wrong"), "null", "{}" };
        Assert.Single(BreedingOrder.Parse("[" + string.Join(",", rows) + "]", warnings.Add));
        Assert.Equal(rows.Length - 1, warnings.Count);
        Assert.ThrowsAny<JsonException>(() => BreedingOrder.Parse("[", warnings.Add));
    }

    /// <summary>更新后沿用原始一次性委托编号。</summary>
    [Fact]
    public void LegacyKeysRemainUnchanged()
    {
        var original = new[] { "spring", "summer", "fall", "berry" };
        var date = new OrderDate("winter", 3, 28);
        Assert.Equal(original, BreedingOrder.All.Where(o => o.Repeat == "Once").Select(o => o.CompletionKey(date)));
    }
}
