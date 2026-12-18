using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Content;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Host;

namespace StardewGenetics.Tests;

public sealed class B02ContentFrameworkTests
{
    private const string BaseOwner="StardewGenetics.Base";
    private const string BaseSchema=BaseOwner+".schema.crop.v1";
    private const string ParsnipSpecies=BaseOwner+".species.crop.parsnip";
    private const string PotatoSpecies=BaseOwner+".species.crop.potato";
    private const string SampleEffect=BaseOwner+".effect.sample_vigor";
    private const string SampleTrait=BaseOwner+".trait.sample_vigor";
    private const string ParsnipReproduction=BaseOwner+".reproduction.crop.parsnip";
    private const string ThirdPartyOwner="Example.ThirdParty";
    private const string ThirdPartySchema=ThirdPartyOwner+".schema";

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

    private static string OfficialPackJson()=>
        File.ReadAllText(Path.Combine(RepoRoot(),"StardewGenetics.Base","assets","genetics.json"));

    private static string SamplePackJson()
    {
        var schema=new SchemaReference(BaseSchema,1);
        var genes=Dictionary<string,IReadOnlyList<string>>(string[][] genes) =>
            genes.ToDictionary(item=>item[0],item=>(IReadOnlyList<string>)item.Skip(1).ToArray(),StringComparer.Ordinal);
        return JsonSerializer.Serialize(new GeneticContentPack
        {
            FormatVersion=1,
            OwnerId=BaseOwner,
            Version="1.0.0",
            Schemas=new[]
            {
                new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},new[]
                {
                    new LocusSpec("GrowthRate",1,10,new[]{new AlleleSpec("A",1),new AlleleSpec("a",0)}),
                    new LocusSpec("Yield",1,20,new[]{new AlleleSpec("B",1),new AlleleSpec("b",0)})
                })
            },
            Species=new[]
            {
                new SpeciesDefinition(ParsnipSpecies,schema,2,genes(new[]
                {
                    new[]{"GrowthRate","A","a"},new[]{"Yield","b","b"}
                })),
                new SpeciesDefinition(PotatoSpecies,schema,2,genes(new[]
                {
                    new[]{"GrowthRate","a","a"},new[]{"Yield","B","b"}
                }))
            },
            Bindings=new[]
            {
                new SpeciesBinding("stardew","(O)472",MaterialRoles.Item,ParsnipSpecies),
                new SpeciesBinding("stardew","(O)472",MaterialRoles.Seed,ParsnipSpecies),
                new SpeciesBinding("stardew","472",MaterialRoles.Plant,ParsnipSpecies),
                new SpeciesBinding("stardew","(O)24",MaterialRoles.Harvest,ParsnipSpecies),
                new SpeciesBinding("stardew","(O)24",MaterialRoles.Item,ParsnipSpecies),
                new SpeciesBinding("stardew","(O)475",MaterialRoles.Item,PotatoSpecies),
                new SpeciesBinding("stardew","(O)475",MaterialRoles.Seed,PotatoSpecies),
                new SpeciesBinding("stardew","475",MaterialRoles.Plant,PotatoSpecies),
                new SpeciesBinding("stardew","(O)192",MaterialRoles.Harvest,PotatoSpecies),
                new SpeciesBinding("stardew","(O)192",MaterialRoles.Item,PotatoSpecies)
            },
            Effects=new[] { new EffectDefinition(SampleEffect,EffectAggregation.Priority,0,1) },
            Development=new[]
            {
                new DevelopmentRule(ParsnipSpecies,2,2,2,2,Array.Empty<string>(),Array.Empty<string>(),Array.Empty<string>()),
                new DevelopmentRule(PotatoSpecies,2,2,2,2,Array.Empty<string>(),Array.Empty<string>(),Array.Empty<string>())
            },
            Reproduction=new[]
            {
                new ReproductionDefinition(ParsnipReproduction,ParsnipSpecies,
                    ReproductionMode.SelfFertilization,TransferMode.Pollination,Array.Empty<string>())
            },
            Traits=new[]
            {
                new TraitRule(SampleTrait,schema,SampleEffect,
                    new[]{new AlleleCondition("GrowthRate","A",1,2)},0,0.25)
            }
        },AssetJsonOptions);
    }

    private static string FinalAssetJson(double? traitValue=null)
    {
        var pack=JsonNode.Parse(SamplePackJson())!.AsObject();
        if(traitValue!=null)
            pack["Traits"]!.AsArray()[0]!.AsObject()["NumericValue"]=traitValue.Value;
        var asset=new JsonObject { [BaseOwner]=pack };
        return asset.ToJsonString();
    }

    private static Dictionary<string,GeneticContentPack> ParseFinalAsset(string json)=>
        JsonSerializer.Deserialize<Dictionary<string,GeneticContentPack>>(json,AssetJsonOptions)
        ??throw new InvalidOperationException("Final asset did not deserialize.");

    private static GeneticContentPack ThirdPartyPack(bool conflictingBinding=false)
    {
        var schema=new SchemaReference(ThirdPartySchema,1);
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
                new SpeciesDefinition(ThirdPartyOwner+".plant",schema,2,
                    new Dictionary<string,IReadOnlyList<string>>{["Marker"]=new[]{"M","m"}})
            },
            Bindings=conflictingBinding
                ?new[]{new SpeciesBinding("stardew","(O)472",MaterialRoles.Seed,ThirdPartyOwner+".plant")}
                :new[]{new SpeciesBinding("stardew","(O)9991",MaterialRoles.Seed,ThirdPartyOwner+".plant")}
        };
    }

    [Fact]
    public void FinalAssetMappingAcceptsInstalledOwnersAndRejectsUntrustedOwners()
    {
        var asset=ParseFinalAsset(FinalAssetJson());
        var sources=GeneticContentAssetMapping.ToSources(asset,owner=>owner==BaseOwner);
        var source=Assert.Single(sources);
        Assert.Equal(BaseOwner,source.OwnerId);
        Assert.Contains("\"OwnerId\":\"StardewGenetics.Base\"",source.Json);
        Assert.Empty(GeneticContentAssetMapping.ToSources(null));
        Assert.Empty(GeneticContentAssetMapping.ToSources(new Dictionary<string,GeneticContentPack>()));

        Assert.Throws<InvalidDataException>(()=>
            GeneticContentAssetMapping.ToSources(asset,_=>false));
        Assert.Throws<InvalidDataException>(()=>
            GeneticContentAssetMapping.ToSources(new Dictionary<string,GeneticContentPack>
            {
                [" "]=new GeneticContentPack()
            }));
    }

    [Fact]
    public void PatchedFinalAssetValueEntersValidationFreezeAndCatalog()
    {
        var original=ContentPackLoader.Load(
            GeneticContentAssetMapping.ToSources(ParseFinalAsset(FinalAssetJson(0.25)),owner=>owner==BaseOwner));
        var patched=ContentPackLoader.Load(
            GeneticContentAssetMapping.ToSources(ParseFinalAsset(FinalAssetJson(0.75)),owner=>owner==BaseOwner));

        Assert.Empty(original.Errors);
        Assert.Empty(patched.Errors);
        Assert.NotNull(original.Core);
        Assert.NotNull(patched.Core);
        Assert.NotEqual(original.ContentRevision,patched.ContentRevision);

        original.Core!.FreezeRules();
        patched.Core!.FreezeRules();
        Assert.Equal(0.25,original.Core.Query.GetCatalog().Traits.Single(trait=>trait.Id==SampleTrait).NumericValue);
        Assert.Equal(0.75,patched.Core.Query.GetCatalog().Traits.Single(trait=>trait.Id==SampleTrait).NumericValue);

        var individual=patched.Core.InitialMaterials.Create(ParsnipSpecies);
        var effect=Assert.Single(patched.Core.Query.EvaluatePhenotype(individual)
            .Where(phenotype=>phenotype.EffectId==SampleEffect));
        Assert.Equal(0.75,effect.NumericValue);
    }

    [Fact]
    public void SampleContentSupportsMinimalDomainOperations()
    {
        var loaded=ContentPackLoader.Load(new[]{new ContentPackSource(BaseOwner,SamplePackJson())});
        Assert.Empty(loaded.Errors);
        var core=Assert.IsType<GeneticsCore>(loaded.Core);
        core.FreezeRules();
        var catalog=core.Query.GetCatalog();

        Assert.True(catalog.RulesFrozen);
        Assert.False(string.IsNullOrWhiteSpace(catalog.EffectiveRuleFingerprint));
        Assert.Contains(catalog.Schemas,schema=>schema.Identity.Id==BaseSchema);
        Assert.Contains(catalog.Species,species=>species.Id==ParsnipSpecies);
        Assert.Contains(catalog.Species,species=>species.Id==PotatoSpecies);
        Assert.Contains(catalog.Effects,effect=>effect.Id==SampleEffect);
        Assert.Contains(catalog.Traits,trait=>trait.Id==SampleTrait);
        Assert.Equal(5,catalog.Bindings.Count(binding=>binding.SpeciesId==ParsnipSpecies));
        Assert.Equal(5,catalog.Bindings.Count(binding=>binding.SpeciesId==PotatoSpecies));

        var parsnip=core.InitialMaterials.Create(ParsnipSpecies);
        Assert.Empty(core.Query.Validate(parsnip));
        var development=core.Query.AssessDevelopment(parsnip);
        Assert.True(development.Valid);
        Assert.True(development.Viable);
        Assert.True(development.Fertile);
        var effect=Assert.Single(core.Query.EvaluatePhenotype(parsnip)
            .Where(phenotype=>phenotype.EffectId==SampleEffect));
        Assert.Equal(0.25,effect.NumericValue);

        var compatibility=core.Query.CheckReproduction(ParsnipReproduction,
            new ReproductionParent("parsnip-1",parsnip),
            new ReproductionParent("parsnip-1",parsnip));
        Assert.True(compatibility.Compatible);
        Assert.Equal(ReproductionMode.SelfFertilization,compatibility.Mode);
        Assert.Equal(TransferMode.Pollination,compatibility.Transfer);
        Assert.True(compatibility.TransferRequired);

        var save=core.CreateSave("official-sample");
        Assert.NotNull(save.Pollination);
        var parent=new ReproductionParent("parsnip-1",parsnip);
        var transfer=save.Pollination!.Transfer("cycle-1",ParsnipReproduction,parent,
            new[]{new PollenCandidate(parent,1)},10,20);
        Assert.Equal(PollinationStatus.Transferred,transfer.Status);
        var offspring=save.Pollination.Fertilize("cycle-1",parent,11);
        Assert.Equal(ReproductionStatus.Formed,offspring.Status);
        Assert.NotNull(offspring.Offspring);
        Assert.True(offspring.Assessment!.Viable);

        var potato=core.InitialMaterials.Create(PotatoSpecies);
        Assert.Empty(core.Query.Validate(potato));
        Assert.True(core.Query.AssessDevelopment(potato).Viable);
        Assert.DoesNotContain(core.Query.EvaluatePhenotype(potato),
            phenotype=>phenotype.EffectId==SampleEffect);
    }

    [Fact]
    public void OfficialAndThirdPartyContentCoexistWithoutOverwrite()
    {
        var asset=new Dictionary<string,GeneticContentPack>
        {
            [BaseOwner]=JsonSerializer.Deserialize<GeneticContentPack>(OfficialPackJson(),AssetJsonOptions)!,
            [ThirdPartyOwner]=ThirdPartyPack()
        };
        var sources=GeneticContentAssetMapping.ToSources(asset,owner=>owner==BaseOwner||owner==ThirdPartyOwner);
        Assert.Equal(2,sources.Count);
        var loaded=ContentPackLoader.Load(sources);
        Assert.Empty(loaded.Errors);
        var core=Assert.IsType<GeneticsCore>(loaded.Core);
        HostEffectContracts.Register(core);
        core.FreezeRules();
        var catalog=core.Query.GetCatalog();
        Assert.Contains(catalog.Species,species=>species.Id==ParsnipSpecies);
        Assert.Contains(catalog.Species,species=>species.Id==ThirdPartyOwner+".plant");
        Assert.Equal(ThirdPartyOwner+".plant",
            core.Bindings.Find("stardew","(O)9991",MaterialRoles.Seed)?.SpeciesId);
        Assert.Equal(ParsnipSpecies,
            core.Bindings.Find("stardew","(O)472",MaterialRoles.Seed)?.SpeciesId);
        var officialOnly=ContentPackLoader.Load(new[]{new ContentPackSource(BaseOwner,OfficialPackJson())});
        Assert.False(string.IsNullOrWhiteSpace(loaded.ContentRevision));
        Assert.NotEqual(officialOnly.ContentRevision,loaded.ContentRevision);

        var thirdOnly=ContentPackLoader.Load(GeneticContentAssetMapping.ToSources(
            new Dictionary<string,GeneticContentPack>{[ThirdPartyOwner]=ThirdPartyPack()},
            owner=>owner==ThirdPartyOwner));
        Assert.Empty(thirdOnly.Errors);
        Assert.NotNull(thirdOnly.Core);
        thirdOnly.Core!.FreezeRules();
        var thirdCatalog=thirdOnly.Core.Query.GetCatalog();
        Assert.DoesNotContain(thirdCatalog.Species,species=>species.Id==ParsnipSpecies);
        Assert.Contains(thirdCatalog.Species,species=>species.Id==ThirdPartyOwner+".plant");

        var empty=ContentPackLoader.Load(Array.Empty<ContentPackSource>());
        Assert.Empty(empty.Errors);
        Assert.NotNull(empty.Core);
        empty.Core!.FreezeRules();
        Assert.True(empty.Core.RulesFrozen);
    }

    [Fact]
    public void ContentConflictsParseFailuresAndInvalidDefinitionsFailAtomically()
    {
        var conflicting=ParseFinalAsset(FinalAssetJson());
        conflicting[ThirdPartyOwner]=ThirdPartyPack(conflictingBinding:true);
        var bindingConflict=ContentPackLoader.Load(
            GeneticContentAssetMapping.ToSources(conflicting,owner=>owner==BaseOwner||owner==ThirdPartyOwner));
        Assert.Null(bindingConflict.Core);
        var bindingError=Assert.Single(bindingConflict.Errors);
        Assert.Equal("Bindings",bindingError.Stage);
        Assert.Equal(RegistrationStatus.InvalidOrDuplicate.ToString(),bindingError.Code);
        Assert.Equal("(O)472",bindingError.ResourceId);

        var duplicateOwner=ContentPackLoader.Load(new[]
        {
            new ContentPackSource(BaseOwner,OfficialPackJson()),
            new ContentPackSource(BaseOwner,OfficialPackJson())
        });
        Assert.Null(duplicateOwner.Core);
        Assert.Contains(duplicateOwner.Errors,error=>error.Stage=="manifest"&&error.Code=="invalid_or_duplicate");

        var invalidJson=ContentPackLoader.Load(new[]{new ContentPackSource(BaseOwner,"{not-json")});
        Assert.Null(invalidJson.Core);
        Assert.Contains(invalidJson.Errors,error=>error.Stage=="parse"&&error.Code=="invalid_json");

        var nullEntry=ContentPackLoader.Load(GeneticContentAssetMapping.ToSources(
            new Dictionary<string,GeneticContentPack>{[BaseOwner]=null!},owner=>owner==BaseOwner));
        Assert.Null(nullEntry.Core);
        Assert.Contains(nullEntry.Errors,error=>error.Stage=="manifest"&&error.Code=="invalid_or_duplicate");

        var missingSchema=ContentPackLoader.Load(new[]
        {
            new ContentPackSource(ThirdPartyOwner,JsonSerializer.Serialize(new GeneticContentPack
            {
                FormatVersion=1,
                OwnerId=ThirdPartyOwner,
                Version="1.0.0",
                Species=new[]
                {
                    new SpeciesDefinition(ThirdPartyOwner+".plant",new SchemaReference(ThirdPartyOwner+".missing",1),2,
                        new Dictionary<string,IReadOnlyList<string>>{["Marker"]=new[]{"M","M"}})
                }
            },AssetJsonOptions))
        });
        Assert.Null(missingSchema.Core);
        var missingError=Assert.Single(missingSchema.Errors);
        Assert.Equal("Species",missingError.Stage);
        Assert.Equal(ThirdPartyOwner+".plant",missingError.ResourceId);
        Assert.Equal(RegistrationStatus.InvalidOrDuplicate.ToString(),missingError.Code);
    }

    [Fact]
    public void FrozenSnapshotIsUnaffectedByAssetMutationAndPostFreezeRegistrationIsRejected()
    {
        var asset=ParseFinalAsset(FinalAssetJson(0.25));
        var sources=GeneticContentAssetMapping.ToSources(asset,owner=>owner==BaseOwner);
        var loaded=ContentPackLoader.Load(sources);
        var core=Assert.IsType<GeneticsCore>(loaded.Core);
        core.FreezeRules();
        var before=core.Query.GetCatalog();

        asset[BaseOwner]=ParseFinalAsset(FinalAssetJson(0.75))[BaseOwner];
        asset[ThirdPartyOwner]=ThirdPartyPack();
        var after=core.Query.GetCatalog();
        Assert.Equal(before.EffectiveRuleFingerprint,after.EffectiveRuleFingerprint);
        Assert.Equal(0.25,after.Traits.Single(trait=>trait.Id==SampleTrait).NumericValue);
        Assert.DoesNotContain(after.Species,species=>species.Id==ThirdPartyOwner+".plant");

        var save=core.CreateSave("asset-mutation");
        save.Lifecycle.Track(core.InitialMaterials.Create(ParsnipSpecies),"material",2,
            new GeneticTime("game",1),"created");
        var snapshot=save.Export(0);
        Assert.True(core.TryRestoreSave("asset-mutation",snapshot,out var restored));
        Assert.Equal(ParsnipSpecies,restored!.Lifecycle.Find("material")!.Record.Material.Identity.SpeciesId);

        var startupCore=Assert.IsType<GeneticsCore>(
            ContentPackLoader.Load(GeneticContentAssetMapping.ToSources(ParseFinalAsset(FinalAssetJson(0.25)),
                owner=>owner==BaseOwner)).Core);
        var api=new StartupApi(owner=>owner==BaseOwner||owner==ThirdPartyOwner);
        var callbackCount=0;
        var completedCount=0;
        Assert.True(api.RegisterStartup(BaseOwner,_=>
        {
            Assert.False(startupCore.RulesFrozen);
            callbackCount++;
        }));
        api.RegistrationCompleted+=()=>completedCount++;
        api.Complete(startupCore);
        Assert.Equal(1,callbackCount);
        Assert.Equal(1,completedCount);
        Assert.True(startupCore.RulesFrozen);
        Assert.NotNull(api.GetQuery());
        Assert.False(api.RegisterStartup(BaseOwner,_=>{ }));
        Assert.False(api.RegisterStartup(ThirdPartyOwner,_=>{ }));
        Assert.Throws<InvalidOperationException>(()=>api.Complete(startupCore));
        Assert.Equal(1,completedCount);
        Assert.Equal(0.25,api.GetQuery()!.GetCatalog().Traits.Single(trait=>trait.Id==SampleTrait).NumericValue);
    }

    [Fact]
    public void ThirdPartyStartupRegistrationCoexistsWithOfficialContent()
    {
        var installed=new HashSet<string>{BaseOwner,ThirdPartyOwner};
        var api=new StartupApi(installed.Contains);
        var order=new List<string>();
        var loaded=ContentPackLoader.Load(new[]{new ContentPackSource(BaseOwner,OfficialPackJson())});
        var core=Assert.IsType<GeneticsCore>(loaded.Core);
        Assert.True(api.RegisterStartup(BaseOwner,_=>order.Add(BaseOwner)));
        Assert.True(api.RegisterStartup(ThirdPartyOwner,registry=>
        {
            order.Add(ThirdPartyOwner);
            var schema=new SchemaReference(ThirdPartySchema,1);
            Assert.Equal(RegistrationStatus.Registered,registry.RegisterSchema(new GenomeSchema(schema,
                new[]{new ChromosomeSpec(1,20)},
                new[]{new LocusSpec("Marker",1,10,new[]{new AlleleSpec("M",1),new AlleleSpec("m",0)})})));
            Assert.Equal(RegistrationStatus.Registered,registry.RegisterSpecies(new SpeciesDefinition(
                ThirdPartyOwner+".codeplant",schema,2,
                new Dictionary<string,IReadOnlyList<string>>{["Marker"]=new[]{"M","m"}})));
        }));
        api.Complete(core);
        Assert.Equal(new[]{ThirdPartyOwner,BaseOwner},order);
        var catalog=api.GetQuery()!.GetCatalog();
        Assert.Contains(catalog.Species,species=>species.Id==ParsnipSpecies);
        Assert.Contains(catalog.Species,species=>species.Id==ThirdPartyOwner+".codeplant");
    }

    [Fact]
    public void StartupGateWaitsForContentPatcherReadinessWithoutArbitraryDelay()
    {
        var delayed=new HostStartupGate(maxWaitTicks:3);
        Assert.Equal(HostStartupGateDecision.Wait,delayed.Evaluate(ContentPatcherReadiness.NotReady));
        Assert.Equal(HostStartupGateDecision.Wait,delayed.Evaluate(ContentPatcherReadiness.NotReady));
        Assert.Equal(HostStartupGateDecision.Proceed,delayed.Evaluate(ContentPatcherReadiness.Ready));
        Assert.Equal(HostStartupGateDecision.AlreadyCompleted,delayed.Evaluate(ContentPatcherReadiness.NotReady));
        Assert.Equal(2,delayed.WaitedTicks);

        var absent=new HostStartupGate(maxWaitTicks:3);
        Assert.Equal(HostStartupGateDecision.Proceed,absent.Evaluate(ContentPatcherReadiness.NotInstalled));
        Assert.Equal(0,absent.WaitedTicks);

        var timeout=new HostStartupGate(maxWaitTicks:3);
        Assert.Equal(HostStartupGateDecision.Wait,timeout.Evaluate(ContentPatcherReadiness.NotReady));
        Assert.Equal(HostStartupGateDecision.Wait,timeout.Evaluate(ContentPatcherReadiness.NotReady));
        Assert.Equal(HostStartupGateDecision.TimedOut,timeout.Evaluate(ContentPatcherReadiness.NotReady));
        Assert.Equal(HostStartupGateDecision.AlreadyCompleted,timeout.Evaluate(ContentPatcherReadiness.Ready));
        Assert.Equal(3,timeout.WaitedTicks);

        var unavailable=new HostStartupGate(maxWaitTicks:3);
        Assert.Equal(HostStartupGateDecision.Wait,unavailable.Evaluate(ContentPatcherReadiness.Unavailable,"API unavailable"));
        Assert.Equal(HostStartupGateDecision.Wait,unavailable.Evaluate(ContentPatcherReadiness.Unavailable,"API unavailable"));
        Assert.Equal(HostStartupGateDecision.TimedOut,unavailable.Evaluate(ContentPatcherReadiness.Unavailable,"API unavailable"));
        Assert.Equal(3,unavailable.WaitedTicks);
        Assert.Equal(ContentPatcherReadiness.Unavailable,unavailable.LastReadiness);
        Assert.Equal("API unavailable",unavailable.LastDetail);
        Assert.Equal(HostStartupGateDecision.AlreadyCompleted,unavailable.Evaluate(ContentPatcherReadiness.Ready));
    }

    [Fact]
    public void RegistrationCompletedFailureDoesNotPublishReadyRuntime()
    {
        var api=new StartupApi(owner=>owner==BaseOwner);
        var callbackCount=0;
        var completedCount=0;
        api.RegistrationCompleted+=()=>completedCount++;
        Assert.True(api.RegisterStartup(BaseOwner,_=>
        {
            callbackCount++;
            throw new InvalidOperationException("startup callback failed");
        }));
        var core=new GeneticsCore();
        Assert.Throws<InvalidOperationException>(()=>api.Complete(core));
        Assert.Equal(1,callbackCount);
        Assert.Equal(0,completedCount);
        Assert.False(core.RulesFrozen);
        Assert.Null(api.GetQuery());
        Assert.Null(api.GetMappings());
        Assert.False(api.GetStatus().IsInitialized);
        Assert.False(api.RegisterStartup(BaseOwner,_=>{ }));
    }

    [Fact]
    public void SaveSessionNotificationsRemainIndependentFromStartupRegistration()
    {
        var api=new StartupApi(owner=>owner==BaseOwner);
        var completionCount=0;
        var states=new List<HostSaveSessionState>();
        api.RegistrationCompleted+=()=>completionCount++;
        api.SaveSessionChanged+=states.Add;
        Assert.True(api.RegisterStartup(BaseOwner,_=>{ }));
        var loaded=ContentPackLoader.Load(new[]{new ContentPackSource(BaseOwner,OfficialPackJson())});
        Assert.NotNull(loaded.Core);
        api.Complete(loaded.Core!);
        Assert.Equal(1,completionCount);
        Assert.Empty(states);
        Assert.False(api.GetStatus().IsSaveSessionAvailable);
        api.NotifySaveSessionChanged(HostSaveSessionState.Available);
        api.NotifySaveSessionChanged(HostSaveSessionState.Frozen);
        Assert.Equal(new[]{HostSaveSessionState.Available,HostSaveSessionState.Frozen},states);
        Assert.Equal(1,completionCount);
        Assert.False(api.RegisterStartup(BaseOwner,_=>{ }));
    }

    [Fact]
    public void ProductionBoundariesKeepOfficialContentInBaseAndFrameworksOutOfCore()
    {
        var assemblyReferences=typeof(GeneticsCore).Assembly.GetReferencedAssemblies()
            .Select(reference=>reference.Name??string.Empty).ToArray();
        Assert.DoesNotContain(assemblyReferences,name=>
            name.Contains("ContentPatcher",StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(assemblyReferences,name=>
            name.Equals("StardewGenetics.Base",StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(assemblyReferences,name=>
            name.Equals("StardewGenetics.Host",StringComparison.OrdinalIgnoreCase));

        var root=RepoRoot();
        var hostProject=File.ReadAllText(Path.Combine(root,"StardewGenetics.Host","StardewGenetics.Host.csproj"));
        var hostManifest=File.ReadAllText(Path.Combine(root,"StardewGenetics.Host","manifest.json"));
        var baseProject=File.ReadAllText(Path.Combine(root,"StardewGenetics.Base","StardewGenetics.Base.csproj"));
        var baseManifest=File.ReadAllText(Path.Combine(root,"StardewGenetics.Base","manifest.json"));
        foreach(var framework in new[]{"ContentPatcher","StardewUI","SpaceCore","GenericModConfigMenu","Automate"})
        {
            Assert.DoesNotContain(framework,hostProject,StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(framework,hostManifest,StringComparison.OrdinalIgnoreCase);
        }
        foreach(var framework in new[]{"ContentPatcher","GenericModConfigMenu","Automate"})
        {
            Assert.DoesNotContain(framework,baseProject,StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(framework,baseManifest,StringComparison.OrdinalIgnoreCase);
        }
        Assert.Contains("\"UniqueID\": \"spacechase0.SpaceCore\"",baseManifest,StringComparison.Ordinal);
        Assert.Contains("\"MinimumVersion\": \"1.28.4\"",baseManifest,StringComparison.Ordinal);
        Assert.Contains("<Reference Include=\"SpaceCore\">",baseProject,StringComparison.Ordinal);
        Assert.Contains("<HintPath>$(SpaceCorePath)\\SpaceCore.dll</HintPath>",baseProject,StringComparison.Ordinal);
        Assert.Contains("<Private>false</Private>",baseProject,StringComparison.Ordinal);
        Assert.Contains("ValidateSpaceCoreReference",baseProject,StringComparison.Ordinal);
        Assert.DoesNotContain("C:\\",baseProject,StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("AppData",baseProject,StringComparison.OrdinalIgnoreCase);
        Assert.Contains("EnableHarmony",baseProject,StringComparison.Ordinal);
        Assert.DoesNotContain("StardewUI.dll",baseProject,StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\"UniqueID\": \"focustense.StardewUI\"",baseManifest,StringComparison.Ordinal);
        Assert.Contains("\"MinimumVersion\": \"0.6.4-unofficial-mushymato.1\"",baseManifest,StringComparison.Ordinal);
        Assert.DoesNotContain("StardewGenetics.Base",hostProject,StringComparison.Ordinal);
        Assert.DoesNotContain("StardewGenetics.Base",hostManifest,StringComparison.Ordinal);
        Assert.Contains("assets/genetics.json",baseProject,StringComparison.Ordinal);
        var officialJson=OfficialPackJson();
        Assert.Contains("\"OwnerId\": \"StardewGenetics.Base\"",officialJson,StringComparison.Ordinal);
        Assert.Equal("StardewGenetics.Host/GeneticsContent",GeneticsContentAsset.Name);
        var hostSources=Directory.GetFiles(Path.Combine(root,"StardewGenetics.Host"),"*.cs",SearchOption.AllDirectories)
            .Where(path=>!path.Contains(Path.DirectorySeparatorChar+"bin"+Path.DirectorySeparatorChar,StringComparison.Ordinal)&&
                !path.Contains(Path.DirectorySeparatorChar+"obj"+Path.DirectorySeparatorChar,StringComparison.Ordinal))
            .ToArray();
        Assert.NotEmpty(hostSources);
        foreach(var source in hostSources)
        {
            var text=File.ReadAllText(source);
            Assert.DoesNotContain("sample_vigor",text,StringComparison.Ordinal);
            Assert.DoesNotContain("StardewGenetics.Base.species",text,StringComparison.Ordinal);
        }
    }
}
