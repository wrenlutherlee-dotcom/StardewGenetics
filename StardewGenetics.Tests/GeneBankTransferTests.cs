using StardewGenetics.Persistence;
using Xunit;
using P = StardewGenetics.Persistence.GeneBankTransferPhase;

namespace StardewGenetics.Tests;

public class GeneBankTransferTests
{
    [Fact]
    public void CommitRequiresConfirmedHandoff()
    {
        var transfer = new GeneBankTransfer(Guid.NewGuid(), 42);
        Assert.False(transfer.TryAdvance(P.Committed));
        Assert.True(transfer.TryAdvance(P.HandoffStarted));
        Assert.False(transfer.TryAdvance(P.Committed));
        Assert.False(transfer.TryAdvance(P.Cancelled));
        Assert.True(transfer.TryAdvance(P.HandoffConfirmed));
        Assert.True(transfer.TryAdvance(P.Committed));
        Assert.False(transfer.TryAdvance(P.HandoffStarted));
        transfer.Interrupt();
        Assert.Equal(P.Committed, transfer.Phase);
    }

    [Theory]
    [InlineData(false, false, P.Cancelled)]
    [InlineData(true, false, P.RecoveryRequired)]
    [InlineData(true, true, P.RecoveryRequired)]
    public void InterruptNeverAutomaticallyReversesHandoff(bool started, bool confirmed, P expected)
    {
        var transfer = new GeneBankTransfer(Guid.NewGuid(), 42);
        if (started) Assert.True(transfer.TryAdvance(P.HandoffStarted));
        if (confirmed) Assert.True(transfer.TryAdvance(P.HandoffConfirmed));
        transfer.Interrupt();
        transfer.Interrupt();
        Assert.Equal(expected, transfer.Phase);
        Assert.False(transfer.TryAdvance(P.Committed));
        Assert.False(transfer.TryAdvance(P.HandoffStarted));
    }

    [Fact]
    public void RejectsEmptyIdentity()
    {
        Assert.Throws<ArgumentException>(() => new GeneBankTransfer(Guid.Empty, 42));
    }
}
