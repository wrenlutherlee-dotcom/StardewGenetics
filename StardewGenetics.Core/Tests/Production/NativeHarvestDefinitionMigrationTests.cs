using System.Collections.ObjectModel;
using StardewGenetics.Core;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Content;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Host;

namespace StardewGenetics.Tests;

/// <summary>持续收获全表型对齐的旧模板迁移：识别旧 ch 默认值与缺失位点并规范为当前全 Ch。</summary>
public sealed class NativeHarvestDefinitionMigrationTests
{
    private const string Owner="Test";
    private const string Species=Owner+".species.crop.migrated";
    private const string Reproduction=Owner+".reproduction.migrated";
    private const string Locus="ContinuousHarvest";
    private static readonly SchemaReference Schema=new(Owner+".schema.migrated",1);
    private static readonly HashSet<string> NativeRepeatSlugs=new(StringComparer.Ordinal)
    {
        "ancient_fruit","blueberry","broccoli","cactus_fruit","coffee_bean","corn","cranberry",
        "eggplant","grape","green_bean","hops","hot_pepper","pineapple","strawberry","summer_squash","tomato"
    };
    private static readonly HashSet<string> LegacyPresentSlugs=new(StringComparer.Ordinal)
    {
        "grape","strawberry","tomato"
    };

    private static GenomeSchema CurrentSchema()=>new(Schema,
        new[]{new ChromosomeSpec(1,100)},
        new[]{
            new LocusSpec("A",1,10,new[]{new AlleleSpec("A",1),new AlleleSpec("a",0)}),
            new LocusSpec(Locus,1,20,new[]{new AlleleSpec("Ch",1),new AlleleSpec("ch",0)})
        });

    private static GenomeSchema InheritedSchema()=>new(Schema,
        new[]{new ChromosomeSpec(1,100)},
        new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("A",1),new AlleleSpec("a",0)})});

    private static GeneticsCore Core(bool current,bool absent,DefinitionMigrationRule? rule=null,
        bool inheritedSchema=false)
    {
        var schema=inheritedSchema?InheritedSchema():CurrentSchema();
        var core=new GeneticsCore();
        Assert.Empty(core.Definitions.RegisterSchema(schema));
        var genes=new Dictionary<string,IReadOnlyList<string>>(StringComparer.Ordinal)
        {
            ["A"]=new[]{"a","a"}
        };
        if(!absent)genes[Locus]=current?new[]{"Ch","Ch"}:new[]{"ch","ch"};
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition(Species,schema.Identity,2,genes)));
        Assert.True(core.Development.Register(new DevelopmentRule(Species,2,2,2,2,
            Array.Empty<string>(),Array.Empty<string>(),Array.Empty<string>())));
        Assert.Empty(core.ReproductionRules.Register(new ReproductionDefinition(Reproduction,Species,
            ReproductionMode.SelfFertilization,TransferMode.Pollination,Array.Empty<string>())));
        if(rule!=null)Assert.True(core.DefinitionMigrations.Register(Owner,rule));
        core.FreezeRules();
        return core;
    }

    private static CoreSaveSnapshot Snapshot(GeneticsCore core,string saveId)
    {
        var save=core.CreateSave(saveId);
        core.InitialMaterials.CreateTrackedFounder(save,Species,"material-"+saveId,1,
            new GeneticTime("test:"+saveId,1),"event-"+saveId,"node-"+saveId,"family-"+saveId,new Random(1));
        return save.Export(1);
    }

    [Fact]
    public void LegacyChTemplateDefaultMigratesEveryCopyToCurrentCh()
    {
        var old=Core(false,false);
        var oldSnapshot=Snapshot(old,"old-ch");
        var oldFingerprint=oldSnapshot.Lifecycle.Materials.Single().Record.Material.Identity.RuleFingerprint;
        var rule=new DefinitionMigrationRule(Owner+".migration.present","1.0.0-alpha.5",
            Array.Empty<string>())
        {
            PreviousDefaults=new Dictionary<string,string?>(StringComparer.Ordinal){[Locus]="ch"}
        };
        var current=Core(true,false,rule);
        var result=DefinitionSaveMigration.Apply(current,"old-ch",oldSnapshot);
        Assert.True(result.CanOpen,result.Reason);
        Assert.Equal(DefinitionMigrationStatus.Prepared,result.Status);
        Assert.Equal(1,result.MigratedRecords);
        var migrated=result.Snapshot.Lifecycle.Materials.Single().Record.Material;
        Assert.Equal(new[]{"Ch","Ch"},migrated.Genes[Locus]);
        Assert.Equal(new[]{0,1},migrated.CopyIndices[Locus]);
        Assert.Equal(new[]{"a","a"},migrated.Genes["A"]);
        Assert.NotEqual(oldFingerprint,migrated.Identity.RuleFingerprint);
        Assert.Empty(current.Validation.Validate(result.Snapshot.Lifecycle.Materials.Single().Record,RuleCompatibility.Strict));
        Assert.Equal(new[]{"ch","ch"},oldSnapshot.Lifecycle.Materials.Single().Record.Material.Genes[Locus]);
        Assert.Equal(DefinitionMigrationStatus.Current,DefinitionSaveMigration.Apply(current,"old-ch",result.Snapshot).Status);
    }

    [Fact]
    public void LegacyAbsentTemplateLocusIsAddedAsCurrentChWithRealCopyIndices()
    {
        var old=Core(false,true);
        var oldSnapshot=Snapshot(old,"old-absent");
        var rule=new DefinitionMigrationRule(Owner+".migration.absent","1.0.0-alpha.5",
            Array.Empty<string>())
        {
            PreviousDefaults=new Dictionary<string,string?>(StringComparer.Ordinal){[Locus]=null}
        };
        var current=Core(true,false,rule);
        var result=DefinitionSaveMigration.Apply(current,"old-absent",oldSnapshot);
        Assert.True(result.CanOpen,result.Reason);
        Assert.Equal(DefinitionMigrationStatus.Prepared,result.Status);
        Assert.Equal(1,result.AddedLoci);
        var migrated=result.Snapshot.Lifecycle.Materials.Single().Record;
        Assert.Equal(new[]{"Ch","Ch"},migrated.Material.Genes[Locus]);
        Assert.Equal(new[]{0,1},migrated.Material.CopyIndices[Locus]);
        Assert.Empty(current.Validation.Validate(migrated,RuleCompatibility.Strict));
    }

    [Fact]
    public void AddedLocusMayUseAnExpressedCurrentDefaultForLegacyFingerprints()
    {
        var old=Core(false,true,inheritedSchema:true);
        var oldSnapshot=Snapshot(old,"old-added");
        var rule=new DefinitionMigrationRule(Owner+".migration.added","1.0.0-alpha.5",new[]{Locus});
        var current=Core(true,false,rule);
        var result=DefinitionSaveMigration.Apply(current,"old-added",oldSnapshot);
        Assert.True(result.CanOpen,result.Reason);
        Assert.Equal(DefinitionMigrationStatus.Prepared,result.Status);
        Assert.Equal(new[]{"Ch","Ch"},result.Snapshot.Lifecycle.Materials.Single().Record.Material.Genes[Locus]);
    }

    [Fact]
    public void OfficialNativeRepeatTemplatesMatchTheirLegacyMigrationRules()
    {
        var directory=new DirectoryInfo(AppContext.BaseDirectory);
        while(directory!=null&&!File.Exists(Path.Combine(directory.FullName,"AGENTS.md")))
            directory=directory.Parent;
        Assert.NotNull(directory);
        string json=File.ReadAllText(Path.Combine(directory!.FullName,"StardewGenetics.Base","assets","genetics.json"));
        var loaded=ContentPackLoader.Load(new[]{new ContentPackSource("StardewGenetics.Base",json)});
        Assert.Empty(loaded.Errors);
        var core=Assert.IsType<GeneticsCore>(loaded.Core);
        HostEffectContracts.Register(core);
        core.FreezeRules();
        foreach(string slug in NativeRepeatSlugs)
        {
            string id="StardewGenetics.Base.species.crop."+slug;
            Assert.True(core.Definitions.TryGetSpecies(id,out var species));
            Assert.NotNull(species);
            var schema=core.Definitions.ExportSchemas().Single(item=>item.Identity==species!.Schema);
            var oldGenes=species!.InitialGenes.ToDictionary(pair=>pair.Key,
                pair=>(IReadOnlyList<string>)pair.Value.ToArray(),StringComparer.Ordinal);
            string expectedRule;
            if(LegacyPresentSlugs.Contains(slug))
            {
                oldGenes[Locus]=Enumerable.Repeat("ch",species.InitialPloidy).ToArray();
                expectedRule="StardewGenetics.Base.migration.alpha5d-continuous-present-v1";
            }
            else
            {
                oldGenes.Remove(Locus);
                expectedRule="StardewGenetics.Base.migration.alpha5d-continuous-absent-v1";
            }
            var oldSpecies=species with { InitialGenes=oldGenes };
            var oldFingerprint=DefinitionFingerprint.Compute(schema,oldSpecies);
            Assert.NotEqual(DefinitionFingerprint.Compute(schema,species),oldFingerprint);
            Assert.True(core.DefinitionMigrations.TryFind(id,oldFingerprint,out var rule),id);
            Assert.NotNull(rule);
            Assert.Equal(expectedRule,rule!.Id);
        }
    }

    [Fact]
    public void LegacyAutomaticContinuousCropFingerprintMigratesToCompletedHostTemplate()
    {
        var directory=new DirectoryInfo(AppContext.BaseDirectory);
        while(directory!=null&&!File.Exists(Path.Combine(directory.FullName,"AGENTS.md")))
            directory=directory.Parent;
        Assert.NotNull(directory);
        var json=File.ReadAllText(Path.Combine(directory!.FullName,"StardewGenetics.Base","assets","genetics.json"));
        var loaded=ContentPackLoader.Load(new[]{new ContentPackSource("StardewGenetics.Base",json)});
        Assert.Empty(loaded.Errors);
        var core=Assert.IsType<GeneticsCore>(loaded.Core);
        HostEffectContracts.Register(core);
        var session=new RegistrationSession(core);
        var crops=new[]
        {
            new HostDefaultCropCandidate("Example.Regrow","Example.RegrowHarvest",true,true)
        };
        Assert.Equal(1,HostDefaultCropRegistration.Register(core,session.ForOwner("StardewGenetics.Base"),
            "StardewGenetics.Base","StardewGenetics.Base.species.crop.parsnip",crops,_=>{}));
        session.Close();
        core.FreezeRules();
        string speciesId=HostDefaultCropRegistration.SpeciesId("StardewGenetics.Base","Example.Regrow");
        Assert.True(core.Definitions.TryGetSpecies(speciesId,out var species));
        Assert.NotNull(species);
        Assert.True(core.Definitions.TryGetSchema(species!.Schema,out var schema));
        Assert.NotNull(schema);
        var save=core.CreateSave("old-auto");
        core.InitialMaterials.CreateTrackedFounder(save,speciesId,"material-old-auto",1,
            new GeneticTime("test:old-auto",1),"event-old","node-old","family-old",new Random(2));
        var current=save.Export(1);
        var tracked=current.Lifecycle.Materials.Single();
        var material=tracked.Record.Material;
        var oldGenes=material.Genes.Where(pair=>pair.Key!="ContinuousHarvest"&&pair.Key!="RegrowthRate")
            .ToDictionary(pair=>pair.Key,pair=>pair.Value,StringComparer.Ordinal);
        var oldCopyIndices=material.CopyIndices.Where(pair=>pair.Key!="ContinuousHarvest"&&pair.Key!="RegrowthRate")
            .ToDictionary(pair=>pair.Key,pair=>pair.Value,StringComparer.Ordinal);
        var oldSpeciesGenes=species.InitialGenes.Where(pair=>pair.Key!="ContinuousHarvest"&&pair.Key!="RegrowthRate")
            .ToDictionary(pair=>pair.Key,pair=>pair.Value,StringComparer.Ordinal);
        var oldSpecies=species with
        {
            InitialGenes=new ReadOnlyDictionary<string,IReadOnlyList<string>>(oldSpeciesGenes)
        };
        string oldFingerprint=DefinitionFingerprint.Compute(schema!,oldSpecies);
        Assert.True(core.DefinitionMigrations.TryFind(speciesId,oldFingerprint,out var rule));
        Assert.Equal("StardewGenetics.Base.migration.alpha5d-auto-continuous-defaults-v1",rule!.Id);
        var oldMaterial=material with
        {
            Identity=material.Identity with { RuleFingerprint=oldFingerprint },
            Genes=new ReadOnlyDictionary<string,IReadOnlyList<string>>(oldGenes),
            CopyIndices=new ReadOnlyDictionary<string,IReadOnlyList<int>>(oldCopyIndices)
        };
        var oldSnapshot=current with
        {
            Lifecycle=current.Lifecycle with
            {
                Materials=Array.AsReadOnly(new[]
                {
                    tracked with { Record=tracked.Record with { Material=oldMaterial } }
                })
            }
        };
        var result=DefinitionSaveMigration.Apply(core,"old-auto",oldSnapshot);
        Assert.True(result.CanOpen,result.Reason);
        Assert.Equal(DefinitionMigrationStatus.Prepared,result.Status);
        Assert.Equal(1,result.MigratedRecords);
        var migrated=result.Snapshot.Lifecycle.Materials.Single().Record;
        Assert.Equal(Enumerable.Repeat("Ch",species.InitialPloidy),migrated.Material.Genes["ContinuousHarvest"]);
        Assert.Equal(Enumerable.Repeat("r",species.InitialPloidy),migrated.Material.Genes["RegrowthRate"]);
        Assert.Equal(new[]{0,1},migrated.Material.CopyIndices["ContinuousHarvest"]);
        Assert.Empty(core.Validation.Validate(migrated,RuleCompatibility.Strict));
        Assert.Equal(DefinitionMigrationStatus.Current,
            DefinitionSaveMigration.Apply(core,"old-auto",result.Snapshot).Status);
    }
}
