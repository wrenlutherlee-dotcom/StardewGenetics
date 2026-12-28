using System.Runtime.CompilerServices;
using StardewValley;
using StardewValley.Objects;

namespace StardewGenetics.Host;

/// <summary>观察物品类型、品质及模组数据；不代表所有游戏内部状态。
/// excludeMaterialBinding=true 时排除遗传材料身份绑定，得到可跨拆分继承的稳定属性指纹。</summary>
internal static class SmapiItemFingerprint
{
    private sealed class CachedFingerprint
    {
        internal HostStackView? View;
        internal string? All;
        internal string? Excluded;
    }
    private static readonly ConditionalWeakTable<Item,CachedFingerprint> Cache=new();

    internal static HostStackView View(Item item)
    {
        ArgumentNullException.ThrowIfNull(item);
        bool supported=item.GetType()==typeof(StardewValley.Object)||item.GetType()==typeof(ColoredObject);
        var pairs=item.modData.Pairs
            .Select(pair=>new KeyValuePair<string,string>(pair.Key,pair.Value)).ToArray();
        return new HostStackView(
            supported,
            item.GetType().FullName??item.GetType().Name,
            item.QualifiedItemId??string.Empty,
            item.Name??string.Empty,
            item is StardewValley.Object obj?obj.Quality:0,
            item is ColoredObject colored?colored.color.Value.PackedValue:(uint?)null,
            item is StardewValley.Object value?value.orderData.Value??string.Empty:string.Empty,
            item.maximumStackSize(),
            pairs);
    }

    /// <summary>
    /// 计算稳定物品指纹；按物品实例缓存并在每次复用时逐项核对视图字段与全部模组数据，
    /// 任一字段变化都会重算，重复扫描同一地面掉落或背包物品时避免反复分配、排序与摘要计算。
    /// </summary>
    internal static string Compute(Item item,bool excludeMaterialBinding=false)
    {
        ArgumentNullException.ThrowIfNull(item);
        var cached=Cache.GetValue(item,static _=>new CachedFingerprint());
        var view=cached.View;
        if(view==null||!SameView(item,view))
        {
            view=View(item);
            cached.View=view;
            cached.All=null;
            cached.Excluded=null;
        }
        if(excludeMaterialBinding)
            return cached.Excluded??=HostStackContract.ComputeFingerprint(view,true);
        return cached.All??=HostStackContract.ComputeFingerprint(view,false);
    }

    private static bool SameView(Item item,HostStackView view)
    {
        bool supported=item.GetType()==typeof(StardewValley.Object)||item.GetType()==typeof(ColoredObject);
        if(view.Supported!=supported)return false;
        var type=item.GetType();
        if(!string.Equals(view.RuntimeType,type.FullName??type.Name,StringComparison.Ordinal)||
            !string.Equals(view.QualifiedItemId,item.QualifiedItemId??string.Empty,StringComparison.Ordinal)||
            !string.Equals(view.Name,item.Name??string.Empty,StringComparison.Ordinal)||
            view.Quality!=(item is StardewValley.Object obj?obj.Quality:0)||
            view.Color!=(item is ColoredObject colored?colored.color.Value.PackedValue:(uint?)null)||
            !string.Equals(view.OrderData,
                item is StardewValley.Object value?value.orderData.Value??string.Empty:string.Empty,
                StringComparison.Ordinal)||
            view.MaximumStackSize!=item.maximumStackSize())return false;
        int index=0;
        foreach(var pair in item.modData.Pairs)
        {
            if(index>=view.ModData.Count)return false;
            var expected=view.ModData[index++];
            if(!string.Equals(expected.Key,pair.Key,StringComparison.Ordinal)||
                !string.Equals(expected.Value,pair.Value,StringComparison.Ordinal))return false;
        }
        return index==view.ModData.Count;
    }
}
