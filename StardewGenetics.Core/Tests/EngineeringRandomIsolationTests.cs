using StardewGenetics.Core.Engineering;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Operations;

namespace StardewGenetics.Tests;
public sealed class EngineeringRandomIsolationTests
{
    [Fact]
    public void JournalAllocatesRandomOnlyForNewCalculations()
    {
        var registry=new OperationRegistry(new DefinitionRegistry());
        int a=0,b=0;
        var first=new JournaledOperations(registry,()=>{a++;return new Random(1);});
        var second=new JournaledOperations(registry,()=>{b++;return new Random(2);});
        var request=new OperationRequest("missing",Array.Empty<GeneticRecord>());
        Assert.Equal(CalculationStatus.Calculated,first.Calculate("id","fingerprint",request).Status);
        Assert.Equal(CalculationStatus.Reused,first.Calculate("id","fingerprint",request).Status);
        Assert.Equal(CalculationStatus.Conflict,first.Calculate("id","different",request).Status);
        Assert.Equal(1,a);
        Assert.Equal(0,b);
        Assert.Equal(CalculationStatus.Calculated,second.Calculate("id","fingerprint",request).Status);
        Assert.Equal(1,b);
    }
}
