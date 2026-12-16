using StardewModdingAPI;
using StardewValley;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>只读解析主机观察到的在线 Farmer；不修改全局玩家/地图，不取得远端写权限。</summary>
internal static class SmapiRemoteInventoryObservation
{
    internal static Farmer? Resolve(long actor)
    {
        if(!Context.IsMainPlayer||!Context.IsWorldReady||Context.ScreenId!=0||
            Game1.player==null||Game1.MasterPlayer==null||actor==Game1.player.UniqueMultiplayerID)
            return null;
        var candidates=Game1.getOnlineFarmers().Where(f=>f!=null&&f.UniqueMultiplayerID==actor).ToArray();
        return candidates.Length==1&&!ReferenceEquals(candidates[0],Game1.player)&&
            candidates[0].currentLocation!=null?candidates[0]:null;
    }

    private static RemoteInventoryFrame? Capture(Farmer player,SpeciesBindings bindings)
    {
        var items=player.Items;
        var location=player.currentLocation;
        // 1.6 Inventory.Count 包含 null 槽，未填充至 Farmer.MaxItems 时不是完整背包。
        if(items==null||location==null||items.Count!=player.MaxItems||
            items.Count is <1 or >RemoteInventoryView.MaxSlots)return null;
        int count=items.Count;
        var slots=new RemoteInventorySlot[count];
        string container=HostRemoteInventoryObservation.ContainerId(player.UniqueMultiplayerID);
        for(int i=0;i<count;i++)
        {
            var item=items[i];
            slots[i]=new(item,item==null?null:SmapiItemContainer.ObserveItem(
                new(SmapiInventoryScanner.AdapterId,container,
                    i.ToString(System.Globalization.CultureInfo.InvariantCulture)),item,bindings));
        }
        if(!ReferenceEquals(items,player.Items)||!ReferenceEquals(location,player.currentLocation)||
            count!=items.Count||count!=player.MaxItems)return null;
        return new(player.UniqueMultiplayerID,player,items,location,Array.AsReadOnly(slots));
    }

    // 只读取在线玩家背包；无法观察的玩家不能省略。两次读取比较真实引用和指纹，
    // 仅证明当前主线程观察没有漂移，不证明远端副本已经完全同步。
    internal static IReadOnlyList<RemoteInventoryFrame>? CaptureOnline(long actor,SpeciesBindings bindings)
    {
        var remote=Resolve(actor);
        if(remote==null)return null;
        var players=Game1.getOnlineFarmers().ToArray();
        if(players.Length==0||!players.Any(p=>ReferenceEquals(p,remote))||
            !players.Any(p=>ReferenceEquals(p,Game1.player)))return null;
        var first=new List<RemoteInventoryFrame>();
        foreach(var player in players)
        {
            if(player==null||Capture(player,bindings) is not { } frame)return null;
            first.Add(frame);
        }
        var current=Game1.getOnlineFarmers().ToArray();
        if(current.Length!=players.Length||players.Any(p=>!current.Any(c=>ReferenceEquals(c,p)))||
            !ReferenceEquals(remote,Resolve(actor)))return null;
        for(int i=0;i<players.Length;i++)
            if(Capture(players[i],bindings) is not { } next||
                !HostRemoteInventoryObservation.SameObservation(first[i],next))return null;
        return first.AsReadOnly();
    }
}
