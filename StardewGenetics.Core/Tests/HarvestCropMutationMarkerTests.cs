using StardewGenetics.Host;

namespace StardewGenetics.Tests;

public sealed class HarvestCropMutationMarkerTests
{
    private static HarvestCropStateSnapshot Before()
        =>HarvestCropMutationMarkerCodec.Capture(false,0,3,new Dictionary<string,string>
        {
            ["Other.Mod/metadata"]="preserve",
            ["StardewGenetics.Core/Genome"]="{\"Version\":2}"
        });

    private static HarvestCropMutationMarker Marker(string phase="prepared")
        =>new(1,"save-1","harvest-tx-1","plant-1",4,Before(),true,7,3,phase);

    [Fact]
    public void MarkerRoundTripsAndBindsExactSavePlantCycleAndTransaction()
    {
        var encoded=HarvestCropMutationMarkerCodec.Encode(Marker());
        Assert.True(HarvestCropMutationMarkerCodec.TryDecode(
            encoded,"save-1","harvest-tx-1","plant-1",4,out var decoded));
        Assert.NotNull(decoded);
        Assert.Equal("prepared",decoded!.Phase);
        Assert.True(HarvestCropMutationMarkerCodec.MatchesBefore(decoded,Before()));

        Assert.False(HarvestCropMutationMarkerCodec.TryDecode(
            encoded,"other-save","harvest-tx-1","plant-1",4,out _));
        Assert.False(HarvestCropMutationMarkerCodec.TryDecode(
            encoded,"save-1","other-transaction","plant-1",4,out _));
        Assert.False(HarvestCropMutationMarkerCodec.TryDecode(
            encoded,"save-1","harvest-tx-1","other-plant",4,out _));
        Assert.False(HarvestCropMutationMarkerCodec.TryDecode(
            encoded,"save-1","harvest-tx-1","plant-1",5,out _));
    }

    [Fact]
    public void AppliedPhaseIsExplicitAndTargetStateMustMatch()
    {
        var prepared=Marker();
        var appliedRaw=HarvestCropMutationMarkerCodec.MarkApplied(prepared);
        Assert.True(HarvestCropMutationMarkerCodec.TryDecode(
            appliedRaw,"save-1","harvest-tx-1","plant-1",4,out var applied));
        Assert.Equal("applied",applied!.Phase);
        Assert.True(HarvestCropMutationMarkerCodec.MatchesTarget(applied,true,7,3));
        Assert.False(HarvestCropMutationMarkerCodec.MatchesTarget(applied,false,7,3));
        Assert.False(HarvestCropMutationMarkerCodec.MatchesTarget(applied,true,6,3));
        Assert.False(HarvestCropMutationMarkerCodec.MatchesTarget(applied,true,7,2));
    }

    [Fact]
    public void PreparedMarkerCannotBeMistakenForAppliedCropState()
    {
        var prepared=Marker();
        Assert.False(HarvestCropMutationMarkerCodec.MatchesTarget(prepared,true,7,3));
        Assert.Throws<InvalidOperationException>(
            ()=>HarvestCropMutationMarkerCodec.MarkApplied(Marker("applied")));
    }

    [Fact]
    public void BeforeSnapshotDetectsChangedModDataAndCropFields()
    {
        var marker=Marker();
        Assert.True(HarvestCropMutationMarkerCodec.MatchesBefore(marker,Before()));

        var changedModData=HarvestCropMutationMarkerCodec.Capture(false,0,3,
            new Dictionary<string,string>
            {
                ["Other.Mod/metadata"]="changed",
                ["StardewGenetics.Core/Genome"]="{\"Version\":2}"
            });
        var changedPhase=HarvestCropMutationMarkerCodec.Capture(false,0,2,
            new Dictionary<string,string>
            {
                ["Other.Mod/metadata"]="preserve",
                ["StardewGenetics.Core/Genome"]="{\"Version\":2}"
            });
        Assert.False(HarvestCropMutationMarkerCodec.MatchesBefore(marker,changedModData));
        Assert.False(HarvestCropMutationMarkerCodec.MatchesBefore(marker,changedPhase));
    }

    [Fact]
    public void InvalidVersionDuplicateKeysAndReservedMarkerKeyAreRejected()
    {
        Assert.False(HarvestCropMutationMarkerCodec.IsValid(
            new HarvestCropStateSnapshot(2,false,0,0,Array.Empty<HarvestCropModDataEntry>())));
        Assert.False(HarvestCropMutationMarkerCodec.IsValid(
            new HarvestCropStateSnapshot(1,false,0,0,new[]
            {
                new HarvestCropModDataEntry("duplicate","one"),
                new HarvestCropModDataEntry("duplicate","two")
            })));
        Assert.False(HarvestCropMutationMarkerCodec.IsValid(
            new HarvestCropStateSnapshot(1,false,0,0,new[]
            {
                new HarvestCropModDataEntry(HarvestCropMutationMarkerCodec.Key,"recursive")
            })));
        Assert.False(HarvestCropMutationMarkerCodec.TryDecode(
            "{broken","save-1","harvest-tx-1","plant-1",4,out _));
    }

    [Fact]
    public void MarkerRejectsNegativeCycleAndUnknownPhase()
    {
        Assert.Throws<ArgumentException>(()=>HarvestCropMutationMarkerCodec.Encode(
            Marker() with {Cycle=-1}));
        Assert.Throws<ArgumentException>(()=>HarvestCropMutationMarkerCodec.Encode(
            Marker() with {Phase="unknown"}));
    }
}
