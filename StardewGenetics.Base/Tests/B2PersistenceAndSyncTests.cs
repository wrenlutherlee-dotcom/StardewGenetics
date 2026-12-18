using StardewGenetics.Core.Api;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Runtime;

namespace StardewGenetics.Base.Tests;

public sealed class B2PersistenceAndSyncTests
{
    private static CodexSaveState DiscoveredState(out GeneticsCatalog catalog,out GeneticsCore core,
        out TrackedMaterial material)
    {
        (core,catalog)=B2TestSupport.LoadOfficial();
        material=B2TestSupport.TrackMaterial(core,core.InitialMaterials.Create(B2TestSupport.SpeciesId("parsnip")),
            "parsnip-1",2);
        var state=new CodexSaveState();
        Assert.Equal(DiscoveryOutcome.Changed,CodexDiscovery.Observe(state,material,ObserveMode.Observe,
            ResearchDifficulty.Normal,catalog,core.Query));
        return state;
    }

    [Fact]
    public void CodecRoundTripsDeterministicallyAndRejectsInvalidOrUnsupportedData()
    {
        var state=DiscoveredState(out _,out _,out _);
        state.Difficulty=ResearchDifficulty.Hard;
        var first=CodexSaveStateCodec.Encode(state);
        var second=CodexSaveStateCodec.Encode(state);
        Assert.Equal(first,second);
        Assert.True(CodexSaveStateCodec.TryDecode(first,out var decoded));
        Assert.NotNull(decoded);
        Assert.Equal(first,CodexSaveStateCodec.Encode(decoded!));
        Assert.Equal(ResearchDifficulty.Hard,decoded!.Difficulty);
        Assert.Equal(state.Species.Count,decoded.Species.Count);
        Assert.Equal(state.Traits.Count,decoded.Traits.Count);

        Assert.False(CodexSaveStateCodec.TryDecode(null,out _));
        Assert.False(CodexSaveStateCodec.TryDecode(string.Empty,out _));
        Assert.False(CodexSaveStateCodec.TryDecode("{",out _));
        Assert.False(CodexSaveStateCodec.TryDecode("{}",out _));
        Assert.False(CodexSaveStateCodec.TryDecode(first.Replace("\"Version\":2","\"Version\":3",StringComparison.Ordinal),out _));
        Assert.False(CodexSaveStateCodec.TryDecode(first.Replace("\"Version\":2","\"Version\":1",StringComparison.Ordinal),out _));
        Assert.False(CodexSaveStateCodec.TryDecode(first.Replace("\"Difficulty\":\"Hard\"","\"Difficulty\":\"UnknownLevel\"",StringComparison.Ordinal),out _));
        Assert.False(CodexSaveStateCodec.TryDecodeLegacyV1("{\"Version\":1,\"Difficulty\":\"Normal\",\"Species\":[{\"SpeciesId\":\"x\",\"SchemaId\":\"s\",\"SchemaVersion\":1,\"Level\":\"Observed\",\"ObservedPloidies\":[2]},{\"SpeciesId\":\"x\",\"SchemaId\":\"s\",\"SchemaVersion\":1,\"Level\":\"Observed\",\"ObservedPloidies\":[2]}],\"Traits\":[],\"Alleles\":[],\"Genotypes\":[],\"Detections\":[]}",out _));

        var duplicate=new CodexSaveState();
        duplicate.Species.Add(new SpeciesKnowledgeEntry
        {
            SpeciesId="x",SchemaId="s",SchemaVersion=1,Level=KnowledgeLevel.Observed,ObservedPloidies=new List<int>{2}
        });
        duplicate.Species.Add(new SpeciesKnowledgeEntry
        {
            SpeciesId="x",SchemaId="s",SchemaVersion=1,Level=KnowledgeLevel.Observed,ObservedPloidies=new List<int>{2}
        });
        Assert.Throws<InvalidOperationException>(()=>CodexSaveStateCodec.Encode(duplicate));
    }

    [Fact]
    public void HostSessionKeepsAuthorityAndDifficultySwitchPreservesKnowledge()
    {
        var state=DiscoveredState(out var catalog,out var core,out var material);
        var speciesBefore=state.Species.Count;
        var traitsBefore=state.Traits.Select(trait=>trait.EffectId).OrderBy(id=>id,StringComparer.Ordinal).ToArray();
        var session=new CodexSession();
        session.LoadHost(state,true,"session-host");

        Assert.True(session.IsHostAuthoritative);
        Assert.True(session.CanWriteSharedState);
        Assert.Equal(CodexMutationResult.NoChange,session.ObserveMaterial(material,ObserveMode.Observe,catalog,core.Query));
        var revision=session.Revision;
        Assert.Equal(CodexMutationResult.Applied,session.SetDifficulty(ResearchDifficulty.Hardcore));
        Assert.Equal(revision+1,session.Revision);
        Assert.Equal(ResearchDifficulty.Hardcore,state.Difficulty);
        Assert.Equal(speciesBefore,state.Species.Count);
        Assert.Equal(traitsBefore,state.Traits.Select(trait=>trait.EffectId)
            .OrderBy(id=>id,StringComparer.Ordinal).ToArray());
        Assert.Equal(new[]{2},state.Species[0].ObservedPloidies);
        Assert.Equal(CodexMutationResult.NoChange,session.SetDifficulty(ResearchDifficulty.Hardcore));
        Assert.Equal(CodexMutationResult.Invalid,session.SetDifficulty((ResearchDifficulty)99));
        Assert.Equal(ResearchDifficulty.Hardcore,state.Difficulty);

        Assert.Equal(CodexMutationResult.Applied,session.SetDifficulty(ResearchDifficulty.Casual));
        Assert.Equal(speciesBefore,state.Species.Count);
        Assert.Equal(traitsBefore,state.Traits.Select(trait=>trait.EffectId)
            .OrderBy(id=>id,StringComparer.Ordinal).ToArray());

        var readOnly=new CodexSession();
        readOnly.LoadHost(new CodexSaveState(),false,"session-readonly");
        Assert.False(readOnly.CanWriteSharedState);
        var before=CodexSaveStateCodec.Encode(readOnly.State!);
        Assert.Equal(CodexMutationResult.DeniedUnavailable,readOnly.SetDifficulty(ResearchDifficulty.Hard));
        Assert.Equal(CodexMutationResult.DeniedUnavailable,
            readOnly.ObserveMaterial(material,ObserveMode.Observe,catalog,core.Query));
        Assert.Equal(before,CodexSaveStateCodec.Encode(readOnly.State!));
    }

    [Fact]
    public void GuestSessionIsReadOnlyAndAcceptsOnlyValidOrderedHostSnapshots()
    {
        var state=DiscoveredState(out var catalog,out var core,out var material);
        var host=new CodexSession();
        host.LoadHost(state,true,"session-a");
        var snapshot=host.CreateHostSnapshot();
        Assert.NotNull(snapshot);

        var guest=new CodexSession();
        guest.LoadGuest();
        Assert.True(guest.IsGuestReadOnly);
        Assert.False(guest.HasState);
        Assert.False(guest.CanWriteSharedState);
        Assert.Null(guest.CreateHostSnapshot());
        Assert.Equal(CodexMutationResult.DeniedGuestReadOnly,
            guest.SetDifficulty(ResearchDifficulty.Casual));
        Assert.Equal(CodexMutationResult.DeniedGuestReadOnly,
            guest.ObserveMaterial(material,ObserveMode.Observe,catalog,core.Query));
        Assert.Equal(CodexMutationResult.DeniedGuestReadOnly,
            guest.RecordDetection("parsnip-1",material,catalog,core.Query));
        Assert.Equal(CodexMutationResult.DeniedGuestReadOnly,
            guest.InheritCloneDetection("parsnip-1","clone-1",material,catalog,core.Query));

        Assert.Equal(CodexMutationResult.Applied,guest.ApplyGuestSnapshot(snapshot));
        Assert.True(guest.IsSynchronized);
        Assert.NotNull(guest.State);
        Assert.Equal("session-a",guest.SessionId);
        Assert.Equal(snapshot!.Revision,guest.Revision);
        Assert.Equal(ResearchDifficulty.Normal,guest.State!.Difficulty);
        Assert.Equal(state.Species.Count,guest.State.Species.Count);
        var guestJson=CodexSaveStateCodec.Encode(guest.State);

        Assert.Equal(CodexMutationResult.NoChange,guest.ApplyGuestSnapshot(snapshot));
        Assert.Equal(guestJson,CodexSaveStateCodec.Encode(guest.State!));
        Assert.Equal(CodexMutationResult.Invalid,guest.ApplyGuestSnapshot(snapshot with {Revision=0}));
        Assert.Equal(CodexMutationResult.Invalid,guest.ApplyGuestSnapshot(snapshot with {Version=1}));
        Assert.Equal(CodexMutationResult.Invalid,guest.ApplyGuestSnapshot(snapshot with {Version=99}));
        Assert.Equal(CodexMutationResult.Invalid,guest.ApplyGuestSnapshot(snapshot with {SessionId="session-b"}));
        Assert.Equal(CodexMutationResult.Invalid,guest.ApplyGuestSnapshot(snapshot with
        {
            Revision=snapshot.Revision+1,StateJson="{"
        }));
        Assert.Equal(guestJson,CodexSaveStateCodec.Encode(guest.State!));
        Assert.Equal(CodexMutationResult.Invalid,guest.ApplyGuestSnapshot(null));

        Assert.Equal(CodexMutationResult.Applied,host.SetDifficulty(ResearchDifficulty.Hard));
        var updated=host.CreateHostSnapshot();
        Assert.NotNull(updated);
        Assert.True(updated!.Revision>snapshot.Revision);
        Assert.Equal(CodexMutationResult.Applied,guest.ApplyGuestSnapshot(updated));
        Assert.Equal(ResearchDifficulty.Hard,guest.State!.Difficulty);
        Assert.Equal(CodexMutationResult.DeniedGuestReadOnly,guest.SetDifficulty(ResearchDifficulty.Casual));
        Assert.Equal(ResearchDifficulty.Hard,guest.State.Difficulty);
    }

    [Fact]
    public void SaveSessionsResetAndRejectSnapshotsFromOtherSessions()
    {
        var state=DiscoveredState(out _,out var core,out var material);
        var host=new CodexSession();
        host.LoadHost(state,true,"session-1");
        var first=host.CreateHostSnapshot()!;
        var guest=new CodexSession();
        guest.LoadGuest();
        Assert.Equal(CodexMutationResult.Applied,guest.ApplyGuestSnapshot(first));

        guest.LoadGuest();
        Assert.Null(guest.State);
        Assert.Null(guest.SessionId);
        Assert.Equal(0,guest.Revision);
        Assert.False(guest.IsSynchronized);
        Assert.Equal(CodexMutationResult.Invalid,guest.ApplyGuestSnapshot(first with {Version=0}));

        var newHostState=new CodexSaveState {Difficulty=ResearchDifficulty.Casual};
        host.LoadHost(newHostState,true,"session-2");
        var second=host.CreateHostSnapshot()!;
        Assert.Equal("session-2",second.SessionId);
        Assert.Equal(1,second.Revision);
        Assert.Equal(CodexMutationResult.Applied,guest.ApplyGuestSnapshot(second));
        Assert.Equal(ResearchDifficulty.Casual,guest.State!.Difficulty);
        Assert.Equal(CodexMutationResult.Invalid,guest.ApplyGuestSnapshot(first));
        Assert.Equal(CodexMutationResult.Invalid,guest.ApplyGuestSnapshot(first with {Revision=99}));
        Assert.Equal(ResearchDifficulty.Casual,guest.State.Difficulty);

        guest.Close();
        Assert.Equal(CodexSessionRole.None,guest.Role);
        Assert.Null(guest.State);
        Assert.False(guest.HasState);
        Assert.False(guest.IsSynchronized);
        Assert.Equal(CodexMutationResult.DeniedUnavailable,guest.ApplyGuestSnapshot(second));
        Assert.NotNull(material);
        Assert.NotNull(core);
    }
}
