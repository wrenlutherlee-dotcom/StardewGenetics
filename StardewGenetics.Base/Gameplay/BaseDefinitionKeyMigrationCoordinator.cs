using StardewGenetics.Host;

namespace StardewGenetics.Base;

/// <summary>
/// Alpha.5-D Base 品种/图鉴键迁移与 Host 材料迁移的会话协调器。只有两者都成功验证后
/// 才允许 Host 解除迁移写入门禁；任一部分失败会关闭候选 Host 会话且 Base 不落盘。
/// </summary>
internal static class BaseDefinitionKeyMigrationCoordinator
{
    private static string? saveId;
    private static bool codexReported;
    private static bool varietyReported;
    private static bool failed;
    private static bool writesDeferred;
    private static bool sawSaving;

    internal static bool WritesDeferred=>writesDeferred;
    internal static bool MigrationFailed=>failed;

    internal static void Begin(string id)
    {
        saveId=id;
        codexReported=false;
        varietyReported=false;
        failed=false;
        writesDeferred=false;
        sawSaving=false;
    }

    internal static void ReportCodex(bool success,bool changed)=>
        Report(ref codexReported,success,changed);

    internal static void ReportVariety(bool success,bool changed)=>
        Report(ref varietyReported,success,changed);

    /// <summary>Base 在完成报告前无法继续初始化时，立即通知 Host 拒绝候选迁移。</summary>
    internal static void Fail()
    {
        if(string.IsNullOrWhiteSpace(saveId)||(codexReported&&varietyReported))return;
        failed=true;
        codexReported=true;
        varietyReported=true;
        HostDefinitionMigrationGate.Complete(saveId,false);
    }

    private static void Report(ref bool slot,bool success,bool changed)
    {
        if(slot)return;
        slot=true;
        failed|=!success;
        writesDeferred|=changed;
        if(!codexReported||!varietyReported||string.IsNullOrWhiteSpace(saveId))return;
        HostDefinitionMigrationGate.Complete(saveId!, !failed);
    }

    internal static void OnHostState(HostSaveSessionState state)
    {
        if(state==HostSaveSessionState.Saving)
        {
            sawSaving=true;
            // 常规保存边界开始后，Host 与 Base 的当前内存候选属于同一次保存；
            // 允许 Base 在自身 OnSaving 中完成暂存、排空和强制落盘。
            writesDeferred=false;
        }
        if(sawSaving&&state==HostSaveSessionState.Available)
        {
            sawSaving=false;
            writesDeferred=false;
        }
    }

    internal static void Reset()
    {
        saveId=null;
        codexReported=false;
        varietyReported=false;
        failed=false;
        writesDeferred=false;
        sawSaving=false;
    }
}
