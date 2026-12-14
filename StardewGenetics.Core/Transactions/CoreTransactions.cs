using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Events;

namespace StardewGenetics.Core.Transactions;

public enum TransactionStatus { Prepared, Committed, Reused, Conflict, Rejected }
public sealed record TransactionReceipt(string Id,string Fingerprint,long Revision)
{
    public IReadOnlyList<GeneticEvent> Events {get;init;}=Array.Empty<GeneticEvent>();
}
public sealed record TransactionResult(TransactionStatus Status,TransactionReceipt? Receipt=null);
public sealed record PreparedTransaction(string Id,string Fingerprint,long ExpectedRevision,string CandidateJson)
{
    public IReadOnlyList<GeneticEventDraft> Events {get;init;}=Array.Empty<GeneticEventDraft>();
}

/// <summary>宿主提供原子比较交换存储；必须同时保存快照与提交凭证。</summary>
public interface ICoreTransactionStore
{
    CoreSaveSnapshot Read();
    TransactionReceipt? Find(string id);
    bool TryCommit(long expectedRevision,CoreSaveSnapshot next,TransactionReceipt receipt);
}

/// <summary>候选状态仅在准备期间可修改；提交时再次恢复校验，不直接操作游戏库存。</summary>
public sealed class CoreTransactions
{
    private readonly ICoreTransactionStore store;
    private readonly Func<CoreSaveSnapshot,CoreSaveState?> restore;
    public CoreTransactions(ICoreTransactionStore store,Func<CoreSaveSnapshot,CoreSaveState?> restore)
    {this.store=store;this.restore=restore;}

    public TransactionResult Prepare(string id,string fingerprint,long expectedRevision,
        Func<CoreSaveState,bool> apply,out PreparedTransaction? prepared,IReadOnlyList<GeneticEventDraft>? events=null)
    {
        prepared=null;
        if(string.IsNullOrWhiteSpace(id)||string.IsNullOrWhiteSpace(fingerprint)||apply==null ||
            expectedRevision<0 || expectedRevision==long.MaxValue) return new(TransactionStatus.Rejected);
        var previous=store.Find(id);
        if(previous!=null) return Existing(previous,fingerprint);
        var current=store.Read();
        if(current.Revision!=expectedRevision) return new(TransactionStatus.Conflict);
        var candidate=restore(current);
        if(candidate==null || !apply(candidate)) return new(TransactionStatus.Rejected);
        var next=candidate.Export(expectedRevision+1);
        if(next.SaveId!=current.SaveId || restore(next)==null) return new(TransactionStatus.Rejected);
        var drafts=events?.ToArray()??Array.Empty<GeneticEventDraft>();
        if(!ValidEvents(drafts)) return new(TransactionStatus.Rejected);
        prepared=new(id,fingerprint,expectedRevision,CoreSaveCodec.Encode(next)) {Events=Array.AsReadOnly(drafts)};
        return new(TransactionStatus.Prepared);
    }

    public TransactionResult Commit(PreparedTransaction prepared)
    {
        if(prepared==null || string.IsNullOrWhiteSpace(prepared.Id) ||
            string.IsNullOrWhiteSpace(prepared.Fingerprint) || prepared.ExpectedRevision<0 ||
            prepared.ExpectedRevision==long.MaxValue) return new(TransactionStatus.Rejected);
        var previous=store.Find(prepared.Id);
        if(previous!=null) return Existing(previous,prepared.Fingerprint);
        var current=store.Read();
        if(current.Revision!=prepared.ExpectedRevision) return new(TransactionStatus.Conflict);
        if(!CoreSaveCodec.TryDecode(prepared.CandidateJson,out var next) || next==null ||
            next.SaveId!=current.SaveId || next.Revision!=prepared.ExpectedRevision+1 ||
            restore(next)==null) return new(TransactionStatus.Rejected);
        if(!ValidEvents(prepared.Events)) return new(TransactionStatus.Rejected);
        var receipt=new TransactionReceipt(prepared.Id,prepared.Fingerprint,next.Revision) {
            Events=Array.AsReadOnly(prepared.Events.Select((e,i)=>new GeneticEvent(prepared.Id,i,next.Revision,e.Type,e.SubjectId,e.Payload)).ToArray())
        };
        if(store.TryCommit(prepared.ExpectedRevision,next,receipt)) return new(TransactionStatus.Committed,receipt);
        previous=store.Find(prepared.Id);
        return previous==null?new(TransactionStatus.Conflict):Existing(previous,prepared.Fingerprint);
    }

    private static bool ValidEvents(IReadOnlyList<GeneticEventDraft>? events)=>events!=null && events.All(e=>e!=null &&
        !string.IsNullOrWhiteSpace(e.Type) && !string.IsNullOrWhiteSpace(e.SubjectId) && e.Payload!=null);

    private static TransactionResult Existing(TransactionReceipt receipt,string fingerprint)=>
        receipt.Fingerprint==fingerprint?new(TransactionStatus.Reused,receipt):new(TransactionStatus.Conflict);
}

/// <summary>仅用于测试及内存宿主；不提供跨进程或磁盘持久性。</summary>
public sealed class InMemoryCoreTransactionStore : ICoreTransactionStore
{
    private readonly object gate=new();
    private string json;
    private readonly Dictionary<string,TransactionReceipt> receipts=new(StringComparer.Ordinal);
    public InMemoryCoreTransactionStore(CoreSaveSnapshot initial)=>json=CoreSaveCodec.Encode(initial);
    public TransactionCheckpoint Export()
    {
        lock(gate)return new(1,Read(),Array.AsReadOnly(receipts.Values.OrderBy(r=>r.Revision).Select(CopyReceipt).ToArray()));
    }
    public static bool TryRestore(TransactionCheckpoint checkpoint,Func<CoreSaveSnapshot,CoreSaveState?> restore,
        out InMemoryCoreTransactionStore? store)
    {
        store=null;
        if(!TransactionCheckpointCodec.Valid(checkpoint)||restore(checkpoint.State)==null)return false;
        var candidate=new InMemoryCoreTransactionStore(checkpoint.State);
        foreach(var receipt in checkpoint.Receipts)candidate.receipts.Add(receipt.Id,CopyReceipt(receipt));
        store=candidate;return true;
    }
    private static TransactionReceipt CopyReceipt(TransactionReceipt receipt)=>receipt with {
        Events=Array.AsReadOnly(receipt.Events.ToArray())
    };
    public CoreSaveSnapshot Read()
    {
        lock(gate)
        {
            if(!CoreSaveCodec.TryDecode(json,out var state)) throw new InvalidOperationException("Invalid stored snapshot.");
            return state!;
        }
    }
    public TransactionReceipt? Find(string id){lock(gate)return receipts.TryGetValue(id,out var receipt)?CopyReceipt(receipt):null;}
    public bool TryCommit(long expectedRevision,CoreSaveSnapshot next,TransactionReceipt receipt)
    {
        lock(gate)
        {
            var current=Read();
            if(expectedRevision<0 || expectedRevision==long.MaxValue || current.Revision!=expectedRevision ||
                next.SaveId!=current.SaveId || next.Revision!=expectedRevision+1 || receipt.Revision!=next.Revision ||
                string.IsNullOrWhiteSpace(receipt.Id)||string.IsNullOrWhiteSpace(receipt.Fingerprint)||
                receipts.ContainsKey(receipt.Id)) return false;
            var encoded=CoreSaveCodec.Encode(next);
            receipts.Add(receipt.Id,CopyReceipt(receipt));
            json=encoded;
            return true;
        }
    }
}
