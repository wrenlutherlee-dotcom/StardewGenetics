using StardewGenetics.Core.History;
using StardewGenetics.Core.Lineage;
using StardewGenetics.Core.Persistence;

namespace StardewGenetics.Core.Api;

/// <summary>存档资源查询能力；不暴露可变存档或任意拓展数据写入。</summary>
public interface IGeneticsResources
{
    BatchOrigin? FindBatchOrigin(string materialId);
    TrackedMaterial? FindMaterial(string materialId);
    IReadOnlyList<MaterialHistoryEntry> GetHistory(string materialId);
    IReadOnlyList<GeneticChangeEntry> GetGeneticHistory(string materialId);
    LineageNode? FindLineage(string nodeId);
    IReadOnlyList<LineageNode> GetAncestors(string nodeId);
    /// <summary>返回当前存档可用的生命周期状态定义快照。</summary>
    IReadOnlyList<LifecycleState> GetLifecycleStates();
    /// <summary>返回当前存档可用的生命周期转换定义快照。</summary>
    IReadOnlyList<LifecycleTransition> GetLifecycleTransitions();
    ExtensionData? ReadExtensionData(string key);
}

/// <summary>宿主绑定存档及读取授权，关闭后撤销所有已发出的资源能力。</summary>
public sealed class ResourceSession
{
    private readonly Func<CoreSaveState> read;
    private readonly Func<string,string,string,bool> authorize;
    public bool IsClosed {get;private set;}
    public ResourceSession(CoreSaveState save,Func<string,string,string,bool> authorize)
        :this(()=>save??throw new ArgumentNullException(nameof(save)),authorize){}
    public ResourceSession(Func<CoreSaveState> read,Func<string,string,string,bool> authorize)
    {
        this.read=read??throw new ArgumentNullException(nameof(read));
        this.authorize=authorize??throw new ArgumentNullException(nameof(authorize));
    }
    public void Close()=>IsClosed=true;
    public IGeneticsResources ForOwner(string ownerId)
    {
        if(IsClosed) throw new InvalidOperationException("Resource session closed.");
        if(string.IsNullOrWhiteSpace(ownerId)) throw new ArgumentException("Owner required.");
        return new Scoped(this,ownerId);
    }

    private sealed class Scoped : IGeneticsResources
    {
        private readonly ResourceSession session;
        private readonly string owner;
        internal Scoped(ResourceSession session,string owner){this.session=session;this.owner=owner;}
        private void Check(string kind,string id)
        {
            if(session.IsClosed) throw new InvalidOperationException("Resource session closed.");
            if(string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Resource ID required.");
            if(!session.authorize(owner,kind,id)) throw new UnauthorizedAccessException();
        }
        private LineageNode Snapshot(LineageNode node)
        {
            foreach(var parent in node.Parents) Check("lineage",parent);
            return node with {Parents=Array.AsReadOnly(node.Parents.ToArray())};
        }
        public BatchOrigin? FindBatchOrigin(string materialId)
        {
            Check("material",materialId);
            var origin=session.read().Lifecycle.FindBatchOrigin(materialId);
            if(origin!=null)foreach(var source in origin.Sources)Check("material",source.MaterialId);
            return origin;
        }
        public TrackedMaterial? FindMaterial(string materialId)
        {
            Check("material",materialId);
            var material=session.read().Lifecycle.Find(materialId);
            CheckRecordReferences(material?.Record);
            return material;
        }
        private void CheckRecordReferences(StardewGenetics.Core.Contracts.GeneticRecord? record)
        {
            if(record?.Lineage is { NodeId: { } nodeId }) Check("lineage",nodeId);
        }
        public IReadOnlyList<MaterialHistoryEntry> GetHistory(string materialId)
        {
            Check("material",materialId);
            return session.read().Lifecycle.History(materialId);
        }
        public IReadOnlyList<GeneticChangeEntry> GetGeneticHistory(string materialId)
        {
            Check("material",materialId);
            var changes=session.read().Lifecycle.GeneticHistory(materialId);
            foreach(var change in changes)
            {
                foreach(var donor in change.DonorMaterialIds) Check("material",donor);
                CheckRecordReferences(change.Before);
                CheckRecordReferences(change.After);
            }
            return changes;
        }
        public IReadOnlyList<LifecycleState> GetLifecycleStates()
        {
            if(session.IsClosed)throw new InvalidOperationException("Resource session closed.");
            return session.read().Lifecycle.ExportStates();
        }
        public IReadOnlyList<LifecycleTransition> GetLifecycleTransitions()
        {
            if(session.IsClosed)throw new InvalidOperationException("Resource session closed.");
            return session.read().Lifecycle.ExportTransitions();
        }
        public LineageNode? FindLineage(string nodeId)
        {
            Check("lineage",nodeId);
            return session.read().Lineage.TryGet(nodeId,out var node)&&node!=null?Snapshot(node):null;
        }
        public IReadOnlyList<LineageNode> GetAncestors(string nodeId)
        {
            Check("lineage",nodeId);
            var ancestors=session.read().Lineage.Ancestors(nodeId);
            // 任一祖先不可读取时拒绝整个查询，避免返回误导性的残缺家系。
            foreach(var node in ancestors) Check("lineage",node.Id);
            return Array.AsReadOnly(ancestors.Select(Snapshot).ToArray());
        }
        public ExtensionData? ReadExtensionData(string key)
        {
            Check("extension",key);
            return session.read().Extensions.Read(owner,key);
        }
    }
}
