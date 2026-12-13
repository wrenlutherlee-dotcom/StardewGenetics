using StardewGenetics.Core;
using StardewGenetics.Game;
using StardewGenetics.Persistence;
using System.Text.Json;

namespace StardewGenetics.Tests;

/// <summary>0.8.1 实机反馈的展示及家系回归。</summary>
public sealed class Hotfix081Tests
{
    /// <summary>空页、单页、跨边界和刷新缩页。</summary>
    [Theory]
    [InlineData(0,0,1,0)]
    [InlineData(0,1,1,0)]
    [InlineData(0,4,-1,0)]
    [InlineData(3,4,1,3)]
    [InlineData(9,3,0,2)]
    [InlineData(1,3,1,2)]
    public void Pages(int index,int total,int step,int expected) =>
        Assert.Equal(expected,GeneticDisplay.GuideIndex(index,total,step));

    /// <summary>相同家系与基因组才能显示登记名。隐藏遗传细节时保留作物种类。</summary>
    [Fact]
    public void PlantName()
    {
        var g = new GeneticsService(TestConfig.Load());
        var binding = new GenomeBinding(g);
        var p = g.CreateInitialGenome("472");
        var raw = binding.Encode(p);
        var journal = new BreedingJournal();
        journal.Register(binding,p,"春雪","1","line1");
        var options = new ModConfig();
        var display = new GeneticDisplay(g,options);
        string Read(string family) => display.DescribePlant(binding,raw,"472",false,10,"防风草",family,journal);
        Assert.Contains("登记品种 · 春雪",Read("line1"));
        Assert.DoesNotContain("春雪",Read("line2"));
        Assert.DoesNotContain("春雪",Read(FamilyStack.Mixed));
        options.ShowGenotype = options.ShowPhenotype = false;
        Assert.Equal("作物种类 · 防风草",Read("line1"));
    }

    /// <summary>配子位点按实际顺序和真实条数显示，不将片段补齐。</summary>
    [Theory]
    [InlineData("Normal",10,true)]
    [InlineData("Normal",0,false)]
    [InlineData("Hardcore",10,false)]
    public void Gamete(string mode,int level,bool visible)
    {
        var cfg = TestConfig.Load();
        cfg.Crops["472"].Genes = new() { ["GrowthRate"]=new(){"a","A"}, ["Drought"]=new(){"D","d"} };
        var settings = new ModConfig { Difficulty=mode };
        settings.ApplyTo(cfg);
        settings.ResolveDifficulty(cfg,File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"difficulty.json")));
        var g = new GeneticsService(cfg);
        var p = g.CreateInitialGenome("472");
        var sample = new Core.Data.GameteData { SourceId="472",SchemaId=g.SchemaId,Ploidy=2,
            Genes=p.Genes.ToDictionary(k=>k.Key,k=>k.Value.Alleles) };
        var display = new GeneticDisplay(g,settings);
        var text = display.Describe(sample,level);
        Assert.Equal(visible,text.Contains("Chr1"));
        Assert.Equal(visible,text.Contains("100 首次生长 [a/A]"));
        sample.Genes["Drought"].RemoveAt(1);
        sample.Chromosomes[2] = 0;
        text = display.Describe(sample,level);
        Assert.Equal(visible,text.Contains("300 抗旱 [D]"));
        Assert.Equal(visible,text.Contains("Chr2 · 0 条"));
        Assert.Equal("a",sample.Genes["GrowthRate"][0].Id);
    }

    /// <summary>手动允许同型混合来源，自动须同时保留来源和模板标记。</summary>
    [Theory]
    [InlineData("a","a","a")]
    [InlineData("a","b","mixed")]
    [InlineData("a","mixed","mixed")]
    [InlineData("mixed","a","mixed")]
    [InlineData("mixed","mixed","mixed")]
    public void Transfers(string target,string source,string result)
    {
        Assert.True(FamilyStack.CanTransfer(target,false,false,source,false,true,true));
        Assert.False(FamilyStack.CanTransfer(target,false,false,source,false,true,false));
        Assert.Equal(target==source,FamilyStack.CanTransfer(target,false,true,source,false,true,false));
        Assert.False(FamilyStack.CanTransfer(target,true,true,source,false,true,true));
        Assert.Equal(target,FamilyStack.Merge(target,source,0));
        Assert.Equal(result,FamilyStack.Merge(target,source,1));
        var saved = new Dictionary<string,string>{{"StardewGenetics.Core/Family1",result}};
        var split = JsonSerializer.Deserialize<Dictionary<string,string>>(JsonSerializer.Serialize(saved))!;
        Assert.Equal(result,FamilyStack.Merge(split.Values.Single(),target,2));
    }

    /// <summary>世代不是独立的逐件字段。真实亲本路径不同会产生不同节点。</summary>
    [Fact]
    public void Generation()
    {
        var founder = FamilyNode.Initial("g","1");
        Assert.Equal(founder.Key(),(founder with {Generation=5}).Key());
        var child = new FamilyNode("自交","g",false,"","2",1,new[]{founder.Key(),founder.Key()});
        Assert.Equal(FamilyStack.Mixed,FamilyStack.Merge(founder.Key(),child.Key(),1));
    }
    /// <summary>双语界面键、格式参数以及染色体与等位基因术语。</summary>
    [Fact]
    public void Translations()
    {
        Dictionary<string,string> Read(string file) => JsonSerializer.Deserialize<Dictionary<string,string>>(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"i18n",file+".json")))!;
        var zh = Read("zh");
        var en = Read("default");
        Assert.Equal(zh.Keys.OrderBy(s=>s),en.Keys.OrderBy(s=>s));
        foreach (var key in new[]{"ui.chr-line","ui.guide-dose","ui.crop-name","ui.registered-name","ui.gamete-heading"})
        {
            string[] Args(string text) => System.Text.RegularExpressions.Regex.Matches(text,@"\{\d+").Select(m=>m.Value).OrderBy(x=>x).ToArray();
            Assert.Equal(Args(zh[key]),Args(en[key]));
        }
        Assert.Contains("染色体",zh["ui.cut-select-copies-to-keep"]);
        Assert.Contains("等位基因",zh["ui.cut-select-copies-to-keep"]);
        Assert.Contains("chromosomes",en["ui.cut-select-copies-to-keep"]);
        Assert.Contains("alleles",en["ui.cut-select-copies-to-keep"]);
    }

    /// <summary>手动许可仍须通过完整基因型校验，连锁排列不同不可合并。</summary>
    [Fact]
    public void ManualStructure()
    {
        var cfg = TestConfig.Load();
        cfg.Crops["472"].Genes = new() { ["GrowthRate"]=new(){"A","a"}, ["Drought"]=new(){"D","d"} };
        var g = new GeneticsService(cfg);
        var binding = new GenomeBinding(g);
        var a = g.CreateInitialGenome("472");
        var b = a.Clone();
        bool CanMerge() => FamilyStack.CanTransfer("a",false,false,"mixed",false,true,true)
            && binding.CanStack(binding.Encode(a),binding.Encode(b));
        Assert.True(CanMerge());
        b.Genes["Drought"].Alleles.Reverse();
        Assert.False(CanMerge());
        b.Genes["Drought"].Alleles[0] = b.Genes["Drought"].Alleles[1];
        Assert.False(CanMerge());
        b = a.Clone();
        b.Ploidy++;
        foreach (var locus in b.Genes.Values) locus.Alleles.Add(locus.Alleles[0]);
        Assert.False(CanMerge());
        b = g.CreateInitialGenome("745");
        Assert.False(CanMerge());
    }
}
