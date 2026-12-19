namespace StardewGenetics.Host;

/// <summary>
/// 田间取苗的纯逻辑规则：区分“移除前仍指向同一植株”的证明与“移除后允许向目标空槽写入实验植株”的谓词。
/// 移除动作会先将土壤作物槽清空，因此写入谓词必须接受原始作物仍存在或已被本次取苗清空两种状态，
/// 同时继续拒绝其他作物、位置变化、绑定变化、目标槽占用或绑定不一致，避免把移除后的正常状态误判为事务失败。
/// </summary>
internal static class HostBreedingUprootRules
{
    /// <summary>移除前证明：玩家仍为当前主机主玩家、所在地图正确、土壤仍指向原作物、种子索引与遗传绑定未变化且目标槽为空。</summary>
    internal static bool IsCurrentPlant(bool isMainPlayer,bool samePlayer,bool currentLocationMatches,
        bool playerLocationMatches,bool hasSaveId,bool hasMaterialId,bool siteMatches,
        bool cropIsExactOriginal,bool seedMatches,bool bindingMatches,bool targetSlotValid,
        bool targetSlotEmpty)
    {
        if(!CommonReady(isMainPlayer,samePlayer,currentLocationMatches,playerLocationMatches,hasSaveId,
               hasMaterialId,siteMatches,cropIsExactOriginal,seedMatches,bindingMatches,targetSlotValid,
               targetSlotEmpty))
            return false;
        return cropIsExactOriginal;
    }

    /// <summary>
    /// 移除并写入目标槽前的证明：除允许原作物槽已被本次取苗清空（<paramref name="cropIsNull"/> 为 true）外，
    /// 其余玩家、当前地图、土壤槽位、种子索引、遗传绑定、目标槽有效性与空槽条件必须保持成立。
    /// 若土壤上出现其他作物（既非空也非原作物）仍返回 false，禁止覆盖或写入不确定目标。
    /// </summary>
    internal static bool CanWriteOutput(bool isMainPlayer,bool samePlayer,bool currentLocationMatches,
        bool playerLocationMatches,bool hasSaveId,bool hasMaterialId,bool siteMatches,
        bool cropIsNull,bool cropIsExactOriginal,bool seedMatches,bool bindingMatches,
        bool targetSlotValid,bool targetSlotEmpty)
    {
        // “已清空”与“仍为原作物”互斥；两者同时为真或同时为假都属于不可证明状态。
        if(cropIsNull==cropIsExactOriginal)return false;
        return CommonReady(isMainPlayer,samePlayer,currentLocationMatches,playerLocationMatches,hasSaveId,
            hasMaterialId,siteMatches,true,seedMatches,bindingMatches,targetSlotValid,targetSlotEmpty);
    }

    private static bool CommonReady(bool isMainPlayer,bool samePlayer,bool currentLocationMatches,
        bool playerLocationMatches,bool hasSaveId,bool hasMaterialId,bool siteMatches,bool cropPresent,
        bool seedMatches,bool bindingMatches,bool targetSlotValid,bool targetSlotEmpty)=>
        isMainPlayer&&samePlayer&&currentLocationMatches&&playerLocationMatches&&hasSaveId&&
        hasMaterialId&&siteMatches&&cropPresent&&seedMatches&&bindingMatches&&targetSlotValid&&
        targetSlotEmpty;
}
