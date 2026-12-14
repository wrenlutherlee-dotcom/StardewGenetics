using System.Text.Json;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>单宿主恢复日志；外部持久化与游戏存档的一致性仍须由调用方保证。</summary>
internal sealed class HostJointRecoveryJournal : IJointInventoryRecoveryStore
{
    private sealed record Entry(string SaveId,JointInventoryIntent Intent,InventoryApplyState State,bool CoreCompleted=false);
    private readonly string path;
    private readonly string saveId;
    private bool faulted;
    internal HostJointRecoveryJournal(string path,string saveId)
    {
        this.path=path;
        this.saveId=saveId;
        if(string.IsNullOrWhiteSpace(saveId))throw new ArgumentException("Missing save ID.");
    }
    private Entry? Load()
    {
        if(faulted)throw new InvalidOperationException("Recovery journal faulted.");
        try
        {
            // 不猜测中断的替换是否成功；保留两个文件供恢复检查。
            if(File.Exists(path+".tmp"))throw new InvalidDataException("Interrupted journal replacement.");
            if(!File.Exists(path))return null;
            var entry=JsonSerializer.Deserialize<Entry>(File.ReadAllText(path));
            if(entry==null||entry.SaveId!=saveId||entry.Intent==null||
                entry.Intent.Core==null||entry.Intent.Inventory==null||
                entry.Intent.Core.Id!=entry.Intent.Inventory.TransactionId||
                !Enum.IsDefined(typeof(InventoryApplyState),entry.State))
                throw new InvalidDataException("Invalid recovery journal.");
            return entry;
        }
        catch{faulted=true;throw;}
    }
    private void Persist(Entry entry)
    {
        var temporary=path+".tmp";
        try
        {
            using(var stream=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {
                JsonSerializer.Serialize(stream,entry);
                stream.Flush(true);
            }
            File.Move(temporary,path,true);
        }
        catch{faulted=true;throw;}
    }
    public JointInventoryIntent? Read()=>Load()?.Intent;
    public bool TryBegin(JointInventoryIntent intent)
    {
        if(Load()!=null||intent.Core.Id!=intent.Inventory.TransactionId)return false;
        Persist(new(saveId,intent,InventoryApplyState.NotApplied));
        return true;
    }
    internal InventoryApplyState GetApplyState(string transactionId)
    {
        var entry=Load();
        return entry==null?InventoryApplyState.NotApplied:
            entry.Intent.Core.Id==transactionId?entry.State:InventoryApplyState.Unknown;
    }
    internal void MarkApplying(string transactionId)=>Transition(transactionId,InventoryApplyState.NotApplied,InventoryApplyState.Unknown);
    internal void MarkApplied(string transactionId)=>Transition(transactionId,InventoryApplyState.Unknown,InventoryApplyState.Applied);
    private void Transition(string id,InventoryApplyState before,InventoryApplyState after)
    {
        var entry=Load();
        if(entry==null||entry.Intent.Core.Id!=id||entry.State!=before)
            throw new InvalidOperationException("Invalid recovery transition.");
        Persist(entry with {State=after});
    }
    /// <summary>记录核心协调器完成，不代表游戏存档已保存。</summary>
    public void Complete(string transactionId)
    {
        var entry=Load();
        if(entry==null||entry.Intent.Core.Id!=transactionId||entry.State!=InventoryApplyState.Applied)
            throw new InvalidOperationException("Cannot complete recovery journal.");
        if(!entry.CoreCompleted)Persist(entry with {CoreCompleted=true});
        // Core completion alone never authorizes deletion.
    }
    /// <summary>仅在可信的持久化检查确认同一事务后清除日志；不使用内存快照代替磁盘确认。</summary>
    internal bool TryConfirmCheckpoint(string transactionId,Func<JointInventoryIntent,bool> verifyDurableCheckpoint)
    {
        var entry=Load();
        if(entry==null||entry.Intent.Core.Id!=transactionId||!entry.CoreCompleted||
            entry.State!=InventoryApplyState.Applied||!verifyDurableCheckpoint(entry.Intent))return false;
        try{File.Delete(path);return true;}
        catch{faulted=true;throw;}
    }
}
