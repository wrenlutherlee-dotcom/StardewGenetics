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

    [Theory]
    [InlineData(true, false, true, true, true)]
    [InlineData(false, true, false, false, true)]
    [InlineData(true, true, false, true, false)]
    [InlineData(true, false, true, false, false)]
    [InlineData(false, true, false, true, false)]
    [InlineData(false, true, true, false, false)]
    [InlineData(false, false, false, false, false)]
    public void RecoveryRequiresMatchingCompleteEvidence(bool commit, bool before, bool after, bool bankAfter, bool expected)
    {
        var record = Record() with { Phase = GeneBankTransferPhase.RecoveryRequired };
        var raw = GeneBankTransferJournal.Encode(new[] { record });
        Assert.Equal(expected, GeneBankTransferJournal.TryResolve(raw, record.Id, record.PlayerId,
            commit, bankAfter ? record.BankAfter : record.BankBefore, before, after, out var updated));
        if (!expected) Assert.Equal(raw, updated);
        else
        {
            Assert.True(GeneBankTransferJournal.TryDecode(updated, out var records));
            Assert.Equal(record with { Phase = commit ? GeneBankTransferPhase.Committed : GeneBankTransferPhase.Cancelled },
                Assert.Single(records) with { Slots = record.Slots });
            Assert.False(GeneBankTransferJournal.TryResolve(updated, record.Id, record.PlayerId,
                commit, bankAfter ? record.BankAfter : record.BankBefore, before, after, out _));
        }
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
    public void RejectsQuantityMismatchAndWrongDirection()
    {
        var record = Record();
        Assert.Throws<ArgumentException>(() => GeneBankTransferJournal.Encode(new[] {
            record with { Slots = new[] { new GeneBankSlotEvidence(0, "snapshot", 3, null, 0) } } }));
        Assert.Throws<ArgumentException>(() => GeneBankTransferJournal.Encode(new[] {
            record with { Direction = GeneBankTransferDirection.Withdraw } }));
        Assert.Throws<ArgumentException>(() => GeneBankTransferJournal.Encode(new[] {
            record with { BankAfter = record.BankBefore } }));
    }

    [Fact]
    public void RejectsDepositSnapshotSubstitutionAndChangedRemainder()
    {
        var record = Record();
        var wrong = new GeneBank();
        wrong.Deposit("different", 2);
        Assert.Throws<ArgumentException>(() => GeneBankTransferJournal.Encode(new[] {
            record with { BankAfter = wrong.Encode() } }));
        Assert.Throws<ArgumentException>(() => GeneBankTransferJournal.Encode(new[] {
            record with { Slots = new[] { new GeneBankSlotEvidence(0, "snapshot", 3, "different", 1) } } }));
    }

    [Fact]
    public void RejectsWithdrawalOfLockedEntry()
    {
        var bank = new GeneBank();
        var id = bank.Deposit("snapshot", 2);
        bank = GeneBankTests.WithLegacyLock(bank, id);
        var record = Record() with {
            Direction = GeneBankTransferDirection.Withdraw,
            BankBefore = bank.Encode(), BankAfter = new GeneBank().Encode(),
            Slots = new[] { new GeneBankSlotEvidence(0, null, 0, "snapshot", 2) }
        };
        Assert.Throws<ArgumentException>(() => GeneBankTransferJournal.Encode(new[] { record }));
        Assert.True(bank.ClearLegacyLocks());
        Assert.NotEmpty(GeneBankTransferJournal.Encode(new[] { record with { BankBefore = bank.Encode() } }));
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
    [Fact]
    public void FavoriteDepositRequiresItsOwnDirectionAndPreservesExistingRecords()
    {
        var record = Record();
        var bank = new GeneBank();
        bank.Deposit("snapshot", 2, favorite: true);
        var favorite = record with { Direction = GeneBankTransferDirection.DepositFavorite, BankAfter = bank.Encode() };
        Assert.NotEmpty(GeneBankTransferJournal.Encode(new[] { favorite }));
        Assert.Throws<ArgumentException>(() => GeneBankTransferJournal.Encode(new[] {
            favorite with { Direction = GeneBankTransferDirection.Deposit }
        }));
    }

    [Fact]
    public void ExactWithdrawalRejectsSubstitutionAndKeepsLegacyRecoveryEvidenceReadable()
    {
        var bank = new GeneBank();
        var locked = bank.Deposit("legacy", 1);
        var delivered = bank.Deposit("actual", 2, favorite: true);
        bank = GeneBankTests.WithLegacyLock(bank, locked);
        string before = bank.Encode();
        Assert.True(bank.Debit(delivered, 2));
        var record = new GeneBankTransferRecord(Guid.NewGuid(), 42, GeneBankTransferDirection.WithdrawExact,
            GeneBankTransferPhase.RecoveryRequired, before, bank.Encode(),
            new[] { new GeneBankSlotEvidence(0, null, 0, "actual", 2) });
        string raw = GeneBankTransferJournal.Encode(new[] { record });
        Assert.True(GeneBankTransferJournal.TryDecode(raw, out var decoded));
        Assert.True(bank.ClearLegacyLocks());
        Assert.False(GeneBankTransferJournal.TryResolve(raw, record.Id, 42, true, bank.Encode(), false, true, out _));
        Assert.Equal(before, Assert.Single(decoded).BankBefore);
        Assert.True(GeneBankTransferJournal.TryResolve(raw, record.Id, 42, true, record.BankAfter, false, true, out _));

        var changed = record with { Slots = new[] { new GeneBankSlotEvidence(0, null, 0, "mixed", 2) } };
        Assert.Throws<ArgumentException>(() => GeneBankTransferJournal.Encode(new[] { changed }));
        Assert.NotEmpty(GeneBankTransferJournal.Encode(new[] { changed with { Direction = GeneBankTransferDirection.Withdraw } }));
    }

    [Fact]
    public void MixedWithdrawalPreservesRecipientGenomeAndMatchesDebitedQuality()
    {
        static string Snapshot(string family, string genome = "AA", int quality = 0) =>
            new GeneBankSnapshot("(O)192", quality, new()
            {
                ["StardewGenetics.Core/Family1"] = family,
                ["StardewGenetics.Core/Genome"] = genome,
                ["StardewGenetics.Core/Origin"] = "fixed"
            }).Encode();

        var bank = new GeneBank();
        var id = bank.Deposit(Snapshot("incoming"), 3);
        string before = bank.Encode();
        Assert.True(bank.Debit(id, 2));
        var slot = new GeneBankSlotEvidence(0, Snapshot("existing"), 5, Snapshot(FamilyStack.Mixed), 7);
        var record = new GeneBankTransferRecord(Guid.NewGuid(), 42, GeneBankTransferDirection.WithdrawMixed,
            GeneBankTransferPhase.RecoveryRequired, before, bank.Encode(), new[] { slot });
        string raw = GeneBankTransferJournal.Encode(new[] { record });
        Assert.True(GeneBankTransferJournal.TryDecode(raw, out var decoded));
        Assert.Equal(slot, Assert.Single(Assert.Single(decoded).Slots));
        Assert.True(GeneBankTransferJournal.TryResolve(raw, record.Id, 42, true, record.BankAfter,
            false, true, out _));

        foreach (var invalid in new[]
        {
            slot with { After = Snapshot(FamilyStack.Mixed, genome: "aa") },
            slot with { Before = Snapshot("existing", quality: 2), After = Snapshot(FamilyStack.Mixed, quality: 2) },
            slot with { After = Snapshot("existing") },
            slot with { AfterCount = 8 }
        })
            Assert.Throws<ArgumentException>(() => GeneBankTransferJournal.Encode(new[]
            {
                record with { Slots = new[] { invalid } }
            }));
        Assert.Throws<ArgumentException>(() => GeneBankTransferJournal.Encode(new[]
        {
            record with { Direction = GeneBankTransferDirection.WithdrawExact }
        }));
    }
    [Fact]
    public void ReconnectRequiresDurableReceiptToCommitAnUnwrittenBank()
    {
        var legacy = Record() with { Phase = GeneBankTransferPhase.RecoveryRequired };
        var current = legacy with { ReceiptRequired = true };
        var raw = GeneBankTransferJournal.Encode(new[] { current });
        Assert.True(GeneBankTransferJournal.TryDecode(raw, out var records));
        Assert.True(Assert.Single(records).ReceiptRequired);
        Assert.Null(GeneBankTransferJournal.RecoveryOutcome(legacy, legacy.BankBefore, false, false, false, true));
        Assert.Equal(true, GeneBankTransferJournal.RecoveryOutcome(legacy, legacy.BankAfter, false, false, false, true));
        Assert.Null(GeneBankTransferJournal.RecoveryOutcome(current, current.BankBefore, false, false, false, true));
        Assert.Null(GeneBankTransferJournal.RecoveryOutcome(current, current.BankBefore, true, true, true, false));
        Assert.Null(GeneBankTransferJournal.RecoveryOutcome(current, current.BankBefore, true, false, false, false));
        Assert.Equal(true, GeneBankTransferJournal.RecoveryOutcome(current, current.BankBefore, true, false, false, true));
        Assert.Equal(true, GeneBankTransferJournal.RecoveryOutcome(current, current.BankAfter, true, false, false, true));
        Assert.Null(GeneBankTransferJournal.RecoveryOutcome(current, current.BankBefore, false, false, true, false));
        Assert.Equal(false, GeneBankTransferJournal.RecoveryOutcome(current, current.BankBefore, false, true, true, false));
        Assert.Null(GeneBankTransferJournal.RecoveryOutcome(current, current.BankBefore, false, true, false, false));
        Assert.Equal(false, GeneBankTransferJournal.RecoveryOutcome(current, current.BankBefore, false, true, false, false,
            stoppedInSession: true));
        Assert.Null(GeneBankTransferJournal.RecoveryOutcome(legacy, legacy.BankBefore, false, true, false, false));
        Assert.Null(GeneBankTransferJournal.RecoveryOutcome(current, current.BankAfter, false, true, true, false));
        Assert.Null(GeneBankTransferJournal.RecoveryOutcome(current, "different", true, false, false, false));
    }
    [Fact]
    public void HeldSeedlingSurvivesReloadAndCanOnlyBeDeliveredToItsRequester()
    {
        string snapshot = new GeneBankSnapshot("(O)StardewGenetics.Core_Seedling", 0, new()).Encode();
        var bank = new GeneBank();
        Guid id = Guid.NewGuid();
        Assert.True(bank.TryHoldSeedling(id, 42, snapshot));
        Assert.False(bank.TryHoldSeedling(id, 42, snapshot));
        Assert.False(bank.TryHoldSeedling(Guid.NewGuid(), 42, snapshot));
        Assert.False(bank.TrySetFavorite(id, false, true));
        string before = bank.Encode();
        Assert.True(GeneBank.TryDecode(before, out var restored));
        Assert.Equal(42L, Assert.Single(restored!.Entries).Recipient);
        Assert.True(restored.Debit(id, 1));

        var record = new GeneBankTransferRecord(Guid.NewGuid(), 42, GeneBankTransferDirection.WithdrawSeedling,
            GeneBankTransferPhase.Prepared, before, restored.Encode(),
            new[] { new GeneBankSlotEvidence(0, null, 0, snapshot, 1) }) { ReceiptRequired = true };
        var empty = GeneBankTransferJournal.Encode(Array.Empty<GeneBankTransferRecord>());
        Assert.True(GeneBankTransferJournal.TryAppend(empty, record, out _));
        Assert.False(GeneBankTransferJournal.TryAppend(empty, record with { PlayerId = 11 }, out _));
        Assert.False(GeneBankTransferJournal.TryAppend(empty, record with
        {
            Direction = GeneBankTransferDirection.WithdrawExact
        }, out _));
        Assert.False(GeneBankTransferJournal.TryAppend(empty, record with
        {
            Slots = new[] { new GeneBankSlotEvidence(0, snapshot, 1, snapshot, 2) }
        }, out _));
    }
}
