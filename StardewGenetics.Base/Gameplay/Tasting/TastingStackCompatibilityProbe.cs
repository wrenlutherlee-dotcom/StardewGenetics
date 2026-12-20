namespace StardewGenetics.Base;

/// <summary>`Item.canStackWith` 的 Harmony 补丁归属快照；仅 Host 已知前缀允许存在。</summary>
internal sealed record TastingStackPatchInfo(bool HostCanStackPrefixPresent,IReadOnlyList<string> ForeignPatchOwners);

/// <summary>未绑定克隆物品的运行时静态堆叠探针结果。</summary>
internal sealed record TastingStackCloneProbe(
    bool ClonesUnbound,
    bool FingerprintsStable,
    bool SameItemStackable,
    bool DifferentQualityRejected);

/// <summary>
/// Item.canStackWith 静态探针的纯逻辑校验：
/// 第三方 Harmony 补丁 owner 不再作为独占拒绝条件；生产运行时以权威材料身份、表型记录、实际消耗与堆叠等价指纹作为品鉴资格依据。
/// </summary>
internal static class TastingStackCompatibilityProbe
{
    internal const string HostModId="StardewGenetics.Host";

    internal static bool IsAllowedPatchOwner(string? owner)=>
        string.Equals(owner,HostModId,StringComparison.Ordinal);

    internal static bool CanConfirmStaticContract(TastingStackPatchInfo? patches,
        TastingStackCloneProbe? probe,out string? reason)
    {
        reason=null;
        if(patches==null||!patches.HostCanStackPrefixPresent)
        {
            reason="stack.host_patch_missing";
            return false;
        }
        if(patches.ForeignPatchOwners==null)
        {
            reason="stack.patch_owners_untrusted";
            return false;
        }
        // 其他模组的 Harmony 补丁可能只扩展堆叠展示或无关逻辑；不再仅凭 owner 拒绝合法品鉴。
        // 品鉴正确性由权威材料身份、食用前快照、表型记录、实际消耗证据与持久化校验保障。
        if(probe==null||!probe.ClonesUnbound||!probe.FingerprintsStable)
        {
            reason="stack.clone_probe_untrusted";
            return false;
        }
        if(!probe.SameItemStackable)
        {
            reason="stack.same_item_probe_failed";
            return false;
        }
        if(!probe.DifferentQualityRejected)
        {
            reason="stack.quality_probe_failed";
            return false;
        }
        return true;
    }
}
