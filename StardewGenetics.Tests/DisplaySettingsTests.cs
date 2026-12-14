using System.Text.Json;
using StardewGenetics.Core;
using StardewGenetics.Core.Data;
using StardewGenetics.Game;
using StardewGenetics.Persistence;

namespace StardewGenetics.Tests;

/// <summary>验证玩家配置、悬浮信息和图鉴的只读计算。</summary>
public sealed class DisplaySettingsTests
{
    /// <summary>升级原配置时继承原有数值，玩家显式设置的零值也应保留。</summary>
    [Fact]
    public void SettingsRoundTripAndPreserveFingerprint()
    {
        var config = TestConfig.Load();
        var before = new GeneticsService(config);
        string original = new GenomeBinding(before).Initial("745");
        var options = JsonSerializer.Deserialize<ModConfig>("{\"AllowStabilityMutation\":true}")!;
        Assert.True(options.ApplyTo(config));
        Assert.Equal(config.AbnormalSeedChance, options.AbnormalSeedChance);
        Assert.True(options.AllowStabilityMutation);
        Assert.Equal("F7", options.ResearchCenterKey);
        options.ResearchCenterKey = "F10";
        Assert.True(options.ShowPhenotype && options.ShowGenotype);
        Assert.False(options.EnableGeneEngineering);
        options.EnableGeneEngineering = true;
        options.ShowGenotype = options.ShowPhenotype = false;
        options.BaseMutationChance = options.AbnormalSeedChance = options.AbnormalSegregationChance = 0;
        options.MutationChances["Yield"] = 0;
        options.MutationWeights["GrowthRate"]["A→a"] = 8;
        options.TraitEffects["GrowthRate"] = new TraitEffect(0.1, 0.8);
        var restored = JsonSerializer.Deserialize<ModConfig>(JsonSerializer.Serialize(options))!;
        var fresh = TestConfig.Load();
        Assert.False(restored.ApplyTo(fresh));
        Assert.Equal("F10", restored.ResearchCenterKey);
        Assert.Equal(0, fresh.AbnormalSeedChance);
        Assert.Equal(0, fresh.AbnormalSegregationChance);
        Assert.Equal(0, fresh.Loci["Yield"].MutationChance);
        Assert.Equal(8, fresh.Loci["GrowthRate"].Mutations.Single(r => r.From == "A").Chance);
        Assert.Equal(2, fresh.Loci["GrowthRate"].Mutations.Single(r => r.From == "a").Chance);
        var next = new GeneticsService(fresh, allowStabilityMutation: restored.AllowStabilityMutation);
        Assert.Equal(before.SchemaId, next.SchemaId);
        Assert.True(new GenomeBinding(next).TryDecode(original, out var seed));
        Assert.Equal(0.11, next.GetCropTraits(seed).Growth, 8);
        Assert.Equal(0, next.GetMaturityMutationChance(seed));
        Assert.Empty(new GeneticDisplay(next, restored).Describe(seed, true));
    }

    /// <summary>非法概率不能绕过核心校验。</summary>
    [Fact]
    public void RejectsBadProbability()
    {
        var config = TestConfig.Load();
        new ModConfig { AbnormalSeedChance = 1.01 }.ApplyTo(config);
        Assert.Throws<ArgumentException>(() => new GeneticsService(config));
    }

    /// <summary>两类信息独立控制，不会改变基因组或触发抽取。</summary>
    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public void IndependentVisibility(bool phenotype, bool genotype)
    {
        var svc = new GeneticsService(TestConfig.Load(), new NoRoll());
        var ui = new GeneticDisplay(svc, new ModConfig { ShowPhenotype = phenotype, ShowGenotype = genotype });
        var seed = svc.CreateInitialGenome("745");
        var stored = new GenomeBinding(svc);
        string old = stored.Encode(seed);
        string text = ui.Describe(seed, true);
        Assert.Equal(phenotype, text.Contains("首次生长缩短 22%"));
        Assert.Equal(phenotype, text.Contains("再生缩短"));
        Assert.Equal(phenotype, text.Contains("遗传稳定性"));
        Assert.Equal(genotype, text.Contains("Aa bb rr Ss"));
        Assert.Equal(!phenotype && !genotype, text.Length == 0);
        Assert.DoesNotContain("再生缩短", ui.Describe(seed, false));
        Assert.Equal(old, stored.Encode(seed));
        seed.IsAbnormalSeed = true;
        Assert.DoesNotContain("首次生长", ui.Describe(seed, true));
        Assert.Equal(phenotype, ui.Describe(seed, true).Contains("无法萌发"));
        var gamete = new GameteData { Ploidy = 1 };
        gamete.Genes["Yield"] = new() { seed.Genes["Yield"].Alleles[0] };
        Assert.Equal(genotype, ui.Describe(gamete).Contains("基因型"));
        Assert.DoesNotContain("产量", ui.Describe(gamete));
    }

    /// <summary>图鉴与提示使用玩家当前的性状数值，且不更改模板。</summary>
    [Fact]
    public void GuideMatchesCurrentEffects()
    {
        var config = TestConfig.Load();
        config.BaseMutationChance = 0.3;
        config.Loci["GrowthRate"].Effect = new TraitEffect(0.1, 0.8);
        var svc = new GeneticsService(config, new NoRoll());
        var ui = new GeneticDisplay(svc, new ModConfig());
        var pages = ui.Guide(config).ToList();
        Assert.Equal(13, pages.Count);
        Assert.Contains("自然繁殖",pages[12]);
        Assert.Contains("60%",pages[8]);
        Assert.Contains("75%",pages[9]);
        Assert.Contains("连续缺水",pages[10]);
        Assert.Contains("耐寒", pages[8]);
        Assert.Contains("耐暑", pages[9]);
        Assert.Contains("抗旱", pages[10]);
        Assert.Contains("花色", pages[11]);
        Assert.DoesNotContain("（FlowerColor）", pages[11]);
        Assert.Contains("品质保底", pages[4]);
        Assert.DoesNotContain("（Quality）", pages[4]);
        Assert.Contains("售价", pages[5]);
        Assert.DoesNotContain("（Value）", pages[5]);
        Assert.Contains("体力恢复", pages[6]);
        Assert.DoesNotContain("（Nutrition）", pages[6]);
        Assert.Contains("生命恢复", pages[7]);
        Assert.DoesNotContain("（Healing）", pages[7]);
        Assert.Contains("首次生长", pages[0]);
        Assert.DoesNotContain("（GrowthRate）", pages[0]);
        Assert.Contains("A · 快速生长", pages[0]);
        Assert.Contains("a · 普通生长", pages[0]);
        Assert.Contains("再生", pages[1]);
        Assert.DoesNotContain("（RegrowthRate）", pages[1]);
        Assert.Contains("额外产量", pages[2]);
        Assert.DoesNotContain("（Yield）", pages[2]);
        Assert.Contains("遗传稳定性", pages[3]);
        Assert.DoesNotContain("（Stability）", pages[3]);
        Assert.Contains("Aa    缩短 11%", pages[0]);
        Assert.Contains("Bb    1 件，另有 10% 多 1 件", pages[2]);
        Assert.Contains("Ss    85%", pages[3]);
        Assert.Contains("ss    70%", pages[3]);
        Assert.Contains("首次生长缩短 11%", ui.Describe(svc.CreateInitialGenome("745"), true));
    }

    private sealed class NoRoll : Random
    {
        public override double NextDouble() => throw new InvalidOperationException();
    }
}
