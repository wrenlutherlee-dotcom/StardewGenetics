using StardewGenetics.Core.Persistence;

namespace StardewGenetics.Core.Transactions;

/// <summary>将会话事务与游戏存档提交分离；宿主负责随游戏保存写入完整检查点。</summary>
public sealed class SaveBoundCheckpoint
{
    public InMemoryCoreTransactionStore Store {get;}
    private SaveBoundCheckpoint(InMemoryCoreTransactionStore store)=>Store=store;
    public static SaveBoundCheckpoint Open(CoreSaveSnapshot initial,string? saved,
        Func<CoreSaveSnapshot,CoreSaveState?> restore)
    {
        if(saved==null)
        {
            if(restore(initial)==null)throw new InvalidDataException("Invalid initial state.");
            return new(new InMemoryCoreTransactionStore(initial));
        }
        if(!TransactionCheckpointCodec.TryDecode(saved,out var checkpoint)||
            checkpoint!.State.SaveId!=initial.SaveId||
            !InMemoryCoreTransactionStore.TryRestore(checkpoint,restore,out var store))
            throw new InvalidDataException("Invalid saved checkpoint; original preserved.");
        return new(store!);
    }
    public string Capture()=>TransactionCheckpointCodec.Encode(Store.Export());
}
