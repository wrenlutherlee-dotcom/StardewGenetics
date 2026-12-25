using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Events;
using StardewGenetics.Core.Diagnostics;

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
        bool perf=PerformanceDiagnostics.Enabled;
        long started=perf?PerformanceDiagnostics.Start():0;
        prepared=null;
        if(string.IsNullOrWhiteSpace(id)||string.IsNullOrWhiteSpace(fingerprint)||apply==null ||
            expectedRevision<0 || expectedRevision==long.MaxValue) return RejectPrepared(started);
        var previous=store.Find(id);
        if(previous!=null) return FinishPrepare(Existing(previous,fingerprint),started);
        var current=store.Read();
        if(current.Revision!=expectedRevision) return FinishPrepare(new(TransactionStatus.Conflict),started);
        var candidate=restore(current);
        if(candidate==null || !apply(candidate)) return FinishPrepare(new(TransactionStatus.Rejected),started);
        var next=candidate.Export(expectedRevision+1);
        if(next.SaveId!=current.SaveId) return FinishPrepare(new(TransactionStatus.Rejected),started);
        var validated=restore(next);
        if(validated==null) return FinishPrepare(new(TransactionStatus.Rejected),started);
        var drafts=events?.ToArray()??Array.Empty<GeneticEventDraft>();
        if(!ValidEvents(drafts)) return FinishPrepare(new(TransactionStatus.Rejected),started);
        var value=new PreparedTransaction(id,fingerprint,expectedRevision,CoreSaveCodec.EncodeCached(next))
            {Events=Array.AsReadOnly(drafts)};
        TransactionStateCache.RegisterCandidate(value,next,validated,restore);
        prepared=value;
        return FinishPrepare(new(TransactionStatus.Prepared),started);
    }

    public TransactionResult Commit(PreparedTransaction prepared)
    {
        bool perf=PerformanceDiagnostics.Enabled;
        long started=perf?PerformanceDiagnostics.Start():0;
        if(prepared==null || string.IsNullOrWhiteSpace(prepared.Id) ||
            string.IsNullOrWhiteSpace(prepared.Fingerprint) || prepared.ExpectedRevision<0 ||
            prepared.ExpectedRevision==long.MaxValue) return FinishCommit(new(TransactionStatus.Rejected),started);
        var previous=store.Find(prepared.Id);
        if(previous!=null) return FinishCommit(Existing(previous,prepared.Fingerprint),started);
        var current=store.Read();
        if(current.Revision!=prepared.ExpectedRevision) return FinishCommit(new(TransactionStatus.Conflict),started);
        if(!TransactionStateCache.TryGetCandidate(prepared,restore,out var next,out _) || next==null ||
            !CoreSaveCodec.Valid(next) || next.SaveId!=current.SaveId ||
            next.Revision!=prepared.ExpectedRevision+1)
            return FinishCommit(new(TransactionStatus.Rejected),started);
        if(!ValidEvents(prepared.Events)) return FinishCommit(new(TransactionStatus.Rejected),started);
        // 最终提交必须由本次调用方的 restore 重新接受候选；拒绝性或不同上下文的 restore
        // 即使命中同一 PreparedTransaction 的对象级只读缓存，也不能通过提交。
        if(restore(next)==null) return FinishCommit(new(TransactionStatus.Rejected),started);
        var receipt=new TransactionReceipt(prepared.Id,prepared.Fingerprint,next.Revision) {
            Events=Array.AsReadOnly(prepared.Events.Select((e,i)=>new GeneticEvent(prepared.Id,i,next.Revision,e.Type,e.SubjectId,e.Payload)).ToArray())
        };
        if(store.TryCommit(prepared.ExpectedRevision,next,receipt))
        {
            PerformanceDiagnostics.Increment("core.commit");
            PerformanceDiagnostics.Stop("core.commit.ms",started);
            return new(TransactionStatus.Committed,receipt);
        }
        previous=store.Find(prepared.Id);
        return FinishCommit(previous==null?new(TransactionStatus.Conflict):Existing(previous,prepared.Fingerprint),started);
    }

    private static TransactionResult RejectPrepared(long started)
    {
        if(started!=0)PerformanceDiagnostics.Stop("core.prepare.rejected.ms",started);
        return new(TransactionStatus.Rejected);
    }

    private static TransactionResult FinishPrepare(TransactionResult result,long started)
    {
        if(started!=0)
        {
            PerformanceDiagnostics.Increment("core.prepare");
            PerformanceDiagnostics.Stop("core.prepare.ms",started);
        }
        return result;
    }

    private static TransactionResult FinishCommit(TransactionResult result,long started)
    {
        if(started!=0)PerformanceDiagnostics.Stop("core.commit.attempt.ms",started);
        return result;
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
    private string currentSaveId;
    private long currentRevision;
    private readonly Dictionary<string,TransactionReceipt> receipts=new(StringComparer.Ordinal);
    public InMemoryCoreTransactionStore(CoreSaveSnapshot initial)
    {
        json=CoreSaveCodec.Encode(initial);
        currentSaveId=initial.SaveId;
        currentRevision=initial.Revision;
    }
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
            // 修订号与存档身份与 JSON 一起在同一锁内维护；比较交换不需要为每次提交重新反序列化当前快照。
            if(expectedRevision<0 || expectedRevision==long.MaxValue || currentRevision!=expectedRevision ||
                next==null || next.SaveId!=currentSaveId || next.Revision!=expectedRevision+1 ||
                receipt.Revision!=next.Revision ||
                string.IsNullOrWhiteSpace(receipt.Id)||string.IsNullOrWhiteSpace(receipt.Fingerprint)||
                receipts.ContainsKey(receipt.Id)) return false;
            var encoded=CoreSaveCodec.EncodeCached(next);
            receipts.Add(receipt.Id,CopyReceipt(receipt));
            json=encoded;
            currentSaveId=next.SaveId;
            currentRevision=next.Revision;
            return true;
        }
    }
}
