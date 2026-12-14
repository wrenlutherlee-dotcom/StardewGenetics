using StardewGenetics.Core;
using StardewGenetics.Core.Data;
using StardewGenetics.Persistence;
using Xunit;

namespace StardewGenetics.Tests;

/// <summary>物品遗传身份与家系追溯分别验证。</summary>
public sealed class FamilyStackTests
{
    /// <summary>允许普通跨家系合堆，保护只放行双方均受保护的同源物品。</summary>
    [Fact]
    public void ProtectionRequiresSameLineAndMode()
    {
        Assert.True(FamilyStack.Allows("a", false, "b", false));
        Assert.True(FamilyStack.Allows("a", true, "a", true));
        Assert.False(FamilyStack.Allows("a", true, "b", true));
        Assert.False(FamilyStack.Allows("a", true, "a", false));
        Assert.False(FamilyStack.Allows("a", false, "a", true));
    }

    /// <summary>满堆、部分转入、同源及未知来源场景。</summary>
    [Theory]
    [InlineData("a", "b", 0, "a")]
    [InlineData("a", "b", 9, FamilyStack.Mixed)]
    [InlineData("a", "a", 9, "a")]
    [InlineData("a", FamilyStack.Unknown, 1, FamilyStack.Unknown)]
    [InlineData(FamilyStack.Mixed, "b", 1, FamilyStack.Mixed)]
    [InlineData("b", FamilyStack.Mixed, 1, FamilyStack.Mixed)]
    public void OnlyTransferredItemsChangeOrigin(string target, string source, int moved, string expected)
        => Assert.Equal(expected, FamilyStack.Merge(target, source, moved));

    /// <summary>混合来源不构造共同祖先，已知的另一亲本仍可查找后代。</summary>
    [Fact]
    public void MixedParentDoesNotConnectUnrelatedFamilies()
    {
        var tree = new FamilyTree();
        var child = new FamilyNode("组合", "sample", false, "", "春1",
            FamilyTree.Generation(true, new int?[] { null, 3 }), new[] { FamilyStack.Mixed, "a" });
        tree.Add(child.Key(), child);
        Assert.Null(child.Generation);
        Assert.Empty(tree.Children(FamilyStack.Mixed));
        Assert.Equal(child.Key(), Assert.Single(tree.Children("a")));
        Assert.Contains(FamilyStack.Mixed, tree.Ancestors(child.Key()));
    }

    /// <summary>配子按等位基因副本比较，工程标记和损坏的数据不可混入。</summary>
    [Fact]
    public void EquivalentGametesIgnoreOrderAndFormatting()
    {
        var service = new GeneticsService(TestConfig.Load());
        var storage = new GameteBinding(service);
        var sample = new GameteData { SourceId = "745", Ploidy = 2, SchemaId = service.SchemaId };
        sample.Genes["GrowthRate"] = service.CreateInitialGenome("745").Genes["GrowthRate"].Alleles.ToList();
        string encoded = storage.Encode(sample);
        string other = encoded.Replace("[\"A\",\"a\"]", "[\"a\", \"A\"]");
        Assert.NotEqual(encoded, other);
        Assert.True(storage.CanStack(encoded, other));
        Assert.False(storage.CanStack(encoded, encoded.Replace("\"Modifications\":0", "\"Modifications\":1")));
        Assert.False(storage.CanStack("bad", "bad"));
        Assert.False(new GenomeBinding(service).CanStack("bad", "bad"));
    }
}
