using System.Text.Json;

namespace StardewGenetics.Persistence;

/// <summary>独立库存记录。物品快照由游戏适配层完整编码，不使用展示分组作为身份。</summary>
public sealed record GeneBankEntry(Guid Id, string Snapshot, long Quantity, bool Favorite, bool Locked);

/// <summary>按存入顺序保存独立记录；所有变更由主机串行执行。</summary>
public sealed class GeneBank
{
    private readonly List<GeneBankEntry> entries = new();

    /// <summary>返回不可修改的库存快照。</summary>
    public IReadOnlyList<GeneBankEntry> Entries => entries.ToArray();

    /// <summary>存入完整物品快照。独立记录保留原始存入顺序。</summary>
    public Guid Deposit(string snapshot, long quantity)
    {
        if (string.IsNullOrWhiteSpace(snapshot)) throw new ArgumentException(nameof(snapshot));
        if (quantity <= 0) throw new ArgumentOutOfRangeException(nameof(quantity));
        var id = Guid.NewGuid();
        entries.Add(new(id, snapshot, quantity, false, false));
        return id;
    }

    /// <summary>在指定展示分组中按品质升序规划，最低可用品质内优先选择足量单条记录，否则先进先出。锁定记录不参与。</summary>
    public IReadOnlyList<(Guid Id, long Quantity)> Plan(IEnumerable<Guid> scope, long quantity)
    {
        if (quantity <= 0) throw new ArgumentOutOfRangeException(nameof(quantity));
        var ids = scope.ToHashSet();
        var eligible = entries.Where(e => !e.Locked && ids.Contains(e.Id))
            .OrderBy(e => GeneBankSnapshot.TryDecode(e.Snapshot, out var snapshot) && snapshot != null
                ? snapshot.Quality : int.MaxValue).ToArray();
        // 仅在最低可用品质内优先保留单条记录，不能跳过低品质库存。
        var lowest = eligible.FirstOrDefault();
        int Quality(GeneBankEntry entry) =>
            GeneBankSnapshot.TryDecode(entry.Snapshot, out var snapshot) && snapshot != null
                ? snapshot.Quality : int.MaxValue;
        var single = lowest == null ? null : eligible.FirstOrDefault(e =>
            Quality(e) == Quality(lowest) && e.Quantity >= quantity);
        if (single != null) return new[] { (single.Id, quantity) };
        var result = new List<(Guid, long)>();
        foreach (var entry in eligible)
        {
            long take = Math.Min(quantity, entry.Quantity);
            result.Add((entry.Id, take));
            quantity -= take;
            if (quantity == 0) break;
        }
        return result;
    }

    /// <summary>仅扣除实际交付数量；拒绝无效或锁定记录。</summary>
    public bool Debit(Guid id, long delivered)
    {
        int i = entries.FindIndex(e => e.Id == id);
        if (i < 0 || delivered <= 0 || entries[i].Locked || delivered > entries[i].Quantity) return false;
        var entry = entries[i];
        if (delivered == entry.Quantity) entries.RemoveAt(i);
        else entries[i] = entry with { Quantity = entry.Quantity - delivered };
        return true;
    }

    /// <summary>设置独立库存记录的收藏和锁定状态，不修改物品快照。</summary>
    public bool SetFlags(Guid id, bool favorite, bool locked)
    {
        int i = entries.FindIndex(e => e.Id == id);
        if (i < 0) return false;
        entries[i] = entries[i] with { Favorite = favorite, Locked = locked };
        return true;
    }

    // 缺失字段或重复字段不能静默降级为默认值。
    private static bool HasExactFields(JsonElement element, params string[] fields)
    {
        if (element.ValueKind != JsonValueKind.Object) return false;
        var remaining = fields.ToHashSet(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
            if (!remaining.Remove(property.Name)) return false;
        return remaining.Count == 0;
    }

    private sealed record SaveData(int Version, GeneBankEntry[] Entries);

    /// <summary>保存版本化库存及原始顺序。</summary>
    public string Encode() => JsonSerializer.Serialize(new SaveData(1, entries.ToArray()));

    /// <summary>损坏或未知版本返回失败，调用方不得覆盖原始存档。</summary>
    public static bool TryDecode(string raw, out GeneBank? bank)
    {
        bank = null;
        try
        {
            if (string.IsNullOrWhiteSpace(raw)) return false;
            using var document = JsonDocument.Parse(raw);
            var root = document.RootElement;
            if (!HasExactFields(root, "Version", "Entries") ||
                root.GetProperty("Entries").ValueKind != JsonValueKind.Array) return false;
            foreach (var record in root.GetProperty("Entries").EnumerateArray())
                if (!HasExactFields(record, "Id", "Snapshot", "Quantity", "Favorite", "Locked"))
                    return false;
            var data = JsonSerializer.Deserialize<SaveData>(raw);
            if (data is not { Version: 1, Entries: not null }) return false;
            var ids = new HashSet<Guid>();
            foreach (var entry in data.Entries)
                if (entry == null || entry.Id == Guid.Empty || !ids.Add(entry.Id) ||
                    entry.Quantity <= 0 || string.IsNullOrWhiteSpace(entry.Snapshot)) return false;
            bank = new GeneBank();
            bank.entries.AddRange(data.Entries);
            return true;
        }
        catch (JsonException) { return false; }
    }
}
