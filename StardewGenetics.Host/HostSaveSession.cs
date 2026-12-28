using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Core.Diagnostics;

namespace StardewGenetics.Host;

/// <summary>游戏存档范围内的内存事务会话；未保存退出时丢弃。</summary>
internal sealed class HostSaveSession : IDisposable
{
    private readonly TrackedStore tracked;
    private readonly string saveId;
    private readonly Func<CoreSaveSnapshot,CoreSaveState?> restore;
    private bool disposed;
    private bool saving;
    private bool writeBlocked;
    private bool recoveryCheckpointPending;
    private bool definitionMigrationPending;
    private Func<bool>? externalGate;

    /// <summary>
    /// 会话内只读快照与回执的会话级视图：每次成功提交后同步缓存最新已提交快照，
    /// 使高频只读路径与检查点捕获无需反复反序列化同一内存 JSON；所有提交仍委托原存储原子比较交换。
    /// </summary>
    private sealed class TrackedStore : ICoreTransactionStore
    {
        private readonly ICoreTransactionStore inner;
        private readonly Dictionary<string,TransactionReceipt> receipts=new(StringComparer.Ordinal);
        private long checkpointRevision=-1;
        private string? checkpointJson;
        private TransactionCheckpoint? checkpointValue;
        internal CoreSaveSnapshot Snapshot {get;private set;}
        internal long Revision=>Snapshot.Revision;
        internal TrackedStore(InMemoryCoreTransactionStore inner)
        {
            this.inner=inner;
            var initial=inner.Export();
            Snapshot=initial.State;
            foreach(var receipt in initial.Receipts)receipts[receipt.Id]=CopyReceipt(receipt);
        }
        public CoreSaveSnapshot Read()=>Snapshot;
        internal IReadOnlyList<TransactionReceipt> Receipts=>Array.AsReadOnly(
            receipts.Values.OrderBy(receipt=>receipt.Revision).Select(CopyReceipt).ToArray());
        public TransactionReceipt? Find(string id)=>
            receipts.TryGetValue(id,out var receipt)?CopyReceipt(receipt):null;
        public bool TryCommit(long expectedRevision,CoreSaveSnapshot next,TransactionReceipt receipt)
        {
            if(!inner.TryCommit(expectedRevision,next,receipt))return false;
            Snapshot=next;
            receipts[receipt.Id]=CopyReceipt(receipt);
            checkpointJson=null;
            checkpointValue=null;
            checkpointRevision=-1;
            return true;
        }
        internal string EncodeCheckpoint()=>EncodeCheckpoint(out _);
        /// <summary>同时返回本次编码对应的不可变检查点对象，供热路径避免再次把它解码回来。</summary>
        internal string EncodeCheckpoint(out TransactionCheckpoint checkpoint)
        {
            // 同一会话、同一修订与回执集合的检查点字符串不可变，可直接复用；提交成功后失效。
            if(checkpointJson!=null&&checkpointValue!=null&&checkpointRevision==Snapshot.Revision)
            {
                PerformanceDiagnostics.Increment("host.checkpoint.cache_hit");
                checkpoint=checkpointValue;
                return checkpointJson;
            }
            // 会话内回执字典只保存提交时冻结的独立副本，检查点直接引用这些不可变值。
            var value=new TransactionCheckpoint(1,Snapshot,Array.AsReadOnly(receipts.Values
                .OrderBy(receipt=>receipt.Revision).ToArray()));
            var encoded=TransactionCheckpointCodec.EncodeCached(value);
            checkpointRevision=Snapshot.Revision;
            checkpointValue=value;
            checkpointJson=encoded;
            checkpoint=value;
            return encoded;
        }
        private static TransactionReceipt CopyReceipt(TransactionReceipt receipt)=>
            receipt with {Events=Array.AsReadOnly(receipt.Events.ToArray())};
    }

    private HostSaveSession(string saveId,GeneticsCore core,SaveBoundCheckpoint checkpoint)
    {
        this.saveId=saveId;
        restore=snapshot=>core.TryRestoreSave(saveId,snapshot,out var state)?state:null;
        tracked=new TrackedStore(checkpoint.Store);
    }
    internal ICoreTransactionStore Store=>tracked;
    internal IReadOnlyList<TransactionReceipt> Receipts=>tracked.Receipts;
    internal long CoreRevision=>tracked.Revision;
    internal string SaveId=>saveId;
    /// <summary>
    /// 会话级稳定的只读恢复委托：作为 Core 验证上下文隔离键，跨同一存档内的热路径调用保持同一实例；
    /// 直接调用仍每次构造新状态，只有显式只读验证缓存按该委托实例复用结果。
    /// </summary>
    internal Func<CoreSaveSnapshot,CoreSaveState?> Restore=>restore;
    internal static HostSaveSession Open(GeneticsCore core,string saveId,string? saved)
    {
        if(!core.RulesFrozen||string.IsNullOrWhiteSpace(saveId))throw new InvalidOperationException("Rules or save unavailable.");
        Func<CoreSaveSnapshot,CoreSaveState?> restore=snapshot=>
            core.TryRestoreSave(saveId,snapshot,out var state)?state:null;
        return new(saveId,core,SaveBoundCheckpoint.Open(core.CreateSave(saveId).Export(0),saved,restore));
    }

    /// <summary>已加载且未释放的会话可提供只读快照；保存门禁或写保护不使既有快照失效。</summary>
    internal bool SessionReadable=>!disposed;

    /// <summary>存档会话自身是否允许写入；不含外部在途远端事务串行门禁。</summary>
    internal bool SessionUsable=>SessionReadable&&!saving&&!writeBlocked&&!recoveryCheckpointPending;

    /// <summary>只允许在存档已加载、没有保存/恢复故障且外部在途门禁放行时发起本地或自动事务。</summary>
    internal bool CanBeginTransaction=>SessionUsable&&!definitionMigrationPending&&(externalGate?.Invoke()??true);

    /// <summary>由 Host 远端事务协调器注册在途串行门禁；协调器自身裁决使用 SessionUsable。</summary>
    internal void SetExternalGate(Func<bool>? gate)=>externalGate=gate;

    /// <summary>事务期间出现不确定状态时禁止继续写入，直到重新加载并核验存档。</summary>
    internal void BlockTransactions()=>writeBlocked=true;

    /// <summary>加载期定义迁移候选尚未获得所有关联数据层确认时禁止写入与保存暂存。</summary>
    internal void BeginDefinitionMigrationPending()
    {
        if(disposed||saving||writeBlocked)throw new InvalidOperationException("Save session unavailable for definition migration.");
        definitionMigrationPending=true;
    }

    /// <summary>全部关联迁移完成且验证通过后解除加载期迁移写入门禁。</summary>
    internal void ConfirmDefinitionMigration()
    {
        if(!disposed&&!writeBlocked)definitionMigrationPending=false;
    }

    /// <summary>前向恢复已提交内存候选；仅允许将该候选写入下一次游戏检查点。</summary>
    internal void BlockForRecoveryCheckpoint()
    {
        if(disposed||saving||writeBlocked)
            throw new InvalidOperationException("Recovery checkpoint gate cannot be applied to an unavailable save session.");
        recoveryCheckpointPending=true;
    }

    /// <summary>获取事务检查点的内存证据；不进入保存阶段，也不代表已持久化。</summary>
    internal string Capture()
    {
        if(!CanBeginTransaction)throw new InvalidOperationException("Save session unavailable for transaction checkpoint.");
        return tracked.EncodeCheckpoint();
    }

    /// <summary>捕获检查点文本及同一次构造的检查点对象，后者只供本会话热路径确认使用。</summary>
    internal string Capture(out TransactionCheckpoint checkpoint)
    {
        if(!CanBeginTransaction)throw new InvalidOperationException("Save session unavailable for transaction checkpoint.");
        return tracked.EncodeCheckpoint(out checkpoint);
    }

    /// <summary>进入保存阶段时冻结新的事务；保存回调只创建内存快照，不宣称落盘成功。</summary>
    internal string CaptureForSaving()
    {
        if(disposed||saving||writeBlocked||definitionMigrationPending)
            throw new InvalidOperationException("Save session unavailable.");
        saving=true;
        try{return tracked.EncodeCheckpoint();}
        catch{writeBlocked=true;throw;}
    }

    /// <summary>SMAPI 报告保存完成后仅释放保存中门禁；持久化一致性仍待验证。</summary>
    internal void OnSaved()=>saving=false;

    /// <summary>保存失败不能被当成持久确认；本会话后续遗传事务保持冻结。</summary>
    internal void OnSaveFailed()
    {
        saving=false;
        writeBlocked=true;
    }

    public void Dispose()
    {
        disposed=true;
        writeBlocked=true;
    }
}
