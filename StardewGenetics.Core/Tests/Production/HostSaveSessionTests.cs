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
        Assert.False(string.IsNullOrWhiteSpace(session.CaptureForSaving()));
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
        // 仍允许再次保存，但不能在同一加载会话中恢复遗传事务写入。
        Assert.False(string.IsNullOrWhiteSpace(session.CaptureForSaving()));
    }

    [Fact]
    public void RecoveryCheckpointGateRejectsUnavailableSession()
    {
        using(var saving=Open())
        {
            saving.CaptureForSaving();
            Assert.Throws<InvalidOperationException>(()=>saving.BlockForRecoveryCheckpoint());
        }

        var disposed=Open();
        disposed.Dispose();
        Assert.Throws<InvalidOperationException>(()=>disposed.BlockForRecoveryCheckpoint());

        using(var blocked=Open())
        {
            blocked.BlockTransactions();
            Assert.Throws<InvalidOperationException>(()=>blocked.BlockForRecoveryCheckpoint());
            Assert.False(blocked.CanBeginTransaction);
        }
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

    [Fact]
    public void ReadOnlySnapshotRemainsAvailableWhenWriteGatesClose()
    {
        using var blocked=Open();
        blocked.BlockTransactions();
        Assert.False(blocked.SessionUsable);
        Assert.True(blocked.SessionReadable);

        using var saving=Open();
        saving.CaptureForSaving();
        Assert.False(saving.SessionUsable);
        Assert.True(saving.SessionReadable);

        using var recovery=Open();
        recovery.BlockForRecoveryCheckpoint();
        Assert.False(recovery.SessionUsable);
        Assert.True(recovery.SessionReadable);

        using var failed=Open();
        failed.OnSaveFailed();
        Assert.False(failed.SessionUsable);
        Assert.True(failed.SessionReadable);

        var disposed=Open();
        disposed.Dispose();
        Assert.False(disposed.SessionReadable);
        Assert.False(disposed.SessionUsable);
    }
}
