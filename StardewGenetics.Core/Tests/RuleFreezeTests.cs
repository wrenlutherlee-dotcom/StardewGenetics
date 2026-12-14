using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Api;

namespace StardewGenetics.Tests;

public sealed class RuleFreezeTests
{
    [Fact]
    public void FreezeClosesRegistriesButAllowsSaveCreation()
    {
        var core=new GeneticsCore();
        core.FreezeRules();
        core.FreezeRules();
        Assert.True(core.RulesFrozen);
        Assert.True(core.Definitions.IsFrozen);
        Assert.True(core.ReproductionRules.IsFrozen);
        Assert.True(core.Development.IsFrozen);
        Assert.True(core.Permissions.IsFrozen);
        Assert.True(core.Engineering.IsFrozen);
        Assert.True(core.Carriers.IsFrozen);
        Assert.True(core.Recipes.IsFrozen);
        Assert.True(core.Mutations.IsFrozen);
        Assert.True(core.Interactions.IsFrozen);
        Assert.True(core.Traits.IsFrozen);
        Assert.True(core.Dosage.IsFrozen);
        Assert.True(core.Phenotypes.IsFrozen);
        Assert.True(core.Bindings.IsFrozen);
        Assert.True(core.EffectHandlers.IsFrozen);
        Assert.False(core.Permissions.Register("pack.permission"));
        Assert.NotNull(core.CreateSave("save"));
    }
}
