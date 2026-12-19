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

/// <summary>B8.3 特殊获取渠道来源映射契约：复用真实 Base 映射资产与生产特殊订单/邮件附件规划器。</summary>
public sealed class B83SpecialAcquisitionSourceTests
{
    private static readonly SchemaReference SchemaId=new("b83.base.schema",1);
    private const string SaveId="save-b83-base";
    private const string AdapterId="stardew.inventory";
    private const string PlayerContainer="player:1";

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
        Assert.True(core.Bindings.Register(new("stardew","(O)473",MaterialRoles.Item,"Test.Strawberry")));
        Assert.True(core.Bindings.Register(new("stardew","(O)473",MaterialRoles.Seed,"Test.Strawberry")));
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

    private static HostStackView View(string itemId)=>new(true,"StardewValley.Object",itemId,"Seed",
        0,null,"",999,Array.Empty<KeyValuePair<string,string>>());

    private static HostSpecialOrderRewardRequest QuestRequest(string orderKey,string itemId)=>new()
    {
        SaveId=SaveId,AbsoluteDay=10,Time=new GeneticTime("stardew:"+SaveId,100600),
        PlayerContainerId=PlayerContainer,PlayerUniqueId=1,InventorySlotCount=1,
        HostReady=true,HostMainPlayer=true,OrderKey=orderKey,GenerationSeed=321,RewardIndex=0,
        QualifiedItemId=itemId,Category=-74,Quantity=1,ItemView=View(itemId),
        InventorySlots=new[]{new HostSpecialOrderRewardInventorySlot
        {
            Address=new(AdapterId,PlayerContainer,"0"),Empty=true,MaterialId=null,Quantity=0,
            RuntimeStackCompatible=false,MaximumStackSize=999
        }}
    };

    private static HostMailAttachmentRequest MailRequest(string mailId,string itemId)=>new()
    {
        SaveId=SaveId,AbsoluteDay=10,Time=new GeneticTime("stardew:"+SaveId,100600),
        PlayerContainerId=PlayerContainer,PlayerUniqueId=1,InventorySlotCount=1,
        HostReady=true,HostMainPlayer=true,MailId=mailId,QualifiedItemId=itemId,Category=-74,
        Quantity=1,ItemView=View(itemId),
        InventorySlots=new[]{new HostMailAttachmentInventorySlot
        {
            Address=new(AdapterId,PlayerContainer,"0"),Empty=true,MaterialId=null,Quantity=0,
            RuntimeStackCompatible=false,MaximumStackSize=999
        }}
    };

    private static HostSpecialOrderRewardPlan PlanQuest(GeneticsCore core,InMemoryCoreTransactionStore store,
        FounderSourceContentProvider provider,string orderKey,string itemId)
    {
        var baseline=new GeneticInventorySnapshot(AdapterId,0,Array.Empty<GeneticInventorySlot>());
        byte[] secret=Enumerable.Range(1,32).Select(i=>(byte)i).ToArray();
        return HostSpecialOrderRewardPlanner.Prepare(core,store,baseline,Array.Empty<ObservedInventorySlot>(),
            secret,QuestRequest(orderKey,itemId),provider.Resolve);
    }

    private static HostMailAttachmentPlan PlanMail(GeneticsCore core,InMemoryCoreTransactionStore store,
        FounderSourceContentProvider provider,string mailId,string itemId)
    {
        var baseline=new GeneticInventorySnapshot(AdapterId,0,Array.Empty<GeneticInventorySlot>());
        byte[] secret=Enumerable.Range(1,32).Select(i=>(byte)i).ToArray();
        return HostMailAttachmentPlanner.Prepare(core,store,baseline,Array.Empty<ObservedInventorySlot>(),
            secret,MailRequest(mailId,itemId),provider.Resolve);
    }

    private static string[] QuestGenes(FixtureState fixture,HostSpecialOrderRewardPlan plan)
    {
        Assert.Equal(HostSpecialOrderRewardStatus.Prepared,plan.Status);
        Assert.True(CoreSaveCodec.TryDecode(plan.Prepared!.CandidateJson,out var snapshot));
        var record=fixture.Core.TryRestoreSave(SaveId,snapshot!,out var state)&&state!=null
            ?state.Lifecycle.Find(plan.MaterialId!)!.Record:null;
        Assert.NotNull(record);
        return record!.Material.Genes["A"].ToArray();
    }

    private static string[] MailGenes(FixtureState fixture,HostMailAttachmentPlan plan)
    {
        Assert.Equal(HostMailAttachmentStatus.Prepared,plan.Status);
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
                ?WithOfficial(
                    Pack("Example.InvalidQuest",new[]{
                        Map("Test.Parsnip","stardew.quest","OrderA","parsnip.heirloom"),
                        Map("Test.Parsnip","stardew.quest","OrderA","parsnip.wild")
                    }),
                    Pack("Example.InvalidMail",new[]{
                        Map("Test.Parsnip","stardew.mail","MailA","parsnip.heirloom"),
                        Map("Test.Parsnip","stardew.mail","MailA","parsnip.wild")
                    }))
                :WithOfficial(
                    Pack("Example.QuestMappings",new[]{
                        Map("Test.Parsnip","stardew.quest","OrderA","parsnip.heirloom"),
                        Map("Test.Parsnip","stardew.quest",null,"parsnip.wild")
                    }),
                    Pack("Example.MailMappings",new[]{
                        Map("Test.Parsnip","stardew.mail","MailA","parsnip.heirloom"),
                        Map("Test.Parsnip","stardew.mail",null,"parsnip.wild")
                    }));
        var provider=new FounderSourceContentProvider(()=>packs,()=>core.Query.GetCatalog());
        var store=new InMemoryCoreTransactionStore(core.CreateSave(SaveId).Export(0));
        return new(core,store,provider);
    }

    [Fact]
    public void BaseQuestAndMailMappingsUseExactGenericInvalidIdentifierDefaultAndOfficialEmptyFallback()
    {
        var fixture=Fixture();
        var exactQuest=PlanQuest(fixture.Core,fixture.Store,fixture.Provider,"OrderA","(O)472");
        Assert.Equal("parsnip.heirloom",exactQuest.Population);
        Assert.Equal("OrderA",exactQuest.SourceId);
        Assert.Equal("stardew.quest",exactQuest.SourceRequest!.SourceType);
        Assert.Equal(new[]{"A","A"},QuestGenes(fixture,exactQuest));

        var genericQuest=PlanQuest(fixture.Core,fixture.Store,fixture.Provider,"OrderB","(O)472");
        Assert.Equal("parsnip.wild",genericQuest.Population);
        Assert.Equal("OrderB",genericQuest.SourceId);
        Assert.Equal(new[]{"a","a"},QuestGenes(fixture,genericQuest));

        // 非法标识不裁剪/不折叠，仅以 null 标识命中通用映射。
        Assert.Equal(HostFounderSourceResolutionStatus.Failed,fixture.Provider.Resolve(
            new HostFounderSourceRequest("Test.Parsnip","stardew.quest"," OrderA ")).Status);
        var invalidQuest=PlanQuest(fixture.Core,fixture.Store,fixture.Provider," OrderA ","(O)472");
        Assert.Equal("parsnip.wild",invalidQuest.Population);
        Assert.Null(invalidQuest.SourceId);
        Assert.Equal(new[]{"a","a"},QuestGenes(fixture,invalidQuest));

        var defaultQuest=PlanQuest(fixture.Core,fixture.Store,fixture.Provider,"OrderA","(O)473");
        Assert.Equal(HostSpecialOrderRewardStatus.Prepared,defaultQuest.Status);
        Assert.Null(defaultQuest.Population);
        Assert.Equal(new[]{"a","a"},QuestGenes(fixture,defaultQuest));

        var exactMail=PlanMail(fixture.Core,fixture.Store,fixture.Provider,"MailA","(O)472");
        Assert.Equal("parsnip.heirloom",exactMail.Population);
        Assert.Equal("MailA",exactMail.SourceId);
        Assert.Equal("stardew.mail",exactMail.SourceRequest!.SourceType);
        Assert.Equal(new[]{"A","A"},MailGenes(fixture,exactMail));

        var genericMail=PlanMail(fixture.Core,fixture.Store,fixture.Provider,"MailB","(O)472");
        Assert.Equal("parsnip.wild",genericMail.Population);
        Assert.Equal("MailB",genericMail.SourceId);
        Assert.Equal(new[]{"a","a"},MailGenes(fixture,genericMail));

        Assert.Equal(HostFounderSourceResolutionStatus.Failed,fixture.Provider.Resolve(
            new HostFounderSourceRequest("Test.Parsnip","stardew.mail","MailA ")).Status);
        var invalidMail=PlanMail(fixture.Core,fixture.Store,fixture.Provider,"MailA ","(O)472");
        Assert.Equal("parsnip.wild",invalidMail.Population);
        Assert.Null(invalidMail.SourceId);
        Assert.Equal(new[]{"a","a"},MailGenes(fixture,invalidMail));

        var defaultMail=PlanMail(fixture.Core,fixture.Store,fixture.Provider,"MailA","(O)473");
        Assert.Equal(HostMailAttachmentStatus.Prepared,defaultMail.Status);
        Assert.Null(defaultMail.Population);
        Assert.Equal(new[]{"a","a"},MailGenes(fixture,defaultMail));

        var official=Fixture(officialOnly:true);
        Assert.True(official.Provider.WarmUp().IsTrusted);
        Assert.Empty(BaseFounderSourceContent.DefaultPack().FounderSourceMappings!);
        var officialQuest=PlanQuest(official.Core,official.Store,official.Provider,"OrderA","(O)472");
        Assert.Equal(HostSpecialOrderRewardStatus.Prepared,officialQuest.Status);
        Assert.Null(officialQuest.Population);
        Assert.Equal(new[]{"A","A"},QuestGenes(official,officialQuest));
        var officialMail=PlanMail(official.Core,official.Store,official.Provider,"MailA","(O)472");
        Assert.Equal(HostMailAttachmentStatus.Prepared,officialMail.Status);
        Assert.Null(officialMail.Population);
        Assert.Equal(new[]{"A","A"},MailGenes(official,officialMail));
    }

    [Fact]
    public void InvalidBaseQuestAndMailMappingsFailClosedBeforeAnyCoreWrite()
    {
        var fixture=Fixture(invalidMapping:true);
        Assert.False(fixture.Provider.WarmUp().IsTrusted);
        Assert.Equal(HostFounderSourceResolutionStatus.Failed,
            fixture.Provider.Resolve(new HostFounderSourceRequest("Test.Parsnip","stardew.quest","OrderA")).Status);
        var questPlan=PlanQuest(fixture.Core,fixture.Store,fixture.Provider,"OrderA","(O)472");
        Assert.Equal(HostSpecialOrderRewardStatus.Rejected,questPlan.Status);
        Assert.Equal("founder-source-resolution-failed",questPlan.ErrorCode);
        Assert.Null(questPlan.Prepared);
        Assert.Null(questPlan.MaterialId);
        Assert.Null(questPlan.TransactionId);
        Assert.Equal(0L,fixture.Store.Read().Revision);
        Assert.Empty(fixture.Store.Export().Receipts);

        var mailPlan=PlanMail(fixture.Core,fixture.Store,fixture.Provider,"MailA","(O)472");
        Assert.Equal(HostMailAttachmentStatus.Rejected,mailPlan.Status);
        Assert.Equal("founder-source-resolution-failed",mailPlan.ErrorCode);
        Assert.Null(mailPlan.Prepared);
        Assert.Null(mailPlan.MaterialId);
        Assert.Null(mailPlan.TransactionId);
        Assert.Equal(0L,fixture.Store.Read().Revision);
        Assert.Empty(fixture.Store.Export().Receipts);
    }
}
