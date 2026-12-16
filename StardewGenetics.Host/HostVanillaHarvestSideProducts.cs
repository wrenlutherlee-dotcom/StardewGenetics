namespace StardewGenetics.Host;

/// <summary>原版 1.6 普通副产物抽样；调用方在主产量与 Grab 幸运抽样完成后调用。</summary>
internal static class HostVanillaHarvestSideProducts
{
    /// <summary>原版向日葵的额外数量实际为种子，不是额外花朵。
    /// 遗传田间繁殖仅交付已形成的周期子代，因此主产物固定为首件花朵。</summary>
    internal static int PrimaryQuantity(string harvestId,int rolledQuantity)
        =>harvestId=="421"?1:rolledQuantity;

    internal static string? Roll(string harvestId,Func<double> next)
    {
        ArgumentNullException.ThrowIfNull(next);
        return harvestId switch
        {
            "262"=>next()<0.4?"(O)178":null,
            "771"=>next()<0.1?"(O)770":null,
            _=>null
        };
    }
}

 
/// <summary>原版幸运翻倍仅属于 Grab 分支；镰刀和强制镰刀不消耗此随机数。</summary>
internal static class HostVanillaHarvestLuck
{
    internal static bool ShouldDouble(bool scytheRoute,double chance,Func<double> next)
        =>!scytheRoute&&next()<chance;
}
