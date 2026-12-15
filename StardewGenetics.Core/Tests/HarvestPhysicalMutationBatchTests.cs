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
            ()=>false,
            ()=>false,
            new[]{new HostSlotMutation(()=>true,()=>true)});

        Assert.Equal(PlayerSlotWriteStatus.RecoveryRequired,
            HostHarvestPhysicalMutationBatch.Apply(mutation));
    }

    [Fact]
    public void SecondOutputFailureRollsBackAttemptedOutputsInReverseOrder()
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

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void MixedHarvestFailureRestoresAllEntities(int failAt)
    {
        var inventory=new string?[2];
        bool cropPresent=true;
        var mutation=new HostHarvestPhysicalMutation(
            ()=>{cropPresent=false;return failAt!=2;},
            ()=>{cropPresent=true;return true;},
            new[]{
                new HostSlotMutation(
                    ()=>{inventory[0]="fruit";return failAt!=0;},
                    ()=>{inventory[0]=null;return true;}),
                new HostSlotMutation(
                    ()=>{inventory[1]="offspring";return failAt!=1;},
                    ()=>{inventory[1]=null;return true;})
            });
        Assert.Equal(PlayerSlotWriteStatus.Rejected,HostHarvestPhysicalMutationBatch.Apply(mutation));
        Assert.True(cropPresent);
        Assert.All(inventory,item=>Assert.Null(item));
    }

    [Fact]
    public void SuccessfulMixedHarvestPreservesBothOutputsAndRegrowingCrop()
    {
        var inventory=new string?[2];
        int maturityCycle=4;
        bool pollinated=true;
        var mutation=new HostHarvestPhysicalMutation(
            ()=>{maturityCycle++;pollinated=false;return true;},
            ()=>{maturityCycle=4;pollinated=true;return true;},
            new[]{
                new HostSlotMutation(()=>{inventory[0]="fruit";return true;},()=>{inventory[0]=null;return true;}),
                new HostSlotMutation(()=>{inventory[1]="offspring";return true;},()=>{inventory[1]=null;return true;})
            });
        Assert.Equal(PlayerSlotWriteStatus.Applied,HostHarvestPhysicalMutationBatch.Apply(mutation));
        Assert.Equal(new[]{"fruit","offspring"},inventory);
        Assert.Equal(5,maturityCycle);
        Assert.False(pollinated);
    }

    [Fact]
    public void UncertainSeedRollbackRequiresRecovery()
    {
        bool fruit=false,seed=false,crop=true;
        var mutation=new HostHarvestPhysicalMutation(
            ()=>{crop=false;return false;},
            ()=>{crop=true;return true;},
            new[]{
                new HostSlotMutation(()=>{fruit=true;return true;},()=>{fruit=false;return true;}),
                new HostSlotMutation(()=>{seed=true;return true;},()=>false)
            });
        Assert.Equal(PlayerSlotWriteStatus.RecoveryRequired,HostHarvestPhysicalMutationBatch.Apply(mutation));
        Assert.True(crop);
        Assert.True(seed);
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
        Assert.Equal(new[]{"output.apply","output.rollback"},calls);
    }
}
