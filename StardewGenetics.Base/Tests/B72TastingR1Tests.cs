using System.Collections.ObjectModel;
using System.Text.Json;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Materials;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

public sealed class B72TastingR1Tests
{
    private static (StardewGenetics.Core.Runtime.GeneticsCore Core,
        StardewGenetics.Core.Api.GeneticsCatalog Catalog,
        GeneticRecord Record) Setup()
    {
        var (core,catalog)=B72TestSupport.LoadOfficial();
        var record=B72TestSupport.WithMaterialId(B72TestSupport.SpeciesRecord(core),"material-a");
        return (core,catalog,record);
    }

    [Fact]
    public void StackCompatibilityProbeRejectsMissingHostPatchForeignOwnersAndInvalidCloneProbe()
    {
        var validPatch=new TastingStackPatchInfo(true,Array.Empty<string>());
        var validClone=new TastingStackCloneProbe(true,true,true,true);
        Assert.True(TastingStackCompatibilityProbe.CanConfirmStaticContract(validPatch,validClone,out var reason));
        Assert.Null(reason);
        Assert.True(TastingStackCompatibilityProbe.IsAllowedPatchOwner(TastingStackCompatibilityProbe.HostModId));
        Assert.False(TastingStackCompatibilityProbe.IsAllowedPatchOwner("ThirdParty.Mod"));
        Assert.False(TastingStackCompatibilityProbe.IsAllowedPatchOwner(null));

        Assert.False(TastingStackCompatibilityProbe.CanConfirmStaticContract(null,validClone,out reason));
        Assert.Equal("stack.host_patch_missing",reason);
        Assert.False(TastingStackCompatibilityProbe.CanConfirmStaticContract(
            new TastingStackPatchInfo(false,Array.Empty<string>()),validClone,out reason));
        Assert.Equal("stack.host_patch_missing",reason);
        Assert.False(TastingStackCompatibilityProbe.CanConfirmStaticContract(
            new TastingStackPatchInfo(true,new[]{"ThirdParty.Mod"}),validClone,out reason));
        Assert.Equal("stack.foreign_canstack_patch",reason);
        Assert.False(TastingStackCompatibilityProbe.CanConfirmStaticContract(
            new TastingStackPatchInfo(true,new String[] {null!}),validClone,out reason));
        Assert.Equal("stack.foreign_canstack_patch",reason);
        Assert.False(TastingStackCompatibilityProbe.CanConfirmStaticContract(
            new TastingStackPatchInfo(true,null!),validClone,out reason));
        Assert.Equal("stack.patch_owners_untrusted",reason);

        var invalidClones=new[]
        {
            new TastingStackCloneProbe(false,true,true,true),
            new TastingStackCloneProbe(true,false,true,true),
            new TastingStackCloneProbe(true,true,false,true),
            new TastingStackCloneProbe(true,true,true,false)
        };
        var expectedReasons=new[]
        {
            "stack.clone_probe_untrusted","stack.clone_probe_untrusted",
            "stack.same_item_probe_failed","stack.quality_probe_failed"
        };
        for(int index=0;index<invalidClones.Length;index++)
        {
            Assert.False(TastingStackCompatibilityProbe.CanConfirmStaticContract(
                validPatch,invalidClones[index],out reason));
            Assert.Equal(expectedReasons[index],reason);
        }
        Assert.False(TastingStackCompatibilityProbe.CanConfirmStaticContract(validPatch,null,out reason));
        Assert.Equal("stack.clone_probe_untrusted",reason);
    }

    [Fact]
    public void GeneticFingerprintMatchesCoreMergeForGametePermissionOrderingAndAnnotationEdges()
    {
        var (core,catalog,record)=Setup();
        var schema=B72TestSupport.SchemaFor(catalog,record);
        var chromosomes=schema.Chromosomes.ToDictionary(chromosome=>chromosome.Number,_=>1);
        var genes=schema.Loci.ToDictionary(locus=>locus.Id,
            locus=>(IReadOnlyList<string>)new[]{locus.Alleles[0].Id},StringComparer.Ordinal);
        GeneticRecord Gamete(string id,string[] permissions,
            params (string Type,string Origin)[] abnormalities)
        {
            var material=record.Material with {
                Kind=GeneticMaterialKind.Gamete,
                Ploidy=1,
                Chromosomes=new ReadOnlyDictionary<int,int>(chromosomes),
                Genes=new ReadOnlyDictionary<string,IReadOnlyList<string>>(genes),
                CopyIndices=new ReadOnlyDictionary<string,IReadOnlyList<int>>(
                    new Dictionary<string,IReadOnlyList<int>>())
            };
            return record with {
                MaterialId=id,
                Material=material,
                Annotations=new GeneticAnnotations {
                    Permissions=Array.AsReadOnly(permissions),
                    Abnormalities=Array.AsReadOnly(abnormalities.Select(item=>
                        new GeneticAbnormality(item.Type,"type",item.Origin)).ToArray())
                }
            };
        }
        var first=Gamete("gamete-a",new[]{"z","a"},("r1","o1"),("r2","o2"));
        var second=Gamete("gamete-b",new[]{"a","z"},("r1","o1"),("r2","o2"));
        var swappedAbnormalities=Gamete("gamete-c",new[]{"a","z"},("r2","o2"),("r1","o1"));
        Assert.Empty(core.Query.Validate(first));
        Assert.Empty(core.Query.Validate(second));
        Assert.True(core.Merge.Prepare(first,second,MergePolicy.SameGenotype,"mixed").Allowed);
        Assert.False(core.Merge.Prepare(first,swappedAbnormalities,MergePolicy.SameGenotype,"mixed").Allowed);
        Assert.True(TastingStackFingerprint.TryCreateGeneticFingerprint(first,schema,true,
            out var firstFingerprint,out var error),error);
        Assert.True(TastingStackFingerprint.TryCreateGeneticFingerprint(second,schema,true,
            out var secondFingerprint,out error),error);
        Assert.True(TastingStackFingerprint.TryCreateGeneticFingerprint(swappedAbnormalities,schema,true,
            out var swappedFingerprint,out error),error);
        Assert.Equal(firstFingerprint,secondFingerprint);
        Assert.NotEqual(firstFingerprint,swappedFingerprint);

        var modifications=first with {
            Annotations=first.Annotations with {
                Modifications=new[]{
                    new GeneticModification("op-1"),new GeneticModification("op-2")
                }
            }
        };
        var swappedModifications=modifications with {
            Annotations=modifications.Annotations with {
                Modifications=modifications.Annotations.Modifications.Reverse().ToArray()
            }
        };
        Assert.Empty(core.Query.Validate(modifications));
        Assert.Empty(core.Query.Validate(swappedModifications));
        Assert.True(TastingStackFingerprint.TryCreateGeneticFingerprint(modifications,schema,true,
            out var modificationFingerprint,out _));
        Assert.True(TastingStackFingerprint.TryCreateGeneticFingerprint(swappedModifications,schema,true,
            out var swappedModificationFingerprint,out _));
        Assert.NotEqual(modificationFingerprint,swappedModificationFingerprint);
        Assert.False(core.Merge.Prepare(modifications,swappedModifications,
            MergePolicy.SameGenotype,"mixed").Allowed);
        Assert.Equal(5,chromosomes.Count);
        Assert.NotEmpty(genes);
        Assert.NotEmpty(schema.Loci);
    }

    [Fact]
    public void ConfirmConsumptionRequiresMatchingAttemptSnapshotAndPayloadFingerprint()
    {
        var (core,catalog,record)=Setup();
        var snapshotA=B72TestSupport.Snapshot(core,catalog,record,stack:3,displayName:"A",
            itemView:B72TestSupport.ItemView(name:"A",quality:1,
                modData:new (string,string)[]{(TastingContract.MaterialBindingKey,"bind-a")}),
            effects:new[]{(B72TestSupport.Sweetness,0.4m)});
        var snapshotB=B72TestSupport.Snapshot(core,catalog,record,stack:3,displayName:"B",
            itemView:B72TestSupport.ItemView(name:"B",quality:2,
                modData:new (string,string)[]{(TastingContract.MaterialBindingKey,"bind-b")}),
            effects:new[]{(B72TestSupport.Sweetness,0.8m)});
        Assert.NotEqual(snapshotA.StableItemFingerprint,snapshotB.StableItemFingerprint);
        var tracker=new TastingPendingTracker();
        Assert.True(tracker.BeginAttempt(snapshotB,0));
        Assert.False(tracker.ConfirmConsumption(B72TestSupport.Evidence(snapshotB),
            snapshotB.StableItemFingerprint,0,snapshotA));
        Assert.Equal(TastingPendingPhase.None,tracker.Phase);

        Assert.True(tracker.BeginAttempt(snapshotB,0));
        Assert.False(tracker.ConfirmConsumption(B72TestSupport.Evidence(snapshotB),
            snapshotA.StableItemFingerprint,0,snapshotB));
        Assert.Equal(TastingPendingPhase.None,tracker.Phase);

        Assert.True(tracker.BeginAttempt(snapshotB,0));
        Assert.False(tracker.ConfirmConsumption(B72TestSupport.Evidence(snapshotB),
            "not-a-sha",0,snapshotB));
        Assert.Equal(TastingPendingPhase.None,tracker.Phase);

        Assert.True(tracker.BeginAttempt(snapshotB,0));
        Assert.False(tracker.ConfirmConsumption(B72TestSupport.Evidence(snapshotB),
            snapshotB.StableItemFingerprint,TastingPendingTracker.MaximumPendingTicks+1,snapshotB));
        Assert.Equal(TastingPendingPhase.None,tracker.Phase);

        Assert.True(tracker.BeginAttempt(snapshotB,0));
        Assert.True(tracker.ConfirmConsumption(B72TestSupport.Evidence(snapshotB),
            snapshotB.StableItemFingerprint,TastingPendingTracker.MaximumPendingTicks,snapshotB));
        Assert.Same(snapshotB,tracker.Complete(snapshotB.PlayerId,snapshotB.SaveId,
            snapshotB.StableItemFingerprint,TastingPendingTracker.MaximumPendingTicks*2));
        Assert.Null(tracker.Complete(snapshotB.PlayerId,snapshotB.SaveId,
            snapshotB.StableItemFingerprint,TastingPendingTracker.MaximumPendingTicks*2));
    }

    [Fact]
    public void ObservedFarmerAuthorityOnlyAcceptsCurrentHostLocalPlayer()
    {
        Assert.True(TastingEatingAuthority.IsObservedFarmer(true,true,true,true));
        Assert.False(TastingEatingAuthority.IsObservedFarmer(false,true,true,true));
        Assert.False(TastingEatingAuthority.IsObservedFarmer(true,false,true,true));
        Assert.False(TastingEatingAuthority.IsObservedFarmer(true,true,false,true));
        Assert.False(TastingEatingAuthority.IsObservedFarmer(true,true,true,false));

        string hostHook=File.ReadAllText(Path.Combine(B2TestSupport.RepoRoot(),
            "StardewGenetics.Host","SmapiConsumptionHook.cs"));
        Assert.Contains("if(!__instance.isEating)block?.Invoke();",hostHook,StringComparison.Ordinal);
        Assert.Contains("__instance.eatObject(food);",hostHook,StringComparison.Ordinal);
        string runtime=File.ReadAllText(Path.Combine(B2TestSupport.BaseDirectory(),"TastingRuntime.cs"));
        Assert.Contains("bool vanillaAccepted=player.isEating&&payload!=null;",runtime,StringComparison.Ordinal);
        Assert.Contains("pending.ConfirmConsumption(evidence,payloadFingerprint,tickCounter,state.Snapshot)",
            runtime,StringComparison.Ordinal);
    }

    [Fact]
    public void CanonicalEncodingGoldenShapeAndLengthFormulaMatchActualJson()
    {
        var observations=new[]
        {
            new SensoryObservation("Example.effect.鲜味",SensoryBand.Strong),
            new SensoryObservation("Example.effect.sweet",SensoryBand.Subtle)
        };
        var sorted=observations.OrderBy(item=>item.EffectId,StringComparer.Ordinal).ToArray();
        var knowledge=new TastingKnowledge(
            TastingKnowledgeFingerprint.Compute(sorted,TastingConclusion.Good),
            Array.AsReadOnly(observations),TastingConclusion.Good);
        var state=new TastingSaveState();
        state.SharedKnowledge.Add(knowledge);
        var playerZ=new PlayerTastingState("200",new[]{
            new TastingRecord(1,((ulong)2).ToString("X64"),2,knowledge.KnowledgeId)
        });
        var playerA=new PlayerTastingState("-1",new[]{
            new TastingRecord(1,((ulong)1).ToString("X64"),1,knowledge.KnowledgeId),
            new TastingRecord(1,((ulong)3).ToString("X64"),3,knowledge.KnowledgeId)
        });
        state.Players.Add(playerZ);
        state.Players.Add(playerA);
        Assert.Equal(TastingEncodeStatus.Ok,TastingSaveStateCodec.TryEncode(state,out var encoded));
        Assert.NotNull(encoded);
        Assert.Equal(encoded,TastingSaveStateCodec.Encode(state));
        Assert.True(TastingStateIndex.Ensure(state,out var index,out _)==TastingEncodeStatus.Ok);
        Assert.NotNull(index);
        Assert.Equal(encoded!.Length,index!.TotalJsonLength);

        using var document=JsonDocument.Parse(encoded);
        var root=document.RootElement;
        Assert.Equal("Version",root.EnumerateObject().First().Name);
        Assert.Equal(1,root.GetProperty("Version").GetInt32());
        var shared=root.GetProperty("SharedKnowledge");
        Assert.Equal(1,shared.GetArrayLength());
        var sharedSerialized=JsonSerializer.Serialize(shared);
        Assert.Equal(index.SharedArrayJsonLength,sharedSerialized.Length);
        var sensitive=shared[0].GetProperty("Sensory");
        Assert.Equal("Example.effect.sweet",sensitive[0].GetProperty("EffectId").GetString());
        Assert.Equal("Example.effect.鲜味",sensitive[1].GetProperty("EffectId").GetString());
        var players=root.GetProperty("Players");
        Assert.Equal(2,players.GetArrayLength());
        Assert.Equal("-1",players[0].GetProperty("PlayerId").GetString());
        Assert.Equal("200",players[1].GetProperty("PlayerId").GetString());
        Assert.Equal(2,players[0].GetProperty("Records").GetArrayLength());
        Assert.Equal(((ulong)1).ToString("X64"),
            players[0].GetProperty("Records")[0].GetProperty("StackFingerprint").GetString());
        Assert.Equal(((ulong)3).ToString("X64"),
            players[0].GetProperty("Records")[1].GetProperty("StackFingerprint").GetString());
        Assert.Equal(index.PlayersArrayJsonLength,JsonSerializer.Serialize(players).Length);
        Assert.Equal(index.PlayerById["-1"].SerializedPlayerJsonLength,
            JsonSerializer.Serialize(players[0]).Length);
        Assert.Equal(index.PlayerById["200"].SerializedPlayerJsonLength,
            JsonSerializer.Serialize(players[1]).Length);

        var reversed=new TastingSaveState();
        reversed.SharedKnowledge.Add(knowledge);
        reversed.Players.Add(playerA);
        reversed.Players.Add(playerZ);
        Assert.Equal(encoded,TastingSaveStateCodec.Encode(reversed));
        Assert.True(TastingSaveStateCodec.TryDecode(encoded,out var decoded));
        Assert.Equal(encoded,TastingSaveStateCodec.Encode(decoded!));
    }

    [Fact]
    public void ConsecutiveMixedAndDifferentMaterialMealsStayIsolated()
    {
        var (core,catalog,record)=Setup();
        var controller=B72TestSupport.LoadedHostController(out _);
        var tracker=new TastingPendingTracker();
        var viewA=B72TestSupport.ItemView(name:"Parsnip",
            modData:new (string,string)[]{(TastingContract.MaterialBindingKey,"binding-a")});
        var firstMeal=B72TestSupport.Snapshot(core,catalog,record,stack:3,itemView:viewA,
            effects:new[]{(B72TestSupport.Sweetness,0.8m)});
        var secondMeal=B72TestSupport.Snapshot(core,catalog,record,stack:2,itemView:viewA,
            effects:new[]{(B72TestSupport.Sweetness,0.8m)});
        Assert.Equal(firstMeal.StackIdentity.Fingerprint,secondMeal.StackIdentity.Fingerprint);

        Assert.Null(tracker.Complete(firstMeal.PlayerId,firstMeal.SaveId,
            firstMeal.StableItemFingerprint,0));
        Assert.True(tracker.BeginAttempt(firstMeal,0));
        Assert.True(tracker.ConfirmConsumption(B72TestSupport.Evidence(firstMeal),
            firstMeal.StableItemFingerprint,0,firstMeal));
        tracker.OnTick(firstMeal.PlayerId,firstMeal.SaveId,true,firstMeal.StableItemFingerprint,5);
        Assert.Equal(TastingPendingPhase.AwaitingCompletion,tracker.Phase);
        Assert.Same(firstMeal,tracker.Complete(firstMeal.PlayerId,firstMeal.SaveId,
            firstMeal.StableItemFingerprint,10));
        var firstKnowledge=B72TestSupport.Knowledge((B72TestSupport.Sweetness,0.8m));
        Assert.Equal(TastingOutcomeStatus.RecordedFirstTime,controller.TryRecord(
            firstMeal.PlayerId,firstMeal.Day,16384,firstMeal.StackIdentity,firstKnowledge).Status);

        Assert.True(tracker.BeginAttempt(secondMeal,11));
        Assert.True(tracker.ConfirmConsumption(B72TestSupport.Evidence(secondMeal),
            secondMeal.StableItemFingerprint,11,secondMeal));
        Assert.Same(secondMeal,tracker.Complete(secondMeal.PlayerId,secondMeal.SaveId,
            secondMeal.StableItemFingerprint,20));
        Assert.Equal(TastingOutcomeStatus.Duplicate,controller.TryRecord(
            secondMeal.PlayerId,secondMeal.Day,16384,secondMeal.StackIdentity,firstKnowledge).Status);
        Assert.Single(controller.State!.Players.Single().Records);
        Assert.Single(controller.State.SharedKnowledge);

        // 普通非遗传食物没有快照，也不会清除已完成历史或生成记录。
        Assert.Null(tracker.Complete(secondMeal.PlayerId,secondMeal.SaveId,
            secondMeal.StableItemFingerprint,25));
        Assert.Equal(TastingPendingPhase.None,tracker.Phase);
        Assert.Single(controller.State.Players.Single().Records);

        var recordB=record with {MaterialId="material-b"};
        var viewB=B72TestSupport.ItemView(quality:1,name:"Parsnip",
            modData:new (string,string)[]{(TastingContract.MaterialBindingKey,"binding-b")});
        var thirdMeal=B72TestSupport.Snapshot(core,catalog,recordB,stack:1,itemView:viewB,
            effects:new[]{(B72TestSupport.Acidity,1.0m)});
        Assert.NotEqual(firstMeal.StackIdentity.Fingerprint,thirdMeal.StackIdentity.Fingerprint);
        Assert.True(tracker.BeginAttempt(thirdMeal,30));
        Assert.True(tracker.ConfirmConsumption(B72TestSupport.Evidence(thirdMeal),
            thirdMeal.StableItemFingerprint,30,thirdMeal));
        Assert.Same(thirdMeal,tracker.Complete(thirdMeal.PlayerId,thirdMeal.SaveId,
            thirdMeal.StableItemFingerprint,40));
        var thirdKnowledge=B72TestSupport.Knowledge((B72TestSupport.Acidity,1.0m));
        var third=controller.TryRecord(thirdMeal.PlayerId,thirdMeal.Day,16384,
            thirdMeal.StackIdentity,thirdKnowledge);
        Assert.Equal(TastingOutcomeStatus.RecordedFirstTime,third.Status);
        Assert.True(third.AddedSharedKnowledge);
        Assert.Equal(2,controller.State.Players.Single().Records.Count);
        Assert.Equal(2,controller.State.SharedKnowledge.Count);
        string encoded=TastingSaveStateCodec.Encode(controller.State);
        Assert.True(TastingSaveStateCodec.TryDecode(encoded,out var decoded));
        Assert.Equal(2,decoded!.Players.Single().Records.Count);
        Assert.Equal(2,decoded.SharedKnowledge.Count);
        Assert.Equal(encoded,TastingSaveStateCodec.Encode(decoded));
    }

    [Fact]
    public void NonTargetCompletionEventsDoNotCancelHostPendingSnapshot()
    {
        string runtime=File.ReadAllText(Path.Combine(B2TestSupport.BaseDirectory(),"TastingRuntime.cs"));
        int completedStart=runtime.IndexOf("internal void OnEatingCompleted",StringComparison.Ordinal);
        int completedEnd=runtime.IndexOf("private bool HostStatusReady",StringComparison.Ordinal);
        Assert.True(completedStart>=0&&completedEnd>completedStart);
        string completed=runtime[completedStart..completedEnd];
        int observed=completed.IndexOf("TastingEatingAuthority.IsObservedFarmer",StringComparison.Ordinal);
        Assert.True(observed>=0);
        int completionReturn=completed.IndexOf("return;",observed,StringComparison.Ordinal);
        Assert.True(completionReturn>observed);
        string guard=completed[observed..completionReturn];
        Assert.DoesNotContain("pending.Cancel",guard,StringComparison.Ordinal);
        Assert.DoesNotContain("pending.Complete",guard,StringComparison.Ordinal);

        const string callStart="internal void OnEatingCallReturned";
        const string callEnd="internal void OnEatingCallAborted";
        int returnedStart=runtime.IndexOf(callStart,StringComparison.Ordinal);
        int returnedEnd=runtime.IndexOf(callEnd,StringComparison.Ordinal);
        Assert.True(returnedStart>=0&&returnedEnd>returnedStart);
        string returned=runtime[returnedStart..returnedEnd];
        int returnedObserved=returned.IndexOf("TastingEatingAuthority.IsObservedFarmer",StringComparison.Ordinal);
        Assert.True(returnedObserved>=0);
        int returnedCancel=returned.IndexOf("pending.Cancel()",returnedObserved,StringComparison.Ordinal);
        Assert.True(returnedCancel>returnedObserved);
        int returnedCompleted=returned.IndexOf("state.Completed=true",returnedCancel,StringComparison.Ordinal);
        Assert.True(returnedCompleted>returnedCancel);
        int returnedGuardEnd=returned.IndexOf("return;",returnedCompleted,StringComparison.Ordinal);
        Assert.True(returnedGuardEnd>returnedCompleted);
        Assert.True(returnedGuardEnd-returnedObserved<512);
    }

    [Fact]
    public void LoweringConfiguredPlayerCapacityPreservesExistingHistory()
    {
        var controller=B72TestSupport.LoadedHostController(out _);
        var knowledge=B72TestSupport.Knowledge();
        for(int index=1;index<=20;index++)
        {
            var result=controller.TryRecord("1001",index,100,
                new TastingStackIdentity(1,((ulong)index).ToString("X64")),knowledge);
            Assert.Equal(TastingOutcomeStatus.RecordedFirstTime,result.Status);
        }
        string before=TastingSaveStateCodec.Encode(controller.State!);
        Assert.Equal(TastingOutcomeStatus.Duplicate,controller.TryRecord("1001",99,5,
            new TastingStackIdentity(1,((ulong)1).ToString("X64")),knowledge).Status);
        Assert.Equal(TastingOutcomeStatus.CapacityExceeded,controller.TryRecord("1001",99,5,
            new TastingStackIdentity(1,((ulong)21).ToString("X64")),knowledge).Status);
        Assert.Equal(20,controller.State!.Players.Single().Records.Count);
        Assert.Single(controller.State.SharedKnowledge);
        Assert.Equal(before,TastingSaveStateCodec.Encode(controller.State));
        Assert.True(TastingSaveStateCodec.TryDecode(before,out var decoded));
        Assert.Equal(20,decoded!.Players.Single().Records.Count);
        Assert.Single(decoded.SharedKnowledge);
    }
}
