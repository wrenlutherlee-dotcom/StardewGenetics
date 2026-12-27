using StardewGenetics.Core.Contracts;

namespace StardewGenetics.Host;

/// <summary>
/// 官方 Base 与 Host 之间的内部加载迁移协调门：Host 迁移候选保持不可写，待 Base 完成品种/图鉴键
/// 迁移后确认，或任一侧失败时关闭候选会话。不属于第三方公共 API。
/// </summary>
internal static class HostDefinitionMigrationGate
{
    private static string? saveId;
    private static Action<bool>? completion;
    private static string? evidenceSaveId;
    private static IReadOnlyList<GeneticRecord> evidence=Array.Empty<GeneticRecord>();

    /// <summary>
    /// 记录本存档当前已加载/已迁移的真实材料只读快照，仅供同进程 Base 旧图鉴键迁移引用；
    /// 不持久化、不暴露公共 API，离开存档或失败关闭时清除。
    /// </summary>
    internal static void SetEvidence(string id,IEnumerable<GeneticRecord>? records)
    {
        if(string.IsNullOrWhiteSpace(id))
        {
            evidenceSaveId=null;
            evidence=Array.Empty<GeneticRecord>();
            return;
        }
        evidenceSaveId=id;
        evidence=records==null
            ?Array.Empty<GeneticRecord>()
            :Array.AsReadOnly(records.Where(record=>record!=null).ToArray());
    }

    internal static IReadOnlyList<GeneticRecord> GetEvidence(string? id)=>
        !string.IsNullOrWhiteSpace(id)&&string.Equals(evidenceSaveId,id,StringComparison.Ordinal)
            ?evidence
            :Array.Empty<GeneticRecord>();

    internal static void Begin(string id,Action<bool> complete)
    {
        if(string.IsNullOrWhiteSpace(id)||complete==null)return;
        saveId=id;
        completion=complete;
    }

    internal static bool IsPending(string id)=>
        !string.IsNullOrWhiteSpace(id)&&string.Equals(saveId,id,StringComparison.Ordinal)&&completion!=null;

    internal static bool Complete(string id,bool success)
    {
        if(!string.Equals(saveId,id,StringComparison.Ordinal)||completion==null)return false;
        var callback=completion;
        completion=null;
        saveId=null;
        callback(success);
        return true;
    }

    internal static void Clear()
    {
        completion=null;
        saveId=null;
        evidenceSaveId=null;
        evidence=Array.Empty<GeneticRecord>();
    }
}
