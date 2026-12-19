using StardewValley;
using StardewValley.Objects;

namespace StardewGenetics.Host;

/// <summary>观察物品类型、品质及模组数据；不代表所有游戏内部状态。
/// excludeMaterialBinding=true 时排除遗传材料身份绑定，得到可跨拆分继承的稳定属性指纹。</summary>
internal static class SmapiItemFingerprint
{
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

    internal static string Compute(Item item,bool excludeMaterialBinding=false)
        =>HostStackContract.ComputeFingerprint(View(item),excludeMaterialBinding);
}
