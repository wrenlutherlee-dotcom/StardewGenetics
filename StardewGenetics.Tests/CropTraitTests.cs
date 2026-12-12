using System.Text.Json;
using StardewGenetics.Core;
using StardewGenetics.Core.Data;
using StardewGenetics.Persistence;

namespace StardewGenetics.Tests;

public sealed class CropTraitTests
{
    private static GeneticsConfig Load() => JsonSerializer.Deserialize<GeneticsConfig>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "genetics.json")),
        new JsonSerializerOptions { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip })!;

    [Theory]
    [InlineData(10, 0.2, 0.1, 7)]
    [InlineData(100, 0.2, 0.1, 72)]
    [InlineData(8, 0.22, 0, 6)]
    [InlineData(4, 0.22, 0, 3)]
    [InlineData(4, 0, 0, 4)]
    [InlineData(10, 0.8, 0.5, 2)]
    [InlineData(1, 0.8, 0.5, 1)]
    [InlineData(11, 0.8, 0.5, 3)]
    public void Duration_MultipliesRemainingTimeAndRespectsCaps(int days, double genes, double vanilla, int expected)
    {
        Assert.Equal(expected, CropTraits.CalculateDays(days, genes, vanilla));
    }

    [Fact]
    public void Phases_RepeatedApplicationDoesNotCompound()
    {
        var phases = new[] { 1, 2, 2, 2, 1 };
        CropTraits.ShortenPhases(phases, 6);
        Assert.Equal(6, phases.Sum());
        var saved = phases.ToArray();
        CropTraits.ShortenPhases(phases, 6);
        Assert.Equal(saved, phases);
        CropTraits.ShortenPhases(phases, 1);
        Assert.Equal(new[] { 1, 0, 0, 0, 0 }, phases);
    }

    [Fact]
    public void FirstGrowthAndRegrowth_AreIndependent()
    {
        var config = Load();
        config.Crops["745"].Genes["RegrowthRate"] = new() { "R", "r" };
        config.Global.Genes["GrowthRate"] = new() { "A", "a" };
        var service = new GeneticsService(config);
        var berry = service.CreateInitialGenome("745");
        Assert.Equal(0.22, service.GetCropTraits(berry).Regrowth, 8);
        berry.RemoveGene("GrowthRate");
        Assert.Equal(0, service.GetCropTraits(berry).Growth);
        Assert.Equal(0.22, service.GetCropTraits(berry).Regrowth, 8);
        var other = service.CreateInitialGenome("other");
        Assert.Equal(0.22, service.GetCropTraits(other).Growth, 8);
        Assert.Equal(0, service.GetCropTraits(other).Regrowth);
    }

    [Theory]
    [InlineData(0.09, 2)]
    [InlineData(0.10, 1)]
    [InlineData(0.11, 1)]
    public void Yield_FractionRollsOnce(double roll, int expected)
    {
        var rng = new FixedRandom(roll);
        var config = Load();
        config.Crops["472"].Genes["Yield"] = new() { "B", "b" };
        var service = new GeneticsService(config, rng);
        var seed = service.CreateInitialGenome("472");
        Assert.Equal(1.1, service.GetCropTraits(seed).ExtraYield, 8);
        Assert.Equal(expected, service.RollExtraYield(seed));
        Assert.Equal(1, rng.Calls);
        seed.RemoveGene("Yield");
        Assert.Equal(0, service.RollExtraYield(seed));
        Assert.Equal(1, rng.Calls);
    }

    [Fact]
    public void InvalidEffectsAreRejectedAndValidEffectsCapped()
    {
        var config = Load();
        config.Loci["Yield"].Effect = new TraitEffect(-1, 10);
        Assert.Throws<ArgumentException>(() => new GeneticsService(config));
        config.Crops["745"].Genes["Yield"] = new() { "B", "B" };
        config.Loci["Yield"].Effect = new TraitEffect(100, 10);
        config.Loci["GrowthRate"].Effect = new TraitEffect(1, 1);
        var service = new GeneticsService(config);
        var berry = service.CreateInitialGenome("745");
        Assert.Equal(0.8, service.GetCropTraits(berry).Growth);
        Assert.Equal(10, service.RollExtraYield(berry));
    }

    [Fact]
    public void LegacyGenome_OnlyAddsNeutralRegrowthIfOtherRulesMatch()
    {
        var old = Load();
        old.Loci.Remove("RegrowthRate");
        old.Global.Genes.Remove("RegrowthRate");
        foreach (var template in old.Crops.Values)
            template.Genes.Remove("RegrowthRate");
        var prior = new GeneticsService(old);
        var berry = prior.CreateInitialGenome("745");
        berry.IsAbnormalSeed = true;
        var stored = new GenomeBinding(prior).Encode(berry);
        var current = new GeneticsService(Load());
        var binding = new GenomeBinding(current);
        Assert.True(binding.TryDecode(stored, out var restored));
        Assert.Equal(current.SchemaId, restored.SchemaId);
        Assert.True(restored.IsAbnormalSeed);
        Assert.Equal(new[] { "r", "r" }, restored.Genes["RegrowthRate"].Alleles.Select(a => a.Id));
        Assert.False(binding.CanPlant("745", stored));
        old.BaseMutationChance = 0.73;
        Assert.True(binding.TryDecode(new GenomeBinding(new GeneticsService(old)).Initial("745"), out _));
        old.Loci["GrowthRate"].Mutations.RemoveAt(0);
        Assert.False(binding.TryDecode(new GenomeBinding(new GeneticsService(old)).Initial("745"), out _));
    }

    private sealed class FixedRandom : Random
    {
        private readonly double value;
        public int Calls { get; private set; }
        public FixedRandom(double value) => this.value = value;
        public override double NextDouble()
        {
            Calls++;
            return value;
        }
    }
}
