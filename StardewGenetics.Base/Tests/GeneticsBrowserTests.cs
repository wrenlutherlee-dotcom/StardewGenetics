using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Content;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

public sealed class GeneticsBrowserTests
{
    private const string ThirdPartyOwner="Example.ThirdParty";
    private const string ThirdPartySchemaId=ThirdPartyOwner+".schema";
    private const string ThirdPartySpeciesId=ThirdPartyOwner+".plant";
    private const string MinimalOwner="Example.Minimal";
    private const string MinimalSchemaId=MinimalOwner+".schema";
    private const string MinimalSpeciesId=MinimalOwner+".plant";

    private static readonly JsonSerializerOptions AssetJsonOptions=new()
    {
        PropertyNameCaseInsensitive=true,
        Converters={new JsonStringEnumConverter(null,false)}
    };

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

    private static string OfficialJson()=>
        File.ReadAllText(Path.Combine(BaseDirectory(),"assets","genetics.json"));

    private static ContentPackSource OfficialSource()=>
        new(BaseOfficialContent.OwnerId,OfficialJson());

    private static string PackJson(GeneticContentPack pack)=>JsonSerializer.Serialize(pack,AssetJsonOptions);

    private static GeneticContentPack ThirdPartyPack()
    {
        var schema=new SchemaReference(ThirdPartySchemaId,1);
        return new GeneticContentPack
        {
            FormatVersion=1,
            OwnerId=ThirdPartyOwner,
            Version="1.0.0",
            Schemas=new[]
            {
                new GenomeSchema(schema,new[]{new ChromosomeSpec(1,20)},
                    new[]{new LocusSpec("Marker",1,10,new[]{new AlleleSpec("M",1),new AlleleSpec("m",0)})})
            },
            Species=new[]
            {
                new SpeciesDefinition(ThirdPartySpeciesId,schema,2,
                    new Dictionary<string,IReadOnlyList<string>>{["Marker"]=new[]{"M","m"}})
            },
            Bindings=new[]{new SpeciesBinding("stardew","(O)9991","seed",ThirdPartySpeciesId)}
        };
    }

    private static GeneticContentPack MinimalPack()
    {
        var schema=new SchemaReference(MinimalSchemaId,1);
        return new GeneticContentPack
        {
            FormatVersion=1,
            OwnerId=MinimalOwner,
            Version="1.0.0",
            Schemas=new[]
            {
                new GenomeSchema(schema,new[]{new ChromosomeSpec(1,12)},
                    new[]{new LocusSpec("Marker",1,6,new[]{new AlleleSpec("A",1),new AlleleSpec("a",0)})})
            },
            Species=new[]
            {
                new SpeciesDefinition(MinimalSpeciesId,schema,2,
                    new Dictionary<string,IReadOnlyList<string>>{["Marker"]=new[]{"A","a"}})
            }
        };
    }

    private static GeneticsCore LoadFrozenCore(params ContentPackSource[] sources)
    {
        var loaded=ContentPackLoader.Load(sources);
        Assert.Empty(loaded.Errors);
        var core=Assert.IsType<GeneticsCore>(loaded.Core);
        Assert.True(HostEffectContracts.Register(core));
        core.FreezeRules();
        return core;
    }

    private static Func<string,string?> FileTranslator(string fileName)
    {
        var path=Path.Combine(BaseDirectory(),"i18n",fileName);
        using var document=JsonDocument.Parse(File.ReadAllText(path));
        var values=new Dictionary<string,string>(StringComparer.Ordinal);
        foreach(var property in document.RootElement.EnumerateObject())
            values[property.Name]=property.Value.GetString()??string.Empty;
        return key=>values.TryGetValue(key,out var value)?value:null;
    }

    private sealed class TestHostApi : IGeneticsHostApi
    {
        public Func<HostApiStatus>? StatusProvider {get;init;}
        public Func<IGeneticsQuery?>? QueryProvider {get;init;}
        public bool ThrowOnQuery {get;init;}
        public string ApiVersion=>GeneticsApiVersion.Current;
        public HostApiStatus GetStatus()=>StatusProvider?.Invoke()??
            new(ApiVersion,BaseHostApiContract.RequiredCapabilities,false,false,false,
                HostMultiplayerRole.Unknown,false);
        public bool RegisterStartup(string ownerId,Action<IGeneticsRegistry> register)=>false;
        public IGeneticsQuery? GetQuery()=>ThrowOnQuery
            ?throw new InvalidOperationException("query unavailable")
            :QueryProvider?.Invoke();
        public IGeneticsResources? GetResources(string ownerId)=>null;
        public IReadOnlyList<SpeciesBinding>? GetMappings()=>null;
        public IGeneticsEvents? GetEvents(string ownerId)=>null;
        public HostOperationResult SubmitOperation(HostOperationRequest request)=>new(HostOperationStatus.Unsupported);
        public HostAuthorizedInventoryView? GetAuthorizedInventoryView()=>null;
        public bool RequestAuthorizedInventoryViewRefresh()=>false;
        public event Action? AuthorizedInventoryViewChanged {add{} remove{}}
        public event Action? RegistrationCompleted {add{} remove{}}
        public event Action<HostSaveSessionState>? SaveSessionChanged {add{} remove{}}
    }

    private static GeneticsBrowserText EnglishText()=>new(FileTranslator("default.json"));

    [Fact]
    public void FrozenCatalogConvertsToReadOnlyViewModelWithCoreDetails()
    {
        var core=LoadFrozenCore(OfficialSource());
        var catalog=core.Query.GetCatalog();
        var text=EnglishText();
        var viewModel=GeneticsBrowserViewModel.FromCatalog(catalog,text);

        Assert.Equal(catalog.Species.Count,viewModel.Species.Count);
        Assert.True(viewModel.HasSpecies);
        Assert.False(viewModel.IsEmpty);
        Assert.Equal(catalog.EffectiveRuleFingerprint,viewModel.RuleFingerprint);
        Assert.Contains(catalog.EffectiveRuleFingerprint!,viewModel.FingerprintText,StringComparison.Ordinal);
        Assert.Equal(text.Text("browser.title"),viewModel.Title);
        Assert.Equal(text.Text("browser.subtitle"),viewModel.Subtitle);
        Assert.All(viewModel.Species,item=>
        {
            Assert.False(string.IsNullOrWhiteSpace(item.Id));
            Assert.False(string.IsNullOrWhiteSpace(item.DisplayName));
            Assert.NotEqual(item.Id,item.DisplayName);
        });

        var parsnip=viewModel.Species.Single(item=>item.Id==BaseOfficialContent.ParsnipSpeciesId);
        Assert.True(viewModel.SelectSpecies(parsnip.Id));
        Assert.Equal(parsnip.Id,viewModel.SelectedSpeciesId);
        Assert.Equal(parsnip.DisplayName,viewModel.SelectedSpeciesName);
        var sections=viewModel.SelectedSections;
        Assert.Contains(sections,section=>section.Header==text.Text("browser.section.overview"));
        var overview=sections.Single(section=>section.Header==text.Text("browser.section.overview"));
        Assert.Contains(overview.Rows,row=>row.Label==text.Text("browser.field.species-id")&&row.Value==parsnip.Id);
        Assert.Contains(overview.Rows,row=>row.Label==text.Text("browser.field.schema")
            &&row.Value.Contains(BaseOfficialContent.SchemaId,StringComparison.Ordinal));
        Assert.Contains(overview.Rows,row=>row.Label==text.Text("browser.field.initial-ploidy")&&row.Value=="2");
        Assert.Contains(overview.Rows,row=>row.Label==text.Text("browser.field.initial-genes")
            &&row.Value.Contains("GrowthRate: a / a",StringComparison.Ordinal)
            &&row.Value.Contains("Yield: b / b",StringComparison.Ordinal));

        var chromosomes=sections.Single(section=>section.Header==text.Text("browser.section.chromosomes"));
        Assert.Contains(chromosomes.Rows,row=>row.Value=="Length 1600");
        Assert.Contains(chromosomes.Rows,row=>row.Value=="Length 1000");
        var loci=sections.Single(section=>section.Header==text.Text("browser.section.loci"));
        Assert.Contains(loci.Rows,row=>row.Label.Contains("GrowthRate",StringComparison.Ordinal)
            &&row.Value.Contains("position 100",StringComparison.Ordinal)
            &&row.Value.Contains("A (dominance 1)",StringComparison.Ordinal));
        var bindings=sections.Single(section=>section.Header==text.Text("browser.section.bindings"));
        Assert.Equal(catalog.Bindings.Count(binding=>binding.SpeciesId==parsnip.Id),bindings.Rows.Count);
        Assert.Contains(bindings.Rows,row=>row.Value.Contains("(O)472",StringComparison.Ordinal));
        Assert.Contains(sections,section=>section.Header==text.Text("browser.section.traits"));
        Assert.Contains(sections,section=>section.Header==text.Text("browser.section.effects"));
        Assert.Contains(sections,section=>section.Header==text.Text("browser.section.reproduction"));
        Assert.Contains(sections,section=>section.Header==text.Text("browser.section.development"));
    }

    [Fact]
    public void AdvancedOfficialSpeciesAndFlowerDetailsRenderFromFrozenCatalog()
    {
        var core=LoadFrozenCore(OfficialSource());
        var catalog=core.Query.GetCatalog();
        var text=EnglishText();
        var viewModel=GeneticsBrowserViewModel.FromCatalog(catalog,text);

        Assert.Equal(BaseOfficialContent.SpeciesSlugs.Length+BaseOfficialContent.WildSpeciesSlugs.Length,
            viewModel.Species.Count);
        Assert.True(viewModel.SelectSpecies(BaseOfficialContent.StrawberrySpeciesId));
        var strawberrySections=viewModel.SelectedSections;
        var strawberryOverview=strawberrySections.Single(section=>section.Header==text.Text("browser.section.overview"));
        Assert.Contains(strawberryOverview.Rows,row=>row.Label==text.Text("browser.field.initial-ploidy")&&row.Value=="4");
        var strawberryBindings=strawberrySections.Single(section=>section.Header==text.Text("browser.section.bindings"));
        Assert.Contains(strawberryBindings.Rows,row=>row.Value.Contains("(O)745",StringComparison.Ordinal));

        Assert.True(viewModel.SelectSpecies(BaseOfficialContent.GrapeSpeciesId));
        var grapeSections=viewModel.SelectedSections;
        var grapeOverview=grapeSections.Single(section=>section.Header==text.Text("browser.section.overview"));
        Assert.Contains(grapeOverview.Rows,row=>row.Label==text.Text("browser.field.initial-ploidy")&&row.Value=="3");
        var grapeBindings=grapeSections.Single(section=>section.Header==text.Text("browser.section.bindings"));
        Assert.Contains(grapeBindings.Rows,row=>row.Value.Contains("(O)301",StringComparison.Ordinal));

        Assert.True(viewModel.SelectSpecies(BaseOfficialContent.SpeciesIdFor("tulip")));
        var tulipSections=viewModel.SelectedSections;
        var tulipTraits=tulipSections.Single(section=>section.Header==text.Text("browser.section.traits"));
        Assert.Contains(tulipTraits.Rows,row=>row.Label.Contains("flower.tulip.color_high",StringComparison.Ordinal)
            &&row.Value.Contains(BaseOfficialContent.FlowerColorEffectId,StringComparison.Ordinal)
            &&row.Value.Contains("#FF5000",StringComparison.Ordinal));
    }

    [Fact]
    public void ThirdPartySpeciesAppearsWithFallbackNameAndDetails()
    {
        var core=LoadFrozenCore(OfficialSource(),new ContentPackSource(ThirdPartyOwner,PackJson(ThirdPartyPack())));
        var catalog=core.Query.GetCatalog();
        var viewModel=GeneticsBrowserViewModel.FromCatalog(catalog,EnglishText());

        Assert.Equal(catalog.Species.Count,viewModel.Species.Count);
        var thirdParty=viewModel.Species.Single(item=>item.Id==ThirdPartySpeciesId);
        Assert.Equal(ThirdPartySpeciesId,thirdParty.DisplayName);
        Assert.True(viewModel.SelectSpecies(ThirdPartySpeciesId));
        Assert.Equal(ThirdPartySpeciesId,viewModel.SelectedSpeciesId);
        Assert.Equal(ThirdPartySpeciesId,viewModel.SelectedSpeciesName);
        var text=EnglishText();
        var sections=viewModel.SelectedSections;
        var overview=sections.Single(section=>section.Header==text.Text("browser.section.overview"));
        Assert.Contains(overview.Rows,row=>row.Value.Contains(ThirdPartySchemaId,StringComparison.Ordinal));
        Assert.Contains(overview.Rows,row=>row.Value=="Marker: M / m");
        var chromosomes=sections.Single(section=>section.Header==text.Text("browser.section.chromosomes"));
        Assert.Contains(chromosomes.Rows,row=>row.Value=="Length 20");
        var loci=sections.Single(section=>section.Header==text.Text("browser.section.loci"));
        Assert.Contains(loci.Rows,row=>row.Label.Contains("Marker",StringComparison.Ordinal)
            &&row.Value.Contains("M (dominance 1)",StringComparison.Ordinal)
            &&row.Value.Contains("m (dominance 0)",StringComparison.Ordinal));
        var bindings=sections.Single(section=>section.Header==text.Text("browser.section.bindings"));
        Assert.Contains(bindings.Rows,row=>row.Value.Contains("(O)9991",StringComparison.Ordinal));
        Assert.DoesNotContain(sections,section=>section.Header==text.Text("browser.section.traits"));
        Assert.DoesNotContain(sections,section=>section.Header==text.Text("browser.section.reproduction"));
        Assert.DoesNotContain(sections,section=>section.Header==text.Text("browser.section.development"));
    }

    [Fact]
    public void SelectionUpdatesDetailsAndRaisesPropertyChanges()
    {
        var core=LoadFrozenCore(OfficialSource(),new ContentPackSource(ThirdPartyOwner,PackJson(ThirdPartyPack())));
        var viewModel=GeneticsBrowserViewModel.FromCatalog(core.Query.GetCatalog(),EnglishText());
        var changes=new List<string?>();
        viewModel.PropertyChanged+=(_,args)=>changes.Add(args.PropertyName);
        var initialId=viewModel.SelectedSpeciesId;
        var target=viewModel.Species.First(item=>item.Id!=initialId);

        Assert.True(viewModel.SelectSpecies(target.Id));
        Assert.Equal(target.Id,viewModel.SelectedSpeciesId);
        Assert.Equal(target.DisplayName,viewModel.SelectedSpeciesName);
        Assert.Contains(nameof(GeneticsBrowserViewModel.SelectedSpeciesName),changes);
        Assert.Contains(nameof(GeneticsBrowserViewModel.SelectedSpeciesId),changes);
        Assert.Contains(nameof(GeneticsBrowserViewModel.SelectedSections),changes);

        var sectionsBefore=viewModel.SelectedSections;
        changes.Clear();
        Assert.True(viewModel.SelectSpecies(target.Id));
        Assert.Empty(changes);
        Assert.Same(sectionsBefore,viewModel.SelectedSections);
        Assert.False(viewModel.SelectSpecies("Example.Missing.species"));
        Assert.Equal(target.Id,viewModel.SelectedSpeciesId);
        Assert.False(viewModel.SelectSpecies(null));
        Assert.False(viewModel.SelectSpecies(string.Empty));
    }

    [Fact]
    public void EmptyFrozenCatalogShowsExplicitEmptyState()
    {
        var core=new GeneticsCore();
        core.FreezeRules();
        var catalog=core.Query.GetCatalog();
        var text=EnglishText();
        var viewModel=GeneticsBrowserViewModel.FromCatalog(catalog,text);

        Assert.Empty(viewModel.Species);
        Assert.False(viewModel.HasSpecies);
        Assert.True(viewModel.IsEmpty);
        Assert.Equal(string.Empty,viewModel.SelectedSpeciesId);
        Assert.Equal(string.Empty,viewModel.SelectedSpeciesName);
        Assert.Empty(viewModel.SelectedSections);
        Assert.Equal(text.Text("browser.empty"),viewModel.EmptyMessage);
        Assert.NotEqual("browser.empty",viewModel.EmptyMessage);
        Assert.False(viewModel.SelectSpecies("any.species"));
        Assert.False(string.IsNullOrWhiteSpace(viewModel.FingerprintText));
    }

    [Fact]
    public void MinimalResourceWithoutOptionalDataStillRenders()
    {
        var core=LoadFrozenCore(new ContentPackSource(MinimalOwner,PackJson(MinimalPack())));
        var viewModel=GeneticsBrowserViewModel.FromCatalog(core.Query.GetCatalog(),EnglishText());
        var text=EnglishText();

        var species=Assert.Single(viewModel.Species);
        Assert.Equal(MinimalSpeciesId,species.Id);
        Assert.Equal(MinimalSpeciesId,species.DisplayName);
        Assert.True(viewModel.HasSpecies);
        var sections=viewModel.SelectedSections;
        Assert.Contains(sections,section=>section.Header==text.Text("browser.section.overview"));
        Assert.Contains(sections,section=>section.Header==text.Text("browser.section.chromosomes"));
        Assert.Contains(sections,section=>section.Header==text.Text("browser.section.loci"));
        var bindings=sections.Single(section=>section.Header==text.Text("browser.section.bindings"));
        var noneRow=Assert.Single(bindings.Rows);
        Assert.Equal(text.Text("browser.value.none"),noneRow.Label);
        Assert.DoesNotContain(sections,section=>section.Header==text.Text("browser.section.traits"));
        Assert.DoesNotContain(sections,section=>section.Header==text.Text("browser.section.effects"));
        Assert.DoesNotContain(sections,section=>section.Header==text.Text("browser.section.reproduction"));
        Assert.DoesNotContain(sections,section=>section.Header==text.Text("browser.section.development"));
    }

    [Fact]
    public void LocalizationResolvesTranslationsAndFallsBackToStableIds()
    {
        var text=new GeneticsBrowserText(key=>key switch
        {
            "browser.title"=>"标题",
            "browser.template.schema"=>"{0} v{1}",
            "species.Example.Known"=>"已知物种",
            "species.Broken"=>throw new InvalidOperationException("translation failed"),
            _=>null
        });

        Assert.Equal("标题",text.Text("browser.title"));
        Assert.Equal("browser.subtitle",text.Text("browser.subtitle"));
        Assert.Equal("示例 v2",text.Format("browser.template.schema","示例",2));
        Assert.Equal("browser.missing",text.Format("browser.missing","x"));
        Assert.Equal("已知物种",text.SpeciesName("Example.Known"));
        Assert.Equal("Example.Unknown",text.SpeciesName("Example.Unknown"));
        Assert.Equal("KeyEcho",text.SpeciesName("KeyEcho"));
        Assert.Equal("Broken",text.SpeciesName("Broken"));
        Assert.Equal("KeyEcho",new GeneticsBrowserText(key=>key).SpeciesName("KeyEcho"));
        Assert.Equal("value {0} {1}",
            new GeneticsBrowserText(key=>key=="browser.invalid"?"value {0} {1}":null).Format("browser.invalid","only-one"));
    }

    [Fact]
    public void EnglishAndChineseTranslationsCoverBrowserAndOfficialSpecies()
    {
        var english=FileTranslator("default.json");
        var chinese=FileTranslator("zh.json");
        var required=new[]
        {
            "console.open-browser","browser.title","browser.subtitle","browser.species-header","browser.empty",
            "browser.value.none","browser.value.unbounded","browser.template.fingerprint","browser.template.schema",
            "browser.template.chromosome-label","browser.template.chromosome","browser.template.locus-label",
            "browser.template.locus","browser.template.allele","browser.template.binding-label",
            "browser.template.binding-value","browser.template.binding-carrier","browser.template.trait",
            "browser.template.trait-condition","browser.template.effect","browser.template.reproduction",
            "browser.template.development","browser.section.overview","browser.section.chromosomes",
            "browser.section.loci","browser.section.bindings","browser.section.traits","browser.section.effects",
            "browser.section.reproduction","browser.section.development","browser.field.species-id",
            "browser.field.schema","browser.field.initial-ploidy","browser.field.initial-genes"
        };
        var speciesKeys=BaseOfficialContent.SpeciesSlugs
            .Select(slug=>"species."+BaseOfficialContent.SpeciesIdFor(slug))
            .Concat(BaseOfficialContent.WildSpeciesSlugs.Select(slug=>"species."+BaseOfficialContent.WildSpeciesIdFor(slug)))
            .ToArray();
        foreach(var key in required.Concat(speciesKeys))
        {
            Assert.False(string.IsNullOrWhiteSpace(english(key)));
            Assert.False(string.IsNullOrWhiteSpace(chinese(key)));
            Assert.NotEqual(key,english(key));
            Assert.NotEqual(key,chinese(key));
        }
        Assert.NotEqual(english("browser.title"),chinese("browser.title"));
        Assert.All(speciesKeys,key=>Assert.NotEqual(english(key),chinese(key)));
    }

    [Fact]
    public void OpenGateRejectsUninitializedUiLifecycleAndUnfrozenHost()
    {
        var installed=new HashSet<string>{BaseOfficialContent.OwnerId};
        var api=new StartupApi(installed.Contains);
        Assert.True(api.RegisterStartup(BaseOfficialContent.OwnerId,_=>{ }));

        var notCompleted=GeneticsBrowserAccess.EvaluateOpen(api,false,true,true,true,false);
        Assert.False(notCompleted.Ready);
        Assert.Equal(GeneticsBrowserAvailability.HostNotInitialized,notCompleted.Status);
        Assert.Null(notCompleted.Catalog);

        var loaded=ContentPackLoader.Load(new[]{OfficialSource()});
        Assert.Empty(loaded.Errors);
        var core=Assert.IsType<GeneticsCore>(loaded.Core);
        api.Complete(core);
        Assert.False(api.GetStatus().IsSaveSessionAvailable);

        Assert.Equal(GeneticsBrowserAvailability.BaseInitializationFailed,
            GeneticsBrowserAccess.EvaluateOpen(api,true,true,true,true,false).Status);
        Assert.Equal(GeneticsBrowserAvailability.BaseNotReady,
            GeneticsBrowserAccess.EvaluateOpen(api,false,false,true,true,false).Status);
        Assert.Equal(GeneticsBrowserAvailability.HostUnavailable,
            GeneticsBrowserAccess.EvaluateOpen(null,false,true,true,true,false).Status);
        Assert.Equal(GeneticsBrowserAvailability.UiUnavailable,
            GeneticsBrowserAccess.EvaluateOpen(api,false,true,false,true,false).Status);
        Assert.Equal(GeneticsBrowserAvailability.WorldNotReady,
            GeneticsBrowserAccess.EvaluateOpen(api,false,true,true,false,false).Status);
        Assert.Equal(GeneticsBrowserAvailability.MenuAlreadyOpen,
            GeneticsBrowserAccess.EvaluateOpen(api,false,true,true,true,true).Status);

        var ready=GeneticsBrowserAccess.EvaluateOpen(api,false,true,true,true,false);
        Assert.True(ready.Ready);
        Assert.Equal(GeneticsBrowserAvailability.Ready,ready.Status);
        Assert.NotNull(ready.Catalog);
        Assert.True(ready.Catalog!.RulesFrozen);
        Assert.Contains(ready.Catalog.Species,species=>species.Id==BaseOfficialContent.ParsnipSpeciesId);
    }

    [Fact]
    public void OpenGateRejectsMissingQueryUnfrozenCatalogAndQueryFailure()
    {
        var capabilities=BaseHostApiContract.RequiredCapabilities;
        HostApiStatus InitializedStatus()=>new(GeneticsApiVersion.Current,capabilities,true,false,false,
            HostMultiplayerRole.Unknown,false);

        var incompatible=new TestHostApi
        {
            StatusProvider=()=>new("0.1.0-alpha",capabilities,true,false,false,HostMultiplayerRole.Unknown,false)
        };
        Assert.Equal(GeneticsBrowserAvailability.HostIncompatible,
            GeneticsBrowserAccess.EvaluateOpen(incompatible,false,true,true,true,false).Status);

        var missingQuery=new TestHostApi {StatusProvider=InitializedStatus,QueryProvider=()=>null};
        var missingResult=GeneticsBrowserAccess.EvaluateOpen(missingQuery,false,true,true,true,false);
        Assert.Equal(GeneticsBrowserAvailability.QueryUnavailable,missingResult.Status);
        Assert.Null(missingResult.Catalog);

        var unfrozenCore=new GeneticsCore();
        var unfrozen=new TestHostApi {StatusProvider=InitializedStatus,QueryProvider=()=>unfrozenCore.Query};
        var unfrozenResult=GeneticsBrowserAccess.EvaluateOpen(unfrozen,false,true,true,true,false);
        Assert.Equal(GeneticsBrowserAvailability.CatalogNotFrozen,unfrozenResult.Status);
        Assert.Null(unfrozenResult.Catalog);

        var failing=new TestHostApi {StatusProvider=InitializedStatus,ThrowOnQuery=true};
        var failingResult=GeneticsBrowserAccess.EvaluateOpen(failing,false,true,true,true,false);
        Assert.Equal(GeneticsBrowserAvailability.QueryFailed,failingResult.Status);
        Assert.Contains("query unavailable",failingResult.Message,StringComparison.Ordinal);
        Assert.Null(failingResult.Catalog);
    }
}
