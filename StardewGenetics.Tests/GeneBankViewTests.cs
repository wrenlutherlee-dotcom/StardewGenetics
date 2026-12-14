using StardewGenetics.Persistence;
using Xunit;

namespace StardewGenetics.Tests;

public class GeneBankViewTests
{
    [Fact]
    public void GroupingDoesNotChangeInventory()
    {
        var bank = new GeneBank();
        var a = bank.Deposit("A", 120);
        var b = bank.Deposit("B", 80);
        bank.SetFlags(b, true, true);
        string before = bank.Encode();
        GeneBankDisplay Describe(GeneBankEntry e) =>
            new("crop", "seed", "AA", 2, false, e.Snapshot, "strain");
        var simple = Assert.Single(GeneBankView.Build(bank.Entries, Describe, false, false));
        Assert.Equal(200m, simple.Quantity);
        Assert.Equal(120m, simple.Available);
        Assert.Equal(new[] { a, b }, simple.Entries.Select(e => e.Id));
        Assert.Equal(2, GeneBankView.Build(bank.Entries, Describe, true, false).Count);
        Assert.Single(GeneBankView.Build(bank.Entries, Describe, false, false, favoritesOnly: true));
        Assert.Equal(before, bank.Encode());
    }

    [Fact]
    public void LargeQuantitiesDoNotOverflow()
    {
        var bank = new GeneBank();
        bank.Deposit("A", long.MaxValue);
        bank.Deposit("B", long.MaxValue);
        var group = Assert.Single(GeneBankView.Build(bank.Entries,
            _ => new("crop", "seed", "AA", 2, false, "", ""), false, false));
        Assert.Equal(2m * long.MaxValue, group.Quantity);
    }

    [Fact]
    public void UnreadableRecordsRemainSeparate()
    {
        var bank = new GeneBank();
        bank.Deposit("A", 1);
        bank.Deposit("B", 1);
        Assert.Equal(2, GeneBankView.Build(bank.Entries, _ => null, false, false).Count);
    }
    [Fact]
    public void QualityDoesNotSplitGroupsButCanFilterAndGenerationIsOptional()
    {
        var bank = new GeneBank();
        var a = bank.Deposit("normal", 40);
        var b = bank.Deposit("gold", 20);
        var c = bank.Deposit("next", 10);
        string before = bank.Encode();
        GeneBankDisplay Describe(GeneBankEntry e) =>
            new("crop", "crop", "AA", 2, false, "family", "", e.Id == b ? 2 : 0, e.Id == c ? 4 : 3);
        Assert.Equal(70m, Assert.Single(GeneBankView.Build(bank.Entries, Describe, false, false)).Quantity);
        var detailed = GeneBankView.Build(bank.Entries, Describe, true, false, generation: true);
        Assert.Equal(2, detailed.Count);
        Assert.Equal(60m, detailed.Single(g => g.Key.Generation == 3).Quantity);
        var filtered = Assert.Single(GeneBankView.Build(bank.Entries, Describe, true, false, quality: 2, generation: true));
        Assert.Equal(b, Assert.Single(filtered.Entries).Id);
        Assert.Equal(20m, filtered.Quantity);
        Assert.Equal(before, bank.Encode());
    }
}
