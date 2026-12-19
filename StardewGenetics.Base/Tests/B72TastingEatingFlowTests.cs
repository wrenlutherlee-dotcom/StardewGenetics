using System.Reflection;
using System.Text.RegularExpressions;
using StardewGenetics.Core.Api;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

public sealed class B72TastingEatingFlowTests
{
    private static (StardewGenetics.Core.Runtime.GeneticsCore Core,GeneticsCatalog Catalog,
        StardewGenetics.Core.Contracts.GeneticRecord Record) Setup()
    {
        var (core,catalog)=B72TestSupport.LoadOfficial();
        var record=B72TestSupport.WithMaterialId(B72TestSupport.SpeciesRecord(core),"material-a");
        return (core,catalog,record);
    }

    private static TastingKnowledge Project(TastingPreEatSnapshot snapshot)
    {
        var ruleSet=B72TestSupport.OfficialRuleSet();
        var (_,catalog)=B72TestSupport.LoadOfficial();
        var service=new EvaluationService(()=>ruleSet);
        var result=TastingSensoryProjector.Project(ruleSet,snapshot.Phenotype,
            EvaluationSubject.RawMaterial(snapshot.SpeciesId,snapshot.ItemQualifiedItemId,snapshot.Category),
            new EvaluationContext(BaseEvaluationContent.FreshEatingUseId,EvaluationAuthority.HostAuthoritative,
                2,snapshot.SaveId,false),TastingEffectRanges.FromCatalog(catalog),service);
        Assert.True(result.Success,result.Error);
        return result.Knowledge!;
    }

    private static bool CompleteCycle(TastingPendingTracker tracker,TastingPreEatSnapshot snapshot,
        long startTick=0,long doneTick=10,string? payloadFingerprint=null)
    {
        Assert.True(tracker.BeginAttempt(snapshot,startTick));
        Assert.True(tracker.ConfirmConsumption(B72TestSupport.Evidence(snapshot),
            payloadFingerprint??snapshot.StableItemFingerprint,startTick));
        return tracker.Complete(snapshot.PlayerId,snapshot.SaveId,
            payloadFingerprint??snapshot.StableItemFingerprint,doneTick)==snapshot;
    }

    [Fact]
    public void LegalGeneticFoodRecordsOnceShowsFeedbackOnlyOnFirstTasteAndDuplicatesStaySilent()
    {
        var (core,catalog,record)=Setup();
        var controller=B72TestSupport.LoadedHostController(out _);
        var tracker=new TastingPendingTracker();
        var snapshot=B72TestSupport.Snapshot(core,catalog,record,stack:3,
            effects:new[]{(B72TestSupport.Sweetness,0.8m),(B72TestSupport.Nutrition,1.5m)});
        Assert.True(CompleteCycle(tracker,snapshot));
        var knowledge=Project(snapshot);
        var first=controller.TryRecord(snapshot.PlayerId,snapshot.Day,
            TastingContract.DefaultMaxRecordsPerPlayer,snapshot.StackIdentity,knowledge);
        Assert.Equal(TastingOutcomeStatus.RecordedFirstTime,first.Status);
        Assert.NotNull(first.Observations);
        string feedback=TastingFeedbackFormatter.Format(snapshot.ItemDisplayName,first.Observations!,
            first.Conclusion,B2TestSupport.FileTranslator("default.json"));
        Assert.Contains("First tasting: Parsnip",feedback,StringComparison.Ordinal);
        Assert.Contains("Intensely sweet",feedback,StringComparison.Ordinal);
        Assert.Contains("Fresh tasting conclusion:",feedback,StringComparison.Ordinal);
        Assert.DoesNotContain("nutrition",feedback,StringComparison.OrdinalIgnoreCase);

        var secondHarvestRecord=record with {MaterialId="material-b"};
        var secondSnapshot=B72TestSupport.Snapshot(core,catalog,secondHarvestRecord,stack:7,
            effects:new[]{(B72TestSupport.Sweetness,0.8m),(B72TestSupport.Nutrition,0.8m)});
        Assert.Equal(snapshot.StackIdentity.Fingerprint,secondSnapshot.StackIdentity.Fingerprint);
        Assert.True(CompleteCycle(tracker,secondSnapshot,20,30));
        var duplicate=controller.TryRecord(secondSnapshot.PlayerId,secondSnapshot.Day,
            TastingContract.DefaultMaxRecordsPerPlayer,secondSnapshot.StackIdentity,Project(secondSnapshot));
        Assert.Equal(TastingOutcomeStatus.Duplicate,duplicate.Status);
        Assert.Null(duplicate.Candidate);
        Assert.Single(controller.State!.Players.Single().Records);
        Assert.Single(controller.State.SharedKnowledge);
        Assert.False(controller.TryRecord(secondSnapshot.PlayerId,secondSnapshot.Day,
            TastingContract.DefaultMaxRecordsPerPlayer,secondSnapshot.StackIdentity,Project(secondSnapshot))
            .Status==TastingOutcomeStatus.RecordedFirstTime);
    }

    [Fact]
    public void NormalFoodCancelFailureStaleAndDuplicateEventsNeverRecord()
    {
        var (core,catalog,record)=Setup();
        var controller=B72TestSupport.LoadedHostController(out _);
        var tracker=new TastingPendingTracker();
        var snapshot=B72TestSupport.Snapshot(core,catalog,record,stack:3,
            effects:new[]{(B72TestSupport.Sweetness,0.6m)});

        // 普通非遗传食物不会创建快照，完成事件也不会匹配任何品鉴记录。
        Assert.Equal(TastingPendingPhase.None,tracker.Phase);
        Assert.Null(tracker.Complete(snapshot.PlayerId,snapshot.SaveId,snapshot.StableItemFingerprint,1));
        Assert.Empty(controller.State!.Players);

        // 取消/未实际消耗：调用返回前未确认，下一节拍清理。
        Assert.True(tracker.BeginAttempt(snapshot,0));
        tracker.OnTick(snapshot.PlayerId,snapshot.SaveId,true,snapshot.StableItemFingerprint,1);
        Assert.Equal(TastingPendingPhase.None,tracker.Phase);
        Assert.False(tracker.ConfirmConsumption(B72TestSupport.Evidence(snapshot),
            snapshot.StableItemFingerprint,1));
        Assert.Null(tracker.Complete(snapshot.PlayerId,snapshot.SaveId,
            snapshot.StableItemFingerprint,2));

        // 食用失败/冷却/证据不足：所有变体均拒绝并清理快照。
        var invalidEvidence=new[]
        {
            B72TestSupport.Evidence(snapshot,vanilla:false),
            B72TestSupport.Evidence(snapshot,payloadIdentity:false),
            B72TestSupport.Evidence(snapshot,payloadUnbound:false),
            B72TestSupport.Evidence(snapshot,slotAfter:snapshot.StackAtCapture),
            B72TestSupport.Evidence(snapshot,slotAfter:snapshot.StackAtCapture-2),
            B72TestSupport.Evidence(snapshot,remainingVerified:false),
            B72TestSupport.Evidence(snapshot,playerId:"9999"),
            B72TestSupport.Evidence(snapshot,saveId:"other-save")
        };
        foreach(var evidence in invalidEvidence)
        {
            Assert.True(tracker.BeginAttempt(snapshot,0));
            Assert.False(tracker.ConfirmConsumption(evidence,snapshot.StableItemFingerprint,0));
            Assert.Equal(TastingPendingPhase.None,tracker.Phase);
        }

        // 已确认消耗但动画中途取消（isEating=false）或载荷变化时清理，不生成记录。
        Assert.True(tracker.BeginAttempt(snapshot,0));
        Assert.True(tracker.ConfirmConsumption(B72TestSupport.Evidence(snapshot),
            snapshot.StableItemFingerprint,0));
        tracker.OnTick(snapshot.PlayerId,snapshot.SaveId,false,snapshot.StableItemFingerprint,1);
        Assert.Equal(TastingPendingPhase.None,tracker.Phase);
        Assert.Null(tracker.Complete(snapshot.PlayerId,snapshot.SaveId,
            snapshot.StableItemFingerprint,2));

        Assert.True(tracker.BeginAttempt(snapshot,0));
        Assert.True(tracker.ConfirmConsumption(B72TestSupport.Evidence(snapshot),
            snapshot.StableItemFingerprint,0));
        tracker.OnTick(snapshot.PlayerId,snapshot.SaveId,true,"different-payload",1);
        Assert.Equal(TastingPendingPhase.None,tracker.Phase);
        Assert.Empty(controller.State.Players);
    }

    [Fact]
    public void LastItemSnapshotAndFullStatsSucceedWithoutAnyStatDeltaDependency()
    {
        var (core,catalog,record)=Setup();
        var controller=B72TestSupport.LoadedHostController(out _);
        var snapshot=B72TestSupport.Snapshot(core,catalog,record,stack:1,
            effects:new[]{(B72TestSupport.Sweetness,0.8m),(B72TestSupport.Aroma,0.5m)});
        Assert.NotNull(snapshot.Phenotype);
        var tracker=new TastingPendingTracker();
        Assert.True(tracker.BeginAttempt(snapshot,0));
        var lastItemEvidence=B72TestSupport.Evidence(snapshot,slotAfter:0,remainingVerified:null);
        Assert.True(tracker.ConfirmConsumption(lastItemEvidence,snapshot.StableItemFingerprint,0));
        var completed=tracker.Complete(snapshot.PlayerId,snapshot.SaveId,snapshot.StableItemFingerprint,10);
        Assert.Same(snapshot,completed);
        Assert.Equal(1,completed!.StackAtCapture);
        Assert.Equal(snapshot.StableItemFingerprint,completed.StableItemFingerprint);
        Assert.Equal(snapshot.Phenotype,completed.Phenotype);
        var result=controller.TryRecord(completed.PlayerId,completed.Day,
            TastingContract.DefaultMaxRecordsPerPlayer,completed.StackIdentity,Project(completed));
        Assert.Equal(TastingOutcomeStatus.RecordedFirstTime,result.Status);
        Assert.Single(controller.State!.Players.Single().Records);
        Assert.Equal(result.KnowledgeId,controller.State.SharedKnowledge.Single().KnowledgeId);

        foreach(var type in new[]
                {
                    typeof(TastingPreEatSnapshot),typeof(TastingEatEvidence),typeof(TastingRecord),
                    typeof(TastingKnowledge)
                })
        {
            var propertyNames=type.GetProperties(BindingFlags.Public|BindingFlags.Instance)
                .Select(property=>property.Name).ToArray();
            Assert.DoesNotContain(propertyNames,name=>
                name.Contains("Health",StringComparison.OrdinalIgnoreCase)||
                name.Contains("Stamina",StringComparison.OrdinalIgnoreCase)||
                name.Contains("Buff",StringComparison.OrdinalIgnoreCase));
        }
        var evidenceProperties=typeof(TastingEatEvidence).GetProperties(BindingFlags.Public|BindingFlags.Instance)
            .Select(property=>property.Name).ToArray();
        Assert.DoesNotContain(evidenceProperties,name=>
            name.Contains("Health",StringComparison.OrdinalIgnoreCase)||
            name.Contains("Stamina",StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void StaleSnapshotsAndDuplicateCompletionEventsCannotMatchNewEatingEvents()
    {
        var (core,catalog,record)=Setup();
        var tracker=new TastingPendingTracker();
        var snapshotA=B72TestSupport.Snapshot(core,catalog,record,stack:3,displayName:"Old Parsnip",
            itemView:B72TestSupport.ItemView(name:"Old Parsnip",quality:1,
                modData:new (string,string)[]{(TastingContract.MaterialBindingKey,"binding-old")}),
            effects:new[]{(B72TestSupport.Sweetness,0.4m)});
        var snapshotB=B72TestSupport.Snapshot(core,catalog,record,stack:5,displayName:"New Parsnip",
            itemView:B72TestSupport.ItemView(name:"New Parsnip",quality:2,
                modData:new (string,string)[]{(TastingContract.MaterialBindingKey,"binding-new")}),
            effects:new[]{(B72TestSupport.Sweetness,0.8m)});
        Assert.True(tracker.BeginAttempt(snapshotA,0));
        Assert.True(tracker.BeginAttempt(snapshotB,0));
        Assert.Equal("New Parsnip",tracker.Snapshot!.ItemDisplayName);
        Assert.False(tracker.ConfirmConsumption(B72TestSupport.Evidence(snapshotA),
            snapshotA.StableItemFingerprint,0));
        Assert.Equal(TastingPendingPhase.None,tracker.Phase);

        Assert.True(tracker.BeginAttempt(snapshotB,10));
        Assert.True(tracker.ConfirmConsumption(B72TestSupport.Evidence(snapshotB),
            snapshotB.StableItemFingerprint,10));
        Assert.Null(tracker.Complete(snapshotA.PlayerId,snapshotA.SaveId,
            snapshotA.StableItemFingerprint,11));
        Assert.Null(tracker.Complete(snapshotB.PlayerId,snapshotB.SaveId,
            snapshotB.StableItemFingerprint,11));

        Assert.True(tracker.BeginAttempt(snapshotB,20));
        Assert.True(tracker.ConfirmConsumption(B72TestSupport.Evidence(snapshotB),
            snapshotB.StableItemFingerprint,20));
        Assert.Same(snapshotB,tracker.Complete(snapshotB.PlayerId,snapshotB.SaveId,
            snapshotB.StableItemFingerprint,21));
        Assert.Null(tracker.Complete(snapshotB.PlayerId,snapshotB.SaveId,
            snapshotB.StableItemFingerprint,22));

        Assert.True(tracker.BeginAttempt(snapshotB,30));
        Assert.True(tracker.ConfirmConsumption(B72TestSupport.Evidence(snapshotB),
            snapshotB.StableItemFingerprint,30));
        tracker.OnTick(snapshotB.PlayerId,"another-save",true,snapshotB.StableItemFingerprint,31);
        Assert.Equal(TastingPendingPhase.None,tracker.Phase);
        Assert.True(tracker.BeginAttempt(snapshotB,40));
        Assert.True(tracker.ConfirmConsumption(B72TestSupport.Evidence(snapshotB),
            snapshotB.StableItemFingerprint,40));
        Assert.Null(tracker.Complete(snapshotB.PlayerId,snapshotB.SaveId,
            snapshotB.StableItemFingerprint,40+TastingPendingTracker.MaximumPendingTicks+1));
        Assert.Equal(TastingPendingPhase.None,tracker.Phase);

        Assert.True(tracker.BeginAttempt(snapshotA,50));
        Assert.False(tracker.BeginAttempt(null,51));
        Assert.Equal(TastingPendingPhase.None,tracker.Phase);
    }

    [Fact]
    public void TastingFailuresAreIsolatedFromNormalEatingAndConsumptionHookBoundary()
    {
        var (core,catalog,record)=Setup();
        Assert.False(TastingLedger.TryRecord(null,false,"1001",1,16384,Identity(),MakeKnowledge())
            .Status==TastingOutcomeStatus.RecordedFirstTime);
        Assert.Equal(TastingOutcomeStatus.UntrustedInput,
            TastingLedger.TryRecord(new TastingSaveState(),true,"1001",1,16384,null,MakeKnowledge()).Status);
        var tracker=new TastingPendingTracker();
        Assert.False(tracker.BeginAttempt(null,0));
        Assert.False(tracker.ConfirmConsumption(null,null,0));
        Assert.Null(tracker.Complete(null,null,null,0));
        Assert.Equal(TastingOutcomeStatus.UntrustedInput,
            TastingSensoryProjector.Project(B72TestSupport.OfficialRuleSet(),EvaluationPhenotypeInput.Unavailable(),
                EvaluationSubject.RawMaterial(BaseOfficialContent.ParsnipSpeciesId,"(O)24",null),
                new EvaluationContext(BaseEvaluationContent.FreshEatingUseId,EvaluationAuthority.HostAuthoritative,
                    2,"save-a",false),
                TastingEffectRanges.FromCatalog(catalog),
                new EvaluationService(()=>B72TestSupport.OfficialRuleSet())).Status);

        string baseDir=B2TestSupport.BaseDirectory();
        string hook=File.ReadAllText(Path.Combine(baseDir,"SmapiTastingHook.cs"));
        Assert.Contains("Priority.First",hook,StringComparison.Ordinal);
        Assert.Contains("return __exception;",hook,StringComparison.Ordinal);
        Assert.Contains("OnEatingCallAborted",hook,StringComparison.Ordinal);
        Assert.Contains("OnEatingCompleted",hook,StringComparison.Ordinal);
        foreach(var forbidden in new[]
                {
                    "eatObject","reduceActiveItemByOne","applyBuff","stamina","health","Items[","modData[",
                    "WriteSaveData","SubmitOperation","SubmitGeneBankOperation","Payload("
                })
            Assert.DoesNotContain(forbidden,hook,StringComparison.Ordinal);

        string runtime=File.ReadAllText(Path.Combine(baseDir,"TastingRuntime.cs"));
        foreach(var forbidden in new[]
                {
                    "eatObject","reduceActiveItemByOne","applyBuff",".stamina",".health",
                    "SubmitOperation","SubmitGeneBankOperation","RecordContribution","AddCustomSkillExperience",
                    "ProgressionEngine","SpaceCore","Automate"
                })
            Assert.DoesNotContain(forbidden,runtime,StringComparison.Ordinal);
        Assert.DoesNotMatch(new Regex(@"player\.Items\[[^\]]+\]\s*="),runtime);
        Assert.DoesNotMatch(new Regex(@"modData\[[^\]]+\]\s*="),runtime);
        Assert.Contains("catch(Exception ex)",runtime,StringComparison.Ordinal);
        Assert.Contains("ShowTastingFeedback",runtime,StringComparison.Ordinal);
        Assert.Contains("TryRecord",runtime,StringComparison.Ordinal);
        Assert.Contains("Game1.addHUDMessage",runtime,StringComparison.Ordinal);

        string hostHook=File.ReadAllText(Path.Combine(B2TestSupport.RepoRoot(),
            "StardewGenetics.Host","SmapiConsumptionHook.cs"));
        Assert.Contains("EatPrefix",hostHook,StringComparison.Ordinal);
        Assert.Contains("consume?.Invoke(__instance,index,item,1,\"food\")",hostHook,StringComparison.Ordinal);
        Assert.Contains("__instance.eatObject(food)",hostHook,StringComparison.Ordinal);
        Assert.DoesNotContain("Tasting",hostHook,StringComparison.Ordinal);
    }

    private static TastingStackIdentity Identity()=>new(1,new string('A',64));

    private static TastingKnowledge MakeKnowledge()
    {
        var observations=new[]{new SensoryObservation("Example.effect.sweet",SensoryBand.Moderate)};
        string id=TastingKnowledgeFingerprint.Compute(observations,TastingConclusion.Ordinary);
        return new TastingKnowledge(id,Array.AsReadOnly(observations),TastingConclusion.Ordinary);
    }
}
