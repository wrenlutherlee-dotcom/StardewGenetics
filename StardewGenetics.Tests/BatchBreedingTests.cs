using StardewGenetics.Core;
using StardewGenetics.Core.Data;
using StardewGenetics.Game;
using StardewGenetics.Persistence;

namespace StardewGenetics.Tests;

/// <summary>批量扣料、分堆和异常种子说明。</summary>
public sealed class BatchBreedingTests
{
    /// <summary>育苗成本按整批计算，非法配置不能免费，极大数量不能溢出成负费用。</summary>
    [Fact]
    public void NurseryCostsScaleWithBatch()
    {
        var settings = new ModConfig();
        Assert.Equal(20L, settings.NurseryTotal(1));
        Assert.Equal(60L, settings.NurseryTotal(3));
        settings.NurseryFee = 0;
        Assert.Equal(3L, settings.NurseryTotal(3));
        settings.NurseryFee = int.MaxValue;
        Assert.Equal(9999L * int.MaxValue, settings.NurseryTotal(int.MaxValue));
    }

    /// <summary>连续批次保留余量，耗尽、同堆重复占用和产物回填时释放对应选择。</summary>
    [Fact]
    public void ReuseOnlyRemainingOriginalMaterials()
    {
        object source = new(), other = new();
        Assert.True(BreedingSlots.CanReuse(source, source, 3, 0, 2));
        Assert.False(BreedingSlots.CanReuse(source, source, 1, 0, 2));
        Assert.True(BreedingSlots.CanReuse(source, source, 2, 1));
        Assert.False(BreedingSlots.CanReuse(source, source, 1, 1));
        Assert.False(BreedingSlots.CanReuse(source, null, 1, 0));
        Assert.False(BreedingSlots.CanReuse(source, other, 4, 0));
        Assert.True(BreedingSlots.CanReuse(other, other, 1, 0));
    }

    /// <summary>单堆提取、两堆组合和同堆自交分别受可用材料限制。</summary>
    [Theory]
    [InlineData(7, null, false, 7)]
    [InlineData(7, 3, false, 3)]
    [InlineData(2, 9, false, 2)]
    [InlineData(7, 7, true, 3)]
    [InlineData(1, 1, true, 0)]
    public void CountUsesSelectedStacks(int first, int? second, bool same, int expected) =>
        Assert.Equal(expected, BreedingSlots.BatchCount(first, second, same));

    /// <summary>双份产物优先填已有堆，超出上限的部分拆入材料格和空格。</summary>
    [Fact]
    public void TwoOutputsPerInputCanFillAndSplit()
    {
        int[] bag = { 999, 998, 0 };
        Assert.True(BreedingSlots.TryBatch(bag, 0, null, 999, new[] { 1998 },
            (_, slot) => slot < 0 ? 999 : 1, out var plan));
        Assert.Equal(new[] { (0, 1, 1, true), (0, 0, 999, false), (0, 2, 998, false) }, plan);
        Assert.Equal(new[] { 999, 998, 0 }, bag);
    }

    /// <summary>同堆自交留下奇数余量，空间不足不发放任何一组，不能超扣。</summary>
    [Fact]
    public void PartialPlanIsNeverCommitted()
    {
        int[] bag = { 7, 0 };
        Assert.False(BreedingSlots.TryBatch(bag, 0, 0, 3, new[] { 2, 1 }, (_, _) => 999, out var failed));
        Assert.Empty(failed);
        Assert.False(BreedingSlots.TryBatch(bag, 0, 0, 4, new[] { 4 }, (_, _) => 999, out _));
        Assert.True(BreedingSlots.TryBatch(bag, 0, 0, 3, new[] { 3 }, (_, _) => 999, out var plan));
        Assert.Equal((0, 1, 3, false), Assert.Single(plan));
        Assert.Equal(new[] { 7, 0 }, bag);
    }

    /// <summary>两堆耗尽后，正常和异常种子可分别占用两个材料格。</summary>
    [Fact]
    public void BothSpentSlotsCanBeReused()
    {
        Assert.True(BreedingSlots.TryBatch(new[] { 10, 10 }, 0, 1, 10, new[] { 9, 1 },
            (_, slot) => slot < 0 ? 999 : 0, out var plan));
        Assert.Equal(new[] { (0, 0, 9, false), (1, 1, 1, false) }, plan);
    }

    /// <summary>原本正常的配子组合仍可命中独立异常，读档不重抽，提示不把它归为突变。</summary>
    [Fact]
    public void RandomFailurePersistsWithNormalGenes()
    {
        var config = TestConfig.Load();
        config.AbnormalSeedChance = 1;
        config.AbnormalSegregationChance = 0;
        var service = new GeneticsService(config);
        var parent = service.CreateInitialGenome("472");
        var pair = service.ExtractGametesSegregation(parent);
        Assert.True(service.TryCombineGametes(pair[0], pair[1], out var seed));
        Assert.True(parent.IsSameGenotype(seed));
        var raw = new GenomeBinding(service).Encode(seed);
        config.AbnormalSeedChance = 0;
        var next = new GeneticsService(config);
        Assert.True(new GenomeBinding(next).TryDecode(raw, out var restored));
        Assert.Contains("随机异常", new GeneticDisplay(next, new ModConfig()).Describe(restored, false));
        Assert.False(next.CanSeedGerminate(restored));
    }

    /// <summary>区分单倍体、越界倍性和缺失的生存位点。</summary>
    [Fact]
    public void ExplainStructuralFailures()
    {
        var config = TestConfig.Load();
        config.Crops["472"].RequiredLoci = new() { "GrowthRate" };
        var genetics = new GeneticsService(config);
        var display = new GeneticDisplay(genetics, new ModConfig());
        var seed = genetics.CreateInitialGenome("472");
        Assert.Empty(display.SeedFailure(seed));
        seed.Genes.Remove("GrowthRate");
        Assert.Contains("缺少必需位点", display.SeedFailure(seed));
        seed.Ploidy = 4;
        foreach (var gene in seed.Genes.Values) gene.Alleles.AddRange(gene.Alleles.ToArray());
        Assert.Contains("超出允许范围", display.SeedFailure(seed));
        seed.Ploidy = 1;
        seed.IsAbnormalSeed = true;
        foreach (var gene in seed.Genes.Values) gene.Alleles.RemoveRange(1, 3);
        Assert.Contains("单倍体", display.SeedFailure(seed));
        Assert.DoesNotContain("随机异常", display.SeedFailure(seed));
    }

    /// <summary>不同来源限制下的风险与实际组合共用同一概率。</summary>
    [Fact]
    public void PreviewUsesConfiguredRisk()
    {
        var config = TestConfig.Load();
        config.AbnormalSeedChance = .05;
        config.AbnormalSegregationChance = 0;
        var genetics = new GeneticsService(config);
        var editor = new GeneEditingService(genetics);
        GameteData Purify(GameteData g)
        {
            Assert.True(editor.TryEngineer(EngineeringAction.Purify, g, Array.Empty<GeneCopy>(), null, out var products));
            return Assert.Single(products);
        }
        var a = genetics.ExtractGamete(genetics.CreateInitialGenome("472"));
        var b = genetics.ExtractGamete(genetics.CreateInitialGenome("745"));
        Assert.Equal(.05, genetics.CombinationRisk(a, a), 6);
        Assert.Equal(.0375, genetics.CombinationRisk(Purify(a), a), 6);
        Assert.Equal(.025, genetics.CombinationRisk(Purify(a), Purify(a)), 6);
        Assert.Equal(.0375, genetics.CombinationRisk(Purify(a), Purify(b)), 6);
    }
}
