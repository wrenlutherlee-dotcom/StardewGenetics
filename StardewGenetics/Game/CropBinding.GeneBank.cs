using StardewGenetics.Persistence;
using StardewModdingAPI;
using StardewValley;
using SObject = StardewValley.Object;

namespace StardewGenetics.Game;

internal static partial class CropBinding
{
    private const string BankKey = "StardewGenetics.Core/GeneBank1";

    // 不缓存跨存档库存；损坏数据保持原样，禁止写入。
    private static bool TryLoadBank(out GeneBank? bank)
    {
        bank = null;
        if (!Context.IsWorldReady || !Context.IsMainPlayer) return false;
        if (!Game1.getFarm().modData.TryGetValue(BankKey, out var raw))
        {
            bank = new GeneBank();
            return true;
        }
        return GeneBank.TryDecode(raw, out bank);
    }

    private static bool BankMaterial(Item item)
    {
        if (item is not SObject obj || obj.bigCraftable.Value || item.Stack <= 0) return false;
        if (item.ItemId == GameteId) return ReadGamete(item, out _);
        if (!item.modData.TryGetValue(GenomeKey, out var raw) || !binding.TryDecode(raw, out var genome))
            return false;
        if (item.ItemId == SeedlingId) return ReadSeedling(item, out _);
        if (item.ItemId == AbnormalId) return true;
        return item.ItemId == genome.SourceId && (IsSeed(item) || genetics.IsAsexualProduct(genome.SourceId)) ||
            Crop.TryGetData(genome.SourceId, out var crop) &&
            (item.ItemId == crop.HarvestItemId || item.QualifiedItemId == crop.HarvestItemId);
    }

    // 当前仅接受普通对象；带特殊原生状态的子类不进入基础快照。
    private static bool TryBankSnapshot(Item item, out string raw)
    {
        raw = "";
        if (item.GetType() != typeof(SObject) || !BankMaterial(item)) return false;
        var snapshot = new GeneBankSnapshot(item.QualifiedItemId, item.Quality,
            item.modData.Pairs.ToDictionary(p => p.Key, p => p.Value));
        raw = snapshot.Encode();
        return true;
    }

    // 批量与一键存入共用入口。先准备所有快照，再提交库存及背包变更。
    private static long DepositBankSlots(Farmer player, IEnumerable<(int Slot, int Quantity)> requested)
    {
        if (!Context.IsMainPlayer || !ReferenceEquals(player, Game1.player) ||
            !TryLoadBank(out var bank) || bank == null) return 0;
        var changes = new List<(int Slot, Item Item, int Quantity)>();
        foreach (var request in requested.GroupBy(r => r.Slot))
        {
            int slot = request.Key;
            if (slot < 0 || slot >= player.Items.Count || player.Items[slot] is not Item item ||
                !TryBankSnapshot(item, out var raw)) continue;
            long wanted = request.Sum(r => (long)Math.Max(0, r.Quantity));
            int count = (int)Math.Min(item.Stack, wanted);
            if (count == 0) continue;
            bank.Deposit(raw, count);
            changes.Add((slot, item, count));
        }
        if (changes.Count == 0) return 0;
        string encoded = bank.Encode();
        Game1.getFarm().modData[BankKey] = encoded;
        foreach (var change in changes)
        {
            if (change.Quantity == change.Item.Stack) player.Items[change.Slot] = null;
            else change.Item.Stack -= change.Quantity;
        }
        return changes.Sum(c => (long)c.Quantity);
    }

    private static long DepositAllBankMaterials(Farmer player) =>
        DepositBankSlots(player, Enumerable.Range(0, player.Items.Count)
            .Select(i => (i, player.Items[i]?.Stack ?? 0)));

    // 恢复失败时保留库存；不使用默认模板替换原始遗传数据。
    private static Item? RestoreBankItem(string raw)
    {
        if (!GeneBankSnapshot.TryDecode(raw, out var snapshot) || snapshot == null) return null;
        var item = ItemRegistry.Create(snapshot.QualifiedItemId, 1, snapshot.Quality, allowNull: true);
        if (item == null || item.GetType() != typeof(SObject)) return null;
        item.modData.Clear();
        foreach (var pair in snapshot.Metadata) item.modData[pair.Key] = pair.Value;
        return TryBankSnapshot(item, out var restored) && restored == snapshot.Encode() ? item : null;
    }

    // 只处理完全一致的合法堆叠与空格。混合确认由后续独立流程处理。
    private static long WithdrawBankSafe(Farmer player, IEnumerable<Guid> scope, long quantity)
    {
        if (quantity <= 0 || !Context.IsMainPlayer || !ReferenceEquals(player, Game1.player) ||
            !TryLoadBank(out var bank) || bank == null) return 0;
        long total = 0;
        foreach (var part in bank.Plan(scope, quantity))
        {
            var entry = bank.Entries.First(e => e.Id == part.Id);
            var source = RestoreBankItem(entry.Snapshot);
            if (source == null) continue;
            long remaining = part.Quantity;
            for (int i = 0; i < player.Items.Count && remaining > 0; i++)
            {
                if (player.Items[i] is not Item target || !TryBankSnapshot(target, out var raw) ||
                    raw != entry.Snapshot || !target.canStackWith(source)) continue;
                int count = (int)Math.Min(remaining, Math.Max(0, target.maximumStackSize() - target.Stack));
                if (count <= 0) continue;
                target.Stack += count;
                remaining -= count;
            }
            for (int i = 0; i < player.Items.Count && remaining > 0; i++)
            {
                if (player.Items[i] != null) continue;
                var copy = RestoreBankItem(entry.Snapshot);
                if (copy == null) break;
                int count = (int)Math.Min(remaining, copy.maximumStackSize());
                if (count <= 0) break;
                copy.Stack = count;
                player.Items[i] = copy;
                remaining -= count;
            }
            long delivered = part.Quantity - remaining;
            if (delivered > 0)
            {
                bank.Debit(part.Id, delivered);
                total += delivered;
                Game1.getFarm().modData[BankKey] = bank.Encode();
            }
        }
        return total;
    }
}
