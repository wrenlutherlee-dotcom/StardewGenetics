using System.Text.Json;
using StardewGenetics.Core;
using StardewGenetics.Core.Data;
using StardewGenetics.Game;
using StardewGenetics.Persistence;

namespace StardewGenetics.Tests;

/// <summary>难度快照、信息授权及跨难度历史记录回归。</summary>
public sealed class DifficultyTests
{
    private static string Json => File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"difficulty.json"));

    private static (GeneticsService service, ModConfig settings, GeneticsConfig config) Load(string mode, DifficultyProfile? patch = null)
    {
        var cfg = TestConfig.Load();
        var options = new ModConfig { Difficulty = mode, CustomOverrides = patch ?? new() };
        options.ApplyTo(cfg);
        options.ResolveDifficulty(cfg, Json);
        return (new GeneticsService(cfg,new Random(188)), options,cfg);
    }

    /// <summary>各档预设只更改玩法，不改变遗传身份。</summary>
    [Theory]
    [InlineData("Casual",false,true,10)]
    [InlineData("Normal",true,true,20)]
    [InlineData("Hard",false,false,30)]
    [InlineData("Hardcore",false,false,20)]
    public void Modes(string mode,bool genes,bool ploidy,int price)
    {
        var (svc,options,_) = Load(mode);
        Assert.Equal(genes,options.Visible(GeneticInfo.Genotype,0));
        Assert.Equal(ploidy,options.Visible(GeneticInfo.Ploidy,0));
        Assert.Equal(price,options.NurseryTotal(1));
        var legacy = new GeneticsService(TestConfig.Load());
        Assert.Equal(legacy.SchemaId,svc.SchemaId);
        var binding = new GenomeBinding(legacy);
        var old = binding.Initial("CarrotSeeds");
        Assert.Equal(old,new GenomeBinding(svc).Upgrade(old));
        Assert.Equal(old,new GenomeBinding(svc).Initial("CarrotSeeds"));
    }

    /// <summary>旧配置缺少模式时保留正常概率和个人设置。</summary>
    [Fact]
    public void LegacyNormal()
    {
        var settings = JsonSerializer.Deserialize<ModConfig>("{\"BaseMutationChance\":0.44,\"NurseryFee\":45}")!;
        var cfg = TestConfig.Load();
        settings.ApplyTo(cfg);
        settings.ResolveDifficulty(cfg,Json);
        Assert.Equal("Normal",settings.Difficulty);
        Assert.Equal(.44,cfg.BaseMutationChance);
        Assert.Equal(45,settings.NurseryTotal(1));
        Assert.Equal(TestConfig.Load().AbnormalSeedChance,cfg.AbnormalSeedChance);
    }

    /// <summary>部分覆盖保留未覆盖的硬核信息权限。</summary>
    [Fact]
    public void CustomMerge()
    {
        var settings = new ModConfig { Difficulty = "Custom", CustomBase = "Hardcore",
            CustomOverrides = new() { ExperienceRate = 2, Information = new() { ["Genotype"] = "Visible" } } };
        settings.ResolveDifficulty(TestConfig.Load(),Json);
        Assert.True(settings.Visible(GeneticInfo.Genotype,0));
        Assert.False(settings.Visible(GeneticInfo.Ploidy,10));
        Assert.True(settings.Visible(GeneticInfo.Ploidy,10,true));
        settings.ShowGenotype = false;
        Assert.False(settings.Visible(GeneticInfo.Genotype,10));
        var state = new ResearchProgress();
        state.UseSettings(settings);
        state.Crops.Add("472");
        Assert.Equal(200,state.Experience);
    }

    /// <summary>非法倍率、基础预设、字段和信息类型均须报错。</summary>
    [Fact]
    public void RejectInvalid()
    {
        Assert.Throws<ArgumentException>(() => Load("Custom",new() { ExperienceRate = -1 }));
        Assert.Throws<ArgumentException>(() => Load("Custom",new() { Information = new() { ["Genotype"] = "Open" } }));
        Assert.Throws<ArgumentException>(() => EffectiveSettings.Load(Json,new() { Difficulty = "Custom",CustomBase = "Custom" }));
        Assert.Throws<ArgumentException>(() => EffectiveSettings.Load(Json.Replace("SeedRisk","SeedRiks"),new()));
        Assert.Throws<ArgumentException>(() => EffectiveSettings.Load("{}",new()));
    }

    /// <summary>硬核即使满级也不能自动获得鉴定结果。</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    public void Unidentified(int level)
    {
        var (service,settings,_) = Load("Hardcore");
        var g = service.CreateInitialGenome("745");
        var display = new GeneticDisplay(service,settings);
        var text = display.Describe(g,true,level);
        Assert.Contains("首次生长",text);
        Assert.DoesNotContain("Aa",text);
        Assert.DoesNotContain("基因型",text);
        Assert.DoesNotContain("染色体",text);
        Assert.DoesNotContain("倍",text);
        Assert.DoesNotContain("稳定性",text);
        Assert.DoesNotContain("Chr",text);
        Assert.Equal("信息未知",display.Describe(service.ExtractGamete(g),level));
        Assert.Null(display.Predict(g,g,level));
        Assert.Empty(display.Guide(TestConfig.Load()));
        Assert.False(settings.Visible(GeneticInfo.CompatibilityDetails,level));
    }

    /// <summary>仅新成果使用当前倍率，旧档和同一发现不会再次发放。</summary>
    [Fact]
    public void RewardsAreIncremental()
    {
        var old = new ResearchProgress();
        old.Crops.Add("old");
        var easy = Load("Casual").settings;
        old.UseSettings(easy);
        Assert.Equal(100,old.Experience);
        old.Crops.Add("new");
        old.Settle(easy);
        Assert.Equal(250,old.Experience);
        var next = JsonSerializer.Deserialize<ResearchProgress>(JsonSerializer.Serialize(old))!;
        var difficult = Load("Hard").settings;
        next.UseSettings(difficult);
        next.Crops.Add("new");
        Assert.Equal(250,next.Experience);
        next.Crops.Add("another");
        Assert.Equal(340,next.Experience);
        Assert.Contains("Self",next.Technologies);
    }

    /// <summary>历史成种时的倍性判定在切换后保留，后续组合重新按新规则判定。</summary>
    [Fact]
    public void BirthWindowSurvivesReload()
    {
        var easy = Load("Casual").service;
        var strict = Load("Custom",new() { SeedRisk = 0 }).service;
        var plant = easy.CreateInitialGenome("472");
        var pair = new GameteData { SourceId = plant.SourceId, SchemaId = plant.SchemaId, Ploidy = 2,
            Genes = plant.Genes.ToDictionary(p => p.Key,p => p.Value.Alleles) };
        Assert.True(easy.TryCombineGametes(pair,pair,out var viable));
        Assert.True(easy.CanSeedGerminate(viable));
        Assert.True(strict.TryCombineGametes(pair,pair,out var failed));
        Assert.False(strict.CanSeedGerminate(failed));
        var a = new GenomeBinding(easy);
        var b = new GenomeBinding(strict);
        Assert.True(b.CanPlant("472",a.Encode(viable)));
        Assert.False(a.CanPlant("472",b.Encode(failed)));
        Assert.False(a.CanStack(a.Encode(viable),b.Encode(failed)));
        var gamete = new GameteBinding(easy).Encode(pair);
        Assert.True(new GameteBinding(strict).TryDecode(gamete,out _));
    }

    /// <summary>简化判断不允许空合子，严格模式拒绝片段互补。</summary>
    [Fact]
    public void Compatibility()
    {
        var easy = Load("Casual").service;
        var hard = Load("Hard").service;
        var standard = Load("Normal").service;
        var full = easy.CreateInitialGenome("472");
        var empty = new GameteData { SchemaId = full.SchemaId, SourceId = full.SourceId };
        var pair = new GameteData { SchemaId = full.SchemaId, SourceId = full.SourceId, Ploidy = 2,
            Genes = full.Genes.ToDictionary(p => p.Key,p => p.Value.Alleles) };
        Assert.False(easy.CanCombineGametes(empty,empty));
        Assert.False(standard.CanCombineGametes(empty,pair));
        Assert.True(easy.TryCombineGametes(empty,pair,out var child));
        Assert.True(easy.ValidateGenome(child));
        var part = new GameteData { SchemaId = full.SchemaId, SourceId = full.SourceId, Ploidy = 2 };
        part.Genes["GrowthRate"] = pair.Genes["GrowthRate"];
        pair.Genes.Remove("GrowthRate");
        Assert.True(standard.CanCombineGametes(part,pair));
        Assert.False(hard.CanCombineGametes(part,pair));
    }

    /// <summary>方向过滤保留结构，休闲正常分离并只显示性状预测。</summary>
    [Fact]
    public void MutationAndForecast()
    {
        var (s,o,c) = Load("Casual");
        Assert.Equal(0,c.AbnormalSegregationChance);
        Assert.Equal(0,c.AbnormalSeedChance);
        var plant = s.CreateInitialGenome("745");
        var prediction = new GeneticDisplay(s,o).Predict(plant,plant,0);
        Assert.Contains("75%",prediction);
        Assert.DoesNotContain("Aa",prediction);
        var filtered = Load("Custom",new() { AllowHarmful = false });
        Assert.Equal(s.SchemaId,filtered.service.SchemaId);
        Assert.Equal(0,filtered.config.Loci["GrowthRate"].Mutations.Single(m => m.From == "A" && m.To == "a").Chance);
        Assert.All(s.ExtractGametes(plant,100),sample => Assert.True(s.ValidateGameteStructure(sample)));
    }

    /// <summary>普通奇倍体提取按策略取整，完整分离仍互补，概率倍率不改结构指纹。</summary>
    [Theory]
    [InlineData("Lower",1)]
    [InlineData("Upper",2)]
    public void OddSegregation(string strategy,int expected)
    {
        var (service,_,_) = Load("Custom",new() { OddSegregation = strategy,
            AllowAbnormalGametes = false, MutationRate = 0 });
        var parent = service.CreateInitialGenome("472");
        parent.Ploidy = 3;
        foreach (var gene in parent.Genes.Values) gene.Alleles.Add(gene.Alleles[0]);
        Assert.Equal(0,service.GetMaturityMutationChance(parent));
        Assert.Equal(expected,service.ExtractGamete(parent).Ploidy);
        Assert.Equal(3,service.ExtractGametesSegregation(parent).Sum(g => g.Ploidy));
        Assert.True(parent.IsSameGenotype(service.ApplyMaturityMutation(parent)));
    }

    /// <summary>关闭工程或跨来源后业务入口不会因旧万能标记而放行。</summary>
    [Fact]
    public void RuntimeGates()
    {
        var (s,o,_) = Load("Custom",new() { EngineeringEnabled = false, SourcePolicy = "SameSource" });
        var normal = Load("Casual").service;
        var first = normal.ExtractGamete(normal.CreateInitialGenome("472"));
        var second = normal.ExtractGamete(normal.CreateInitialGenome("472"));
        second.SourceId = "external";
        Assert.True(new GeneEditingService(normal).TryRemoveSourceRestriction(first));
        Assert.True(normal.CanCombineGametes(first,second));
        Assert.False(s.CanCombineGametes(first,second));
        Assert.False(new GeneEditingService(s).TryRemoveSourceRestriction(second));
        Assert.False(new GeneEditingService(s).TryEngineer(EngineeringAction.Copy,first,Array.Empty<GeneCopy>(),null,out _));
        o.EnableGeneEngineering = true;
        Assert.False(new ResearchProgress().CanEngineer(EngineeringAction.Copy,o));
    }

    /// <summary>工程扣料按承载物槽计算，供体不能被额外扣除。</summary>
    [Fact]
    public void CarrierCost()
    {
        Assert.False(EngineeringPlan.TryPlan(EngineeringAction.Cut,new[] {0,1},new[] {1,1},out _,false,2));
        Assert.True(EngineeringPlan.TryPlan(EngineeringAction.Cut,new[] {0,1},new[] {1,2},out var plan,false,2));
        Assert.Equal(2,plan.Costs[1]);
        Assert.True(EngineeringPlan.TryPlan(EngineeringAction.Insert,new[] {0,1},new[] {1,1},out var insert,false,2));
        Assert.Equal(1,insert.Costs[1]);
    }
}
