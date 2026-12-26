namespace StardewGenetics.Host;

/// <summary>判定原版普通物品交付任务是否命中 Host 可接管的受管物品扣料分支。</summary>
internal static class HostQuestDeliveryRules
{
    /// <summary>仅在非探测、任务未完成且 NPC、目标物品和数量都符合原版扣料条件时返回 true。</summary>
    internal static bool ShouldRoute(bool managed,bool probe,bool completed,bool npcIsVillager,
        string? npcName,string? targetName,string? offeredItemId,string? requestedItemId,int stack,int required)
        =>managed&&!probe&&!completed&&npcIsVillager&&required>0&&stack>=required&&
            !string.IsNullOrEmpty(npcName)&&string.Equals(npcName,targetName,StringComparison.Ordinal)&&
            !string.IsNullOrEmpty(offeredItemId)&&
            string.Equals(offeredItemId,requestedItemId,StringComparison.Ordinal);
}
