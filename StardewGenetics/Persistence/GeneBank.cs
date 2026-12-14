using System.Text.Json;
using System.Text.Json.Serialization;

namespace StardewGenetics.Persistence;

/// <summary>独立库存记录。物品快照由游戏适配层完整编码，不使用展示分组作为身份。</summary>
public sealed record GeneBankEntry(Guid Id, string Snapshot, long Quantity, bool Favorite, bool Locked)
{
    /// <summary>断线时暂存的实验植株只可交付给原请求人。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? Recipient { get; init; }
}

/// <summary>按存入顺序保存独立记录；所有变更由主机串行执行。</summary>
public sealed class GeneBank
{
    private readonly List<GeneBankEntry> entries = new();

    /// <summary>返回不可修改的库存快照。</summary>
    public IReadOnlyList<GeneBankEntry> Entries => entries.ToArray();

    /// <summary>存入完整物品快照。独立记录保留原始存入顺序。</summary>
    public Guid Deposit(string snapshot, long quantity, bool favorite = false)
    {
        if (string.IsNullOrWhiteSpace(snapshot)) throw new ArgumentException(nameof(snapshot));
        if (quantity <= 0) throw new ArgumentOutOfRangeException(nameof(quantity));
        var id = Guid.NewGuid();
        entries.Add(new(id, snapshot, quantity, favorite, false));
        return id;
    }

    /// <summary>按请求编号存放待交付植株。重复请求不会重复创建库存。</summary>
    public bool TryHoldSeedling(Guid id, long recipient, string snapshot)
    {
        if (id == Guid.Empty || recipient == 0 || entries.Any(e => e.Id == id || e.Recipient == recipient) ||
            !GeneBankSnapshot.TryDecode(snapshot, out var item) || item?.QualifiedItemId != "(O)StardewGenetics.Core_Seedling")
            return false;
        entries.Add(new(id, snapshot, 1, false, false) { Recipient = recipient });
        return true;
    }

    /// <summary>读取快照品质。无法读取的旧记录排在最后。</summary>
    internal static int QualityOf(GeneBankEntry entry) =>
        GeneBankSnapshot.TryDecode(entry.Snapshot, out var snapshot) && snapshot != null
            ? snapshot.Quality : int.MaxValue;

    internal IEnumerable<IGrouping<int, GeneBankEntry>> QualityTiers(IEnumerable<Guid> scope)
    {
        var ids = scope.ToHashSet();
        return entries.Where(e => !e.Locked && ids.Contains(e.Id)).GroupBy(QualityOf).OrderBy(g => g.Key);
    }

    /// <summary>按品质升序规划。每个品质内优先使用足量单条记录，否则先进先出。</summary>
    public IReadOnlyList<(Guid Id, long Quantity)> Plan(IEnumerable<Guid> scope, long quantity)
    {
        if (quantity <= 0) throw new ArgumentOutOfRangeException(nameof(quantity));
        var result = new List<(Guid, long)>();
        foreach (var tier in QualityTiers(scope))
        {
            if (tier.FirstOrDefault(e => e.Quantity >= quantity) is { } single)
            {
                result.Add((single.Id, quantity));
                break;
            }
            foreach (var entry in tier)
            {
                long take = Math.Min(quantity, entry.Quantity);
                result.Add((entry.Id, take));
                quantity -= take;
                if (quantity == 0) return result;
            }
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

    /// <summary>按预期状态更新单条记录的收藏标记，不改变原始快照。</summary>
    public bool TrySetFavorite(Guid id, bool expected, bool favorite)
    {
        int i = entries.FindIndex(e => e.Id == id);
        if (i < 0 || entries[i].Locked || entries[i].Recipient.HasValue || entries[i].Favorite != expected) return false;
        entries[i] = entries[i] with { Favorite = favorite };
        return true;
    }

    /// <summary>解除旧版库存标记，调用者必须先确认所有联机交接已结束。</summary>
    public bool ClearLegacyLocks()
    {
        bool changed = false;
        for (int i = 0; i < entries.Count; i++)
        {
            if (!entries[i].Locked) continue;
            entries[i] = entries[i] with { Locked = false };
            changed = true;
        }
        return changed;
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
            {
                bool valid = record.ValueKind == JsonValueKind.Object && record.TryGetProperty("Recipient", out var recipientField)
                    ? recipientField.ValueKind == JsonValueKind.Number && HasExactFields(record, "Id", "Snapshot", "Quantity", "Favorite", "Locked", "Recipient")
                    : HasExactFields(record, "Id", "Snapshot", "Quantity", "Favorite", "Locked");
                if (!valid) return false;
            }
            var data = JsonSerializer.Deserialize<SaveData>(raw);
            if (data is not { Version: 1, Entries: not null }) return false;
            var ids = new HashSet<Guid>();
            var recipients = new HashSet<long>();
            foreach (var entry in data.Entries)
                if (entry == null || entry.Id == Guid.Empty || !ids.Add(entry.Id) ||
                    entry.Quantity <= 0 || string.IsNullOrWhiteSpace(entry.Snapshot) ||
                    entry.Recipient is long recipient && (recipient == 0 || !recipients.Add(recipient) ||
                        entry.Quantity != 1 || entry.Locked || entry.Favorite ||
                        !GeneBankSnapshot.TryDecode(entry.Snapshot, out var item) ||
                        item?.QualifiedItemId != "(O)StardewGenetics.Core_Seedling")) return false;
            bank = new GeneBank();
            bank.entries.AddRange(data.Entries);
            return true;
        }
        catch (JsonException) { return false; }
    }
}
