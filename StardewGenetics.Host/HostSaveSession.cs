using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Host;

/// <summary>游戏存档范围内的内存事务会话；未保存退出时丢弃。</summary>
internal sealed class HostSaveSession : IDisposable
{
    private readonly SaveBoundCheckpoint checkpoint;
    internal ICoreTransactionStore Store=>checkpoint.Store;
    private HostSaveSession(SaveBoundCheckpoint checkpoint)=>this.checkpoint=checkpoint;
    internal static HostSaveSession Open(GeneticsCore core,string saveId,string? saved)
    {
        if(!core.RulesFrozen||string.IsNullOrWhiteSpace(saveId))throw new InvalidOperationException("Rules or save unavailable.");
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)=>core.TryRestoreSave(saveId,snapshot,out var state)?state:null;
        return new(SaveBoundCheckpoint.Open(core.CreateSave(saveId).Export(0),saved,Restore));
    }
    internal string Capture()=>checkpoint.Capture();
    public void Dispose(){}
}
