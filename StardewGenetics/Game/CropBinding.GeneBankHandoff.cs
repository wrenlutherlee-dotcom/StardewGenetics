using StardewGenetics.Persistence;
using StardewModdingAPI;
using StardewValley;

namespace StardewGenetics.Game;

internal static partial class CropBinding
{
    // 核对真实背包；不使用客户端声明替代实际物品证据。
    private static bool BankTransferSlotsMatch(Farmer player, GeneBankTransferRecord record, bool after)
    {
        if (player.UniqueMultiplayerID != record.PlayerId) return false;
        foreach (var slot in record.Slots)
        {
            if (slot.Slot < 0 || slot.Slot >= player.Items.Count) return false;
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
        try
        {
            foreach (var replacement in replacements)
                player.Items[replacement.Slot] = replacement.Item;
            if (BankTransferSlotsMatch(player, record, true)) return true;
            throw new InvalidOperationException("Handoff evidence mismatch");
        }
        catch (Exception error)
        {
            try
            {
                foreach (var original in originals) player.Items[original.Slot] = original.Item;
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
