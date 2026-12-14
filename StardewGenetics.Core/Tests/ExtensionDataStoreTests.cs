using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Persistence;

namespace StardewGenetics.Tests;

public sealed class ExtensionDataStoreTests
{
    [Fact]
    public void UnknownOwnersSurviveSaveAndConflictsDoNotOverwrite()
    {
        var defs=new DefinitionRegistry();
        var state=CoreSaveState.Create(defs,"save");
        Assert.True(state.Extensions.TryWrite("Pack.A","data",1,"opaque",0));
        Assert.True(state.Extensions.TryWrite("Pack.B","data",1,"other",0));
        Assert.False(state.Extensions.TryWrite("Pack.A","data",2,"bad",0));
        Assert.True(CoreSaveCodec.TryDecode(CoreSaveCodec.Encode(state.Export(1)),out var snapshot));
        Assert.True(CoreSaveState.TryRestore(defs,"save",snapshot!,out var restored));
        Assert.Equal("opaque",restored!.Extensions.Read("Pack.A","data")!.Payload);
        Assert.True(restored.Extensions.TryWrite("Pack.A","data",2,"new",1));
        Assert.False(restored.Extensions.TryWrite("Pack.A","data",1,"downgrade",2));
        Assert.Equal("other",restored.Extensions.Read("Pack.B","data")!.Payload);
    }
}
