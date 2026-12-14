using StardewGenetics.Core.Content;
using StardewGenetics.Core.Runtime;

namespace StardewGenetics.Tests;

public sealed class ContentFingerprintTests
{
    [Fact]
    public void PackOrderDoesNotChangeRevision()
    {
        var a=new GeneticContentPack{OwnerId="a",Version="1.0",FormatVersion=1};
        var b=a with {OwnerId="b"};
        Assert.Equal(ContentFingerprint.Compute(new[]{a,b}),ContentFingerprint.Compute(new[]{b,a}));
        Assert.NotEqual(ContentFingerprint.Compute(new[]{a}),ContentFingerprint.Compute(new[]{a with {Version="1.1"}}));
    }
    [Fact]
    public void RuntimeComponentsAreOrderIndependentButVersionSensitive()
    {
        var a=new RuntimeComponent("core","1","a");
        var b=new RuntimeComponent("adapter","1","b");
        Assert.Equal(RuntimeRevision.Compute("content",new[]{a,b}),RuntimeRevision.Compute("content",new[]{b,a}));
        Assert.NotEqual(RuntimeRevision.Compute("content",new[]{a,b}),RuntimeRevision.Compute("content",new[]{a,b with {Fingerprint="c"}}));
    }
}
