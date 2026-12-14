using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Expression;

namespace StardewGenetics.Tests;
public sealed class EffectiveRuleRevisionTests
{
    [Fact]
    public void RegistrationOrderDoesNotChangeRevisionButRuleValueDoes()
    {
        string Build(bool reverse,double max)
        {
            var core=new GeneticsCore();
            var effects=new[]{new EffectDefinition("pack.a",EffectAggregation.Sum,Maximum:max),
                new EffectDefinition("pack.b",EffectAggregation.Product)};
            foreach(var e in reverse?effects.Reverse():effects)Assert.True(core.Phenotypes.Register(e));
            core.FreezeRules();
            Assert.StartsWith("sg-effective-v1:",core.EffectiveRuleFingerprint);
            return core.EffectiveRuleFingerprint!;
        }
        Assert.Equal(Build(false,10),Build(true,10));
        Assert.NotEqual(Build(false,10),Build(false,20));
    }
}
