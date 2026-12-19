using System.Globalization;
using StardewValley;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>
/// 奖励发放事务提交后的原版入库回执等价反馈：按槽位补发 OnItemReceived/任务进度/HUD 侧效应。
/// 仅在联合事务已提交后调用；各段异常相互隔离，不回滚已提交事务。
/// </summary>
internal static class SmapiRewardReceiptFeedback
{
    internal static void Apply(Farmer player,Item? template,string qualifiedItemId,int totalQuantity,
        IEnumerable<(InventoryAddress Address,int TransferredQuantity,bool Merge)> allocations)
    {
        if(player==null||template==null||totalQuantity<=0||allocations==null)return;
        try
        {
            foreach(var allocation in allocations)
            {
                if(allocation.TransferredQuantity<=0||allocation.Address==null)continue;
                if(!int.TryParse(allocation.Address.SlotId,NumberStyles.None,CultureInfo.InvariantCulture,
                        out int slot)||slot<0||slot>=player.Items.Count)continue;
                var actual=player.Items[slot];
                if(actual==null||actual.QualifiedItemId!=qualifiedItemId)continue;
                try
                {
                    if(allocation.Merge)
                    {
                        // 合并路径仅需一个未被标记为已入库的来源物品参数，实际接收统计使用槽位物品；
                        // 直接复用已构造模板，避免 getOne() 触发额外 Object 构造及全局随机消耗。
                        player.OnItemReceived(template,allocation.TransferredQuantity,actual,true);
                    }
                    else
                    {
                        player.OnItemReceived(actual,allocation.TransferredQuantity,null,true);
                    }
                }
                catch{}
            }
        }
        catch{}
        try{player.ShowItemReceivedHudMessageIfNeeded(template,totalQuantity);}
        catch{}
    }
}
