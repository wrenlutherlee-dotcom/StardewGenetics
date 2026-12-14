using StardewGenetics.Persistence;
using StardewModdingAPI;
using StardewValley;

namespace StardewGenetics.Game;

internal static partial class CropBinding
{
    // 主机从自己的日志读取事务，不接受客户端提供的库存结果。
    private static GeneBankTransferRecord? FindHostBankTransfer(Guid id, long playerId)
    {
        if (!Context.IsWorldReady || !Context.IsMainPlayer ||
            !Game1.getFarm().modData.TryGetValue(BankJournalKey, out var raw) ||
            !GeneBankTransferJournal.TryDecode(raw, out var records)) return null;
        return records.SingleOrDefault(r => r.Id == id && r.PlayerId == playerId);
    }

    // 回执可能先于背包同步到达；证据不足时保持原阶段，不重复交接。
    private static bool TryConfirmHostBankHandoff(Guid id, long playerId)
    {
        var record = FindHostBankTransfer(id, playerId);
        if (record == null || bankTransactionFaulted) return false;
        if (record.Phase == GeneBankTransferPhase.Committed) return true;
        if (record.Phase != GeneBankTransferPhase.HandoffStarted &&
            record.Phase != GeneBankTransferPhase.HandoffConfirmed) return false;
        var player = Game1.getOnlineFarmers().FirstOrDefault(f => f.UniqueMultiplayerID == playerId);
        if (player == null || !BankTransferSlotsMatch(player, record, true) ||
            !TryReadBank(out var bank) || bank == null) return false;
        string current = bank.Encode();
        if (record.Phase == GeneBankTransferPhase.HandoffStarted)
        {
            if (current != record.BankBefore ||
                !TryAdvanceBankTransfer(id, playerId, record.Phase, GeneBankTransferPhase.HandoffConfirmed)) return false;
        }
        else if (current != record.BankBefore && current != record.BankAfter) return false;
        try
        {
            // 已确认阶段允许识别库存已写入但阶段尚未更新的情况。
            if (current != record.BankAfter) Game1.getFarm().modData[BankKey] = record.BankAfter;
            return TryAdvanceBankTransfer(id, playerId, GeneBankTransferPhase.HandoffConfirmed,
                GeneBankTransferPhase.Committed);
        }
        catch (Exception error)
        {
            log.Log("Gene Bank commit interrupted; journal retained: " + error, LogLevel.Error);
            return false;
        }
    }

    private const string BankAppliedReceiptKey = "StardewGenetics.Core/GeneBankApplied1";

    private static bool HasBankAppliedReceipt(Farmer player, Guid id) =>
        player.modData.TryGetValue(BankAppliedReceiptKey, out var raw) &&
        Guid.TryParse(raw, out var applied) && applied == id;

    private static string BankApplyingReceipt(Guid id) => "applying:" + id.ToString("D");

    private static bool HasBankApplyingReceipt(Farmer player, Guid id) =>
        player.modData.TryGetValue(BankAppliedReceiptKey, out var raw) && raw == BankApplyingReceipt(id);

    // 库存先写入后态，保留日志直至提交完成。中途保存后可以按相同证据继续。
    private static bool TryRecoverBankHandoff(GeneBankTransferRecord record, bool? requested = null)
    {
        if (!Context.IsMainPlayer || bankTransactionFaulted ||
            Game1.getOnlineFarmers().FirstOrDefault(f => f.UniqueMultiplayerID == record.PlayerId) is not { } player ||
            !TryReadBank(out var bank) || bank == null) return false;
        var data = Game1.getFarm().modData;
        if (!data.TryGetValue(BankJournalKey, out var raw)) return false;
        string current = bank.Encode();
        bool receipt = HasBankAppliedReceipt(player, record.Id);
        bool before = BankTransferSlotsMatch(player, record, false);
        bool after = BankTransferSlotsMatch(player, record, true);
        bool stopped = hostStoppedHandoffs.TryGetValue((record.PlayerId, record.Id), out bool stoppedInSession) &&
            !HasBankApplyingReceipt(player, record.Id);
        bool? outcome = GeneBankTransferJournal.RecoveryOutcome(record, current, receipt, stopped, before, after, stoppedInSession);
        if (outcome is not bool commit || requested is bool choice && choice != commit) return false;
        string desired = commit ? record.BankAfter : record.BankBefore;
        if (!GeneBankTransferJournal.TryResolve(raw, record.Id, record.PlayerId, commit, desired,
            !commit, commit, out var updated)) return false;

        try
        {
            if (current != desired) data[BankKey] = desired;
            data[BankJournalKey] = updated;
        }
        catch (Exception error)
        {
            log.Log("Gene Bank recovery interrupted; journal retained: " + error, LogLevel.Error);
            return false;
        }
        hostStoppedHandoffs.Remove((record.PlayerId, record.Id));
        bankJournalWarningLogged = false;
        SendTransferMessage(new BankStatusReply { RequestId = record.Id, Available = commit },
            BankTransferReply, record.PlayerId);
        return true;
    }

    // 恢复诊断只读；槽位证据不足时不推断物品去向。
    private static string DescribeBankRecovery(GeneBankTransferRecord record)
    {
        var player = Game1.getOnlineFarmers().FirstOrDefault(f => f.UniqueMultiplayerID == record.PlayerId);
        if (player == null) return "player offline";
        if (!TryReadBank(out var bank) || bank == null) return "bank unreadable";
        string current = bank.Encode();
        bool before = BankTransferSlotsMatch(player, record, false);
        bool after = BankTransferSlotsMatch(player, record, true);
        return $"inventory before={before}, after={after}; bank before={current == record.BankBefore}, after={current == record.BankAfter}";
    }

    // 核对真实背包；不使用客户端声明替代实际物品证据。
    private static bool BankTransferSlotsMatch(Farmer player, GeneBankTransferRecord record, bool after) =>
        player.UniqueMultiplayerID == record.PlayerId && BankSlotsMatch(player, record.Slots, after);

    private static bool BankSlotsMatch(Farmer player, IEnumerable<GeneBankSlotEvidence> slots, bool after)
    {
        foreach (var slot in slots)
        {
            if (slot.Slot < 0 || slot.Slot >= BankInventorySize(player)) return false;
            var item = player.Items[slot.Slot];
            int count = after ? slot.AfterCount : slot.BeforeCount;
            string? snapshot = after ? slot.After : slot.Before;
            if (count == 0)
            {
                if (item != null || snapshot != null) return false;
                continue;
            }
            if (item == null || item.Stack != count || !TryBankSnapshot(item, out var raw) ||
                raw != snapshot) return false;
            var restored = RestoreBankItem(raw);
            if (restored == null || !BankNativeStateMatches(item, restored)) return false;
        }
        return true;
    }

    // 仅背包所有者执行；先完整构建替换计划，再修改实际槽位。
    // 调用方必须先确认主机已记录 HandoffStarted，失败后不得盲目重试。
    private static bool TryApplyOwnedBankHandoff(GeneBankTransferRecord record)
    {
        if (!Context.IsWorldReady || record.Phase != GeneBankTransferPhase.HandoffStarted ||
            !BankTransferSlotsMatch(Game1.player, record, false)) return false;
        // 交接前再次验证完整事务证据及数量守恒，避免无效计划修改背包。
        if (!GeneBankTransferJournal.TryDecode(GeneBankTransferJournal.Encode(new[] { record }), out _))
            return false;
        var player = Game1.player;
        var replacements = new List<(int Slot, Item? Item)>();
        foreach (var slot in record.Slots)
        {
            if (slot.AfterCount == 0)
            {
                replacements.Add((slot.Slot, null));
                continue;
            }
            if (slot.After == null) return false;
            var item = RestoreBankItem(slot.After);
            if (item == null || slot.AfterCount > item.maximumStackSize()) return false;
            item.Stack = slot.AfterCount;
            replacements.Add((slot.Slot, item));
        }
        if (!BankTransferSlotsMatch(player, record, false)) return false;
        var originals = replacements.Select(p => (p.Slot, Item: player.Items[p.Slot])).ToArray();
        bool hadReceipt = player.modData.TryGetValue(BankAppliedReceiptKey, out var previousReceipt);
        try
        {
            player.modData[BankAppliedReceiptKey] = BankApplyingReceipt(record.Id);
            foreach (var replacement in replacements)
                player.Items[replacement.Slot] = replacement.Item;
            if (!BankTransferSlotsMatch(player, record, true))
                throw new InvalidOperationException("Handoff evidence mismatch");
            player.modData[BankAppliedReceiptKey] = record.Id.ToString("D");
            return true;
        }
        catch (Exception error)
        {
            try
            {
                foreach (var original in originals) player.Items[original.Slot] = original.Item;
                if (!BankTransferSlotsMatch(player, record, false))
                    log.Log("Gene Bank handoff rollback evidence mismatch; host recovery required.", LogLevel.Error);
                else if (hadReceipt) player.modData[BankAppliedReceiptKey] = previousReceipt!;
                else player.modData.Remove(BankAppliedReceiptKey);
            }
            catch (Exception rollback)
            {
                log.Log("Gene Bank handoff rollback failed: " + rollback, LogLevel.Error);
            }
            log.Log("Gene Bank handoff failed; host recovery required: " + error, LogLevel.Error);
            return false;
        }
    }
}
