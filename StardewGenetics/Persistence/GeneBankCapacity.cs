namespace StardewGenetics.Persistence;

/// <summary>背包槽位及与该槽位相容的快照容量。空槽的快照为 null。</summary>
public sealed record GeneBankSlot(string? Snapshot, int Count, int Capacity);

/// <summary>只按完全匹配的物品快照规划容量，不跨家系或品质堆叠。</summary>
public static class GeneBankCapacity
{
    /// <summary>计算可放入的槽位及应扣库存，不修改输入。</summary>
    public static (GeneBankSlot[] Slots, (Guid Id, long Quantity)[] Debits) Plan(
        GeneBank bank, IEnumerable<Guid> scope, long quantity, IReadOnlyList<GeneBankSlot> inventory,
        IReadOnlyDictionary<string, int> stackLimits)
    {
        if (quantity <= 0) throw new ArgumentOutOfRangeException(nameof(quantity));
        var slots = inventory.ToArray();
        var debits = new List<(Guid, long)>();
        long Capacity(string snapshot)
        {
            if (!stackLimits.TryGetValue(snapshot, out int max) || max <= 0) return 0;
            return slots.Sum(slot => (long)(slot.Snapshot == snapshot
                ? Math.Max(0, slot.Capacity - slot.Count)
                : slot.Snapshot == null ? Math.Min(max, slot.Capacity) : 0));
        }

        foreach (var tier in bank.QualityTiers(scope))
        {
            var single = tier.FirstOrDefault(e => e.Quantity >= quantity && Capacity(e.Snapshot) >= quantity);
            if (single != null)
            {
                Place(slots, single.Snapshot, quantity, stackLimits[single.Snapshot]);
                debits.Add((single.Id, quantity));
                break;
            }
            foreach (var entry in tier)
            {
                long delivered = Math.Min(quantity, Math.Min(entry.Quantity, Capacity(entry.Snapshot)));
                if (delivered <= 0) continue;
                Place(slots, entry.Snapshot, delivered, stackLimits[entry.Snapshot]);
                debits.Add((entry.Id, delivered));
                quantity -= delivered;
                if (quantity == 0) return (slots, debits.ToArray());
            }
        }
        return (slots, debits.ToArray());
    }

    private static void Place(GeneBankSlot[] slots, string snapshot, long quantity, int limit)
    {
        for (int i = 0; i < slots.Length && quantity > 0; i++)
        {
            var slot = slots[i];
            if (slot.Snapshot != snapshot) continue;
            int amount = (int)Math.Min(quantity, Math.Max(0, slot.Capacity - slot.Count));
            slots[i] = slot with { Count = slot.Count + amount };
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
