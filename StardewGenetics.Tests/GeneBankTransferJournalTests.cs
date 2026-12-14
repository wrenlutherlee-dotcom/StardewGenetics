using StardewGenetics.Persistence;
using Xunit;

namespace StardewGenetics.Tests;

public class GeneBankTransferJournalTests
{
    private static GeneBankTransferRecord Record()
    {
        var bank = new GeneBank();
        var before = bank.Encode();
        bank.Deposit("snapshot", 2);
        return new(Guid.NewGuid(), 42, GeneBankTransferDirection.Deposit,
            GeneBankTransferPhase.HandoffStarted, before, bank.Encode(),
            new[] { new GeneBankSlotEvidence(0, "snapshot", 2, null, 0) });
    }

    [Fact]
    public void AppendAndAdvanceRequireMatchingIdentityAndPhase()
    {
        var record = Record() with { Phase = GeneBankTransferPhase.Prepared };
        var empty = GeneBankTransferJournal.Encode(Array.Empty<GeneBankTransferRecord>());
        Assert.True(GeneBankTransferJournal.TryAppend(empty, record, out var prepared));
        Assert.False(GeneBankTransferJournal.TryAppend(prepared, record with { Id = Guid.NewGuid() }, out var unchanged));
        Assert.Equal(prepared, unchanged);
        Assert.False(GeneBankTransferJournal.TryAdvance(prepared, record.Id, 99, record.Phase, GeneBankTransferPhase.HandoffStarted, out _));
        Assert.False(GeneBankTransferJournal.TryAdvance(prepared, record.Id, 42, record.Phase, GeneBankTransferPhase.Committed, out _));
        Assert.True(GeneBankTransferJournal.TryAdvance(prepared, record.Id, 42, record.Phase, GeneBankTransferPhase.HandoffStarted, out var started));
        Assert.False(GeneBankTransferJournal.TryAdvance(started, record.Id, 42, record.Phase, GeneBankTransferPhase.HandoffStarted, out _));
        Assert.True(GeneBankTransferJournal.TryDecode(started, out var records));
        Assert.Equal(record.BankBefore, Assert.Single(records).BankBefore);
    }

    [Fact]
    public void RoundTripPreservesUncertainPhaseAndEvidence()
    {
        var record = Record();
        var raw = GeneBankTransferJournal.Encode(new[] { record });
        Assert.True(GeneBankTransferJournal.TryDecode(raw, out var restored));
        Assert.Equal(raw, GeneBankTransferJournal.Encode(restored));
        Assert.Equal(GeneBankTransferPhase.HandoffStarted, Assert.Single(restored).Phase);
    }

    [Fact]
    public void RejectsDuplicateIdsAndSlots()
    {
        var record = Record();
        Assert.Throws<ArgumentException>(() => GeneBankTransferJournal.Encode(new[] { record, record }));
        Assert.Throws<ArgumentException>(() => GeneBankTransferJournal.Encode(new[] {
            record with { Slots = new[] { record.Slots[0], record.Slots[0] } } }));
    }

    [Fact]
    public void RejectsInvalidEvidence()
    {
        var record = Record();
        Assert.Throws<ArgumentException>(() => GeneBankTransferJournal.Encode(new[] {
            record with { Slots = new[] { new GeneBankSlotEvidence(0, null, 2, null, 0) } } }));
        Assert.Throws<ArgumentException>(() => GeneBankTransferJournal.Encode(new[] { record with { BankBefore = "broken" } }));
    }

    [Theory]
    [InlineData("broken")]
    [InlineData("{\"Version\":2,\"Records\":[]}")]
    [InlineData("{\"Version\":1,\"Records\":[],\"Records\":[]}")]
    [InlineData("{\"Version\":1,\"Records\":[{}]}")]
    public void RejectsMalformedJournal(string raw)
    {
        Assert.False(GeneBankTransferJournal.TryDecode(raw, out var records));
        Assert.Empty(records);
    }
}
