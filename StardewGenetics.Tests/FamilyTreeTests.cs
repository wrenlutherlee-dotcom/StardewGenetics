using System.Text.Json;
using StardewGenetics.Core;
using StardewGenetics.Persistence;

namespace StardewGenetics.Tests;

/// <summary>家系记录、代次和旧档兼容。</summary>
public sealed class FamilyTreeTests
{
    private readonly FamilyTree tree = new();

    /// <summary>只读货架、普通商品与奖励复用初始编号，沿用旧版节点键。</summary>
    [Fact]
    public void InitialFamilyMatchesPreviewAndExistingRecords()
    {
        var binding = new GenomeBinding(new GeneticsService(TestConfig.Load()));
        string data = binding.Initial("472");
        var initial = FamilyNode.Initial(data, "春1");
        string key = initial.Key();
        Assert.Equal(key, FamilyNode.Initial(data, "").Key());
        Assert.Equal(key, FamilyNode.Initial(data, "夏10").Key());
        Assert.Equal(key, new FamilyNode("初始品系", data, false, "", "春3", 0, Array.Empty<string>()).Key());
        Assert.NotEqual(key, FamilyNode.Initial(binding.Initial("745"), "春1").Key());
        Assert.NotEqual(key, (initial with { Operation = "商店变异" }).Key());
        Assert.Equal($"{key[..6]} · F0 · 初始品系", FamilyNode.Describe(key, JsonSerializer.Serialize(initial)));
    }

    /// <summary>提示区分已知代次、不完整记录和混合来源，不把未知来源显示成初代。</summary>
    [Fact]
    public void FamilyTooltipRequiresVerifiedHistory()
    {
        var child = new FamilyNode("组合", "data", false, "", "夏1", 3, new[] { "a", "b" });
        string key = child.Key();
        Assert.Equal($"{key[..6]} · F3 · 组合", FamilyNode.Describe(key, JsonSerializer.Serialize(child)));
        Assert.Contains("世代未知", FamilyNode.Describe(key, JsonSerializer.Serialize(child with { Generation = null })));
        Assert.Contains("记录缺失", FamilyNode.Describe(key, "{}"));
        Assert.Contains("混合来源", FamilyNode.Describe(FamilyStack.Mixed, null));
        Assert.Contains("历史来源未知", FamilyNode.Describe(FamilyStack.Unknown, null));
        var wild = FamilyNode.Initial("data", "春1") with { Operation = "掉落与奖励变异" };
        Assert.Contains("F0 · 野生变异", FamilyNode.Describe(wild.Key(), JsonSerializer.Serialize(wild)));
    }

    private string Save(string name, params string[] parents)
    {
        var generation = FamilyTree.Generation(name == "组合", parents.Select(p => tree.Find(p)?.Generation));
        var node = new FamilyNode(name, "sample", name == "提取", "", "春1", generation, parents);
        string id = node.Key();
        var restored = FamilyNode.Read(id, JsonSerializer.Serialize(node));
        Assert.NotNull(restored);
        tree.Add(id, restored!);
        return id;
    }

    /// <summary>追踪两代、自交、工程供体和自然突变，重复祖先折叠。</summary>
    [Fact]
    public void CrossAndDonorSurviveTwoGenerations()
    {
        var a = Save("甲");
        var b = Save("乙");
        var donor = Save("纯化", Save("提取", b));
        var edited = Save("新增", Save("提取", a), donor);
        var child = Save("组合", edited, Save("提取", a));
        var mutation = Save("自然突变", child);
        var gamete = Save("提取", mutation);
        var self = Save("组合", gamete, gamete);
        Assert.Equal(1, tree.Find(mutation)!.Generation);
        Assert.Equal(2, tree.Find(self)!.Generation);
        Assert.Equal(new[] { gamete, gamete }, tree.Find(self)!.Parents);
        Assert.Equal(self, Assert.Single(tree.Children(gamete)));
        var history = tree.Ancestors(self);
        Assert.Equal(gamete, history[0]);
        Assert.Contains(b, history);
        Assert.Contains(donor, history);
        Assert.Equal(1, history.Count(k => k == a));
        Assert.DoesNotContain(self, history);
    }

    /// <summary>同一品系的重复提取复用记录，来自不同亲本则分开。</summary>
    [Fact]
    public void DistinctParentsDoNotMerge()
    {
        var a = Save("甲");
        var b = Save("乙");
        string sample = Save("提取", a);
        Assert.Equal(sample, Save("提取", a));
        Assert.NotEqual(sample, Save("提取", b));
        Assert.Single(tree.Children(a));
        var node = tree.Find(sample)!;
        Assert.Equal(sample, (node with { Date = "冬28" }).Key());
        Assert.NotEqual(sample, (node with { Label = "不同名称" }).Key());
    }

    /// <summary>缺失或损坏的记录不推测亲本或代数。</summary>
    [Fact]
    public void MissingEvidenceStaysUnknown()
    {
        string id = Save("组合", Save("甲"), "missing");
        Assert.Null(tree.Find(id)!.Generation);
        Assert.Contains("missing", tree.Ancestors(id));
        Assert.Null(FamilyNode.Read(id, "{"));
        Assert.Null(FamilyNode.Read(id, "{}"));
        Assert.Null(FamilyNode.Read("wrong", JsonSerializer.Serialize(tree.Find(id))));
    }

    /// <summary>同型不同来源分开收藏，旧品系没有家系标识时仍可读。</summary>
    [Fact]
    public void AlbumDoesNotInventUnknownParents()
    {
        var journal = BreedingJournal.Read("{\"Entries\":[{\"Name\":\"old\",\"Date\":\"1\",\"Genome\":\"unknown\"}],\"Completed\":[]}")!;
        Assert.Null(journal.Entries[0].Family);
        var service = new GeneticsService(TestConfig.Load());
        var binding = new GenomeBinding(service);
        var crop = service.CreateInitialGenome("745");
        Assert.Equal(1, journal.Register(binding, crop, "甲", "1", "sourceA"));
        Assert.Equal(2, journal.Register(binding, crop, "乙", "2", "sourceB"));
        journal = BreedingJournal.Read(JsonSerializer.Serialize(journal))!;
        Assert.Equal(1, journal.Register(binding, crop, "丙", "3", "sourceA"));
        Assert.Equal(3, journal.Entries.Count);
    }

    /// <summary>长链按迭代方式查询，不把祖先序列化到后代节点。</summary>
    [Fact]
    public void LongHistoryHasBoundedNodeSize()
    {
        string id = Save("祖先");
        for (int i = 0; i < 1000; i++) id = Save("剪切", id);
        Assert.Equal(1000, tree.Ancestors(id).Count);
        Assert.True(JsonSerializer.Serialize(tree.Find(id)).Length < 500);
    }
}
