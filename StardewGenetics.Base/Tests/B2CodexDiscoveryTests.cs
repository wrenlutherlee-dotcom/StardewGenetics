using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;

namespace StardewGenetics.Base.Tests;

public sealed class B2CodexDiscoveryTests
{
    [Fact]
    public void VisibilityMatrixEnforcesProgressiveDifficultyRestrictions()
    {
        var allAccess=Enum.GetValues<GeneticInfoAccess>()
            .Where(value=>value!=GeneticInfoAccess.None&&(int)value>0&&((int)value&((int)value-1))==0)
            .ToArray();
        var expected=new Dictionary<ResearchDifficulty,GeneticInfoAccess>
        {
            [ResearchDifficulty.Casual]=
                GeneticInfoAccess.SpeciesIdentity|GeneticInfoAccess.ObservablePhenotype|
                GeneticInfoAccess.PhenotypeValues|GeneticInfoAccess.MaterialPloidy|
                GeneticInfoAccess.ChromosomeStructure|GeneticInfoAccess.SpeciesAlleleReference|
                GeneticInfoAccess.AlleleDominance|GeneticInfoAccess.TraitConditions|
                GeneticInfoAccess.ActualGenotype|GeneticInfoAccess.ActualAlleles|
                GeneticInfoAccess.LineageAndGeneration|GeneticInfoAccess.ExactOffspringPrediction|
                GeneticInfoAccess.UseEvaluationValues,
            [ResearchDifficulty.Normal]=
                GeneticInfoAccess.SpeciesIdentity|GeneticInfoAccess.ObservablePhenotype|
                GeneticInfoAccess.PhenotypeValues|GeneticInfoAccess.MaterialPloidy|
                GeneticInfoAccess.SpeciesAlleleReference|GeneticInfoAccess.AlleleDominance|
                GeneticInfoAccess.ActualGenotype|GeneticInfoAccess.ActualAlleles|
                GeneticInfoAccess.LineageAndGeneration|GeneticInfoAccess.ExactOffspringPrediction|
                GeneticInfoAccess.UseEvaluationValues,
            [ResearchDifficulty.Hard]=
                GeneticInfoAccess.SpeciesIdentity|GeneticInfoAccess.ObservablePhenotype|
                GeneticInfoAccess.PhenotypeValues|GeneticInfoAccess.MaterialPloidy|
                GeneticInfoAccess.LineageAndGeneration|GeneticInfoAccess.UseEvaluationValues,
            [ResearchDifficulty.Hardcore]=
                GeneticInfoAccess.SpeciesIdentity|GeneticInfoAccess.ObservablePhenotype
        };
        foreach(var difficulty in GeneticsVisibility.All)
        {
            Assert.Equal(expected[difficulty],GeneticsVisibility.AccessFor(difficulty));
            foreach(var access in allAccess)
                Assert.True(expected[difficulty].HasFlag(access)==GeneticsVisibility.Allows(difficulty,access),
                    $"{difficulty}:{access}");
        }
        Assert.False(GeneticsVisibility.CanObservePloidy(ResearchDifficulty.Hardcore));
        Assert.True(GeneticsVisibility.CanObservePloidy(ResearchDifficulty.Hard));
        Assert.True(GeneticsVisibility.CanObservePloidy(ResearchDifficulty.Normal));
    }

    [Fact]
    public void DiscoveryRecordsSpeciesTraitsAndPloidyWithoutFabricatingGenetics()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var parsnip=core.InitialMaterials.Create(B2TestSupport.SpeciesId("parsnip"));
        var tracked=B2TestSupport.TrackMaterial(core,parsnip,"parsnip-1",3);
        var state=new CodexSaveState();

        Assert.Equal(DiscoveryOutcome.Changed,CodexDiscovery.Observe(state,tracked,ObserveMode.Encounter,
            ResearchDifficulty.Normal,catalog,core.Query));
        var species=Assert.Single(state.Species);
        Assert.Equal(B2TestSupport.SpeciesId("parsnip"),species.SpeciesId);
        Assert.Equal(KnowledgeLevel.Encountered,species.Level);
        Assert.Empty(species.ObservedPloidies);
        Assert.Empty(state.Traits);
        Assert.Empty(state.Alleles);
        Assert.Empty(state.Genotypes);
        Assert.Empty(state.Detections);
        Assert.Equal(DiscoveryOutcome.Unchanged,CodexDiscovery.Observe(state,tracked,ObserveMode.Encounter,
            ResearchDifficulty.Normal,catalog,core.Query));

        Assert.Equal(DiscoveryOutcome.Changed,CodexDiscovery.Observe(state,tracked,ObserveMode.Observe,
            ResearchDifficulty.Normal,catalog,core.Query));
        Assert.Equal(KnowledgeLevel.Observed,species.Level);
        Assert.Equal(new[]{2},species.ObservedPloidies);
        Assert.Contains(state.Traits,trait=>trait.EffectId=="StardewGenetics.Base.effect.genetic_stability");
        Assert.All(state.Traits,trait=>Assert.Equal(KnowledgeLevel.Observed,trait.Level));
        // R05：普通难度合法观察同步掌握完整基因型与等位基因；仍不制造检测记录。
        Assert.NotEmpty(state.Alleles);
        Assert.NotEmpty(state.Genotypes);
        Assert.All(state.Alleles,allele=>Assert.Equal(KnowledgeLevel.Mastered,allele.Level));
        Assert.All(state.Genotypes,genotype=>Assert.Equal(KnowledgeLevel.Mastered,genotype.Level));
        Assert.Empty(state.Detections);

        var traitCount=state.Traits.Count;
        Assert.Equal(DiscoveryOutcome.Unchanged,CodexDiscovery.Observe(state,tracked,ObserveMode.Observe,
            ResearchDifficulty.Normal,catalog,core.Query));
        Assert.Equal(traitCount,state.Traits.Count);
        Assert.Single(state.Species);

        var second=core.InitialMaterials.Create(B2TestSupport.SpeciesId("parsnip"));
        var secondTracked=B2TestSupport.TrackMaterial(core,second,"parsnip-2",1);
        Assert.Equal(DiscoveryOutcome.Unchanged,CodexDiscovery.Observe(state,secondTracked,ObserveMode.Observe,
            ResearchDifficulty.Normal,catalog,core.Query));
        Assert.Single(state.Species);
        Assert.Equal(traitCount,state.Traits.Count);
        Assert.Single(state.Species[0].ObservedPloidies);
        Assert.Single(state.Genotypes);
        Assert.NotEmpty(state.Alleles);
    }

    [Fact]
    public void HardcoreObservationKeepsPloidyUnknownAndDifficultySwitchPreservesKnowledge()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var strawberry=core.InitialMaterials.Create(BaseOfficialContent.StrawberrySpeciesId);
        var tracked=B2TestSupport.TrackMaterial(core,strawberry,"strawberry-1",1);
        var session=new CodexSession();
        var state=new CodexSaveState {Difficulty=ResearchDifficulty.Hardcore};
        session.LoadHost(state,true,"session-1");

        Assert.Equal(CodexMutationResult.Applied,session.ObserveMaterial(tracked,ObserveMode.Observe,catalog,core.Query));
        var species=Assert.Single(state.Species);
        Assert.Equal(KnowledgeLevel.Observed,species.Level);
        Assert.Empty(species.ObservedPloidies);
        Assert.NotEmpty(state.Traits);
        var traitSnapshot=state.Traits.Select(trait=>trait.EffectId).OrderBy(id=>id,StringComparer.Ordinal).ToArray();

        Assert.Equal(CodexMutationResult.Applied,session.SetDifficulty(ResearchDifficulty.Normal));
        Assert.Equal(ResearchDifficulty.Normal,state.Difficulty);
        Assert.Empty(species.ObservedPloidies);
        Assert.Equal(traitSnapshot,state.Traits.Select(trait=>trait.EffectId)
            .OrderBy(id=>id,StringComparer.Ordinal).ToArray());

        Assert.Equal(CodexMutationResult.Applied,session.ObserveMaterial(tracked,ObserveMode.Observe,catalog,core.Query));
        Assert.Equal(new[]{4},species.ObservedPloidies);

        Assert.Equal(CodexMutationResult.Applied,session.SetDifficulty(ResearchDifficulty.Hardcore));
        Assert.Equal(new[]{4},state.Species[0].ObservedPloidies);
        Assert.Equal(traitSnapshot,state.Traits.Select(trait=>trait.EffectId)
            .OrderBy(id=>id,StringComparer.Ordinal).ToArray());
        Assert.Equal(CodexMutationResult.NoChange,session.ObserveMaterial(tracked,ObserveMode.Observe,catalog,core.Query));
    }

    [Fact]
    public void InvalidMaterialsAndUnknownDefinitionsDoNotFabricateDiscoveries()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var parsnip=core.InitialMaterials.Create(B2TestSupport.SpeciesId("parsnip"));
        var active=B2TestSupport.TrackMaterial(core,parsnip,"active-1",1);
        var inactive=B2TestSupport.TrackInactiveMaterial(core,parsnip,"inactive-1");
        var unknownRecord=parsnip with
        {
            MaterialId="unknown-1",
            Material=parsnip.Material with
            {
                Identity=parsnip.Material.Identity with {SpeciesId="Example.Unknown.species"}
            }
        };
        var unknown=new TrackedMaterial(unknownRecord,"core.active",1,HistoryLevel.Basic,
            new GeneticTime("game:1",1),new GeneticTime("game:1",1));
        var state=new CodexSaveState();

        Assert.Equal(DiscoveryOutcome.InvalidMaterial,CodexDiscovery.Observe(state,null,ObserveMode.Observe,
            ResearchDifficulty.Normal,catalog,core.Query));
        Assert.Equal(DiscoveryOutcome.InvalidMaterial,CodexDiscovery.Observe(state,inactive,ObserveMode.Observe,
            ResearchDifficulty.Normal,catalog,core.Query));
        Assert.Equal(DiscoveryOutcome.InvalidMaterial,CodexDiscovery.Observe(state,unknown,ObserveMode.Observe,
            ResearchDifficulty.Normal,catalog,core.Query));
        Assert.Equal(DiscoveryOutcome.InvalidMaterial,CodexDiscovery.Observe(state,active,ObserveMode.Observe,
            ResearchDifficulty.Normal,null,core.Query));
        Assert.Equal(DiscoveryOutcome.InvalidMaterial,CodexDiscovery.Observe(state,active,ObserveMode.Observe,
            ResearchDifficulty.Normal,catalog,null));
        Assert.Empty(state.Species);
        Assert.Empty(state.Traits);
        Assert.Empty(state.Alleles);
        Assert.Empty(state.Genotypes);
        Assert.Empty(state.Detections);
    }

    [Fact]
    public void ResourceDefinitionChangesHideStaleEntriesWithoutDeletingStoredKnowledge()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var text=B2TestSupport.EnglishText();
        var state=new CodexSaveState();
        var staleSpecies=new SpeciesKnowledgeEntry
        {
            SpeciesId=B2TestSupport.SpeciesId("parsnip"),
            SchemaId="StardewGenetics.Base.schema.crop.standard.v0",
            SchemaVersion=1,
            Level=KnowledgeLevel.Observed,
            ObservedPloidies=new List<int>{2}
        };
        var staleTrait=new TraitKnowledgeEntry
        {
            SpeciesId=B2TestSupport.SpeciesId("parsnip"),
            SchemaId=BaseOfficialContent.SchemaId,
            SchemaVersion=1,
            EffectId="Example.Removed.effect",
            Level=KnowledgeLevel.Observed
        };
        var validSpecies=new SpeciesKnowledgeEntry
        {
            SpeciesId=B2TestSupport.SpeciesId("parsnip"),
            SchemaId=BaseOfficialContent.SchemaId,
            SchemaVersion=1,
            Level=KnowledgeLevel.Observed,
            ObservedPloidies=new List<int>{2}
        };
        state.Species.Add(staleSpecies);
        state.Species.Add(validSpecies);
        state.Traits.Add(staleTrait);

        var entries=CodexPresentation.BuildCodexEntries(catalog,core.Query,state,ResearchDifficulty.Normal,text);
        Assert.Contains(entries,entry=>entry.Kind==CodexEntryKind.Species&&entry.Title=="Parsnip");
        Assert.DoesNotContain(entries,entry=>entry.Kind==CodexEntryKind.Trait);
        Assert.DoesNotContain(entries,entry=>entry.SearchText.Contains("Example.Removed",StringComparison.Ordinal));
        var encoded=CodexSaveStateCodec.Encode(state);
        Assert.True(CodexSaveStateCodec.TryDecode(encoded,out var decoded));
        Assert.Contains(decoded!.Species,entry=>entry.SchemaId.EndsWith(".v0",StringComparison.Ordinal));
        Assert.Contains(decoded.Species,entry=>entry.SchemaId==BaseOfficialContent.SchemaId);
        Assert.Contains(decoded.Traits,entry=>entry.EffectId=="Example.Removed.effect");
    }

    [Fact]
    public void CloneKnowledgeInheritsOnlyForEquivalentGenotypesAndSexualOffspringNeverInherits()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var species=B2TestSupport.SpeciesId("parsnip");
        var parentRecord=core.InitialMaterials.Create(species);
        var parentTracked=B2TestSupport.TrackMaterial(core,parentRecord,"parent-1",1);
        var cloneRecord=B2TestSupport.Simulate(core,B2TestSupport.CloneRule("parsnip"),parentRecord);
        Assert.True(core.Query.Equivalent(parentRecord,cloneRecord));
        var cloneTracked=B2TestSupport.TrackMaterial(core,cloneRecord,"clone-1",1);
        var mutantRecord=B2TestSupport.WithGenes(parentRecord,("Yield",new[]{"B","B"}));
        Assert.False(core.Query.Equivalent(parentRecord,mutantRecord));
        var mutantTracked=B2TestSupport.TrackMaterial(core,mutantRecord,"mutant-1",1);
        var schema=catalog.Schemas.Single(item=>item.Identity==parentRecord.Material.Identity.Schema);
        Assert.Equal(GenotypeSignature.Compute(parentRecord,schema),GenotypeSignature.Compute(cloneRecord,schema));
        Assert.NotEqual(GenotypeSignature.Compute(parentRecord,schema),GenotypeSignature.Compute(mutantRecord,schema));

        var state=new CodexSaveState();
        Assert.True(CodexDiscovery.RecordDetection(state,"parent-1",parentTracked,catalog,core.Query));
        Assert.False(CodexDiscovery.RecordDetection(state,"parent-1",parentTracked,catalog,core.Query));
        Assert.Single(state.Genotypes);
        Assert.NotEmpty(state.Alleles);
        var detection=Assert.Single(state.Detections);
        Assert.Equal("parent-1",detection.MaterialId);

        Assert.True(CodexDiscovery.InheritCloneDetection(state,"parent-1","clone-1",cloneTracked,catalog,core.Query));
        Assert.False(CodexDiscovery.InheritCloneDetection(state,"parent-1","clone-1",cloneTracked,catalog,core.Query));
        var cloneDetection=state.Detections.Single(item=>item.MaterialId=="clone-1");
        Assert.Equal(detection.GenotypeKey,cloneDetection.GenotypeKey);
        Assert.Single(state.Genotypes);

        Assert.False(CodexDiscovery.InheritCloneDetection(state,"parent-1","mutant-1",mutantTracked,catalog,core.Query));
        Assert.DoesNotContain(state.Detections,item=>item.MaterialId=="mutant-1");

        GeneticRecord? equivalentOffspring=null;
        for(int seed=0;seed<64;seed++)
        {
            var candidate=B2TestSupport.Simulate(core,B2TestSupport.SelfRule("parsnip"),parentRecord,parentRecord,seed);
            if(core.Query.Equivalent(parentRecord,candidate))
            {
                equivalentOffspring=candidate;
                break;
            }
        }
        Assert.NotNull(equivalentOffspring);
        var offspringTracked=B2TestSupport.TrackMaterial(core,equivalentOffspring!,"offspring-1",1);
        Assert.False(CodexDiscovery.InheritSexualOffspringDetection(state,"parent-1","offspring-1",
            offspringTracked,catalog,core.Query));
        Assert.DoesNotContain(state.Detections,item=>item.MaterialId=="offspring-1");
        var session=new CodexSession();
        session.LoadHost(state,true,"session-1");
        Assert.Equal(CodexMutationResult.NoChange,session.InheritSexualOffspringDetection("parent-1","offspring-1",
            offspringTracked,catalog,core.Query));
        Assert.DoesNotContain(state.Detections,item=>item.MaterialId=="offspring-1");
    }
}
