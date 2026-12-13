using StardewGenetics.Core;
using StardewGenetics.Core.Data;
using StardewGenetics.Game;
using StardewGenetics.Persistence;

namespace StardewGenetics.Tests;

/// <summary>验证繁殖方式隔离、同位点表达及跨位点互作。</summary>
public sealed class PropagationTests
{
    /// <summary>原有配子可读取，但修改来源策略后不能用于受精或工程。</summary>
    [Fact]
    public void AsexualExcludesSexualOperations()
    {
        var config = TestConfig.Load();
        var old = new GeneticsService(config, new Random(1));
        var parent = old.CreateInitialGenome("472");
        var sample = old.ExtractGamete(parent);
        config.AsexualSources.Add("472");
        var service = new GeneticsService(config);
        Assert.True(service.ValidateGameteStructure(sample));
        Assert.False(service.CanCombineGametes(sample, sample));
        Assert.False(new GeneEditingService(service).TryRemoveSourceRestriction(sample));
        Assert.Equal(BreedingResult.Incompatible, service.TryBreed(parent, parent, out var child));
        Assert.Null(child);
        Assert.Throws<InvalidOperationException>(() => service.ExtractGamete(parent));
        Assert.Throws<InvalidOperationException>(() => service.ExtractGametesSegregation(parent));
        Assert.Throws<ArgumentException>(() => old.PropagateAsexually(parent));
    }

    /// <summary>制种时按批抽取，亲本不变，单次最多变化一个副本。</summary>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    public void MushroomBatch(double chance, int changes)
    {
        var config = TestConfig.Load();
        config.CloneMutationChance = chance;
        var service = new GeneticsService(config, new Random(7));
        var binding = new GenomeBinding(service);
        foreach (string id in new[] { "404", "420", "422", "257", "281", "851" })
        {
            Assert.True(service.IsAsexualProduct(id));
            var batch = SeedProduction.FromHarvest(binding, id, null, id, source => source);
            Assert.NotNull(batch);
            Assert.True(binding.TryDecodeViable(batch!.Genome, out var parent));
            var before = parent.Clone();
            var copy = service.PropagateAsexually(parent);
            Assert.True(before.IsSameGenotype(parent));
            Assert.Equal(id, copy.SourceId);
            Assert.Equal(changes, parent.Genes.Sum(p => p.Value.Alleles.Zip(copy.Genes[p.Key].Alleles)
                .Count(pair => pair.First.Id != pair.Second.Id)));
        }
    }

    /// <summary>抗性独立累计，不随其它类型出现而削弱，播种与生长门槛分离。</summary>
    [Fact]
    public void IndependentResistance()
    {
        var config = TestConfig.Load();
        var service = new GeneticsService(config);
        var plant = service.CreateInitialGenome("CarrotSeeds");
        Assert.Equal((.6, 0d, .6), GeneticsService.EnvironmentOf(plant));
        Assert.True(service.ResistsSeason(plant, true, false));
        Assert.False(service.ResistsSeason(plant, true, true));
        Assert.False(service.ResistsSeason(plant, false, false));
        Assert.Equal(1, GeneticsService.DryDays(plant));
        Assert.Equal(2, GeneticsService.DryDays(service.CreateInitialGenome("802")));
        Assert.True(service.ResistsSeason(service.CreateInitialGenome("PowdermelonSeeds"), true, true));
        Assert.True(service.ResistsSeason(service.CreateInitialGenome("479"), false, true));
        Assert.Equal(0, GeneticsService.DryDays(service.CreateInitialGenome("472")));
        var triple = new GenomeData { Ploidy = 3 };
        foreach (var locus in new[] { "Cold", "Heat", "Drought" })
        {
            var copies = config.Loci[locus].Alleles;
            triple.SetGene(new Genotype { LocusId = locus, Alleles = new() { copies[0], copies[1], copies[1] } });
        }
        Assert.Equal((.6, .6, .6), GeneticsService.EnvironmentOf(triple));
        config.SurvivalThreshold = .6;
        Assert.False(new GeneticsService(config).ResistsSeason(plant, true, false));
    }

    /// <summary>红蓝按份数混合，不改变品质。抗旱只增强已有速生。</summary>
    [Fact]
    public void PigmentAndGrowth()
    {
        var service = new GeneticsService(TestConfig.Load());
        var flower = service.CreateInitialGenome("425");
        var traits = service.GetCropTraits(flower);
        Assert.Equal(.5, GeneticsService.BlueFraction(flower));
        flower.Genes["FlowerColor"].Alleles.Reverse();
        Assert.Equal(.5, GeneticsService.BlueFraction(flower));
        flower.RemoveGene("FlowerColor");
        Assert.Null(GeneticsService.BlueFraction(flower));
        Assert.Equal(traits, service.GetCropTraits(flower));
        Assert.Equal(0d, GeneticsService.BlueFraction(service.CreateInitialGenome("427")));
        Assert.Equal(1d, GeneticsService.BlueFraction(service.CreateInitialGenome("429")));
        var carrot = service.CreateInitialGenome("CarrotSeeds");
        Assert.True(service.HasGrowthSynergy(carrot));
        double enhanced = service.GetCropTraits(carrot).Growth;
        carrot.RemoveGene("Drought");
        Assert.False(service.HasGrowthSynergy(carrot));
        Assert.Equal(service.GetCropTraits(carrot).Growth * 1.1, enhanced, 8);
        Assert.Equal(0, service.GetCropTraits(service.CreateInitialGenome("802")).Growth);
    }
}
