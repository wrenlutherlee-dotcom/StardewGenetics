using StardewGenetics.Core.Reproduction;

namespace StardewGenetics.Tests;

public sealed class ParentPloidyPolicyTests
{
    [Theory]
    [InlineData(3,2,true)]
    [InlineData(3,4,true)]
    [InlineData(3,5,false)]
    [InlineData(7,6,true)]
    [InlineData(7,8,true)]
    [InlineData(7,9,false)]
    public void WindowFollowsActualParent(int parent,int child,bool allowed)
        =>Assert.Equal(allowed,new ParentPloidyPolicy().Allows(child,parent,parent));

    [Fact]
    public void MixedParentsUseExplicitReference()
    {
        Assert.False(new ParentPloidyPolicy().Allows(3,2,6));
        Assert.True(new ParentPloidyPolicy(Reference:ParentPloidyReference.Either).Allows(3,2,6));
        Assert.True(new ParentPloidyPolicy(Reference:ParentPloidyReference.Mean).Allows(4,2,6));
    }
}
