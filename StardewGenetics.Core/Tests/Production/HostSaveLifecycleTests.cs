using StardewGenetics.Core.Runtime;
using StardewGenetics.Host;

namespace StardewGenetics.Tests;

public sealed class HostSaveLifecycleTests
{
    private static (HostSaveSession Session,HostSaveLifecycle Lifecycle) Open()
    {
        var core=new GeneticsCore();
        core.FreezeRules();
        var session=HostSaveSession.Open(core,"save",null);
        return(session,new HostSaveLifecycle(session));
    }

    [Fact]
    public void SuccessfulStagingReleasesGateOnlyAfterMatchingSavedCallback()
    {
        var (session,lifecycle)=Open();
        using(session)
        {
            string? staged=null;
            var checkpoint=lifecycle.StageCheckpoint(value=>staged=value);
            Assert.Equal(checkpoint,staged);
            Assert.False(session.CanBeginTransaction);
            lifecycle.OnSaved();
            Assert.True(session.CanBeginTransaction);
        }
    }

    [Fact]
    public void RecoveryCheckpointSaveDoesNotUnlockLifecycleTransactions()
    {
        var (session,lifecycle)=Open();
        using(session)
        {
            session.BlockForRecoveryCheckpoint();
            string? staged=null;
            var checkpoint=lifecycle.StageCheckpoint(value=>staged=value);
            Assert.Equal(checkpoint,staged);
            Assert.False(session.CanBeginTransaction);

            lifecycle.OnSaved();
            Assert.False(session.CanBeginTransaction);

            // 后续可重复保存修复状态，但仍不能在同一加载会话中开放事务。
            lifecycle.StageCheckpoint(_=>{});
            lifecycle.OnSaved();
            Assert.False(session.CanBeginTransaction);
        }
    }

    [Fact]
    public void FailedRecoveryCheckpointSaveCannotBeUnlockedBySavedCallback()
    {
        var (session,lifecycle)=Open();
        using(session)
        {
            session.BlockForRecoveryCheckpoint();
            Assert.Throws<IOException>(()=>lifecycle.StageCheckpoint(_=>
                throw new IOException("Injected recovery checkpoint persistence failure.")));
            Assert.False(session.CanBeginTransaction);

            lifecycle.OnSaved();
            Assert.False(session.CanBeginTransaction);
            Assert.Throws<InvalidOperationException>(()=>lifecycle.StageCheckpoint(_=>{}));
            Assert.False(session.CanBeginTransaction);
        }
    }

    [Fact]
    public void StagingExceptionPermanentlyBlocksSessionEvenIfSavedArrivesLater()
    {
        var (session,lifecycle)=Open();
        using(session)
        {
            Assert.Throws<IOException>(()=>lifecycle.StageCheckpoint(_=>
                throw new IOException("Injected ModData staging failure.")));
            Assert.False(session.CanBeginTransaction);
            lifecycle.OnSaved();
            Assert.False(session.CanBeginTransaction);
            Assert.Throws<InvalidOperationException>(()=>lifecycle.StageCheckpoint(_=>{}));
        }
    }

    [Fact]
    public void MissingSavedCallbackKeepsSessionFrozenAndNextSaveAttemptFailsClosed()
    {
        var (session,lifecycle)=Open();
        using(session)
        {
            lifecycle.StageCheckpoint(_=>{});
            Assert.False(session.CanBeginTransaction);

            Assert.Throws<InvalidOperationException>(()=>lifecycle.StageCheckpoint(_=>{}));
            Assert.False(session.CanBeginTransaction);
            lifecycle.OnSaved();
            Assert.False(session.CanBeginTransaction);
        }
    }

    [Fact]
    public void SavedWithoutSuccessfulStagingCannotUnlockSession()
    {
        var (session,lifecycle)=Open();
        using(session)
        {
            lifecycle.OnSaved();
            Assert.True(session.CanBeginTransaction);
            Assert.Throws<IOException>(()=>lifecycle.StageCheckpoint(_=>
                throw new IOException("Staging failed.")));
            lifecycle.OnSaved();
            Assert.False(session.CanBeginTransaction);
        }
    }

    [Fact]
    public void DuplicateSavedCallbackDoesNotChangeSessionState()
    {
        var (session,lifecycle)=Open();
        using(session)
        {
            lifecycle.StageCheckpoint(_=>{});
            lifecycle.OnSaved();
            Assert.True(session.CanBeginTransaction);
            lifecycle.OnSaved();
            Assert.True(session.CanBeginTransaction);
        }
    }

    [Fact]
    public void ExplicitSaveFailureCannotBeClearedBySavedCallback()
    {
        var (session,lifecycle)=Open();
        using(session)
        {
            lifecycle.StageCheckpoint(_=>{});
            lifecycle.OnSaveFailed();
            lifecycle.OnSaved();
            Assert.False(session.CanBeginTransaction);
        }
    }

    [Theory]
    [InlineData("cursor")]
    [InlineData("temporary-stock")]
    public void PrecheckFailureFreezesSessionWithoutStagingCheckpoint(string failure)
    {
        var (session,lifecycle)=Open();
        using(session)
        {
            bool staged=false;
            var error=Assert.Throws<IOException>(()=>lifecycle.RunSave(
                ()=>throw new IOException(failure),
                _=>{staged=true;}));
            Assert.Equal(failure,error.Message);
            Assert.False(staged);
            Assert.False(session.CanBeginTransaction);
            lifecycle.OnSaved();
            Assert.False(session.CanBeginTransaction);
            Assert.Throws<InvalidOperationException>(()=>lifecycle.RunSave(()=>{ },_=>{ }));
            Assert.False(session.CanBeginTransaction);
        }
    }

    [Fact]
    public void PrecheckFailureIsIdempotentAndPreservesRecoveryFreeze()
    {
        var (session,lifecycle)=Open();
        using(session)
        {
            session.BlockForRecoveryCheckpoint();
            Assert.Throws<IOException>(()=>lifecycle.RunSave(
                ()=>throw new IOException("cursor"),_=>{ }));
            Assert.Throws<IOException>(()=>lifecycle.RunSave(
                ()=>throw new IOException("stock"),_=>{ }));
            lifecycle.OnSaveFailed();
            lifecycle.OnSaved();
            Assert.False(session.CanBeginTransaction);
            Assert.Throws<InvalidOperationException>(()=>lifecycle.StageCheckpoint(_=>{ }));
        }
    }

    [Fact]
    public void SuccessfulRunSavePairsStageAndSavedCallbacks()
    {
        var (session,lifecycle)=Open();
        using(session)
        {
            bool checkedPrecondition=false;
            string? staged=null;
            var checkpoint=lifecycle.RunSave(()=>checkedPrecondition=true,value=>staged=value);
            Assert.True(checkedPrecondition);
            Assert.Equal(checkpoint,staged);
            Assert.False(session.CanBeginTransaction);
            lifecycle.OnSaved();
            Assert.True(session.CanBeginTransaction);
        }
    }
}
