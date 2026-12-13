using StardewGenetics.Core;
using StardewGenetics.Game;
using System.Text.Json;
using StardewGenetics.Core.Data;
using StardewGenetics.Persistence;

namespace StardewGenetics.Tests;

/// <summary>传统繁殖只由亲本产生后代，不允许传入指定配子。</summary>
public sealed class ReproductionTests
{
    /// <summary>缺字段旧档首次抽取，重载和失败不能重抽，下一轮收获允许再抽一次。</summary>
    [Fact]
    public void CycleRestoresSeedAndLocksMisses()
    {
        int calls = 0;
        Pollination Roll() => new(1, "自然异交", "p", "q", BreedingResult.Viable, (++calls).ToString());
        string raw = Pollination.Resolve(null, Roll);
        Assert.Equal("1", Pollination.Read(Pollination.Resolve(raw, Roll))!.Seed);
        string miss = Pollination.Resolve(null, () => new(1, "", "", "", null, null));
        Assert.Null(Pollination.Read(Pollination.Resolve(miss, Roll))!.Seed);
        Assert.Null(Pollination.Read(Pollination.Resolve("{\"Version\":2}", Roll)));
        Assert.Equal("2", Pollination.Read(Pollination.Resolve(null, Roll))!.Seed);
    }

    /// <summary>新科研路线在不使用下一级能力时可完成两次突破，重复发现不再奖励。</summary>
    [Fact]
    public void NoCircularUnlocks()
    {
        var cfg = new ModConfig();
        var state = new ResearchProgress();
        var service = Service();
        var sample = service.CreateInitialGenome("745");
        var a = service.ExtractGamete(sample);
        var b = service.ExtractGamete(service.CreateInitialGenome("472"));
        Assert.False(state.CanEngineer(EngineeringAction.Copy, cfg));
        Assert.False(state.CanPair(a, a, cfg));
        state.Crops.UnionWith(Enumerable.Range(1, 10).Select(i => i.ToString()));
        state.Steps.UnionWith(new[] { "Self", "Rename", "Register" });
        Assert.Equal(5, state.Level);
        Assert.True(state.Choose(false));
        Assert.False(state.CanPair(a, a, cfg));
        foreach (var id in TestConfig.Load().Crops.Keys) state.Observe(service, service.CreateInitialGenome(id), cfg);
        Assert.Equal(9, state.Level);
        Assert.True(state.CanPair(a, a, cfg));
        Assert.False(state.CanPair(a, b, cfg));
        Assert.True(state.CanEngineer(EngineeringAction.Copy, cfg));
        Assert.False(state.CanEngineer(EngineeringAction.Purify, cfg));
        state.Steps.UnionWith(new[] { "Extract", "Combine", "Copy", "Cut", "Separate", "Delete", "Insert" });
        Assert.Equal(10, state.Level);
        Assert.True(state.CanEngineer(EngineeringAction.Purify, cfg));
        Assert.True(state.CanPair(a, b, cfg));
        int xp = state.Experience;
        state = JsonSerializer.Deserialize<ResearchProgress>(JsonSerializer.Serialize(state))!;
        state.Steps.Add("Self");
        state.Observe(service, sample, cfg);
        Assert.Equal(xp, state.Experience);
    }

    /// <summary>显示开关不能绕过等级，理想分布预览不抽取配子。</summary>
    [Fact]
    public void RestrictedDisplay()
    {
        var service = Service();
        var sample = service.CreateInitialGenome("745");
        var display = new GeneticDisplay(service, new ModConfig());
        Assert.DoesNotContain("基因型", display.Describe(sample, true, 0));
        Assert.Contains("部分检测", display.Describe(sample, true, 3));
        Assert.Contains("基因型", display.Describe(sample, true, 4));
        Assert.DoesNotContain("倍", display.Describe(sample, true, 4));
        Assert.Contains("2 倍", display.Describe(sample, true, 7));
        Assert.Empty(display.Describe(service.ExtractGamete(sample), 4));
        Assert.Contains("50%", GeneticDisplay.Forecast(sample, sample));
    }

    /// <summary>连续结果按再生倒计时重开窗口，温室单独应用倍率。</summary>
    [Fact]
    public void WindowsAndEnvironment()
    {
        var rule = new PollinationRule { Chance = .5, Greenhouse = 2, Rain = .5 };
        rule.Seasons["winter"] = 0;
        Assert.False(rule.InWindow(false, 2, 0));
        Assert.True(rule.InWindow(false, 1, 4));
        Assert.False(rule.InWindow(true, 0, 3));
        Assert.True(rule.InWindow(true, 0, 1));
        Assert.Equal(0, rule.Rate(false, false, "Winter"));
        Assert.Equal(1, rule.Rate(true, true, "Winter"));
        Assert.Equal(.25, rule.Rate(false, true, "Spring"));
    }

    /// <summary>自交按配置扣料，下一代仅在受精后产生，来源不明时不推测世代。</summary>
    [Fact]
    public void CostsAndPedigree()
    {
        Assert.False(BreedingSlots.TryBatch(new[] { 3 }, 0, null, 2, new[] { 1 }, (_, _) => 99, out _, 2));
        Assert.True(BreedingSlots.TryBatch(new[] { 4 }, 0, null, 2, new[] { 1 }, (_, _) => 99, out var plan, 2));
        Assert.Equal(0, Assert.Single(plan).Slot);
        foreach (string method in new[] { "制种自交", "自交", "杂交", "人工授粉", "自然自交", "自然异交" })
            Assert.Equal(4, FamilyTree.Generation(FamilyTree.Advances(method), new int?[] { 1, 3 }));
        Assert.Null(FamilyTree.Generation(true, new int?[] { 2, null }));
        Assert.False(FamilyTree.Advances("独立提取"));
        var settings = new ModConfig { SeedMakerMode = "Self" };
        Assert.False(settings.Clones("745"));
        settings.SeedMakerModes["745"] = "Clone";
        Assert.True(settings.Clones("745"));
        Assert.False(settings.Clones("472"));
    }

    /// <summary>以实际异交子代验证存档快照、亲本不变和同周期幂等性。</summary>
    [Fact]
    public void PollinatedGenomeAndBothParentsSurviveReload()
    {
        var service = Service();
        var binding = new GenomeBinding(service);
        var a = service.CreateInitialGenome("745");
        var b = service.CreateInitialGenome("745");
        b.Genes["GrowthRate"].Alleles[0] = b.Genes["GrowthRate"].Alleles[1];
        string first = binding.Encode(a), second = binding.Encode(b);
        int calls = 0;
        Pollination Roll()
        {
            calls++;
            return Pollination.Capture(service, binding, "人工授粉", a, "p1", b, "p2");
        }
        string raw = Pollination.Resolve(null, Roll);
        var restored = Pollination.Read(Pollination.Resolve(raw, Roll))!;
        Assert.Equal(1, calls);
        Assert.Equal(("p1", "p2"), (restored.First, restored.Second));
        Assert.Equal(BreedingResult.Viable, restored.Result);
        var reloaded = new GenomeBinding(Service());
        Assert.True(reloaded.TryDecodeViable(restored.Seed!, out var child));
        Assert.Equal(restored.Seed, reloaded.Encode(child));
        Assert.Equal(first, binding.Encode(a));
        Assert.Equal(second, binding.Encode(b));
        b.SchemaId = "unknown";
        Assert.Equal(BreedingResult.Incompatible, service.TryBreed(a, b, out _));
    }

    /// <summary>自然授粉默认包含中心与四个对角，每个可选位置等权。</summary>
    [Fact]
    public void PollinationUsesSquareAndSelf()
    {
        var rule = new PollinationRule();
        Assert.Equal(9, rule.Candidates().Distinct().Count());
        Assert.Contains((0, 0), rule.Candidates());
        Assert.Contains((-1, -1), rule.Candidates());
        Assert.Equal(8d / 9, rule.CrossProbability(8, false), 10);
        Assert.Equal(.5, rule.CrossProbability(1, false), 10);
        Assert.True(rule.CrossProbability(1, true) > .5);
        Assert.Equal(0, rule.CrossProbability(0, true));
        rule.Self = false;
        Assert.DoesNotContain((0, 0), rule.Candidates());
        Assert.Equal(1, rule.CrossProbability(2, false));
        rule.Cross = false;
        Assert.Empty(rule.Candidates());
    }

    /// <summary>旧版默认制种与授粉半径升级，保留逐作物覆盖和新版自定义。</summary>
    [Fact]
    public void NurseryMigration()
    {
        var cfg = new ModConfig { ReproductionVersion = 1, SeedMakerMode = "Self" };
        cfg.Pollination.Radius = 3;
        cfg.SeedMakerModes["745"] = "Self";
        Assert.True(cfg.ApplyTo(TestConfig.Load()));
        Assert.True(cfg.Clones("472"));
        Assert.False(cfg.Clones("745"));
        Assert.Equal(9, cfg.Pollination.Candidates().Count());
        cfg.Pollination.Radius = 3;
        cfg.ApplyTo(TestConfig.Load());
        Assert.Equal(3, cfg.Pollination.Radius);
        Assert.True(new ModConfig().Clones("745"));
    }

    /// <summary>已计入肥料和基因的首次生长再扣苗龄，传统职业额外一天。</summary>
    [Fact]
    public void SeedlingGrowth()
    {
        var cfg = new ModConfig();
        Assert.Equal(5, cfg.TransplantDays(6));
        Assert.Equal(4, cfg.TransplantDays(6, true));
        Assert.Equal(1, cfg.TransplantDays(2, true));
        cfg.SeedlingDays = 3;
        Assert.Equal(3, cfg.TransplantDays(6));
        Assert.Equal(1, cfg.TransplantDays(1));
    }

    private static GeneticsService Service(double segregation = 0, double failure = 0)
    {
        var config = TestConfig.Load();
        config.AbnormalSegregationChance = segregation;
        config.AbnormalSeedChance = failure;
        return new GeneticsService(config, new Random(142));
    }

    /// <summary>理想二倍体自交的单个位点与两个独立位点分布，验证亲本未被改写。</summary>
    [Fact]
    public void TwoIndependentDraws()
    {
        var svc = Service();
        var p = svc.CreateInitialGenome("745");
        p.Genes["Yield"].Alleles[0] = TestConfig.Load().Loci["Yield"].Alleles.Single(a => a.Id == "B");
        var binding = new GenomeBinding(svc);
        string before = binding.Encode(p);
        int[] copies = new int[3], classes = new int[4];
        for (int i = 0; i < 8000; i++)
        {
            Assert.Equal(BreedingResult.Viable, svc.TryBreed(p, p, out var seed));
            int a = seed!.Genes["GrowthRate"].Alleles.Count(c => c.Id == "A");
            int b = seed.Genes["Yield"].Alleles.Count(c => c.Id == "B");
            copies[a]++;
            classes[(a > 0 ? 0 : 2) + (b > 0 ? 0 : 1)]++;
        }
        Assert.Equal(before, binding.Encode(p));
        Assert.All(copies.Zip(new[] { 2000, 4000, 2000 }), x => Assert.InRange(Math.Abs(x.First - x.Second), 0, 200));
        Assert.All(classes.Zip(new[] { 4500, 1500, 1500, 500 }), x => Assert.InRange(Math.Abs(x.First - x.Second), 0, 200));
        Assert.All(typeof(GeneticsService).GetMethod("TryBreed")!.GetParameters().Take(2),
            arg => Assert.Equal(typeof(GenomeData), arg.ParameterType));
    }

    /// <summary>区分异源、不均衡组合、零倍配子和异常种子。</summary>
    [Fact]
    public void DifferentFailureOutcomes()
    {
        var svc = Service();
        var p = svc.CreateInitialGenome("745");
        Assert.Equal(BreedingResult.Incompatible, svc.TryBreed(p, svc.CreateInitialGenome("472"), out _));
        var q = p.Clone();
        q.Genes.Remove("Yield");
        Assert.Equal(BreedingResult.FertilizationFailed, svc.TryBreed(p, q, out var none));
        Assert.Null(none);
        Assert.Equal(BreedingResult.Nonviable, Service(0, 1).TryBreed(p, p, out var bad));
        Assert.True(bad!.IsAbnormalSeed);
        var abnormal = Service(1);
        Assert.Contains(BreedingResult.NoGamete, Enumerable.Range(0, 20).Select(i => abnormal.TryBreed(p, p, out _)));
    }

    /// <summary>三倍体自交允许两种正常减数结果，超出原始窗口仍保留异常子代。</summary>
    [Fact]
    public void OddParent()
    {
        var svc = Service();
        var p = svc.CreateInitialGenome("745");
        p.Ploidy = 3;
        foreach (var gene in p.Genes.Values) gene.Alleles.Add(gene.Alleles[0]);
        var seen = new HashSet<int>();
        for (int i = 0; i < 60; i++)
        {
            var result = svc.TryBreed(p, p, out var child);
            seen.Add(child!.Ploidy);
            Assert.Equal(child.Ploidy == 4 ? BreedingResult.Nonviable : BreedingResult.Viable, result);
        }
        Assert.True(seen.SetEquals(new[] { 2, 3, 4 }));
    }
}
