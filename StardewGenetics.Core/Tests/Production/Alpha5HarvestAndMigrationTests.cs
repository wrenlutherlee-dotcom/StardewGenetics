using System.Collections.ObjectModel;
using StardewGenetics.Core;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Runtime;

namespace StardewGenetics.Tests;

/// <summary>Alpha.5-D 定义演进：仅迁移明确旧指纹，保留相位与真实染色体副本，拒绝未知或伪造旧材料。</summary>
public sealed class Alpha5HarvestAndMigrationTests
{
    private const string Owner="Test";
    private static readonly SchemaReference Schema=new(Owner+".schema.crop",1);
    private const string CoveredSpecies=Owner+".species.crop.covered";
    private const string UncoveredSpecies=Owner+".species.crop.uncovered";
    private const string ContinuousLocus="ContinuousHarvest";
    private const string BirdLocus="BirdResistance";
    private const string RuleId=Owner+".migration.alpha5c";
    private const string ReproductionRule=Owner+".reproduction.self";
    private static readonly string[] Added={ContinuousLocus,BirdLocus};

    private sealed record Fixture(GeneticsCore Core,GeneticsCore Old);

    private static Fixture Build()
    {
        var oldSchema=new GenomeSchema(Schema,
            new[]{new ChromosomeSpec(1,100),new ChromosomeSpec(2,100)},
            new[]{
                new LocusSpec("A",1,10,new[]{new AlleleSpec("A",1),new AlleleSpec("a",0)}),
                new LocusSpec("B",1,20,new[]{new AlleleSpec("B",1),new AlleleSpec("b",0)})
            });
        var oldCore=new GeneticsCore();
        Assert.Empty(oldCore.Definitions.RegisterSchema(oldSchema));
        RegisterSpecies(oldCore,oldSchema,false);
        Assert.Empty(oldCore.ReproductionRules.Register(new(ReproductionRule,CoveredSpecies,
            ReproductionMode.SelfFertilization,TransferMode.Pollination,Array.Empty<string>())));
        oldCore.FreezeRules();

        var currentSchema=new GenomeSchema(Schema,oldSchema.Chromosomes,
            new[]{
                new LocusSpec("A",1,10,new[]{new AlleleSpec("A",1),new AlleleSpec("a",0)}),
                new LocusSpec("B",1,20,new[]{new AlleleSpec("B",1),new AlleleSpec("b",0)}),
                new LocusSpec(ContinuousLocus,1,30,new[]{new AlleleSpec("Ch",1),new AlleleSpec("ch",0)}),
                new LocusSpec(BirdLocus,1,40,new[]{new AlleleSpec("Br",1),new AlleleSpec("br",0)})
            });
        var currentCore=new GeneticsCore();
        Assert.Empty(currentCore.Definitions.RegisterSchema(currentSchema));
        RegisterSpecies(currentCore,currentSchema,true);
        Assert.Empty(currentCore.ReproductionRules.Register(new(ReproductionRule,CoveredSpecies,
            ReproductionMode.SelfFertilization,TransferMode.Pollination,Array.Empty<string>())));
        Assert.True(currentCore.DefinitionMigrations.Register(Owner,
            new DefinitionMigrationRule(RuleId,"1.0.0-alpha.5",Added)));
        currentCore.FreezeRules();
        return new(currentCore,oldCore);
    }

    private static void RegisterSpecies(GeneticsCore core,GenomeSchema schema,bool current)
    {
        var baseGenes=GeneMap(("A",new[]{"a","a"}),("B",new[]{"B","b"}));
        var covered=baseGenes.ToDictionary(pair=>pair.Key,pair=>pair.Value,StringComparer.Ordinal);
        if(current)
        {
            covered[ContinuousLocus]=new[]{"ch","ch"};
            covered[BirdLocus]=new[]{"br","br"};
        }
        var coveredGenes=new ReadOnlyDictionary<string,IReadOnlyList<string>>(covered);
        Assert.Empty(core.Definitions.RegisterSpecies(new(CoveredSpecies,schema.Identity,2,coveredGenes)));
        Assert.Empty(core.Definitions.RegisterSpecies(new(UncoveredSpecies,schema.Identity,2,baseGenes)));
        Assert.True(core.Development.Register(new(CoveredSpecies,2,2,2,2,
            Array.Empty<string>(),Array.Empty<string>(),Array.Empty<string>())));
        Assert.True(core.Development.Register(new(UncoveredSpecies,2,2,2,2,
            Array.Empty<string>(),Array.Empty<string>(),Array.Empty<string>())));
    }

    private static IReadOnlyDictionary<string,IReadOnlyList<string>> GeneMap(
        params (string Locus,string[] Alleles)[] entries)=>
        new ReadOnlyDictionary<string,IReadOnlyList<string>>(entries.ToDictionary(
            pair=>pair.Locus,pair=>(IReadOnlyList<string>)Array.AsReadOnly(pair.Alleles),
            StringComparer.Ordinal));

    private static IReadOnlyDictionary<string,IReadOnlyList<int>> IndexMap(
        params (string Locus,int[] Indices)[] entries)=>
        new ReadOnlyDictionary<string,IReadOnlyList<int>>(entries.ToDictionary(
            pair=>pair.Locus,pair=>(IReadOnlyList<int>)Array.AsReadOnly(pair.Indices),
            StringComparer.Ordinal));

    private static IReadOnlyDictionary<int,int> ChromosomeMap(params (int Number,int Copies)[] entries)=>
        new ReadOnlyDictionary<int,int>(entries.ToDictionary(pair=>pair.Number,pair=>pair.Copies));

    private static CoreSaveSnapshot OldSnapshot(Fixture fixture,string speciesId,string key)
    {
        string saveId="save-"+key;
        var save=fixture.Old.CreateSave(saveId);
        var time=new GeneticTime("test:"+saveId,1);
        fixture.Old.InitialMaterials.CreateTrackedFounder(save,speciesId,"material-"+key,1,time,
            "event-"+key,"node-"+key,"family-"+key,new Random(1));
        return save.Export(1);
    }

    private static CoreSaveSnapshot WithRecord(CoreSaveSnapshot snapshot,
        Func<GeneticRecord,GeneticRecord> change)
    {
        var materials=snapshot.Lifecycle.Materials
            .Select(tracked=>tracked with { Record=change(tracked.Record) }).ToArray();
        return snapshot with
        {
            Lifecycle=snapshot.Lifecycle with { Materials=Array.AsReadOnly(materials) }
        };
    }

    [Fact]
    public void KnownLegacyFingerprintsAddOnlyNewRecessiveLociAndKeepOldPhase()
    {
        var fixture=Build();
        var snapshot=OldSnapshot(fixture,CoveredSpecies,"covered");
        var oldRecord=snapshot.Lifecycle.Materials.Single().Record;
        var oldFingerprint=oldRecord.Material.Identity.RuleFingerprint!;
        var result=DefinitionSaveMigration.Apply(fixture.Core,"save-covered",snapshot);
        Assert.True(result.CanOpen);
        Assert.Equal(DefinitionMigrationStatus.Prepared,result.Status);
        Assert.Equal(1,result.MigratedRecords);
        Assert.Equal(2,result.AddedLoci);
        var migrated=result.Snapshot.Lifecycle.Materials.Single().Record;
        Assert.Equal("material-covered",migrated.MaterialId);
        Assert.Equal(oldRecord.Material.Kind,migrated.Material.Kind);
        Assert.Equal(oldRecord.Material.Ploidy,migrated.Material.Ploidy);
        Assert.Equal(oldRecord.Material.Genes["A"],migrated.Material.Genes["A"]);
        Assert.Equal(oldRecord.Material.Genes["B"],migrated.Material.Genes["B"]);
        Assert.Equal(oldRecord.Material.CopyIndices.ContainsKey("A"),
            migrated.Material.CopyIndices.ContainsKey("A"));
        Assert.Equal(oldRecord.Material.CopyIndices.ContainsKey("B"),
            migrated.Material.CopyIndices.ContainsKey("B"));
        if(oldRecord.Material.CopyIndices.TryGetValue("A",out var oldAIndices))
            Assert.Equal(oldAIndices,migrated.Material.CopyIndices["A"]);
        if(oldRecord.Material.CopyIndices.TryGetValue("B",out var oldBIndices))
            Assert.Equal(oldBIndices,migrated.Material.CopyIndices["B"]);
        Assert.Equal(new[]{"ch","ch"},migrated.Material.Genes[ContinuousLocus]);
        Assert.Equal(new[]{"br","br"},migrated.Material.Genes[BirdLocus]);
        Assert.Equal(new[]{0,1},migrated.Material.CopyIndices[ContinuousLocus]);
        Assert.Equal(new[]{0,1},migrated.Material.CopyIndices[BirdLocus]);
        Assert.NotEqual(oldFingerprint,migrated.Material.Identity.RuleFingerprint);
        Assert.Empty(fixture.Core.Validation.Validate(migrated,RuleCompatibility.Strict));
        Assert.Equal(oldFingerprint,oldRecord.Material.Identity.RuleFingerprint);

        var again=DefinitionSaveMigration.Apply(fixture.Core,"save-covered",result.Snapshot);
        Assert.Equal(DefinitionMigrationStatus.Current,again.Status);
        Assert.Equal(0,again.MigratedRecords);
        Assert.Equal(new[]{0,1},again.Snapshot.Lifecycle.Materials.Single().Record
            .Material.CopyIndices[ContinuousLocus]);
    }

    [Fact]
    public void UncoveredSpeciesGetsFingerprintOnlyAndDeletedCurrentLociStayDeleted()
    {
        var fixture=Build();
        var uncovered=DefinitionSaveMigration.Apply(fixture.Core,"save-uncovered",
            OldSnapshot(fixture,UncoveredSpecies,"uncovered"));
        Assert.Equal(DefinitionMigrationStatus.Prepared,uncovered.Status);
        Assert.Equal(1,uncovered.MigratedRecords);
        Assert.Equal(0,uncovered.AddedLoci);
        var uncoveredRecord=uncovered.Snapshot.Lifecycle.Materials.Single().Record;
        Assert.False(uncoveredRecord.Material.Genes.ContainsKey(ContinuousLocus));
        Assert.False(uncoveredRecord.Material.Genes.ContainsKey(BirdLocus));
        Assert.False(uncoveredRecord.Material.CopyIndices.ContainsKey(ContinuousLocus));
        Assert.False(uncoveredRecord.Material.CopyIndices.ContainsKey(BirdLocus));
        Assert.Empty(fixture.Core.Validation.Validate(uncoveredRecord,RuleCompatibility.Strict));

        var currentSave=fixture.Core.CreateSave("save-current");
        var created=fixture.Core.InitialMaterials.Create(CoveredSpecies);
        Assert.NotNull(created.Material.Identity.RuleFingerprint);
        var genes=created.Material.Genes.ToDictionary(pair=>pair.Key,pair=>pair.Value,
            StringComparer.Ordinal);
        var indices=created.Material.CopyIndices.ToDictionary(pair=>pair.Key,pair=>pair.Value,
            StringComparer.Ordinal);
        genes.Remove(ContinuousLocus);
        indices.Remove(ContinuousLocus);
        var deleted=created with { Material=created.Material with
        {
            Identity=created.Material.Identity,
            Ploidy=created.Material.Ploidy,
            Chromosomes=created.Material.Chromosomes,
            Genes=new ReadOnlyDictionary<string,IReadOnlyList<string>>(genes),
            CopyIndices=new ReadOnlyDictionary<string,IReadOnlyList<int>>(indices)
        }};
        Assert.Empty(fixture.Core.Validation.Validate(deleted,RuleCompatibility.Strict));
        currentSave.Lifecycle.Track(deleted,"material-current",1,new GeneticTime("test:current",1),
            "event-current");
        var current=DefinitionSaveMigration.Apply(fixture.Core,"save-current",currentSave.Export(1));
        Assert.Equal(DefinitionMigrationStatus.Current,current.Status);
        Assert.Equal(0,current.MigratedRecords);
        Assert.Equal(0,current.AddedLoci);
        Assert.False(current.Snapshot.Lifecycle.Materials.Single().Record
            .Material.Genes.ContainsKey(ContinuousLocus));
        Assert.True(current.Snapshot.Lifecycle.Materials.Single().Record
            .Material.Genes.ContainsKey(BirdLocus));
    }

    [Fact]
    public void UnknownFingerprintAndSpoofedLegacyLocusAreRejectedWithoutChangingSnapshot()
    {
        var fixture=Build();
        var snapshot=OldSnapshot(fixture,CoveredSpecies,"covered");
        var unknown=WithRecord(snapshot,record=>record with
        {
            Material=record.Material with
            {
                Identity=record.Material.Identity with {RuleFingerprint=new string('A',64)}
            }
        });
        var rejected=DefinitionSaveMigration.Apply(fixture.Core,"save-covered",unknown);
        Assert.Equal(DefinitionMigrationStatus.UnsupportedFingerprint,rejected.Status);
        Assert.False(rejected.CanOpen);
        Assert.Equal(0,rejected.MigratedRecords);
        Assert.Equal(new string('A',64),rejected.Snapshot.Lifecycle.Materials.Single().Record
            .Material.Identity.RuleFingerprint);

        var spoofed=WithRecord(snapshot,record=>
        {
            var genes=record.Material.Genes.ToDictionary(pair=>pair.Key,pair=>(IReadOnlyList<string>)
                Array.AsReadOnly(pair.Value.ToArray()),StringComparer.Ordinal);
            var indices=record.Material.CopyIndices.ToDictionary(pair=>pair.Key,pair=>(IReadOnlyList<int>)
                Array.AsReadOnly(pair.Value.ToArray()),StringComparer.Ordinal);
            genes.Add(ContinuousLocus,Array.AsReadOnly(new[]{"ch","ch"}));
            indices.Add(ContinuousLocus,Array.AsReadOnly(new[]{0,1}));
            return record with
            {
                Material=record.Material with
                {
                    Genes=new ReadOnlyDictionary<string,IReadOnlyList<string>>(genes),
                    CopyIndices=new ReadOnlyDictionary<string,IReadOnlyList<int>>(indices)
                }
            };
        });
        var invalid=DefinitionSaveMigration.Apply(fixture.Core,"save-covered",spoofed);
        Assert.Equal(DefinitionMigrationStatus.InvalidData,invalid.Status);
        Assert.False(invalid.CanOpen);
        Assert.Contains("unexpectedly contains",invalid.Reason,StringComparison.Ordinal);
        Assert.Same(spoofed,invalid.Snapshot);
        Assert.Equal(recordFingerprint(snapshot),recordFingerprint(invalid.Snapshot));
        Assert.True(recordHasLocus(invalid.Snapshot,ContinuousLocus));

        static string? recordFingerprint(CoreSaveSnapshot value)=>
            value.Lifecycle.Materials.Single().Record.Material.Identity.RuleFingerprint;
        static bool recordHasLocus(CoreSaveSnapshot value,string locus)=>
            value.Lifecycle.Materials.Single().Record.Material.Genes.ContainsKey(locus);
    }

    [Fact]
    public void SparsePhaseAndRealChromosomeCopiesArePreservedWhenPendingPollenAlsoMigrates()
    {
        var fixture=Build();
        var snapshot=WithRecord(OldSnapshot(fixture,CoveredSpecies,"covered"),record=>
        {
            var material=record.Material with
            {
                Ploidy=2,
                Chromosomes=ChromosomeMap((1,3),(2,1)),
                Genes=GeneMap(("A",new[]{"a","a"}),("B",new[]{"B"})),
                CopyIndices=IndexMap(("A",new[]{0,2}),("B",new[]{0}))
            };
            return record with {Material=material};
        });
        var oldRecord=snapshot.Lifecycle.Materials.Single().Record;
        var pollenMaterial=oldRecord.Material with
        {
            Kind=GeneticMaterialKind.Gamete,
            Ploidy=1,
            Chromosomes=ChromosomeMap((1,1),(2,1)),
            Genes=GeneMap(("A",new[]{"a"}),("B",new[]{"B"})),
            CopyIndices=IndexMap(("A",new[]{0}),("B",new[]{0}))
        };
        var pollen=new GeneticRecord(1,pollenMaterial);
        var transfer=new PollenTransfer("pollen-1",ReproductionRule,"mother",CoveredSpecies,"mother",
            pollen,1,10,DonorPloidy:1);
        var withPollen=snapshot with
        {
            Pollination=new PollinationSnapshot(1,Array.AsReadOnly(new[]{transfer}),Array.Empty<string>())
        };
        Assert.Empty(fixture.Core.Validation.Validate(oldRecord));

        var result=DefinitionSaveMigration.Apply(fixture.Core,"save-covered",withPollen);
        Assert.True(result.CanOpen,result.Reason);
        Assert.Equal(DefinitionMigrationStatus.Prepared,result.Status);
        Assert.Equal(2,result.MigratedRecords);
        Assert.Equal(4,result.AddedLoci);
        var migrated=result.Snapshot.Lifecycle.Materials.Single().Record.Material;
        Assert.Equal(2,migrated.Ploidy);
        Assert.Equal(new[]{0,2},migrated.CopyIndices["A"]);
        Assert.Equal(new[]{"a","a"},migrated.Genes["A"]);
        Assert.Equal(new[]{0},migrated.CopyIndices["B"]);
        Assert.Equal(new[]{"ch","ch","ch"},migrated.Genes[ContinuousLocus]);
        Assert.Equal(new[]{0,1,2},migrated.CopyIndices[ContinuousLocus]);
        Assert.Equal(new[]{"br","br","br"},migrated.Genes[BirdLocus]);
        Assert.Equal(new[]{0,1,2},migrated.CopyIndices[BirdLocus]);
        Assert.Empty(fixture.Core.Validation.Validate(
            result.Snapshot.Lifecycle.Materials.Single().Record,RuleCompatibility.Strict));

        var migratedPollen=Assert.Single(result.Snapshot.Pollination!.Pending);
        Assert.Equal("pollen-1",migratedPollen.Id);
        Assert.Equal(ReproductionRule,migratedPollen.RuleId);
        Assert.Equal("mother",migratedPollen.RecipientId);
        Assert.Equal("mother",migratedPollen.DonorId);
        Assert.Equal(1,migratedPollen.CreatedAt);
        Assert.Equal(10,migratedPollen.ExpiresAt);
        Assert.Equal(1,migratedPollen.DonorPloidy);
        Assert.Equal(GeneticMaterialKind.Gamete,migratedPollen.Pollen.Material.Kind);
        Assert.Equal(new[]{"ch"},migratedPollen.Pollen.Material.Genes[ContinuousLocus]);
        Assert.Equal(new[]{"br"},migratedPollen.Pollen.Material.Genes[BirdLocus]);
        Assert.Equal(new[]{0},migratedPollen.Pollen.Material.CopyIndices[ContinuousLocus]);
        Assert.Empty(fixture.Core.Validation.Validate(migratedPollen.Pollen,RuleCompatibility.Strict));
        Assert.False(withPollen.Pollination.Pending.Single().Pollen.Material.Genes.ContainsKey(BirdLocus));
    }
}
