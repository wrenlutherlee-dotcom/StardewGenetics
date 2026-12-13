using StardewGenetics.Core;
using StardewGenetics.Core.Data;
using StardewGenetics.Game;
using StardewGenetics.Persistence;

namespace StardewGenetics.Tests;

/// <summary>校验连锁、交换、整条编辑和染色体数量边界。</summary>
public sealed class ChromosomeTests
{
    private static GeneticsConfig Rules()
    {
        var config = TestConfig.Load();
        config.AbnormalSeedChance = config.AbnormalSegregationChance = 0;
        config.Crops["472"].Genes = new()
        {
            ["GrowthRate"] = new() { "A", "a" }, ["Drought"] = new() { "D", "d" },
            ["Yield"] = new() { "B", "b" }
        };
        config.Crops["745"].Genes = config.Crops["472"].Genes;
        return config;
    }

    /// <summary>同号连锁按配置重组，异号位点仍独立。</summary>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(.1, .2)]
    [InlineData(.5, .5)]
    public void Linkage(double rate, double expected)
    {
        var config = Rules();
        config.RecombinationPer100 = rate;
        var service = new GeneticsService(config, new Random(811));
        var parent = service.CreateInitialGenome("472");
        int recombined = 0, independent = 0;
        for (int i = 0; i < 10000; i++)
        {
            var g = service.ExtractGamete(parent);
            bool a = g.Genes["GrowthRate"][0].Id == "A";
            if (a != (g.Genes["Drought"][0].Id == "D")) recombined++;
            if (a != (g.Genes["Yield"][0].Id == "B")) independent++;
        }
        Assert.InRange(recombined / 10000d, expected - .02, expected + .02);
        if (rate == 0) Assert.Equal(0, recombined);
        Assert.InRange(independent, 4800, 5200);
        var pair = service.ExtractGametesSegregation(parent);
        Assert.True(service.TryCombineGametes(pair[0],pair[1],out var child));
        Assert.True(parent.IsSameGenotype(child));
    }

    /// <summary>整体交换不改变身份，局部反转改变连锁相位。</summary>
    [Fact]
    public void PhaseStacking()
    {
        var cfg = Rules();
        cfg.RequireSameCopy = true;
        var service = new GeneticsService(cfg);
        var binding = new GenomeBinding(service);
        var coupled = service.CreateInitialGenome("472");
        var other = coupled.Clone();
        other.Genes["Drought"].Alleles.Reverse();
        Assert.False(binding.CanStack(binding.Encode(coupled), binding.Encode(other)));
        Assert.True(service.HasGrowthSynergy(coupled));
        Assert.False(service.HasGrowthSynergy(other));
        Assert.True(binding.TryDecode(binding.Encode(other),out var restored));
        Assert.True(restored.IsSameGenotype(other));
        other.Genes["GrowthRate"].Alleles.Reverse();
        Assert.True(binding.CanStack(binding.Encode(coupled),binding.Encode(other)));
    }

    /// <summary>来源解除后允许形成合子，按目标缺失或多出条数决定能否种植。</summary>
    [Theory]
    [InlineData(false, 0, false)]
    [InlineData(true, 0, false)]
    [InlineData(true, 1, false)]
    [InlineData(true, 2, true)]
    public void MissingLimit(bool ignore, int limit, bool viable)
    {
        var cfg = Rules();
        cfg.IgnoreCoordinates = ignore;
        cfg.MaxMissingChromosomes = limit;
        var service = new GeneticsService(cfg);
        var a = service.ExtractGamete(service.CreateInitialGenome("472"));
        var b = service.ExtractGamete(service.CreateInitialGenome("745"));
        Assert.False(service.CanCombineGametes(a,b));
        var editor = new GeneEditingService(service);
        Assert.True(editor.TryRemoveSourceRestriction(a));
        Assert.Equal(("745",2L,0L),Assert.Single(service.PreviewChromosomes(a,b)));
        Assert.True(service.TryCombineGametes(a,b,out var child));
        Assert.Equal((2L,0L),service.ChromosomeDifference(child));
        var storage = new GenomeBinding(service);
        Assert.Equal(viable,storage.CanPlant("745",storage.Encode(child)));
        a = service.ExtractGamete(service.CreateInitialGenome("472"));
        Assert.True(editor.TryRemoveSourceRestriction(b));
        Assert.True(service.TryCombineGametes(a,b,out var extra));
        Assert.Equal((0L,2L),service.ChromosomeDifference(extra));
        Assert.False(service.CanSeedGerminate(extra));
    }

    /// <summary>坐标开关单独处理匹配，不解除来源和位点身份限制。</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CoordinateSwitch(bool ignore)
    {
        var cfg = Rules();
        cfg.IgnoreCoordinates = ignore;
        cfg.Crops["745"].Positions["Drought"] = new(1,455);
        var service = new GeneticsService(cfg);
        var a = service.ExtractGamete(service.CreateInitialGenome("472"));
        var b = service.ExtractGamete(service.CreateInitialGenome("745"));
        Assert.False(service.CanCombineGametes(a,b));
        Assert.True(new GeneEditingService(service).TryRemoveSourceRestriction(a));
        Assert.Equal(ignore,service.CanCombineGametes(a,b));
        cfg.Crops["745"].Positions["Drought"] = new(1,100);
        Assert.Throws<ArgumentException>(() => new GeneticsService(cfg));
    }

    /// <summary>基础剪切保留整条副本，高级剪切可只取其中一个基因。</summary>
    [Fact]
    public void Tiers()
    {
        var service = new GeneticsService(Rules());
        var editor = new GeneEditingService(service);
        var g = service.ExtractGamete(service.CreateInitialGenome("472"));
        var selection = new[] { new ChromosomeCopy(1,0) };
        Assert.True(editor.TryEngineerChromosomes(EngineeringAction.Cut,g,selection,null,out var cut));
        Assert.True(editor.TryEngineerChromosomes(EngineeringAction.Delete,g,selection,null,out var rest));
        Assert.Equal(2,cut[0].Genes.Count);
        Assert.Equal(0,cut[0].Chromosomes[2]);
        Assert.Contains("Drought",cut[0].Genes.Keys);
        Assert.True(editor.TryEngineerChromosomes(EngineeringAction.Insert,rest[0],Array.Empty<ChromosomeCopy>(),cut[0],out var joined));
        Assert.Equal(3,joined[0].Genes.Count);
        Assert.Empty(joined[0].Chromosomes);
        Assert.False(editor.TryEngineerChromosomes(EngineeringAction.Induce,g,selection,null,out _));
        Assert.True(editor.TryEngineer(EngineeringAction.Cut,g,new[] { new GeneCopy("GrowthRate",0) },null,out var fragment));
        Assert.Single(fragment[0].Genes);
        var storage = new GameteBinding(service);
        Assert.True(storage.TryDecode(storage.Encode(cut[0]),out var copy));
        Assert.Equal(0,copy.Chromosomes[2]);
        Assert.True(editor.TryEngineerChromosomes(EngineeringAction.Separate,g,Array.Empty<ChromosomeCopy>(),null,out var split));
        Assert.Single(split.Where(p => p.Genes.ContainsKey("GrowthRate")));
        Assert.All(split, p => Assert.Equal(p.Genes.ContainsKey("GrowthRate"),p.Genes.ContainsKey("Drought")));
        Assert.Single(split.Where(p => p.Genes.ContainsKey("Yield")));
    }

    /// <summary>历史环境与花色编码只迁移一次。</summary>
    [Fact]
    public void LegacyMigration()
    {
        var s = new GeneticsService(Rules());
        var binding = new GenomeBinding(s);
        var old = System.Text.Json.JsonSerializer.Serialize(new { Version = 2, SchemaId = "old", SourceId = "425",
            Ploidy = 2, Genes = new { Environment = new[] { "T","C" }, FlowerColor = new[] { "b","a" } } });
        var current = binding.Upgrade(old);
        Assert.NotEqual(old,current);
        Assert.Equal(current,binding.Upgrade(current));
        Assert.True(binding.TryDecodeViable(current,out var child));
        Assert.Equal((.6,.6,0d),GeneticsService.EnvironmentOf(child));
        Assert.Equal(.5,GeneticsService.BlueFraction(child));
        var config = Rules();
        var settings = new ModConfig { IgnoreCoordinates = true, MaxMissingChromosomes = 1 };
        settings.InitialCrops["425"] = new GenomeDefinition { Ploidy = 2,
            Genes = new() { ["Environment"] = new() { "T","C" }, ["FlowerColor"] = new() { "b","a" } } };
        Assert.True(settings.ApplyTo(config));
        Assert.True(config.IgnoreCoordinates);
        Assert.Equal(1,config.MaxMissingChromosomes);
        var template = new GeneticsService(config).CreateInitialGenome("425");
        Assert.Equal("F-",template.Genes["FlowerColor"].Alleles[0].Id);
        Assert.Equal((.6,.6,0d),GeneticsService.EnvironmentOf(template));
    }

    /// <summary>同位点、同号、同副本及异号条件独立匹配。</summary>
    [Fact]
    public void InteractionScopes()
    {
        var cfg = Rules();
        InteractionRule Make(string scope,string second,string allele) => new()
        {
            Scope = scope, First = "GrowthRate", FirstAllele = "A", Second = second,
            SecondAllele = allele, Target = "Yield", Factor = .9
        };
        cfg.Interactions["alleles"] = Make("SameLocus","GrowthRate","a");
        cfg.Interactions["linked"] = Make("SameChromosome","Drought","D");
        cfg.Interactions["cis"] = Make("SameCopy","Drought","D");
        cfg.Interactions["other"] = Make("DifferentChromosomes","Yield","B");
        var service = new GeneticsService(cfg);
        var g = service.CreateInitialGenome("472");
        Assert.Equal(4,service.InteractionsOf(g).Count());
        var value = service.GetCropTraits(g).ExtraYield;
        g.Genes["Drought"].Alleles.Reverse();
        Assert.DoesNotContain("cis",service.InteractionsOf(g));
        Assert.Equal(3,service.InteractionsOf(g).Count());
        Assert.True(service.GetCropTraits(g).ExtraYield > value);
        cfg.Interactions["other"] = cfg.Interactions["other"] with { Lethal = true };
        Assert.False(new GeneticsService(cfg).CanSeedGerminate(g));
    }
}
