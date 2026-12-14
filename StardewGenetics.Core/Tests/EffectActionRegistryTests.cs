using StardewGenetics.Core.Expression;
using StardewGenetics.Core.Integration;
using System.Text.Json;
namespace StardewGenetics.Tests;
public sealed class EffectActionRegistryTests
{
    private static PhenotypeEffectPlan Plan(params TraitEffectIntent[] intents)=>
        new("plant","harvest",new[]{new PlannedPhenotypeEffect(
            new PhenotypeEffect("pack.yield",2,Array.Empty<string>(),false,Array.Empty<string>(),Array.Empty<string>()),
            new EffectPlanResult(EffectPlanStatus.Planned,intents))});
    [Fact]
    public void ValidatesEntireBatchAgainstFrozenActions()
    {
        var registry=new EffectActionRegistry();
        Assert.True(registry.Register(new("pack.add",new[]{"plant"},new[]{"harvest"},
            p=>p.ValueKind==JsonValueKind.Number&&p.TryGetInt32(out var n)&&n>=0&&n<=10)));
        var intent=new TraitEffectIntent("pack.yield","pack.add","plant","2");
        Assert.Null(registry.Validate(Plan(intent),"plant","plant","harvest",1,1));
        registry.Freeze();
        Assert.NotNull(registry.Validate(Plan(intent),"plant","plant","harvest",1,1));
        Assert.Null(registry.Validate(Plan(intent),"plant","plant","harvest",1,2));
        Assert.Null(registry.Validate(Plan(intent),"plant","seed","harvest",1,1));
        Assert.Null(registry.Validate(Plan(intent,intent with {Payload="99"}),"plant","plant","harvest",1,1));
        Assert.Null(registry.Validate(Plan(intent with {Payload="{"}),"plant","plant","harvest",1,1));
        Assert.Null(registry.Validate(Plan(intent with {ActionId="unknown"}),"plant","plant","harvest",1,1));
        Assert.Null(registry.Validate(Plan(intent with {SubjectId="other"}),"plant","plant","harvest",1,1));
    }
}
