using StardewGenetics.Core.Expression;
using StardewGenetics.Core.Integration;
namespace StardewGenetics.Tests;
public sealed class FlowerColorSelectionTests
{
    [Fact]
    public void RequiresSingleExplicitRgbAction()
    {
        PhenotypeEffectPlan Plan(params TraitEffectIntent[] intents)=>new("plant",FlowerColorSelection.Trigger,
            new[]{new PlannedPhenotypeEffect(new PhenotypeEffect("pack.color",null,new[]{"blue"},false,
                Array.Empty<string>(),Array.Empty<string>()),new EffectPlanResult(EffectPlanStatus.Planned,intents))});
        var action=new TraitEffectIntent("pack.color",FlowerColorSelection.Action,"plant","\"#5877FF\"");
        Assert.Equal(new FlowerColor(88,119,255),FlowerColorSelection.Select(Plan(action)));
        Assert.Null(FlowerColorSelection.Select(Plan()));
        Assert.Null(FlowerColorSelection.Select(Plan(action,action)));
        Assert.Null(FlowerColorSelection.Select(Plan(action with {Payload="\"#GG0000\""})));
        Assert.Null(FlowerColorSelection.Select(Plan(action with {SubjectId="other"})));
    }
}
