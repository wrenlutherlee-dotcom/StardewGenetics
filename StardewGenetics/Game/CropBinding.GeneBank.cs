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
}
