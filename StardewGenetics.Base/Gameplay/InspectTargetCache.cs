using System.Security.Cryptography;
using System.Text;

namespace StardewGenetics.Base;

/// <summary>悬停物品稳定显示签名；只用于判断界面缓存是否过期，不参与遗传权威判断。</summary>
internal static class InspectItemSignature
{
    internal static string Compute(string? qualifiedItemId,int stack,int quality,uint? color,
        IEnumerable<KeyValuePair<string,string>>? modData)
    {
        var builder=new StringBuilder();
        builder.Append(qualifiedItemId??string.Empty).Append('\u001f')
            .Append(stack.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append('\u001f')
            .Append(quality.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append('\u001f')
            .Append(color.HasValue?color.Value.ToString("X8",System.Globalization.CultureInfo.InvariantCulture):"-")
            .Append('\u001f');
        if(modData!=null)
        {
            foreach(var pair in modData.OrderBy(pair=>pair.Key,StringComparer.Ordinal))
                builder.Append(pair.Key.Length.ToString(System.Globalization.CultureInfo.InvariantCulture))
                    .Append(':').Append(pair.Key).Append('=')
                    .Append((pair.Value??string.Empty).Length.ToString(System.Globalization.CultureInfo.InvariantCulture))
                    .Append(':').Append(pair.Value??string.Empty).Append('\u001e');
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString())));
    }
}

/// <summary>最近悬停实体引用跟踪；按游戏节拍过期，避免跨界面或读档继续引用旧实体。</summary>
internal sealed class HoverTracker
{
    private readonly Func<long> clock;
    private long tick;
    private object? entity;
    private (int X,int Y)? pointer;

    internal HoverTracker(Func<long>? clock=null)=>this.clock=clock??(()=>Environment.TickCount64);

    internal void Set(object? value)
    {
        if(value==null)return;
        entity=value;
        tick=clock();
        pointer=null;
    }

    /// <summary>记录真实绘制时指针坐标，防止移出物品后仍检视旧目标。</summary>
    internal void Set(object? value,int x,int y)
    {
        if(value==null)return;
        Set(value);
        pointer=(x,y);
    }

    internal object? RecentAt(int x,int y,long maximumAgeTicks=1)
    {
        var recent=Recent(maximumAgeTicks);
        return pointer is { } current&&current.X==x&&current.Y==y?recent:null;
    }

    internal void Clear()
    {
        entity=null;
        pointer=null;
        tick=0;
    }

    /// <summary>返回仍在最大节拍有效期内的最近悬停实体；过期或时钟回退时清除并返回 null。</summary>
    internal object? Recent(long maximumAgeTicks=60)
    {
        if(entity==null)return null;
        long now=clock();
        long age=now-tick;
        if(age<0||age>maximumAgeTicks)
        {
            Clear();
            return null;
        }
        return entity;
    }
}

/// <summary>悬停详情缓存：同时校验物品签名、宿主检查代次与共享状态版本，任一变化即失效。</summary>
internal sealed class InspectCache<TKey> where TKey:class
{
    private sealed record Entry(string Signature,long HostRevision,long StateVersion,string? Suffix);
    private readonly Dictionary<TKey,Entry> entries=new(ReferenceEqualityComparer.Instance);

    internal int Count=>entries.Count;

    internal bool TryGet(TKey key,string signature,long hostRevision,long stateVersion,out string? suffix)
    {
        suffix=null;
        if(!entries.TryGetValue(key,out var entry))return false;
        if(!string.Equals(entry.Signature,signature,StringComparison.Ordinal)||
            entry.HostRevision!=hostRevision||entry.StateVersion!=stateVersion)
        {
            entries.Remove(key);
            return false;
        }
        suffix=entry.Suffix;
        return true;
    }

    internal void Set(TKey key,string signature,long hostRevision,long stateVersion,string? suffix)=>
        entries[key]=new(signature,hostRevision,stateVersion,suffix);

    internal void Clear()=>entries.Clear();
}

/// <summary>判断最近悬停物品是否仍存在于当前可见容器/手持位置。</summary>
internal static class InventoryInspectTarget
{
    internal static bool IsInventoryMenu(bool isInventoryPage,bool isGameMenu,int currentTab,int inventoryTab)=>
        isInventoryPage||(isGameMenu&&currentTab==inventoryTab);

    internal static TItem? Select<TItem>(bool inventoryMenuOpen,TItem? hoveredSlotItem,
        Func<TItem,bool>? isLiveInventoryItem) where TItem:class
    {
        if(!inventoryMenuOpen||hoveredSlotItem==null)return null;
        return isLiveInventoryItem==null||isLiveInventoryItem(hoveredSlotItem)?hoveredSlotItem:null;
    }
}

internal static class LiveInspectTarget
{
    internal static bool IsLiveItem<TItem>(TItem? target,IEnumerable<TItem?>? playerSlots,TItem? cursor,TItem? current,
        IEnumerable<IEnumerable<TItem?>?>? extraLists) where TItem:class
    {
        if(target==null)return false;
        if(ReferenceEquals(cursor,target)||ReferenceEquals(current,target))return true;
        if(playerSlots!=null&&playerSlots.Any(item=>ReferenceEquals(item,target)))return true;
        if(extraLists!=null)
        {
            foreach(var list in extraLists)
                if(list!=null&&list.Any(item=>ReferenceEquals(item,target)))return true;
        }
        return false;
    }
}
