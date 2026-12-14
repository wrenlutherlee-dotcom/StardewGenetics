namespace StardewGenetics.Core.Persistence;

public sealed record ExtensionData(string OwnerId,string Key,int Version,long Revision,string Payload);
public sealed record ExtensionDataSnapshot(int Version,IReadOnlyList<ExtensionData> Entries);

/// <summary>不解释拓展载荷；宿主负责验证调用者所有权及串行访问。</summary>
public sealed class ExtensionDataStore
{
    private readonly Dictionary<(string Owner,string Key),ExtensionData> entries=new();
    private static bool Valid(ExtensionData e)=>e!=null &&
        !string.IsNullOrWhiteSpace(e.OwnerId) && !string.IsNullOrWhiteSpace(e.Key) &&
        e.Version>0 && e.Revision>0 && e.Payload!=null;

    public ExtensionData? Read(string ownerId,string key)=>entries.GetValueOrDefault((ownerId,key));

    /// <summary>expectedRevision=0 表示创建；迁移由拓展自行完成，冲突时不覆盖。</summary>
    public bool TryWrite(string ownerId,string key,int version,string payload,long expectedRevision)
    {
        if(expectedRevision<0 || expectedRevision==long.MaxValue) return false;
        var next=new ExtensionData(ownerId,key,version,expectedRevision+1,payload);
        if(!Valid(next)) return false;
        var current=Read(ownerId,key);
        if((current?.Revision??0)!=expectedRevision || current!=null && version<current.Version) return false;
        entries[(ownerId,key)]=next;
        return true;
    }

    public ExtensionDataSnapshot Export()=>new(1,Array.AsReadOnly(entries.Values
        .OrderBy(e=>e.OwnerId,StringComparer.Ordinal).ThenBy(e=>e.Key,StringComparer.Ordinal).ToArray()));

    public bool Restore(ExtensionDataSnapshot snapshot)
    {
        if(entries.Count!=0 || snapshot==null || snapshot.Version!=1 || snapshot.Entries==null) return false;
        var candidate=new Dictionary<(string,string),ExtensionData>();
        foreach(var e in snapshot.Entries)
            if(!Valid(e)||!candidate.TryAdd((e.OwnerId,e.Key),e)) return false;
        foreach(var p in candidate) entries.Add(p.Key,p.Value);
        return true;
    }
}
