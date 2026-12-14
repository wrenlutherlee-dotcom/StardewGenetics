using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Engineering;
using StardewGenetics.Core.Operations;
using StardewGenetics.Core.Runtime;

namespace StardewGenetics.Tests;

public sealed class OperationSessionTests
{
    [Fact]
    public void OwnerRequestsAreIsolatedAndRevocable()
    {
        var core=new GeneticsCore();
        var save=core.CreateSave("save");
        var session=new OperationSession(core,save,"rules1",(owner,op)=>owner!="denied");
        var request=new OperationRequest("unknown",Array.Empty<GeneticRecord>());
        var a=session.ForOwner("a");
        var b=session.ForOwner("b");
        Assert.Equal(CalculationStatus.Calculated,a.CalculateEngineering("1",request).Status);
        Assert.Equal(CalculationStatus.Reused,a.CalculateEngineering("1",request).Status);
        Assert.Equal(CalculationStatus.Calculated,b.CalculateEngineering("1",request).Status);
        Assert.Throws<UnauthorizedAccessException>(()=>session.ForOwner("denied").CalculateEngineering("1",request));
        session.Close();
        Assert.Throws<InvalidOperationException>(()=>a.CalculateEngineering("2",request));
        Assert.Equal(2,save.Operations!.Export().Count);
    }
}
