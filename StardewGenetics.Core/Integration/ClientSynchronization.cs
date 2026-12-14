namespace StardewGenetics.Core.Integration;

/// <summary>宿主授权后的不透明资源视图，不传输完整核心存档。</summary>
public sealed record SyncResource(string Id,string Payload);
public sealed record GeneticSyncView(GeneticHandshake Handshake,string ScopeId,long Revision,IReadOnlyList<SyncResource> Resources);
public sealed record GeneticSyncDelta(GeneticHandshake Handshake,string ScopeId,long BaseRevision,long Revision,
    IReadOnlyList<SyncResource> Upserts,IReadOnlyList<string> Removed);

public static class GeneticSynchronization
{
    private static bool Text(string? value)=>!string.IsNullOrWhiteSpace(value);
    internal static bool Valid(GeneticSyncView view)=>view!=null&&view.Handshake!=null&&
        view.Handshake.ProtocolVersion==1&&Text(view.Handshake.SaveId)&&Text(view.Handshake.RuntimeRevision)&&
        Text(view.ScopeId)&&view.Revision>=0&&ValidResources(view.Resources);
    private static bool ValidResources(IReadOnlyList<SyncResource> resources)
    {
        if(resources==null)return false;
        var ids=new HashSet<string>(StringComparer.Ordinal);
        return resources.All(r=>r!=null&&Text(r.Id)&&r.Payload!=null&&ids.Add(r.Id));
    }
    internal static GeneticSyncView Copy(GeneticSyncView view)=>view with {
        Resources=Array.AsReadOnly(view.Resources.OrderBy(r=>r.Id,StringComparer.Ordinal).ToArray())};
    /// <summary>仅对同一授权范围的两个宿主视图计算差量。</summary>
    public static GeneticSyncDelta? Difference(GeneticSyncView before,GeneticSyncView after)
    {
        if(!Valid(before)||!Valid(after)||before.Handshake!=after.Handshake||
            before.ScopeId!=after.ScopeId||after.Revision<=before.Revision)return null;
        var old=before.Resources.ToDictionary(r=>r.Id,StringComparer.Ordinal);
        var next=after.Resources.ToDictionary(r=>r.Id,StringComparer.Ordinal);
        return new(after.Handshake,after.ScopeId,before.Revision,after.Revision,
            Array.AsReadOnly(next.Values.Where(r=>!old.TryGetValue(r.Id,out var prior)||prior!=r)
                .OrderBy(r=>r.Id,StringComparer.Ordinal).ToArray()),
            Array.AsReadOnly(old.Keys.Where(id=>!next.ContainsKey(id)).OrderBy(id=>id,StringComparer.Ordinal).ToArray()));
    }
    public static GeneticSyncView? Apply(GeneticSyncView current,GeneticSyncDelta delta)
    {
        if(!Valid(current)||delta==null||delta.Handshake!=current.Handshake||delta.ScopeId!=current.ScopeId||
            delta.BaseRevision!=current.Revision||delta.Revision<=current.Revision||
            !ValidResources(delta.Upserts)||delta.Removed==null)return null;
        var map=current.Resources.ToDictionary(r=>r.Id,StringComparer.Ordinal);
        var removed=new HashSet<string>(StringComparer.Ordinal);
        foreach(var id in delta.Removed)
            if(!Text(id)||!removed.Add(id)||!map.Remove(id))return null;
        foreach(var resource in delta.Upserts)
        {
            if(removed.Contains(resource.Id))return null;
            map[resource.Id]=resource;
        }
        return Copy(new(current.Handshake,current.ScopeId,delta.Revision,map.Values.ToArray()));
    }
}

/// <summary>客户端只读缓存；版本缺口要求完整视图，不执行本地遗传计算。</summary>
public sealed class GeneticClientCache
{
    private readonly GeneticHandshake handshake;
    private readonly string scope;
    private GeneticSyncView? view;
    public GeneticClientCache(GeneticHandshake handshake,string scope)
    {this.handshake=handshake;this.scope=scope;}
    public GeneticSyncView? Read()=>view;
    public void Clear()=>view=null;
    public bool Replace(GeneticSyncView snapshot)
    {
        if(!GeneticSynchronization.Valid(snapshot)||snapshot.Handshake!=handshake||snapshot.ScopeId!=scope||
            view!=null&&snapshot.Revision<view.Revision)return false;
        view=GeneticSynchronization.Copy(snapshot);return true;
    }
    public bool Apply(GeneticSyncDelta delta)
    {
        if(view==null)return false;
        var next=GeneticSynchronization.Apply(view,delta);
        if(next==null)return false;
        view=next;return true;
    }
}
