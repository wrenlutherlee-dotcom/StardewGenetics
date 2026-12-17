using StardewGenetics.Core.Contracts;

namespace StardewGenetics.Core.Lineage;

public sealed record LineageSnapshot(int Version,IReadOnlyList<LineageNode> Nodes);

public sealed partial class LineageService
{
    public LineageSnapshot Export()=>new(1,Array.AsReadOnly(nodes.Values.OrderBy(n=>n.Id,StringComparer.Ordinal).ToArray()));

    /// <summary>完整校验后一次性恢复；仅允许恢复至空服务。</summary>
    public bool Restore(LineageSnapshot snapshot)
    {
        if(nodes.Count!=0 || snapshot==null || snapshot.Version!=1 || snapshot.Nodes==null) return false;
        var candidate=new Dictionary<string,LineageNode>(StringComparer.Ordinal);
        foreach(var n in snapshot.Nodes)
        {
            if(n==null || string.IsNullOrWhiteSpace(n.Id) || string.IsNullOrWhiteSpace(n.FamilyId) ||
                string.IsNullOrWhiteSpace(n.SpeciesId) || !definitions.TryGetSpecies(n.SpeciesId,out _) ||
                string.IsNullOrWhiteSpace(n.RuleId) || n.Parents==null ||
                n.Parents.Any(string.IsNullOrWhiteSpace) ||
                !Enum.IsDefined(typeof(LineageOperation),n.Operation) ||
                !Enum.IsDefined(typeof(LineageStatus),n.Status) ||
                n.Generation<0 || (n.Status==LineageStatus.Known)!=(n.Generation!=null) ||
                !candidate.TryAdd(n.Id,n with {Parents=Array.AsReadOnly(n.Parents.ToArray())})) return false;
        }
        var children=candidate.Keys.ToDictionary(k=>k,k=>new List<string>(),StringComparer.Ordinal);
        var remaining=new Dictionary<string,int>(StringComparer.Ordinal);
        var roots=new HashSet<string>(StringComparer.Ordinal);
        foreach(var n in candidate.Values)
        {
            int expected=n.Operation==LineageOperation.Initial?0:n.Operation==LineageOperation.Sexual?2:1;
            if(n.Parents.Count>expected || n.Status==LineageStatus.Known && n.Parents.Count!=expected ||
                n.Operation==LineageOperation.Initial && (n.Status!=LineageStatus.Known || n.Generation!=0 ||
                    !roots.Add(n.FamilyId))) return false;
            foreach(var p in n.Parents)
            {
                if(!candidate.ContainsKey(p)) return false;
                children[p].Add(n.Id);
            }
            remaining[n.Id]=n.Parents.Count;
            if(n.Status==LineageStatus.Known && expected>0)
            {
                var parents=n.Parents.Select(p=>candidate[p]).ToArray();
                if(parents.Any(p=>p.Status!=LineageStatus.Known)) return false;
                long generation=(long)parents.Max(p=>p.Generation!.Value)+(n.Operation==LineageOperation.Sexual?1:0);
                if(n.Generation!=generation) return false;
                if(n.Operation!=LineageOperation.Sexual && parents[0].FamilyId!=n.FamilyId) return false;
            }
        }
        var queue=new Queue<string>(remaining.Where(p=>p.Value==0).Select(p=>p.Key));
        int visited=0;
        while(queue.Count>0)
        {
            var id=queue.Dequeue(); visited++;
            foreach(var child in children[id]) if(--remaining[child]==0) queue.Enqueue(child);
        }
        if(visited!=candidate.Count) return false;
        foreach(var pair in candidate) nodes.Add(pair.Key,pair.Value);
        return true;
    }
}
