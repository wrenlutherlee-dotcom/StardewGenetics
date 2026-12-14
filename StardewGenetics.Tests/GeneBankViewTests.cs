using StardewGenetics.Core.Data;
using StardewGenetics.Persistence;
using Xunit;

namespace StardewGenetics.Tests;

public class GeneBankViewTests
{
    [Theory]
    [InlineData("aabbcc", "aa bb cc", true)]
    [InlineData("aa bb cc", "aa bb cc", true)]
    [InlineData("aabb", "aa bb cc", false)]
    [InlineData("AAbbcc", "aa bb cc", false)]
    [InlineData("A", "aa bb cc", false)]
    [InlineData("A", "Aa bb cc", true)]
    [InlineData("A+", "A+/a bb cc", true)]
    [InlineData("A", "A+/a bb cc", false)]
    [InlineData("A", "", false)]
    public void SearchesWholeVisibleGenotypesAndIndividualAlleles(string query, string summary, bool matches)
    {
        static AlleleDefinition Allele(string id) => new() { Id = id };
        var growth = summary.StartsWith("A+", StringComparison.Ordinal) ? "A+" :
            summary.StartsWith("A", StringComparison.Ordinal) ? "A" : "a";
        var genes = new List<AlleleDefinition>[] {
            new() { Allele(growth), Allele("a") },
            new() { Allele("b"), Allele("b") },
            new() { Allele("c"), Allele("c") }
        };
        Assert.Equal(matches, GeneBankView.MatchesGenotype(query, summary, genes));
    }

    [Fact]
    public void GroupingDoesNotChangeInventory()
    {
        var bank = new GeneBank();
        var a = bank.Deposit("A", 120);
        var b = bank.Deposit("B", 80, favorite: true);
        bank = GeneBankTests.WithLegacyLock(bank, b);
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
    [Fact]
    public void SnapshotQualityBreakdownDoesNotSplitGroups()
    {
        var bank = new GeneBank();
        string Snapshot(int quality) => new GeneBankSnapshot("(O)192", quality, new()).Encode();
        bank.Deposit(Snapshot(0), 10);
        bank.Deposit(Snapshot(4), 5);
        bank.Deposit(Snapshot(4), 7, favorite: true);
        GeneBankDisplay Describe(GeneBankEntry entry)
        {
            Assert.True(GeneBankSnapshot.TryDecode(entry.Snapshot, out var snapshot));
            return new("crop", "seed", "AA", 2, false, "family", "", snapshot!.Quality, 3);
        }
        var group = Assert.Single(GeneBankView.Build(bank.Entries, Describe, false, false));
        Assert.Equal(22m, group.Quantity);
        Assert.Equal(10m, group.QualityCounts[0]);
        Assert.Equal(12m, group.QualityCounts[4]);
        var favorites = Assert.Single(GeneBankView.Build(bank.Entries, Describe, true, false,
            favoritesOnly: true, quality: 4, generation: true));
        Assert.Equal(7m, favorites.Quantity);
        Assert.Equal(3, favorites.Key.Generation);
    }

    [Fact]
    public void ResourcePloidyAndAbnormalStateKeepGroupsSeparate()
    {
        var bank = new GeneBank();
        bank.Deposit("seed", 1);
        bank.Deposit("crop", 1);
        bank.Deposit("tetraploid", 1);
        bank.Deposit("abnormal", 1);
        GeneBankDisplay Describe(GeneBankEntry e) => new("crop", e.Snapshot == "crop" ? "crop" : "seed",
            "AA", e.Snapshot == "tetraploid" ? 4 : 2, e.Snapshot == "abnormal", "", "");
        Assert.Equal(4, GeneBankView.Build(bank.Entries, Describe, false, false).Count);
    }

    [Fact]
    public void HiddenChromosomesDoNotSplitVisibleGenotypesByPhase()
    {
        static AlleleDefinition Allele(string id) => new() { Id = id };
        var first = new Dictionary<string, List<AlleleDefinition>> {
            ["G"] = new() { Allele("A"), Allele("a") },
            ["Y"] = new() { Allele("B"), Allele("b") }
        };
        var opposite = new Dictionary<string, List<AlleleDefinition>>(first) {
            ["Y"] = new() { Allele("b"), Allele("B") }
        };
        var layout = new Dictionary<string, LocusAddress> { ["G"] = new(1, 1), ["Y"] = new(1, 2) };
        Assert.Equal(GeneBankView.GenotypeIdentity(first), GeneBankView.GenotypeIdentity(opposite));
        Assert.NotEqual(GeneBankView.GenotypeIdentity(first, layout), GeneBankView.GenotypeIdentity(opposite, layout));
    }

}
