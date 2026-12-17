namespace StardewGenetics.Base;

/// <summary>
/// 存档共享状态写入的重试门禁：失败时保留待保存标记，按固定节拍抑制重复尝试与日志，
/// 仅在真正写入成功后清除待保存状态。
/// </summary>
internal sealed class SaveRetryGate
{
    private readonly long retryIntervalTicks;
    private bool dirty;
    private bool failureLogged;
    private long failureCount;
    private long nextAttemptTick;

    internal SaveRetryGate(long retryIntervalTicks)
    {
        this.retryIntervalTicks=Math.Max(1,retryIntervalTicks);
    }

    /// <summary>是否存在尚未成功写入的共享状态。</summary>
    internal bool Dirty=>dirty;

    /// <summary>当前失败连续段是否已记录日志。</summary>
    internal bool FailureLogged=>failureLogged;

    /// <summary>当前连续失败次数；成功后归零。</summary>
    internal long FailureCount=>failureCount;

    /// <summary>标记共享状态需要写入；当前节拍起即可尝试。</summary>
    internal void MarkDirty(long currentTick)
    {
        dirty=true;
        if(!failureLogged||nextAttemptTick<currentTick)nextAttemptTick=currentTick;
    }

    /// <summary>当前节拍是否允许尝试写入。</summary>
    internal bool ShouldAttempt(long currentTick)=>dirty&&currentTick>=nextAttemptTick;

    /// <summary>在重要存档生命周期节点请求尽快重试一次。</summary>
    internal void ForceAttempt()
    {
        if(dirty)nextAttemptTick=long.MinValue;
    }

    /// <summary>写入成功后清除待保存状态并重置失败节流。</summary>
    internal bool MarkSuccess()
    {
        bool recovered=failureLogged;
        dirty=false;
        failureLogged=false;
        failureCount=0;
        nextAttemptTick=0;
        return recovered;
    }

    /// <summary>写入失败后保留待保存状态并推进下次重试节拍；返回本次是否应输出日志。</summary>
    internal bool MarkFailure(long currentTick)
    {
        bool log=!failureLogged;
        failureLogged=true;
        failureCount++;
        nextAttemptTick=currentTick+retryIntervalTicks;
        return log;
    }

    /// <summary>只读状态下无需持久化的状态放弃写入标记。</summary>
    internal void Abandon()=>MarkSuccess();
}
