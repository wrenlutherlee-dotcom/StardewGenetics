using System.Text.Json;
using System.Text.Json.Serialization;

namespace StardewGenetics.Persistence;

/// <summary>物品交接方向。</summary>
public enum GeneBankTransferDirection { Deposit, Withdraw, DepositFavorite, WithdrawExact, WithdrawMixed, WithdrawSeedling }

/// <summary>交接前后的槽位证据；空槽以 null 快照和零数量表示。</summary>
public sealed record GeneBankSlotEvidence(int Slot, string? Before, int BeforeCount, string? After, int AfterCount);

/// <summary>版本化事务日志记录；库存快照保留原始编码。</summary>
public sealed record GeneBankTransferRecord(Guid Id, long PlayerId, GeneBankTransferDirection Direction,
    GeneBankTransferPhase Phase, string BankBefore, string BankAfter, GeneBankSlotEvidence[] Slots)
{
    /// <summary>新交接在背包持有者的存档数据中留存执行回执。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ReceiptRequired { get; init; }
}

/// <summary>事务日志编码及严格恢复；损坏数据不得覆盖。</summary>
public static class GeneBankTransferJournal
{
    private sealed record SaveData(int Version, GeneBankTransferRecord[] Records);

    private static bool ValidSlot(string? snapshot, int count) =>
        count == 0 ? snapshot == null : count > 0 && !string.IsNullOrWhiteSpace(snapshot);

    internal static bool IsDeposit(GeneBankTransferDirection direction) =>
        direction is GeneBankTransferDirection.Deposit or GeneBankTransferDirection.DepositFavorite;

    // 使用 decimal 累加，避免多个 long 库存记录相加溢出。
    internal static bool ConservesQuantity(GeneBankTransferRecord record)
    {
        if (!GeneBank.TryDecode(record.BankBefore, out var before) || before == null ||
            !GeneBank.TryDecode(record.BankAfter, out var after) || after == null) return false;
        decimal bankDelta = after.Entries.Sum(e => (decimal)e.Quantity) - before.Entries.Sum(e => (decimal)e.Quantity);
        decimal slotDelta = record.Slots.Sum(s => (decimal)s.AfterCount - s.BeforeCount);
        if (IsDeposit(record.Direction) && record.Slots.Any(s => s.Before == null)) return false;
        var oldEntries = before.Entries.ToDictionary(e => e.Id);
        var newEntries = after.Entries.ToDictionary(e => e.Id);
        if (IsDeposit(record.Direction))
        {
            if (oldEntries.Values.Any(e => !newEntries.TryGetValue(e.Id, out var next) || next != e))
                return false;
            if (record.Slots.Any(s => s.AfterCount > 0 && s.Before != s.After)) return false;
            var removed = record.Slots.GroupBy(s => s.Before!).ToDictionary(g => g.Key,
                g => g.Sum(s => (decimal)s.BeforeCount - s.AfterCount), StringComparer.Ordinal);
            var added = newEntries.Values.Where(e => !oldEntries.ContainsKey(e.Id)).ToArray();
            bool favorite = record.Direction == GeneBankTransferDirection.DepositFavorite;
            if (added.Any(e => e.Favorite != favorite || e.Locked || e.Recipient.HasValue)) return false;
            var deposited = added.GroupBy(e => e.Snapshot).ToDictionary(g => g.Key,
                g => g.Sum(e => (decimal)e.Quantity), StringComparer.Ordinal);
            if (removed.Count != deposited.Count ||
                removed.Any(p => !deposited.TryGetValue(p.Key, out var count) || count != p.Value)) return false;
        }
        else
        {
            if (newEntries.Values.Any(e => !oldEntries.TryGetValue(e.Id, out var old) ||
                e.Quantity > old.Quantity || e.Snapshot != old.Snapshot ||
                e.Favorite != old.Favorite || e.Locked != old.Locked || e.Recipient != old.Recipient)) return false;
            if (oldEntries.Values.Any(e => e.Locked &&
                (!newEntries.TryGetValue(e.Id, out var next) || next != e))) return false;
            var changedEntries = oldEntries.Values.Where(e => e.Quantity != (newEntries.GetValueOrDefault(e.Id)?.Quantity ?? 0)).ToArray();
            if (record.Direction == GeneBankTransferDirection.WithdrawSeedling)
            {
                if (changedEntries.Length != 1 || changedEntries[0].Recipient != record.PlayerId ||
                    record.Slots.Length != 1 || record.Slots[0].Before != null) return false;
            }
            else if (changedEntries.Any(e => e.Recipient.HasValue)) return false;

            // 历史 Withdraw 保留旧日志规则，新事务检查每类物品的交付证据。
            if (record.Direction is GeneBankTransferDirection.WithdrawExact or GeneBankTransferDirection.WithdrawMixed
                or GeneBankTransferDirection.WithdrawSeedling)
            {
                bool mixed = record.Direction == GeneBankTransferDirection.WithdrawMixed &&
                    record.Slots.Any(s => s.Before != null);
                if (record.Slots.Any(s => s.After == null || (mixed
                    ? s.Before == null || !GeneBankSnapshot.IsMixedReplacement(s.Before, s.After)
                    : s.Before != null && s.Before != s.After))) return false;

                string? Key(string snapshot) => mixed ? GeneBankSnapshot.MixKey(snapshot) : snapshot;
                var debited = changedEntries
                    .Select(e => (e.Snapshot, Quantity: e.Quantity - (newEntries.GetValueOrDefault(e.Id)?.Quantity ?? 0)))
                    .Where(e => e.Quantity > 0).GroupBy(e => Key(e.Snapshot))
                    .ToArray();
                var delivered = record.Slots.GroupBy(s => Key(s.After!)).ToArray();
                if (debited.Any(g => g.Key == null) || delivered.Any(g => g.Key == null) ||
                    debited.Length != delivered.Length) return false;
                var amounts = delivered.ToDictionary(g => g.Key!, g => g.Sum(s => (decimal)s.AfterCount - s.BeforeCount));
                if (debited.Any(g => !amounts.TryGetValue(g.Key!, out var count) ||
                    count != g.Sum(e => (decimal)e.Quantity))) return false;
            }
        }
        return bankDelta + slotDelta == 0 &&
            (IsDeposit(record.Direction)
                ? bankDelta > 0 && record.Slots.All(s => s.AfterCount < s.BeforeCount)
                : bankDelta < 0 && record.Slots.All(s => s.AfterCount > s.BeforeCount));
    }

    private static bool Valid(GeneBankTransferRecord record) =>
        record != null && record.Id != Guid.Empty &&
        Enum.IsDefined(typeof(GeneBankTransferDirection), record.Direction) &&
        Enum.IsDefined(typeof(GeneBankTransferPhase), record.Phase) &&
        GeneBank.TryDecode(record.BankBefore, out _) && GeneBank.TryDecode(record.BankAfter, out _) &&
        record.Slots != null && record.Slots.Length > 0 &&
        record.Slots.All(s => s != null && s.Slot >= 0 &&
            ValidSlot(s.Before, s.BeforeCount) && ValidSlot(s.After, s.AfterCount)) &&
        record.Slots.Select(s => s.Slot).Distinct().Count() == record.Slots.Length && ConservesQuantity(record);

    private static bool ValidRecords(GeneBankTransferRecord[] records) =>
        records.All(Valid) && records.Select(r => r.Id).Distinct().Count() == records.Length;

    private static bool Exact(JsonElement element, params string[] names)
    {
        if (element.ValueKind != JsonValueKind.Object) return false;
        var remaining = names.ToHashSet(StringComparer.Ordinal);
        return element.EnumerateObject().All(p => remaining.Remove(p.Name)) && remaining.Count == 0;
    }

    /// <summary>仅在没有未完成事务时追加准备记录，拒绝重复身份。</summary>
    public static bool TryAppend(string raw, GeneBankTransferRecord record, out string updated)
    {
        updated = raw;
        if (!TryDecode(raw, out var records) || !Valid(record) ||
            record.Phase != GeneBankTransferPhase.Prepared ||
            records.Any(r => r.Id == record.Id ||
                (r.Phase != GeneBankTransferPhase.Committed && r.Phase != GeneBankTransferPhase.Cancelled))) return false;
        updated = Encode(records.Append(record));
        return true;
    }

    /// <summary>按事务身份及预期阶段更新，保留原始交接证据。</summary>
    public static bool TryAdvance(string raw, Guid id, long playerId, GeneBankTransferPhase expected,
        GeneBankTransferPhase next, out string updated)
    {
        updated = raw;
        if (!TryDecode(raw, out var records) || !GeneBankTransfer.CanAdvance(expected, next)) return false;
        int index = Array.FindIndex(records, r => r.Id == id && r.PlayerId == playerId && r.Phase == expected);
        if (index < 0) return false;
        records[index] = records[index] with { Phase = next };
        updated = Encode(records);
        return true;
    }

    /// <summary>根据已同步的交接回执与库存证据判断恢复结果。空值表示仍需保留事务。</summary>
    public static bool? RecoveryOutcome(GeneBankTransferRecord record, string currentBank,
        bool appliedReceipt, bool stopped, bool slotsBefore, bool slotsAfter, bool stoppedInSession = false)
    {
        if (record.Phase != GeneBankTransferPhase.RecoveryRequired ||
            (currentBank != record.BankBefore && currentBank != record.BankAfter)) return null;
        if (slotsAfter && !slotsBefore &&
            (record.ReceiptRequired ? appliedReceipt : currentBank == record.BankAfter)) return true;
        // 跨会话恢复还要核对背包，避免把只同步了一部分的数据当成完整交接。
        if (!appliedReceipt && stopped && currentBank == record.BankBefore &&
            ((slotsBefore && !slotsAfter) || (record.ReceiptRequired && stoppedInSession))) return false;
        return null;
    }

    /// <summary>显式恢复仅接受唯一匹配的完整前态或后态，不修改物品或库存。</summary>
    public static bool TryResolve(string raw, Guid id, long playerId, bool commit,
        string currentBank, bool slotsBefore, bool slotsAfter, out string updated)
    {
        updated = raw;
        if (!TryDecode(raw, out var records)) return false;
        int index = Array.FindIndex(records, r => r.Id == id && r.PlayerId == playerId &&
            r.Phase == GeneBankTransferPhase.RecoveryRequired);
        if (index < 0 || slotsBefore == slotsAfter) return false;
        var record = records[index];
        if (commit ? !slotsAfter || currentBank != record.BankAfter :
            !slotsBefore || currentBank != record.BankBefore) return false;
        records[index] = record with { Phase = commit ? GeneBankTransferPhase.Committed : GeneBankTransferPhase.Cancelled };
        updated = Encode(records);
        return true;
    }

    /// <summary>编码前检查记录完整性。</summary>
    public static string Encode(IEnumerable<GeneBankTransferRecord> records)
    {
        var array = records.ToArray();
        if (!ValidRecords(array)) throw new ArgumentException(nameof(records));
        return JsonSerializer.Serialize(new SaveData(1, array));
    }

    /// <summary>严格解码；不自动改变任何事务阶段。</summary>
    public static bool TryDecode(string raw, out GeneBankTransferRecord[] records)
    {
        records = Array.Empty<GeneBankTransferRecord>();
        if (string.IsNullOrWhiteSpace(raw)) return false;
        try
        {
            using var doc = JsonDocument.Parse(raw);
            var root = doc.RootElement;
            if (!Exact(root, "Version", "Records") || root.GetProperty("Records").ValueKind != JsonValueKind.Array) return false;
            foreach (var record in root.GetProperty("Records").EnumerateArray())
            {
                bool exact = record.ValueKind == JsonValueKind.Object &&
                    record.TryGetProperty("ReceiptRequired", out var receipt)
                    ? receipt.ValueKind == JsonValueKind.True &&
                        Exact(record, "Id", "PlayerId", "Direction", "Phase", "BankBefore", "BankAfter", "Slots", "ReceiptRequired")
                    : Exact(record, "Id", "PlayerId", "Direction", "Phase", "BankBefore", "BankAfter", "Slots");
                if (!exact ||
                    record.GetProperty("Slots").ValueKind != JsonValueKind.Array) return false;
                foreach (var slot in record.GetProperty("Slots").EnumerateArray())
                    if (!Exact(slot, "Slot", "Before", "BeforeCount", "After", "AfterCount")) return false;
            }
            var data = JsonSerializer.Deserialize<SaveData>(raw);
            if (data is not { Version: 1, Records: not null } || !ValidRecords(data.Records)) return false;
            records = data.Records;
            return true;
        }
        catch (JsonException) { return false; }
    }
}
