using StardewGenetics.Persistence;

namespace StardewGenetics.Tests;

public class GeneBankCapacityTests
{
    private static string Snapshot(int quality, string family) =>
        new GeneBankSnapshot("(O)192", quality, new() { ["Genome"] = "AA", ["Family"] = family }).Encode();

    [Fact]
    public void FullBackpackTakesDeliverableLowQualityFirst()
    {
        var bank = new GeneBank();
        string regular = Snapshot(0, "protected-a");
        string gold = Snapshot(2, "protected-a");
        var high = bank.Deposit(gold, 20);
        var low = bank.Deposit(regular, 10);
        var inventory = new[] { new GeneBankSlot(regular, 98, 99), new GeneBankSlot(gold, 50, 99) };
        var plan = GeneBankCapacity.Plan(bank, new[] { high, low }, 30, inventory,
            new Dictionary<string, int> { [regular] = 99, [gold] = 99 });
        Assert.Equal(new[] { (low, 1L), (high, 20L) }, plan.Debits);
        Assert.Equal(99, plan.Slots[0].Count);
        Assert.Equal(70, plan.Slots[1].Count);
        Assert.Equal(98, inventory[0].Count);
        Assert.Equal(30L, bank.Entries.Sum(e => e.Quantity));
    }

    [Fact]
    public void PreservesFamiliesAndQualitiesWithIndependentBackpackSlots()
    {
        var bank = new GeneBank();
        string first = Snapshot(0, "a"), second = Snapshot(0, "b"), gold = Snapshot(2, "a");
        var a = bank.Deposit(first, 2);
        var b = bank.Deposit(second, 4);
        var c = bank.Deposit(gold, 3);
        var limits = new Dictionary<string, int> { [first] = 99, [second] = 99, [gold] = 99 };
        var inventory = new[] { new GeneBankSlot(first, 4, 99), new GeneBankSlot(null, 0, 99), new GeneBankSlot(null, 0, 99) };
        var plan = GeneBankCapacity.Plan(bank, new[] { a, b, c }, 9, inventory, limits);
        Assert.Equal(new[] { (a, 2L), (b, 4L), (c, 3L) }, plan.Debits);
        Assert.Equal(new[] { first, second, gold }, plan.Slots.Select(s => s.Snapshot));
        Assert.Equal(plan.Debits.Sum(e => e.Quantity), plan.Slots.Sum(s => s.Count) - inventory.Sum(s => s.Count));
        foreach (var debit in plan.Debits) Assert.True(bank.Debit(debit.Id, debit.Quantity));
        Assert.Empty(bank.Entries);
    }

    [Fact]
    public void FullIncompatibleBackpackCannotDebitStock()
    {
        var bank = new GeneBank();
        string snapshot = Snapshot(0, "a");
        var id = bank.Deposit(snapshot, 2);
        var inventory = new[] { new GeneBankSlot(Snapshot(0, "b"), 1, 99) };
        var plan = GeneBankCapacity.Plan(bank, new[] { id }, 2, inventory,
            new Dictionary<string, int> { [snapshot] = 99 });
        Assert.Empty(plan.Debits);
        Assert.Equal(inventory, plan.Slots);
        Assert.Equal(snapshot, Assert.Single(bank.Entries).Snapshot);
    }
    [Fact]
    public void SufficientSingleFamilyMustAlsoFitTheBackpack()
    {
        var bank = new GeneBank();
        string first = Snapshot(0, "first"), second = Snapshot(0, "second");
        var oldest = bank.Deposit(first, 10);
        var next = bank.Deposit(second, 5);
        var plan = GeneBankCapacity.Plan(bank, new[] { oldest, next }, 4,
            new[] { new GeneBankSlot(first, 98, 99), new GeneBankSlot(second, 90, 99) },
            new Dictionary<string, int> { [first] = 99, [second] = 99 });
        Assert.Equal(new[] { (next, 4L) }, plan.Debits);
        Assert.Equal(98, plan.Slots[0].Count);
        Assert.Equal(94, plan.Slots[1].Count);
    }

}
