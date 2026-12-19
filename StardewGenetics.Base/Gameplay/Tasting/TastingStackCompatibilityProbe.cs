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
/// 第三方动态 canStackWith 安全门禁（纯逻辑）：
/// 生产运行时通过 Harmony.GetPatchInfo 识别 Item.canStackWith 上的未知所有者补丁，并以未绑定克隆探针核对默认静态契约；
/// 任何无法确认的第三方动态堆叠规则都会关闭品鉴记录（不影响普通食用/Host 现有消耗）。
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
        foreach(var owner in patches.ForeignPatchOwners)
        {
            if(!IsAllowedPatchOwner(owner))
            {
                reason="stack.foreign_canstack_patch";
                return false;
            }
        }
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
