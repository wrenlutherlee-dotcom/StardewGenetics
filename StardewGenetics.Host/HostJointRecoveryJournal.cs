using System.Text.Json;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>单宿主恢复日志；外部持久化与游戏存档的一致性仍须由调用方保证。</summary>
internal sealed class HostJointRecoveryJournal : IJointInventoryRecoveryStore
{
    private sealed record Entry(string SaveId,JointInventoryIntent Intent,InventoryApplyState State);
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
    /// <summary>仅在调用方确认核心与实体库存均已可靠保存后清理日志。</summary>
    public void Complete(string transactionId)
    {
        var entry=Load();
        if(entry==null||entry.Intent.Core.Id!=transactionId||entry.State!=InventoryApplyState.Applied)
            throw new InvalidOperationException("Cannot complete recovery journal.");
        // Core coordinator completion is not proof of a durable game save.
        // Retain the journal until an explicit durable checkpoint protocol is implemented.
    }
}
