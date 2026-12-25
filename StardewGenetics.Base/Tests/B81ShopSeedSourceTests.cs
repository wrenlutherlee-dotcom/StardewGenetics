using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

/// <summary>B8.1 商店种子来源映射契约：真实 Base 映射表/提供器与生产商店种子规划器联合验证。</summary>
public sealed class B81ShopSeedSourceTests
{
    private static readonly SchemaReference SchemaId=new("b81.base.schema",1);
    private const string SaveId="save-b81-base";

    private static GenomeSchema Schema()=>new(SchemaId,
        new[]{new ChromosomeSpec(1,100)},
        new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("A",1),new AlleleSpec("a",0)})});

    private static Dictionary<string,IReadOnlyList<string>> Genes(string allele)=>
        new(){["A"]=new[]{allele,allele}};

    private static SpeciesDefinition Species(string id,string defaultAllele,IReadOnlyList<string> populations)=>new(id,
        SchemaId,2,new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{defaultAllele,defaultAllele}})
    {
        InitialPopulation=new[]{new InitialPopulationEntry(1,Genes(defaultAllele))},
        FounderPopulations=populations.Select(name=>new FounderPopulationDefinition(name,
            WeightedGenotypes:new[]{new InitialPopulationEntry(1,Genes(
                name.EndsWith(".heirloom",StringComparison.Ordinal)?"A":"a"))})).ToArray()
    };

    private static GeneticsCore BuildCore()
    {
        var core=new GeneticsCore();
        Assert.Empty(core.Definitions.RegisterSchema(Schema()));
        Assert.Empty(core.Definitions.RegisterSpecies(Species("Test.Parsnip","A",
            new[]{"parsnip.wild","parsnip.heirloom"})));
        Assert.Empty(core.Definitions.RegisterSpecies(Species("Test.Strawberry","a",Array.Empty<string>())));
        Assert.True(core.Development.Register(new("Test.Parsnip",2,2,2,2,
            Array.Empty<string>(),Array.Empty<string>(),Array.Empty<string>())));
        Assert.True(core.Development.Register(new("Test.Strawberry",2,2,2,2,
            Array.Empty<string>(),Array.Empty<string>(),Array.Empty<string>())));
        Assert.True(core.Bindings.Register(new("stardew","(O)472",MaterialRoles.Item,"Test.Parsnip")));
        Assert.True(core.Bindings.Register(new("stardew","(O)472",MaterialRoles.Seed,"Test.Parsnip")));
        Assert.True(core.Bindings.Register(new("stardew","472",MaterialRoles.Plant,"Test.Parsnip")));
        Assert.True(core.Bindings.Register(new("stardew","(O)473",MaterialRoles.Item,"Test.Strawberry")));
        Assert.True(core.Bindings.Register(new("stardew","(O)473",MaterialRoles.Seed,"Test.Strawberry")));
        Assert.True(core.Bindings.Register(new("stardew","473",MaterialRoles.Plant,"Test.Strawberry")));
        core.FreezeRules();
        return core;
    }

    private static FounderSourceContentPack Pack(string owner,IEnumerable<FounderSourceMappingConfig> mappings)=>new()
    {
        FormatVersion=1,
        OwnerId=owner,
        Version="1.0.0",
        FounderSourceMappings=mappings.ToList()
    };

    private static FounderSourceMappingConfig Map(string species,string sourceType,string? sourceId,string population)
        =>new(){Species=species,SourceType=sourceType,SourceId=sourceId,Population=population};

    private static Dictionary<string,FounderSourceContentPack> WithOfficial(
        params FounderSourceContentPack[] packs)
    {
        var result=new Dictionary<string,FounderSourceContentPack>(StringComparer.Ordinal)
        {
            [BaseOfficialContent.OwnerId]=BaseFounderSourceContent.DefaultPack()
        };
        foreach(var pack in packs)result[pack.OwnerId!]=pack;
        return result;
    }

    private static HostShopSeedPurchaseRequest Request(string shopId,string itemId)=>new()
    {
        SaveId=SaveId,AbsoluteDay=10,Time=new GeneticTime("stardew:"+SaveId,100600),
        PlayerContainerId="player:1",PlayerUniqueId=1,TargetSlot=0,
        InventorySlotCount=36,TargetSlotEmpty=true,HostReady=true,HostMainPlayer=true,
        CanPurchaseAllowed=true,ShopId=shopId,QualifiedItemId=itemId,Category=-74,
        ItemStackPerSet=1,RequestedSets=1,MaxStackSize=999,MenuStock=int.MaxValue,
        UnitPrice=20,Money=500,SyncedStockAvailable=true
    };

    private static HostShopSeedPurchasePlan Plan(GeneticsCore core,InMemoryCoreTransactionStore store,
        FounderSourceContentProvider provider,string shopId,string itemId)
    {
        var baseline=new GeneticInventorySnapshot("stardew.inventory",0,Array.Empty<GeneticInventorySlot>());
        byte[] secret=Enumerable.Range(1,32).Select(i=>(byte)i).ToArray();
        return HostShopSeedPurchasePlanner.Prepare(core,store,baseline,Array.Empty<ObservedInventorySlot>(),
            secret,Request(shopId,itemId),_=>true,provider.Resolve);
    }

    private static string[] Genes(FixtureState fixture,HostShopSeedPurchasePlan plan)
    {
        Assert.Equal(HostShopSeedPurchaseStatus.Prepared,plan.Status);
        Assert.True(CoreSaveCodec.TryDecode(plan.Prepared!.CandidateJson,out var snapshot));
        var record=fixture.Core.TryRestoreSave(SaveId,snapshot!,out var state)&&state!=null
            ?state.Lifecycle.Find(plan.MaterialId!)!.Record:null;
        Assert.NotNull(record);
        return record!.Material.Genes["A"].ToArray();
    }

    private sealed record FixtureState(GeneticsCore Core,InMemoryCoreTransactionStore Store,
        FounderSourceContentProvider Provider);

    private static FixtureState Fixture(bool invalidMapping=false)
    {
        var core=BuildCore();
        var packs=invalidMapping
            ?WithOfficial(Pack("Example.InvalidShop",new[]{
                Map("Test.Parsnip","stardew.shop","SeedShop","parsnip.heirloom"),
                Map("Test.Parsnip","stardew.shop","SeedShop","parsnip.wild")
            }))
            :WithOfficial(Pack("Example.ShopMappings",new[]{
                Map("Test.Parsnip","stardew.shop","SeedShop","parsnip.heirloom"),
                Map("Test.Parsnip","stardew.shop",null,"parsnip.wild")
            }));
        var provider=new FounderSourceContentProvider(()=>packs,()=>core.Query.GetCatalog());
        var store=new InMemoryCoreTransactionStore(core.CreateSave(SaveId).Export(0));
        return new(core,store,provider);
    }

    [Fact]
    public void BaseShopMappingsUseExactGenericNormalizedGenericAndDefaultThroughProductionPlanner()
    {
        var fixture=Fixture();
        var exact=Plan(fixture.Core,fixture.Store,fixture.Provider,"SeedShop","(O)472");
        Assert.Equal("parsnip.heirloom",exact.Population);
        Assert.Equal("SeedShop",exact.SourceId);
        Assert.Equal(new[]{"A","A"},Genes(fixture,exact));

        // 有效但未精确映射的 ShopId 仍可按通用映射命中，并保持来源标识用于事务语义。
        var generic=Plan(fixture.Core,fixture.Store,fixture.Provider,"Joja","(O)472");
        Assert.Equal("parsnip.wild",generic.Population);
        Assert.Equal("Joja",generic.SourceId);
        Assert.Equal(new[]{"a","a"},Genes(fixture,generic));
        Assert.Equal("parsnip.wild",fixture.Provider.Resolve(
            new HostFounderSourceRequest("Test.Parsnip","stardew.shop","Joja")).Population);

        // 非法 ShopId：Base 原始契约拒绝伪造精确/非法来源；生产规划器不裁剪、不折叠，只以 null 标识走通用映射。
        Assert.Equal(HostFounderSourceResolutionStatus.Failed,fixture.Provider.Resolve(
            new HostFounderSourceRequest("Test.Parsnip","stardew.shop"," SeedShop ")).Status);
        var normalizedGeneric=Plan(fixture.Core,fixture.Store,fixture.Provider," SeedShop ","(O)472");
        Assert.Equal("parsnip.wild",normalizedGeneric.Population);
        Assert.Null(normalizedGeneric.SourceId);
        Assert.Equal(new[]{"a","a"},Genes(fixture,normalizedGeneric));

        // 缺少映射正常走默认初始群体，不静默套用其他物种或此商店精确映射。
        var defaultPlan=Plan(fixture.Core,fixture.Store,fixture.Provider,"SeedShop","(O)473");
        Assert.Equal(HostShopSeedPurchaseStatus.Prepared,defaultPlan.Status);
        Assert.Null(defaultPlan.Population);
        Assert.Equal(new[]{"a","a"},Genes(fixture,defaultPlan));
    }

    [Fact]
    public void InvalidBaseShopMappingFailsClosedBeforeAnyChargeOrPreparation()
    {
        var fixture=Fixture(invalidMapping:true);
        Assert.False(fixture.Provider.WarmUp().IsTrusted);
        Assert.Equal(HostFounderSourceResolutionStatus.Failed,
            fixture.Provider.Resolve(new HostFounderSourceRequest("Test.Parsnip","stardew.shop","SeedShop")).Status);
        var plan=Plan(fixture.Core,fixture.Store,fixture.Provider,"SeedShop","(O)472");
        Assert.Equal(HostShopSeedPurchaseStatus.Rejected,plan.Status);
        Assert.Equal("founder-source-resolution-failed",plan.ErrorCode);
        Assert.Null(plan.Prepared);
        Assert.Null(plan.MaterialId);
        Assert.Null(plan.TransactionId);
        Assert.Equal(0L,fixture.Store.Read().Revision);
        Assert.Empty(fixture.Store.Export().Receipts);
    }

    [Fact]
    public void BaseProviderReturnsLegacyShopVariantChancesOnlyForShopSources()
    {
        var fixture=Fixture();
        double? Chance(string shopId)=>fixture.Provider.Resolve(
            new HostFounderSourceRequest("Test.Parsnip","stardew.shop",shopId)).ShopVariantChance;
        Assert.Equal(1.0/300.0,Chance("SeedShop")!.Value,12);
        Assert.Equal(1.0/500.0,Chance("Joja")!.Value,12);
        Assert.Equal(0.25,Chance("Traveler")!.Value,12);
        Assert.Equal(1.0/400.0,Chance("SomeOtherGoldShop")!.Value,12);
        // 非法 ShopId 在来源解析本身失败，不会伪造精确来源；正常规划器归一化为 null 后走默认 1/400。
        Assert.Equal(HostFounderSourceResolutionStatus.Failed,
            fixture.Provider.Resolve(new HostFounderSourceRequest("Test.Parsnip","stardew.shop"," SeedShop ")).Status);
        Assert.Null(fixture.Provider.Resolve(new HostFounderSourceRequest("Test.Parsnip","stardew.wild",null))
            .ShopVariantChance);
    }
}
