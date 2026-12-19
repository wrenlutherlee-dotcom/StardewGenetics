namespace StardewGenetics.Host;

/// <summary>决定是否接管原版普通种子放置入口。</summary>
internal static class HostPlantingInputPolicy
{
    /// <summary>
    /// 仅接管具有明确遗传种子映射的普通种子。
    /// 一旦属于受管理种子，即使事务暂不可用也必须阻止原版绕过遗传绑定。
    /// </summary>
    internal static bool ShouldIntercept(bool isOrdinarySeed,bool hasExplicitSeedMapping,
        bool hasGeneticBinding,bool ordinaryHostAvailable)
        =>isOrdinarySeed&&(hasGeneticBinding||(hasExplicitSeedMapping&&ordinaryHostAvailable));

    /// <summary>Legacy overload: mapping-only decision for callers without binding/host state.</summary>
    internal static bool ShouldIntercept(bool isOrdinarySeed,bool hasExplicitSeedMapping)
        =>ShouldIntercept(isOrdinarySeed,hasExplicitSeedMapping,false,true);

    /// <summary>
    /// 被接管的 placementAction 必须向原版返回 false，避免 Utility.tryToPlaceItem 再扣一次种子。
    /// </summary>
    internal static bool VanillaPlacementResultForInterceptedAttempt=>false;

    /// <summary>将原版 placementAction 的像素坐标转换为瓦片坐标；拒绝负坐标。</summary>
    internal static bool TryGetTileCoordinates(int pixelX,int pixelY,out int tileX,out int tileY)
    {
        tileX=0;
        tileY=0;
        if(pixelX<0||pixelY<0)return false;
        tileX=pixelX/64;
        tileY=pixelY/64;
        return true;
    }
}
