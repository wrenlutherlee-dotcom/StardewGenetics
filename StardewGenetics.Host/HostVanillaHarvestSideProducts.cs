namespace StardewGenetics.Host;

/// <summary>原版 1.6 普通副产物抽样；调用方在主产量与 Grab 幸运抽样完成后调用。</summary>
internal static class HostVanillaHarvestSideProducts
{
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
