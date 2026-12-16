using StardewModdingAPI;
using StardewValley;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>主/客机对玩家背包槽位的原始只读观察（绑定、数量与物理指纹），不做生命周期解析，
/// 不修改任何物品；仅用于受控授权验证与 Host 独立裁决，不授予写权限。</summary>
internal static class SmapiRemoteSlotObservation
{
    /// <summary>主机侧：读取目标在线玩家当前背包全部槽位；两次采样一致才返回，无法观察返回 null。
    /// 新拆分材料在 Core 提交前尚不存在于生命周期，故这里只做原始读取。</summary>
    internal static IReadOnlyList<RemoteSlotExpectation>? ReadHost(long actor)
    {
        var player=SmapiRemoteInventoryObservation.Resolve(actor);
        if(player==null)return null;
        var first=Capture(player);
        if(first==null)return null;
        var second=Capture(player);
        return second!=null&&first.SequenceEqual(second)?first:null;
    }

    /// <summary>客机侧：读取本机玩家指定槽位，用于核对授权前态；读取失败返回 null。</summary>
    internal static IReadOnlyList<RemoteSlotExpectation>? ReadClient(Farmer player,IReadOnlyList<int> indices)
    {
        if(player==null||indices==null||Context.ScreenId!=0||!Context.IsWorldReady)return null;
        var items=player.Items;
        if(items==null)return null;
        var slots=new List<RemoteSlotExpectation>(indices.Count);
        foreach(var index in indices)
        {
            if(index<0||index>=items.Count||index>=RemoteInventoryView.MaxSlots)return null;
            var item=items[index];
            slots.Add(item==null?new(index,null,0,null):new(index,
                item.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw)?raw:null,
                item.Stack,SmapiItemFingerprint.Compute(item),SmapiItemFingerprint.Compute(item,true)));
        }
        return slots.AsReadOnly();
    }

    private static IReadOnlyList<RemoteSlotExpectation>? Capture(Farmer player)
    {
        var items=player.Items;
        if(items==null||items.Count is <1 or >RemoteInventoryView.MaxSlots)return null;
        int count=items.Count;
        var slots=new RemoteSlotExpectation[count];
        for(int i=0;i<count;i++)
        {
            var item=items[i];
            slots[i]=item==null?new(i,null,0,null):new(i,
                item.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw)?raw:null,
                item.Stack,SmapiItemFingerprint.Compute(item),SmapiItemFingerprint.Compute(item,true));
        }
        if(!ReferenceEquals(items,player.Items)||count!=items.Count)return null;
        return slots;
    }
}
