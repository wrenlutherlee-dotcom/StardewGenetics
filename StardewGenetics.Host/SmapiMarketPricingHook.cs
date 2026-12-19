using HarmonyLib;
using StardewModdingAPI;
using StardewValley;
using Object=StardewValley.Object;

namespace StardewGenetics.Host;

/// <summary>
/// 原版最终售价读取层唯一 Harmony 后置补丁：只调用 Host 唯一价格计算回调，
/// 覆盖商店显示/支付/回购与出货箱结算/汇总；不修改 Item.Price、不写物品或持久化数据。
/// </summary>
internal static class SmapiMarketPricingHook
{
    private static Func<Item,int,int>? adjust;
    private static readonly Dictionary<Item,int> shippingPrices=new(ReferenceEqualityComparer.Instance);
    [ThreadStatic] private static bool bypass;
    internal static bool Installed {get;private set;}

    internal static void Install(Harmony harmony,Func<Item,int,int> adjustPrice)
    {
        ArgumentNullException.ThrowIfNull(harmony);
        adjust=adjustPrice??throw new ArgumentNullException(nameof(adjustPrice));
        var method=AccessTools.Method(typeof(Object),nameof(Object.sellToStorePrice),new[]{typeof(long)})
            ??throw new InvalidOperationException("Vanilla sell price method unavailable.");
        harmony.Patch(method,postfix:new HarmonyMethod(typeof(SmapiMarketPricingHook),nameof(SellToStorePricePostfix))
        {
            priority=Priority.Last
        });
        Installed=true;
    }

    internal static void Reset()
    {
        shippingPrices.Clear();
        bypass=false;
    }

    /// <summary>
    /// 夜间出货结算开始：保留同一夜间失败重试中已提交载荷的终价映射，
    /// 正常完成后的旧映射由 EndShippingSettlement/Reset 清理。
    /// </summary>
    internal static void BeginShippingSettlement()
    {
    }

    /// <summary>新一天开始且出货汇总已构造完成后释放临时载荷价格与引用，避免常驻价格查询开销。</summary>
    internal static void EndShippingSettlement()=>shippingPrices.Clear();

    /// <summary>
    /// 夜间出货临时载荷合并判定：未带价载荷保持原版；带价载荷仅在与另一带价载荷终价相同，
    /// 或两者均无遗传终价时允许原版 canStackWith/addToStack 合并；不同价或单侧带价时阻止合并。
    /// </summary>
    internal static bool CanMergeShippingPayloads(Item? left,Item? right)
    {
        int? leftPrice=null,rightPrice=null;
        if(shippingPrices.Count>0)
        {
            if(left!=null&&shippingPrices.TryGetValue(left,out int leftValue))leftPrice=leftValue;
            if(right!=null&&shippingPrices.TryGetValue(right,out int rightValue))rightPrice=rightValue;
        }
        return HostMarketPricing.CanShareShippingPrice(leftPrice,rightPrice);
    }

    internal static bool TryRegisterShippingPayload(Item? payload,int finalUnitPrice)
    {
        if(payload==null||finalUnitPrice<=0)return false;
        shippingPrices[payload]=finalUnitPrice;
        return true;
    }

    /// <summary>绕过遗传后置补丁读取原版最终售价，仅供夜间出货结算一次性预计算使用。</summary>
    internal static int GetVanillaSellToStorePrice(Object item)
    {
        bool previous=bypass;
        bypass=true;
        try{return item.sellToStorePrice(-1L);}
        finally{bypass=previous;}
    }

    private static void SellToStorePricePostfix(Object __instance,ref int __result)
    {
        if(bypass||__instance==null||__result<=0)return;
        if(shippingPrices.Count>0&&shippingPrices.TryGetValue(__instance,out int stored))
        {
            __result=stored;
            return;
        }
        if(!Context.IsMainPlayer||!Context.IsWorldReady||Context.ScreenId!=0)return;
        var callback=adjust;
        if(callback!=null)__result=callback(__instance,__result);
    }
}
