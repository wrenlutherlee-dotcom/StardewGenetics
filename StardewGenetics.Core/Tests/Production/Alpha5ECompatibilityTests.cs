using System.Collections.ObjectModel;
using StardewGenetics.Core;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Events;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Inheritance;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Host;

namespace StardewGenetics.Tests;

/// <summary>Alpha.5-E 旧存档兼容：多类材料、配子、载体、待处理授粉、扩展任务与回执的一次性迁移边界。</summary>
public sealed class Alpha5ECompatibilityTests
{
    private const string Owner="Test";
    private static readonly SchemaReference Schema=new(Owner+".schema.alpha5e",1);
    private const string SpeciesId=Owner+".species.alpha5e";
    private const string ContinuousLocus="ContinuousHarvest";
    private const string BirdLocus="BirdResistance";
    private const string RuleId=Owner+".migration.alpha5e";
    private const string ReproductionRule=Owner+".reproduction.alpha5e";
    private const string CarrierDefinitionId=Owner+".carrier.alpha5e";
    private const string LoadedCarrierResource="(O)loaded.alpha5e";
    private const string BlankCarrierResource="(O)blank.alpha5e";
    private const string SeedItem="(O)seed.alpha5e";
    private const string PlantItem="(O)plant.alpha5e";
    private const string HarvestItem="(O)harvest.alpha5e";
    private static readonly string[] Added={ContinuousLocus,BirdLocus};

    private sealed record Fixture(GeneticsCore Core,GeneticsCore Old);

    private static Fixture Build()
    {
        var oldSchema=new GenomeSchema(Schema,
            new[]{new ChromosomeSpec(1,100),new ChromosomeSpec(2,100)},
            new[]{
                new LocusSpec("A",1,10,new[]{new AlleleSpec("A",1),new AlleleSpec("a",0)}),
                new LocusSpec("B",2,20,new[]{new AlleleSpec("B",1),new AlleleSpec("b",0)})
            });
        var oldCore=new GeneticsCore();
        Assert.Empty(oldCore.Definitions.RegisterSchema(oldSchema));
        Assert.Empty(oldCore.Definitions.RegisterSpecies(new(SpeciesId,Schema,2,
            GeneMap(("A",new[]{"a","a"}),("B",new[]{"B","b"})))));
        Assert.Empty(oldCore.ReproductionRules.Register(new(ReproductionRule,SpeciesId,
            ReproductionMode.SelfFertilization,TransferMode.Pollination,Array.Empty<string>())));
        Assert.True(oldCore.InheritanceDefinitions.RegisterCarrier(
            new InheritanceCarrierDefinition(CarrierDefinitionId,LoadedCarrierResource,BlankCarrierResource)));
        oldCore.FreezeRules();

        var currentSchema=new GenomeSchema(Schema,oldSchema.Chromosomes,
            new[]{
                new LocusSpec("A",1,10,new[]{new AlleleSpec("A",1),new AlleleSpec("a",0)}),
                new LocusSpec("B",2,20,new[]{new AlleleSpec("B",1),new AlleleSpec("b",0)}),
                new LocusSpec(ContinuousLocus,1,30,new[]{new AlleleSpec("Ch",1),new AlleleSpec("ch",0)}),
                new LocusSpec(BirdLocus,2,40,new[]{new AlleleSpec("Br",1),new AlleleSpec("br",0)})
            });
        var currentCore=new GeneticsCore();
        Assert.Empty(currentCore.Definitions.RegisterSchema(currentSchema));
        Assert.Empty(currentCore.Definitions.RegisterSpecies(new(SpeciesId,Schema,2,
            GeneMap(("A",new[]{"a","a"}),("B",new[]{"B","b"}),("ContinuousHarvest",new[]{"ch","ch"}),
                ("BirdResistance",new[]{"br","br"})))));
        Assert.Empty(currentCore.ReproductionRules.Register(new(ReproductionRule,SpeciesId,
            ReproductionMode.SelfFertilization,TransferMode.Pollination,Array.Empty<string>())));
        Assert.True(currentCore.InheritanceDefinitions.RegisterCarrier(
            new InheritanceCarrierDefinition(CarrierDefinitionId,LoadedCarrierResource,BlankCarrierResource)));
        Assert.True(currentCore.Bindings.Register(new("stardew",SeedItem,MaterialRoles.Seed,SpeciesId)));
        Assert.True(currentCore.Bindings.Register(new("stardew",PlantItem,MaterialRoles.Plant,SpeciesId)));
        Assert.True(currentCore.Bindings.Register(new("stardew",HarvestItem,MaterialRoles.Harvest,SpeciesId)));
        Assert.True(currentCore.DefinitionMigrations.Register(Owner,
            new DefinitionMigrationRule(RuleId,"1.0.0-alpha.5",Added)));
        currentCore.FreezeRules();
        return new(currentCore,oldCore);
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

    [Fact]
    public void LegacySaveMigratesAllMaterialKindsCarriersExtensionsPollinationAndReceiptsAtomically()
    {
        var fixture=Build();
        const string saveId="save-alpha5e";
        var save=fixture.Old.CreateSave(saveId);
        var time=new GeneticTime("test:"+saveId,10);
        var normal=fixture.Old.InitialMaterials.Create(SpeciesId);
        save.Lifecycle.Track(normal,"material-normal",2,time,"event-normal");
        var sparseRecord=new GeneticRecord(1,normal.Material with
        {
            Chromosomes=ChromosomeMap((1,3),(2,1)),
            Genes=GeneMap(("A",new[]{"a","a"}),("B",new[]{"B"})),
            CopyIndices=IndexMap(("A",new[]{0,2}),("B",new[]{0}))
        });
        save.Lifecycle.Track(sparseRecord,"material-sparse",1,time,"event-sparse",
            HistoryLevel.Standard);
        Assert.True(save.Lifecycle.ChangeState("material-sparse","core.stored",
            new GeneticTime("test:"+saveId,11),"event-store","test.store"));
        var gameteRecord=new GeneticRecord(1,normal.Material with
        {
            Kind=GeneticMaterialKind.Gamete,
            Ploidy=1,
            Chromosomes=ChromosomeMap((1,1),(2,1)),
            Genes=GeneMap(("A",new[]{"a"}),("B",new[]{"B"})),
            CopyIndices=IndexMap(("A",new[]{0}),("B",new[]{0}))
        });
        save.Lifecycle.Track(gameteRecord,"material-gamete",1,time,"event-gamete");
        var nonBalanced=new GeneticRecord(1,gameteRecord.Material with
        {
            Chromosomes=ChromosomeMap((1,2),(2,1)),
            Genes=GeneMap(("A",new[]{"a","A"})),
            CopyIndices=IndexMap(("A",new[]{0,1}))
        });
        save.Lifecycle.Track(nonBalanced,"material-nonbalanced",1,time,"event-nonbalanced");
        var missingOldLocus=new GeneticRecord(1,normal.Material with
        {
            Chromosomes=ChromosomeMap((1,2),(2,2)),
            Genes=GeneMap(("A",new[]{"a","a"})),
            CopyIndices=IndexMap(("A",new[]{0,1}))
        });
        save.Lifecycle.Track(missingOldLocus,"material-missing-old",1,time,"event-missing-old");
        var deletedChromosome=new GeneticRecord(1,normal.Material with
        {
            Chromosomes=ChromosomeMap((1,2),(2,0)),
            Genes=GeneMap(("A",new[]{"a","a"})),
            CopyIndices=IndexMap(("A",new[]{0,1}))
        });
        save.Lifecycle.Track(deletedChromosome,"material-deleted-chromosome",1,time,"event-deleted");
        var carrierPayload=new InheritanceCarrierPayload(CarrierDefinitionId,LoadedCarrierResource,SpeciesId,
            Schema,"A",0,"a","material-normal",time,"trace-alpha5e");
        var carrier=new InheritanceCarrier(1,carrierPayload);
        Assert.NotNull(save.Lifecycle.TrackCarrier(carrier,"material-carrier",1,time,"event-carrier"));
        Assert.True(save.Extensions.TryWrite("Test.Owner","breeding-v1",1,"{\"batches\":[]}",0));
        var pollen=new GeneticRecord(1,gameteRecord.Material);
        var transfer=new PollenTransfer("pollen-alpha5e",ReproductionRule,"mother",SpeciesId,"mother",
            pollen,1,10,DonorPloidy:1);
        var snapshot=save.Export(1) with
        {
            Pollination=new PollinationSnapshot(1,Array.AsReadOnly(new[]{transfer}),Array.Empty<string>())
        };
        string extensions=System.Text.Json.JsonSerializer.Serialize(snapshot.Extensions);
        var lineageBefore=snapshot.Lifecycle.Materials.ToDictionary(material=>material.Record.MaterialId!,
            material=>material.Record.Lineage);

        var result=DefinitionSaveMigration.Apply(fixture.Core,saveId,snapshot);
        Assert.True(result.CanOpen,result.Reason);
        Assert.Equal(DefinitionMigrationStatus.Prepared,result.Status);
        Assert.Equal(snapshot.Lifecycle.Materials.Count+1,result.MigratedRecords);
        Assert.Same(snapshot.Lineage,result.Snapshot.Lineage);
        Assert.Same(snapshot.Lifecycle.Carriers,result.Snapshot.Lifecycle.Carriers);
        Assert.Same(snapshot.Lifecycle.History,result.Snapshot.Lifecycle.History);
        Assert.Same(snapshot.Extensions,result.Snapshot.Extensions);
        Assert.Equal(extensions,System.Text.Json.JsonSerializer.Serialize(result.Snapshot.Extensions));
        Assert.Equal(1,result.Snapshot.Extensions.Entries.Single(entry=>
            entry.OwnerId=="Test.Owner"&&entry.Key=="breeding-v1").Revision);
        Assert.Equal(snapshot.Lifecycle.Materials.Count,result.Snapshot.Lifecycle.Materials.Count);
        foreach(var material in result.Snapshot.Lifecycle.Materials)
        {
            var id=material.Record.MaterialId!;
            Assert.Equal(lineageBefore[id],material.Record.Lineage);
            var oldMaterial=snapshot.Lifecycle.Materials.Single(item=>item.Record.MaterialId==id);
            Assert.Equal(oldMaterial.State,material.State);
            Assert.Equal(oldMaterial.Quantity,material.Quantity);
            Assert.Equal(oldMaterial.Record.Material.Kind,material.Record.Material.Kind);
            Assert.Equal(oldMaterial.Record.Material.Ploidy,material.Record.Material.Ploidy);
            Assert.Equal(oldMaterial.Record.Material.Chromosomes,material.Record.Material.Chromosomes);
            Assert.Equal(oldMaterial.Record.Material.Genes["A"],material.Record.Material.Genes["A"]);
            if(material.Record.Material.Genes.ContainsKey("B"))
                Assert.Equal(oldMaterial.Record.Material.Genes["B"],material.Record.Material.Genes["B"]);
            Assert.Empty(fixture.Core.Validation.Validate(material.Record,RuleCompatibility.Strict));
        }
        var migratedNormal=result.Snapshot.Lifecycle.Materials.Single(item=>
            item.Record.MaterialId=="material-normal");
        Assert.Equal(new[]{"ch","ch"},migratedNormal.Record.Material.Genes[ContinuousLocus]);
        Assert.Equal(new[]{"br","br"},migratedNormal.Record.Material.Genes[BirdLocus]);
        var migratedSparse=result.Snapshot.Lifecycle.Materials.Single(item=>
            item.Record.MaterialId=="material-sparse");
        Assert.Equal(new[]{0,2},migratedSparse.Record.Material.CopyIndices["A"]);
        Assert.Equal(new[]{0},migratedSparse.Record.Material.CopyIndices["B"]);
        Assert.Equal(new[]{"ch","ch","ch"},migratedSparse.Record.Material.Genes[ContinuousLocus]);
        Assert.Equal(new[]{"br"},migratedSparse.Record.Material.Genes[BirdLocus]);
        var migratedGamete=result.Snapshot.Lifecycle.Materials.Single(item=>
            item.Record.MaterialId=="material-gamete");
        Assert.Equal(GeneticMaterialKind.Gamete,migratedGamete.Record.Material.Kind);
        Assert.Equal(new[]{"ch"},migratedGamete.Record.Material.Genes[ContinuousLocus]);
        Assert.Equal(new[]{"br"},migratedGamete.Record.Material.Genes[BirdLocus]);
        var migratedNonBalanced=result.Snapshot.Lifecycle.Materials.Single(item=>
            item.Record.MaterialId=="material-nonbalanced");
        Assert.Equal(new[]{"ch","ch"},migratedNonBalanced.Record.Material.Genes[ContinuousLocus]);
        Assert.Equal(new[]{"br"},migratedNonBalanced.Record.Material.Genes[BirdLocus]);
        var migratedMissing=result.Snapshot.Lifecycle.Materials.Single(item=>
            item.Record.MaterialId=="material-missing-old");
        Assert.False(migratedMissing.Record.Material.Genes.ContainsKey("B"));
        Assert.True(migratedMissing.Record.Material.Genes.ContainsKey(BirdLocus));
        var migratedDeleted=result.Snapshot.Lifecycle.Materials.Single(item=>
            item.Record.MaterialId=="material-deleted-chromosome");
        Assert.True(migratedDeleted.Record.Material.Genes.ContainsKey(ContinuousLocus));
        Assert.False(migratedDeleted.Record.Material.Genes.ContainsKey(BirdLocus));

        var migratedPollen=Assert.Single(result.Snapshot.Pollination!.Pending);
        Assert.Equal("pollen-alpha5e",migratedPollen.Id);
        Assert.Equal(ReproductionRule,migratedPollen.RuleId);
        Assert.Equal(10,migratedPollen.ExpiresAt);
        Assert.Equal(GeneticMaterialKind.Gamete,migratedPollen.Pollen.Material.Kind);
        Assert.Equal(new[]{"ch"},migratedPollen.Pollen.Material.Genes[ContinuousLocus]);
        Assert.Equal(new[]{"br"},migratedPollen.Pollen.Material.Genes[BirdLocus]);

        var repeated=DefinitionSaveMigration.Apply(fixture.Core,saveId,snapshot);
        Assert.Equal(CoreSaveCodec.Encode(result.Snapshot),CoreSaveCodec.Encode(repeated.Snapshot));
        var current=DefinitionSaveMigration.Apply(fixture.Core,saveId,result.Snapshot);
        Assert.Equal(DefinitionMigrationStatus.Current,current.Status);
        Assert.Equal(0,current.MigratedRecords);
        Assert.Equal(0,current.AddedLoci);

        var receipt=new TransactionReceipt("old-receipt","fingerprint",1)
        {
            Events=Array.AsReadOnly(new[]{new GeneticEvent("old-receipt",0,1,"core.test","subject","{}")})
        };
        var checkpoint=new TransactionCheckpoint(1,snapshot,Array.AsReadOnly(new[]{receipt}));
        string encoded=TransactionCheckpointCodec.Encode(checkpoint);
        Assert.True(TransactionCheckpointCodec.TryDecode(encoded,out var decoded));
        Assert.NotNull(decoded);
        var migratedCheckpoint=decoded! with { State=result.Snapshot };
        string migratedEncoded=TransactionCheckpointCodec.Encode(migratedCheckpoint);
        Assert.True(TransactionCheckpointCodec.TryDecode(migratedEncoded,out var readBack));
        Assert.NotNull(readBack);
        Assert.Equal(1,readBack!.State.Revision);
        var storedReceipt=Assert.Single(readBack.Receipts);
        Assert.Equal("old-receipt",storedReceipt.Id);
        Assert.Equal("fingerprint",storedReceipt.Fingerprint);
        Assert.Equal("core.test",Assert.Single(storedReceipt.Events).Type);
        Assert.Equal(1,decoded.State.Revision);
        Assert.Equal(snapshot.Revision,result.Snapshot.Revision);

        string binding=MaterialBindingCodec.Encode(new MaterialBinding(1,saveId,"material-normal"));
        var migratedMaterial=result.Snapshot.Lifecycle.Materials.Single(item=>
            item.Record.MaterialId=="material-normal");
        var lookup=HostMaterialEntityLookupLogic.ResolveItem(binding,SeedItem,2,saveId,
            fixture.Core.Bindings,id=>id=="material-normal"?migratedMaterial:null);
        Assert.Equal(HostMaterialLookupStatus.Available,lookup.Status);
        Assert.Equal("material-normal",lookup.MaterialId);
    }

    [Fact]
    public void HostDefinitionMigrationGateBlocksWritesUntilBothLayersConfirmAndQuickSaveUsesSameLoadPath()
    {
        var (core,_)=B02TestSupportForMigration();
        using var session=HostSaveSession.Open(core,"save-gate",null);
        Assert.True(session.CanBeginTransaction);
        session.BeginDefinitionMigrationPending();
        Assert.False(session.CanBeginTransaction);
        Assert.Throws<InvalidOperationException>(()=>session.Capture());
        Assert.Throws<InvalidOperationException>(()=>session.CaptureForSaving());
        session.ConfirmDefinitionMigration();
        Assert.True(session.CanBeginTransaction);
        Assert.NotNull(session.Capture());

        string entry=File.ReadAllText(Path.Combine(RepoRoot(),"StardewGenetics.Host","ModEntry.cs"));
        Assert.Contains("OpenSaveSession(quickLoad:quickLoadPending);",entry,StringComparison.Ordinal);
        int open=entry.IndexOf("private void OpenSaveSession(bool quickLoad=false)",StringComparison.Ordinal);
        int migration=entry.IndexOf("DefinitionSaveMigration.Apply(core,saveId,loadedDefinitionCheckpoint.State);",
            open,StringComparison.Ordinal);
        int sessionOpen=entry.IndexOf("save=recoveredSession??HostSaveSession.Open(core,saveId,sessionSaved);",
            migration,StringComparison.Ordinal);
        Assert.True(open>=0&&migration>open&&sessionOpen>migration);
    }

    private static (GeneticsCore Core,CoreSaveSnapshot Snapshot) B02TestSupportForMigration()
    {
        var core=new GeneticsCore();
        core.FreezeRules();
        return (core,core.CreateSave("save-gate").Export(0));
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
}
