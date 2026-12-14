using StardewGenetics.Core.Expression;
using StardewGenetics.Core.Integration;
namespace StardewGenetics.Tests;
public sealed class GrowthActionSelectionTests
{
    [Fact]
    public void SelectsSinglePositiveNumericAction()
    {
        PhenotypeEffectPlan Plan(params TraitEffectIntent[] intents)=>new("plant",GrowthActionSelection.Trigger,
            new[]{new PlannedPhenotypeEffect(new PhenotypeEffect("pack.growth",1.25,Array.Empty<string>(),false,
                Array.Empty<string>(),Array.Empty<string>()),new EffectPlanResult(EffectPlanStatus.Planned,intents))});
        var action=new TraitEffectIntent("pack.growth",GrowthActionSelection.Action,"plant","1.25");
        Assert.Equal(1.25,GrowthActionSelection.Select(Plan(action)));
        Assert.Equal(1d,GrowthActionSelection.Select(Plan()));
        Assert.Null(GrowthActionSelection.Select(Plan(action,action)));
        Assert.Null(GrowthActionSelection.Select(Plan(action with {Payload="0"})));
        Assert.Null(GrowthActionSelection.Select(Plan(action with {SubjectId="other"})));
    }
}
