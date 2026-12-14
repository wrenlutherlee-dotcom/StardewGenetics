using StardewGenetics.Persistence;
using StardewModdingAPI;
using StardewValley;
using SObject = StardewValley.Object;

namespace StardewGenetics.Game;

internal static partial class CropBinding
{
    private static bool bankTransactionFaulted;
    private const string BankKey = "StardewGenetics.Core/GeneBank1";
    private const string BankJournalKey = "StardewGenetics.Core/GeneBankTransferJournal1";
    private static bool bankJournalWarningLogged;

    // 仅主机可追加事务；已有未完成事务或损坏日志时拒绝。
    private static bool TryPrepareBankTransfer(GeneBankTransferRecord record)
    {
        if (!BankJournalAllowsWrites() || bankTransactionFaulted ||
            !TryReadBank(out var bank) || bank == null || bank.Encode() != record.BankBefore) return false;
        var data = Game1.getFarm().modData;
        string raw = data.TryGetValue(BankJournalKey, out var saved) ? saved :
            GeneBankTransferJournal.Encode(Array.Empty<GeneBankTransferRecord>());
        if (!GeneBankTransferJournal.TryAppend(raw, record, out var updated)) return false;
        data[BankJournalKey] = updated;
        return true;
    }

    // 专用阶段更新不经过普通写入隔离，但必须匹配事务及预期阶段。
    private static bool TryAdvanceBankTransfer(Guid id, long playerId, GeneBankTransferPhase expected,
        GeneBankTransferPhase next)
    {
        if (!Context.IsWorldReady || !Context.IsMainPlayer || bankTransactionFaulted) return false;
        var data = Game1.getFarm().modData;
        if (!data.TryGetValue(BankJournalKey, out var raw) ||
            !GeneBankTransferJournal.TryAdvance(raw, id, playerId, expected, next, out var updated)) return false;
        data[BankJournalKey] = updated;
        return true;
    }

    // 未完成交接与损坏日志均隔离写入；不覆盖原始日志。
    private static bool BankJournalAllowsWrites()
    {
        if (!Context.IsWorldReady || !Context.IsMainPlayer) return false;
        if (!Game1.getFarm().modData.TryGetValue(BankJournalKey, out var raw)) return true;
        bool valid = GeneBankTransferJournal.TryDecode(raw, out var records);
        bool safe = valid && records.All(record =>
            record.Phase == GeneBankTransferPhase.Committed ||
            record.Phase == GeneBankTransferPhase.Cancelled);
        if (!safe && !bankJournalWarningLogged)
        {
            bankJournalWarningLogged = true;
            log.Log("Gene Bank writes blocked: transfer journal is invalid or contains unresolved transactions. Original data preserved.", LogLevel.Error);
        }
        return safe;
    }

    // 不缓存跨存档库存；损坏数据保持原样，禁止写入。
    private static bool TryLoadBank(out GeneBank? bank)
    {
        bank = null;
        if (!BankJournalAllowsWrites()) return false;
        return TryReadBank(out bank);
    }

    // 客户端仅读取农场同步数据，不获得库存写入权限。
    private static bool TryReadBank(out GeneBank? bank)
    {
        bank = null;
        if (bankTransactionFaulted || !Context.IsWorldReady) return false;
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

    // 基础快照不保存加工来源、价格等原生状态；无法等价恢复时保留背包原件。
    private static bool BankNativeStateMatches(Item original, Item restored)
    {
        if (original is not SObject left || restored is not SObject right) return false;
        return left.Price == right.Price &&
            left.Edibility == right.Edibility &&
            left.preserve.Value == right.preserve.Value &&
            left.preservedParentSheetIndex.Value == right.preservedParentSheetIndex.Value;
    }

    // 所有背包事务统一经过权限边界；远程背包尚未建立所有权交接协议。
    private static bool CanCommitBankPlayer(Farmer player) =>
        Context.IsWorldReady && Context.IsMainPlayer && !bankTransactionFaulted &&
        ReferenceEquals(player, Game1.player) && BankJournalAllowsWrites();

    // 批量与一键存入共用入口。先准备所有快照，再提交库存及背包变更。
    private static long DepositBankSlots(Farmer player, IEnumerable<(int Slot, int Quantity)> requested)
    {
        if (!CanCommitBankPlayer(player) ||
            !TryLoadBank(out var bank) || bank == null) return 0;
        var changes = new List<(int Slot, Item Item, int Quantity)>();
        foreach (var request in requested.GroupBy(r => r.Slot))
        {
            int slot = request.Key;
            if (slot < 0 || slot >= player.Items.Count || player.Items[slot] is not Item item ||
                !TryBankSnapshot(item, out var raw)) continue;
            // 在扣除背包之前验证当前物品注册表能够恢复该快照。
            var restored = RestoreBankItem(raw);
            if (restored == null || !BankNativeStateMatches(item, restored)) continue;
            long wanted = request.Sum(r => (long)Math.Max(0, r.Quantity));
            int count = (int)Math.Min(item.Stack, wanted);
            if (count == 0) continue;
            bank.Deposit(raw, count);
            changes.Add((slot, item, count));
        }
        if (changes.Count == 0) return 0;
        string encoded = bank.Encode();
        if (!CommitBankInventory(player, encoded, changes.Select(change =>
            (change.Slot, (Item?)change.Item, change.Item.Stack - change.Quantity)).ToArray()))
            return 0;
        return changes.Sum(c => (long)c.Quantity);
    }

    private static long DepositAllBankMaterials(Farmer player) =>
        DepositBankSlots(player, Enumerable.Range(0, player.Items.Count)
            .Select(i => (i, player.Items[i]?.Stack ?? 0)));

    // 恢复失败时保留库存；不使用默认模板替换原始遗传数据。
    private static Item? RestoreBankItem(string raw)
    {
        if (!GeneBankSnapshot.TryDecode(raw, out var snapshot) || snapshot == null) return null;
        try
        {
            var item = ItemRegistry.Create(snapshot.QualifiedItemId, 1, snapshot.Quality, allowNull: true);
            if (item == null || item.GetType() != typeof(SObject)) return null;
            item.modData.Clear();
            foreach (var pair in snapshot.Metadata) item.modData[pair.Key] = pair.Value;
            return TryBankSnapshot(item, out var restored) && restored == snapshot.Encode() ? item : null;
        }
        catch (Exception error)
        {
            // 注册表或其他模组恢复失败时，不扣除库存或背包中的原始材料。
            log.Log("Gene Bank item restoration failed: " + error, LogLevel.Warn);
            return null;
        }
    }

    // 只处理完全一致的合法堆叠与空格。混合确认由后续独立流程处理。
    private static long WithdrawBankSafe(Farmer player, IEnumerable<Guid> scope, long quantity)
    {
        if (quantity <= 0 || !CanCommitBankPlayer(player) ||
            !TryLoadBank(out var bank) || bank == null) return 0;
        long total = PlanBankSafeWithdrawal(player, bank, scope, quantity, out var changes);
        return total > 0 && CommitBankInventory(player, bank.Encode(), changes) ? total : 0;
    }

    // 只修改独立库存模型与模拟槽位，不修改真实背包。
    private static long PlanBankSafeWithdrawal(Farmer player, GeneBank bank, IEnumerable<Guid> scope,
        long quantity, out (int Slot, Item? Item, int Count)[] changes)
    {
        changes = Array.Empty<(int, Item?, int)>();
        if (quantity <= 0) return 0;
        var slots = player.Items.Select(item => (Item: item, Count: item?.Stack ?? 0)).ToArray();
        long total = 0;
        var pending = new List<(GeneBankEntry Entry, long Remaining)>();
        foreach (var part in bank.Plan(scope, quantity))
        {
            var entry = bank.Entries.First(e => e.Id == part.Id);
            var source = RestoreBankItem(entry.Snapshot);
            if (source == null) continue;
            long remaining = part.Quantity;
            for (int i = 0; i < slots.Length && remaining > 0; i++)
            {
                if (slots[i].Item is not Item target || !TryBankSnapshot(target, out var raw) ||
                    raw != entry.Snapshot || !BankNativeStateMatches(target, source) ||
                    !target.canStackWith(source)) continue;
                int count = (int)Math.Min(remaining, Math.Max(0, target.maximumStackSize() - slots[i].Count));
                slots[i].Count += count;
                remaining -= count;
            }
            // 空格分配延后，先为所有计划记录保留已有堆叠容量。
            long stacked = part.Quantity - remaining;
            if (stacked > 0 && !bank.Debit(part.Id, stacked)) return 0;
            total += stacked;
            pending.Add((entry, remaining));
        }
        foreach (var part in pending)
        {
            var entry = part.Entry;
            long remaining = part.Remaining;
            var source = RestoreBankItem(entry.Snapshot);
            if (source == null) continue;
            // 复用本次事务中新建的同快照堆叠，避免重复占用空格。
            for (int i = 0; i < slots.Length && remaining > 0; i++)
            {
                if (slots[i].Item is not Item target || !TryBankSnapshot(target, out var raw) ||
                    raw != entry.Snapshot || !BankNativeStateMatches(target, source) ||
                    !target.canStackWith(source)) continue;
                int count = (int)Math.Min(remaining, Math.Max(0, target.maximumStackSize() - slots[i].Count));
                slots[i].Count += count;
                remaining -= count;
            }
            for (int i = 0; i < slots.Length && remaining > 0; i++)
            {
                if (slots[i].Item != null) continue;
                var copy = RestoreBankItem(entry.Snapshot);
                if (copy == null) break;
                int count = (int)Math.Min(remaining, copy.maximumStackSize());
                if (count <= 0) break;
                slots[i] = (copy, count);
                remaining -= count;
            }
            long delivered = part.Remaining - remaining;
            if (delivered > 0)
            {
                if (!bank.Debit(entry.Id, delivered)) return 0;
                total += delivered;
            }
        }
        if (total == 0) return 0;
        changes = slots.Select((slot, i) => (Slot: i, slot.Item, slot.Count))
            .Where(change => !ReferenceEquals(player.Items[change.Slot], change.Item) ||
                (change.Item?.Stack ?? 0) != change.Count).ToArray();
        return total;
    }

    // 主线程同步提交；失败时恢复原槽位、数量及库存原文。
    private static bool CommitBankInventory(Farmer player, string encoded,
        IReadOnlyList<(int Slot, Item? Item, int Count)> changes)
    {
        if (!CanCommitBankPlayer(player)) return false;
        if (changes.Any(change => change.Slot < 0 || change.Slot >= player.Items.Count ||
            change.Count < 0 || (change.Count > 0 && (change.Item == null ||
                change.Count > change.Item.maximumStackSize()))) ||
            changes.Select(change => change.Slot).Distinct().Count() != changes.Count) return false;
        if (!TryReadBank(out var current) || current == null ||
            !GeneBank.TryDecode(encoded, out var proposed) || proposed == null) return false;
        decimal bankDelta = proposed.Entries.Sum(e => (decimal)e.Quantity) -
            current.Entries.Sum(e => (decimal)e.Quantity);
        decimal slotDelta = changes.Sum(change => (decimal)change.Count -
            (player.Items[change.Slot]?.Stack ?? 0));
        if (bankDelta + slotDelta != 0 ||
            (changes.Count > 0 && (bankDelta == 0 ||
                changes.Any(change => bankDelta > 0
                    ? change.Count >= (player.Items[change.Slot]?.Stack ?? 0)
                    : change.Count <= (player.Items[change.Slot]?.Stack ?? 0))))) return false;
        var store = Game1.getFarm().modData;
        bool existed = store.TryGetValue(BankKey, out var previous);
        var before = changes.Select(change => (change.Slot, Item: player.Items[change.Slot],
            Count: player.Items[change.Slot]?.Stack ?? 0,
            Metadata: player.Items[change.Slot]?.modData.Pairs.ToDictionary(p => p.Key, p => p.Value))).ToArray();
        try
        {
            foreach (var change in changes)
            {
                if (change.Count == 0) player.Items[change.Slot] = null;
                else
                {
                    if (change.Item == null) throw new InvalidOperationException();
                    change.Item.Stack = change.Count;
                    player.Items[change.Slot] = change.Item;
                }
            }
            store[BankKey] = encoded;
            return true;
        }
        catch (Exception error)
        {
            var failures = new List<Exception>();
            foreach (var slot in before)
            {
                try
                {
                    if (slot.Item != null)
                    {
                        slot.Item.Stack = slot.Count;
                        slot.Item.modData.Clear();
                        if (slot.Metadata != null)
                            foreach (var pair in slot.Metadata) slot.Item.modData[pair.Key] = pair.Value;
                    }
                    player.Items[slot.Slot] = slot.Item;
                }
                catch (Exception rollbackError) { failures.Add(rollbackError); }
            }
            try
            {
                if (existed) store[BankKey] = previous!;
                else store.Remove(BankKey);
            }
            catch (Exception rollbackError) { failures.Add(rollbackError); }
            if (failures.Count > 0)
            {
                bankTransactionFaulted = true;
                log.Log("Gene Bank rollback incomplete; further bank access disabled: " +
                    new AggregateException(failures.Prepend(error)), LogLevel.Error);
            }
            else log.Log("Gene Bank transaction rolled back: " + error, LogLevel.Error);
            return false;
        }
    }

    // 只对指定物品对启用既有手动堆叠规则，退出时恢复上下文。
    private static bool BankManualStackAllowed(Item target, Item source)
    {
        var previous = click;
        try
        {
            click = (source, target);
            return target.canStackWith(source);
        }
        finally { click = previous; }
    }

    // 在副本上预演混合；真实物品和供体保持不变。
    private static Item? PreviewBankMix(Item target, Item source, int quantity)
    {
        if (quantity <= 0 || !BankManualStackAllowed(target, source) ||
            quantity > target.maximumStackSize() - target.Stack) return null;
        if (!TryBankSnapshot(target, out var raw)) return null;
        var copy = RestoreBankItem(raw);
        if (copy == null || !BankNativeStateMatches(target, copy) ||
            !BankNativeStateMatches(target, source)) return null;
        int before = target.Stack;
        copy.Stack = before + quantity;
        MergeOrigin(copy, source, before);
        // 只有实际丢失供体或接收方家系时才进入混合确认。
        string? merged = StackLine(copy);
        if (merged == StackLine(target) && merged == StackLine(source)) return null;
        return copy;
    }

    // 确认前只生成计划，确认后重新读取库存及背包并重新验证。
    private static long WithdrawBankMixed(Farmer player, IEnumerable<Guid> scope, long quantity, bool confirmed)
    {
        if (quantity <= 0 || !CanCommitBankPlayer(player) ||
            !TryLoadBank(out var bank) || bank == null) return 0;
        // 若确认期间出现空格，先重新执行无损转移，不直接混合。
        if (confirmed)
        {
            var ids = scope.ToArray();
            long safe = WithdrawBankSafe(player, ids, quantity);
            if (safe == quantity) return safe;
            return safe + WithdrawBankMixedCore(player, ids, quantity - safe, true);
        }
        return WithdrawBankMixedCore(player, scope, quantity, false);
    }

    private static long WithdrawBankMixedCore(Farmer player, IEnumerable<Guid> scope, long quantity, bool confirmed)
    {
        if (quantity <= 0 || !CanCommitBankPlayer(player) || !TryLoadBank(out var bank) || bank == null) return 0;
        long total = PlanBankMixedWithdrawal(player, bank, scope, quantity, out var changes);
        if (!confirmed || total == 0) return total;
        return CommitBankInventory(player, bank.Encode(), changes) ? total : 0;
    }

    // 仅修改独立库存与模拟槽位，供主机及远程确认流程共用。
    private static long PlanBankMixedWithdrawal(Farmer player, GeneBank bank, IEnumerable<Guid> scope,
        long quantity, out (int Slot, Item? Item, int Count)[] changes)
    {
        changes = Array.Empty<(int Slot, Item? Item, int Count)>();
        var slots = player.Items.ToArray();
        var changed = new HashSet<int>();
        long total = 0;
        foreach (var part in bank.Plan(scope, quantity))
        {
            var entry = bank.Entries.First(e => e.Id == part.Id);
            var source = RestoreBankItem(entry.Snapshot);
            if (source == null) continue;
            long remaining = part.Quantity;
            for (int i = 0; i < slots.Length && remaining > 0; i++)
            {
                if (slots[i] is not Item target) continue;
                int count = (int)Math.Min(remaining, Math.Max(0, target.maximumStackSize() - target.Stack));
                if (count <= 0) continue;
                var preview = PreviewBankMix(target, source, count);
                if (preview == null) continue;
                slots[i] = preview;
                changed.Add(i);
                remaining -= count;
            }
            long delivered = part.Quantity - remaining;
            if (delivered == 0) continue;
            if (!bank.Debit(part.Id, delivered)) return 0;
            total += delivered;
        }
        changes = changed.OrderBy(i => i).Select(i =>
            (Slot: i, Item: slots[i], Count: slots[i]!.Stack)).ToArray();
        return total;
    }

    // 开发者入口用于集成验证，不绕过正式玩家访问模式。
    private static void RegisterBankDiagnostics(ModEntry mod)
    {
        // 回滚故障只隔离当前加载的存档，不影响之后重新加载的存档。
        mod.Helper.Events.GameLoop.ReturnedToTitle += (_, _) => bankTransactionFaulted = false;
        mod.Helper.Events.Input.ButtonPressed += (_, e) =>
        {
            if (!Context.IsPlayerFree || mod.Helper.Input.IsSuppressed(e.Button) ||
                !Enum.TryParse<SButton>(settings.GeneBankKey, true, out var key) ||
                key == SButton.None || e.Button != key) return;
            bool allowed = settings.GeneBankAccess == "Free";
            if (settings.GeneBankAccess == "PlacedTerminal")
            {
                Utility.ForEachLocation(location =>
                {
                    if (location.objects.Values.Any(obj => obj.bigCraftable.Value && obj.ItemId == BankTerminalId))
                        allowed = true;
                    return !allowed;
                });
            }
            if (!allowed) return;
            mod.Helper.Input.Suppress(e.Button);
            Game1.activeClickableMenu = new GeneBankMenu();
        };
        mod.Helper.ConsoleCommands.Add("sg_bank", "Open the development Gene Bank menu.", (_, _) =>
        {
            if (!settings.DeveloperMode || !Context.IsPlayerFree || !Context.IsMainPlayer) return;
            Game1.activeClickableMenu = new GeneBankMenu();
        });
    }
}
