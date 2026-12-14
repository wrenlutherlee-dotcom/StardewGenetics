using StardewGenetics.Core.Expression;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Tests;

public sealed class EffectExecutionTests
{
    private sealed class Handler:ITraitEffectHandler
    {
        public string EffectId=>"pack.yield";
        public IReadOnlyList<TraitEffectIntent> Plan(TraitEffectContext c)=>
            new[]{new TraitEffectIntent(EffectId,"pack.add",c.SubjectId,"{}")};
    }
    [Fact]
    public void ValidatesTriggerValueAndMissingHandler()
    {
        var handlers=new TraitEffectHandlers();
        var service=new EffectExecution(handlers);
        var definition=new EffectExecutionDefinition("pack.yield",EffectValueKind.Numeric,new[]{"harvest"},0,10);
        Assert.True(service.Register(definition));
        Assert.False(service.Register(definition));
        var effect=new PhenotypeEffect("pack.yield",2,Array.Empty<string>(),false,Array.Empty<string>(),Array.Empty<string>());
        var context=new TraitEffectContext("plant","harvest",effect);
        Assert.Equal(EffectPlanStatus.MissingHandler,service.Plan(context).Status);
        Assert.True(handlers.Register(new Handler()));
        Assert.Single(service.Plan(context).Intents);
        Assert.Equal(EffectPlanStatus.NotTriggered,service.Plan(context with {TriggerId="day"}).Status);
        Assert.Equal(EffectPlanStatus.InvalidValue,service.Plan(context with {Effect=effect with {NumericValue=11}}).Status);
        service.Freeze();
        Assert.False(handlers.Register(new Handler()));
    }
}
