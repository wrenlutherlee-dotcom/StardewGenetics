using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Reproduction;

namespace StardewGenetics.Tests;

public sealed class CoreSavePollinationTests
{
    [Fact]
    public void PollinationSnapshotCannotBeSilentlyDropped()
    {
        var defs=new DefinitionRegistry();
        var snapshot=CoreSaveState.Create(defs,"save").Export(1) with {
            Pollination=new PollinationSnapshot(1,Array.Empty<PollenTransfer>(),new[]{"used"})
        };
        Assert.True(CoreSaveCodec.TryDecode(CoreSaveCodec.Encode(snapshot),out var decoded));
        Assert.Equal("used",Assert.Single(decoded!.Pollination!.Consumed));
        Assert.False(CoreSaveState.TryRestore(defs,"save",decoded,out var restored));
        Assert.Null(restored);
    }
}
