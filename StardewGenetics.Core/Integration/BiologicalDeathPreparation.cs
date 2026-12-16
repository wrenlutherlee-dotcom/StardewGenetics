using StardewGenetics.Core.Events;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Transactions;
using System.Security.Cryptography;
using System.Text.Json;

namespace StardewGenetics.Core.Integration;

/// <summary>宿主确认死亡的 Core-only 事务，不删除物理实体或改变材料数量。</summary>
public sealed class BiologicalDeathPreparation
{
    private readonly CoreTransactions transactions;
    public BiologicalDeathPreparation(ICoreTransactionStore store,Func<CoreSaveSnapshot,CoreSaveState?> restore)
    {transactions=new(store,restore);}

    public TransactionResult Prepare(string materialId,long revision,GeneticTime time,string reason,
        out PreparedTransaction? prepared)
    {
        prepared=null;
        if(string.IsNullOrWhiteSpace(materialId)||time==null||string.IsNullOrWhiteSpace(time.ClockId)||
            time.Tick<0||string.IsNullOrWhiteSpace(reason))return new(TransactionStatus.Rejected);
        var id="core.biological.death:"+Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(materialId)));
        // 同一材料只允许一次死亡登记，重复观察不重新计算死亡时间。
        return transactions.Prepare(id,id,revision,state=>state.Lifecycle.RecordDeath(materialId,time,id+":state",reason),
            out prepared,new[]{new GeneticEventDraft("core.biological.death",materialId,JsonSerializer.Serialize(new {time,reason}))});
    }
    public TransactionResult Commit(PreparedTransaction prepared)=>transactions.Commit(prepared);
}
