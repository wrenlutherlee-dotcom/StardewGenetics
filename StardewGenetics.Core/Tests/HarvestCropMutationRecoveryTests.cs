using StardewGenetics.Host;

namespace StardewGenetics.Tests;

public sealed class HarvestCropMutationRecoveryTests
{
    private static readonly Dictionary<string,string> OriginalModData=new()
    {
        ["Other.Mod/metadata"]="preserve",
        ["StardewGenetics.Core/Genome"]="{\"Version\":2}"
    };

    private static HarvestCropStateSnapshot Before()
        =>HarvestCropMutationMarkerCodec.Capture(false,0,3,OriginalModData);

    private static HarvestCropMutationMarker Marker(string phase="applied")
        =>new(1,"save-1","core.harvest:tx-1","plant-1",4,Before(),true,7,3,phase);

    private static Dictionary<string,string> WithMarker(string raw)
    {
        var data=new Dictionary<string,string>(OriginalModData,StringComparer.Ordinal)
        {
            [HarvestCropMutationMarkerCodec.Key]=raw
        };
        return data;
    }

    [Fact]
    public void CommittedCheckpointOnlyCleansAnAppliedExactTarget()
    {
        var marker=Marker();
        var raw=HarvestCropMutationMarkerCodec.Encode(marker);
        var actual=HarvestCropMutationMarkerCodec.Capture(true,7,3,OriginalModData);

        Assert.True(HarvestCropMutationRecovery.TryClassify(marker,"save-1",
            "core.harvest:tx-1","plant-1",4,true,actual,WithMarker(raw),raw,out var action));
        Assert.Equal(HarvestCropRecoveryAction.CompleteCommitted,action);
    }

    [Fact]
    public void UncommittedCheckpointAllowsRollbackFromBeforeOrPartiallyAppliedFields()
    {
        var marker=Marker("prepared");
        var raw=HarvestCropMutationMarkerCodec.Encode(marker);
        var modData=WithMarker(raw);
        var before=HarvestCropMutationMarkerCodec.Capture(false,0,3,OriginalModData);
        var partial=HarvestCropMutationMarkerCodec.Capture(true,0,3,OriginalModData);
        var target=HarvestCropMutationMarkerCodec.Capture(true,7,3,OriginalModData);
        var impossible=HarvestCropMutationMarkerCodec.Capture(false,7,3,OriginalModData);

        Assert.False(HarvestCropMutationRecovery.TryClassify(marker,"save-1",
            "core.harvest:tx-1","plant-1",4,false,impossible,modData,raw,out _));

        foreach(var actual in new[]{before,partial,target})
        {
            Assert.True(HarvestCropMutationRecovery.TryClassify(marker,"save-1",
                "core.harvest:tx-1","plant-1",4,false,actual,modData,raw,out var action));
            Assert.Equal(HarvestCropRecoveryAction.RollbackUncommitted,action);
        }
    }

    [Fact]
    public void CommittedCheckpointRejectsPreparedMarkerAndPartialTarget()
    {
        var prepared=Marker("prepared");
        var raw=HarvestCropMutationMarkerCodec.Encode(prepared);
        var target=HarvestCropMutationMarkerCodec.Capture(true,7,3,OriginalModData);
        Assert.False(HarvestCropMutationRecovery.TryClassify(prepared,"save-1",
            "core.harvest:tx-1","plant-1",4,true,target,WithMarker(raw),raw,out _));

        var applied=Marker();
        var appliedRaw=HarvestCropMutationMarkerCodec.Encode(applied);
        var partial=HarvestCropMutationMarkerCodec.Capture(true,6,3,OriginalModData);
        Assert.False(HarvestCropMutationRecovery.TryClassify(applied,"save-1",
            "core.harvest:tx-1","plant-1",4,true,partial,WithMarker(appliedRaw),appliedRaw,out _));
    }

    [Fact]
    public void RecoveryRejectsChangedModDataAndMismatchedTransactionIdentity()
    {
        var marker=Marker();
        var raw=HarvestCropMutationMarkerCodec.Encode(marker);
        var target=HarvestCropMutationMarkerCodec.Capture(true,7,3,OriginalModData);
        var changed=new Dictionary<string,string>(OriginalModData,StringComparer.Ordinal)
        {
            ["Other.Mod/metadata"]="changed",
            [HarvestCropMutationMarkerCodec.Key]=raw
        };

        Assert.False(HarvestCropMutationRecovery.TryClassify(marker,"save-1",
            "core.harvest:tx-1","plant-1",4,true,target,changed,raw,out _));
        Assert.False(HarvestCropMutationRecovery.TryClassify(marker,"save-1",
            "core.harvest:other","plant-1",4,true,target,WithMarker(raw),raw,out _));
        Assert.False(HarvestCropMutationRecovery.TryClassify(marker,"save-1",
            "core.harvest:tx-1","plant-1",5,true,target,WithMarker(raw),raw,out _));
    }

    [Fact]
    public void RecoveryRejectsUnexpectedCropFieldAndMarkerMutation()
    {
        var marker=Marker();
        var raw=HarvestCropMutationMarkerCodec.Encode(marker);
        var wrongPhase=HarvestCropMutationMarkerCodec.Capture(true,7,2,OriginalModData);
        var changedMarker=WithMarker(raw+" ");

        Assert.False(HarvestCropMutationRecovery.TryClassify(marker,"save-1",
            "core.harvest:tx-1","plant-1",4,false,wrongPhase,WithMarker(raw),raw,out _));
        Assert.False(HarvestCropMutationRecovery.TryClassify(marker,"save-1",
            "core.harvest:tx-1","plant-1",4,false,
            HarvestCropMutationMarkerCodec.Capture(true,7,3,OriginalModData),
            changedMarker,raw,out _));
    }

    [Fact]
    public void UnmarkedCropRecoveryAcceptsOnlyBeforeOrTransactionTargetFields()
    {
        var marker=Marker("prepared");
        var before=HarvestCropMutationMarkerCodec.Capture(false,0,3,OriginalModData);
        var partial=HarvestCropMutationMarkerCodec.Capture(true,0,3,OriginalModData);
        var target=HarvestCropMutationMarkerCodec.Capture(true,7,3,OriginalModData);

        foreach(var actual in new[]{before,partial,target})
        {
            Assert.True(HarvestCropMutationRecovery.TryClassifyWithoutPhysicalMarker(
                marker,false,actual,out var action));
            Assert.Equal(HarvestCropRecoveryAction.RollbackUncommitted,action);
        }

        Assert.True(HarvestCropMutationRecovery.TryClassifyWithoutPhysicalMarker(
            marker with {Phase="applied"},true,target,out var committed));
        Assert.Equal(HarvestCropRecoveryAction.CompleteCommitted,committed);
        Assert.False(HarvestCropMutationRecovery.TryClassifyWithoutPhysicalMarker(
            marker,true,before,out _));
    }

    [Fact]
    public void UnmarkedCropRecoveryRejectsForeignModDataAndUnexpectedFields()
    {
        var marker=Marker();
        var changedModData=HarvestCropMutationMarkerCodec.Capture(true,7,3,
            new Dictionary<string,string>(OriginalModData)
            {
                ["Other.Mod/metadata"]="foreign-change"
            });
        var changedPhase=HarvestCropMutationMarkerCodec.Capture(true,7,2,OriginalModData);
        var unexpectedGrowth=HarvestCropMutationMarkerCodec.Capture(false,7,3,OriginalModData);

        Assert.False(HarvestCropMutationRecovery.TryClassifyWithoutPhysicalMarker(
            marker,false,changedModData,out _));
        Assert.False(HarvestCropMutationRecovery.TryClassifyWithoutPhysicalMarker(
            marker,false,changedPhase,out _));
        Assert.False(HarvestCropMutationRecovery.TryClassifyWithoutPhysicalMarker(
            marker,false,unexpectedGrowth,out _));
    }


}
