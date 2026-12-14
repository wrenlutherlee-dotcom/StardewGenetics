namespace StardewGenetics.Host;

/// <summary>确保物理槽位中的实体与联合遗传库存扫描结果一致。</summary>
internal static class HostInventoryAddressEvidence
{
    /// <summary>
    /// 空槽必须没有实体绑定且未出现在扫描结果中；非空槽必须具有遗传绑定并出现在扫描结果中。
    /// 未绑定物品/作物不得被当成空槽，否则恢复可能错误确认事务回滚或提交。
    /// </summary>
    internal static bool IsConsistent(bool containerExists,bool hasPhysicalItem,
        bool hasBinding,bool isObserved)
    {
        if(!containerExists)return false;
        if(!hasPhysicalItem)return !hasBinding&&!isObserved;
        return hasBinding&&isObserved;
    }
}
