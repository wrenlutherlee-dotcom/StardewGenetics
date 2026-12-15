using StardewGenetics.Host;

namespace StardewGenetics.Tests;

public sealed class HarvestPhysicalMutationBatchTests
{
    [Fact]
    public void SuccessfulBatchAppliesOutputsBeforeCrop()
    {
        var calls=new List<string>();
        var mutation=new HostHarvestPhysicalMutation(
            ()=>{calls.Add("crop.apply");return true;},
            ()=>{calls.Add("crop.rollback");return true;},
            new[]{new HostSlotMutation(
                ()=>{calls.Add("output.apply");return true;},
                ()=>{calls.Add("output.rollback");return true;})});

        Assert.Equal(PlayerSlotWriteStatus.Applied,
            HostHarvestPhysicalMutationBatch.Apply(mutation));
        Assert.Equal(new[]{"output.apply","crop.apply"},calls);
    }

    [Fact]
    public void OutputFailureDoesNotMutateCrop()
    {
        var calls=new List<string>();
        var mutation=new HostHarvestPhysicalMutation(
            ()=>{calls.Add("crop.apply");return true;},
            ()=>{calls.Add("crop.rollback");return true;},
            new[]{new HostSlotMutation(
                ()=>{calls.Add("output.apply");return false;},
                ()=>{calls.Add("output.rollback");return true;})});

        Assert.Equal(PlayerSlotWriteStatus.Rejected,
            HostHarvestPhysicalMutationBatch.Apply(mutation));
        Assert.Equal(new[]{
            "output.apply","output.rollback"
        },calls);
    }

    [Fact]
    public void CropFailureRollsBackOutputsAfterCropAttempt()
    {
        var calls=new List<string>();
        var mutation=new HostHarvestPhysicalMutation(
            ()=>{calls.Add("crop.apply");return false;},
            ()=>{calls.Add("crop.rollback");return true;},
            new[]{new HostSlotMutation(
                ()=>{calls.Add("output.apply");return true;},
                ()=>{calls.Add("output.rollback");return true;})});

        Assert.Equal(PlayerSlotWriteStatus.Rejected,
            HostHarvestPhysicalMutationBatch.Apply(mutation));
        Assert.Equal(new[]{"output.apply","crop.apply","crop.rollback","output.rollback"},calls);
    }

    [Fact]
    public void FailedCompensationRequiresRecovery()
    {
        var mutation=new HostHarvestPhysicalMutation(
            ()=>true,
            ()=>false,
            new[]{new HostSlotMutation(()=>false,()=>true)});

        Assert.Equal(PlayerSlotWriteStatus.RecoveryRequired,
            HostHarvestPhysicalMutationBatch.Apply(mutation));
    }

    [Fact]
    public void SecondOutputFailureRollsBackOutputsInReverseOrderThenCrop()
    {
        var calls=new List<string>();
        var mutation=new HostHarvestPhysicalMutation(
            ()=>{calls.Add("crop.apply");return true;},
            ()=>{calls.Add("crop.rollback");return true;},
            new[]
            {
                new HostSlotMutation(
                    ()=>{calls.Add("output-1.apply");return true;},
                    ()=>{calls.Add("output-1.rollback");return true;}),
                new HostSlotMutation(
                    ()=>{calls.Add("output-2.apply");return false;},
                    ()=>{calls.Add("output-2.rollback");return true;})
            });

        Assert.Equal(PlayerSlotWriteStatus.Rejected,
            HostHarvestPhysicalMutationBatch.Apply(mutation));
        Assert.Equal(new[]{
            "output-1.apply","output-2.apply","output-2.rollback","output-1.rollback"
        },calls);
    }

    [Fact]
    public void FailedRollbackOfEarlierOutputRequiresRecovery()
    {
        var mutation=new HostHarvestPhysicalMutation(
            ()=>true,
            ()=>true,
            new[]
            {
                new HostSlotMutation(()=>true,()=>false),
                new HostSlotMutation(()=>false,()=>true)
            });

        Assert.Equal(PlayerSlotWriteStatus.RecoveryRequired,
            HostHarvestPhysicalMutationBatch.Apply(mutation));
    }

    [Fact]
    public void ExceptionsAreCompensatedInReverseOrder()
    {
        var calls=new List<string>();
        var mutation=new HostHarvestPhysicalMutation(
            ()=>{calls.Add("crop.apply");return true;},
            ()=>{calls.Add("crop.rollback");return true;},
            new[]{new HostSlotMutation(
                ()=>{calls.Add("output.apply");throw new InvalidOperationException("injected");},
                ()=>{calls.Add("output.rollback");return true;})});

        Assert.Equal(PlayerSlotWriteStatus.Rejected,
            HostHarvestPhysicalMutationBatch.Apply(mutation));
        Assert.Equal(new[]{
            "output.apply","crop.apply","crop.rollback","output.rollback"
        },calls);
    }
}
