using System.Text.Json;
using StardewGenetics.Core;
using StardewGenetics.Game;

namespace StardewGenetics.Tests;

/// <summary>验证科研成长与职业权限。</summary>
public sealed class ResearchTests
{
    /// <summary>按副本占比计算整体概率，99% 恰好达标。</summary>
    [Theory]
    [InlineData("ss", .24, .24, false)]
    [InlineData("Ss", .02, .01, true)]
    [InlineData("Ss", .021, .0105, false)]
    [InlineData("Sss", .24, .16, false)]
    [InlineData("SSs", .24, .08, false)]
    [InlineData("SSS", .24, 0, true)]
    public void Stability(string copies, double rate, double expected, bool stable)
    {
        var config = TestConfig.Load();
        var crop = config.Crops["745"];
        crop.Ploidy = copies.Length;
        foreach (var gene in crop.Genes.Values)
            while (gene.Count < crop.Ploidy) gene.Add(gene[0]);
        crop.Genes["Stability"] = copies.Select(c => c.ToString()).ToList();
        config.BaseMutationChance = rate;
        var service = new GeneticsService(config);
        var plant = service.CreateInitialGenome("745");
        Assert.Equal(expected, service.GetMaturityMutationChance(plant), 10);
        Assert.Equal(stable, service.IsStableVariety(plant));
    }

    /// <summary>重复鉴定、读档和副本重排不增加经验。</summary>
    [Fact]
    public void DiscoverySurvivesReload()
    {
        var service = new GeneticsService(TestConfig.Load());
        var plant = service.CreateInitialGenome("745");
        var state = new ResearchProgress();
        state.Observe(service, plant);
        int xp = state.Experience;
        Assert.True(xp >= 100);
        state = JsonSerializer.Deserialize<ResearchProgress>(JsonSerializer.Serialize(state))!;
        plant.Genes["GrowthRate"].Alleles.Reverse();
        state.Observe(service, plant);
        Assert.Equal(xp, state.Experience);
    }

    /// <summary>实际模板允许突破，保留经验，普通委托可跳过。</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CareerGates(bool breeding)
    {
        var cfg = TestConfig.Load();
        var service = new GeneticsService(cfg);
        var state = new ResearchProgress();
        Assert.False(state.Choose(true));
        Assert.False(state.Allows(EngineeringAction.Purify));
        foreach (string id in cfg.Crops.Keys) state.Observe(service, service.CreateInitialGenome(id));
        Assert.Equal(4, state.Level);
        state.Steps.UnionWith(new[] { "Extract", "Split", "Combine", "Rename", "Register" });
        Assert.True(state.Choose(breeding));
        Assert.Equal(9, state.Level);
        foreach (var op in Enum.GetValues<EngineeringAction>())
        {
            Assert.True(state.Allows(op));
            state.Steps.Add(op.ToString());
        }
        state = JsonSerializer.Deserialize<ResearchProgress>(JsonSerializer.Serialize(state))!;
        Assert.True(state.Allows(EngineeringAction.Purify));
        Assert.Equal(!breeding, state.Allows(EngineeringAction.Cut));
        Assert.Equal(10, state.Level);
        Assert.True(state.Choose(true));
        Assert.False(state.Choose(false));
        Assert.InRange(state.Experience, 15000, 18750);
    }

    /// <summary>计分上限为满级门槛的百分之一百二十五。</summary>
    [Fact]
    public void ExperiencePoolIsCapped()
    {
        var data = new ResearchProgress();
        for (int i = 0; i < 100; i++)
        {
            string id = i.ToString();
            data.Crops.Add(id);
            data.Alleles.Add(id);
            data.Traits.Add(id);
            data.Types[id] = new() { id };
        }
        data.Steps.UnionWith(new[] { "Stable", "Extract", "Split", "Combine", "Rename", "Register" });
        foreach (var op in Enum.GetValues<EngineeringAction>()) data.Steps.Add(op.ToString());
        Assert.Equal(18750, data.Experience);
        data.Crops.Clear();
        data.Crops.UnionWith(Enumerable.Range(1, 20).Select(n => n.ToString()));
        Assert.Equal(15100, data.Experience);
        Assert.True(data.Choose(false));
        Assert.Equal(10, data.Level);
    }

    /// <summary>免耗材复制仍须空格，诱导可复用原位，其他操作不能豁免。</summary>
    [Fact]
    public void SpecializationPlansPreserveRequiredSlots()
    {
        int[] slots = { 0 };
        Assert.False(EngineeringPlan.TryPlan(EngineeringAction.Copy, slots, new[] { 1 }, out _, true));
        Assert.True(EngineeringPlan.TryPlan(EngineeringAction.Copy, slots, new[] { 1, 0 }, out var copy, true));
        Assert.Empty(copy.Costs);
        Assert.Equal(1, Assert.Single(copy.Outputs));
        Assert.True(EngineeringPlan.TryPlan(EngineeringAction.Induce, slots, new[] { 1 }, out var induce, true));
        Assert.Equal(1, induce.Costs[0]);
        Assert.Equal(0, Assert.Single(induce.Outputs));
        Assert.False(EngineeringPlan.TryPlan(EngineeringAction.Delete, slots, new[] { 1 }, out _, true));
    }

    /// <summary>突破前不需要完整分离，五级配方独立于职业，传统路线达到门槛后才可分离。</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void UnlocksFollowCareer(bool breeding)
    {
        var state = new ResearchProgress();
        Assert.False(state.EngineeringRecipesUnlocked);
        Assert.False(state.CanSplitParent);
        state.Crops.UnionWith(Enumerable.Range(1, 10).Select(i => i.ToString()));
        Assert.Equal(4, state.Level);
        Assert.False(state.EngineeringRecipesUnlocked);
        state.Steps.UnionWith(new[] { "Extract", "Combine", "Rename", "Register" });
        Assert.Equal(5, state.Level);
        Assert.True(state.EngineeringRecipesUnlocked);
        Assert.False(state.CanSplitParent);
        Assert.True(state.Choose(breeding));
        state.Crops.UnionWith(Enumerable.Range(11, 9).Select(i => i.ToString()));
        Assert.Equal(6, state.Level);
        Assert.False(state.CanSplitParent);
        state.Crops.Add("20");
        Assert.Equal(7, state.Level);
        Assert.Equal(breeding, state.CanSplitParent);
        state.Steps.Add("Split");
        state = JsonSerializer.Deserialize<ResearchProgress>(JsonSerializer.Serialize(state))!;
        Assert.True(state.EngineeringRecipesUnlocked);
        Assert.Equal(breeding, state.CanSplitParent);
        Assert.True(state.Allows(EngineeringAction.Separate));
    }
}
