using System.Text.Json;
using StardewGenetics.Core;
using StardewGenetics.Core.Data;
using StardewGenetics.Game;
using StardewGenetics.Persistence;

namespace StardewGenetics.Tests;

/// <summary>验证互补、配子工程、背包预留及异常种子存档。</summary>
public sealed class EngineeringTests
{
    private readonly GeneticsService service;
    private readonly GeneEditingService editor;
    private readonly GameteBinding storage;
    private static readonly GeneCopy A = new("GrowthRate", 0);
    private static readonly GeneCopy B = new("Yield", 0);

    /// <summary>用真实配置，关闭随机异常以隔离结构判定。</summary>
    public EngineeringTests()
    {
        var config = JsonSerializer.Deserialize<GeneticsConfig>(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "genetics.json")),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip })!;
        config.AbnormalSeedChance = 0;
        service = new GeneticsService(config, new Random(17));
        editor = new GeneEditingService(service);
        storage = new GameteBinding(service);
    }

    private GameteData Sample(int a, int b, string id = "745")
    {
        var genome = service.CreateInitialGenome(id);
        var g = new GameteData { SourceId = id, SchemaId = service.SchemaId,
            Ploidy = a == b || a * b == 0 ? Math.Max(a, b) : 2 };
        if (a > 0) g.Genes[A.Locus] = Enumerable.Repeat(genome.Genes[A.Locus].Alleles[0], a).ToList();
        if (b > 0) g.Genes[B.Locus] = Enumerable.Repeat(genome.Genes[B.Locus].Alleles[0], b).ToList();
        return g;
    }

    private GameteData Run(EngineeringAction action, GameteData source, params GeneCopy[] selection)
    {
        string before = storage.Encode(source);
        Assert.True(editor.TryEngineer(action, source, selection, null, out var products));
        Assert.Equal(before, storage.Encode(source));
        var product = Assert.Single(products);
        Assert.True(product.IsSourceUnrestricted);
        Assert.Equal(source.SourceId, product.SourceId);
        Assert.True(storage.TryDecode(storage.Encode(product), out var restored));
        Assert.Equal(storage.Encode(product), storage.Encode(restored));
        return product;
    }

    /// <summary>不均衡配子继承记录倍性，合并只看实际副本数。</summary>
    [Fact]
    public void ComplementUsesRealCounts()
    {
        var original = Sample(2, 2);
        var abb = Run(EngineeringAction.Delete, original, A);
        var aab = Run(EngineeringAction.Cut, original, A, new GeneCopy(A.Locus, 1), B);
        Assert.False(abb.IsBalanced);
        Assert.Equal(2, abb.Ploidy);
        Assert.Equal(2, aab.Ploidy);
        Assert.False(service.CanCombineGametes(abb, abb));
        Assert.True(service.TryGetCombinedPloidy(abb, aab, out int preview));
        Assert.True(service.TryCombineGametes(abb, aab, out var child));
        Assert.Equal(3, preview);
        Assert.Equal(preview, child.Ploidy);
        Assert.All(child.Genes.Values, g => Assert.Equal(3, g.Alleles.Count));
        Assert.True(service.CanSeedGerminate(child));
    }

    /// <summary>旧格式不能把副本丢失误读成不均衡配子，均衡数据保持旧堆叠键。</summary>
    [Fact]
    public void StoragePreservesVersionBoundaries()
    {
        var old = storage.Encode(Sample(2, 2));
        Assert.Contains("\"Version\":1", old);
        Assert.True(storage.TryDecode(old, out var restored));
        Assert.Equal(old, storage.Encode(restored));
        var edited = storage.Encode(Sample(1, 2));
        Assert.Contains("\"Version\":2", edited);
        Assert.False(storage.TryDecode(edited.Replace("\"Version\":2", "\"Version\":1"), out _));
        Assert.False(storage.TryDecode(old.Replace("\"Version\":1", "\"Version\":2"), out _));
    }

    /// <summary>不均衡后代继承原始记录，恢复均衡后按实际副本重算。</summary>
    [Fact]
    public void RecordedPloidyDoesNotFollowLargestLocus()
    {
        var source = Sample(4, 4);
        var uneven = Run(EngineeringAction.Cut, source, A, B, new GeneCopy(B.Locus, 1));
        Assert.Equal(4, uneven.Ploidy);
        var balanced = Run(EngineeringAction.Delete, uneven, B);
        Assert.Equal(1, balanced.Ploidy);
        Assert.True(balanced.IsBalanced);
    }

    /// <summary>来源和缺失位点按双方并集处理。</summary>
    [Fact]
    public void DisjointLociAndSource()
    {
        var a = Sample(2, 0);
        var b = Sample(0, 2, "472");
        Assert.False(service.CanCombineGametes(a, b));
        Assert.True(service.TryCombineGametes(Run(EngineeringAction.Purify, a), b, out var child));
        Assert.Equal("472", child.SourceId);
        Assert.Equal(2, child.Genes.Count);
        Assert.True(service.CanCombineGametes(a, Sample(0, 2)));
    }

    /// <summary>空万能配子可组合，单倍异常种子只能保存。</summary>
    [Fact]
    public void EmptyUniversalAndHaploid()
    {
        var empty = Run(EngineeringAction.Delete, Sample(1, 1), A, B);
        Assert.Equal(0, empty.Ploidy);
        Assert.False(service.CanCombineGametes(empty, empty));
        Assert.False(service.CanCombineGametes(Sample(0, 0), Sample(2, 2)));
        Assert.True(service.TryCombineGametes(empty, Sample(2, 2), out var diploid));
        Assert.True(service.CanSeedGerminate(diploid));
        Assert.True(service.TryCombineGametes(Sample(1, 1), empty, out var seed));
        var seeds = new GenomeBinding(service);
        Assert.True(seeds.TryDecode(seeds.Encode(seed), out var restored));
        Assert.Equal(1, restored.Ploidy);
        Assert.False(service.ValidateGenome(restored));
        Assert.False(service.CanSeedGerminate(restored));
        Assert.Throws<ArgumentException>(() => service.ExtractGamete(restored));
    }

    /// <summary>复制独立，新增需要万能供体，均衡结果重算倍性。</summary>
    [Fact]
    public void CopyAndInsert()
    {
        var g = Run(EngineeringAction.Cut, Sample(2, 2), A, B);
        Assert.Equal(1, g.Ploidy);
        var copy = Run(EngineeringAction.Copy, g);
        Assert.NotSame(g.Genes[A.Locus], copy.Genes[A.Locus]);
        var target = Sample(1, 1, "472");
        Assert.False(editor.TryEngineer(EngineeringAction.Insert, target, Array.Empty<GeneCopy>(), target, out _));
        Assert.True(editor.TryEngineer(EngineeringAction.Insert, target, Array.Empty<GeneCopy>(), copy, out var results));
        var product = Assert.Single(results);
        Assert.Equal(2, product.Ploidy);
        Assert.True(product.IsSourceUnrestricted);
        Assert.Equal(target.SourceId, product.SourceId);
        Assert.Single(target.Genes[A.Locus]);
    }

    /// <summary>人工诱导仅改变指定副本，错误选择不影响原材料。</summary>
    [Fact]
    public void InductionAndInvalidSelection()
    {
        var g = Sample(2, 2);
        var changed = Run(EngineeringAction.Induce, g, A);
        Assert.Equal(new[] { "a", "A" }, changed.Genes[A.Locus].Select(x => x.Id));
        Assert.Equal(g.Genes[B.Locus], changed.Genes[B.Locus]);
        string before = storage.Encode(g);
        Assert.False(editor.TryEngineer(EngineeringAction.Induce, g, new[] { A, B }, null, out _));
        Assert.False(editor.TryEngineer(EngineeringAction.Cut, g, new[] { A, A }, null, out _));
        Assert.False(editor.TryEngineer(EngineeringAction.Delete, g, new[] { new GeneCopy(A.Locus, 2) }, null, out _));
        Assert.Equal(before, storage.Encode(g));
    }

    /// <summary>双产物逐位点守恒，单副本分离必有一枚空产物。</summary>
    [Theory]
    [InlineData(1, 0)]
    [InlineData(1, 1)]
    [InlineData(2, 3)]
    [InlineData(4, 4)]
    public void Separate(int a, int b)
    {
        var g = Sample(a, b);
        Assert.True(editor.TryEngineer(EngineeringAction.Separate, g, Array.Empty<GeneCopy>(), null, out var pair));
        Assert.Equal(2, pair.Length);
        Assert.All(pair, p => Assert.True(p.IsSourceUnrestricted && service.ValidateGameteStructure(p)));
        foreach (var (id, copies) in g.Genes)
        {
            var counts = pair.Select(p => p.Genes.GetValueOrDefault(id)?.Count ?? 0).ToArray();
            Assert.Equal(copies.Count, counts.Sum());
            Assert.InRange(Math.Abs(counts[0] - counts[1]), 0, 1);
        }
        if (a + b == 1) Assert.Contains(pair, p => p.IsEmpty && p.Ploidy == 0);
        Assert.False(editor.TryEngineer(EngineeringAction.Separate, Sample(0, 0), Array.Empty<GeneCopy>(), null, out _));
    }

    /// <summary>同堆扣两件、复制保留源格、满包空间不足均在预留阶段判定。</summary>
    [Fact]
    public void PlanSlots()
    {
        Assert.True(EngineeringPlan.TryPlan(EngineeringAction.Separate, new[] { 0, 1, 1 }, new[] { 1, 2 }, out var split));
        Assert.Equal(2, split.Costs[1]);
        Assert.Equal(2, split.Outputs.Distinct().Count());
        Assert.False(EngineeringPlan.TryPlan(EngineeringAction.Separate, new[] { 0, 1, 1 }, new[] { 1, 1 }, out _));
        Assert.False(EngineeringPlan.TryPlan(EngineeringAction.Separate, new[] { 0, 1, 1 }, new[] { 1, 3 }, out _));
        Assert.True(EngineeringPlan.TryPlan(EngineeringAction.Copy, new[] { 0, 1 }, new[] { 1, 1 }, out var copy));
        Assert.False(copy.Costs.ContainsKey(0));
        Assert.Equal(1, Assert.Single(copy.Outputs));
    }
}
