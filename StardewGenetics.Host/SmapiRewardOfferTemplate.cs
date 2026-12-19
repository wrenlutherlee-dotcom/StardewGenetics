using StardewValley.ItemTypeDefinitions;
using SObject=StardewValley.Object;

namespace StardewGenetics.Host;

/// <summary>
/// B8.3 奖励种子纯文本预览与运行时模板核对；仅用于普通 Object 种子，
/// 允许在完整规划成功前避免构造 Object（从而避免无谓消费 Game1.random）。
/// </summary>
internal static class SmapiRewardOfferTemplate
{
    internal const string PlainObjectRuntimeType="StardewValley.Object";
    internal const int SeedCategory=-74;

    /// <summary>按原版普通 Object.maximumStackSize 规则计算最大堆叠，不构造物品实例。</summary>
    internal static int GetPlainObjectMaximumStack(ParsedItemData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return data.QualifiedItemId is "(O)79" or "(O)842" or "(O)911" || data.Category==-22 ? 1 : 999;
    }

    /// <summary>从已解析物品数据构造普通种子预览视图，字段与运行时普通 Object 模板一致。</summary>
    internal static HostStackView CreatePlainObjectView(ParsedItemData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return new HostStackView(true,PlainObjectRuntimeType,data.QualifiedItemId??string.Empty,
            data.InternalName??string.Empty,0,null,string.Empty,GetPlainObjectMaximumStack(data),
            Array.Empty<KeyValuePair<string,string>>());
    }

    /// <summary>核对运行时构造的模板确为与纯文本预览一致的普通种子 Object，无附加颜色/配方/特殊标志。</summary>
    internal static bool MatchesRuntimeTemplate(SObject? item,ParsedItemData? data,HostStackView? expectedView,
        int expectedStack)
    {
        if(item==null||data==null||expectedView==null||expectedStack<=0)return false;
        if(item.GetType()!=typeof(SObject)||item.bigCraftable.Value||item.Quality!=0||
            item.modData.Length!=0||item.IsRecipe||item.specialItem||item.SetFlagOnPickup!=null||
            item.Category!=SeedCategory||item.Category!=data.Category||
            item.QualifiedItemId!=data.QualifiedItemId||item.Stack!=expectedStack||
            item.Stack>expectedView.MaximumStackSize||expectedView.MaximumStackSize<=1)
            return false;
        var actual=SmapiItemFingerprint.View(item);
        return actual.Supported&&string.Equals(actual.RuntimeType,expectedView.RuntimeType,
                StringComparison.Ordinal)&&
            string.Equals(actual.QualifiedItemId,expectedView.QualifiedItemId,StringComparison.Ordinal)&&
            string.Equals(actual.Name,expectedView.Name,StringComparison.Ordinal)&&
            actual.Quality==expectedView.Quality&&actual.Color==expectedView.Color&&
            string.Equals(actual.OrderData,expectedView.OrderData,StringComparison.Ordinal)&&
            actual.MaximumStackSize==expectedView.MaximumStackSize&&
            actual.ModData.Count==expectedView.ModData.Count;
    }
}
