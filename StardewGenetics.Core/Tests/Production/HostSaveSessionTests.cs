using StardewGenetics.Core.Runtime;
using StardewGenetics.Host;

namespace StardewGenetics.Tests;

public sealed class HostSaveSessionTests
{
    private static HostSaveSession Open()
    {
        var core=new GeneticsCore();
        core.FreezeRules();
        return HostSaveSession.Open(core,"save",null);
    }

    [Fact]
    public void SavingTemporarilyBlocksTransactions()
    {
        using var session=Open();
        Assert.True(session.CanBeginTransaction);
        Assert.Equal(session.Capture(),session.CaptureForSaving());
        Assert.False(session.CanBeginTransaction);
        Assert.Throws<InvalidOperationException>(()=>session.CaptureForSaving());
        session.OnSaved();
        Assert.True(session.CanBeginTransaction);
    }

    [Fact]
    public void RecoveryCheckpointCanBeSavedButTransactionsStayBlockedUntilReload()
    {
        using var session=Open();
        session.BlockForRecoveryCheckpoint();
        Assert.False(session.CanBeginTransaction);
        var checkpoint=session.CaptureForSaving();
        Assert.False(string.IsNullOrWhiteSpace(checkpoint));
        session.OnSaved();
        Assert.False(session.CanBeginTransaction);
        // 只有重新加载并重新核验日志/实体后创建的新会话才可解除该门禁。
        Assert.Throws<InvalidOperationException>(()=>session.CaptureForSaving());
    }

    [Fact]
    public void UncertainTransactionCannotStageOrReopenAfterSaved()
    {
        using var session=Open();
        session.BlockTransactions();
        Assert.Throws<InvalidOperationException>(()=>session.CaptureForSaving());
        session.OnSaved();
        Assert.False(session.CanBeginTransaction);
        Assert.Throws<InvalidOperationException>(()=>session.CaptureForSaving());
    }

    [Fact]
    public void FailedSaveAndDisposedSessionRemainBlocked()
    {
        using var session=Open();
        session.CaptureForSaving();
        session.OnSaveFailed();
        session.OnSaved();
        Assert.False(session.CanBeginTransaction);
        Assert.Throws<InvalidOperationException>(()=>session.CaptureForSaving());
        session.Dispose();
        Assert.Throws<InvalidOperationException>(()=>session.CaptureForSaving());
    }
}
