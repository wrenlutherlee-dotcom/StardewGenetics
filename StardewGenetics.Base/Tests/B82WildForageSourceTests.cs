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

/// <summary>B8.2 野生种质来源映射契约：复用真实 Base 映射表/提供器与生产野生采集规划器。</summary>
public sealed class B82WildForageSourceTests
{
    private static readonly SchemaReference SchemaId=new("b82.base.schema",1);
    private const string SaveId="save-b82-base";
    private const string AdapterId="stardew.inventory";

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
        Assert.True(core.Bindings.Register(new("stardew","(O)472",MaterialRoles.Harvest,"Test.Parsnip")));
        Assert.True(core.Bindings.Register(new("stardew","(O)473",MaterialRoles.Item,"Test.Strawberry")));
        Assert.True(core.Bindings.Register(new("stardew","(O)473",MaterialRoles.Seed,"Test.Strawberry")));
        CoreFreeze(core);
        return core;
    }

    private static void CoreFreeze(GeneticsCore core)=>core.FreezeRules();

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

    private static HostWildForagePickupRequest Request(string itemId,string location)=>
        new()
        {
            SaveId=SaveId,AbsoluteDay=10,Time=new GeneticTime("stardew:"+SaveId,100600),
            PlayerContainerId="player:1",PlayerUniqueId=1,InventorySlotCount=1,
            HostReady=true,HostMainPlayer=true,LocationUniqueName=location,TileX=5,TileY=6,
            QualifiedItemId=itemId,
            ItemView=new HostStackView(true,"StardewValley.Object",itemId,"Forage",0,null,"",999,
                Array.Empty<KeyValuePair<string,string>>()),
            Quality=0,DesiredQuantity=1,
            InventorySlots=new[]{new HostWildForageInventorySlot
            {
                Address=new(AdapterId,"player:1","0"),Empty=true,MaterialId=null,Quantity=0,
                RuntimeStackCompatible=false,MaximumStackSize=999
            }}
        };

    private static HostWildForagePickupPlan Plan(GeneticsCore core,InMemoryCoreTransactionStore store,
        FounderSourceContentProvider provider,string itemId,string location)
    {
        var baseline=new GeneticInventorySnapshot(AdapterId,0,Array.Empty<GeneticInventorySlot>());
        byte[] secret=Enumerable.Range(1,32).Select(i=>(byte)i).ToArray();
        return HostWildForagePickupPlanner.Prepare(core,store,baseline,Array.Empty<ObservedInventorySlot>(),
            secret,Request(itemId,location),provider.Resolve);
    }

    private static string[] Genes(FixtureState fixture,HostWildForagePickupPlan plan)
    {
        Assert.Equal(HostWildForagePickupStatus.Prepared,plan.Status);
        Assert.True(CoreSaveCodec.TryDecode(plan.Prepared!.CandidateJson,out var snapshot));
        var record=fixture.Core.TryRestoreSave(SaveId,snapshot!,out var state)&&state!=null
            ?state.Lifecycle.Find(plan.MaterialId!)!.Record:null;
        Assert.NotNull(record);
        return record!.Material.Genes["A"].ToArray();
    }

    private sealed record FixtureState(GeneticsCore Core,InMemoryCoreTransactionStore Store,
        FounderSourceContentProvider Provider);

    private static FixtureState Fixture(bool invalidMapping=false,bool officialOnly=false)
    {
        var core=BuildCore();
        var packs=officialOnly
            ?WithOfficial()
            :invalidMapping
                ?WithOfficial(Pack("Example.InvalidWild",new[]{
                    Map("Test.Parsnip","stardew.wild","Forest","parsnip.heirloom"),
                    Map("Test.Parsnip","stardew.wild","Forest","parsnip.wild")
                }))
                :WithOfficial(Pack("Example.WildMappings",new[]{
                    Map("Test.Parsnip","stardew.wild","Forest","parsnip.heirloom"),
                    Map("Test.Parsnip","stardew.wild",null,"parsnip.wild")
                }));
        var provider=new FounderSourceContentProvider(()=>packs,()=>core.Query.GetCatalog());
        var store=new InMemoryCoreTransactionStore(core.CreateSave(SaveId).Export(0));
        return new(core,store,provider);
    }

    [Fact]
    public void BaseWildMappingsUseExactGenericInvalidLocationDefaultAndOfficialEmptyFallback()
    {
        var fixture=Fixture();
        var exact=Plan(fixture.Core,fixture.Store,fixture.Provider,"(O)472","Forest");
        Assert.Equal("parsnip.heirloom",exact.Population);
        Assert.Equal("Forest",exact.SourceId);
        Assert.Equal("stardew.wild",exact.SourceRequest!.SourceType);
        Assert.Equal(new[]{"A","A"},Genes(fixture,exact));

        var generic=Plan(fixture.Core,fixture.Store,fixture.Provider,"(O)472","Town");
        Assert.Equal("parsnip.wild",generic.Population);
        Assert.Equal("Town",generic.SourceId);
        Assert.Equal(new[]{"a","a"},Genes(fixture,generic));

        // 非法地点标识：Base 原始契约拒绝精确/非法标识，规划器不裁剪/不折叠，以 SourceId=null 仅命中通用映射。
        Assert.Equal(HostFounderSourceResolutionStatus.Failed,fixture.Provider.Resolve(
            new HostFounderSourceRequest("Test.Parsnip","stardew.wild","Forest/Deep")).Status);
        var normalizedGeneric=Plan(fixture.Core,fixture.Store,fixture.Provider,"(O)472","Forest/Deep");
        Assert.Equal("parsnip.wild",normalizedGeneric.Population);
        Assert.Null(normalizedGeneric.SourceId);
        Assert.Equal(new[]{"a","a"},Genes(fixture,normalizedGeneric));

        // 未配置物种专用野生映射：遵循既有默认初始群体，不套用其他物种映射。
        var defaultPlan=Plan(fixture.Core,fixture.Store,fixture.Provider,"(O)473","Forest");
        Assert.Equal(HostWildForagePickupStatus.Prepared,defaultPlan.Status);
        Assert.Null(defaultPlan.Population);
        Assert.Equal(new[]{"a","a"},Genes(fixture,defaultPlan));

        // 官方空 founder_sources.json 保持合法：无专用映射时走默认人口契约。
        var official=Fixture(officialOnly:true);
        Assert.True(official.Provider.WarmUp().IsTrusted);
        Assert.Empty(BaseFounderSourceContent.DefaultPack().FounderSourceMappings!);
        var fallback=Plan(official.Core,official.Store,official.Provider,"(O)472","Forest");
        Assert.Equal(HostWildForagePickupStatus.Prepared,fallback.Status);
        Assert.Null(fallback.Population);
        Assert.Equal(new[]{"A","A"},Genes(official,fallback));
    }

    [Fact]
    public void InvalidBaseWildMappingFailsClosedBeforeAnyCoreWrite()
    {
        var fixture=Fixture(invalidMapping:true);
        Assert.False(fixture.Provider.WarmUp().IsTrusted);
        Assert.Equal(HostFounderSourceResolutionStatus.Failed,
            fixture.Provider.Resolve(new HostFounderSourceRequest("Test.Parsnip","stardew.wild","Forest")).Status);
        var plan=Plan(fixture.Core,fixture.Store,fixture.Provider,"(O)472","Forest");
        Assert.Equal(HostWildForagePickupStatus.Rejected,plan.Status);
        Assert.Equal("founder-source-resolution-failed",plan.ErrorCode);
        Assert.Null(plan.Prepared);
        Assert.Null(plan.MaterialId);
        Assert.Null(plan.TransactionId);
        Assert.Equal(0L,fixture.Store.Read().Revision);
        Assert.Empty(fixture.Store.Export().Receipts);
    }
}
