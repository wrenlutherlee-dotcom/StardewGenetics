using System.Security.Cryptography;
using System.Text;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Host;

/// <summary>单主机检查点会话；关闭时释放文件锁。</summary>
internal sealed class HostSaveSession : IDisposable
{
    internal FileCoreTransactionStore Store {get;}
    private HostSaveSession(FileCoreTransactionStore store)=>Store=store;
    internal static HostSaveSession Open(GeneticsCore core,string saveId,string directory)
    {
        if(!core.RulesFrozen||string.IsNullOrWhiteSpace(saveId))throw new InvalidOperationException("Rules or save unavailable.");
        var name=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(saveId)));
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)=>core.TryRestoreSave(saveId,snapshot,out var state)?state:null;
        return new(new FileCoreTransactionStore(Path.Combine(directory,name+".json"),
            core.CreateSave(saveId).Export(0),Restore));
    }
    public void Dispose()=>Store.Dispose();
}
