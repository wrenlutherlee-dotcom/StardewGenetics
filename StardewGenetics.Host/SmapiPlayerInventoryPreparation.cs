using System.Globalization;
using StardewModdingAPI;
using StardewValley;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>将已验证的遗传库存计划转换为主机背包写入；不执行或持久化事务。</summary>
internal static class SmapiPlayerInventoryPreparation
{
    internal static IReadOnlyList<PlayerSlotWrite>? Prepare(Farmer player,string saveId,
        GeneticInventorySnapshot snapshot,GeneticInventoryPlan plan,PhysicalInventoryGuard guard,
        SpeciesBindings bindings,Func<string,TrackedMaterial?> current,
        Func<string,TrackedMaterial?> candidate,Func<InventorySlotChange,string?> outputItemId)
    {
        if(!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player)||
            !GeneticInventoryValidation.TryProject(snapshot,plan,out _))return null;
        var container=SmapiItemContainer.Player(player,bindings);
        var observations=container.Read();
        var scan=InventoryScan.Scan(SmapiInventoryScanner.AdapterId,snapshot.Revision,saveId,observations,current);
        if(scan.Snapshot==null||scan.Snapshot.Slots.Count!=snapshot.Slots.Count||
            !scan.Snapshot.Slots.ToHashSet().SetEquals(snapshot.Slots))return null;
        var expected=PhysicalInventoryGuard.ForPlan(snapshot,plan,observations);
        if(expected==null||guard.Revision!=expected.Revision||
            !guard.Requirements.ToHashSet().SetEquals(expected.Requirements)||
            !guard.Matches(snapshot.Revision,observations,new[]{container.Id},snapshot.AdapterId))return null;
        var writes=new List<PlayerSlotWrite>();
        foreach(var change in plan.Changes)
        {
            if(change.Address.ContainerId!=container.Id||
                !int.TryParse(change.Address.SlotId,NumberStyles.None,CultureInfo.InvariantCulture,out int index)||
                index<0||index>=player.Items.Count||
                index.ToString(CultureInfo.InvariantCulture)!=change.Address.SlotId)return null;
            var old=player.Items[index];
            // 初始范围只允许整批消耗或新槽产出，避免丢失现有物品的额外游戏状态。
            if(change.Before!=null&&change.After!=null)return null;
            Item? replacement=null;
            if(change.After!=null)
            {
                var id=outputItemId(change);
                if(string.IsNullOrWhiteSpace(id))return null;
                replacement=SmapiGeneticItemFactory.Create(id,saveId,change.After,bindings,candidate,change.OutputFlowerColor);
                if(replacement==null)return null;
            }
            var observed=observations.SingleOrDefault(s=>s.Address==change.Address);
            writes.Add(new(change.Address,old,observed?.PhysicalFingerprint,observed?.Quantity??0,replacement));
        }
        return writes.AsReadOnly();
    }
}
