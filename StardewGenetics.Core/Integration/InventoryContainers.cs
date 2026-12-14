using StardewGenetics.Core.History;
using StardewGenetics.Core.Engineering;

namespace StardewGenetics.Core.Integration;

/// <summary>宿主提供的只读容器；读取失败不得伪装为空容器。</summary>
public interface IInventoryContainer
{
    string Id {get;}
    IReadOnlyList<ObservedInventorySlot> Read();
}

/// <summary>会话级容器目录。宿主须串行调用并维护实际容器的注册与注销。</summary>
public sealed class InventoryContainers
{
    private readonly string adapterId;
    private readonly CarrierService? carriers;
    private readonly SortedDictionary<string,IInventoryContainer> containers=new(StringComparer.Ordinal);
    public InventoryContainers(string adapterId,CarrierService? carriers=null)
    {
        if(string.IsNullOrWhiteSpace(adapterId))throw new ArgumentException("Missing adapter ID.");
        this.adapterId=adapterId;this.carriers=carriers;
    }
    public bool Register(IInventoryContainer container)=>container!=null&&
        !string.IsNullOrWhiteSpace(container.Id)&&containers.TryAdd(container.Id,container);
    public bool Remove(string id)=>containers.Remove(id);
    public IReadOnlyList<string> Ids=>Array.AsReadOnly(containers.Keys.ToArray());
    public InventoryScanResult Scan(long revision,string saveId,Func<string,TrackedMaterial?> find)=>
        Scan(revision,saveId,find,out _);
    public InventoryScanResult Scan(long revision,string saveId,Func<string,TrackedMaterial?> find,
        out IReadOnlyList<ObservedInventorySlot> observations)
    {
        var observed=new List<ObservedInventorySlot>();
        var issues=new List<InventoryScanIssue>();
        foreach(var pair in containers.ToArray())
        {
            var address=new InventoryAddress(adapterId,pair.Key,"*");
            try
            {
                var slots=pair.Value.Read()?.ToArray();
                if(slots==null||slots.Any(s=>s==null||s.Address==null||
                    s.Address.AdapterId!=adapterId||s.Address.ContainerId!=pair.Key))
                {issues.Add(new(address,"invalid-container-observation"));continue;}
                observed.AddRange(slots);
            }
            catch(Exception)
            {issues.Add(new(address,"container-read-failed"));}
        }
        observations=Array.AsReadOnly(observed.ToArray());
        var scan=InventoryScan.Scan(adapterId,revision,saveId,observed,find,carriers);
        issues.AddRange(scan.Issues);
        return new(issues.Count==0?scan.Snapshot:null,Array.AsReadOnly(issues.ToArray()));
    }
}
