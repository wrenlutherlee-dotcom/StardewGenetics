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
        var a = bank.Deposit("{\"family\":\"mixed\",\"extra\":\"原文\"}", long.MaxValue);
        var b = bank.Deposit("family-b", 3);
        Assert.True(bank.SetFlags(a, true, true));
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
}
