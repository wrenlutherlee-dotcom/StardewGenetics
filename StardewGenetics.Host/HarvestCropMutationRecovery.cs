namespace StardewGenetics.Host;

/// <summary>跨读档时允许执行的收获 Crop 恢复方向。</summary>
internal enum HarvestCropRecoveryAction
{
    CompleteCommitted,
    RollbackUncommitted
}

/// <summary>只根据持久化标记与实体前后态分类；不直接修改游戏对象。</summary>
internal static class HarvestCropMutationRecovery
{
    /// <summary>严格确认标记属于当前事务，并判断提交清理或回滚是否安全。</summary>
    internal static bool TryClassify(HarvestCropMutationMarker marker,string saveId,
        string transactionId,string materialId,long cycle,bool checkpointCommitted,
        HarvestCropStateSnapshot actual,IReadOnlyDictionary<string,string> actualModData,
        string markerRaw,out HarvestCropRecoveryAction action)
    {
        action=default;
        if(!HarvestCropMutationMarkerCodec.IsValid(marker)||
            marker.SaveId!=saveId||marker.TransactionId!=transactionId||
            marker.MaterialId!=materialId||marker.Cycle!=cycle||
            !HarvestCropMutationMarkerCodec.IsValid(actual)||
            actualModData==null||string.IsNullOrEmpty(markerRaw)||
            !MatchesOriginalModDataPlusMarker(marker,actualModData,markerRaw))
            return false;

        if(!MatchesAllowedMutationState(marker,actual))return false;

        if(checkpointCommitted)
        {
            if(!HarvestCropMutationMarkerCodec.MatchesTarget(marker,
                actual.FullyGrown,actual.DayOfCurrentPhase,actual.CurrentPhase))
                return false;
            action=HarvestCropRecoveryAction.CompleteCommitted;
            return true;
        }

        if(marker.Phase is not ("prepared" or "applied"))return false;
        action=HarvestCropRecoveryAction.RollbackUncommitted;
        return true;
    }

    /// <summary>
    /// 实体标记已被清理但独立日志仍保留时，按日志前态与目标态验证未标记实体。
    /// 仅允许本事务 Crop 字段处于前态/目标态，且所有 ModData 必须仍与前态完全一致。
    /// </summary>
    internal static bool TryClassifyWithoutPhysicalMarker(
        HarvestCropMutationMarker marker,bool checkpointCommitted,
        HarvestCropStateSnapshot actual,out HarvestCropRecoveryAction action)
    {
        action=default;
        if(!HarvestCropMutationMarkerCodec.IsValid(marker)||
            !HarvestCropMutationMarkerCodec.IsValid(actual)||
            !actual.ModData.SequenceEqual(marker.Before.ModData))
            return false;

        if(!MatchesAllowedMutationState(marker,actual))return false;

        if(checkpointCommitted)
        {
            if(!HarvestCropMutationMarkerCodec.MatchesTarget(marker,
                actual.FullyGrown,actual.DayOfCurrentPhase,actual.CurrentPhase))
                return false;
            action=HarvestCropRecoveryAction.CompleteCommitted;
            return true;
        }

        action=HarvestCropRecoveryAction.RollbackUncommitted;
        return true;
    }

    /// <summary>
    /// 校验本实现实际执行的有序写入：先修改 FullyGrown，再修改 DayOfCurrentPhase。
    /// 不接受把两个独立字段任意交叉组合出来的伪中间态。
    /// </summary>
    private static bool MatchesAllowedMutationState(
        HarvestCropMutationMarker marker,HarvestCropStateSnapshot actual)
    {
        if(!HarvestCropMutationMarkerCodec.IsValid(marker)||
            !HarvestCropMutationMarkerCodec.IsValid(actual)||
            !actual.ModData.SequenceEqual(marker.Before.ModData))
            return false;

        bool before=HarvestCropMutationMarkerCodec.MatchesBefore(marker,actual);
        bool afterFirstWrite=
            actual.FullyGrown==marker.TargetFullyGrown&&
            actual.DayOfCurrentPhase==marker.Before.DayOfCurrentPhase&&
            actual.CurrentPhase==marker.Before.CurrentPhase;
        bool target=HarvestCropMutationMarkerCodec.MatchesTarget(
            marker with {Phase="applied"},actual.FullyGrown,
            actual.DayOfCurrentPhase,actual.CurrentPhase);
        return before||afterFirstWrite||target;
    }

    /// <summary>仅为仍存在且带有精确事务标记的再生植株生成回滚快照；不重建已移除植株。</summary>
    internal static HarvestCropStateSnapshot? PlanRegrowingRollback(
        HostHarvestMutationEvidence evidence,string saveId,string materialId,long cycle,
        HarvestCropStateSnapshot actual,IReadOnlyDictionary<string,string> actualModData)
    {
        if(evidence==null||!evidence.Regrows||string.IsNullOrWhiteSpace(evidence.LocationName)||
            !HarvestCropMutationMarkerCodec.TryDecode(evidence.MarkerRaw,saveId,
                evidence.TransactionId,materialId,cycle,out var marker)||marker==null||
            !TryClassify(marker,saveId,evidence.TransactionId,materialId,cycle,false,
                actual,actualModData,evidence.MarkerRaw,out var action)||
            action!=HarvestCropRecoveryAction.RollbackUncommitted)return null;
        return marker.Before;
    }

    private static bool MatchesOriginalModDataPlusMarker(
        HarvestCropMutationMarker marker,IReadOnlyDictionary<string,string> actual,
        string markerRaw)
    {
        if(actual.Count!=marker.Before.ModData.Count+1||
            !actual.TryGetValue(HarvestCropMutationMarkerCodec.Key,out var raw)||
            raw!=markerRaw)return false;
        return marker.Before.ModData.All(entry=>
            actual.TryGetValue(entry.Key,out var value)&&value==entry.Value);
    }
}
