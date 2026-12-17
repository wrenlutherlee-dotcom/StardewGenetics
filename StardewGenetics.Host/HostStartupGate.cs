namespace StardewGenetics.Host;

/// <summary>Content Patcher 启动就绪状态；由 Host 探测适配层提供。</summary>
internal enum ContentPatcherReadiness
{
    NotInstalled,
    NotReady,
    Ready,
    Unavailable
}

/// <summary>Content Patcher 就绪探测结果及可诊断说明。</summary>
internal sealed record ContentPatcherReadinessResult(ContentPatcherReadiness Readiness,string? Detail);

/// <summary>Host 启动就绪门控决策。</summary>
internal enum HostStartupGateDecision
{
    Proceed,
    Wait,
    TimedOut,
    AlreadyCompleted
}

/// <summary>
/// 启动内容冻结前的就绪门控：存在 Content Patcher 时等待其公开就绪信号，
/// 不使用固定帧延迟；等待仅用于故障超时保护，完成或超时后不再重复触发初始化。
/// 已安装但就绪状态未确认（未就绪、API 暂不可用或读取失败）时一律等待，超时安全拒绝，
/// 不直接冻结未经确认的最终内容资产。
/// </summary>
internal sealed class HostStartupGate
{
    internal const int DefaultMaxWaitTicks=300;
    private readonly int maxWaitTicks;
    private int waitedTicks;

    internal HostStartupGate(int maxWaitTicks=DefaultMaxWaitTicks)
    {
        if(maxWaitTicks<=0)throw new ArgumentOutOfRangeException(nameof(maxWaitTicks));
        this.maxWaitTicks=maxWaitTicks;
    }

    /// <summary>已经等待的更新帧数。</summary>
    internal int WaitedTicks=>waitedTicks;

    /// <summary>最近一次评估的就绪状态。</summary>
    internal ContentPatcherReadiness LastReadiness {get;private set;}

    /// <summary>最近一次评估的诊断说明。</summary>
    internal string? LastDetail {get;private set;}

    /// <summary>门控是否已给出最终决策。</summary>
    internal bool Completed {get;private set;}

    /// <summary>根据当前 Content Patcher 就绪状态给出下一步决策。</summary>
    internal HostStartupGateDecision Evaluate(ContentPatcherReadiness readiness,string? detail=null)
    {
        if(Completed)return HostStartupGateDecision.AlreadyCompleted;
        LastReadiness=readiness;
        LastDetail=detail;
        switch(readiness)
        {
            case ContentPatcherReadiness.NotInstalled:
            case ContentPatcherReadiness.Ready:
                Completed=true;
                return HostStartupGateDecision.Proceed;
            case ContentPatcherReadiness.NotReady:
            case ContentPatcherReadiness.Unavailable:
                waitedTicks++;
                if(waitedTicks<maxWaitTicks)return HostStartupGateDecision.Wait;
                Completed=true;
                return HostStartupGateDecision.TimedOut;
            default:
                throw new ArgumentOutOfRangeException(nameof(readiness));
        }
    }
}
