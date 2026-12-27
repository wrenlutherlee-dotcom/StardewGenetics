using StardewGenetics.Core;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Operations;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Host;

namespace StardewGenetics.Tests;

/// <summary>B9.5 遗传产量与再生速度计算、确定性、事务边界、渠道共享语义与源码接线回归。</summary>
public sealed class B95HarvestTraitsTests
{
    private static readonly SchemaReference SchemaId=new("B95.schema",1);
    private const string Owner="B95.owner";
    private const string SpeciesId="B95.Crop";
    private const string SaveId="save-b95";
    private const string YieldEffect=Owner+".effect.yield_bonus";
    private const string RegrowthEffect=Owner+".effect.regrowth_speed";
    private const string MarketEffect=Owner+".effect.market_value_multiplier";
    private const string SeedItem="(O)950";
    private const string HarvestItem="(O)951";

    private sealed class Fixture
    {
        internal GeneticsCore Core {get;}
        internal CoreSaveState Save {get;}
        internal HashSet<string> YieldEffects {get;}=new(StringComparer.Ordinal){YieldEffect};
        internal HashSet<string> RegrowthEffects {get;}=new(StringComparer.Ordinal){RegrowthEffect};
        internal HashSet<string> MarketEffects {get;}=new(StringComparer.Ordinal){MarketEffect};
        internal CalculationRandom Random {get;}
        private int eventCounter;

        internal Fixture()
        {
            Core=new GeneticsCore();
            Assert.Empty(Core.Definitions.RegisterSchema(new GenomeSchema(SchemaId,
                new[]{new ChromosomeSpec(1,100),new ChromosomeSpec(2,100)},
                new[]{
                    new LocusSpec("GrowthRate",1,10,new[]{new AlleleSpec("A",1),new AlleleSpec("a",0)}),
                    new LocusSpec("Yield",1,20,new[]{new AlleleSpec("B",1),new AlleleSpec("b",0)}),
                    new LocusSpec("RegrowthRate",2,10,new[]{new AlleleSpec("R",1),new AlleleSpec("r",0)}),
                    new LocusSpec("MarketValue",2,20,new[]{new AlleleSpec("V",1),new AlleleSpec("v",0)})
                })));
            Assert.Empty(Core.Definitions.RegisterSpecies(new SpeciesDefinition(SpeciesId,SchemaId,2,
                new Dictionary<string,IReadOnlyList<string>>{
                    ["GrowthRate"]=new[]{"a","a"},["Yield"]=new[]{"b","b"},
                    ["RegrowthRate"]=new[]{"r","r"},["MarketValue"]=new[]{"v","v"}
                })
            {
                InitialPopulation=new[]{new InitialPopulationEntry(1,Genes(
                    "a","a","b","b","r","r","v","v"))}
            }));
            Assert.True(Core.Development.Register(new(SpeciesId,2,2,2,2,
                Array.Empty<string>(),Array.Empty<string>(),Array.Empty<string>())));
            AssertBindings(Core,SeedItem,MaterialRoles.Item);
            AssertBindings(Core,SeedItem,MaterialRoles.Seed);
            AssertBindings(Core,SeedItem,MaterialRoles.Plant);
            AssertBindings(Core,HarvestItem,MaterialRoles.Item);
            AssertBindings(Core,HarvestItem,MaterialRoles.Harvest);
            Assert.True(HostEffectContracts.Register(Core));
            Assert.True(Core.Phenotypes.Register(new(YieldEffect,EffectAggregation.Priority,0.0,10.0)));
            Assert.True(Core.Phenotypes.Register(new(RegrowthEffect,EffectAggregation.Priority,0.5,3.0)));
            Assert.True(Core.Phenotypes.Register(new(MarketEffect,EffectAggregation.Priority,0.8,1.5)));
            Assert.True(Core.Traits.Register(new TraitRule("B95.growth.basic",SchemaId,
                HostEffectContracts.GrowthSpeedEffectId,new[]{new AlleleCondition("GrowthRate","A",1)},0,
                NumericValue:1.12)));
            Assert.True(Core.Traits.Register(new TraitRule("B95.growth.major",SchemaId,
                HostEffectContracts.GrowthSpeedEffectId,new[]{new AlleleCondition("GrowthRate","A",2)},1,
                NumericValue:1.45)));
            Assert.True(Core.Traits.Register(new TraitRule("B95.yield.basic",SchemaId,YieldEffect,
                new[]{new AlleleCondition("Yield","B",1)},0,NumericValue:0.40)));
            Assert.True(Core.Traits.Register(new TraitRule("B95.yield.major",SchemaId,YieldEffect,
                new[]{new AlleleCondition("Yield","B",2)},1,NumericValue:1.10)));
            Assert.True(Core.Traits.Register(new TraitRule("B95.regrowth.basic",SchemaId,RegrowthEffect,
                new[]{new AlleleCondition("RegrowthRate","R",1)},0,NumericValue:1.12)));
            Assert.True(Core.Traits.Register(new TraitRule("B95.regrowth.major",SchemaId,RegrowthEffect,
                new[]{new AlleleCondition("RegrowthRate","R",2)},1,NumericValue:1.45)));
            Assert.True(Core.Traits.Register(new TraitRule("B95.market.basic",SchemaId,MarketEffect,
                new[]{new AlleleCondition("MarketValue","V",1)},0,NumericValue:1.10)));
            Assert.True(Core.Traits.Register(new TraitRule("B95.market.major",SchemaId,MarketEffect,
                new[]{new AlleleCondition("MarketValue","V",2)},1,NumericValue:1.35)));
            Core.FreezeRules();
            Save=Core.CreateSave(SaveId);
            Random=new CalculationRandom(Enumerable.Range(1,32).Select(i=>(byte)i).ToArray());
        }

        private static void AssertBindings(GeneticsCore core,string itemId,string role)=>
            Assert.True(core.Bindings.Register(new("stardew",itemId,role,SpeciesId)));

        internal static IReadOnlyDictionary<string,IReadOnlyList<string>> Genes(
            string g1,string g2,string y1,string y2,string r1,string r2,string v1,string v2)=>
            new Dictionary<string,IReadOnlyList<string>>(StringComparer.Ordinal)
            {
                ["GrowthRate"]=new[]{g1,g2},["Yield"]=new[]{y1,y2},
                ["RegrowthRate"]=new[]{r1,r2},["MarketValue"]=new[]{v1,v2}
            };

        internal GeneticRecord Record(string g1="a",string g2="a",string y1="b",string y2="b",
            string r1="r",string r2="r",string v1="v",string v2="v",
            GeneticMaterialKind kind=GeneticMaterialKind.Individual)
        {
            var chromosomes=kind==GeneticMaterialKind.Individual
                ?new Dictionary<int,int>{{1,2},{2,2}}
                :new Dictionary<int,int>();
            var genes=kind==GeneticMaterialKind.Individual
                ?Genes(g1,g2,y1,y2,r1,r2,v1,v2)
                :new Dictionary<string,IReadOnlyList<string>>(StringComparer.Ordinal);
            return new GeneticRecord(1,new GeneticMaterial(
                new GeneticIdentity(SpeciesId,SchemaId),kind,
                kind==GeneticMaterialKind.Individual?2:0,chromosomes,genes));
        }

        internal TrackedMaterial Track(string materialId,GeneticRecord record,int quantity=1,
            GeneticMaterialKind kind=GeneticMaterialKind.Individual)
        {
            var time=new GeneticTime("stardew:"+SaveId,++eventCounter);
            var tracked=Save.Lifecycle.Track(record,materialId,quantity,time,
                "created-"+materialId+"-"+eventCounter);
            return Save.Lifecycle.Find(materialId)??throw new InvalidOperationException("Material missing.");
        }

        internal HostHarvestTraitPlanner Planner(HashSet<string>? yield=null,
            HashSet<string>? regrowth=null)=>
            new(Core.Phenotypes,yield??YieldEffects,regrowth??RegrowthEffects,Random);

        internal HostHarvestTraitValues? Values(GeneticRecord record,HashSet<string>? yield=null,
            HashSet<string>? regrowth=null)=>
            HostHarvestTraits.Resolve(record,Core.Phenotypes,yield??YieldEffects,regrowth??RegrowthEffects);

        internal string Binding(string materialId)=>MaterialBindingCodec.Encode(new(1,SaveId,materialId));
        internal TrackedMaterial? Find(string id)=>Save.Lifecycle.Find(id);
        internal double? MarketMultiplier(string materialId)=>HostMarketPricing.ResolveMultiplier(
            Binding(materialId),HarvestItem,1,SaveId,Core.Bindings,Find,Core.Phenotypes,MarketEffects);
    }

    private static PhenotypeEffect Effect(string id,double? value,bool blocked=false)=>
        new(id,value,Array.Empty<string>(),blocked,Array.Empty<string>(),Array.Empty<string>());

    [Fact]
    public void OrdinaryMissingAndInvalidValuesKeepVanillaQuantityAndRegrowth()
    {
        Assert.Equal(3,HostHarvestTraits.CalculateYieldQuantity(3,999,null,null));
        Assert.Equal(3,HostHarvestTraits.CalculateYieldQuantity(3,999,0.0,()=>throw new InvalidOperationException()));
        Assert.Equal(3,HostHarvestTraits.CalculateYieldQuantity(3,999,-0.5,()=>throw new InvalidOperationException()));
        Assert.Equal(3,HostHarvestTraits.CalculateYieldQuantity(3,999,double.NaN,()=>0.0));
        Assert.Equal(3,HostHarvestTraits.CalculateYieldQuantity(3,999,double.PositiveInfinity,()=>0.0));
        Assert.Equal(3,HostHarvestTraits.CalculateYieldQuantity(3,999,double.NegativeInfinity,()=>0.0));
        Assert.Equal(3,HostHarvestTraits.CalculateYieldQuantity(3,999,double.MaxValue,()=>0.0));
        Assert.Equal(3,HostHarvestTraits.CalculateYieldQuantity(3,999,1e20,()=>0.0));
        Assert.Equal(3,HostHarvestTraits.CalculateYieldQuantity(3,int.MaxValue,1e9,()=>0.0));
        Assert.Equal(3,HostHarvestTraits.CalculateYieldQuantity(3,int.MaxValue,1001.0,()=>0.0));
        Assert.Equal(0,HostHarvestTraits.CalculateYieldQuantity(0,999,1.0,()=>0.0));
        Assert.Equal(5,HostHarvestTraits.CalculateYieldQuantity(5,3,1.0,()=>0.0));
        Assert.Equal(999,HostHarvestTraits.CalculateYieldQuantity(999,999,1.0,()=>0.0));
        // 异常概率返回值不产生非法/部分加成。
        Assert.Equal(1,HostHarvestTraits.CalculateYieldQuantity(1,999,0.4,()=>double.NaN));
        Assert.Equal(1,HostHarvestTraits.CalculateYieldQuantity(1,999,0.4,()=>1.0));
        Assert.Equal(1,HostHarvestTraits.CalculateYieldQuantity(1,999,0.4,()=>-0.1));

        Assert.Equal(4,HostHarvestTraits.CalculateRegrowthDays(4,null));
        Assert.Equal(-1,HostHarvestTraits.CalculateRegrowthDays(-1,1.5));
        Assert.Equal(0,HostHarvestTraits.CalculateRegrowthDays(0,1.5));
        foreach(double bad in new[]{0d,-1d,double.NaN,double.PositiveInfinity,double.NegativeInfinity,
                    double.Epsilon})
            Assert.Equal(4,HostHarvestTraits.CalculateRegrowthDays(4,bad));

        var ids=new HashSet<string>(StringComparer.Ordinal){YieldEffect,RegrowthEffect};
        Assert.Null(HostHarvestTraits.SelectYieldBonus(null,ids));
        Assert.Null(HostHarvestTraits.SelectYieldBonus(new[]{Effect(YieldEffect,0.4,blocked:true)},ids));
        Assert.Null(HostHarvestTraits.SelectYieldBonus(new[]{Effect(YieldEffect,null)},ids));
        Assert.Null(HostHarvestTraits.SelectYieldBonus(new[]{Effect(YieldEffect,double.NaN)},ids));
        Assert.Null(HostHarvestTraits.SelectYieldBonus(new[]{Effect(YieldEffect,-0.1)},ids));
        Assert.Null(HostHarvestTraits.SelectRegrowthSpeed(new[]{Effect(RegrowthEffect,0.0)},ids));
        Assert.Null(HostHarvestTraits.SelectRegrowthSpeed(new[]{Effect(RegrowthEffect,-1.0)},ids));
        Assert.Null(HostHarvestTraits.SelectRegrowthSpeed(new[]{Effect(RegrowthEffect,double.PositiveInfinity)},ids));
        Assert.Null(HostHarvestTraits.SelectRegrowthSpeed(
            new[]{Effect(RegrowthEffect,1.2),Effect(YieldEffect,0.1,blocked:false)},
            new HashSet<string>(StringComparer.Ordinal){RegrowthEffect,YieldEffect}));
        Assert.Equal(0.0,HostHarvestTraits.SelectYieldBonus(new[]{Effect(YieldEffect,0.0)},ids));
        Assert.Equal(1.45,HostHarvestTraits.SelectRegrowthSpeed(new[]{Effect(RegrowthEffect,1.45)},ids));

        var f=new Fixture();
        Assert.Null(f.Values(f.Record(),new HashSet<string>(StringComparer.Ordinal),new HashSet<string>(StringComparer.Ordinal)));
        Assert.Null(HostHarvestTraits.Resolve(null,f.Core.Phenotypes,f.YieldEffects,f.RegrowthEffects));
        Assert.Null(HostHarvestTraits.Resolve(f.Record(kind:GeneticMaterialKind.Gamete),
            f.Core.Phenotypes,f.YieldEffects,f.RegrowthEffects));
        Assert.Null(HostHarvestTraits.Resolve(f.Record(),null,f.YieldEffects,f.RegrowthEffects));
        var invalidFields=f.Record();
        var invalid=invalidFields with {Material=invalidFields.Material with {
            Genes=new Dictionary<string,IReadOnlyList<string>>(StringComparer.Ordinal){
                ["UnknownLocus"]=new[]{"x","x"}}}};
        Assert.Null(HostHarvestTraits.Resolve(invalid,f.Core.Phenotypes,f.YieldEffects,f.RegrowthEffects));
        var sparse=f.Record() with {Material=f.Record().Material with {
            Genes=new Dictionary<string,IReadOnlyList<string>>(StringComparer.Ordinal)}};
        var sparseValues=HostHarvestTraits.Resolve(sparse,f.Core.Phenotypes,f.YieldEffects,f.RegrowthEffects);
        Assert.NotNull(sparseValues);
        Assert.Null(sparseValues!.YieldBonus);
        Assert.Null(sparseValues.RegrowthSpeed);
    }

    [Fact]
    public void YieldBonusUsesIntegerPartGuaranteedAndFractionalRollOnce()
    {
        Assert.Equal(2,HostHarvestTraits.CalculateYieldQuantity(1,999,0.1,()=>0.099));
        Assert.Equal(1,HostHarvestTraits.CalculateYieldQuantity(1,999,0.1,()=>0.1));
        Assert.Equal(2,HostHarvestTraits.CalculateYieldQuantity(1,999,0.4,()=>0.399999));
        Assert.Equal(1,HostHarvestTraits.CalculateYieldQuantity(1,999,0.4,()=>0.4));
        Assert.Equal(5,HostHarvestTraits.CalculateYieldQuantity(4,999,1.0,()=>throw new InvalidOperationException()));
        Assert.Equal(6,HostHarvestTraits.CalculateYieldQuantity(4,999,1.1,()=>0.099));
        Assert.Equal(5,HostHarvestTraits.CalculateYieldQuantity(4,999,1.1,()=>0.1));
        Assert.Equal(5,HostHarvestTraits.CalculateYieldQuantity(2,999,2.25,()=>0.2));
        Assert.Equal(4,HostHarvestTraits.CalculateYieldQuantity(2,999,2.25,()=>0.3));
        // 原版数量修正已在 vanillaQuantity 内，额外产量不再按倍率重算原版结果。
        Assert.Equal(6,HostHarvestTraits.CalculateYieldQuantity(5,999,1.0,()=>0.99));
        int draws=0;
        Assert.Equal(5,HostHarvestTraits.CalculateYieldQuantity(4,999,1.0,()=>{draws++;return 0.0;}));
        Assert.Equal(0,draws);

        var f=new Fixture();
        var record=f.Record(y1:"B",y2:"b");
        var planner=f.Planner();
        var values=planner.Evaluate(record,SaveId,"m",0);
        Assert.Equal(0.4,values!.YieldBonus!.Value,10);
        int first=planner.ApplyYield(1,999,values,SaveId,"m",0);
        int second=planner.ApplyYield(1,999,values,SaveId,"m",0);
        Assert.Equal(first,second);
        var derived=HostHarvestTraitPlanner.CreateYieldRandom(f.Random,SaveId,"m",0);
        int expected=HostHarvestTraits.CalculateYieldQuantity(1,999,0.4,()=>derived.NextDouble());
        Assert.Equal(expected,first);
        Assert.Contains(first,new[]{1,2});
        // 周期/存档/材料任一身份变化均派生不同确定性随机序列；相同输入重试一致。
        var a=HostHarvestTraitPlanner.CreateYieldRandom(f.Random,SaveId,"m",0);
        var b=HostHarvestTraitPlanner.CreateYieldRandom(f.Random,SaveId,"m",0);
        Assert.Equal(a.NextDouble(),b.NextDouble());
        var differentCycle=HostHarvestTraitPlanner.CreateYieldRandom(f.Random,SaveId,"m",1);
        var differentMaterial=HostHarvestTraitPlanner.CreateYieldRandom(f.Random,SaveId,"m2",0);
        var differentSave=HostHarvestTraitPlanner.CreateYieldRandom(f.Random,"other-save","m",0);
        double baseRoll=HostHarvestTraitPlanner.CreateYieldRandom(f.Random,SaveId,"m",0).NextDouble();
        Assert.NotEqual(differentCycle.NextDouble(),baseRoll);
        Assert.NotEqual(differentMaterial.NextDouble(),baseRoll);
        Assert.NotEqual(differentSave.NextDouble(),baseRoll);
        // 无效随机上下文安全回退原版数量。
        Assert.Equal(3,planner.ApplyYield(3,999,values,SaveId,"m",-1));
        Assert.Equal(3,new HostHarvestTraitPlanner(f.Core.Phenotypes,f.YieldEffects,f.RegrowthEffects,null)
            .ApplyYield(3,999,values,SaveId,"m",0));
    }

    [Fact]
    public void RegrowthSpeedUsesSpeedDivisionRoundingAndMinimumOneDayWithoutAccumulation()
    {
        var cases=new (int Days,double Speed,int Expected)[]
        {
            (4,1.12,4),(4,1.45,3),(4,1.30,3),(4,1.50,3),(4,1.0,4),
            (4,0.8,5),(1,1.5,1),(2,1.5,1),(3,1.5,2),(5,1.12,4),
            (7,1.45,5),(100,1.5,67),(2,100.0,1),(4,double.MaxValue,1)
        };
        foreach(var item in cases)
            Assert.Equal(item.Expected,HostHarvestTraits.CalculateRegrowthDays(item.Days,item.Speed));

        var f=new Fixture();
        var basic=f.Record(r1:"R",r2:"r");
        var major=f.Record(r1:"R",r2:"R");
        var planner=f.Planner();
        var basicValues=planner.Evaluate(basic,SaveId,"m",0);
        var majorValues=planner.Evaluate(major,SaveId,"m",0);
        Assert.Equal(1.12,basicValues!.RegrowthSpeed!.Value,10);
        Assert.Equal(1.45,majorValues!.RegrowthSpeed!.Value,10);
        Assert.Equal(4,planner.ApplyRegrowth(4,basicValues));
        Assert.Equal(3,planner.ApplyRegrowth(4,majorValues));
        // 每次收获均从原版再生天数重新计算；不把上次已缩短天数再次相乘。
        int first=planner.ApplyRegrowth(4,majorValues);
        int second=planner.ApplyRegrowth(4,majorValues);
        Assert.Equal(first,second);
        Assert.Equal(3,first);
        Assert.Equal(2,HostHarvestTraits.CalculateRegrowthDays(first,1.45));
        // 一次性作物与无表达作物保持原版。
        var none=f.Record();
        var noneValues=planner.Evaluate(none,SaveId,"m",0);
        Assert.Null(noneValues?.RegrowthSpeed);
        Assert.Equal(4,planner.ApplyRegrowth(4,noneValues));
        Assert.Equal(-1,planner.ApplyRegrowth(-1,majorValues));
        Assert.Equal(0,planner.ApplyRegrowth(0,majorValues));
    }

    [Fact]
    public void GrowthSpeedAndRegrowthSpeedReadIndependentLifecycleEffects()
    {
        var f=new Fixture();
        var record=f.Record(g1:"A",g2:"A",r1:"R",r2:"R");
        var tracked=f.Track("m-growth",record);
        var growthPlan=new PhenotypeEffectPlanning(f.Core.Phenotypes,f.Core.Effects)
            .Plan("m-growth",GrowthActionSelection.Trigger,f.Find);
        Assert.NotNull(growthPlan);
        Assert.Equal(1.45,GrowthActionSelection.Select(growthPlan!));
        var values=f.Planner().Evaluate(record,SaveId,"m-growth",0);
        Assert.Equal(1.45,values!.RegrowthSpeed!.Value,10);
        Assert.Null(values.YieldBonus);

        var regrowthOnly=f.Track("m-regrowth",f.Record(g1:"a",g2:"a",r1:"R",r2:"R"));
        var growthPlanRegrowthOnly=new PhenotypeEffectPlanning(f.Core.Phenotypes,f.Core.Effects)
            .Plan("m-regrowth",GrowthActionSelection.Trigger,f.Find);
        Assert.Equal(1.0,GrowthActionSelection.Select(growthPlanRegrowthOnly!));
        Assert.Equal(1.45,f.Planner().Evaluate(regrowthOnly.Record,SaveId,"m-regrowth",0)!.RegrowthSpeed!.Value,10);

        var growthOnly=f.Track("m-growth-only",f.Record(g1:"A",g2:"A",r1:"r",r2:"r"));
        Assert.Equal(1.45,GrowthActionSelection.Select(new PhenotypeEffectPlanning(
            f.Core.Phenotypes,f.Core.Effects).Plan("m-growth-only",GrowthActionSelection.Trigger,f.Find)!));
        Assert.Null(f.Planner().Evaluate(growthOnly.Record,SaveId,"m-growth-only",0)?.RegrowthSpeed);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MultiOutputHarvestConservesDefinedOutputMaterialsAndIsIdempotent(bool regrows)
    {
        var f=new Fixture();
        var record=f.Record(g1:"a",g2:"a",y1:"B",y2:"B",r1:"R",r2:"R",v1:"V",v2:"V");
        f.Track("plant",record,1);
        var store=new InMemoryCoreTransactionStore(f.Save.Export(0));
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)=>
            f.Core.TryRestoreSave(SaveId,snapshot,out var state)?state:null;
        var plant=new InventoryAddress("stardew","field","0");
        var outputA=new InventoryAddress("stardew","player","1");
        var outputB=new InventoryAddress("stardew","ground","2");
        var revision=store.Read().Revision;
        var inventory=new GeneticInventorySnapshot("stardew",revision,new[]{new GeneticInventorySlot(plant,"plant",1)});
        var outputs=new[]{
            new HarvestOutputRequest(outputA,"out-a",1,999,2),
            new HarvestOutputRequest(outputB,"out-b",1,999,0)
        };
        string idA=HostHarvestPlanPreparation.DeriveOutputId(new byte[32],SaveId,"plant",0,2,0);
        string idB=HostHarvestPlanPreparation.DeriveOutputId(new byte[32],SaveId,"plant",0,2,1);
        Assert.Equal(idA,HostHarvestPlanPreparation.DeriveOutputId(new byte[32],SaveId,"plant",0,2,0));
        Assert.NotEqual(idA,idB);
        Assert.NotEqual(idA,HostHarvestPlanPreparation.DeriveOutputId(new byte[32],SaveId,"plant",1,2,0));

        var preparation=new HarvestPreparation(store,Restore,f.Core.Bindings);
        var intent=preparation.PrepareMany("rules",revision,inventory,plant,"stardew",SeedItem,HarvestItem,
            outputs,0,regrows,new GeneticTime("stardew:"+SaveId,2));
        Assert.NotNull(intent);
        Assert.Equal(regrows?2:3,intent!.Inventory.Changes.Count);
        var outputChanges=intent.Inventory.Changes.Where(change=>change.Before==null&&change.After!=null).ToArray();
        Assert.Equal(2,outputChanges.Length);
        Assert.Equal(2,outputChanges.Sum(change=>change.After!.Quantity));
        Assert.Equal(new int?[]{2,0},outputChanges.Select(change=>change.OutputQuality).ToArray());
        Assert.True(CoreSaveCodec.TryDecode(intent.Core.CandidateJson,out var candidateSnapshot));
        var candidate=Restore(candidateSnapshot!)!;
        Assert.Equal(regrows?"core.active":"core.consumed",candidate.Lifecycle.Find("plant")!.State);
        foreach(var change in outputChanges)
        {
            var material=candidate.Lifecycle.Find(change.After!.MaterialId)!;
            Assert.Equal("core.active",material.State);
            Assert.Equal(1,material.Quantity);
            Assert.Equal(record.Material.Genes["Yield"],material.Record.Material.Genes["Yield"]);
            Assert.Equal(record.Material.Genes["RegrowthRate"],material.Record.Material.Genes["RegrowthRate"]);
        }
        Assert.Equal(revision,store.Read().Revision);
        var core=new CoreTransactions(store,Restore);
        Assert.Equal(TransactionStatus.Committed,core.Commit(intent.Core).Status);
        Assert.Equal(TransactionStatus.Reused,core.Commit(intent.Core).Status);
        // 同周期重复准备被已有回执拒绝，不重复创建产物或再次提交再生。
        var retry=preparation.PrepareMany("rules",store.Read().Revision,
            new GeneticInventorySnapshot("stardew",store.Read().Revision,Array.Empty<GeneticInventorySlot>()),
            plant,"stardew",SeedItem,HarvestItem,outputs,0,regrows,new GeneticTime("stardew:"+SaveId,3));
        Assert.Null(retry);
        Assert.True(HarvestPreparation.HasAnyReceipt(store,"plant",0));
        Assert.Equal(regrows,HarvestPreparation.HasRegrowthReceipt(store,"plant",0));
    }

    [Fact]
    public void CombinedYieldRegrowthAndMarketValueShareOnePhenotypeAndStaySingleApplied()
    {
        var f=new Fixture();
        var record=f.Record(g1:"a",g2:"a",y1:"B",y2:"b",r1:"R",r2:"R",v1:"V",v2:"V");
        f.Track("m-combo",record);
        var planner=f.Planner();
        var values=planner.Evaluate(record,SaveId,"m-combo",0)!;
        Assert.Equal(0.4,values.YieldBonus!.Value,10);
        Assert.Equal(1.45,values.RegrowthSpeed!.Value,10);
        Assert.Equal(1.35,f.MarketMultiplier("m-combo")!.Value,10);

        int[] yields=Enumerable.Range(0,4)
            .Select(cycle=>planner.ApplyYield(1,999,values,SaveId,"m-combo",cycle)).ToArray();
        Assert.All(yields,yield=>Assert.Contains(yield,new[]{1,2}));
        int[] regrowth=Enumerable.Range(0,4)
            .Select(_=>planner.ApplyRegrowth(4,values)).ToArray();
        Assert.All(regrowth,days=>Assert.Equal(3,days));
        int[] prices=Enumerable.Range(0,4)
            .Select(_=>HostMarketPricing.FinalizePrice(100,f.MarketMultiplier("m-combo"))).ToArray();
        Assert.All(prices,price=>Assert.Equal(135,price));
        // 同一材料/周期重试结果一致，不同周期可再生新的概率结果但不会累计天数或价格倍率。
        Assert.Equal(planner.ApplyYield(1,999,values,SaveId,"m-combo",1),
            planner.ApplyYield(1,999,values,SaveId,"m-combo",1));
        Assert.All(yields,yield=>Assert.InRange(yield,1,2));
        Assert.Equal(3,HostHarvestTraits.CalculateRegrowthDays(4,1.45));
    }

    [Fact]
    public void SourceAuditCoversSingleApplicationChannelsContainerRegrowthAndPersistenceBoundaries()
    {
        string traits=Read("StardewGenetics.Host","HostHarvestTraits.cs");
        foreach(var forbidden in new[]{"StardewValley","HarmonyLib","StardewModdingAPI","modData",
                    "WriteSaveData","ReadSaveData","Game1","Money","Item.Price","Price ="})
            Assert.DoesNotContain(forbidden,traits,StringComparison.Ordinal);
        Assert.Contains("decimal.Truncate(expected)",traits,StringComparison.Ordinal);
        Assert.Contains("MaximumExpectedExtraYield=1000m",traits,StringComparison.Ordinal);
        Assert.Contains("MidpointRounding.AwayFromZero",traits,StringComparison.Ordinal);
        Assert.Contains("vanillaRegrowDays<=0",traits,StringComparison.Ordinal);
        Assert.Contains("Math.Max(1,rounded)",traits,StringComparison.Ordinal);

        string calculator=Read("StardewGenetics.Host","SmapiVanillaHarvestCalculator.cs");
        Assert.Contains("HostVanillaHarvestSideProducts.PrimaryQuantity",calculator,StringComparison.Ordinal);
        Assert.Contains("HostVanillaHarvestSideProducts.Roll",calculator,StringComparison.Ordinal);
        Assert.Contains("HostVanillaHarvestLuck.ShouldDouble",calculator,StringComparison.Ordinal);
        foreach(var forbidden in new[]{"yield_bonus","regrowth_speed","HostHarvestTraits","ApplyYield","RegrowthSpeed"})
            Assert.DoesNotContain(forbidden,calculator,StringComparison.Ordinal);

        string slots=Read("StardewGenetics.Host","SmapiHarvestSlotPreparation.cs");
        Assert.Contains("precomputedTraitValues??traitPlanner.Evaluate(resolved.Binding.Material.Record,saveId,materialId,cycle)",
            slots,StringComparison.Ordinal);
        Assert.Contains("var traitValues=proof.TraitValues;",slots,StringComparison.Ordinal);
        // 写入前复验已改为复用同次同步操作的观察，仅针对受影响槽位做物理重读；
        // Crop 仍经 RevalidateCrop 重新计算指纹，并继续复用 proof.TraitValues（不再重建 Observe）。
        Assert.Contains("if(!RevalidateCrop(proof,saveId,bindings,find))return false;",
            slots,StringComparison.Ordinal);
        Assert.Contains("if(!RevalidateOutputSlots(proof,saveId,find))return false;",
            slots,StringComparison.Ordinal);
        Assert.Contains("traitPlanner?.ApplyYield(harvest.Quantity,harvest.MaximumStackSize,traitValues",
            slots,StringComparison.Ordinal);
        Assert.Contains("HostHarvestTraits.ResolveRegrowthDays(vanillaRegrowDays",
            slots,StringComparison.Ordinal);
        Assert.DoesNotContain("traitPlanner?.ApplyRegrowth(vanillaRegrowDays,traitValues)",
            slots,StringComparison.Ordinal);
        Assert.Contains("int groundCount=junimo?0:groundRoute?quantity:Math.Max(0,quantity-1);",
            slots,StringComparison.Ordinal);
        Assert.Contains("JunimoHutEmptySlots(junimoHutOwner,quantity)",slots,StringComparison.Ordinal);
        Assert.Contains("HostPlantSite.IsPotDirt",slots,StringComparison.Ordinal);
        Assert.Contains("AdditionalOutputAddresses=outputAddresses.Skip(1).ToArray()",slots,StringComparison.Ordinal);
        Assert.Contains("OrdinarySideProductId=harvest.OrdinarySideProductId",slots,StringComparison.Ordinal);
        Assert.Contains("HarvestQuantity=quantity,HarvestQuality=harvest.Quality",slots,StringComparison.Ordinal);
        Assert.True(slots.IndexOf("traitPlanner?.ApplyYield(",StringComparison.Ordinal)<
            slots.IndexOf("var outputs=new List<SmapiHarvestOutputSlot>(quantity);",StringComparison.Ordinal));
        Assert.True(slots.IndexOf("HostHarvestTraits.ResolveRegrowthDays(vanillaRegrowDays",StringComparison.Ordinal)<
            slots.IndexOf("bool scythe=isForcedScytheHarvest",StringComparison.Ordinal));
        Assert.DoesNotContain("ApplyYield(quantity",slots,StringComparison.Ordinal);
        Assert.DoesNotContain("ApplyRegrowth(proof.RegrowDays",slots,StringComparison.Ordinal);

        string transaction=Read("StardewGenetics.Host","SmapiHarvestTransaction.cs");
        Assert.Contains("traitPlanner:traitPlanner",transaction,StringComparison.Ordinal);
        Assert.Contains("proof.OutputSlots.Select((slot,index)=>",transaction,StringComparison.Ordinal);
        Assert.Contains("DeriveOutputId(proof.Evidence.MaterialId,proof.Evidence.MaturityCycle,",
            transaction,StringComparison.Ordinal);
        Assert.Contains("proof.OutputSlots.Count,index)",transaction,StringComparison.Ordinal);
        Assert.Contains("ApplyVanillaHarvestFeedback(proof)",transaction,StringComparison.Ordinal);
        Assert.Contains("if(proof.OrdinarySideProductId is { } sideProductId)",transaction,StringComparison.Ordinal);
        Assert.DoesNotContain("gainExperience(0,(int)Math.Round(experience)*",transaction,StringComparison.Ordinal);
        Assert.DoesNotContain("Quantity*",transaction,StringComparison.Ordinal);

        string attempt=Read("StardewGenetics.Host","SmapiHarvestCropMutationAttempt.cs");
        Assert.Contains("proof.Crop.dayOfCurrentPhase.Value=proof.RegrowDays;",attempt,StringComparison.Ordinal);
        Assert.Contains("proof.Crop.fullyGrown.Value=before.FullyGrown;",attempt,StringComparison.Ordinal);
        Assert.Contains("proof.Crop.dayOfCurrentPhase.Value=before.DayOfCurrentPhase;",attempt,StringComparison.Ordinal);
        Assert.DoesNotContain("HostHarvestTraits",attempt,StringComparison.Ordinal);
        Assert.DoesNotContain("ApplyRegrowth",attempt,StringComparison.Ordinal);

        string growth=Read("StardewGenetics.Host","SmapiGrowthHook.cs");
        Assert.Contains("GrowthActionSelection.Select(plan)",growth,StringComparison.Ordinal);
        foreach(var forbidden in new[]{"regrowth_speed","RegrowDays","dayOfCurrentPhase","HostHarvestTraits"})
            Assert.DoesNotContain(forbidden,growth,StringComparison.Ordinal);
        string growthState=Read("StardewGenetics.Host","SmapiGrowthState.cs");
        Assert.DoesNotContain("regrow",growthState,StringComparison.OrdinalIgnoreCase);

        string hostEntry=Read("StardewGenetics.Host","ModEntry.cs");
        Assert.Contains("yieldBonusEffectIds=startup.YieldBonusEffectIds;",hostEntry,StringComparison.Ordinal);
        Assert.Contains("regrowthSpeedEffectIds=startup.RegrowthSpeedEffectIds;",hostEntry,StringComparison.Ordinal);
        Assert.Contains("yieldBonusEffectIds,regrowthSpeedEffectIds",hostEntry,StringComparison.Ordinal);
        string startup=Read("StardewGenetics.Host","StartupApi.cs");
        Assert.Contains("IGeneticsHostHarvestTraits",startup,StringComparison.Ordinal);
        Assert.Contains("harvestTraits.Freeze();",startup,StringComparison.Ordinal);
        Assert.Contains("harvestTraits.Close();",startup,StringComparison.Ordinal);
        string baseEntry=Read("StardewGenetics.Base","ModEntry.cs");
        Assert.Contains("GetApi<IGeneticsHostHarvestTraits>",baseEntry,StringComparison.Ordinal);
        Assert.Contains("BaseOfficialContent.YieldBonusEffectId",baseEntry,StringComparison.Ordinal);
        Assert.Contains("BaseOfficialContent.RegrowthSpeedEffectId",baseEntry,StringComparison.Ordinal);
        Assert.Contains("HostHarvestTraitKind.YieldBonus",baseEntry,StringComparison.Ordinal);
        Assert.Contains("HostHarvestTraitKind.RegrowthSpeed",baseEntry,StringComparison.Ordinal);
        Assert.Contains("harvestTraitsApi?.GetHarvestTraitPolicies(BaseOfficialContent.OwnerId)",baseEntry,StringComparison.Ordinal);
        Assert.DoesNotContain("regrowAfterHarvest",baseEntry,StringComparison.OrdinalIgnoreCase);
        string network=Read("StardewGenetics.Host","SmapiNetworkAdapter.cs");
        Assert.Contains("RealRemoteWritesEnabled=false",network,StringComparison.Ordinal);

        // 既有普通副产物与向日葵特殊语义未被修改（仅保留既有纯逻辑入口）。
        Assert.Equal(1,HostVanillaHarvestSideProducts.PrimaryQuantity("421",4));
        Assert.Equal("(O)178",HostVanillaHarvestSideProducts.Roll("262",()=>0.39));
        Assert.Null(HostVanillaHarvestSideProducts.Roll("421",()=>throw new InvalidOperationException()));
        Assert.True(HostVanillaHarvestLuck.ShouldDouble(false,0.1,()=>0.09));
        Assert.False(HostVanillaHarvestLuck.ShouldDouble(true,0.1,()=>0.09));
    }

    [Fact]
    public void SupplementalHarvestUsesCommittedSourceAndGenericItemIngressRatherThanModSpecificRolls()
    {
        string slots=Read("StardewGenetics.Host","SmapiHarvestSlotPreparation.cs");
        Assert.DoesNotContain("ExternalBonusQuantity",slots,StringComparison.Ordinal);
        string hook=Read("StardewGenetics.Host","SmapiPlantRemovalHook.cs");
        Assert.DoesNotContain("LevelUp",hook,StringComparison.Ordinal);
        Assert.Contains("SmapiHarvestSupplementHook.Begin",hook,StringComparison.Ordinal);
        Assert.Contains("SmapiHarvestSupplementHook.End",hook,StringComparison.Ordinal);
        string transaction=Read("StardewGenetics.Host","SmapiHarvestTransaction.cs");
        Assert.Contains("SmapiHarvestSupplementHook.MarkCommitted",transaction,StringComparison.Ordinal);
        Assert.True(transaction.IndexOf("if(status==JointCommitStatus.Committed)",StringComparison.Ordinal)<
            transaction.IndexOf("SmapiHarvestSupplementHook.MarkCommitted",StringComparison.Ordinal));
        Assert.DoesNotContain("extraYield",transaction,StringComparison.Ordinal);
        string supplement=Read("StardewGenetics.Host","SmapiHarvestSupplementHook.cs");
        Assert.Contains("ConditionalWeakTable<Item,Pending>",supplement,StringComparison.Ordinal);
        Assert.Contains("ConditionalWeakTable<Debris,Source>",supplement,StringComparison.Ordinal);
        Assert.Contains("!SmapiBatchHook.IsManaged(item)",supplement,StringComparison.Ordinal);
        Assert.Contains("source.CultivatedHarvests.ContainsKey",supplement,StringComparison.Ordinal);
        string ingress=Read("StardewGenetics.Host","SmapiInventoryAddHook.cs");
        Assert.Contains("SmapiHarvestSupplementHook.ObserveIncoming",ingress,StringComparison.Ordinal);
        string pickup=Read("StardewGenetics.Host","SmapiGroundPickupHook.cs");
        Assert.Contains("SmapiHarvestSupplementHook.BeginPickup",pickup,StringComparison.Ordinal);
        string bootstrap=Read("StardewGenetics.Host","SmapiFounderBootstrap.cs");
        Assert.Contains("HarvestPreparation.HasAnyReceipt",bootstrap,StringComparison.Ordinal);
        Assert.Contains("state.Lifecycle.Track(parent.Record with {MaterialId=null}",bootstrap,StringComparison.Ordinal);
        Assert.Contains("CreateTrackedFounder(state,observed.SpeciesId!",bootstrap,StringComparison.Ordinal);
        Assert.Contains("HostJointRecoveryJournal.IsUnifiedBindingInventoryOnly",bootstrap,StringComparison.Ordinal);
    }

    [Fact]
    public void UnifiedBindingRunsAtStableInventoryAndWorldBoundaries()
    {
        string host=Read("StardewGenetics.Host","ModEntry.cs");
        string bootstrap=Read("StardewGenetics.Host","SmapiFounderBootstrap.cs");
        Assert.Contains("IsUnstableInventoryMenu",host,StringComparison.Ordinal);
        Assert.DoesNotContain("source_fishingChest",host,StringComparison.Ordinal);
        Assert.Contains("includeWorld:true",host,StringComparison.Ordinal);
        Assert.Contains("EnsureMappedCropBeforeHarvest",host,StringComparison.Ordinal);
        Assert.Contains("FounderInventoryPlan.RegisterMany",bootstrap,StringComparison.Ordinal);
        Assert.Contains("IsEligibleMappedHarvest",bootstrap,StringComparison.Ordinal);
        Assert.Contains("PlainFounderChestSlots(player,includeUnbound:true)",bootstrap,StringComparison.Ordinal);
    }

    [Fact]
    public void SaveStagingAllowsPersistentManagedShippingBinItems()
    {
        string host=Read("StardewGenetics.Host","ModEntry.cs");
        int start=host.IndexOf("private void StageSave()",StringComparison.Ordinal);
        int end=host.IndexOf("private void FinishSave(",start,StringComparison.Ordinal);
        Assert.True(start>=0&&end>start);
        string stage=host[start..end];
        Assert.DoesNotContain("MainShipping(",stage,StringComparison.Ordinal);
        Assert.Contains("RetireClosedBuybacks()",stage,StringComparison.Ordinal);
        Assert.Contains("BuybackStocks().Any()",stage,StringComparison.Ordinal);
        Assert.Contains("Return the genetic cursor item to a backpack slot before saving.",stage,StringComparison.Ordinal);
        Assert.Contains("private bool SettleBeforeNight()",host,StringComparison.Ordinal);
        Assert.Contains("SmapiContainerDiscovery.ShippingSlots(Game1.player)",host,StringComparison.Ordinal);
    }

    [Fact]
    public void OrphanBindingAuditRunsAtWorldBoundariesBeforeNormalRegistration()
    {
        string host=Read("StardewGenetics.Host","ModEntry.cs");
        int pending=host.IndexOf("founderBootstrapPending=false;",StringComparison.Ordinal);
        int audit=host.IndexOf("founderBootstrap.RecoverOrphanedBindings(player)",StringComparison.Ordinal);
        int rebound=host.IndexOf("founderBootstrap.RecoverProvenBindings(player)",StringComparison.Ordinal);
        int register=host.IndexOf("var report=founderBootstrap.RegisterMappedPlayerItems(player,includeWorld:includeWorld)",
            StringComparison.Ordinal);
        Assert.True(pending>=0&&audit>pending&&rebound>audit&&register>rebound);
        Assert.Contains("(initialBootstrap||auditOrphans)&&recoveryJournal?.IntentCount==0",host,StringComparison.Ordinal);
        Assert.Contains("TryRegisterFounders(Game1.player,includeWorld:true,auditOrphans:true)",host,
            StringComparison.Ordinal);
        Assert.Contains("InvalidateMaterialInspectionCache();",host[audit..register],StringComparison.Ordinal);
        Assert.Contains("Original genotypes cannot be verified.",host[audit..register],StringComparison.Ordinal);
        Assert.Contains("Recovered {rebound.Registered} existing genetic material binding(s) from committed receipts",
            host[audit..register],StringComparison.Ordinal);
        string repair=Read("StardewGenetics.Host","HostOrphanBindingRepair.cs");
        Assert.Contains("OrphanBindingRepair=true",repair,StringComparison.Ordinal);
        Assert.Contains("host.orphan-binding-repair.v1",repair,StringComparison.Ordinal);
        Assert.Contains("TransactionStatus.Committed",repair,StringComparison.Ordinal);
        string bootstrap=Read("StardewGenetics.Host","SmapiFounderBootstrap.cs");
        Assert.Contains("core.material.binding.recovered",bootstrap,StringComparison.Ordinal);
        Assert.Contains("RecoverProvenBindings(Farmer player)",bootstrap,StringComparison.Ordinal);
        Assert.Contains("material.Quantity==target.Observed.Quantity",bootstrap,StringComparison.Ordinal);
        Assert.Contains("不为同物种同数量的未绑定实体生成新始祖",bootstrap,StringComparison.Ordinal);
        string bindingRecovery=Read("StardewGenetics.Host","HostBindingRecovery.cs");
        Assert.Contains("alreadyBound.Contains(evt.SubjectId)",bindingRecovery,StringComparison.Ordinal);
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
