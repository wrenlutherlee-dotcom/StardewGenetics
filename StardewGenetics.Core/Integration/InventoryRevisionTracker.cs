using StardewGenetics.Core.History;

namespace StardewGenetics.Core.Integration;

/// <summary>会话级观察版本；异常使旧快照失效，恢复后不复用旧版本。</summary>
public sealed class InventoryRevisionTracker
{
    private readonly InventoryContainers containers;
    private string[]? scope;
    private ObservedInventorySlot[]? previous;
    private bool valid;
    public long Revision {get;private set;}
    public InventoryRevisionTracker(InventoryContainers containers)=>this.containers=containers;
    /// <summary>宿主实体或可观察范围失效后，下一次有效观察不得复用旧修订。</summary>
    public void Invalidate(){valid=false;previous=null;}
    public InventoryScanResult Refresh(string saveId,Func<string,TrackedMaterial?> find)
    {
        var ids=containers.Ids.ToArray();
        var scan=containers.Scan(Revision,saveId,find,out var observations);
        var current=observations.OrderBy(x=>x.Address.ContainerId,StringComparer.Ordinal)
            .ThenBy(x=>x.Address.SlotId,StringComparer.Ordinal).ToArray();
        bool nextValid=scan.Snapshot!=null;
        bool changed=scope==null||!scope.SequenceEqual(ids)||valid!=nextValid||
            previous==null||!previous.SequenceEqual(current)||!nextValid;
        if(changed)Revision=checked(Revision+1);
        scope=ids;previous=current;valid=nextValid;
        return scan with {Snapshot=scan.Snapshot==null?null:scan.Snapshot with {Revision=Revision}};
    }
}
