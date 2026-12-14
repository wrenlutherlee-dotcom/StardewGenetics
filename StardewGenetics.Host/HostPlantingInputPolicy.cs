namespace StardewGenetics.Host;

/// <summary>决定是否接管原版普通种子放置入口。</summary>
internal static class HostPlantingInputPolicy
{
    /// <summary>
    /// 仅接管具有明确遗传种子映射的普通种子。
    /// 一旦属于受管理种子，即使事务暂不可用也必须阻止原版绕过遗传绑定。
    /// </summary>
    internal static bool ShouldIntercept(bool isOrdinarySeed,bool hasExplicitSeedMapping)
        =>isOrdinarySeed&&hasExplicitSeedMapping;

    /// <summary>
    /// 被接管的 placementAction 必须向原版返回 false，避免 Utility.tryToPlaceItem 再扣一次种子。
    /// </summary>
    internal static bool VanillaPlacementResultForInterceptedAttempt=>false;
}
