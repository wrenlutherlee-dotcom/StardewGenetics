using StardewGenetics.Core.Api;
using StardewGenetics.Core.Content;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

public sealed class X03FounderSourceTests
{
    private static readonly SchemaReference SchemaId=new("x03.base.schema",1);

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

    private static string BaseDirectory()=>Path.Combine(RepoRoot(),"StardewGenetics.Base");

    private static GenomeSchema Schema()=>new(SchemaId,
        new[]{new ChromosomeSpec(1,100)},
        new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("A",1),new AlleleSpec("a",0)})});

    private static Dictionary<string,IReadOnlyList<string>> Genes(string allele)=>
        new(){["A"]=new[]{allele,allele}};

    private static SpeciesDefinition Species(string id,IReadOnlyList<string> populations)=>new(id,SchemaId,2,
        new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"A","A"}})
    {
        InitialPopulation=new[]{new InitialPopulationEntry(1,Genes("A"))},
        FounderPopulations=populations.Select(name=>new FounderPopulationDefinition(name,
            WeightedGenotypes:new[]{new InitialPopulationEntry(1,Genes("a"))})).ToArray()
    };

    private static (GeneticsCore Core, GeneticsCatalog Catalog) BuildCatalog()
    {
        var core=new GeneticsCore();
        Assert.Empty(core.Definitions.RegisterSchema(Schema()));
        Assert.Empty(core.Definitions.RegisterSpecies(Species("Test.Parsnip",
            new[]{"parsnip.wild","parsnip.heirloom"})));
        Assert.Empty(core.Definitions.RegisterSpecies(Species("Test.Strawberry",new[]{"strawberry.wild"})));
        core.FreezeRules();
        return (core,core.Query.GetCatalog());
    }

    private static FounderSourceContentPack Pack(string owner,IEnumerable<FounderSourceMappingConfig> mappings,
        string version="1.0.0")=>new()
    {
        FormatVersion=1,
        OwnerId=owner,
        Version=version,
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

    [Fact]
    public void SourceMappingsResolveExactThenGenericWithSpeciesIsolationAndCustomTypes()
    {
        var (_,catalog)=BuildCatalog();
        var thirdParty=Pack("Example.ThirdParty",new[]{
            Map("Test.Parsnip","Wild",null,"parsnip.wild"),
            Map("Test.Parsnip","NpcGift",null,"parsnip.wild"),
            Map("Test.Parsnip","NpcGift","Evelyn","parsnip.heirloom"),
            Map("Test.Strawberry","Wild",null,"strawberry.wild"),
            Map("Test.Parsnip","Custom.Source-Type","festival.2026","parsnip.heirloom")
        });
        var validation=FounderSourceContentValidator.Validate(WithOfficial(thirdParty),catalog);
        Assert.True(validation.IsTrusted);
        Assert.Empty(validation.Diagnostics);
        var table=Assert.IsType<FounderSourceMappingTable>(validation.Table);
        Assert.Equal(5,table.Count);

        Assert.Equal("parsnip.heirloom",table.Resolve("Test.Parsnip","NpcGift","Evelyn").Population);
        Assert.Equal("parsnip.wild",table.Resolve("Test.Parsnip","NpcGift","Unknown").Population);
        Assert.Equal("parsnip.wild",table.Resolve("Test.Parsnip","Wild",null).Population);
        Assert.Equal("parsnip.wild",table.Resolve("Test.Parsnip","Wild","Evelyn").Population);
        Assert.Equal("parsnip.heirloom",
            table.Resolve("Test.Parsnip","Custom.Source-Type","festival.2026").Population);
        Assert.Equal(HostFounderSourceResolutionStatus.Default,
            table.Resolve("Test.Parsnip","Unmapped",null).Status);
        // 物种隔离：另一物种不命中已声明映射，且仅解析自身声明。
        Assert.Equal(HostFounderSourceResolutionStatus.Default,
            table.Resolve("Test.Strawberry","NpcGift","Evelyn").Status);
        Assert.Equal("strawberry.wild",table.Resolve("Test.Strawberry","Wild",null).Population);
        // 非法/空白标识不作为有效匹配，也不会回退成通用或默认。
        Assert.Equal(HostFounderSourceResolutionStatus.Failed,
            table.Resolve("Test.Parsnip","Wild"," ").Status);
        Assert.Equal(HostFounderSourceResolutionStatus.Failed,
            table.Resolve("Test.Parsnip","bad type",null).Status);
    }

    [Fact]
    public void DuplicateKeysAcrossPacksAndInvalidReferencesRejectWholeMappingSet()
    {
        var (_,catalog)=BuildCatalog();
        static FounderSourceMappingConfig M(string species,string sourceType,string? sourceId,string population)
            =>new(){Species=species,SourceType=sourceType,SourceId=sourceId,Population=population};

        var duplicateSamePack=FounderSourceContentValidator.Validate(WithOfficial(Pack("Example.Dup",new[]{
            M("Test.Parsnip","Wild",null,"parsnip.wild"),
            M("Test.Parsnip","Wild",null,"parsnip.heirloom")
        })),catalog);
        Assert.False(duplicateSamePack.IsTrusted);
        Assert.Null(duplicateSamePack.Table);
        Assert.Contains(duplicateSamePack.Diagnostics,text=>text.Contains("duplicates founder source mapping key",
            StringComparison.Ordinal));

        var duplicateCrossPack=FounderSourceContentValidator.Validate(WithOfficial(
            Pack("Example.A",new[]{M("Test.Parsnip","NpcGift","Evelyn","parsnip.wild")}),
            Pack("Example.B",new[]{M("Test.Parsnip","NpcGift","Evelyn","parsnip.heirloom")})),catalog);
        Assert.False(duplicateCrossPack.IsTrusted);
        Assert.Null(duplicateCrossPack.Table);
        Assert.Contains(duplicateCrossPack.Diagnostics,text=>
            text.Contains("duplicates founder source mapping key",StringComparison.Ordinal)&&
            text.Contains("Example.A",StringComparison.Ordinal));

        var invalidCases=new (string Name, FounderSourceMappingConfig Entry)[]
        {
            ("unknown-species",M("Missing.Species","Wild",null,"parsnip.wild")),
            ("unknown-population",M("Test.Parsnip","Wild",null,"missing.population")),
            ("cross-species-population",M("Test.Parsnip","Wild",null,"strawberry.wild")),
            ("empty-source-type",M("Test.Parsnip","",null,"parsnip.wild")),
            ("space-source-type",M("Test.Parsnip"," ",null,"parsnip.wild")),
            ("invalid-source-type",M("Test.Parsnip","bad type",null,"parsnip.wild")),
            ("empty-source-id",M("Test.Parsnip","Wild","","parsnip.wild")),
            ("space-source-id",M("Test.Parsnip","Wild"," ","parsnip.wild")),
            ("missing-species",M("","Wild",null,"parsnip.wild"))
        };
        foreach(var (name,entry) in invalidCases)
        {
            var validEntry=M("Test.Parsnip","Wild",null,"parsnip.wild");
            var validation=FounderSourceContentValidator.Validate(WithOfficial(Pack("Example."+name,new[]{
                validEntry,entry
            })),catalog);
            Assert.False(validation.IsTrusted,name);
            Assert.True(validation.Table==null,name);
            Assert.NotEmpty(validation.Diagnostics);
            Assert.True(validation.Diagnostics.Any(text=>
                text.Contains("FounderSourceMappings[1]",StringComparison.Ordinal)||
                text.Contains("FounderSourceMappings[0]",StringComparison.Ordinal)),name);
        }

        // 非法配置即使包含合法映射也不得部分生效：提供器对所有来源请求返回 Failed。
        var invalidPack=Pack("Example.Broken",new[]{
            M("Test.Parsnip","Wild",null,"parsnip.wild"),
            M("Test.Parsnip","Wild",null,"parsnip.heirloom")
        });
        var provider=new FounderSourceContentProvider(()=>WithOfficial(invalidPack),()=>catalog);
        Assert.Equal(HostFounderSourceResolutionStatus.Failed,
            provider.Resolve(new HostFounderSourceRequest("Test.Parsnip","Wild")).Status);
        Assert.False(provider.WarmUp().IsTrusted);

        var missingOfficial=FounderSourceContentValidator.Validate(new Dictionary<string,FounderSourceContentPack>
        {
            ["Example.Only"]=Pack("Example.Only",new[]{M("Test.Parsnip","Wild",null,"parsnip.wild")})
        },catalog);
        Assert.False(missingOfficial.IsTrusted);
        Assert.Contains(missingOfficial.Diagnostics,text=>text.Contains("Official Base",StringComparison.Ordinal));
    }

    [Fact]
    public void MalformedContentPacksAreRejectedWithDiagnosticsAndNoPartialTable()
    {
        var (_,catalog)=BuildCatalog();
        var valid=Pack("Example.Valid",new[]{Map("Test.Parsnip","Wild",null,"parsnip.wild")});
        var wrongVersion=Pack("Example.WrongVersion",new[]{Map("Test.Parsnip","Wild",null,"parsnip.wild")},"1.0.0");
        wrongVersion.FormatVersion=2;
        var keyMismatch=Pack("Example.Other",new[]{Map("Test.Parsnip","Wild",null,"parsnip.wild")});
        var unknownFields=Pack("Example.UnknownFields",new[]{Map("Test.Parsnip","Wild",null,"parsnip.wild")});
        unknownFields.Additional=new Dictionary<string,System.Text.Json.JsonElement>
        {
            ["Unexpected"]=System.Text.Json.JsonDocument.Parse("true").RootElement
        };
        var nullMappings=Pack("Example.NullMappings",Array.Empty<FounderSourceMappingConfig>());
        nullMappings.FounderSourceMappings=null;
        var entryUnknown=Pack("Example.EntryUnknown",new[]{Map("Test.Parsnip","Wild",null,"parsnip.wild")});
        entryUnknown.FounderSourceMappings![0].Additional=new Dictionary<string,System.Text.Json.JsonElement>
        {
            ["Extra"]=System.Text.Json.JsonDocument.Parse("1").RootElement
        };
        foreach(var (name,bad) in new (string,FounderSourceContentPack)[]{
            ("version",wrongVersion),("key",keyMismatch),("unknown",unknownFields),
            ("null-mappings",nullMappings),("entry-unknown",entryUnknown)
        })
        {
            var packs=WithOfficial(valid);
            packs[name=="key"?"Example.Key":bad.OwnerId!]=bad;
            var result=FounderSourceContentValidator.Validate(packs,catalog);
            Assert.False(result.IsTrusted,name);
            Assert.True(result.Table==null,name);
            Assert.NotEmpty(result.Diagnostics);
            Assert.Contains(result.Diagnostics,text=>text.Contains(name=="version"?"Unsupported FormatVersion":
                name=="key"?"does not match OwnerId":name=="unknown"?"Unknown fields":
                name=="null-mappings"?"FounderSourceMappings is required":"unknown fields",StringComparison.Ordinal));
        }
        var invalidNull=FounderSourceContentValidator.Validate(new Dictionary<string,FounderSourceContentPack>
        {
            [BaseOfficialContent.OwnerId]=null!
        },catalog);
        Assert.False(invalidNull.IsTrusted);
        Assert.Null(invalidNull.Table);
        Assert.Contains(invalidNull.Diagnostics,text=>text.Contains("null",StringComparison.OrdinalIgnoreCase));
        var noCatalog=FounderSourceContentValidator.Validate(WithOfficial(valid),null);
        Assert.False(noCatalog.IsTrusted);
        Assert.Contains(noCatalog.Diagnostics,text=>text.Contains("catalog",StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ProviderValidatesAfterCatalogFreezeCachesAndRefreshesOnInvalidation()
    {
        var (_,catalog)=BuildCatalog();
        bool catalogReady=false;
        int loads=0;
        var asset=WithOfficial(Pack("Example.ThirdParty",new[]{
            Map("Test.Parsnip","Wild",null,"parsnip.wild")
        }));
        var warnings=new List<string>();
        var provider=new FounderSourceContentProvider(
            ()=>{loads++;return asset;},
            ()=>catalogReady?catalog:null,
            message=>warnings.Add(message));

        // 最终物种/群体目录尚未冻结时不得发布映射。
        var before=provider.WarmUp();
        Assert.False(before.IsTrusted);
        Assert.False(provider.IsCached);
        Assert.Equal(0,loads);
        Assert.Equal(HostFounderSourceResolutionStatus.Failed,
            provider.Resolve(new HostFounderSourceRequest("Test.Parsnip","Wild")).Status);
        Assert.Contains(warnings,message=>message.Contains("catalog is unavailable",StringComparison.OrdinalIgnoreCase));

        catalogReady=true;
        var ready=provider.WarmUp();
        Assert.True(ready.IsTrusted);
        Assert.True(provider.IsCached);
        Assert.Equal(1,loads);
        Assert.Equal("parsnip.wild",
            provider.Resolve(new HostFounderSourceRequest("Test.Parsnip","Wild")).Population);
        Assert.Equal(HostFounderSourceResolutionStatus.Default,
            provider.Resolve(new HostFounderSourceRequest("Test.Parsnip","Unmapped")).Status);
        Assert.Equal(HostFounderSourceResolutionStatus.Failed,
            provider.Resolve(new HostFounderSourceRequest("Test.Parsnip","Wild"," ")).Status);
        Assert.Equal(HostFounderSourceResolutionStatus.Failed,
            provider.Resolve(null!).Status);

        // 缓存期间保持旧版本；失效后重新读取并重校验，新映射生效。
        asset=WithOfficial(Pack("Example.ThirdParty",new[]{
            Map("Test.Parsnip","Wild",null,"parsnip.heirloom")
        }));
        Assert.Equal("parsnip.wild",
            provider.Resolve(new HostFounderSourceRequest("Test.Parsnip","Wild")).Population);
        Assert.Equal(1,loads);
        Assert.True(provider.Invalidate());
        Assert.False(provider.IsCached);
        Assert.Equal("parsnip.heirloom",
            provider.Resolve(new HostFounderSourceRequest("Test.Parsnip","Wild")).Population);
        Assert.Equal(2,loads);

        // 失效后读到非法映射：整组不可信，来源解析明确失败且无部分映射。
        asset=WithOfficial(Pack("Example.ThirdParty",new[]{
            Map("Test.Parsnip","Wild",null,"parsnip.heirloom"),
            Map("Test.Parsnip","Wild",null,"parsnip.wild")
        }));
        provider.Invalidate();
        var invalid=provider.WarmUp();
        Assert.False(invalid.IsTrusted);
        Assert.True(provider.IsCached);
        Assert.Equal(HostFounderSourceResolutionStatus.Failed,
            provider.Resolve(new HostFounderSourceRequest("Test.Parsnip","Wild")).Status);
        Assert.Contains(warnings,message=>message.Contains("duplicates founder source mapping key",StringComparison.Ordinal));

        // 加载异常同样 fail-closed 并记录诊断。
        provider.Invalidate();
        var throwing=new FounderSourceContentProvider(
            ()=>throw new InvalidDataException("broken"),
            ()=>catalog,
            message=>warnings.Add(message));
        Assert.Equal(HostFounderSourceResolutionStatus.Failed,
            throwing.Resolve(new HostFounderSourceRequest("Test.Parsnip","Wild")).Status);
        Assert.Contains(warnings,message=>message.Contains("load failed",StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void FailedMappingsAndResolverFailuresIsolateDefaultExplicitPathsAndRecoverAfterInvalidation()
    {
        var (core,catalog)=BuildCatalog();
        Assert.True(core.Definitions.TryGetSpecies("Test.Parsnip",out var parsnip));
        var warnings=new List<string>();
        bool catalogReady=true;
        string mode="invalid";
        int loads=0;
        int resolverCalls=0;
        var provider=new FounderSourceContentProvider(
            ()=>{
                loads++;
                if(mode=="load-failure")throw new InvalidDataException("broken asset");
                return mode=="invalid"
                    ?WithOfficial(Pack("Example.Broken",new[]{
                        Map("Test.Parsnip","Wild",null,"parsnip.wild"),
                        Map("Test.Parsnip","Wild",null,"parsnip.heirloom")}))
                    :WithOfficial(Pack("Example.ThirdParty",new[]{
                        Map("Test.Parsnip","Wild",null,"parsnip.heirloom")}));
            },
            ()=>catalogReady?catalog:null,
            message=>warnings.Add(message));
        HostFounderSourceResolution Resolve(HostFounderSourceRequest request)
        {
            resolverCalls++;
            return provider.Resolve(request);
        }
        var source=new HostFounderSourceRequest("Test.Parsnip","Wild");
        void AssertDefaultAndExplicitUnaffected(
            Func<HostFounderSourceRequest,HostFounderSourceResolution> resolver,Action<int> assertCalls)
        {
            int before=resolverCalls;
            Assert.True(HostFounderCandidateSelection.TryResolveInitializationPopulation(
                parsnip,null,null,resolver,out var defaultPopulation,out var defaultError));
            Assert.Null(defaultPopulation);
            Assert.Null(defaultError);
            Assert.True(HostFounderCandidateSelection.TryResolveInitializationPopulation(
                parsnip,"parsnip.heirloom",source,resolver,out var explicitPopulation,out var explicitError));
            Assert.Equal("parsnip.heirloom",explicitPopulation);
            Assert.Null(explicitError);
            Assert.False(HostFounderCandidateSelection.TryResolveInitializationPopulation(
                parsnip,"missing",source,resolver,out _,out var invalidError));
            Assert.Equal("founder-population-unknown",invalidError);
            assertCalls(before);
        }

        // 非法第三方映射整组不可信：来源请求失败，普通无来源/合法显式群体不受影响且不调用解析器。
        Assert.Equal(HostFounderSourceResolutionStatus.Failed,provider.Resolve(source).Status);
        Assert.Equal(HostFounderSourceResolutionStatus.Failed,
            provider.Resolve(new HostFounderSourceRequest("Test.Parsnip","Unmapped")).Status);
        AssertDefaultAndExplicitUnaffected(Resolve,before=>Assert.Equal(before,resolverCalls));

        // 解析器异常：仅来源请求 fail-closed；默认与合法显式群体调用不触达解析器。
        int throwingCalls=0;
        HostFounderSourceResolution Throwing(HostFounderSourceRequest request)
        {
            throwingCalls++;
            throw new InvalidOperationException("resolver boom");
        }
        AssertDefaultAndExplicitUnaffected(Throwing,_=>Assert.Equal(0,throwingCalls));
        Assert.False(HostFounderCandidateSelection.TryResolveInitializationPopulation(
            parsnip,null,source,Throwing,out _,out var thrownError));
        Assert.Equal("founder-source-resolution-failed",thrownError);
        Assert.Equal(1,throwingCalls);

        // 修正映射配置并触发资产失效后，缓存清除且来源映射能力恢复。
        mode="valid";
        Assert.Equal(1,loads);
        Assert.True(provider.Invalidate());
        Assert.Equal("parsnip.heirloom",provider.Resolve(source).Population);
        Assert.True(HostFounderCandidateSelection.TryResolveInitializationPopulation(
            parsnip,null,source,Resolve,out var recovered,out var recoveredError));
        Assert.Equal("parsnip.heirloom",recovered);
        Assert.Null(recoveredError);

        // 资产加载失败同样隔离并缓存诊断；失效后修正可恢复。
        mode="load-failure";
        Assert.True(provider.Invalidate());
        Assert.Equal(HostFounderSourceResolutionStatus.Failed,provider.Resolve(source).Status);
        Assert.Contains(warnings,message=>message.Contains("load failed",StringComparison.OrdinalIgnoreCase));
        AssertDefaultAndExplicitUnaffected(Resolve,before=>Assert.Equal(before,resolverCalls));
        mode="valid";
        provider.Invalidate();
        Assert.Equal("parsnip.heirloom",provider.Resolve(source).Population);

        // 目录未冻结时来源映射不可用；默认/显式路径不受影响，目录就绪后无需失效即可恢复。
        catalogReady=false;
        provider.Invalidate();
        Assert.Equal(HostFounderSourceResolutionStatus.Failed,provider.Resolve(source).Status);
        AssertDefaultAndExplicitUnaffected(Resolve,before=>Assert.Equal(before,resolverCalls));
        catalogReady=true;
        Assert.True(HostFounderCandidateSelection.TryResolveInitializationPopulation(
            parsnip,null,source,Resolve,out var afterFreeze,out var afterFreezeError));
        Assert.Equal("parsnip.heirloom",afterFreeze);
        Assert.Null(afterFreezeError);
    }

    [Fact]
    public void OfficialSourceAssetCarriesValidatedChannelMappingsAndStaysIndependentOfGeneticContent()
    {
        string officialJson=File.ReadAllText(Path.Combine(BaseDirectory(),"assets","genetics.json"));
        var loaded=ContentPackLoader.Load(new[]{new ContentPackSource(BaseOfficialContent.OwnerId,officialJson)});
        Assert.Empty(loaded.Errors);
        var core=Assert.IsType<GeneticsCore>(loaded.Core);
        Assert.True(HostEffectContracts.Register(core));
        core.FreezeRules();
        string fingerprintBefore=core.EffectiveRuleFingerprint!;

        var official=BaseFounderSourceContent.LoadAsset(BaseDirectory());
        var pack=Assert.Single(official).Value;
        Assert.Equal(BaseOfficialContent.OwnerId,pack.OwnerId);
        Assert.Equal(1,pack.FormatVersion);
        Assert.NotNull(pack.FounderSourceMappings);
        Assert.Equal(51,pack.FounderSourceMappings!.Count);
        var validation=FounderSourceContentValidator.Validate(official,core.Query.GetCatalog());
        Assert.True(validation.IsTrusted);
        Assert.Empty(validation.Diagnostics);
        var table=Assert.IsType<FounderSourceMappingTable>(validation.Table);
        Assert.Equal(51,table.Count);
        Assert.Equal(BaseOfficialContent.ParsnipHeirloomPopulationId,
            table.Resolve(BaseOfficialContent.SpeciesIdFor("parsnip"),"stardew.shop","SeedShop").Population);
        Assert.Equal(BaseOfficialContent.ParsnipWildPopulationId,
            table.Resolve(BaseOfficialContent.SpeciesIdFor("parsnip"),"stardew.shop","Festival_NightMarket_MagicBoat_Day1").Population);
        Assert.Equal(BaseOfficialContent.GrapeCommercialPopulationId,
            table.Resolve(BaseOfficialContent.SpeciesIdFor("grape"),"stardew.shop","SeedShop").Population);
        Assert.Equal(BaseOfficialContent.GrapeEfficiencyPopulationId,
            table.Resolve(BaseOfficialContent.SpeciesIdFor("grape"),"stardew.shop","Joja").Population);
        Assert.Equal(BaseOfficialContent.GrapeMuscatPopulationId,
            table.Resolve(BaseOfficialContent.SpeciesIdFor("grape"),"stardew.shop","Festival_NightMarket_MagicBoat_Day3").Population);
        Assert.Equal(BaseOfficialContent.GrapeWildPopulationId,
            table.Resolve(BaseOfficialContent.SpeciesIdFor("grape"),"stardew.wild","Backwoods").Population);
        Assert.Equal(BaseOfficialContent.StrawberrySpecialPopulationId,
            table.Resolve(BaseOfficialContent.SpeciesIdFor("strawberry"),"stardew.shop","Festival_EggFestival_Pierre").Population);
        Assert.Equal(BaseOfficialContent.SweetGemBerryRarePopulationId,
            table.Resolve(BaseOfficialContent.SpeciesIdFor("sweet_gem_berry"),"stardew.shop","Traveler").Population);
        Assert.Equal(BaseOfficialContent.CoffeeBeanRarePopulationId,
            table.Resolve(BaseOfficialContent.SpeciesIdFor("coffee_bean"),"stardew.shop","Traveler").Population);
        Assert.Equal(BaseOfficialContent.CropPopulationIdFor("starfruit","desert"),
            table.Resolve(BaseOfficialContent.SpeciesIdFor("starfruit"),"stardew.shop","Sandy").Population);
        Assert.Equal(BaseOfficialContent.WildPopulationIdFor("wild_horseradish"),
            table.Resolve(BaseOfficialContent.WildSpeciesIdFor("wild_horseradish"),"stardew.wild","Forest").Population);
        Assert.Equal(HostFounderSourceResolutionStatus.Default,
            table.Resolve(BaseOfficialContent.SpeciesIdFor("parsnip"),"stardew.quest","MissingOrder").Status);
        Assert.Equal(HostFounderSourceResolutionStatus.Default,
            table.Resolve(BaseOfficialContent.SpeciesIdFor("parsnip"),"stardew.mail","MissingMail").Status);
        Assert.DoesNotContain(table.Entries,entry=>entry.SourceType is "stardew.quest" or "stardew.mail");
        Assert.Equal(HostFounderSourceResolutionStatus.Failed,
            table.Resolve(BaseOfficialContent.SpeciesIdFor("parsnip"),"stardew.shop"," ").Status);
        Assert.Null(BaseOfficialContent.ValidateCatalog(core.Query.GetCatalog()));
        Assert.Equal(fingerprintBefore,core.EffectiveRuleFingerprint);

        // 单包与最终资产字典序列化往返保持格式；错误所有者明确失败。
        string json=BaseFounderSourceContent.SerializeAsset(pack);
        var reparsed=BaseFounderSourceContent.ParseAsset(json);
        Assert.Equal(BaseOfficialContent.OwnerId,reparsed[BaseOfficialContent.OwnerId].OwnerId);
        var final=BaseFounderSourceContent.ParseFinalAsset(
            BaseFounderSourceContent.SerializeAsset(official));
        Assert.Equal(BaseOfficialContent.OwnerId,Assert.Single(final).Key);
        Assert.Throws<InvalidDataException>(()=>BaseFounderSourceContent.ParseAsset(
            json.Replace(BaseOfficialContent.OwnerId,"Example.WrongOwner",StringComparison.Ordinal)));

        // Base 来源映射提供器接入 Host 公共能力位与唯一解析器契约。
        var api=new StartupApi(_=>true,isInitialized:()=>true,saveSessionAvailable:()=>true,
            canWrite:()=>true,role:()=>HostMultiplayerRole.SinglePlayer);
        Assert.True(api.GetStatus().Capabilities.HasFlag(HostApiCapabilities.FounderSources));
        Assert.Equal(HostFounderSourceRegistrationStatus.Registered,
            api.RegisterFounderSourceResolver(BaseOfficialContent.OwnerId,
                request=>HostFounderSourceResolution.Default));
        Assert.Equal(HostFounderSourceRegistrationStatus.InvalidOrDuplicate,
            api.RegisterFounderSourceResolver("Other.Mod",_=>HostFounderSourceResolution.Default));
    }
}
