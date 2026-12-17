namespace StardewGenetics.Host;

/// <summary>
/// 探测 Content Patcher 的启动就绪状态；不缓存 API 获取或就绪读取失败，
/// 使暂时不可用或读取异常在后续帧恢复后可以继续就绪。
/// </summary>
internal sealed class ContentPatcherReadinessProbe
{
    private readonly Func<bool> isInstalled;
    private readonly Func<ContentPatcher.IContentPatcherAPI?> getApi;

    internal ContentPatcherReadinessProbe(Func<bool> isInstalled,Func<ContentPatcher.IContentPatcherAPI?> getApi)
    {
        this.isInstalled=isInstalled??throw new ArgumentNullException(nameof(isInstalled));
        this.getApi=getApi??throw new ArgumentNullException(nameof(getApi));
    }

    internal ContentPatcherReadinessResult Probe()
    {
        bool installed;
        try
        {
            installed=isInstalled();
        }
        catch(Exception ex)
        {
            return new(ContentPatcherReadiness.Unavailable,
                $"Content Patcher installation probe failed: {ex.GetType().Name}: {ex.Message}");
        }
        if(!installed)return new(ContentPatcherReadiness.NotInstalled,null);
        ContentPatcher.IContentPatcherAPI? api;
        try
        {
            api=getApi();
        }
        catch(Exception ex)
        {
            return new(ContentPatcherReadiness.Unavailable,
                $"Content Patcher API acquisition failed: {ex.GetType().Name}: {ex.Message}");
        }
        if(api==null)
            return new(ContentPatcherReadiness.Unavailable,
                "Content Patcher API is installed but not available yet.");
        try
        {
            return api.IsConditionsApiReady
                ?new(ContentPatcherReadiness.Ready,null)
                :new(ContentPatcherReadiness.NotReady,"Content Patcher reports IsConditionsApiReady=false.");
        }
        catch(Exception ex)
        {
            return new(ContentPatcherReadiness.Unavailable,
                $"Reading Content Patcher IsConditionsApiReady failed: {ex.GetType().Name}: {ex.Message}");
        }
    }
}
