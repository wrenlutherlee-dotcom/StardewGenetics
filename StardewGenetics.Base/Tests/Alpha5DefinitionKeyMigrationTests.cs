using System.Globalization;
using StardewGenetics.Core;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

/// <summary>Alpha.5-D Base 品种、图鉴基因型与检测键迁移及 Host 协调门。</summary>
public sealed class Alpha5DefinitionKeyMigrationTests
{
    private static readonly string[] Added={
        BaseOfficialContent.ContinuousHarvestLocusId,BaseOfficialContent.BirdResistanceLocusId
    };

    private static GenomeSchema OldSchema(GenomeSchema schema)=>new(schema.Identity,schema.Chromosomes,
        Array.AsReadOnly(schema.Loci.Where(locus=>!Added.Contains(locus.Id,StringComparer.Ordinal)).ToArray()));

    private static GeneticRecord WithoutLoci(GeneticRecord source,params string[] loci)
    {
        var genes=source.Material.Genes.Where(pair=>!loci.Contains(pair.Key,StringComparer.Ordinal))
            .ToDictionary(pair=>pair.Key,pair=>(IReadOnlyList<string>)Array.AsReadOnly(pair.Value.ToArray()),
                StringComparer.Ordinal);
        var indices=source.Material.CopyIndices.Where(pair=>!loci.Contains(pair.Key,StringComparer.Ordinal))
            .ToDictionary(pair=>pair.Key,pair=>(IReadOnlyList<int>)Array.AsReadOnly(pair.Value.ToArray()),
                StringComparer.Ordinal);
        return source with
        {
            Material=source.Material with
            {
                Genes=new System.Collections.ObjectModel.ReadOnlyDictionary<string,IReadOnlyList<string>>(genes),
                CopyIndices=new System.Collections.ObjectModel.ReadOnlyDictionary<string,IReadOnlyList<int>>(indices)
            }
        };
    }

    private static GeneticRecord WithLocus(GeneticRecord source,string locus,string[] alleles,int[] indices)
    {
        var genes=source.Material.Genes.ToDictionary(pair=>pair.Key,
            pair=>(IReadOnlyList<string>)Array.AsReadOnly(pair.Value.ToArray()),StringComparer.Ordinal);
        var positions=source.Material.CopyIndices.ToDictionary(pair=>pair.Key,
            pair=>(IReadOnlyList<int>)Array.AsReadOnly(pair.Value.ToArray()),StringComparer.Ordinal);
        genes[locus]=Array.AsReadOnly(alleles);
        positions[locus]=Array.AsReadOnly(indices);
        return source with
        {
            Material=source.Material with
            {
                Genes=new System.Collections.ObjectModel.ReadOnlyDictionary<string,IReadOnlyList<string>>(genes),
                CopyIndices=new System.Collections.ObjectModel.ReadOnlyDictionary<string,IReadOnlyList<int>>(positions)
            }
        };
    }

    private static List<GenotypeGeneEntry> GeneEntries(GeneticRecord record)=>record.Material.Genes
        .OrderBy(pair=>pair.Key,StringComparer.Ordinal)
        .Select(pair=>new GenotypeGeneEntry{LocusId=pair.Key,Alleles=pair.Value.ToList()}).ToList();

    private static SpeciesDefinition Species(GeneticsCatalog catalog,string speciesId)=>
        catalog.Species.Single(species=>species.Id==speciesId);

    private static GenomeSchema Schema(GeneticsCatalog catalog,SpeciesDefinition species)=>
        catalog.Schemas.Single(schema=>schema.Identity==species.Schema);

    private static GeneticRecord SparseHighCopyStrawberry(GeneticsCore core,SpeciesDefinition strawberry,
        GenomeSchema currentSchema,GenomeSchema oldSchema)
    {
        var current=core.InitialMaterials.Create(strawberry.Id);
        var old=WithoutLoci(current,Added);
        var copies=old.Material.Chromosomes.ToDictionary(pair=>pair.Key,_=>8);
        var genes=old.Material.Genes.ToDictionary(pair=>pair.Key,
            pair=>(IReadOnlyList<string>)Array.AsReadOnly(pair.Value.ToArray()),StringComparer.Ordinal);
        var indices=new Dictionary<string,IReadOnlyList<int>>(StringComparer.Ordinal);
        foreach(string locus in genes.Keys)
            indices[locus]=Array.AsReadOnly(new[]{0,1,2,3});
        var material=old.Material with
        {
            Identity=old.Material.Identity with { Schema=oldSchema.Identity },
            Ploidy=4,
            Chromosomes=new System.Collections.ObjectModel.ReadOnlyDictionary<int,int>(copies),
            Genes=new System.Collections.ObjectModel.ReadOnlyDictionary<string,IReadOnlyList<string>>(genes),
            CopyIndices=new System.Collections.ObjectModel.ReadOnlyDictionary<string,IReadOnlyList<int>>(indices)
        };
        return new GeneticRecord(1,material);
    }

    private static GeneticRecord ExtendLegacySparse(GeneticRecord oldRecord,
        GeneticsCore core,SpeciesDefinition strawberry,GenomeSchema currentSchema)
    {
        var currentFingerprint=core.InitialMaterials.Create(strawberry.Id).Material.Identity.RuleFingerprint!;
        var genes=oldRecord.Material.Genes.ToDictionary(pair=>pair.Key,
            pair=>(IReadOnlyList<string>)Array.AsReadOnly(pair.Value.ToArray()),StringComparer.Ordinal);
        var indices=oldRecord.Material.CopyIndices.ToDictionary(pair=>pair.Key,
            pair=>(IReadOnlyList<int>)Array.AsReadOnly(pair.Value.ToArray()),StringComparer.Ordinal);
        foreach(string added in Added)
        {
            var locus=currentSchema.Loci.Single(item=>item.Id==added);
            int copies=oldRecord.Material.Chromosomes.GetValueOrDefault(locus.Chromosome,
                oldRecord.Material.Ploidy);
            string allele=strawberry.InitialGenes[added][0];
            genes[added]=Array.AsReadOnly(Enumerable.Repeat(allele,copies).ToArray());
            indices[added]=Array.AsReadOnly(Enumerable.Range(0,copies).ToArray());
        }
        return oldRecord with
        {
            Material=oldRecord.Material with
            {
                Identity=oldRecord.Material.Identity with
                {
                    Schema=currentSchema.Identity,
                    RuleFingerprint=currentFingerprint
                },
                Genes=new System.Collections.ObjectModel.ReadOnlyDictionary<string,IReadOnlyList<string>>(genes),
                CopyIndices=new System.Collections.ObjectModel.ReadOnlyDictionary<string,IReadOnlyList<int>>(indices)
            }
        };
    }

    [Fact]
    public void VarietyKeysMigrateForEverySpeciesWithoutAddingLociAbsentFromTheirTemplate()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var state=new VarietySaveState();
        var originals=new Dictionary<string,VarietyRecord>(StringComparer.Ordinal);
        var expectedKeys=new Dictionary<string,string>(StringComparer.Ordinal);
        for(int index=0;index<catalog.Species.Count;index++)
        {
            var species=catalog.Species[index];
            var currentSchema=Schema(catalog,species);
            var current=core.InitialMaterials.Create(species.Id);
            var oldRecord=WithoutLoci(current,Added);
            Assert.True(VarietyGenotypeIdentity.TryCreate(oldRecord,OldSchema(currentSchema),out string? oldKey));
            Assert.NotNull(oldKey);
            var id="var-"+index.ToString("x32",CultureInfo.InvariantCulture);
            var name="Alpha5 Variety "+index.ToString(CultureInfo.InvariantCulture);
            var record=new VarietyRecord(id,species.Id,oldKey!,name,index);
            state.Varieties.Add(record);
            originals.Add(id,record);
            var expected=Added.Any(species.InitialGenes.ContainsKey)?current:oldRecord;
            Assert.True(VarietyGenotypeIdentity.TryCreate(expected,currentSchema,out string? expectedKey));
            Assert.NotNull(expectedKey);
            expectedKeys.Add(id,expectedKey!);
        }
        Assert.Equal(60,state.Varieties.Count);
        var outcome=DefinitionKeyMigration.MigrateVariety(state,catalog,out var migrated);
        Assert.True(outcome.Success,outcome.Error);
        Assert.True(outcome.Changed);
        Assert.NotNull(migrated);
        Assert.Equal(state.Varieties.Count,migrated!.Varieties.Count);
        Assert.Equal(state.Varieties.Count,migrated.Varieties.Select(record=>record.GenotypeKey)
            .Distinct(StringComparer.Ordinal).Count());
        foreach(var record in migrated.Varieties)
        {
            var original=originals[record.VarietyId];
            Assert.Equal(original.SpeciesId,record.SpeciesId);
            Assert.Equal(original.Name,record.Name);
            Assert.Equal(original.RegisteredDay,record.RegisteredDay);
            Assert.NotEqual(original.GenotypeKey,record.GenotypeKey);
            Assert.Equal(expectedKeys[record.VarietyId],record.GenotypeKey);
        }
        var repeated=DefinitionKeyMigration.MigrateVariety(migrated,catalog,out var unchanged);
        Assert.True(repeated.Success,repeated.Error);
        Assert.False(repeated.Changed);
        Assert.Same(migrated,unchanged);
    }

    [Fact]
    public void CodexKeysAndDetectionsMigrateForEverySpeciesAndPreserveKnowledge()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var state=new CodexSaveState{Difficulty=ResearchDifficulty.Hard};
        var levels=new Dictionary<string,KnowledgeLevel>(StringComparer.Ordinal);
        var oldKeys=new Dictionary<string,string>(StringComparer.Ordinal);
        var expectedKeys=new Dictionary<string,string>(StringComparer.Ordinal);
        var expectedGenes=new Dictionary<string,IReadOnlyDictionary<string,IReadOnlyList<string>>>(StringComparer.Ordinal);
        for(int index=0;index<catalog.Species.Count;index++)
        {
            var species=catalog.Species[index];
            var currentSchema=Schema(catalog,species);
            var current=core.InitialMaterials.Create(species.Id);
            var oldRecord=WithoutLoci(current,Added);
            string? oldKey=GenotypeSignature.Compute(oldRecord,OldSchema(currentSchema));
            Assert.NotNull(oldKey);
            var level=(KnowledgeLevel)(index%3+1);
            levels.Add(species.Id,level);
            oldKeys.Add(species.Id,oldKey!);
            state.Genotypes.Add(new GenotypeKnowledgeEntry
            {
                SpeciesId=species.Id,
                SchemaId=currentSchema.Identity.Id,
                SchemaVersion=currentSchema.Identity.Version,
                Ploidy=current.Material.Ploidy,
                Level=level,
                GenotypeKey=oldKey!,
                Genes=GeneEntries(oldRecord)
            });
            state.Detections.Add(new MaterialDetectionEntry
            {
                MaterialId="detection-"+index.ToString(CultureInfo.InvariantCulture),
                SpeciesId=species.Id,
                SchemaId=currentSchema.Identity.Id,
                SchemaVersion=currentSchema.Identity.Version,
                GenotypeKey=oldKey!,
                Level=KnowledgeLevel.Mastered
            });
            var expected=Added.Any(species.InitialGenes.ContainsKey)?current:oldRecord;
            string? expectedKey=GenotypeSignature.Compute(expected,currentSchema);
            Assert.NotNull(expectedKey);
            expectedKeys.Add(species.Id,expectedKey!);
            expectedGenes.Add(species.Id,expected.Material.Genes);
        }
        state.Species.Add(new SpeciesKnowledgeEntry
        {
            SpeciesId=BaseOfficialContent.StrawberrySpeciesId,
            SchemaId=BaseOfficialContent.StrawberrySchemaId,
            SchemaVersion=1,
            Level=KnowledgeLevel.Observed,
            ObservedPloidies={4}
        });
        state.Traits.Add(new TraitKnowledgeEntry
        {
            SpeciesId=BaseOfficialContent.StrawberrySpeciesId,
            SchemaId=BaseOfficialContent.StrawberrySchemaId,
            SchemaVersion=1,
            EffectId=BaseOfficialContent.ContinuousHarvestEffectId,
            Level=KnowledgeLevel.Observed
        });
        state.Alleles.Add(new AlleleKnowledgeEntry
        {
            SpeciesId=BaseOfficialContent.StrawberrySpeciesId,
            SchemaId=BaseOfficialContent.StrawberrySchemaId,
            SchemaVersion=1,
            LocusId="GrowthRate",
            AlleleId="A",
            Level=KnowledgeLevel.Observed
        });
        var oldSnapshot=state.Genotypes.ToDictionary(entry=>entry.SpeciesId,entry=>entry.GenotypeKey,
            StringComparer.Ordinal);
        var outcome=DefinitionKeyMigration.MigrateCodex(state,catalog,out var migrated);
        Assert.True(outcome.Success,outcome.Error);
        Assert.True(outcome.Changed);
        Assert.NotNull(migrated);
        Assert.Equal(ResearchDifficulty.Hard,migrated!.Difficulty);
        Assert.Single(migrated.Species);
        Assert.Single(migrated.Traits);
        Assert.Contains(migrated.Alleles,entry=>entry.SpeciesId==BaseOfficialContent.StrawberrySpeciesId&&
            entry.LocusId=="GrowthRate"&&entry.AlleleId=="A"&&entry.Level==KnowledgeLevel.Observed);
        Assert.Equal(60,migrated.Genotypes.Count);
        Assert.Equal(60,migrated.Detections.Count);
        foreach(var entry in migrated.Genotypes)
        {
            Assert.Equal(oldKeys[entry.SpeciesId],oldSnapshot[entry.SpeciesId]);
            Assert.NotEqual(oldKeys[entry.SpeciesId],entry.GenotypeKey);
            Assert.Equal(expectedKeys[entry.SpeciesId],entry.GenotypeKey);
            Assert.Equal(levels[entry.SpeciesId],entry.Level);
            var expected=expectedGenes[entry.SpeciesId];
            Assert.Equal(expected.Keys.OrderBy(key=>key,StringComparer.Ordinal),
                entry.Genes.Select(gene=>gene.LocusId).OrderBy(key=>key,StringComparer.Ordinal));
            foreach(var gene in entry.Genes)
                Assert.Equal(expected[gene.LocusId],gene.Alleles);
        }
        foreach(var detection in migrated.Detections)
            Assert.Equal(expectedKeys[detection.SpeciesId],detection.GenotypeKey);
        Assert.Equal(20,migrated.Alleles.Count);
        Assert.Equal(60,state.Genotypes.Count);
        Assert.Equal(oldKeys[BaseOfficialContent.StrawberrySpeciesId],
            state.Genotypes.Single(entry=>entry.SpeciesId==BaseOfficialContent.StrawberrySpeciesId).GenotypeKey);
        var repeated=DefinitionKeyMigration.MigrateCodex(migrated,catalog,out var unchanged);
        Assert.True(repeated.Success,repeated.Error);
        Assert.False(repeated.Changed);
        Assert.Same(migrated,unchanged);
    }

    [Fact]
    public void SparsePhaseAndDeletedCurrentLociRemainExact()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var strawberry=Species(catalog,BaseOfficialContent.StrawberrySpeciesId);
        var strawberrySchema=Schema(catalog,strawberry);
        var current=WithLocus(core.InitialMaterials.Create(strawberry.Id),"GrowthRate",
            new[]{"A","a"},new[]{0,2});
        Assert.Empty(core.Validation.Validate(current,RuleCompatibility.Strict));
        var old=WithoutLoci(current,Added);
        var oldSchema=OldSchema(strawberrySchema);
        string? oldKey=GenotypeSignature.Compute(old,oldSchema);
        Assert.NotNull(oldKey);
        var codex=new CodexSaveState();
        codex.Genotypes.Add(new GenotypeKnowledgeEntry
        {
            SpeciesId=strawberry.Id,
            SchemaId=strawberrySchema.Identity.Id,
            SchemaVersion=strawberrySchema.Identity.Version,
            Ploidy=current.Material.Ploidy,
            Level=KnowledgeLevel.Mastered,
            GenotypeKey=oldKey!,
            Genes=GeneEntries(old)
        });
        var outcome=DefinitionKeyMigration.MigrateCodex(codex,catalog,out var migratedCodex);
        Assert.True(outcome.Success,outcome.Error);
        Assert.True(outcome.Changed);
        Assert.NotNull(migratedCodex);
        string? expectedKey=GenotypeSignature.Compute(current,strawberrySchema);
        Assert.Equal(expectedKey,Assert.Single(migratedCodex!.Genotypes).GenotypeKey);

        Assert.True(VarietyGenotypeIdentity.TryCreate(old,oldSchema,out string? oldVarietyKey));
        var varietyState=new VarietySaveState();
        varietyState.Varieties.Add(new VarietyRecord(B9VarietySupport.VarietyId(700),strawberry.Id,
            oldVarietyKey!,"Alpha5 Sparse Strawberry",7));
        var varietyOutcome=DefinitionKeyMigration.MigrateVariety(varietyState,catalog,out var migratedVariety);
        Assert.True(varietyOutcome.Success,varietyOutcome.Error);
        Assert.True(varietyOutcome.Changed);
        Assert.True(VarietyGenotypeIdentity.TryCreate(current,strawberrySchema,out string? currentVarietyKey));
        Assert.Equal(currentVarietyKey,migratedVariety!.Varieties.Single().GenotypeKey);

        var tomato=Species(catalog,BaseOfficialContent.SpeciesIdFor("tomato"));
        var tomatoSchema=Schema(catalog,tomato);
        var deleted=WithoutLoci(core.InitialMaterials.Create(tomato.Id),
            BaseOfficialContent.ContinuousHarvestLocusId);
        Assert.Empty(core.Validation.Validate(deleted,RuleCompatibility.Strict));
        string? deletedKey=GenotypeSignature.Compute(deleted,tomatoSchema);
        Assert.NotNull(deletedKey);
        var currentCodex=new CodexSaveState();
        currentCodex.Genotypes.Add(new GenotypeKnowledgeEntry
        {
            SpeciesId=tomato.Id,
            SchemaId=tomatoSchema.Identity.Id,
            SchemaVersion=tomatoSchema.Identity.Version,
            Ploidy=deleted.Material.Ploidy,
            Level=KnowledgeLevel.Mastered,
            GenotypeKey=deletedKey!,
            Genes=GeneEntries(deleted)
        });
        var currentOutcome=DefinitionKeyMigration.MigrateCodex(currentCodex,catalog,out var currentMigrated);
        Assert.True(currentOutcome.Success,currentOutcome.Error);
        Assert.False(currentOutcome.Changed);
        Assert.Same(currentCodex,currentMigrated);
        Assert.DoesNotContain(Assert.Single(currentMigrated!.Genotypes).Genes,gene=>
            gene.LocusId==BaseOfficialContent.ContinuousHarvestLocusId);

        Assert.True(VarietyGenotypeIdentity.TryCreate(deleted,tomatoSchema,out string? deletedVarietyKey));
        var currentVariety=new VarietySaveState();
        currentVariety.Varieties.Add(new VarietyRecord(B9VarietySupport.VarietyId(701),tomato.Id,
            deletedVarietyKey!,"Alpha5 Deleted Tomato",8));
        var currentVarietyOutcome=DefinitionKeyMigration.MigrateVariety(currentVariety,catalog,
            out var unchangedVariety);
        Assert.True(currentVarietyOutcome.Success,currentVarietyOutcome.Error);
        Assert.False(currentVarietyOutcome.Changed);
        Assert.Same(currentVariety,unchangedVariety);
        Assert.Equal(deletedVarietyKey,unchangedVariety!.Varieties.Single().GenotypeKey);
    }

    [Fact]
    public void UnknownOrInconsistentKeysFailClosedAndCoordinationGateRequiresBothLayers()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var strawberry=Species(catalog,BaseOfficialContent.StrawberrySpeciesId);
        var schema=Schema(catalog,strawberry);
        var record=core.InitialMaterials.Create(strawberry.Id);
        var invalidCodex=new CodexSaveState();
        invalidCodex.Genotypes.Add(new GenotypeKnowledgeEntry
        {
            SpeciesId=strawberry.Id,
            SchemaId=schema.Identity.Id,
            SchemaVersion=schema.Identity.Version,
            Ploidy=record.Material.Ploidy,
            GenotypeKey=new string('0',64),
            Genes=GeneEntries(record)
        });
        invalidCodex.Detections.Add(new MaterialDetectionEntry
        {
            MaterialId="invalid-detection",SpeciesId=strawberry.Id,SchemaId=schema.Identity.Id,
            SchemaVersion=schema.Identity.Version,GenotypeKey=new string('f',64)
        });
        var codexOutcome=DefinitionKeyMigration.MigrateCodex(invalidCodex,catalog,out var migratedCodex);
        Assert.False(codexOutcome.Success);
        Assert.False(codexOutcome.Changed);
        Assert.Null(migratedCodex);
        Assert.NotNull(codexOutcome.Error);
        Assert.Equal(new string('0',64),Assert.Single(invalidCodex.Genotypes).GenotypeKey);

        var invalidVariety=new VarietySaveState();
        invalidVariety.Varieties.Add(new VarietyRecord(B9VarietySupport.VarietyId(702),strawberry.Id,
            "sg-variety-genotype-v1;invalid","Alpha5 Invalid Strawberry",9));
        var varietyOutcome=DefinitionKeyMigration.MigrateVariety(invalidVariety,catalog,
            out var migratedVariety);
        Assert.False(varietyOutcome.Success);
        Assert.False(varietyOutcome.Changed);
        Assert.Null(migratedVariety);
        Assert.NotNull(varietyOutcome.Error);
        Assert.Equal("sg-variety-genotype-v1;invalid",invalidVariety.Varieties.Single().GenotypeKey);

        bool? success=null;
        try
        {
            BaseDefinitionKeyMigrationCoordinator.Reset();
            HostDefinitionMigrationGate.Clear();
            BaseDefinitionKeyMigrationCoordinator.Begin("save-coordination");
            HostDefinitionMigrationGate.Begin("save-coordination",result=>success=result);
            BaseDefinitionKeyMigrationCoordinator.ReportCodex(true,true);
            Assert.Null(success);
            Assert.True(BaseDefinitionKeyMigrationCoordinator.WritesDeferred);
            BaseDefinitionKeyMigrationCoordinator.ReportVariety(true,false);
            Assert.True(success);
            BaseDefinitionKeyMigrationCoordinator.OnHostState(HostSaveSessionState.Saving);
            Assert.False(BaseDefinitionKeyMigrationCoordinator.WritesDeferred);
            BaseDefinitionKeyMigrationCoordinator.OnHostState(HostSaveSessionState.Available);
            Assert.False(BaseDefinitionKeyMigrationCoordinator.WritesDeferred);

            success=null;
            BaseDefinitionKeyMigrationCoordinator.Reset();
            HostDefinitionMigrationGate.Clear();
            BaseDefinitionKeyMigrationCoordinator.Begin("save-failure");
            HostDefinitionMigrationGate.Begin("save-failure",result=>success=result);
            BaseDefinitionKeyMigrationCoordinator.ReportCodex(false,false);
            Assert.Null(success);
            BaseDefinitionKeyMigrationCoordinator.ReportVariety(true,true);
            Assert.False(success);
            Assert.True(BaseDefinitionKeyMigrationCoordinator.MigrationFailed);
            Assert.False(HostDefinitionMigrationGate.Complete("save-failure",true));

            success=null;
            BaseDefinitionKeyMigrationCoordinator.Reset();
            HostDefinitionMigrationGate.Clear();
            BaseDefinitionKeyMigrationCoordinator.Begin("save-abort");
            HostDefinitionMigrationGate.Begin("save-abort",result=>success=result);
            BaseDefinitionKeyMigrationCoordinator.ReportCodex(true,false);
            Assert.Null(success);
            BaseDefinitionKeyMigrationCoordinator.Fail();
            Assert.False(success);
            Assert.True(BaseDefinitionKeyMigrationCoordinator.MigrationFailed);
        }
        finally
        {
            BaseDefinitionKeyMigrationCoordinator.Reset();
            HostDefinitionMigrationGate.Clear();
        }
    }

    [Fact]
    public void SparseHighCopyLegacyHashesArePreservedAndResolvedOnlyFromEquivalentEvidence()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var strawberry=Species(catalog,BaseOfficialContent.StrawberrySpeciesId);
        var currentSchema=Schema(catalog,strawberry);
        var oldSchema=OldSchema(currentSchema);
        var oldRecord=SparseHighCopyStrawberry(core,strawberry,currentSchema,oldSchema);
        string? oldKey=GenotypeSignature.Compute(oldRecord,oldSchema);
        Assert.NotNull(oldKey);
        var state=new CodexSaveState();
        state.Genotypes.Add(new GenotypeKnowledgeEntry
        {
            SpeciesId=strawberry.Id,
            SchemaId=currentSchema.Identity.Id,
            SchemaVersion=currentSchema.Identity.Version,
            Ploidy=oldRecord.Material.Ploidy,
            Level=KnowledgeLevel.Observed,
            GenotypeKey=oldKey!,
            Genes=GeneEntries(oldRecord)
        });
        state.Detections.Add(new MaterialDetectionEntry
        {
            MaterialId="legacy-sparse-material",
            SpeciesId=strawberry.Id,
            SchemaId=currentSchema.Identity.Id,
            SchemaVersion=currentSchema.Identity.Version,
            GenotypeKey=oldKey!,
            Level=KnowledgeLevel.Mastered
        });

        var preserved=DefinitionKeyMigration.MigrateCodex(state,catalog,out var unchanged);
        Assert.True(preserved.Success,preserved.Error);
        Assert.False(preserved.Changed);
        Assert.Equal(1,preserved.PreservedLegacy);
        Assert.Same(state,unchanged);
        Assert.Equal(oldKey,Assert.Single(state.Genotypes).GenotypeKey);
        Assert.Equal(KnowledgeLevel.Observed,Assert.Single(state.Genotypes).Level);
        Assert.Equal(oldKey,Assert.Single(state.Detections).GenotypeKey);

        var defaultExtension=ExtendLegacySparse(oldRecord,core,strawberry,currentSchema);
        string expectedKey=GenotypeSignature.Compute(defaultExtension,currentSchema)!;
        var viaMaterial=DefinitionKeyMigration.MigrateCodex(state,catalog,new[]{defaultExtension},null,
            out var migratedMaterial);
        Assert.True(viaMaterial.Success,viaMaterial.Error);
        Assert.True(viaMaterial.Changed);
        Assert.Equal(0,viaMaterial.PreservedLegacy);
        var materialEntry=Assert.Single(migratedMaterial!.Genotypes);
        Assert.Equal(expectedKey,materialEntry.GenotypeKey);
        Assert.Equal(KnowledgeLevel.Observed,materialEntry.Level);
        Assert.Equal(expectedKey,Assert.Single(migratedMaterial.Detections).GenotypeKey);
        Assert.Equal(KnowledgeLevel.Mastered,Assert.Single(migratedMaterial.Detections).Level);

        var favorableGenes=defaultExtension.Material.Genes.ToDictionary(pair=>pair.Key,
            pair=>(IReadOnlyList<string>)Array.AsReadOnly(pair.Value.ToArray()),StringComparer.Ordinal);
        var favorableCopies=oldRecord.Material.Chromosomes.GetValueOrDefault(
            currentSchema.Loci.Single(locus=>locus.Id==BaseOfficialContent.ContinuousHarvestLocusId).Chromosome);
        var favorableAlleles=Enumerable.Repeat(BaseOfficialContent.ContinuousHarvestUnfavorableAlleleId,
            favorableCopies).ToArray();
        favorableAlleles[0]=BaseOfficialContent.ContinuousHarvestAlleleId;
        favorableGenes[BaseOfficialContent.ContinuousHarvestLocusId]=Array.AsReadOnly(favorableAlleles);
        var favorable=defaultExtension with
        {
            Material=defaultExtension.Material with
            {
                Genes=new System.Collections.ObjectModel.ReadOnlyDictionary<string,IReadOnlyList<string>>(
                    favorableGenes)
            }
        };
        string favorableKey=GenotypeSignature.Compute(favorable,currentSchema)!;
        Assert.NotEqual(favorableKey,expectedKey);
        var viaFavorable=DefinitionKeyMigration.MigrateCodex(state,catalog,new[]{favorable},null,
            out var migratedFavorable);
        Assert.True(viaFavorable.Success,viaFavorable.Error);
        Assert.Equal(expectedKey,Assert.Single(migratedFavorable!.Genotypes).GenotypeKey);
        Assert.NotEqual(favorableKey,Assert.Single(migratedFavorable.Genotypes).GenotypeKey);

        var varieties=new VarietySaveState();
        Assert.True(VarietyGenotypeIdentity.TryCreate(oldRecord,oldSchema,out string? oldVarietyKey));
        varieties.Varieties.Add(new VarietyRecord("var-000000000000000000000000000001",strawberry.Id,
            oldVarietyKey!,"Legacy Sparse",3));
        var viaVariety=DefinitionKeyMigration.MigrateCodex(state,catalog,null,varieties,out var migratedVariety);
        Assert.True(viaVariety.Success,viaVariety.Error);
        Assert.Equal(expectedKey,Assert.Single(migratedVariety!.Genotypes).GenotypeKey);
        Assert.Equal(KnowledgeLevel.Observed,Assert.Single(migratedVariety.Genotypes).Level);

        var tracked=B2TestSupport.TrackMaterial(core,defaultExtension,"legacy-sparse-material");
        var liveState=new CodexSaveState();
        liveState.Genotypes.Add(new GenotypeKnowledgeEntry
        {
            SpeciesId=strawberry.Id,
            SchemaId=currentSchema.Identity.Id,
            SchemaVersion=currentSchema.Identity.Version,
            Ploidy=oldRecord.Material.Ploidy,
            Level=KnowledgeLevel.Observed,
            GenotypeKey=oldKey!,
            Genes=GeneEntries(oldRecord)
        });
        liveState.Detections.Add(new MaterialDetectionEntry
        {
            MaterialId="legacy-sparse-material",
            SpeciesId=strawberry.Id,
            SchemaId=currentSchema.Identity.Id,
            SchemaVersion=currentSchema.Identity.Version,
            GenotypeKey=oldKey!,
            Level=KnowledgeLevel.Mastered
        });
        var observed=CodexDiscovery.Observe(liveState,tracked,ObserveMode.Observe,ResearchDifficulty.Casual,
            catalog,core.Query);
        Assert.Equal(DiscoveryOutcome.Changed,observed);
        var liveEntry=Assert.Single(liveState.Genotypes);
        Assert.Equal(expectedKey,liveEntry.GenotypeKey);
        Assert.Equal(KnowledgeLevel.Observed,liveEntry.Level);
        Assert.Equal(expectedKey,Assert.Single(liveState.Detections).GenotypeKey);
        _=CodexDiscovery.Observe(liveState,tracked,ObserveMode.Observe,ResearchDifficulty.Casual,
            catalog,core.Query);
        Assert.Single(liveState.Genotypes);
        Assert.Equal(expectedKey,Assert.Single(liveState.Genotypes).GenotypeKey);

        var favorableTracked=B2TestSupport.TrackMaterial(core,favorable,"legacy-favorable-material");
        var favorableState=new CodexSaveState();
        favorableState.Genotypes.Add(new GenotypeKnowledgeEntry
        {
            SpeciesId=strawberry.Id,
            SchemaId=currentSchema.Identity.Id,
            SchemaVersion=currentSchema.Identity.Version,
            Ploidy=oldRecord.Material.Ploidy,
            Level=KnowledgeLevel.Observed,
            GenotypeKey=oldKey!,
            Genes=GeneEntries(oldRecord)
        });
        var favorableObserved=CodexDiscovery.Observe(favorableState,favorableTracked,ObserveMode.Observe,
            ResearchDifficulty.Hard,catalog,core.Query);
        Assert.Equal(DiscoveryOutcome.Changed,favorableObserved);
        Assert.Equal(expectedKey,Assert.Single(favorableState.Genotypes).GenotypeKey);
        Assert.Equal(KnowledgeLevel.Observed,Assert.Single(favorableState.Genotypes).Level);
        Assert.DoesNotContain(favorableState.Genotypes,entry=>entry.GenotypeKey==favorableKey);
    }

    [Fact]
    public void RuntimeMigrationUsesScopedHostEvidenceAndReadsVarietyEvidenceReadOnly()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var strawberry=Species(catalog,BaseOfficialContent.StrawberrySpeciesId);
        var record=WithoutLoci(core.InitialMaterials.Create(strawberry.Id),Added);
        HostDefinitionMigrationGate.Clear();
        try
        {
            HostDefinitionMigrationGate.SetEvidence("save-evidence",new[]{record});
            Assert.Single(HostDefinitionMigrationGate.GetEvidence("save-evidence"));
            Assert.Empty(HostDefinitionMigrationGate.GetEvidence("other-save"));
            Assert.Empty(HostDefinitionMigrationGate.GetEvidence(null));
            HostDefinitionMigrationGate.Clear();
            Assert.Empty(HostDefinitionMigrationGate.GetEvidence("save-evidence"));
        }
        finally
        {
            HostDefinitionMigrationGate.Clear();
        }
        string runtime=File.ReadAllText(Path.Combine(B2TestSupport.RepoRoot(),
            "StardewGenetics.Base","CodexRuntime.cs"));
        Assert.Contains("HostDefinitionMigrationGate.GetEvidence(Constants.SaveFolderName",runtime,
            StringComparison.Ordinal);
        Assert.Contains("ReadVarietyEvidenceForMigration()",runtime,StringComparison.Ordinal);
        Assert.Contains("migration.PreservedLegacy",runtime,StringComparison.Ordinal);
        Assert.Contains("VarietySaveStateCodec.TryDecode(raw,out var state)",runtime,StringComparison.Ordinal);
    }
}
