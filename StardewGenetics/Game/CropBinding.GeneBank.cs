using Microsoft.Xna.Framework;
using StardewGenetics.Persistence;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Objects;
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
        if (!TryReadBank(out bank) || bank == null) return false;
        if (!bank.ClearLegacyLocks()) return true;
        // 日志中的历史 BankBefore/BankAfter 保持原文，仅迁移当前库存。
        Game1.getFarm().modData[BankKey] = bank.Encode();
        return true;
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

    // 仅接受能完整恢复的原版对象类型。
    private static bool TryBankSnapshot(Item item, out string raw)
    {
        raw = "";
        if (!BankMaterial(item) || item.GetType() != typeof(SObject) && item.GetType() != typeof(ColoredObject))
            return false;
        var snapshot = new GeneBankSnapshot(item.QualifiedItemId, item.Quality,
            item.modData.Pairs.ToDictionary(p => p.Key, p => p.Value)) { Tint = BankItemTint(item) };
        raw = snapshot.Encode();
        return true;
    }

    private static GeneBankTint? BankItemTint(Item item) => item is ColoredObject colored
        ? new(colored.color.Value.PackedValue, colored.ColorSameIndexAsParentSheetIndex)
        : null;

    // 基础快照不保存加工来源、价格等原生状态；无法等价恢复时保留背包原件。
    private static bool BankNativeStateMatches(Item original, Item restored)
    {
        if (original is not SObject left || restored is not SObject right ||
            left.GetType() != right.GetType() || BankItemTint(left) != BankItemTint(right)) return false;
        return left.Name == right.Name && left.Category == right.Category &&
            left.questItem.Value == right.questItem.Value && left.questId.Value == right.questId.Value &&
            left.uses.Value == right.uses.Value && left.orderData.Value == right.orderData.Value &&
            left.heldObject.Value == null && right.heldObject.Value == null &&
            left.lastInputItem.Value == null && right.lastInputItem.Value == null &&
            left.Price == right.Price &&
            left.Edibility == right.Edibility &&
            left.preserve.Value == right.preserve.Value &&
            left.preservedParentSheetIndex.Value == right.preservedParentSheetIndex.Value;
    }

    // 主机本地背包事务统一经过权限边界；远程背包使用独立交接协议。
    private static bool CanCommitBankPlayer(Farmer player) =>
        Context.IsWorldReady && Context.IsMainPlayer && !bankTransactionFaulted &&
        ReferenceEquals(player, Game1.player) && BankRemoteAccessAllowed(player) && BankJournalAllowsWrites();

    // 批量与一键存入共用入口。先准备所有快照，再提交库存及背包变更。
    private static long DepositBankSlots(Farmer player, IEnumerable<(int Slot, int Quantity)> requested, bool favorite)
    {
        if (!CanCommitBankPlayer(player) ||
            !TryLoadBank(out var bank) || bank == null) return 0;
        var changes = new List<(int Slot, Item Item, int Quantity)>();
        foreach (var request in requested.GroupBy(r => r.Slot))
        {
            int slot = request.Key;
            if (slot < 0 || slot >= BankInventorySize(player) || player.Items[slot] is not Item item ||
                !TryBankSnapshot(item, out var raw)) continue;
            // 在扣除背包之前验证当前物品注册表能够恢复该快照。
            var restored = RestoreBankItem(raw);
            if (restored == null || !BankNativeStateMatches(item, restored)) continue;
            long wanted = request.Sum(r => (long)Math.Max(0, r.Quantity));
            int count = (int)Math.Min(item.Stack, wanted);
            if (count == 0) continue;
            bank.Deposit(raw, count, favorite);
            changes.Add((slot, item, count));
        }
        if (changes.Count == 0) return 0;
        var direction = favorite ? GeneBankTransferDirection.DepositFavorite : GeneBankTransferDirection.Deposit;
        var replacements = changes.Select(change =>
            (change.Slot, (Item?)change.Item, change.Item.Stack - change.Quantity)).ToArray();
        return CommitBankInventory(player, bank.Encode(), direction, replacements)
            ? changes.Sum(c => (long)c.Quantity) : 0;
    }

    private static int BankInventorySize(Farmer player) => Math.Min(player.Items.Count, player.MaxItems);

    private static bool CanDepositBankItem(Item item)
    {
        if (!TryBankSnapshot(item, out var raw)) return false;
        var restored = RestoreBankItem(raw);
        return restored != null && BankNativeStateMatches(item, restored);
    }

    // 恢复失败时保留库存；不使用默认模板替换原始遗传数据。
    private static Item? RestoreBankItem(string raw)
    {
        if (!GeneBankSnapshot.TryDecode(raw, out var snapshot) || snapshot == null) return null;
        try
        {
            var item = ItemRegistry.Create(snapshot.QualifiedItemId, 1, snapshot.Quality, allowNull: true);
            if (item == null || item.GetType() != typeof(SObject)) return null;
            if (snapshot.Tint is { } tint)
                item = new ColoredObject(item.ItemId, 1, new Color { PackedValue = tint.PackedColor })
                {
                    Quality = snapshot.Quality,
                    ColorSameIndexAsParentSheetIndex = tint.SameSpriteIndex
                };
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

    private static long WithdrawBank(Farmer player, IReadOnlyCollection<Guid> scope, long quantity,
        bool favoritesOnly, bool mix)
    {
        if (quantity <= 0 || !CanCommitBankPlayer(player) ||
            !TryLoadBank(out var bank) || bank == null || !BankScopeMatches(bank, scope, favoritesOnly)) return 0;
        long total = PlanBankWithdrawal(player, bank, scope, quantity, mix, out var changes);
        return total > 0 && CommitBankInventory(player, bank.Encode(), BankWithdrawalDirection(mix), changes)
            ? total : 0;
    }

    private static GeneBankTransferDirection BankWithdrawalDirection(bool mix) =>
        mix ? GeneBankTransferDirection.WithdrawMixed : GeneBankTransferDirection.WithdrawExact;

    private static bool BankScopeMatches(GeneBank bank, IReadOnlyCollection<Guid> scope, bool favoritesOnly) =>
        scope.Count > 0 && RemainingBankScope(bank, scope, favoritesOnly).Length == scope.Count;

    private static Guid[] RemainingBankScope(GeneBank bank, IEnumerable<Guid> scope, bool favoritesOnly)
    {
        var ids = scope.ToHashSet();
        return bank.Entries.Where(e => ids.Contains(e.Id) && !e.Locked && !e.Recipient.HasValue && (!favoritesOnly || e.Favorite))
            .Select(e => e.Id).ToArray();
    }

    // 同一套判定供资源库和原版手动合堆使用，预演只修改副本。
    private static string? PreviewBankMix(Item target, Item source)
    {
        if (target.QualifiedItemId != source.QualifiedItemId || target.Quality != source.Quality ||
            !target.modData.ContainsKey(GenomeKey) || !source.modData.ContainsKey(GenomeKey) ||
            target.ItemId is GameteId or SeedlingId or AbnormalId ||
            Protected(target) || Protected(source) || !BankNativeStateMatches(target, source))
            return null;

        var previous = click;
        try
        {
            click = (source, target);
            if (!target.canStackWith(source)) return null;
        }
        finally { click = previous; }

        string? left = StackLine(target), right = StackLine(source);
        string? merged = FamilyStack.Merge(left, right, 1);
        if (merged is not (FamilyStack.Mixed or FamilyStack.Unknown) ||
            merged == FamilyStack.Unknown && left == right) return null;
        if (!TryBankSnapshot(target, out var raw) || !TryBankSnapshot(source, out var incoming) ||
            !GeneBankSnapshot.TryDecode(raw, out var snapshot) || snapshot == null ||
            GeneBankSnapshot.MixKey(raw) != GeneBankSnapshot.MixKey(incoming)) return null;
        snapshot.Metadata[FamilyKey] = merged;
        snapshot.Metadata[OriginKey] = "fixed";
        return snapshot.Encode();
    }

    // 普通取出仅占空格。已确认的混合仅在空格用完后生效。
    private static long PlanBankWithdrawal(Farmer player, GeneBank bank, IReadOnlyCollection<Guid> scope,
        long quantity, bool mix, out (int Slot, Item? Item, int Count)[] changes)
    {
        changes = Array.Empty<(int, Item?, int)>();
        if (quantity <= 0) return 0;
        var ids = scope.ToHashSet();
        var sources = bank.Entries.Where(e => ids.Contains(e.Id)).Select(e => e.Snapshot).Distinct()
            .ToDictionary(raw => raw, RestoreBankItem);
        var limits = sources.Where(p => p.Value != null)
            .ToDictionary(p => p.Key, p => p.Value!.maximumStackSize());
        var targets = new Dictionary<string, Item>();
        var slots = new GeneBankSlot[BankInventorySize(player)];
        for (int i = 0; i < slots.Length; i++)
        {
            var target = player.Items[i];
            if (target == null) slots[i] = new(null, 0, int.MaxValue);
            else if (mix && target.Stack < target.maximumStackSize() &&
                TryBankSnapshot(target, out var raw) && RestoreBankItem(raw) is { } restored &&
                BankNativeStateMatches(target, restored))
            {
                targets.TryAdd(raw, target);
                slots[i] = new(raw, target.Stack, target.maximumStackSize());
            }
            else slots[i] = new("", target.Stack, target.Stack);
        }
        string? Merge(string target, string source)
        {
            if (!targets.TryGetValue(target, out var item) || sources[source] is not { } incoming)
                return null;
            string? mixed = PreviewBankMix(item, incoming);
            if (mixed != null && !targets.ContainsKey(mixed))
            {
                if (RestoreBankItem(mixed) is not { } replacement) return null;
                targets.Add(mixed, replacement);
            }
            return mixed;
        }
        var plan = GeneBankCapacity.Plan(bank, scope, quantity, slots, limits, mix ? Merge : null);
        var replacements = new List<(int Slot, Item? Item, int Count)>();
        for (int i = 0; i < slots.Length; i++)
        {
            var slot = plan.Slots[i];
            if (slot.Count == slots[i].Count) continue;
            var item = RestoreBankItem(slot.Snapshot!);
            if (item == null) return 0;
            replacements.Add((i, item, slot.Count));
        }
        foreach (var debit in plan.Debits)
            if (!bank.Debit(debit.Id, debit.Quantity)) return 0;
        changes = replacements.ToArray();
        return plan.Debits.Sum(d => d.Quantity);
    }

    // 将计划转换为独立的槽位证据，供两种交接路径共用。
    private static GeneBankSlotEvidence[]? BankEvidence(Farmer player,
        IReadOnlyList<(int Slot, Item? Item, int Count)> changes)
    {
        var evidence = new List<GeneBankSlotEvidence>();
        foreach (var change in changes)
        {
            if (change.Slot < 0 || change.Slot >= BankInventorySize(player) || change.Count < 0 ||
                (change.Count > 0 && (change.Item == null || change.Count > change.Item.maximumStackSize())))
                return null;
            var original = player.Items[change.Slot];
            string? before = null, after = null;
            if (original != null && !TryBankSnapshot(original, out before)) return null;
            if (change.Count > 0 && !TryBankSnapshot(change.Item!, out after)) return null;
            evidence.Add(new(change.Slot, before, original?.Stack ?? 0, after, change.Count));
        }
        return evidence.ToArray();
    }

    private static bool TrySetBankFavorite(Farmer player, Guid id, bool expected, bool favorite)
    {
        if (!BankRemoteAccessAllowed(player) || !TryLoadBank(out var bank) || bank == null ||
            !bank.TrySetFavorite(id, expected, favorite)) return false;
        Game1.getFarm().modData[BankKey] = bank.Encode();
        return true;
    }

    // 主线程同步提交；失败时恢复原槽位、数量及库存原文。
    private static bool CommitBankInventory(Farmer player, string encoded, GeneBankTransferDirection direction,
        IReadOnlyList<(int Slot, Item? Item, int Count)> changes)
    {
        if (!CanCommitBankPlayer(player) || changes.Count == 0 ||
            changes.Select(change => change.Slot).Distinct().Count() != changes.Count ||
            !TryReadBank(out var current) || current == null || BankEvidence(player, changes) is not { } evidence)
            return false;
        var transfer = new GeneBankTransferRecord(Guid.NewGuid(), player.UniqueMultiplayerID, direction,
            GeneBankTransferPhase.Prepared, current.Encode(), encoded, evidence);
        if (!GeneBankTransferJournal.ConservesQuantity(transfer)) return false;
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
            if (!BankRemoteAccessAllowed()) return;
            mod.Helper.Input.Suppress(e.Button);
            Game1.activeClickableMenu = new GeneBankMenu();
        };
        mod.Helper.ConsoleCommands.Add("sg_bank", "Open the development Gene Bank menu.", (_, _) =>
        {
            if (!settings.DeveloperMode || !Context.IsPlayerFree || !Context.IsMainPlayer ||
                !BankRemoteAccessAllowed()) return;
            Game1.activeClickableMenu = new GeneBankMenu();
        });
    }
}
