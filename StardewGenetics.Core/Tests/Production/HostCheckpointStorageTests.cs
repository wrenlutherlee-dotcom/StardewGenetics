using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Host;

namespace StardewGenetics.Tests;

public sealed class HostCheckpointStorageTests
{
    private static string Checkpoint(string id)
    {
        var core=new GeneticsCore();
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)=>core.TryRestoreSave(id,snapshot,out var state)?state:null;
        return SaveBoundCheckpoint.Open(core.CreateSave(id).Export(0),null,Restore).Capture();
    }

    [Fact]
    public void EmbeddedTakesPrecedenceAndNeverFallsBackOnCorruption()
    {
        var valid=Checkpoint("save");
        string? Legacy()=>throw new InvalidOperationException("Unexpected legacy read.");
        Assert.Equal(valid,HostCheckpointStorage.Select("save",true,valid,Legacy));
        Assert.Throws<InvalidDataException>(()=>HostCheckpointStorage.Select("save",true,"broken",Legacy));
        Assert.Throws<InvalidDataException>(()=>HostCheckpointStorage.Select("save",true,null,Legacy));
        Assert.Throws<InvalidDataException>(()=>HostCheckpointStorage.Select("other",true,valid,Legacy));
        Assert.Equal(valid,HostCheckpointStorage.Select("save",false,null,()=>valid));
        Assert.Null(HostCheckpointStorage.Select("save",false,null,()=>null));
        Assert.Throws<InvalidDataException>(()=>HostCheckpointStorage.Select("other",false,null,()=>valid));
    }

    [Fact]
    public void StageValidatesBeforeWriteAndDetectsFailedReadback()
    {
        var valid=Checkpoint("save");
        string? stored=null;
        HostCheckpointStorage.Stage("save",valid,v=>stored=v,()=>stored);
        Assert.Equal(valid,stored);
        Assert.Throws<InvalidDataException>(()=>HostCheckpointStorage.Stage("other",valid,v=>stored=v,()=>stored));
        Assert.Equal(valid,stored);
        Assert.Throws<InvalidOperationException>(()=>HostCheckpointStorage.Stage("save",valid,_=>{},()=>null));
        Assert.Throws<IOException>(()=>HostCheckpointStorage.Stage("save",valid,_=>throw new IOException(),()=>stored));
    }
}
