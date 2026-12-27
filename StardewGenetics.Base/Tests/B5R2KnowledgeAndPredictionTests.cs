using System.Text.Json;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Events;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

public sealed class B5R2KnowledgeAndPredictionTests
{
    private sealed class FakeGeneBankOperations : IGeneBankOperations
    {
        public HostGeneBankOperationResult Submit(HostGeneBankRequest request)=>
            new(HostOperationStatus.Unavailable,"test.unavailable");
    }

    private static object Slot(string materialId,int quantity=1)=>new
    {
        Address=new
        {
            AdapterId="stardew.inventory",
            ContainerId="player",
            SlotId=materialId
        },
        MaterialId=materialId,
        Quantity=quantity
    };

    private static object Change(string? beforeId,string? afterId)
    {
        string slotId=afterId??beforeId??"empty";
        return new
        {
            Address=new
            {
                AdapterId="stardew.inventory",
                ContainerId="player",
                SlotId=slotId
            },
            Before=beforeId==null?null:Slot(beforeId),
            After=afterId==null?null:Slot(afterId)
        };
    }

    private static object Plan(params object[] changes)=>new
    {
        TransactionId="tx-test",
        AdapterId="stardew.inventory",
        ExpectedRevision=1L,
        Changes=changes
    };

    private static string ClonalPayload(string parentId,string outputId)=>JsonSerializer.Serialize(new
    {
        rulesRevision="rules-test",
        plan=Plan(Change(parentId,null),Change(null,outputId)),
        ruleId="clone-rule",
        consumedQuantity=1,
        outputQuantity=1
    });

    private static string HarvestPayload(long cycle,params string[] outputIds)
    {
        var changes=outputIds.Select(id=>(object)Change(null,id)).ToArray();
        return JsonSerializer.Serialize(new
        {
            cycle,
            plan=Plan(changes),
            offspringObjectId=(string?)null
        });
    }

    private static string NurseryPayload(string sourceId,params string[] outputIds)
    {
        var changes=outputIds.Select(id=>(object)Change(null,id)).ToArray();
        return JsonSerializer.Serialize(new
        {
            Kind="nursery",
            Plan=Plan(changes),
            SourceMaterialId=sourceId
        });
    }

    private static Dictionary<string,TrackedMaterial> Index(params TrackedMaterial[] materials)=>
        materials.ToDictionary(material=>material.Record.MaterialId!,StringComparer.Ordinal);

    private static string ReadBaseSource(params string[] parts)=>
        File.ReadAllText(Path.Combine(new[]{B2TestSupport.BaseDirectory()}.Concat(parts).ToArray()));

    [Fact]
    public void FourDifficultiesAcquireObservableKnowledgeFromGameplayWithoutDetectionOrContributions()
    {
        foreach(var difficulty in GeneticsVisibility.All)
        {
            var (core,catalog)=B2TestSupport.LoadOfficial();
            var record=core.InitialMaterials.Create(B2TestSupport.SpeciesId("parsnip"));
            var tracked=B2TestSupport.TrackMaterial(core,record,"plant-1",1,"b5r-four");
            var lookup=Index(tracked);
            var state=new CodexSaveState {Difficulty=difficulty};
            var session=new CodexSession();
            session.LoadHost(state,true,"session-1");

            Assert.True(CodexKnowledgeEvents.Process(session,catalog,core.Query,
                id=>id!=null&&lookup.TryGetValue(id,out var item)?item:null,
                GeneticEventTypes.Planting,"plant-1","{}"));
            var species=Assert.Single(state.Species);
            Assert.Equal(KnowledgeLevel.Observed,species.Level);
            Assert.NotEmpty(state.Traits);
            Assert.Equal(GeneticsVisibility.CanObservePloidy(difficulty)?new[]{2}:Array.Empty<int>(),
                species.ObservedPloidies.ToArray());
            Assert.Empty(state.Detections);
            bool genotypeVisible=GeneticsVisibility.Allows(difficulty,GeneticInfoAccess.ActualGenotype)&&
                GeneticsVisibility.Allows(difficulty,GeneticInfoAccess.ActualAlleles);
            if(genotypeVisible)
            {
                // R05：普通/休闲合法观察同步掌握完整基因型与等位基因。
                Assert.NotEmpty(state.Genotypes);
                Assert.NotEmpty(state.Alleles);
                Assert.All(state.Genotypes,entry=>Assert.Equal(KnowledgeLevel.Mastered,entry.Level));
            }
            else
            {
                Assert.Empty(state.Genotypes);
                Assert.Empty(state.Alleles);
            }
            Assert.Empty(state.Contributions);
            long revision=session.Revision;
            Assert.False(CodexKnowledgeEvents.Process(session,catalog,core.Query,
                id=>id!=null&&lookup.TryGetValue(id,out var item)?item:null,
                GeneticEventTypes.Planting,"plant-1","{}"));
            Assert.Equal(revision,session.Revision);
            Assert.True(CodexSaveStateCodec.TryDecode(CodexSaveStateCodec.Encode(state),out var decoded));
            Assert.NotNull(decoded);
            Assert.Equal(difficulty,decoded!.Difficulty);
            Assert.Single(decoded.Species);

            var maturityLookup=Index(B2TestSupport.TrackMaterial(core,record,"mature-1",1,"b5r-mature"));
            var matureState=new CodexSaveState {Difficulty=difficulty};
            var matureSession=new CodexSession();
            matureSession.LoadHost(matureState,true,"session-2");
            Assert.True(CodexKnowledgeEvents.Process(matureSession,catalog,core.Query,
                id=>id!=null&&maturityLookup.TryGetValue(id,out var item)?item:null,
                GeneticEventTypes.Maturity,"mature-1","{}"));
            Assert.Equal(KnowledgeLevel.Observed,Assert.Single(matureState.Species).Level);
            Assert.Empty(matureState.Detections);
            Assert.Empty(matureState.Contributions);
        }
    }

    [Fact]
    public void HarvestCloneAndNurseryEventsReuseMasteredKnowledgeButSexualOffspringNeverInherits()
    {
        var env=new B4PredictionEnv();
        var parentRecord=env.Record(("A",new[]{"A","a"}),("B",new[]{"B","b"}));
        var mutantRecord=env.Record(("A",new[]{"A","a"}),("B",new[]{"b","b"}));
        var parent=new CodexSaveState {Difficulty=ResearchDifficulty.Normal};
        var parentTracked=Index(B2TestSupport.TrackMaterial(env.Core,parentRecord,"parent-plant",1,"b5r-events"))["parent-plant"];
        Assert.True(CodexDiscovery.RecordDetection(parent,"parent-plant",parentTracked,env.Catalog,env.Core.Query));
        var session=new CodexSession();
        session.LoadHost(parent,true,"session-events");
        long cycle=3;
        string sexualOffspringId=PollinationOffspringRegistration.MaterialId("parent-plant",cycle);
        var clone=Index(B2TestSupport.TrackMaterial(env.Core,parentRecord,"clone-1",1,"b5r-events"))["clone-1"];
        var mutant=Index(B2TestSupport.TrackMaterial(env.Core,mutantRecord,"mutant-1",1,"b5r-events"))["mutant-1"];
        var harvest=Index(B2TestSupport.TrackMaterial(env.Core,parentRecord,"harvest-1",1,"b5r-events"))["harvest-1"];
        var offspring=Index(B2TestSupport.TrackMaterial(env.Core,parentRecord,sexualOffspringId,1,"b5r-events"))[sexualOffspringId];
        var seedling1=Index(B2TestSupport.TrackMaterial(env.Core,parentRecord,"seedling-1",1,"b5r-events"))["seedling-1"];
        var seedling2=Index(B2TestSupport.TrackMaterial(env.Core,parentRecord,"seedling-2",1,"b5r-events"))["seedling-2"];
        var lookup=Index(parentTracked,clone,mutant,harvest,offspring,seedling1,seedling2);
        TrackedMaterial? Find(string? id)=>id!=null&&lookup.TryGetValue(id,out var value)?value:null;

        Assert.True(CodexKnowledgeEvents.Process(session,env.Catalog,env.Core.Query,Find,
            GeneticEventTypes.ClonalPropagated,"clone-1",ClonalPayload("parent-plant","clone-1")));
        var parentDetection=parent.Detections.Single(item=>item.MaterialId=="parent-plant");
        var cloneDetection=parent.Detections.Single(item=>item.MaterialId=="clone-1");
        Assert.Equal(parentDetection.GenotypeKey,cloneDetection.GenotypeKey);
        Assert.Equal(KnowledgeLevel.Mastered,cloneDetection.Level);
        Assert.Single(parent.Genotypes);
        Assert.Empty(parent.Contributions);

        // 克隆突变体不继承亲本的检测记录；但普通难度下事件观察会独立学会突变体自身基因型。
        bool mutantChanged=CodexKnowledgeEvents.Process(session,env.Catalog,env.Core.Query,Find,
            GeneticEventTypes.ClonalPropagated,"mutant-1",ClonalPayload("parent-plant","mutant-1"));
        Assert.True(mutantChanged);
        Assert.DoesNotContain(parent.Detections,item=>item.MaterialId=="mutant-1");
        Assert.Equal(2,parent.Genotypes.Count);

        Assert.True(CodexKnowledgeEvents.Process(session,env.Catalog,env.Core.Query,Find,
            CodexKnowledgeEvents.NurseryEventType,"parent-plant",
            NurseryPayload("parent-plant","seedling-1","seedling-2")));
        Assert.Contains(parent.Detections,item=>item.MaterialId=="seedling-1"&&
            item.GenotypeKey==parentDetection.GenotypeKey);
        Assert.Contains(parent.Detections,item=>item.MaterialId=="seedling-2"&&
            item.GenotypeKey==parentDetection.GenotypeKey);
        Assert.Equal(2,parent.Genotypes.Count);

        Assert.True(CodexKnowledgeEvents.Process(session,env.Catalog,env.Core.Query,Find,
            GeneticEventTypes.Harvest,"parent-plant",
            HarvestPayload(cycle,"harvest-1",sexualOffspringId)));
        Assert.Contains(parent.Detections,item=>item.MaterialId=="harvest-1"&&
            item.GenotypeKey==parentDetection.GenotypeKey);
        Assert.DoesNotContain(parent.Detections,item=>item.MaterialId==sexualOffspringId);
        Assert.Equal(KnowledgeLevel.Observed,parent.Species.Single().Level);
        Assert.Equal(2,parent.Genotypes.Count);
        Assert.Empty(parent.Contributions);

        string beforeSexualBatch=CodexSaveStateCodec.Encode(parent);
        Assert.False(CodexKnowledgeEvents.Process(session,env.Catalog,env.Core.Query,Find,
            CodexKnowledgeEvents.BreedingStartEventType,"batch-1",
            JsonSerializer.Serialize(new {Kind="start",Plan=Plan(Change(null,"sexual-output-1"))})));
        Assert.Equal(beforeSexualBatch,CodexSaveStateCodec.Encode(parent));
        Assert.Equal(parent.Detections.Select(item=>item.MaterialId).Distinct(StringComparer.Ordinal).Count(),
            parent.Detections.Count);
    }

    [Fact]
    public void EquivalentMaterialTransfersReuseMasteredKnowledgeOnlyWhenGenotypeMatches()
    {
        var env=new B4PredictionEnv();
        var parentRecord=env.Record(("A",new[]{"A","a"}),("B",new[]{"B","b"}));
        var otherRecord=env.Record(("A",new[]{"A","a"}),("B",new[]{"b","b"}));
        var parentTracked=Index(B2TestSupport.TrackMaterial(env.Core,parentRecord,"parent-plant",1,"b5r-rekey"))["parent-plant"];
        var otherTracked=Index(B2TestSupport.TrackMaterial(env.Core,otherRecord,"p2",1,"b5r-rekey"))["p2"];
        var plant2=Index(B2TestSupport.TrackMaterial(env.Core,parentRecord,"plant-2",1,"b5r-rekey"))["plant-2"];
        var split=Index(B2TestSupport.TrackMaterial(env.Core,parentRecord,"split-1",1,"b5r-rekey"))["split-1"];
        var merged=Index(B2TestSupport.TrackMaterial(env.Core,parentRecord,"merged-1",1,"b5r-rekey"))["merged-1"];
        var bank1=Index(B2TestSupport.TrackMaterial(env.Core,parentRecord,"bank-1",1,"b5r-rekey"))["bank-1"];
        var bank2=Index(B2TestSupport.TrackMaterial(env.Core,otherRecord,"bank-2",1,"b5r-rekey"))["bank-2"];
        var bankMerged=Index(B2TestSupport.TrackMaterial(env.Core,parentRecord,"bank-merged",1,"b5r-rekey"))["bank-merged"];
        var withdraw=Index(B2TestSupport.TrackMaterial(env.Core,parentRecord,"withdraw-1",1,"b5r-rekey"))["withdraw-1"];
        var unknownSplit=Index(B2TestSupport.TrackMaterial(env.Core,otherRecord,"unknown-split",1,"b5r-rekey"))["unknown-split"];
        var lookup=Index(parentTracked,otherTracked,plant2,split,merged,bank1,bank2,bankMerged,withdraw,unknownSplit);
        TrackedMaterial? Find(string? id)=>id!=null&&lookup.TryGetValue(id,out var value)?value:null;
        var state=new CodexSaveState {Difficulty=ResearchDifficulty.Normal};
        var session=new CodexSession();
        session.LoadHost(state,true,"session-rekey");
        Assert.True(CodexDiscovery.RecordDetection(state,"parent-plant",parentTracked,env.Catalog,env.Core.Query));
        string parentKey=state.Detections.Single().GenotypeKey;

        Assert.True(CodexKnowledgeEvents.Process(session,env.Catalog,env.Core.Query,Find,
            GeneticEventTypes.Planting,"plant-2",JsonSerializer.Serialize(new
            {
                rulesRevision="rules",
                plan=Plan(Change("parent-plant","parent-plant"),Change(null,"plant-2"))
            })));
        Assert.Contains(state.Detections,item=>item.MaterialId=="plant-2"&&item.GenotypeKey==parentKey);

        Assert.True(CodexKnowledgeEvents.Process(session,env.Catalog,env.Core.Query,Find,
            GeneticEventTypes.BatchSplit,"split-1",JsonSerializer.Serialize(new
            {
                rulesRevision="rules",
                plan=Plan(Change("parent-plant","parent-plant"),Change(null,"split-1"))
            })));
        Assert.Contains(state.Detections,item=>item.MaterialId=="split-1"&&item.GenotypeKey==parentKey);
        // p2 未掌握时不会向 unknown-split 继承检测记录；普通难度观察只学习其自身基因型。
        Assert.True(CodexKnowledgeEvents.Process(session,env.Catalog,env.Core.Query,Find,
            GeneticEventTypes.BatchSplit,"unknown-split",JsonSerializer.Serialize(new
            {
                rulesRevision="rules",
                plan=Plan(Change("p2","p2"),Change(null,"unknown-split"))
            })));
        Assert.DoesNotContain(state.Detections,item=>item.MaterialId=="unknown-split");

        Assert.True(CodexKnowledgeEvents.Process(session,env.Catalog,env.Core.Query,Find,
            GeneticEventTypes.BatchMerge,"merged-1",JsonSerializer.Serialize(new
            {
                rulesRevision="rules",
                plan=Plan(Change("split-1",null),Change("p2","merged-1"))
            })));
        Assert.Contains(state.Detections,item=>item.MaterialId=="merged-1"&&item.GenotypeKey==parentKey);

        Assert.True(CodexKnowledgeEvents.Process(session,env.Catalog,env.Core.Query,Find,
            CodexKnowledgeEvents.GeneBankDepositEventType,"bank-1",JsonSerializer.Serialize(new
            {
                Kind="deposit",
                Plan=Plan(Change("parent-plant","parent-plant"),Change(null,"bank-1")),
                SourceMaterialId="parent-plant",
                OutputMaterialId="bank-1"
            })));
        Assert.Contains(state.Detections,item=>item.MaterialId=="bank-1"&&item.GenotypeKey==parentKey);

        Assert.True(CodexKnowledgeEvents.Process(session,env.Catalog,env.Core.Query,Find,
            CodexKnowledgeEvents.GeneBankWithdrawEventType,"bank-1",JsonSerializer.Serialize(new
            {
                Kind="withdraw",
                Plan=Plan(Change("bank-1","bank-1"),Change(null,"withdraw-1")),
                SourceMaterialId="bank-1",
                OutputMaterialId="withdraw-1"
            })));
        Assert.Contains(state.Detections,item=>item.MaterialId=="withdraw-1"&&item.GenotypeKey==parentKey);

        Assert.True(CodexKnowledgeEvents.Process(session,env.Catalog,env.Core.Query,Find,
            CodexKnowledgeEvents.GeneBankMergeEventType,"bank-merged",JsonSerializer.Serialize(new
            {
                Kind="merge",
                Plan=Plan(Change("bank-1",null),Change("bank-2",null),Change(null,"bank-merged")),
                SourceMaterialId="bank-1",
                TargetMaterialId="bank-2",
                OutputMaterialId="bank-merged"
            })));
        Assert.Contains(state.Detections,item=>item.MaterialId=="bank-merged"&&item.GenotypeKey==parentKey);
        Assert.DoesNotContain(state.Detections,item=>item.MaterialId=="bank-2");
        Assert.Equal(2,state.Genotypes.Count);
        Assert.Empty(state.Contributions);
    }

    [Fact]
    public void KnowledgeEventsRespectAuthorityAndIgnoreInvalidOrOversizedPayloads()
    {
        var env=new B4PredictionEnv();
        var record=env.Record(("A",new[]{"A","a"}),("B",new[]{"B","b"}));
        var tracked=B2TestSupport.TrackMaterial(env.Core,record,"plant-1",1,"b5r-auth");
        TrackedMaterial? Find(string? id)=>id=="plant-1"?tracked:null;

        var guest=new CodexSession();
        guest.LoadGuest();
        Assert.False(CodexKnowledgeEvents.Process(guest,env.Catalog,env.Core.Query,Find,
            GeneticEventTypes.Planting,"plant-1","{}"));
        Assert.Null(guest.State);

        var readOnlyState=new CodexSaveState();
        var readOnly=new CodexSession();
        readOnly.LoadHost(readOnlyState,false,"session-ro");
        string before=CodexSaveStateCodec.Encode(readOnlyState);
        Assert.False(CodexKnowledgeEvents.Process(readOnly,env.Catalog,env.Core.Query,Find,
            GeneticEventTypes.Planting,"plant-1","{}"));
        Assert.Equal(before,CodexSaveStateCodec.Encode(readOnlyState));
        Assert.Equal(CodexMutationResult.DeniedGuestReadOnly,
            guest.ObserveMaterial(tracked,ObserveMode.Observe,env.Catalog,env.Core.Query));

        var hostState=new CodexSaveState();
        var host=new CodexSession();
        host.LoadHost(hostState,true,"session-host");
        string hostBefore=CodexSaveStateCodec.Encode(hostState);
        Assert.False(CodexKnowledgeEvents.Process(host,env.Catalog,env.Core.Query,Find,
            GeneticEventTypes.Harvest,"plant-1","{"));
        Assert.False(CodexKnowledgeEvents.Process(host,env.Catalog,env.Core.Query,Find,
            GeneticEventTypes.ClonalPropagated,"plant-1","{}"));
        Assert.False(CodexKnowledgeEvents.Process(host,env.Catalog,env.Core.Query,Find,
            CodexKnowledgeEvents.NurseryEventType,"plant-1","{}"));
        Assert.False(CodexKnowledgeEvents.Process(host,env.Catalog,env.Core.Query,Find,
            GeneticEventTypes.Harvest,"plant-1",new string('x',CodexKnowledgeEvents.MaximumPayloadLength+1)));
        Assert.False(CodexKnowledgeEvents.Process(host,env.Catalog,env.Core.Query,Find,
            GeneticEventTypes.Planting,"plant-1",null));
        Assert.Equal(hostBefore,CodexSaveStateCodec.Encode(hostState));
    }

    [Fact]
    public void DifficultySwitchPreservesKnowledgeAndNeverCreatesContributionsOrExperience()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var text=B2TestSupport.EnglishText();
        var tulip=core.InitialMaterials.Create(B2TestSupport.SpeciesId("tulip"));
        var tracked=B2TestSupport.TrackMaterial(core,tulip,"tulip-1",1,"b5r-switch");
        var state=new CodexSaveState {Difficulty=ResearchDifficulty.Normal};
        var session=new CodexSession();
        session.LoadHost(state,true,"session-switch");
        Assert.Equal(CodexMutationResult.Applied,
            session.ObserveMaterial(tracked,ObserveMode.Observe,catalog,core.Query));
        Assert.Equal(CodexMutationResult.Applied,
            session.RecordDetection("tulip-1",tracked,catalog,core.Query));
        Assert.Equal(CodexMutationResult.Applied,
            session.RecordContribution("1001",ContributionKind.Discovery,"test|fact",1));
        int speciesCount=state.Species.Count;
        int traitCount=state.Traits.Count;
        int genotypeCount=state.Genotypes.Count;
        int alleleCount=state.Alleles.Count;
        int detectionCount=state.Detections.Count;
        int contributionCount=state.Contributions.Count;
        string normalJson=CodexSaveStateCodec.Encode(state);

        foreach(var difficulty in new[]{ResearchDifficulty.Casual,ResearchDifficulty.Hard,ResearchDifficulty.Hardcore})
        {
            Assert.Equal(CodexMutationResult.Applied,session.SetDifficulty(difficulty));
            Assert.Equal(speciesCount,state.Species.Count);
            Assert.Equal(traitCount,state.Traits.Count);
            Assert.Equal(genotypeCount,state.Genotypes.Count);
            Assert.Equal(alleleCount,state.Alleles.Count);
            Assert.Equal(detectionCount,state.Detections.Count);
            Assert.Equal(contributionCount,state.Contributions.Count);
            Assert.True(CodexSaveStateCodec.TryDecode(CodexSaveStateCodec.Encode(state),out var decoded));
            Assert.Equal(difficulty,decoded!.Difficulty);
            var lookup=B2TestSupport.Lookup(tracked);
            var presentation=CodexPresentation.BuildMaterial(lookup,"Tulip Seeds",catalog,core.Query,state,
                difficulty,text,null);
            string detailValues=string.Join("\n",presentation.Detail.Sections
                .SelectMany(section=>section.Rows.Select(row=>row.Value)));
            if(difficulty is ResearchDifficulty.Casual or ResearchDifficulty.Normal)
            {
                Assert.Contains("F/F",detailValues,StringComparison.Ordinal);
                Assert.DoesNotContain("Flower Color: F / F",detailValues,StringComparison.Ordinal);
            }
            else
            {
                Assert.DoesNotContain("F/F",detailValues,StringComparison.Ordinal);
                Assert.Contains("Restricted by research difficulty",detailValues,StringComparison.Ordinal);
            }
        }
        Assert.Equal(CodexMutationResult.Applied,session.SetDifficulty(ResearchDifficulty.Normal));
        Assert.Equal(normalJson,CodexSaveStateCodec.Encode(state));

        var empty=new CodexSaveState {Difficulty=ResearchDifficulty.Normal};
        var emptySession=new CodexSession();
        emptySession.LoadHost(empty,true,"session-empty");
        foreach(var difficulty in GeneticsVisibility.All)
        {
            var result=emptySession.SetDifficulty(difficulty);
            Assert.True(result is CodexMutationResult.Applied or CodexMutationResult.NoChange);
            Assert.Empty(empty.Contributions);
            Assert.Empty(empty.Detections);
        }
    }

    [Fact]
    public void PredictionPolicyAndPresentationKeepCalculationSeparateFromVisibility()
    {
        var casual=BreedingPredictionPolicy.Evaluate(ResearchDifficulty.Casual);
        Assert.True(casual.ExactAllowed);
        Assert.True(casual.ShowGenotype);
        Assert.True(casual.ShowAlleles);
        Assert.True(casual.ShowChromosome);
        Assert.True(casual.ShowPloidy);
        Assert.True(casual.ShowPhenotype);
        Assert.True(casual.ShowTargets);

        var normal=BreedingPredictionPolicy.Evaluate(ResearchDifficulty.Normal);
        Assert.True(normal.ExactAllowed);
        Assert.True(normal.ShowGenotype);
        Assert.True(normal.ShowAlleles);
        Assert.False(normal.ShowChromosome);
        Assert.True(normal.ShowPloidy);
        Assert.True(normal.ShowPhenotype);

        var hard=BreedingPredictionPolicy.Evaluate(ResearchDifficulty.Hard);
        Assert.False(hard.ExactAllowed);
        Assert.Equal("difficulty_hard",hard.RestrictedReasonCode);
        Assert.Equal("breeding.prediction.reason.difficulty_hard",hard.RestrictedReasonKey);

        var hardcore=BreedingPredictionPolicy.Evaluate(ResearchDifficulty.Hardcore);
        Assert.False(hardcore.ExactAllowed);
        Assert.Equal("difficulty_hardcore",hardcore.RestrictedReasonCode);

        var row=new BreedingPredictionRow("k","Label",0.5,1,"offspring");
        var raw=new BreedingPredictionResult
        {
            Mode=BreedingPredictionMode.Exact,
            IsComplete=true,
            StrategyLabel="Exact",
            ReasonCode="core.prediction.exact",
            ReasonText="exact",
            Compatible=true,
            CompatibilityStatus="Compatible",
            TotalCombinations=4,
            MaxCombinations=4096,
            ShowGenotype=true,
            ShowAlleles=true,
            ShowChromosome=true,
            ShowPloidy=true,
            ShowPhenotype=true,
            ShowViability=true,
            ShowFertility=true,
            ShowTargets=true,
            ViableRate=1,
            FertilityRate=1,
            TargetCombinationProbability=0.75,
            ViableRateText="100%",
            FertilityRateText="100%",
            TargetCombinationText="target",
            OutcomeRows=new[]{row},
            GenotypeRows=new[]{row},
            PhenotypeRows=new[]{row},
            PloidyRows=new[]{row},
            ChromosomeRows=new[]{row},
            LinkageRows=new[]{row},
            TargetRows=new[]{row},
            ParentSummary=new[]{new PresentationRow("Parent","Value")}
        };
        var normalResult=BreedingPredictionPresentation.Apply(raw,normal);
        Assert.Equal(BreedingPredictionMode.Exact,normalResult.Mode);
        Assert.True(normalResult.ShowGenotype);
        Assert.NotEmpty(normalResult.GenotypeRows);
        Assert.NotEmpty(normalResult.PhenotypeRows);
        Assert.NotEmpty(normalResult.PloidyRows);
        Assert.Empty(normalResult.ChromosomeRows);
        Assert.Empty(normalResult.LinkageRows);
        Assert.NotEmpty(normalResult.TargetRows);
        Assert.Equal(0.75,normalResult.TargetCombinationProbability!.Value,6);

        var casualResult=BreedingPredictionPresentation.Apply(raw,casual);
        Assert.NotEmpty(casualResult.ChromosomeRows);
        Assert.NotEmpty(casualResult.LinkageRows);

        var hardcoreResult=BreedingPredictionPresentation.Apply(raw,hardcore);
        Assert.Equal(BreedingPredictionMode.Restricted,hardcoreResult.Mode);
        Assert.False(hardcoreResult.IsComplete);
        Assert.Equal("difficulty_hardcore",hardcoreResult.ReasonCode);
        Assert.Empty(hardcoreResult.OutcomeRows);
        Assert.Empty(hardcoreResult.GenotypeRows);
        Assert.Empty(hardcoreResult.PhenotypeRows);
        Assert.Empty(hardcoreResult.PloidyRows);
        Assert.Empty(hardcoreResult.ChromosomeRows);
        Assert.Empty(hardcoreResult.LinkageRows);
        Assert.Empty(hardcoreResult.TargetRows);
        Assert.Null(hardcoreResult.ViableRate);
        Assert.Null(hardcoreResult.TargetCombinationProbability);
        Assert.NotEmpty(hardcoreResult.ParentSummary);
    }

    [Fact]
    public void NormalViewsExposeActualGenotypeWithoutDetectionWhileRestrictedViewsDoNotLeakHiddenGenotype()
    {
        var env=new B4PredictionEnv();
        var text=B2TestSupport.EnglishText();
        var firstRecord=env.Record(("A",new[]{"A","A"}),("B",new[]{"B","B"}));
        var secondRecord=env.Record(("A",new[]{"A","a"}),("B",new[]{"B","b"}));
        var first=Index(B2TestSupport.TrackMaterial(env.Core,firstRecord,"mat-1",1,"b5r-leak"))["mat-1"];
        var second=Index(B2TestSupport.TrackMaterial(env.Core,secondRecord,"mat-2",1,"b5r-leak"))["mat-2"];
        var firstKey=GenotypeSignature.Compute(firstRecord,env.Catalog.Schemas[0]);
        var secondKey=GenotypeSignature.Compute(secondRecord,env.Catalog.Schemas[0]);
        Assert.NotEqual(firstKey,secondKey);

        var state=new CodexSaveState {Difficulty=ResearchDifficulty.Normal};
        Assert.Equal(DiscoveryOutcome.Changed,CodexDiscovery.Observe(state,first,ObserveMode.Observe,
            ResearchDifficulty.Normal,env.Catalog,env.Core.Query));
        Assert.False(CodexDiscovery.Observe(state,second,ObserveMode.Observe,
            ResearchDifficulty.Normal,env.Catalog,env.Core.Query)==DiscoveryOutcome.InvalidMaterial);
        HostGeneBankRecord Host(TrackedMaterial material,string recordId,string materialId,string itemName)=>
            new(recordId,materialId,1,"(O)100",itemName,0,null,false,
                new HostMaterialEntityLookup(HostMaterialLookupStatus.Available,materialId,
                    material.Record.Material.Identity.SpeciesId,"(O)100","seed",
                    HostMaterialEntityKind.Item,material));
        var hostFirst=Host(first,"rec-1","mat-1","Seed");
        var hostSecond=Host(second,"rec-2","mat-2","Seed");
        var normalViews=GeneBankPresentation.BuildRecords(new[]{hostFirst,hostSecond},env.Catalog,
            env.Core.Query,state,ResearchDifficulty.Normal,text);
        Assert.Equal(2,normalViews.Count);
        Assert.Empty(state.Detections);
        // R05：普通难度合法观察同步掌握两种不同材料基因型，但种质库只读投影不写状态。
        Assert.Equal(2,state.Genotypes.Count);
        Assert.NotEmpty(state.Alleles);
        Assert.All(normalViews,view=>Assert.True(view.GenotypeAllowed));
        Assert.All(normalViews,view=>Assert.True(view.GenotypeVisible));
        Assert.Equal(firstKey,normalViews[0].VisibleGenotypeKey);
        Assert.Equal(secondKey,normalViews[1].VisibleGenotypeKey);
        Assert.NotEqual(normalViews[0].SearchText,normalViews[1].SearchText);
        Assert.NotEqual(GeneBankGrouping.GroupKey(normalViews[0],GeneBankGroupMode.Genotype),
            GeneBankGrouping.GroupKey(normalViews[1],GeneBankGroupMode.Genotype));
        var normalRows=GeneBankPresentation.BuildComparison(normalViews,text);
        Assert.Contains(normalRows,row=>row.Label=="Genotype"&&
            row.Values.Distinct(StringComparer.Ordinal).Count()==2);

        var mastered=new CodexSaveState {Difficulty=ResearchDifficulty.Hardcore};
        Assert.True(CodexDiscovery.RecordDetection(mastered,"mat-1",first,env.Catalog,env.Core.Query));
        Assert.True(CodexDiscovery.RecordDetection(mastered,"mat-2",second,env.Catalog,env.Core.Query));
        string hiddenKey=mastered.Genotypes[0].GenotypeKey;
        foreach(var difficulty in new[]{ResearchDifficulty.Hard,ResearchDifficulty.Hardcore})
        {
            var hiddenViews=GeneBankPresentation.BuildRecords(new[]{hostFirst,hostSecond},env.Catalog,
                env.Core.Query,mastered,difficulty,text);
            Assert.Equal(2,hiddenViews.Count);
            Assert.Equal(hiddenViews[0].SearchText,hiddenViews[1].SearchText);
            Assert.All(hiddenViews,view=>Assert.False(view.GenotypeAllowed));
            Assert.All(hiddenViews,view=>Assert.False(view.GenotypeVisible));
            Assert.All(hiddenViews,view=>Assert.Null(view.VisibleGenotypeKey));
            Assert.Equal(GeneBankGrouping.GroupKey(hiddenViews[0],GeneBankGroupMode.Genotype),
                GeneBankGrouping.GroupKey(hiddenViews[1],GeneBankGroupMode.Genotype));
            var hiddenRows=GeneBankPresentation.BuildComparison(hiddenViews,text);
            Assert.All(hiddenRows,row=>Assert.Single(row.Values.Distinct(StringComparer.Ordinal)));
            foreach(var key in new[]{firstKey,secondKey,hiddenKey})
            {
                Assert.DoesNotContain(key,hiddenViews[0].SearchText,StringComparison.Ordinal);
                Assert.DoesNotContain(key,hiddenViews[1].SearchText,StringComparison.Ordinal);
            }
            var codexEntries=CodexPresentation.BuildCodexEntries(env.Catalog,env.Core.Query,mastered,
                difficulty,text);
            Assert.DoesNotContain(codexEntries,entry=>entry.Kind==CodexEntryKind.Genotype);
            Assert.DoesNotContain(codexEntries,entry=>entry.Kind==CodexEntryKind.Allele);
            Assert.DoesNotContain(codexEntries,entry=>entry.SearchText.Contains(hiddenKey,StringComparison.Ordinal));
        }
        var hiddenViewsForVm=GeneBankPresentation.BuildRecords(new[]{hostFirst,hostSecond},env.Catalog,
            env.Core.Query,mastered,ResearchDifficulty.Hardcore,text);
        var source=new GeneBankViewSource(HostGeneBankReadStatus.Available,null,0,0,hiddenViewsForVm,
            Array.Empty<GeneBankInventoryItem>(),false,false,null){Difficulty=ResearchDifficulty.Hardcore};
        var vm=new GeneBankViewModel(()=>source,new FakeGeneBankOperations(),new GeneBankFavoritesState(),
            "1001",null,text);
        Assert.Equal(2,vm.TotalEntries);
        Assert.Equal(new[]{"rec-1","rec-2"},vm.Entries.Select(item=>item.RecordId).ToArray());
        Assert.Single(vm.PloidyFilters);
        vm.SearchText=hiddenKey;
        Assert.True(vm.IsEmpty);
        Assert.Equal(0,vm.TotalEntries);
        vm.SearchText="";
        Assert.Equal(2,vm.TotalEntries);
    }

    [Fact]
    public void GameplayWiringUsesHostEventsAndKeepsResearchContributionAndXpClosed()
    {
        string runtime=ReadBaseSource("CodexRuntime.cs");
        Assert.Contains("GetEvents(",runtime,StringComparison.Ordinal);
        Assert.Contains("GeneticEventTypes.Planting",runtime,StringComparison.Ordinal);
        Assert.Contains("GeneticEventTypes.Maturity",runtime,StringComparison.Ordinal);
        Assert.Contains("GeneticEventTypes.Harvest",runtime,StringComparison.Ordinal);
        Assert.Contains("GeneticEventTypes.ClonalPropagated",runtime,StringComparison.Ordinal);
        Assert.Contains("CodexKnowledgeEvents.NurseryEventType",runtime,StringComparison.Ordinal);
        Assert.Contains("CodexKnowledgeEvents.Process",runtime,StringComparison.Ordinal);
        Assert.DoesNotContain("RecordDetection",runtime,StringComparison.Ordinal);
        Assert.DoesNotContain("RecordContribution",runtime,StringComparison.Ordinal);

        string events=ReadBaseSource("Gameplay","CodexKnowledgeEvents.cs");
        Assert.Contains("GeneticEventTypes.Planting",events,StringComparison.Ordinal);
        Assert.Contains("GeneticEventTypes.Harvest",events,StringComparison.Ordinal);
        Assert.Contains("GeneticEventTypes.ClonalPropagated",events,StringComparison.Ordinal);
        Assert.Contains("NurseryEventType",events,StringComparison.Ordinal);
        Assert.Contains("InheritSexualOffspringDetection",events,StringComparison.Ordinal);
        Assert.DoesNotContain("RecordDetection",events,StringComparison.Ordinal);
        Assert.DoesNotContain("RecordContribution",events,StringComparison.Ordinal);

        string bank=ReadBaseSource("GeneBankRuntime.cs");
        Assert.Contains("BuildHostViews(snapshot,observeMaterials:true)",bank,StringComparison.Ordinal);
        Assert.Contains("BuildHostViews(snapshot,observeMaterials:false)",bank,StringComparison.Ordinal);

        string prediction=ReadBaseSource("Gameplay","BreedingPrediction.cs");
        Assert.DoesNotContain("HasMastered",prediction,StringComparison.Ordinal);
        Assert.DoesNotContain("FindMasteredGenotype",prediction,StringComparison.Ordinal);

        var baseDirectory=B2TestSupport.BaseDirectory();
        var productionFiles=Directory.GetFiles(baseDirectory,"*.cs",SearchOption.AllDirectories)
            .Where(path=>!path.Contains(Path.Combine("Tests",string.Empty),StringComparison.Ordinal))
            .Where(path=>!path.Contains(Path.Combine("bin",string.Empty),StringComparison.Ordinal))
            .Where(path=>!path.Contains(Path.Combine("obj",string.Empty),StringComparison.Ordinal))
            .ToArray();
        foreach(var file in productionFiles)
        {
            string source=File.ReadAllText(file);
            bool spaceCoreAdapter=file.EndsWith(Path.Combine("Gameplay","SpaceCoreGeneticsSkillAdapter.cs"),
                StringComparison.Ordinal);
            Assert.DoesNotContain("AddExperienceForCustomSkill",source,StringComparison.Ordinal);
            Assert.DoesNotContain("Skills.AddExperience",source,StringComparison.Ordinal);
            if(!spaceCoreAdapter)
            {
                Assert.DoesNotContain("AddCustomSkillExperience",source,StringComparison.Ordinal);
            }
            else
            {
                Assert.Equal(1,source.Split("AddCustomSkillExperience(",StringSplitOptions.None).Length-1);
            }
            string name=Path.GetFileName(file);
            if(name is not ("CodexSession.cs" or "CodexContributions.cs"))
            {
                Assert.DoesNotContain("RecordContribution(",source,StringComparison.Ordinal);
                Assert.DoesNotContain("ContributionLedger.Record(",source,StringComparison.Ordinal);
            }
            if(name!="GeneticsSkillConfig.cs")
                Assert.DoesNotContain("ResearchAndDetectionCostMultiplier",source,StringComparison.Ordinal);
        }
        var config=GeneticsSkillConfig.Default();
        Assert.Equal(6,config.Professions.Count);
        Assert.Contains(config.Professions,item=>item.Key=="researcher");
        Assert.Equal(1.0,config.Effects.ResearchAndDetectionCostMultiplier);
        Assert.Equal(1.0,config.Effects.GeneticAnalysisEfficiencyMultiplier);
    }

    [Fact]
    public void SaveSchemaVersionGuestSnapshotAndMultiplayerPermissionsRemainUnchanged()
    {
        var properties=typeof(CodexSaveState).GetProperties()
            .Select(property=>property.Name).OrderBy(name=>name,StringComparer.Ordinal).ToArray();
        Assert.Equal(new[]
        {
            "Alleles","Contributions","Detections","Difficulty","Genotypes","NpcPreferenceDiscoveries",
            "PracticeStates","RecentPracticeEvents","ResearchAwards","Species","Traits","Version"
        },properties);
        Assert.Equal(2,CodexSaveState.CurrentVersion);

        var env=new B4PredictionEnv();
        var record=env.Record(("A",new[]{"A","a"}),("B",new[]{"B","b"}));
        var tracked=Index(B2TestSupport.TrackMaterial(env.Core,record,"plant-1",1,"b5r-save"))["plant-1"];
        var state=new CodexSaveState {Difficulty=ResearchDifficulty.Hard};
        var host=new CodexSession();
        host.LoadHost(state,true,"session-save");
        Assert.True(CodexKnowledgeEvents.Process(host,env.Catalog,env.Core.Query,
            id=>id=="plant-1"?tracked:null,GeneticEventTypes.Planting,"plant-1","{}"));
        Assert.Equal(CodexMutationResult.Applied,
            host.RecordContribution("1001",ContributionKind.Observation,"test|fact",2));
        string encoded=CodexSaveStateCodec.Encode(state);
        Assert.True(CodexSaveStateCodec.TryDecode(encoded,out var decoded));
        Assert.NotNull(decoded);
        Assert.Equal(encoded,CodexSaveStateCodec.Encode(decoded!));
        Assert.Single(decoded!.Contributions);
        Assert.Single(decoded.Species);
        Assert.Empty(decoded.Detections);

        var snapshot=host.CreateHostSnapshot();
        Assert.NotNull(snapshot);
        Assert.DoesNotContain("\"Contributions\":[{",snapshot!.StateJson,StringComparison.Ordinal);
        var guest=new CodexSession();
        guest.LoadGuest();
        Assert.Equal(CodexMutationResult.Applied,guest.ApplyGuestSnapshot(snapshot));
        Assert.Single(guest.State!.Species);
        Assert.Empty(guest.State.Contributions);
        string guestBefore=CodexSaveStateCodec.Encode(guest.State);
        Assert.False(CodexKnowledgeEvents.Process(guest,env.Catalog,env.Core.Query,
            id=>id=="plant-1"?tracked:null,GeneticEventTypes.Planting,"plant-1","{}"));
        Assert.Equal(CodexMutationResult.DeniedGuestReadOnly,
            guest.ObserveMaterial(tracked,ObserveMode.Observe,env.Catalog,env.Core.Query));
        Assert.Equal(CodexMutationResult.DeniedGuestReadOnly,
            guest.SetDifficulty(ResearchDifficulty.Casual));
        Assert.Equal(guestBefore,CodexSaveStateCodec.Encode(guest.State));

        string networkAdapter=File.ReadAllText(Path.Combine(B2TestSupport.RepoRoot(),
            "StardewGenetics.Host","SmapiNetworkAdapter.cs"));
        Assert.Contains("RealRemoteWritesEnabled=false",networkAdapter,StringComparison.Ordinal);
        string hostApi=File.ReadAllText(Path.Combine(B2TestSupport.RepoRoot(),
            "StardewGenetics.Host","IGeneticsHostApi.cs"));
        Assert.Contains("RemoteWritesEnabled",hostApi,StringComparison.Ordinal);
    }
}
