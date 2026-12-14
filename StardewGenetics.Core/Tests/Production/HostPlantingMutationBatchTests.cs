using StardewGenetics.Host;

namespace StardewGenetics.Tests;

public sealed class HostPlantingMutationBatchTests
{
    [Fact]
    public void AppliesCropCreationBindingAndSeedConsumptionInThatOrder()
    {
        var calls=new List<string>();
        var mutation=Create(calls);
        Assert.Equal(HostPlantingMutationStatus.Applied,HostPlantingMutationBatch.Apply(mutation));
        Assert.Equal(new[]{"plant","bind","consume"},calls);
    }

    [Fact]
    public void PlantFailureNeverBindsCropOrConsumesSeed()
    {
        var calls=new List<string>();
        var mutation=Create(calls,plant:false);
        Assert.Equal(HostPlantingMutationStatus.Rejected,HostPlantingMutationBatch.Apply(mutation));
        Assert.Equal(new[]{"plant","remove-crop"},calls);
    }

    [Fact]
    public void BindingFailureRestoresCropBeforeSeedCanBeConsumed()
    {
        var calls=new List<string>();
        var mutation=Create(calls,bind:false);
        Assert.Equal(HostPlantingMutationStatus.Rejected,HostPlantingMutationBatch.Apply(mutation));
        Assert.Equal(new[]{"plant","bind","remove-binding","remove-crop"},calls);
    }

    [Fact]
    public void SeedConsumptionFailureCompensatesSeedBindingAndCropInReverseOrder()
    {
        var calls=new List<string>();
        var mutation=Create(calls,consume:false);
        Assert.Equal(HostPlantingMutationStatus.Rejected,HostPlantingMutationBatch.Apply(mutation));
        Assert.Equal(new[]{"plant","bind","consume","restore-seed","remove-binding","remove-crop"},calls);
    }

    [Fact]
    public void FailedCompensationRequiresRecoveryInsteadOfReportingRollback()
    {
        var calls=new List<string>();
        var mutation=Create(calls,consume:false,removeBinding:false);
        Assert.Equal(HostPlantingMutationStatus.RecoveryRequired,HostPlantingMutationBatch.Apply(mutation));
        Assert.Equal(new[]{"plant","bind","consume","restore-seed","remove-binding","remove-crop"},calls);
    }

    [Fact]
    public void ExceptionDuringBindingAlsoCompensatesTheAttemptedBindingAndCrop()
    {
        var calls=new List<string>();
        var mutation=Create(calls,throwOnBind:true);
        Assert.Equal(HostPlantingMutationStatus.Rejected,HostPlantingMutationBatch.Apply(mutation));
        Assert.Equal(new[]{"plant","bind","remove-binding","remove-crop"},calls);
    }

    [Fact]
    public void RejectsIncompleteMutationBeforeChangingAnything()
    {
        var calls=new List<string>();
        var mutation=Create(calls) with { RestoreSeed=null! };
        Assert.Equal(HostPlantingMutationStatus.Rejected,HostPlantingMutationBatch.Apply(mutation));
        Assert.Empty(calls);
    }

    private static HostPlantingPhysicalMutation Create(List<string> calls,
        bool plant=true,bool bind=true,bool consume=true,bool removeBinding=true,
        bool throwOnBind=false)
        =>new(
            ()=>{calls.Add("plant");return plant;},
            ()=>{calls.Add("remove-crop");return true;},
            ()=>{calls.Add("bind");if(throwOnBind)throw new InvalidOperationException();return bind;},
            ()=>{calls.Add("remove-binding");return removeBinding;},
            ()=>{calls.Add("consume");return consume;},
            ()=>{calls.Add("restore-seed");return true;});
}