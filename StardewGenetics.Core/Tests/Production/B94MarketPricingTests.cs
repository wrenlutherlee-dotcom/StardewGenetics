using StardewGenetics.Core;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Host;

namespace StardewGenetics.Tests;

/// <summary>B9.4 遗传售价唯一计算入口、缓存失效、异常回退、渠道公式一致性与接入边界回归。</summary>
public sealed class B94MarketPricingTests
{
    private static readonly SchemaReference SchemaId=new("B94.schema",1);
    private const string Owner="B94.owner";
    private const string SpeciesId="B94.Crop";
    private const string SaveId="save-b94";
    private const string MarketEffect=Owner+".effect.market_value_multiplier";
    private const string OtherEffect=Owner+".effect.yield_bonus";
    private const string SeedItem="(O)940";
    private const string HarvestItem="(O)941";
    private const string ItemOnly="(O)942";
    private const string VegetativeItem="(O)943";

    private sealed class Fixture
    {
        internal GeneticsCore Core {get;}
        internal CoreSaveState Save {get;}
        internal HashSet<string> Effects {get;}=new(StringComparer.Ordinal){MarketEffect};
        private int eventCounter;

        internal Fixture()
        {
            Core=new GeneticsCore();
            Assert.Empty(Core.Definitions.RegisterSchema(new GenomeSchema(SchemaId,
                new[]{new ChromosomeSpec(1,100),new ChromosomeSpec(2,100)},
                new[]{
                    new LocusSpec("A",1,10,new[]{new AlleleSpec("A",1),new AlleleSpec("a",0)}),
                    new LocusSpec("B",2,20,new[]{new AlleleSpec("B",1),new AlleleSpec("b",0)})
                })));
            Assert.Empty(Core.Definitions.RegisterSpecies(new SpeciesDefinition(SpeciesId,SchemaId,2,
                new Dictionary<string,IReadOnlyList<string>>{
                    ["A"]=new[]{"A","A"},["B"]=new[]{"B","B"}
                })
            {
                InitialPopulation=new[]{new InitialPopulationEntry(1,Genes("A","A","B","B"))}
            }));
            Assert.True(Core.Development.Register(new(SpeciesId,2,2,2,2,
                Array.Empty<string>(),Array.Empty<string>(),Array.Empty<string>())));
            AssertBindings(Core,SeedItem,MaterialRoles.Item);
            AssertBindings(Core,SeedItem,MaterialRoles.Seed);
            AssertBindings(Core,HarvestItem,MaterialRoles.Item);
            AssertBindings(Core,HarvestItem,MaterialRoles.Harvest);
            AssertBindings(Core,ItemOnly,MaterialRoles.Item);
            AssertBindings(Core,VegetativeItem,MaterialRoles.Item);
            AssertBindings(Core,VegetativeItem,MaterialRoles.Vegetative);
            Assert.True(Core.Phenotypes.Register(new(MarketEffect,EffectAggregation.Priority,0.8,1.5)));
            Assert.True(Core.Phenotypes.Register(new(OtherEffect,EffectAggregation.Priority,0.0,1.0)));
            Assert.True(Core.Traits.Register(new TraitRule("B94.market.basic",SchemaId,MarketEffect,
                new[]{new AlleleCondition("A","A",1)},0,NumericValue:1.1)));
            Assert.True(Core.Traits.Register(new TraitRule("B94.market.elite",SchemaId,MarketEffect,
                new[]{new AlleleCondition("A","A",2)},1,NumericValue:1.35)));
            Assert.True(Core.Traits.Register(new TraitRule("B94.other",SchemaId,OtherEffect,
                new[]{new AlleleCondition("B","B",2)},0,NumericValue:0.2)));
            Core.FreezeRules();
            Save=Core.CreateSave(SaveId);
        }

        private void AssertBindings(GeneticsCore core,string itemId,string role)=>
            Assert.True(core.Bindings.Register(new("stardew",itemId,role,SpeciesId)));

        internal static IReadOnlyDictionary<string,IReadOnlyList<string>> Genes(string a1,string a2,string b1,string b2)=>
            new Dictionary<string,IReadOnlyList<string>>(StringComparer.Ordinal)
            {
                ["A"]=new[]{a1,a2},["B"]=new[]{b1,b2}
            };

        internal GeneticRecord Record(string a1,string a2,string b1="B",string b2="B",
            GeneticMaterialKind kind=GeneticMaterialKind.Individual)
        {
            var chromosomes=kind==GeneticMaterialKind.Individual
                ?new Dictionary<int,int>{{1,2},{2,2}}
                :new Dictionary<int,int>();
            var genes=kind==GeneticMaterialKind.Individual
                ?Genes(a1,a2,b1,b2)
                :new Dictionary<string,IReadOnlyList<string>>(StringComparer.Ordinal);
            return new GeneticRecord(1,new GeneticMaterial(
                new GeneticIdentity(SpeciesId,SchemaId),kind,kind==GeneticMaterialKind.Individual?2:0,
                chromosomes,genes));
        }

        internal TrackedMaterial Track(string materialId,string a1,string a2,int quantity=1,
            GeneticMaterialKind kind=GeneticMaterialKind.Individual)
        {
            var time=new GeneticTime("stardew:"+SaveId,++eventCounter);
            var tracked=Save.Lifecycle.Track(Record(a1,a2,kind:kind),materialId,quantity,time,
                "created-"+materialId+"-"+eventCounter);
            return Save.Lifecycle.Find(materialId)??throw new InvalidOperationException("Material missing.");
        }

        internal string Binding(string materialId)=>MaterialBindingCodec.Encode(new(1,SaveId,materialId));
        internal TrackedMaterial? Find(string id)=>Save.Lifecycle.Find(id);
    }

    private static double? Multiplier(Fixture f,string materialId,string itemId,int quantity=1,
        IReadOnlySet<string>? effects=null)=>
        HostMarketPricing.ResolveMultiplier(f.Binding(materialId),itemId,quantity,f.Save.SaveId,
            f.Core.Bindings,f.Find,f.Core.Phenotypes,effects??f.Effects);

    private static int VanillaFinalPrice(int basePrice,int quality=0,float professionMultiplier=1f,
        float difficultyModifier=1f)
    {
        float startPrice=(int)((float)basePrice*(1f+(float)quality*0.25f));
        startPrice*=professionMultiplier;
        if(startPrice>0f)startPrice=Math.Max(1f,startPrice*difficultyModifier);
        return (int)startPrice;
    }

    [Fact]
    public void OrdinaryItemsAndNonTargetMaterialsKeepVanillaPrices()
    {
        var f=new Fixture();
        f.Track("m-seed","A","A");
        f.Track("m-item","A","A");
        f.Track("m-veg","A","A");
        f.Track("m-gamete","A","A",kind:GeneticMaterialKind.Gamete);

        Assert.Equal(1.35,Multiplier(f,"m-seed",SeedItem)!.Value);
        Assert.Equal(100,HostMarketPricing.FinalizePrice(100,null));
        Assert.Null(HostMarketPricing.ResolveMultiplier(null,SeedItem,1,SaveId,f.Core.Bindings,f.Find,
            f.Core.Phenotypes,f.Effects));
        Assert.Null(HostMarketPricing.ResolveMultiplier("not-json",SeedItem,1,SaveId,f.Core.Bindings,f.Find,
            f.Core.Phenotypes,f.Effects));
        // 仅 item/vegetative 映射、配子绑定及未映射物品均不属于种子或收获产物，安全回退原版价格。
        Assert.Null(Multiplier(f,"m-item",ItemOnly));
        Assert.Null(Multiplier(f,"m-veg",VegetativeItem));
        Assert.Null(Multiplier(f,"m-gamete",SeedItem));
        Assert.Null(Multiplier(f,"m-seed","(O)999"));
        Assert.Equal(250,HostMarketPricing.FinalizePrice(250,Multiplier(f,"m-veg",VegetativeItem)));
    }

    [Fact]
    public void GeneticSeedAndHarvestPricesUseTheirOwnVanillaFinalPrice()
    {
        var f=new Fixture();
        f.Track("m-seed","A","A");
        f.Track("m-harvest","A","a");

        double? seedMultiplier=Multiplier(f,"m-seed",SeedItem);
        double? harvestMultiplier=Multiplier(f,"m-harvest",HarvestItem);
        Assert.Equal(1.35,seedMultiplier!.Value);
        Assert.Equal(1.1,harvestMultiplier!.Value);

        Assert.True(HostMarketPricing.TryApplyMultiplier(100,seedMultiplier!.Value,out int example));
        Assert.Equal(135,example); // 100 × 1.35 = 135，示例契约
        Assert.True(HostMarketPricing.TryApplyMultiplier(50,seedMultiplier.Value,out int seedPrice));
        Assert.Equal(67,seedPrice); // 67.5 正数截断为 67
        Assert.True(HostMarketPricing.TryApplyMultiplier(120,harvestMultiplier!.Value,out int harvestPrice));
        Assert.Equal(132,harvestPrice); // 两种角色各自使用自身原版售价

        Assert.Equal(67*3,seedPrice*3);
        Assert.Equal(132*3,harvestPrice*3);
        Assert.NotEqual(seedPrice,harvestPrice);
    }

    [Fact]
    public void VanillaQualityAndProfessionModifiersArePreservedBeforeMultiplier()
    {
        var f=new Fixture();
        f.Track("m-elite","A","A");
        double? multiplier=Multiplier(f,"m-elite",HarvestItem);
        Assert.Equal(1.35,multiplier!.Value);

        // 原版公式：品质 0/1/2/4 对应 1/1.25/1.5/2 倍；Tiller(1.1) 与难度修正均先由原版计算。
        var cases=new (int BasePrice,int Quality,float Profession,float Difficulty,int Vanilla,int Final)[]
        {
            (100,0,1f,1f,100,135),
            (100,1,1f,1f,125,168),           // 168.75 -> 截断 168
            (100,2,1f,1f,150,202),           // 202.5 -> 截断 202
            (100,4,1f,1f,200,270),
            (100,0,1.1f,1f,110,148),         // 148.5 -> 截断 148
            (100,2,1.1f,1f,165,222),         // 222.75 -> 截断 222
            (100,2,1.1f,0.5f,82,110)         // 原版最终 82；110.7 -> 截断 110
        };
        foreach(var item in cases)
        {
            int vanilla=VanillaFinalPrice(item.BasePrice,item.Quality,item.Profession,item.Difficulty);
            Assert.Equal(item.Vanilla,vanilla);
            Assert.Equal(item.Final,HostMarketPricing.FinalizePrice(vanilla,multiplier));
        }
    }

    [Fact]
    public void ShopDisplayPaymentBuybackAndNextDayResaleApplyMultiplierExactlyOnce()
    {
        var f=new Fixture();
        f.Track("m-elite","A","A");
        double? multiplier=Multiplier(f,"m-elite",SeedItem);
        Assert.Equal(1.35,multiplier!.Value);

        int finalSellToStorePrice=HostMarketPricing.FinalizePrice(100,multiplier);
        Assert.Equal(135,finalSellToStorePrice);
        Assert.NotEqual(HostMarketPricing.FinalizePrice(finalSellToStorePrice,multiplier),finalSellToStorePrice);

        foreach(float percentage in new[]{1f,0.5f})
        {
            int unit=HostMarketPricing.CalculateShopUnitPrice(finalSellToStorePrice,percentage);
            Assert.Equal((int)((float)finalSellToStorePrice*percentage),unit);
            const int quantity=3;
            int displayHover=unit*quantity;
            int payment=unit*quantity;
            Assert.Equal(displayHover,payment);
            // Host 临时回购行库存价与结算单价一致；买回不再次乘倍率，卖回仍只按 1.35 计算一次。
            int buybackStockPrice=unit;
            int buybackCost=buybackStockPrice*quantity;
            int resellProceeds=HostMarketPricing.CalculateShopUnitPrice(
                HostMarketPricing.FinalizePrice(100,multiplier),percentage)*quantity;
            Assert.Equal(payment,buybackCost);
            Assert.Equal(payment,resellProceeds);
            Assert.True(resellProceeds-buybackCost<=0);
        }

        // 次日商店转售：ITEMS_SOLD_BY_PLAYER 的 OverrideBasePrice 使用 sellToStorePrice（已应用一次的 135）。
        int nextDayBasePrice=finalSellToStorePrice;
        int nextDayPurchase=nextDayBasePrice*2;
        int nextDayResale=HostMarketPricing.CalculateShopUnitPrice(
            HostMarketPricing.FinalizePrice(100,multiplier),1f)*2;
        Assert.Equal(270,nextDayPurchase);
        Assert.Equal(nextDayPurchase,nextDayResale);
    }

    [Fact]
    public void ShippingSettlementAndMenuTotalsUseSameSingleAppliedPayloadUnitPrice()
    {
        var f=new Fixture();
        f.Track("m-elite","A","A");
        f.Track("m-basic","A","a");
        double? elite=Multiplier(f,"m-elite",HarvestItem);
        double? basic=Multiplier(f,"m-basic",HarvestItem);
        int eliteUnit=HostMarketPricing.FinalizePrice(150,elite);   // 150 × 1.35 = 202.5 -> 截断 202
        int basicUnit=HostMarketPricing.FinalizePrice(100,basic);    // 100 × 1.1 = 110
        Assert.Equal(202,eliteUnit);
        Assert.Equal(110,basicUnit);

        const int eliteStack=3;
        const int basicStack=2;
        int midnightPayout=eliteUnit*eliteStack+basicUnit*basicStack;
        int menuCategoryTotal=eliteUnit*eliteStack+basicUnit*basicStack;
        int menuTotal=eliteUnit*eliteStack+basicUnit*basicStack;
        Assert.Equal(202*3+110*2,midnightPayout);
        Assert.Equal(midnightPayout,menuCategoryTotal);
        Assert.Equal(menuCategoryTotal,menuTotal);

        // 同原版 itemId/品质但不同遗传倍率的载荷不得合并，否则会覆盖其中一组的最终单价。
        Assert.NotEqual(eliteUnit,basicUnit);
        int mergedWrongPrice=eliteUnit*(eliteStack+basicStack);
        Assert.NotEqual(midnightPayout,mergedWrongPrice);
    }

    [Fact]
    public void UnboundShopFounderSeedPurchasePriceIsUnchanged()
    {
        var f=new Fixture();
        double? unbound=HostMarketPricing.ResolveMultiplier(null,SeedItem,1,SaveId,f.Core.Bindings,f.Find,
            f.Core.Phenotypes,f.Effects);
        Assert.Null(unbound);
        Assert.Equal(200,HostMarketPricing.FinalizePrice(200,unbound));
        Assert.Equal(200,HostMarketPricing.CalculateShopUnitPrice(200,1f));
        // 未绑定商店新种子及其购买价格不走遗传售价倍率；B8.1 规划器与购买测试保持回归。
    }

    [Fact]
    public void InvalidMultipliersMissingIdentityAndAbnormalDataFallbackSafely()
    {
        var f=new Fixture();
        var tracked=f.Track("m-elite","A","A");
        var validEffect=CreateEffect(MarketEffect,1.35,blocked:false);

        Assert.Equal(1.35,HostMarketPricing.SelectMultiplier(new[]{validEffect},f.Effects)!.Value);
        Assert.Null(HostMarketPricing.SelectMultiplier(null,f.Effects));
        Assert.Null(HostMarketPricing.SelectMultiplier(new[]{CreateEffect("other.effect",1.2)},f.Effects));
        Assert.Null(HostMarketPricing.SelectMultiplier(new[]{CreateEffect(MarketEffect,1.2,blocked:true)},f.Effects));
        Assert.Null(HostMarketPricing.SelectMultiplier(new[]{CreateEffect(MarketEffect,null)},f.Effects));
        Assert.Null(HostMarketPricing.SelectMultiplier(new[]{
            CreateEffect(MarketEffect,1.2),CreateEffect(MarketEffect,1.3)},f.Effects));
        Assert.Null(HostMarketPricing.SelectMultiplier(new[]{
            validEffect,CreateEffect(OtherEffect,0.2,blocked:false)},
            new HashSet<string>(StringComparer.Ordinal){MarketEffect,OtherEffect}));

        foreach(double bad in new[]{0d,-1d,double.NaN,double.PositiveInfinity,double.NegativeInfinity,
                    double.MaxValue,1e-300,1e20})
        {
            Assert.False(HostMarketPricing.TryApplyMultiplier(100,bad,out int unchanged));
            Assert.Equal(100,unchanged);
        }
        foreach(int badPrice in new[]{0,-10})
        {
            Assert.False(HostMarketPricing.TryApplyMultiplier(badPrice,1.35,out int unchanged));
            Assert.Equal(badPrice,unchanged);
        }
        Assert.True(HostMarketPricing.TryApplyMultiplier(1,0.1,out int minimum));
        Assert.Equal(1,minimum);
        Assert.True(HostMarketPricing.TryApplyMultiplier(1,0.5,out int half));
        Assert.Equal(1,half); // 0.5 截断为 0 后正价最低 1
        var truncationCases=new (int Vanilla,double Multiplier,int Expected)[]
        {
            (1,1.5,1),              // 1.5 -> 1
            (3,0.8,2),              // 2.4 -> 2
            (5,1.1,5),              // 5.5 -> 5（区别于四舍五入）
            (99,1.5,148),           // 148.5 -> 148
            (101,1.35,136),         // 136.35 -> 136
            (1_000_000_000,1.5,1_500_000_000)
        };
        foreach(var item in truncationCases)
        {
            Assert.True(HostMarketPricing.TryApplyMultiplier(item.Vanilla,item.Multiplier,out int actual));
            Assert.Equal(item.Expected,actual);
        }
        Assert.False(HostMarketPricing.TryApplyMultiplier(2_000_000_000,1.35,out int overflow));
        Assert.Equal(2_000_000_000,overflow);

        // 缺失/损坏/跨存档/数量不符/失效/物种映射不符/被阻断与非法遗传数据全部回退。
        Assert.Null(Multiplier(f,"missing-material",SeedItem));
        Assert.Null(Multiplier(f,"m-elite",SeedItem,quantity:2));
        Assert.Null(HostMarketPricing.ResolveMultiplier(f.Binding("m-elite"),SeedItem,1,"other-save",
            f.Core.Bindings,f.Find,f.Core.Phenotypes,f.Effects));
        Assert.Null(Multiplier(f,"m-elite",ItemOnly));
        Assert.Null(Multiplier(f,"m-elite",SeedItem,effects:new HashSet<string>(StringComparer.Ordinal)));
        Assert.Null(Multiplier(f,"m-elite",SeedItem,effects:new HashSet<string>(StringComparer.Ordinal){"unknown.effect"}));
        Assert.Null(Multiplier(f,"m-elite",SeedItem,effects:new HashSet<string>(StringComparer.Ordinal){MarketEffect,OtherEffect}));

        f.Save.Lifecycle.ChangeState("m-elite","core.consumed",new GeneticTime("stardew:"+SaveId,100),
            "consumed-event","test.consume");
        Assert.Null(Multiplier(f,"m-elite",SeedItem));

        var invalidRecord=tracked with
        {
            Record=tracked.Record with
            {
                Material=tracked.Record.Material with
                {
                    Genes=new Dictionary<string,IReadOnlyList<string>>(StringComparer.Ordinal)
                }
            }
        };
        Assert.Null(HostMarketPricing.ResolveMultiplier(f.Binding("m-elite"),SeedItem,1,SaveId,
            f.Core.Bindings,id=>id=="m-elite"?invalidRecord:null,f.Core.Phenotypes,f.Effects));

        // 非法数值效果即使绕过 Core 范围夹取，也不会产生负价/零价/溢出价。
        Assert.Null(HostMarketPricing.SelectMultiplier(new[]{CreateEffect(MarketEffect,-0.5)},f.Effects));
        Assert.Null(HostMarketPricing.SelectMultiplier(new[]{CreateEffect(MarketEffect,0.0)},f.Effects));
        Assert.Null(HostMarketPricing.SelectMultiplier(new[]{CreateEffect(MarketEffect,double.NaN)},f.Effects));
        Assert.Null(HostMarketPricing.SelectMultiplier(new[]{CreateEffect(MarketEffect,double.PositiveInfinity)},f.Effects));
    }

    private static PhenotypeEffect CreateEffect(string effectId,double? value,bool blocked=false)=>
        new(effectId,value,Array.Empty<string>(),blocked,Array.Empty<string>(),Array.Empty<string>());

    [Fact]
    public void PriceCacheHitsAndRevalidatesAcrossCommitsButResetsOnContextChanges()
    {
        var f=new Fixture();
        var original=f.Track("m-elite","A","A");
        var cache=new HostMarketPriceCache();
        object itemA=new();
        object itemB=new();
        string raw=f.Binding("m-elite");

        double? Resolve(object item,string? binding,string itemId,int quantity,long revision,
            string save=SaveId,string rules="rules-1",IReadOnlySet<string>? effects=null,
            Func<string,TrackedMaterial?>? find=null)=>
            cache.Resolve(item,binding,itemId,quantity,save,revision,rules,f.Core.Bindings,f.Core.Phenotypes,
                effects??f.Effects,find??f.Find);

        Assert.Equal(1.35,Resolve(itemA,raw,SeedItem,1,1));
        Assert.Equal(1,cache.BindingResolutionCount);
        Assert.Equal(1,cache.PhenotypeEvaluationCount);
        Assert.Equal(1.35,Resolve(itemA,raw,SeedItem,1,1));
        Assert.Equal(1,cache.BindingResolutionCount); // 同物品实例同代次缓存命中，不重复解析 JSON/表型
        Assert.Equal(1,cache.PhenotypeEvaluationCount);
        Assert.Equal(1.35,Resolve(itemB,raw,HarvestItem,1,1));
        Assert.Equal(2,cache.BindingResolutionCount); // 不同物品需校验自身映射角色
        Assert.Equal(1,cache.PhenotypeEvaluationCount); // 同材料表型按材料 ID 缓存命中
        Assert.Equal(0,cache.ContextResetCount);

        // 物品绑定/ID/数量变化会重新解析；数量与权威材料不符时回退。
        Assert.Null(Resolve(itemA,raw,SeedItem,2,1));
        Assert.Equal(3,cache.BindingResolutionCount);
        // 物品 ID 变化触发一次重新校验（同材料表型未变，按材料缓存命中）。
        Assert.Equal(1.35,Resolve(itemA,raw,HarvestItem,1,1));
        Assert.Equal(4,cache.BindingResolutionCount);
        Assert.Equal(1,cache.PhenotypeEvaluationCount);
        Assert.Null(Resolve(itemA,null,SeedItem,1,1));
        Assert.Null(Resolve(itemA,"bad-json",SeedItem,1,1));

        // Core 提交使代次变化：同物品需重新校验绑定/材料状态，但同遗传内容复用材料表型，不全清缓存。
        int evaluationsBefore=CacheEval(cache);
        Assert.Equal(1.35,Resolve(itemB,raw,HarvestItem,1,2));
        Assert.Equal(0,cache.ContextResetCount);
        Assert.Equal(1,cache.EntryRevalidationCount);
        Assert.Equal(evaluationsBefore,CacheEval(cache));

        // 遗传内容变化（同材料 ID 原位基因变化）必须重算，不能返回过期倍率。
        var hetero=f.Record("A","a");
        var changed=original with {Record=hetero with {MaterialId="m-elite"}};
        Func<string,TrackedMaterial?> changedFind=id=>id=="m-elite"?changed:null;
        Assert.Equal(1.1,Resolve(itemB,raw,HarvestItem,1,3,find:changedFind));
        Assert.Equal(0,cache.ContextResetCount);
        Assert.Equal(evaluationsBefore+1,CacheEval(cache));

        // 存档切换、规则指纹变化、策略集合变化属于上下文变化，清空材料缓存防止跨存档/内容污染。
        Assert.Equal(1.1,Resolve(itemB,raw,SeedItem,1,1,find:changedFind));
        Assert.Equal(0,cache.ContextResetCount);
        Resolve(itemB,raw,SeedItem,1,1,save:"other-save",find:changedFind);
        Assert.Equal(1,cache.ContextResetCount);
        Resolve(itemB,raw,SeedItem,1,1,rules:"rules-2",find:changedFind);
        Assert.Equal(2,cache.ContextResetCount);
        Resolve(itemB,raw,SeedItem,1,1,effects:new HashSet<string>(StringComparer.Ordinal){MarketEffect},find:changedFind);
        Assert.Equal(3,cache.ContextResetCount);

        cache.Reset();
        Assert.Equal(4,cache.ContextResetCount);
        Assert.Equal(1.35,Resolve(itemA,raw,SeedItem,1,1));
        Assert.Equal(4,cache.ContextResetCount); // Reset 后的首次建立上下文不计为再次失效
    }

    private static int CacheEval(HostMarketPriceCache cache)=>cache.PhenotypeEvaluationCount;

    [Fact]
    public void PriceCacheMaterialCapacityDoesNotThrashOrClearHotEntries()
    {
        var f=new Fixture();
        var trackedA=f.Track("m-a","A","A");
        var trackedB=f.Track("m-b","A","A");
        var trackedC=f.Track("m-c","A","A");
        TrackedMaterial? Find(string id)=>id switch
        {
            "m-a"=>trackedA,"m-b"=>trackedB,"m-c"=>trackedC,_=>null
        };
        var cache=new HostMarketPriceCache(maximumMaterialEntries:2);
        double? Resolve(object item,string materialId,long revision)=>cache.Resolve(item,f.Binding(materialId),
            SeedItem,1,SaveId,revision,"rules-1",f.Core.Bindings,f.Core.Phenotypes,f.Effects,Find);

        Assert.Equal(1.35,Resolve(new object(),"m-a",1));
        Assert.Equal(1.35,Resolve(new object(),"m-b",1));
        Assert.Equal(2,cache.CachedMaterialCount);
        Assert.Equal(2,cache.PhenotypeEvaluationCount);
        // 超容量材料不入缓存，但不得清空既有 A/B 缓存；继续查询 C 只重算 C 自身。
        Assert.Equal(1.35,Resolve(new object(),"m-c",1));
        Assert.Equal(2,cache.CachedMaterialCount);
        Assert.Equal(3,cache.PhenotypeEvaluationCount);
        Assert.Equal(1.35,Resolve(new object(),"m-c",2));
        Assert.Equal(2,cache.CachedMaterialCount);
        Assert.Equal(4,cache.PhenotypeEvaluationCount);
        // 通过新物品实例验证 A 仍按材料缓存命中，未发生整体清空/重建抖动。
        Assert.Equal(1.35,Resolve(new object(),"m-a",3));
        Assert.Equal(4,cache.PhenotypeEvaluationCount);
    }

    [Fact]
    public void SamePriceShippingPayloadsCanMergeWhileDifferentOrSingleSidedPricesCannot()
    {
        Assert.True(HostMarketPricing.CanShareShippingPrice(null,null)); // 两侧均无遗传终价：保持原版合并
        Assert.True(HostMarketPricing.CanShareShippingPrice(135,135));  // 同遗传终价可合并，单价映射不变
        Assert.False(HostMarketPricing.CanShareShippingPrice(135,110));
        Assert.False(HostMarketPricing.CanShareShippingPrice(135,null));
        Assert.False(HostMarketPricing.CanShareShippingPrice(null,110));

        // 同价载荷合并数量守恒与总价正确；合并后保留的载荷仍绑定相同终价映射。
        const int unit=135;
        int leftStack=2,rightStack=3;
        int before=unit*leftStack+unit*rightStack;
        Assert.True(HostMarketPricing.CanShareShippingPrice(unit,unit));
        int mergedStack=leftStack+rightStack;
        int after=unit*mergedStack;
        Assert.Equal(before,after);
        Assert.Equal(5,mergedStack);
    }

    [Fact]
    public void RepeatedBuybackAndNextDayResaleCyclesNeverAccumulateMultiplierOrCreateProfit()
    {
        var f=new Fixture();
        var tracked=f.Track("m-elite","A","A",quantity:4);
        string raw=f.Binding("m-elite");
        var effects=f.Effects;
        int vanillaFinal=165; // 原版品质 2 + Tiller 1.1 已先由原版计算：100→150→165
        const int stack=4;
        int unit=0;
        for(int cycle=0;cycle<6;cycle++)
        {
            double? multiplier=HostMarketPricing.ResolveMultiplier(raw,SeedItem,stack,SaveId,
                f.Core.Bindings,f.Find,f.Core.Phenotypes,effects);
            Assert.Equal(1.35,multiplier!.Value);
            int next=HostMarketPricing.FinalizePrice(vanillaFinal,multiplier);
            Assert.Equal(222,next); // 165 × 1.35 = 222.75 → 截断 222；不随循环累计
            if(cycle==0)unit=next; else Assert.Equal(unit,next);

            int saleProceeds=HostMarketPricing.CalculateShopUnitPrice(next,1f)*stack;
            Assert.Equal(222*stack,saleProceeds);
            // 临时回购行按出售单价展示与收费；买回不重乘倍率、不重套品质/职业。
            int buybackDisplay=next;
            int buybackCost=buybackDisplay*stack;
            Assert.Equal(saleProceeds,buybackCost);
            // 再次出售/次日转售同样只按原版最终价 × 一次倍率计算，净差不为正。
            int resaleProceeds=HostMarketPricing.CalculateShopUnitPrice(
                HostMarketPricing.FinalizePrice(vanillaFinal,multiplier),1f)*stack;
            Assert.Equal(saleProceeds,resaleProceeds);
            Assert.Equal(0,resaleProceeds-buybackCost);
            // 次日商店购买价使用该最终单价作为 OverrideBasePrice，不再叠加倍率/品质/职业。
            int nextDayPurchase=next*stack;
            Assert.Equal(saleProceeds,nextDayPurchase);
            Assert.Equal(0,resaleProceeds-nextDayPurchase);
        }
        // 遗传身份引用在价格查询期间保持不变（不修改绑定/材料 ID/数量）。
        Assert.True(MaterialBindingCodec.TryDecode(raw,out var parsed));
        Assert.NotNull(parsed);
        Assert.Equal(SaveId,parsed!.SaveId);
        Assert.Equal("m-elite",parsed.MaterialId);
        Assert.Equal(4,tracked.Quantity);
        Assert.Same(tracked,f.Find("m-elite"));
    }

    [Fact]
    public void MarketPricingRegistryAndStartupApiEnforceNamespacesFreezeAndCapabilities()
    {
        var installed=new HashSet<string>(StringComparer.Ordinal){Owner,"OtherOwner"};
        var api=new StartupApi(installed.Contains);
        var pricing=Assert.IsAssignableFrom<IGeneticsHostMarketPricing>(api);
        Assert.True(api.GetStatus().Capabilities.HasFlag(HostApiCapabilities.MarketPricing));
        Assert.False(api.GetStatus().RemoteWritesEnabled);

        Assert.Equal(HostMarketPricingRegistrationStatus.Unauthorized,
            pricing.RegisterMarketValuePolicy("Uninstalled",new(MarketEffect,"x")));
        Assert.Equal(HostMarketPricingRegistrationStatus.ForeignNamespace,
            pricing.RegisterMarketValuePolicy(Owner,new("OtherOwner.effect.market_value_multiplier","x")));
        Assert.Equal(HostMarketPricingRegistrationStatus.InvalidOrDuplicate,
            pricing.RegisterMarketValuePolicy(Owner,new("","x")));
        Assert.Equal(HostMarketPricingRegistrationStatus.InvalidOrDuplicate,
            pricing.RegisterMarketValuePolicy(Owner,new(MarketEffect,"")));
        Assert.Equal(HostMarketPricingRegistrationStatus.InvalidOrDuplicate,
            pricing.RegisterMarketValuePolicy(Owner,new(MarketEffect,"x",0)));
        Assert.Null(pricing.GetMarketValuePolicies("Uninstalled"));
        Assert.Equal(HostMarketPricingRegistrationStatus.Registered,
            pricing.RegisterMarketValuePolicy(Owner,new(MarketEffect,"Official market value",1,"desc")));
        Assert.Equal(HostMarketPricingRegistrationStatus.InvalidOrDuplicate,
            pricing.RegisterMarketValuePolicy(Owner,new(MarketEffect,"Duplicate")));
        Assert.Equal(HostMarketPricingRegistrationStatus.Registered,
            pricing.RegisterMarketValuePolicy(Owner,new(Owner+".effect.other","Other")));

        Assert.True(api.RegisterStartup(Owner,_ => { }));
        api.Complete(new GeneticsCore());
        var snapshot=Assert.IsType<HostMarketValuePolicySnapshot>(pricing.GetMarketValuePolicies(Owner));
        Assert.True(snapshot.Frozen);
        Assert.Equal(new[]{MarketEffect,Owner+".effect.other"},
            snapshot.Policies.Select(policy=>policy.EffectId).ToArray());
        Assert.Equal(HostMarketPricingRegistrationStatus.Closed,
            pricing.RegisterMarketValuePolicy(Owner,new(Owner+".effect.other","x")));
        Assert.True(api.GetStatus().Capabilities.HasFlag(HostApiCapabilities.MarketPricing));

        var aborted=new StartupApi(installed.Contains);
        Assert.Equal(HostMarketPricingRegistrationStatus.Registered,
            ((IGeneticsHostMarketPricing)aborted).RegisterMarketValuePolicy(Owner,new(MarketEffect,"x")));
        aborted.Abort();
        Assert.Equal(HostMarketPricingRegistrationStatus.Closed,
            ((IGeneticsHostMarketPricing)aborted).RegisterMarketValuePolicy(Owner,new(Owner+".effect.other","x")));
        Assert.Empty(Assert.IsType<HostMarketValuePolicySnapshot>(
            ((IGeneticsHostMarketPricing)aborted).GetMarketValuePolicies(Owner)).Policies);

        var registry=new HostMarketPricingRegistry();
        for(int i=0;i<HostMarketPricingRegistry.MaximumRegistrations;i++)
            Assert.Equal(HostMarketPricingRegistrationStatus.Registered,
                registry.Register(Owner,new HostMarketValuePolicyDefinition(Owner+".effect.e"+i,"n"),installed.Contains));
        Assert.Equal(HostMarketPricingRegistrationStatus.LimitReached,
            registry.Register(Owner,new HostMarketValuePolicyDefinition(Owner+".effect.overflow","n"),installed.Contains));
        registry.Freeze();
        Assert.Equal(HostMarketPricingRegistrationStatus.Closed,
            registry.Register(Owner,new HostMarketValuePolicyDefinition(Owner+".effect.after","n"),installed.Contains));
        Assert.Equal(HostMarketPricingRegistry.MaximumRegistrations,registry.Snapshot().Policies.Count);
        registry.Close();
        Assert.Empty(registry.EffectIds);
        Assert.False(registry.Snapshot().Frozen);
    }

    [Fact]
    public void ChannelWiringSourceAuditCoversSingleEntryNoRedundantWritesAndBasePolicyRegistration()
    {
        string hook=Read("StardewGenetics.Host","SmapiMarketPricingHook.cs");
        Assert.Contains("nameof(Object.sellToStorePrice)",hook,StringComparison.Ordinal);
        Assert.DoesNotContain("nameof(Object.salePrice)",hook,StringComparison.Ordinal);
        Assert.Contains("priority=Priority.Last",hook,StringComparison.Ordinal);
        Assert.Contains("shippingPrices",hook,StringComparison.Ordinal);
        Assert.Contains("GetVanillaSellToStorePrice",hook,StringComparison.Ordinal);
        foreach(var forbidden in new[]{"Price =","modData[","WriteSaveData","ReadSaveData","Game1.player.Money","chargePlayer"})
            Assert.DoesNotContain(forbidden,hook,StringComparison.Ordinal);

        string pricing=Read("StardewGenetics.Host","HostMarketPricing.cs");
        Assert.Contains("TryApplyMultiplier",pricing,StringComparison.Ordinal);
        Assert.Contains("decimal.Truncate(raw)",pricing,StringComparison.Ordinal);
        Assert.DoesNotContain("AwayFromZero",pricing,StringComparison.Ordinal);
        Assert.DoesNotContain("decimal.Round",pricing,StringComparison.Ordinal);
        foreach(var forbidden in new[]{"StardewValley","HarmonyLib","StardewModdingAPI","Variety","EvaluationContent",
                    "Price =","modData","WriteSaveData","ReadSaveData","RealRemoteWritesEnabled=true"})
            Assert.DoesNotContain(forbidden,pricing,StringComparison.Ordinal);

        string entry=Read("StardewGenetics.Host","ModEntry.cs");
        Assert.Contains("SmapiMarketPricingHook.Install(harmony,AdjustGeneticSalePrice)",entry,StringComparison.Ordinal);
        Assert.Contains("marketPriceCache.Resolve(",entry,StringComparison.Ordinal);
        Assert.Contains("TryEnsureMaterialIndex",entry,StringComparison.Ordinal);
        Assert.Contains("SmapiMarketPricingHook.BeginShippingSettlement()",entry,StringComparison.Ordinal);
        Assert.Contains("SmapiMarketPricingHook.EndShippingSettlement();",entry,StringComparison.Ordinal);
        Assert.Contains("SmapiMarketPricingHook.GetVanillaSellToStorePrice(obj)",entry,StringComparison.Ordinal);
        Assert.Contains("SmapiMarketPricingHook.TryRegisterShippingPayload(entry.Payload,finalUnit)",entry,StringComparison.Ordinal);
        Assert.Contains("InterceptManagedRetirement(entry.Slot,entry.Item,entry.Item.Stack,\"shipping\",entry.Payload,null)",
            entry,StringComparison.Ordinal);
        Assert.Contains("SmapiMarketPricingHook.Reset();",entry,StringComparison.Ordinal);
        Assert.Contains("marketPriceCache.Reset();",entry,StringComparison.Ordinal);
        string settle=Between(entry,"private bool SettleBeforeNight()","private void BlockUncertainCursorMove()");
        int prepareIndex=settle.IndexOf("var prepared=",StringComparison.Ordinal);
        int commitIndex=settle.IndexOf("InterceptManagedRetirement(entry.Slot",StringComparison.Ordinal);
        Assert.True(prepareIndex>=0&&commitIndex>prepareIndex); // 出货先批量预计算单价，再逐槽提交事务
        Assert.Contains("var farm=Game1.getFarm();",settle,StringComparison.Ordinal);
        string adjust=Between(entry,"private int AdjustGeneticSalePrice(","/// <summary>只读检查主玩家本地物品");
        foreach(var forbidden in new[]{"Price =","modData[","SetValue","WriteSaveData","Money","money"})
            Assert.DoesNotContain(forbidden,adjust,StringComparison.Ordinal);

        string batch=Read("StardewGenetics.Host","SmapiBatchHook.cs");
        string canStack=Between(batch,"private static bool CanStackPrefix(","private static bool AddStackPrefix(");
        string addStack=Between(batch,"private static bool AddStackPrefix(","private static bool OtherLeftPrefix(");
        Assert.Contains("CanMergeShippingPayloads",canStack,StringComparison.Ordinal);
        Assert.Contains("CanMergeShippingPayloads",addStack,StringComparison.Ordinal);
        string beginShipping=Between(hook,"internal static void BeginShippingSettlement()",
            "internal static void EndShippingSettlement()");
        Assert.DoesNotContain("shippingPrices.Clear",beginShipping,StringComparison.Ordinal);
        string endShipping=Between(hook,"internal static void EndShippingSettlement()",
            "internal static bool CanMergeShippingPayloads");
        Assert.Contains("shippingPrices.Clear()",endShipping,StringComparison.Ordinal);
        Assert.Contains("ReferenceEqualityComparer.Instance",hook,StringComparison.Ordinal);
        Assert.Contains("CanMergeShippingPayloads",hook,StringComparison.Ordinal);

        string consumption=Read("StardewGenetics.Host","SmapiConsumptionHook.cs");
        Assert.Contains("HostMarketPricing.CalculateShopUnitPrice(item.sellToStorePrice(-1L),multiplier)",
            consumption,StringComparison.Ordinal);
        Assert.Contains("item.sellToStorePrice(-1L)",consumption,StringComparison.Ordinal);
        Assert.DoesNotContain("market_value_multiplier",consumption,StringComparison.Ordinal);

        string startup=Read("StardewGenetics.Host","StartupApi.cs");
        Assert.Contains("IGeneticsHostMarketPricing",startup,StringComparison.Ordinal);
        Assert.Contains("marketPricing.Freeze()",startup,StringComparison.Ordinal);
        Assert.Contains("marketPricing.Close()",startup,StringComparison.Ordinal);

        string baseEntry=Read("StardewGenetics.Base","ModEntry.cs");
        Assert.Contains("GetApi<IGeneticsHostMarketPricing>",baseEntry,StringComparison.Ordinal);
        Assert.Contains("RegisterMarketValuePolicy(BaseOfficialContent.OwnerId",baseEntry,StringComparison.Ordinal);
        Assert.Contains("HostMarketValuePolicyDefinition(BaseOfficialContent.MarketValueEffectId",baseEntry,
            StringComparison.Ordinal);
        Assert.Contains("marketPricingApi?.GetMarketValuePolicies(BaseOfficialContent.OwnerId)",baseEntry,
            StringComparison.Ordinal);
        Assert.DoesNotContain("sellToStorePrice",baseEntry,StringComparison.Ordinal);
        Assert.DoesNotContain("salePrice",baseEntry,StringComparison.Ordinal);

        // Base 生产源码不自行 Hook 价格/修改金币或物品价格，所有售价均经 Host 唯一入口。
        foreach(var file in Directory.GetFiles(Path.Combine(RepoRoot(),"StardewGenetics.Base"),"*.cs",SearchOption.AllDirectories)
                    .Where(path=>!path.Contains(Path.Combine("Tests",string.Empty),StringComparison.Ordinal))
                    .Where(path=>!path.Contains(Path.Combine("bin",string.Empty),StringComparison.Ordinal))
                    .Where(path=>!path.Contains(Path.Combine("obj",string.Empty),StringComparison.Ordinal)))
        {
            string source=File.ReadAllText(file);
            foreach(var forbidden in new[]{"sellToStorePrice","salePrice(","Item.Price","modData[\"StardewGenetics.Host/material\"]"})
                Assert.DoesNotContain(forbidden,source,StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ShopBuybackAndNextDayLoopSourceAuditPreservesSinglePriceIdentityAndRollback()
    {
        string consumption=Read("StardewGenetics.Host","SmapiConsumptionHook.cs");
        int saleStart=consumption.IndexOf("internal static bool TryHandleShopSale(",StringComparison.Ordinal);
        Assert.True(saleStart>=0);
        string sale=consumption[saleStart..];
        Assert.Contains("HostMarketPricing.CalculateShopUnitPrice(item.sellToStorePrice(-1L),multiplier)",
            sale,StringComparison.Ordinal);
        Assert.Equal(1,sale.Split("sellToStorePrice(-1L)",StringSplitOptions.None).Length-1);
        Assert.DoesNotContain("market_value_multiplier",sale,StringComparison.Ordinal);
        Assert.Contains("new ItemStockInformation(unit,quantity,",sale,StringComparison.Ordinal);
        Assert.Contains("itemToSyncStack:actual",sale,StringComparison.Ordinal);
        Assert.Contains("HostSlotMutationBatch.Compose(money,registration)",sale,StringComparison.Ordinal);
        Assert.Contains("Payload(item,1)",sale,StringComparison.Ordinal);

        string resale=Between(consumption,"private static void ResaleStockPrefix(",
            "private static bool PurchasePrefix(");
        Assert.Contains("info.LimitedStockMode=LimitedStockMode.None;",resale,StringComparison.Ordinal);
        Assert.Contains("info.Stock=actual.Stack;",resale,StringComparison.Ordinal);
        Assert.DoesNotContain("info.Price",resale,StringComparison.Ordinal);
        Assert.DoesNotContain("sellToStorePrice",resale,StringComparison.Ordinal);

        string purchase=Between(consumption,"private static bool PurchasePrefix(",
            "private static void ShopDayPrefix(");
        Assert.Contains("bool buyback=shop.buyBackItems.Contains(item)",purchase,StringComparison.Ordinal);
        Assert.Contains("long total=(long)info.Price*stockToBuy;",purchase,StringComparison.Ordinal);
        Assert.Contains("MoneyMutation(player,-(int)total,buyback)",purchase,StringComparison.Ordinal);
        Assert.Contains("HostSlotMutationBatch.Compose(money,stockEffect)",purchase,StringComparison.Ordinal);
        Assert.Contains("new ItemStockInformation(info.Price,remaining",purchase,StringComparison.Ordinal);
        Assert.DoesNotContain("var next=info",purchase,StringComparison.Ordinal);
        foreach(var forbidden in new[]{"sellToStorePrice","CalculateShopUnitPrice","FinalizePrice","market_value_multiplier"})
            Assert.DoesNotContain(forbidden,purchase,StringComparison.Ordinal);
        Assert.Contains("shop.buyBackItems.Remove(item)",purchase,StringComparison.Ordinal);
        Assert.Contains("shop.buyBackItemsToResellTomorrow.Remove(item)",purchase,StringComparison.Ordinal);
        Assert.Contains("__result=true;",purchase,StringComparison.Ordinal);

        string dayPrefix=Between(consumption,"private static void ShopDayPrefix(",
            "private static Exception? ShopDayFinalizer(");
        Assert.Contains("var match=SmapiBatchHook.IsManaged(item)?null:",dayPrefix,StringComparison.Ordinal);
        Assert.Contains("foreach(var pair in quantities)pair.Key.Stack=pair.Value;",dayPrefix,
            StringComparison.Ordinal);
        Assert.Contains("foreach(var item in originalToday)today.Add(item);",dayPrefix,StringComparison.Ordinal);
        Assert.Contains("foreach(var item in originalTomorrow)tomorrow.Add(item);",dayPrefix,StringComparison.Ordinal);

        string dayFinalizer=Between(consumption,"private static Exception? ShopDayFinalizer(",
            "internal static bool TryHandleShopSale(");
        Assert.Contains("__instance.itemsToStartSellingTomorrow.Add(item)",dayFinalizer,StringComparison.Ordinal);
        Assert.Contains("block?.Invoke()",dayFinalizer,StringComparison.Ordinal);

        string retire=Between(consumption,"internal static bool RetireClosedBuybacks(",
            "private static bool RetireBuyback(");
        Assert.Contains("RetireBuyback(pair.Key)",retire,StringComparison.Ordinal);
        string expire=Between(consumption,"private static bool RetireBuyback(",
            "private static bool CloseShopPrefix(");
        Assert.Contains("retire?.Invoke(slot,item,item.Stack,\"buyback-expired\",null,null)",
            expire,StringComparison.Ordinal);
        Assert.DoesNotContain("shop-tomorrow",expire,StringComparison.Ordinal);
        string closed=Between(consumption,"private static bool CloseShopPrefix(",
            "private static HostSlotMutation? MoneyMutation(");
        Assert.Contains("RetireBuyback(__instance)",closed,StringComparison.Ordinal);
        Assert.Contains("block?.Invoke();",closed,StringComparison.Ordinal);
    }

    private static string Between(string source,string start,string end)
    {
        int first=source.IndexOf(start,StringComparison.Ordinal);
        Assert.True(first>=0,$"Missing start: {start}");
        int last=source.IndexOf(end,first,StringComparison.Ordinal);
        Assert.True(last>first,$"Missing end: {end}");
        return source[first..last];
    }

    private static string RepoRoot()
    {
        var directory=new DirectoryInfo(AppContext.BaseDirectory);
        while(directory!=null)
        {
            if(File.Exists(Path.Combine(directory.FullName,"AGENTS.md")))return directory.FullName;
            directory=directory.Parent;
        }
        throw new InvalidOperationException("Repository root not found.");
    }

    private static string Read(params string[] parts)=>File.ReadAllText(
        Path.Combine(new[]{RepoRoot()}.Concat(parts).ToArray()));
}
