namespace StardewGenetics.Host;

/// <summary>将 SMAPI Saving/Saved 回调映射为可测试的存档会话门禁。</summary>
internal sealed class HostSaveLifecycle
{
    private readonly HostSaveSession session;
    private bool checkpointStaged;

    internal HostSaveLifecycle(HostSaveSession session)
        =>this.session=session??throw new ArgumentNullException(nameof(session));

    /// <summary>执行保存前置检查并暂存检查点；任一前置检查或暂存异常均进入统一失败冻结。</summary>
    internal string RunSave(Action precheck,Action<string> stage)
    {
        ArgumentNullException.ThrowIfNull(precheck);
        ArgumentNullException.ThrowIfNull(stage);
        try
        {
            precheck();
            return StageCheckpoint(stage);
        }
        catch
        {
            OnSaveFailed();
            throw;
        }
    }

    /// <summary>暂存检查点；任何暂存异常都会永久冻结当前会话。</summary>
    internal string StageCheckpoint(Action<string> stage)
    {
        ArgumentNullException.ThrowIfNull(stage);
        if(checkpointStaged)
        {
            checkpointStaged=false;
            session.OnSaveFailed();
            throw new InvalidOperationException("Previous save did not report completion.");
        }

        try
        {
            var checkpoint=session.CaptureForSaving();
            stage(checkpoint);
            checkpointStaged=true;
            return checkpoint;
        }
        catch
        {
            checkpointStaged=false;
            session.OnSaveFailed();
            throw;
        }
    }

    /// <summary>仅对应已成功暂存的保存回调；重复或无配对 Saved 不得解除门禁。</summary>
    internal void OnSaved()
    {
        if(!checkpointStaged)return;
        checkpointStaged=false;
        session.OnSaved();
    }

    /// <summary>显式保存失败通知；即使之后收到 Saved 也不得恢复写入。</summary>
    internal void OnSaveFailed()
    {
        checkpointStaged=false;
        session.OnSaveFailed();
    }

    /// <summary>保存开始时存在未收敛远端事务：SMAPI Saving 不能取消原版保存，
    /// 因此不暂存新检查点并冻结当前会话直到重新加载，避免保存边界后错误提交 Core。</summary>
    internal void FreezeForUnresolvedRemoteSave()
    {
        checkpointStaged=false;
        session.OnSaveFailed();
    }
}
