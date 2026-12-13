using System.Text.Json;
using StardewGenetics.Core;
using StardewGenetics.Core.Data;
using StardewGenetics.Persistence;

namespace StardewGenetics.Tests;

public sealed class GenomeBindingTests
{
    [Theory]
    [InlineData("472", "aa")]
    [InlineData("745", "Aa")]
    [InlineData("Example.CustomSeed", "aa")]
    public void Seed_RestoresUsingTemplateAndRetainsSource(string id, string copies)
    {
        var service = new GeneticsService(TestConfig.Load());
        var binding = new GenomeBinding(service);
        var text = binding.Initial(id);
        Assert.DoesNotContain("Dominance", text);
        var reloaded = new GenomeBinding(new GeneticsService(TestConfig.Load()));
        Assert.True(reloaded.TryDecode(text, out var genome));
        Assert.Equal(id, genome.SourceId);
        Assert.Equal(copies, string.Concat(genome.Genes["GrowthRate"].Alleles.Select(a => a.Id)));
        Assert.True(reloaded.CanPlant(id, text));
        Assert.False(reloaded.CanPlant("other", text));
        Assert.True(service.CreateInitialGenome(id).IsSameGenotype(genome));
    }

    [Fact]
    public void Stack_IgnoresOrderButProtectsSourceStatusAndCopyCounts()
    {
        var genetics = new GeneticsService(TestConfig.Load());
        var binding = new GenomeBinding(genetics);
        var seed = genetics.CreateInitialGenome("745");
        var text = binding.Encode(seed);
        var copies = seed.Genes["GrowthRate"].Alleles;
        copies.Reverse();
        Assert.Equal(text, binding.Encode(seed));
        Assert.True(binding.CanStack(text, text.Replace("[\"A\",\"a\"]", "[\"a\",\"A\"]")));
        Assert.False(binding.CanStack(text, null));
        Assert.False(binding.CanStack(text, binding.Initial("another")));
        seed.IsAbnormalSeed = true;
        Assert.False(binding.CanPlant("745", binding.Encode(seed)));
        Assert.False(binding.CanStack(text, binding.Encode(seed)));
        seed.IsAbnormalSeed = false;
        copies[0] = copies[1];
        Assert.False(binding.CanStack(text, binding.Encode(seed)));
    }

    [Fact]
    public void CorruptionIsRejectedButChangedDirectionsRemainReadable()
    {
        var config = TestConfig.Load();
        var binding = new GenomeBinding(new GeneticsService(config));
        var text = binding.Initial("745");
        foreach (var invalid in new[] { "", "null", "{", "{}", text.Replace("\"Version\":2", "\"Version\":3"),
            text.Replace("\"Ploidy\":2", "\"Ploidy\":3"), text.Replace("\"GrowthRate\"", "\"BadLocus\""),
            text.Replace("\"A\"", "\"bad\"") })
        {
            Assert.False(binding.TryDecode(invalid, out _));
            Assert.Null(binding.PrepareHarvest("745", invalid, null));
            Assert.Null(binding.PrepareHarvest("745", text, invalid));
        }
        config.BaseMutationChance = 0.9;
        var changed = new GenomeBinding(new GeneticsService(config));
        Assert.True(changed.CanPlant("745", text));
        config.Loci["Yield"].Mutations.RemoveAt(0);
        Assert.True(new GenomeBinding(new GeneticsService(config)).CanPlant("745", text));
    }

    [Fact]
    public void BalanceChanges_PreservePendingAndAbnormalButUseNewRatesNextRound()
    {
        var config = TestConfig.Load();
        config.BaseMutationChance = 1;
        config.Crops["745"].Genes["Stability"] = new() { "s", "s" };
        config.Loci["GrowthRate"].MutationChance = 1;
        var service = new GeneticsService(config);
        var before = new GenomeBinding(service);
        var mother = before.Initial("745");
        var pending = before.PrepareHarvest("745", mother, null);
        Assert.NotNull(pending);
        Assert.NotEqual(mother, pending);
        var abnormal = service.CreateInitialGenome("745");
        abnormal.IsAbnormalSeed = true;
        var seed = before.Encode(abnormal);

        config.BaseMutationChance = 0;
        config.AbnormalSeedChance = 0;
        config.AbnormalSegregationChance = 0;
        var growth = config.Loci["GrowthRate"];
        growth.MutationChance = 0.4;
        growth.Mutations[0] = growth.Mutations[0] with { Chance = 7 };
        growth.Effect = new TraitEffect(0.1, 0.5);
        var next = new GeneticsService(config, allowStabilityMutation: true);
        Assert.Equal(service.SchemaId, next.SchemaId);
        var after = new GenomeBinding(next);
        Assert.True(after.CanPlant("745", mother));
        Assert.True(after.TryDecode(seed, out var restored));
        Assert.True(restored.IsAbnormalSeed);
        Assert.False(after.CanPlant("745", seed));
        Assert.Equal(pending, after.PrepareHarvest("745", mother, pending));
        Assert.Equal(mother, after.PrepareHarvest("745", mother, null));
    }

    [Theory]
    [InlineData("B720A35620ACE7EA5711959C2721DDD1E68EA7F4062F2C48BB7AA15DDCA0BD05", false)]
    [InlineData("69E550EC2A7D801537E7A7062E894C6ACEDE5AD6FE51992BD765B2A44CBDCB73", true)]
    public void Version1_OnlyKnownHistoryAddsNeutralRegrowth(string fingerprint, bool hasRegrowth)
    {
        var old = new { Version = 1, SchemaId = fingerprint, SourceId = "745", Ploidy = 2,
            IsAbnormalSeed = false, Genes = new Dictionary<string, string[]> {
                ["GrowthRate"] = new[] { "a", "a" }, ["Yield"] = new[] { "B", "b" },
                ["Stability"] = new[] { "S", "s" } } };
        if (hasRegrowth)
            old.Genes["RegrowthRate"] = new[] { "R", "r" };
        string text = JsonSerializer.Serialize(old);
        var config = TestConfig.Load();
        config.BaseMutationChance = 0.91;
        var binding = new GenomeBinding(new GeneticsService(config));
        Assert.True(binding.TryDecode(text, out var genome));
        Assert.Equal(hasRegrowth ? "Rr" : "rr", string.Concat(genome.Genes["RegrowthRate"].Alleles.Select(a => a.Id)));
        Assert.All(genome.Genes["GrowthRate"].Alleles, a => Assert.Equal("a", a.Id));
        var upgraded = binding.Upgrade(text);
        Assert.Equal(binding.Encode(genome), upgraded);
        Assert.Same(upgraded, binding.Upgrade(upgraded));
        var unknown = text.Replace(fingerprint, new string('0', 64));
        Assert.True(binding.TryDecode(unknown, out var custom));
        Assert.Equal(hasRegrowth, custom.Genes.ContainsKey("RegrowthRate"));
        Assert.Equal(binding.Encode(custom), binding.Upgrade(unknown));
        Assert.Contains("\"Version\":2", upgraded);
        Assert.True(binding.CanStack(text, upgraded));
        config.Loci["Yield"].Mutations.RemoveAt(0);
        Assert.True(new GenomeBinding(new GeneticsService(config)).TryDecode(text, out var after));
        Assert.Equal(hasRegrowth ? "Rr" : "rr", string.Concat(after.Genes["RegrowthRate"].Alleles.Select(a => a.Id)));
    }

    [Fact]
    public void MatureCrop_ReloadAndRetryDoNotRerollOrChangeMother()
    {
        var config = TestConfig.Load();
        config.BaseMutationChance = 1;
        config.Crops["745"].Genes["Stability"] = new() { "s", "s" };
        config.Loci["GrowthRate"].MutationChance = 1;
        var random = new CountingRandom();
        var binding = new GenomeBinding(new GeneticsService(config, random));
        string mother = binding.Initial("745");
        string? first = binding.PrepareHarvest("745", mother, null);
        Assert.NotNull(first);
        Assert.NotEqual(mother, first);
        int rolls = random.Rolls;
        Assert.True(rolls > 0);
        var reloaded = new GenomeBinding(new GeneticsService(config, random));
        Assert.Equal(first, reloaded.PrepareHarvest("745", mother, first));
        Assert.Equal(rolls, random.Rolls);
        Assert.NotNull(reloaded.PrepareHarvest("745", mother, null));
        Assert.True(random.Rolls > rolls);
        Assert.Equal(mother, binding.Initial("745"));
    }

    private sealed class CountingRandom : Random
    {
        public int Rolls { get; private set; }

        public override double NextDouble()
        {
            Rolls++;
            return 0.5;
        }
    }
}
