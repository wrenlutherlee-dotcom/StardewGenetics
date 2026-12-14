using StardewValley;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Engineering;
using StardewGenetics.Core.Integration;
using System.Globalization;

namespace StardewGenetics.Host;

/// <summary>仅观察指定玩家背包；不声称覆盖箱子、机器或其他玩家。</summary>
internal sealed record SmapiUnboundItemCandidate(
    Item Item,string QualifiedItemId,string SpeciesId,int Quantity,
    InventoryAddress Address,string PhysicalFingerprint);

internal sealed record SmapiUnboundItemDiscovery(
    IReadOnlyList<SmapiUnboundItemCandidate> Candidates,
    IReadOnlyList<InventoryScanIssue> Issues);

internal static class SmapiInventoryScanner
{
    internal const string AdapterId="stardew.inventory";
    internal static InventoryScanResult ScanPlayer(Farmer player,string saveId,long revision,
        Func<string,TrackedMaterial?> find)
    {
        var observed=new List<ObservedInventorySlot>();
        var container="player:"+player.UniqueMultiplayerID.ToString(CultureInfo.InvariantCulture);
        for(int i=0;i<player.Items.Count;i++)
        {
            var item=player.Items[i];
            if(item==null)continue;
            var raw=item.modData.TryGetValue(SmapiMaterialBinding.Key,out var value)?value:null;
            observed.Add(new(new(AdapterId,container,i.ToString(CultureInfo.InvariantCulture)),raw,item.Stack));
        }
        return InventoryScan.Scan(AdapterId,revision,saveId,observed,find);
    }

    /// <summary>
    /// 先验证背包内全部已绑定材料，再发现显式映射的未绑定物品。
    /// 返回的 Item 引用仅用于本次主线程调用；提交前必须重新扫描并复核指纹。
    /// </summary>
    internal static SmapiUnboundItemDiscovery DiscoverUnboundPlayer(
        Farmer player,string saveId,long revision,SpeciesBindings bindings,
        Func<string,TrackedMaterial?> find,Func<string,bool> speciesExists,
        CarrierService? carriers=null)
    {
        if(!StardewModdingAPI.Context.IsMainPlayer||
            !ReferenceEquals(player,StardewValley.Game1.player))
            return new(Array.Empty<SmapiUnboundItemCandidate>(),
                new[]{new InventoryScanIssue(
                    new(AdapterId,"player:unavailable","0"),"not-main-player")});

        var container=SmapiItemContainer.Player(player,bindings);
        var observations=container.Read();
        var bound=InventoryScan.Scan(AdapterId,revision,saveId,observations,find,carriers);
        if(bound.Snapshot==null)
            return new(Array.Empty<SmapiUnboundItemCandidate>(),bound.Issues);

        var discovery=InventoryScan.DiscoverUnbound(AdapterId,observations,speciesExists);
        if(discovery.Issues.Count>0)
            return new(Array.Empty<SmapiUnboundItemCandidate>(),discovery.Issues);

        var candidates=new List<SmapiUnboundItemCandidate>();
        foreach(var candidate in discovery.Candidates)
        {
            if(!int.TryParse(candidate.Address.SlotId,NumberStyles.None,
                CultureInfo.InvariantCulture,out var index)||
                index<0||index>=player.Items.Count)
                return new(Array.Empty<SmapiUnboundItemCandidate>(),
                    new[]{new InventoryScanIssue(candidate.Address,"slot-unavailable")});

            var item=player.Items[index];
            // 只保留当前观察中仍处于原槽位、数量及指纹一致的实体引用。
            if(item==null||item.Stack!=candidate.Quantity||
                SmapiItemFingerprint.Compute(item)!=candidate.PhysicalFingerprint)
                return new(Array.Empty<SmapiUnboundItemCandidate>(),
                    new[]{new InventoryScanIssue(candidate.Address,"slot-changed")});

            candidates.Add(new(item,item.QualifiedItemId,candidate.SpeciesId,
                candidate.Quantity,candidate.Address,candidate.PhysicalFingerprint));
        }
        return new(candidates.AsReadOnly(),Array.Empty<InventoryScanIssue>());
    }
}
