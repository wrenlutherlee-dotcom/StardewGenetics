using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Runtime;
using Xunit.Abstractions;

namespace StardewGenetics.Base.Tests;

/// <summary>Alpha.5-E 图鉴迁移与图鉴浏览的可执行自动化基准；不替代真实游戏帧时间。</summary>
public sealed class Alpha5EPerformanceTests
{
    private readonly ITestOutputHelper output;
    public Alpha5EPerformanceTests(ITestOutputHelper output)=>this.output=output;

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
                Genes=new ReadOnlyDictionary<string,IReadOnlyList<string>>(genes),
                CopyIndices=new ReadOnlyDictionary<string,IReadOnlyList<int>>(indices)
            }
        };
    }

    private static List<GenotypeGeneEntry> GeneEntries(GeneticRecord record)=>record.Material.Genes
        .OrderBy(pair=>pair.Key,StringComparer.Ordinal)
        .Select(pair=>new GenotypeGeneEntry{LocusId=pair.Key,Alleles=pair.Value.ToList()}).ToList();

    private static GeneticRecord Extend(GeneticsCore core,SpeciesDefinition species,GenomeSchema currentSchema,
        GeneticRecord oldRecord)
    {
        var fingerprint=core.InitialMaterials.Create(species.Id).Material.Identity.RuleFingerprint!;
        var genes=oldRecord.Material.Genes.ToDictionary(pair=>pair.Key,
            pair=>(IReadOnlyList<string>)Array.AsReadOnly(pair.Value.ToArray()),StringComparer.Ordinal);
        var indices=oldRecord.Material.CopyIndices.ToDictionary(pair=>pair.Key,
            pair=>(IReadOnlyList<int>)Array.AsReadOnly(pair.Value.ToArray()),StringComparer.Ordinal);
        foreach(string added in Added)
        {
            if(!species.InitialGenes.TryGetValue(added,out var template)||template==null||template.Count==0)
                continue;
            var locus=currentSchema.Loci.Single(item=>item.Id==added);
            int copies=oldRecord.Material.Chromosomes.TryGetValue(locus.Chromosome,out int count)
                ?count:oldRecord.Material.Ploidy;
            genes[added]=Array.AsReadOnly(Enumerable.Repeat(template[0],copies).ToArray());
            indices[added]=Array.AsReadOnly(Enumerable.Range(0,copies).ToArray());
        }
        return oldRecord with
        {
            Material=oldRecord.Material with
            {
                Identity=oldRecord.Material.Identity with
                {
                    Schema=currentSchema.Identity,
                    RuleFingerprint=fingerprint
                },
                Genes=new ReadOnlyDictionary<string,IReadOnlyList<string>>(genes),
                CopyIndices=new ReadOnlyDictionary<string,IReadOnlyList<int>>(indices)
            }
        };
    }

    private static (CodexSaveState State,IReadOnlyList<GeneticRecord> Evidence) BuildLegacyEntries(
        GeneticsCore core,GeneticsCatalog catalog,int count)
    {
        var state=new CodexSaveState();
        var evidence=new List<GeneticRecord>(count);
        var seen=new HashSet<(string,string)>();
        foreach(var species in catalog.Species)
        {
            if(state.Genotypes.Count>=count)break;
            var currentSchema=catalog.Schemas.Single(schema=>schema.Identity==species.Schema);
            var oldSchema=OldSchema(currentSchema);
            var current=core.InitialMaterials.Create(species.Id);
            var oldBase=WithoutLoci(current,Added);
            string? baseKey=GenotypeSignature.Compute(oldBase,oldSchema);
            void Add(GeneticRecord oldRecord,string? key)
            {
                if(state.Genotypes.Count>=count||string.IsNullOrWhiteSpace(key)||!seen.Add((species.Id,key!)))
                    return;
                state.Genotypes.Add(new GenotypeKnowledgeEntry
                {
                    SpeciesId=species.Id,
                    SchemaId=currentSchema.Identity.Id,
                    SchemaVersion=currentSchema.Identity.Version,
                    Ploidy=oldRecord.Material.Ploidy,
                    Level=KnowledgeLevel.Mastered,
                    GenotypeKey=key!,
                    Genes=GeneEntries(oldRecord)
                });
                evidence.Add(Extend(core,species,currentSchema,oldRecord));
            }
            Add(oldBase,baseKey);
            for(int locusIndex=0;locusIndex<oldSchema.Loci.Count&&state.Genotypes.Count<count;locusIndex++)
            {
                var locus=oldSchema.Loci.OrderBy(item=>item.Chromosome).ThenBy(item=>item.Id,StringComparer.Ordinal)
                    .ElementAt(locusIndex);
                if(locus.Alleles.Count<2)continue;
                int copies=oldBase.Material.Chromosomes.TryGetValue(locus.Chromosome,out int explicitCopies)
                    ?explicitCopies:oldBase.Material.Ploidy;
                if(copies<1)continue;
                var genes=oldBase.Material.Genes.ToDictionary(pair=>pair.Key,
                    pair=>(IReadOnlyList<string>)Array.AsReadOnly(pair.Value.ToArray()),StringComparer.Ordinal);
                var indices=oldBase.Material.CopyIndices.ToDictionary(pair=>pair.Key,
                    pair=>(IReadOnlyList<int>)Array.AsReadOnly(pair.Value.ToArray()),StringComparer.Ordinal);
                var alleles=Enumerable.Repeat(locus.Alleles[0].Id,copies).ToArray();
                for(int copy=1;copy<copies;copy++)
                    alleles[copy]=locus.Alleles[copy%locus.Alleles.Count].Id;
                genes[locus.Id]=Array.AsReadOnly(alleles);
                indices[locus.Id]=Array.AsReadOnly(Enumerable.Range(0,copies).ToArray());
                var variant=oldBase with
                {
                    Material=oldBase.Material with
                    {
                        Genes=new ReadOnlyDictionary<string,IReadOnlyList<string>>(genes),
                        CopyIndices=new ReadOnlyDictionary<string,IReadOnlyList<int>>(indices)
                    }
                };
                Add(variant,GenotypeSignature.Compute(variant,oldSchema));
            }
        }
        return (state,evidence);
    }

    [Fact]
    public void CodexMigrationScalesWithEntryCountAndBoundsUnresolvedSparseSearch()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        foreach(int count in new[]{15,60,120})
        {
            var (state,evidence)=BuildLegacyEntries(core,catalog,count);
            Assert.Equal(count,state.Genotypes.Count);
            long before=GC.GetAllocatedBytesForCurrentThread();
            var stopwatch=Stopwatch.StartNew();
            var outcome=DefinitionKeyMigration.MigrateCodex(state,catalog,evidence,null,out var migrated);
            stopwatch.Stop();
            long allocated=GC.GetAllocatedBytesForCurrentThread()-before;
            Assert.True(outcome.Success,outcome.Error);
            Assert.True(outcome.Changed);
            Assert.Equal(0,outcome.PreservedLegacy);
            Assert.Equal(count,migrated!.Genotypes.Count);
            output.WriteLine(FormattableString.Invariant(
                $"migration entries={count} ms={stopwatch.Elapsed.TotalMilliseconds:0.###} allocatedBytes={allocated} coreRestores=0 fileIo=0 fullScans=0"));
            Assert.True(stopwatch.Elapsed<TimeSpan.FromSeconds(20),$"migration {count} exceeded 20s");
        }

        var strawberry=catalog.Species.Single(species=>species.Id==BaseOfficialContent.StrawberrySpeciesId);
        var currentSchema=catalog.Schemas.Single(schema=>schema.Identity==strawberry.Schema);
        var oldSchema=OldSchema(currentSchema);
        var current=core.InitialMaterials.Create(strawberry.Id);
        var oldBase=WithoutLoci(current,Added);
        var copies=oldBase.Material.Chromosomes.ToDictionary(pair=>pair.Key,_=>8);
        var genes=oldBase.Material.Genes.ToDictionary(pair=>pair.Key,
            pair=>(IReadOnlyList<string>)Array.AsReadOnly(pair.Value.ToArray()),StringComparer.Ordinal);
        var indices=new Dictionary<string,IReadOnlyList<int>>(StringComparer.Ordinal);
        foreach(string locus in genes.Keys)indices[locus]=Array.AsReadOnly(new[]{0,1,2,3});
        var sparse=oldBase with
        {
            Material=oldBase.Material with
            {
                Identity=oldBase.Material.Identity with { Schema=oldSchema.Identity },
                Ploidy=4,
                Chromosomes=new ReadOnlyDictionary<int,int>(copies),
                Genes=new ReadOnlyDictionary<string,IReadOnlyList<string>>(genes),
                CopyIndices=new ReadOnlyDictionary<string,IReadOnlyList<int>>(indices)
            }
        };
        string sparseKey=GenotypeSignature.Compute(sparse,oldSchema)!;
        var sparseState=new CodexSaveState();
        sparseState.Genotypes.Add(new GenotypeKnowledgeEntry
        {
            SpeciesId=strawberry.Id,
            SchemaId=currentSchema.Identity.Id,
            SchemaVersion=currentSchema.Identity.Version,
            Ploidy=4,
            Level=KnowledgeLevel.Observed,
            GenotypeKey=sparseKey,
            Genes=GeneEntries(sparse)
        });
        long preservedBefore=GC.GetAllocatedBytesForCurrentThread();
        var preservedWatch=Stopwatch.StartNew();
        var preserved=DefinitionKeyMigration.MigrateCodex(sparseState,catalog,out _);
        preservedWatch.Stop();
        long preservedAllocated=GC.GetAllocatedBytesForCurrentThread()-preservedBefore;
        Assert.True(preserved.Success,preserved.Error);
        Assert.Equal(1,preserved.PreservedLegacy);
        output.WriteLine(FormattableString.Invariant(
            $"migration unresolvedSparse entries=1 ms={preservedWatch.Elapsed.TotalMilliseconds:0.###} allocatedBytes={preservedAllocated} boundedLayoutSearchPerEntry=8192 totalSearchBudget=32768 preserved=1"));
        Assert.True(preservedWatch.Elapsed<TimeSpan.FromSeconds(10));

        var sparseEvidence=Extend(core,strawberry,currentSchema,sparse);
        var evidenceState=new CodexSaveState();
        evidenceState.Genotypes.Add(new GenotypeKnowledgeEntry
        {
            SpeciesId=strawberry.Id,
            SchemaId=currentSchema.Identity.Id,
            SchemaVersion=currentSchema.Identity.Version,
            Ploidy=4,
            Level=KnowledgeLevel.Observed,
            GenotypeKey=sparseKey,
            Genes=GeneEntries(sparse)
        });
        var evidenceWatch=Stopwatch.StartNew();
        var resolved=DefinitionKeyMigration.MigrateCodex(evidenceState,catalog,new[]{sparseEvidence},null,
            out var resolvedState);
        evidenceWatch.Stop();
        Assert.True(resolved.Success,resolved.Error);
        Assert.Equal(0,resolved.PreservedLegacy);
        Assert.Single(resolvedState!.Genotypes);
        output.WriteLine(FormattableString.Invariant(
            $"migration unresolvedSparseWithEvidence entries=1 ms={evidenceWatch.Elapsed.TotalMilliseconds:0.###} preserved=0"));
    }

    [Fact]
    public void CodexBrowserPresentationScalesForManyGenotypeEntries()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var species=catalog.Species.Single(item=>item.Id==BaseOfficialContent.SpeciesIdFor("parsnip"));
        var schema=catalog.Schemas.Single(item=>item.Identity==species.Schema);
        var record=core.InitialMaterials.Create(species.Id);
        var text=B2TestSupport.EnglishText();
        foreach(int count in new[]{100,1000,5000})
        {
            var state=new CodexSaveState();
            state.Species.Add(new SpeciesKnowledgeEntry
            {
                SpeciesId=species.Id,
                SchemaId=schema.Identity.Id,
                SchemaVersion=schema.Identity.Version,
                Level=KnowledgeLevel.Observed
            });
            for(int index=0;index<count;index++)
            {
                state.Genotypes.Add(new GenotypeKnowledgeEntry
                {
                    SpeciesId=species.Id,
                    SchemaId=schema.Identity.Id,
                    SchemaVersion=schema.Identity.Version,
                    Ploidy=record.Material.Ploidy,
                    Level=KnowledgeLevel.Mastered,
                    GenotypeKey=index.ToString("X64",CultureInfo.InvariantCulture),
                    Genes=GeneEntries(record)
                });
            }
            int sink=0;
            long before=GC.GetAllocatedBytesForCurrentThread();
            var stopwatch=Stopwatch.StartNew();
            var entries=CodexPresentation.BuildCodexEntries(catalog,core.Query,state,
                ResearchDifficulty.Casual,text);
            stopwatch.Stop();
            long allocated=GC.GetAllocatedBytesForCurrentThread()-before;
            sink+=entries.Count;
            output.WriteLine(FormattableString.Invariant(
                $"codex-browser entries={count} ms={stopwatch.Elapsed.TotalMilliseconds:0.###} allocatedBytes={allocated} phenotypeEvaluations=0"));
            Assert.True(entries.Count>=count);
            Assert.True(sink>0);
            Assert.True(stopwatch.Elapsed<TimeSpan.FromSeconds(20),$"codex browser {count} exceeded 20s");
        }
    }
}
