namespace StardewGenetics.Persistence;

/// <summary>背包槽位及与该槽位相容的快照容量。空槽的快照为 null。</summary>
public sealed record GeneBankSlot(string? Snapshot, int Count, int Capacity);

/// <summary>按库存顺序规划空格和已获准的混合容量。</summary>
public static class GeneBankCapacity
{
    /// <summary>计算可放入的槽位及应扣库存，不修改输入。</summary>
    public static (GeneBankSlot[] Slots, (Guid Id, long Quantity)[] Debits) Plan(
        GeneBank bank, IEnumerable<Guid> scope, long quantity, IReadOnlyList<GeneBankSlot> inventory,
        IReadOnlyDictionary<string, int> stackLimits,
        Func<string, string, string?>? merge = null)
    {
        if (quantity <= 0) throw new ArgumentOutOfRangeException(nameof(quantity));
        var slots = inventory.ToArray();
        if (slots.Any(slot => slot.Snapshot == null)) merge = null;
        var debits = new List<(Guid, long)>();
        long Capacity(string snapshot)
        {
            if (!stackLimits.TryGetValue(snapshot, out int max) || max <= 0) return 0;
            return slots.Sum(slot => (long)(slot.Snapshot == null ? Math.Min(max, slot.Capacity) :
                slot.Count < slot.Capacity && merge?.Invoke(slot.Snapshot, snapshot) != null
                    ? slot.Capacity - slot.Count : 0));
        }

        foreach (var tier in bank.QualityTiers(scope))
        {
            var single = tier.FirstOrDefault(e => e.Quantity >= quantity && Capacity(e.Snapshot) >= quantity);
            if (single != null)
            {
                Place(slots, single.Snapshot, quantity, stackLimits[single.Snapshot], merge);
                debits.Add((single.Id, quantity));
                break;
            }
            foreach (var entry in tier)
            {
                long delivered = Math.Min(quantity, Math.Min(entry.Quantity, Capacity(entry.Snapshot)));
                if (delivered <= 0) continue;
                Place(slots, entry.Snapshot, delivered, stackLimits[entry.Snapshot], merge);
                debits.Add((entry.Id, delivered));
                quantity -= delivered;
                if (quantity == 0) return (slots, debits.ToArray());
            }
        }
        return (slots, debits.ToArray());
    }

    private static void Place(GeneBankSlot[] slots, string snapshot, long quantity, int limit,
        Func<string, string, string?>? merge)
    {
        for (int i = 0; merge != null && i < slots.Length && quantity > 0; i++)
        {
            var slot = slots[i];
            if (slot.Snapshot == null || slot.Count >= slot.Capacity ||
                merge(slot.Snapshot, snapshot) is not string mixed) continue;
            int amount = (int)Math.Min(quantity, slot.Capacity - slot.Count);
            slots[i] = slot with { Snapshot = mixed, Count = slot.Count + amount };
            quantity -= amount;
        }
        for (int i = 0; i < slots.Length && quantity > 0; i++)
        {
            if (slots[i].Snapshot != null) continue;
            int capacity = Math.Min(limit, slots[i].Capacity);
            int amount = (int)Math.Min(quantity, capacity);
            if (amount == 0) continue;
            slots[i] = new(snapshot, amount, capacity);
            quantity -= amount;
        }
    }
}
