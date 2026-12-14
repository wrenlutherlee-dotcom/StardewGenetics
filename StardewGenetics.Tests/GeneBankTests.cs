using System.Text.Json;
using StardewGenetics.Persistence;
using Xunit;

namespace StardewGenetics.Tests;

public class GeneBankTests
{
    [Fact]
    public void PrefersEarliestSufficientRecordThenFifo()
    {
        var bank = new GeneBank();
        var a = bank.Deposit("family-a", 2);
        var b = bank.Deposit("family-b", 5);
        var c = bank.Deposit("family-c", 5);
        Assert.Equal(new[] { (b, 4L) }, bank.Plan(new[] { a,b,c }, 4));
        Assert.Equal(new[] { (a, 2L), (b, 5L), (c, 1L) }, bank.Plan(new[] { a,b,c }, 8));
        Assert.Equal(3, bank.Entries.Count);
    }

    [Fact]
    public void RoundTripPreservesRawDataOrderAndFlags()
    {
        var bank = new GeneBank();
        var a = bank.Deposit("{\"family\":\"mixed\",\"extra\":\"原文\"}", long.MaxValue, favorite: true);
        var b = bank.Deposit("family-b", 3);
        bank = WithLegacyLock(bank, a);
        Assert.True(GeneBank.TryDecode(bank.Encode(), out var restored));
        Assert.Equal(bank.Entries.ToArray(), restored!.Entries.ToArray());
        Assert.Equal(new[] { (b, 3L) }, restored.Plan(new[] { a,b }, 4));
        Assert.False(restored.Debit(a, 1));
    }

    [Fact]
    public void OnlyDeliveredQuantityIsDebited()
    {
        var bank = new GeneBank();
        var a = bank.Deposit("a", 5);
        Assert.False(bank.Debit(a, 6));
        Assert.False(bank.Debit(a, 0));
        Assert.True(bank.Debit(a, 2));
        Assert.Equal(3L, Assert.Single(bank.Entries).Quantity);
        Assert.True(bank.Debit(a, 3));
        Assert.Empty(bank.Entries);
    }

    [Fact]
    public void LockedRecordsCannotBeWithdrawnAndScopeIsRespected()
    {
        var bank = new GeneBank();
        var locked = bank.Deposit("locked", 100);
        var allowed = bank.Deposit("allowed", 3);
        var outside = bank.Deposit("outside", 100);
        bank = WithLegacyLock(bank, locked);
        Assert.Equal(new[] { (allowed, 3L) }, bank.Plan(new[] { locked, allowed, allowed }, 10));
        Assert.False(bank.Debit(locked, 1));
        Assert.True(bank.Debit(allowed, 3));
        Assert.Equal(100L, bank.Entries.Single(e => e.Id == outside).Quantity);
        Assert.Equal(100L, bank.Entries.Single(e => e.Id == locked).Quantity);
    }

    [Fact]
    public void RejectedDebitDoesNotChangeEncodedInventory()
    {
        var bank = new GeneBank();
        var id = bank.Deposit("original", 5);
        var before = bank.Encode();
        Assert.False(bank.Debit(id, 6));
        Assert.False(bank.Debit(Guid.NewGuid(), 1));
        Assert.Equal(before, bank.Encode());
    }

    [Theory]
    [InlineData("broken")]
    [InlineData("{\"Version\":2,\"Entries\":[]}")]
    [InlineData("{\"Version\":1,\"Entries\":[null]}")]
    [InlineData("{\"Version\":1}")]
    [InlineData("{\"Version\":1,\"Entries\":[],\"Entries\":[]}")]
    [InlineData("{\"Version\":1,\"Entries\":[{\"Id\":\"11111111-1111-1111-1111-111111111111\",\"Snapshot\":\"a\",\"Quantity\":1,\"Favorite\":false}]}")]
    [InlineData("")]
    public void InvalidSaveFailsClosed(string raw)
    {
        Assert.False(GeneBank.TryDecode(raw, out var bank));
        Assert.Null(bank);
    }
    [Fact]
    public void WithdrawalPrefersLowQualityThenFifoWithinSufficientRecords()
    {
        var bank = new GeneBank();
        string Snapshot(int quality) => new GeneBankSnapshot("(O)192", quality, new()).Encode();
        var gold = bank.Deposit(Snapshot(2), 10);
        var normal = bank.Deposit(Snapshot(0), 3);
        var silver = bank.Deposit(Snapshot(1), 5);
        var laterNormal = bank.Deposit(Snapshot(0), 3);
        var scope = new[] { gold, normal, silver, laterNormal };
        string before = bank.Encode();
        Assert.Equal(new[] { (normal, 2L) }, bank.Plan(scope, 2));
        Assert.Equal(new[] { (normal, 3L), (laterNormal, 1L) }, bank.Plan(scope, 4));
        Assert.Equal(new[] { (normal, 3L), (laterNormal, 3L), (silver, 1L) }, bank.Plan(scope, 7));
        Assert.Equal(new[] { (normal, 3L), (laterNormal, 3L), (silver, 5L), (gold, 1L) }, bank.Plan(scope, 12));
        Assert.Equal(before, bank.Encode());
    }
    [Fact]
    public void MigrationPreservesLegacySnapshotFavoriteAndOrder()
    {
        var bank = new GeneBank();
        var first = bank.Deposit("original snapshot", 4, favorite: true);
        var second = bank.Deposit("other snapshot", 3);
        var legacy = WithLegacyLock(bank, first);
        Assert.True(legacy.ClearLegacyLocks());
        Assert.False(legacy.ClearLegacyLocks());
        Assert.Equal(bank.Entries, legacy.Entries);
        Assert.Equal(new[] { (first, 2L) }, legacy.Plan(new[] { first, second }, 2));
    }

    [Fact]
    public void FavoriteChangesAreConditionalAndDoNotFollowRedepositedMaterial()
    {
        var bank = new GeneBank();
        var id = bank.Deposit("snapshot", 2, favorite: true);
        Assert.False(bank.TrySetFavorite(id, false, false));
        Assert.True(bank.TrySetFavorite(id, true, false));
        Assert.True(bank.TrySetFavorite(id, false, true));
        Assert.True(bank.Debit(id, 1));
        var ordinary = bank.Deposit("snapshot", 1);
        Assert.Equal(new GeneBankEntry(id, "snapshot", 1, true, false), bank.Entries[0]);
        Assert.Equal(new GeneBankEntry(ordinary, "snapshot", 1, false, false), bank.Entries[1]);
    }

    internal static GeneBank WithLegacyLock(GeneBank bank, Guid id)
    {
        string raw = JsonSerializer.Serialize(new {
            Version = 1, Entries = bank.Entries.Select(e => e.Id == id ? e with { Locked = true } : e)
        });
        Assert.True(GeneBank.TryDecode(raw, out var legacy));
        return legacy!;
    }

}
