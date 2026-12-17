using StardewModdingAPI;

namespace StardewGenetics.Host;

/// <summary>
/// 通过 SMAPI GetApi 代理获取 Content Patcher 的最小公开接口契约并探测其就绪状态，
/// 不直接引用 Content Patcher 程序集，不解析其内容包补丁格式，也不使用反射读取就绪属性。
/// </summary>
internal sealed class SmapiContentPatcherReadiness
{
    internal const string ModId="Pathoschild.ContentPatcher";
    private readonly ContentPatcherReadinessProbe probe;

    internal SmapiContentPatcherReadiness(IModHelper helper)
    {
        probe=new ContentPatcherReadinessProbe(
            ()=>helper.ModRegistry.IsLoaded(ModId),
            ()=>helper.ModRegistry.GetApi<ContentPatcher.IContentPatcherAPI>(ModId));
    }

    internal ContentPatcherReadinessResult Probe()=>probe.Probe();
}
