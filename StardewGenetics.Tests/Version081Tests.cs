using StardewGenetics.Core;
using StardewGenetics.Game;
using StardewGenetics.Persistence;

namespace StardewGenetics.Tests;

/// <summary>游玩反馈回归测试。</summary>
public class Version081Tests
{
    /// <summary>背包按实际格号预留，失败不返回部分结果。</summary>
    [Fact]
    public void Inventory()
    {
        var empty = BreedingSlots.Snapshot(12, 0, i => throw new Exception());
        Assert.Equal(new int[12], empty);
        var slots = BreedingSlots.Snapshot(4, 3, i => new int?[] { 2, null, 0 }[i]);
        Assert.Equal(new[] {2,0,1,0}, slots);
        Assert.True(BreedingSlots.TryPlace(slots, new Dictionary<int,int>{{0,1}},new[]{2,3},(_,i)=>i<0?999:0,out var plan));
        Assert.Equal(new[]{1,3},plan.Select(p=>p.Slot));
        var full = new[] { 2, 5 };
        var costs = new Dictionary<int,int> { [0]=1 };
        Assert.False(BreedingSlots.TryPlace(full,costs,new[]{2,1},(_,_)=>2,out var failed));
        Assert.Empty(failed);
        Assert.Equal(new[]{2,5},full);
        Assert.True(BreedingSlots.TryPlace(full,costs,new[]{2},(_,_)=>2,out var merged));
        Assert.True(Assert.Single(merged).Merge);
        Assert.True(BreedingSlots.TryBatch(full,0,null,1,Array.Empty<int>(),(_,_)=>0,out _));
        Assert.True(BreedingSlots.TryBatch(full,0,null,2,new[]{1},(_,i)=>i<0?1:0,out var freed));
        Assert.Equal(0,Assert.Single(freed).Slot);
    }
    /// <summary>隔离、双方限制、默认兼容和人工繁殖分离。</summary>
    [Theory]
    [InlineData("Both",true,true)]
    [InlineData("SelfOnly",true,false)]
    [InlineData("CrossOnly",false,true)]
    [InlineData("Sterile",false,false)]
    public void Natural(string mode, bool self, bool cross)
    {
        var c = new ModConfig();
        Assert.Equal("Both",c.NaturalRule("third.party").Mode());
        c.NaturalReproduction = "CrossOnly";
        c.CropReproduction["472"] = mode;
        var rule = c.NaturalRule("472");
        Assert.Equal(mode,rule.Mode());
        Assert.Equal(self,rule.Accepts(rule,true));
        Assert.Equal(self,rule.Candidates().Contains((0,0)));
        Assert.Equal(cross,rule.Accepts(c.NaturalRule("third.party"),false));
        Assert.False(rule.Accepts(new PollinationRule { Cross=false },false));
        Assert.Equal(0,rule.CrossProbability(0,false));
        var g = new GeneticsService(TestConfig.Load());
        var parent = g.CreateInitialGenome("472");
        Assert.True(g.CanBreed(parent,parent));
        Assert.Equal("Both",c.Pollination.Mode());
    }
    /// <summary>独立位点精确九种组合，亲本与随机序列均保持不变。</summary>
    [Fact]
    public void Independent()
    {
        var cfg = TestConfig.Load();
        cfg.Crops["472"].Genes = new() { ["GrowthRate"]=new(){"A","a"}, ["Yield"]=new(){"B","b"} };
        var g = new GeneticsService(cfg,new Random(100));
        var control = new GeneticsService(cfg,new Random(100));
        var p = g.CreateInitialGenome("472");
        var f = g.PredictOffspring(p,p);
        Assert.False(f.Estimated);
        Assert.Equal(16,f.Viable);
        Assert.Equal(6,f.Loci.Count);
        Assert.Equal(8,f.Loci[("Yield","B/b")]);
        Assert.Equal(4,f.Combinations["A/a · B/b"]);
        Assert.Equal(new[]{1,1,1,1,2,2,2,2,4},f.Combinations.Values.OrderBy(n=>n));
        Assert.Equal(0,f.Remaining);
        Assert.Equal(4,f.Traits[("GrowthRate",0)]);
        Assert.True(p.IsSameGenotype(control.CreateInitialGenome("472")));
        for (int i=0;i<12;i++)
        {
            Assert.Equal(control.TryBreed(p,p,out var x),g.TryBreed(p,p,out var y));
            Assert.Equal(x==null,y==null);
            if (x!=null) Assert.True(x.IsSameGenotype(y!));
        }
        cfg.Crops["472"].Genes.Remove("Yield");
        g = new GeneticsService(cfg);
        p = g.CreateInitialGenome("472");
        Assert.Equal(3,g.PredictOffspring(p,p).Combinations.Count);
    }

    /// <summary>连锁、交换与抗旱协同使用真实表达；复杂多倍体采用有界抽样。</summary>
    [Fact]
    public void Linked()
    {
        var cfg = TestConfig.Load();
        var crop = cfg.Crops["472"];
        crop.Genes = new() { ["GrowthRate"]=new(){"A","a"}, ["Drought"]=new(){"D","d"} };
        cfg.RecombinationPer100 = 0;
        var g = new GeneticsService(cfg);
        var p = g.CreateInitialGenome("472");
        var f = g.PredictOffspring(p,p);
        Assert.True(f.Estimated);
        Assert.Equal(3,f.Combinations.Count);
        Assert.Contains(("GrowthRate",g.GetCropTraits(p).Growth),f.Traits.Keys);
        cfg.RecombinationPer100 = .1;
        g = new GeneticsService(cfg);
        p = g.CreateInitialGenome("472");
        Assert.Equal(9,g.PredictOffspring(p,p).Combinations.Count);
        Assert.Equal(10,g.PredictOffspring(p,p,phased:true).Combinations.Count);
        crop.Ploidy = 4;
        crop.Genes["Yield"] = new(){"B+","B","b","b"};
        crop.Genes["GrowthRate"].AddRange(new[]{"a","A"});
        crop.Genes["Drought"].AddRange(new[]{"D","d"});
        g = new GeneticsService(cfg);
        p = g.CreateInitialGenome("472");
        f = g.PredictOffspring(p,p);
        Assert.InRange(f.Attempts,64,4096);
        Assert.True(f.Remaining>0);
        Assert.Equal(24,f.Combinations.Count);
        Assert.Equal(f.Viable,f.Loci.Where(k=>k.Key.Locus=="Yield").Sum(k=>k.Value));
        Assert.Contains("估算",new GeneticDisplay(g,new ModConfig()).Predict(p,p,10));
    }
    /// <summary>植株读取与阶段无关，旧档缺数据时不补建，受难度和显示设置限制。</summary>
    [Theory]
    [InlineData("Normal",false,true)]
    [InlineData("Normal",true,true)]
    [InlineData("Hardcore",true,false)]
    [InlineData("Hard",false,false)]
    public void Plant(string mode,bool regrows,bool visible)
    {
        var cfg = TestConfig.Load();
        var options = new ModConfig { Difficulty=mode };
        options.ApplyTo(cfg);
        options.ResolveDifficulty(cfg,File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"difficulty.json")));
        var g = new GeneticsService(cfg);
        var binding = new GenomeBinding(g);
        var ui = new GeneticDisplay(g,options);
        var seed = g.CreateInitialGenome("745");
        var raw = binding.Encode(seed);
        Assert.Contains("未知",ui.DescribePlant(binding,null,"745",regrows,0));
        Assert.Contains("未知",ui.DescribePlant(binding,raw,"472",regrows,0));
        string text = ui.DescribePlant(binding,raw,"745",regrows,0);
        Assert.Equal(visible,text.Contains("Aa"));
        Assert.True(binding.TryDecode(raw,out var restored));
        Assert.Equal(text,ui.DescribePlant(binding,binding.Encode(restored),"745",regrows,0));
        options.ShowPhenotype = options.ShowGenotype = false;
        Assert.Empty(ui.DescribePlant(binding,raw,"745",regrows,10));
    }
    /// <summary>环境抗性展示本地化，图鉴使用真实配置门槛。</summary>
    [Fact]
    public void EnvironmentText()
    {
        var cfg = TestConfig.Load();
        cfg.PlantingThreshold = .83;
        cfg.Crops["472"].Genes = new() { ["Cold"]=new(){"C","c"}, ["Heat"]=new(){"T","T"}, ["Drought"]=new(){"d","D"} };
        var g = new GeneticsService(cfg);
        var ui = new GeneticDisplay(g,new ModConfig());
        var p = g.CreateInitialGenome("472");
        var text = ui.Describe(p,false);
        Assert.Contains("耐寒 60% · 耐暑 100% · 抗旱 60%",text);
        foreach (string name in new[]{"Cold","Heat","Drought"})
            Assert.DoesNotContain(name+"=",text);
        Assert.Contains("83%",string.Join("\n",ui.Guide(cfg)));
        Assert.Equal(1,GeneticsService.DryDays(p));
        Assert.True(g.ResistsSeason(p,true,false));
        Assert.False(g.ResistsSeason(p,true,true));
        Assert.True(g.ResistsSeason(p,false,true));
    }
    /// <summary>部分扣料后可合并同类工程产物，撤销不完整的多件预留。</summary>
    [Fact]
    public void MergeAfterCost()
    {
        var full = new[]{999};
        var costs = new Dictionary<int,int>{{0,1}};
        Assert.True(BreedingSlots.TryPlace(full,costs,new[]{1},(_,_)=>1,out var plan,true));
        Assert.Equal((0,0,1,true),Assert.Single(plan));
        Assert.False(BreedingSlots.TryPlace(full,costs,new[]{2},(_,_)=>1,out plan,true));
        Assert.Empty(plan);
        Assert.Equal(999,full[0]);
    }
}
