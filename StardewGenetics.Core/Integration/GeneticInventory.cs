using StardewGenetics.Core.History;

namespace StardewGenetics.Core.Integration;

public sealed record InventoryAddress(string AdapterId,string ContainerId,string SlotId);
public sealed record GeneticInventorySlot(InventoryAddress Address,string MaterialId,int Quantity);
public sealed record GeneticInventorySnapshot(string AdapterId,long Revision,IReadOnlyList<GeneticInventorySlot> Slots);
public sealed record InventorySlotChange(InventoryAddress Address,GeneticInventorySlot? Before,GeneticInventorySlot? After)
{
    /// <summary>新建收获产物使用的原版品质，仅允许 0、1、2 或 4。</summary>
    public int? OutputQuality {get;init;}
    /// <summary>Optional exact flower color to apply atomically when creating a new output.</summary>
    public FlowerColor? OutputFlowerColor {get;init;}
}
public sealed record GeneticInventoryPlan(string TransactionId,string AdapterId,long ExpectedRevision,
    IReadOnlyList<InventorySlotChange> Changes);

/// <summary>宿主库存适配器。提交必须比较版本和旧槽位，并原子应用整个计划；重复事务应幂等。</summary>
public interface IGeneticInventoryAdapter
{
    string Id {get;}
    GeneticInventorySnapshot Read();
    bool TryApply(GeneticInventoryPlan plan);
}

/// <summary>仅验证遗传库存视图及候选变更，不执行宿主库存操作。</summary>
public static class GeneticInventoryValidation
{
    private static bool Text(string? value)=>!string.IsNullOrWhiteSpace(value);
    private static bool Address(InventoryAddress? a,string adapter)=>a!=null&&a.AdapterId==adapter&&Text(a.ContainerId)&&Text(a.SlotId);
    private static bool Slot(GeneticInventorySlot? s,string adapter)=>s!=null&&Address(s.Address,adapter)&&Text(s.MaterialId)&&s.Quantity>0;

    public static bool Valid(GeneticInventorySnapshot snapshot)
    {
        if(snapshot==null||!Text(snapshot.AdapterId)||snapshot.Revision<0||snapshot.Slots==null)return false;
        var addresses=new HashSet<InventoryAddress>();
        var materials=new HashSet<string>(StringComparer.Ordinal);
        return snapshot.Slots.All(s=>Slot(s,snapshot.AdapterId)&&addresses.Add(s.Address)&&materials.Add(s.MaterialId));
    }

    public static bool TryProject(GeneticInventorySnapshot snapshot,GeneticInventoryPlan plan,out GeneticInventorySnapshot? next)
    {
        next=null;
        if(snapshot==null||!Text(snapshot.AdapterId)||snapshot.Revision<0||snapshot.Slots==null||
            plan==null||!Text(plan.TransactionId)||plan.AdapterId!=snapshot.AdapterId||
            plan.ExpectedRevision!=snapshot.Revision||snapshot.Revision==long.MaxValue||
            plan.Changes==null||plan.Changes.Count==0)return false;
        var slots=new Dictionary<InventoryAddress,GeneticInventorySlot>(snapshot.Slots.Count);
        var materials=new HashSet<string>(StringComparer.Ordinal);
        foreach(var slot in snapshot.Slots)
            if(!Slot(slot,snapshot.AdapterId)||!slots.TryAdd(slot.Address,slot)||!materials.Add(slot.MaterialId))
                return false;
        var changed=new HashSet<InventoryAddress>();
        foreach(var change in plan.Changes)
        {
            bool mergeIncrease=change!=null&&change.Before!=null&&change.After!=null&&
                change.After.Address==change.Address&&change.After.Quantity>change.Before.Quantity;
            bool outputMetadataAllowed=change!=null&&
                ((change.Before==null&&change.After!=null)||mergeIncrease);
            if(change==null||!Address(change.Address,snapshot.AdapterId)||!changed.Add(change.Address)||
                change.Before!=slots.GetValueOrDefault(change.Address)||change.Before==change.After||
                change.OutputFlowerColor!=null&&!outputMetadataAllowed||
                change.OutputQuality!=null&&(!outputMetadataAllowed||
                    change.OutputQuality is not (0 or 1 or 2 or 4))||
                change.After!=null&&(!Slot(change.After,snapshot.AdapterId)||change.After.Address!=change.Address))return false;
            if(change.After==null)
            {
                slots.Remove(change.Address);
            }
            else
            {
                slots[change.Address]=change.After;
            }
        }
        // 只检查候选的最终材料唯一性；计划中的多次变更允许中间状态临时复用材料身份。
        var finalMaterials=new HashSet<string>(StringComparer.Ordinal);
        if(!slots.Values.All(slot=>finalMaterials.Add(slot.MaterialId)))return false;
        // 输入槽位与每个变更后的槽位均已校验且最终地址/材料唯一，排序后直接构造候选，无需二次全量验证。
        var candidate=new GeneticInventorySnapshot(snapshot.AdapterId,snapshot.Revision+1,
            Array.AsReadOnly(slots.Values.OrderBy(s=>s.Address.ContainerId,StringComparer.Ordinal)
                .ThenBy(s=>s.Address.SlotId,StringComparer.Ordinal).ToArray()));
        next=candidate;return true;
    }

    /// <summary>验证库存所引用批次存在且数量一致。未出现在视图中的核心材料不视为丢失。</summary>
    public static bool MatchesLifecycle(GeneticInventorySnapshot snapshot,LifecycleService lifecycle)
    {
        if(!Valid(snapshot)||lifecycle==null)return false;
        return MatchesLifecycleValidated(snapshot,lifecycle);
    }

    /// <summary>在调用方已确认库存快照结构有效时仅比对生命周期引用，避免重复全量验证。</summary>
    internal static bool MatchesLifecycleValidated(GeneticInventorySnapshot? snapshot,LifecycleService? lifecycle)
    {
        if(snapshot==null||snapshot.Slots==null||lifecycle==null)return false;
        foreach(var slot in snapshot.Slots)
        {
            var material=lifecycle.Find(slot.MaterialId);
            var carrier=material==null?lifecycle.FindCarrier(slot.MaterialId):null;
            int quantity=material?.Quantity??carrier?.Quantity??-1;
            string? state=material?.State??carrier?.State;
            if(quantity!=slot.Quantity||state is not ("core.active" or "core.stored"))return false;
        }
        return true;
    }
}
