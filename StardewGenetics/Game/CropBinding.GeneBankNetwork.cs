using StardewModdingAPI;
using StardewValley;
using StardewGenetics.Persistence;

namespace StardewGenetics.Game;

internal static partial class CropBinding
{
    private const string BankStatusRequest = "GeneBank/1/StatusRequest";
    private const string BankStatusResponse = "GeneBank/1/StatusResponse";
    private const string BankFlagsRequest = "GeneBank/1/FlagsRequest";
    private const string BankFlagsResponse = "GeneBank/1/FlagsResponse";
    private const string BankDepositRequest = "GeneBank/1/DepositRequest";
    private const string BankWithdrawRequest = "GeneBank/1/WithdrawRequest";
    private const string BankMixPreview = "GeneBank/1/MixPreview";
    private const string BankMixDecision = "GeneBank/1/MixDecision";
    private static GeneBankTransferRecord? pendingRemoteMix;
    private static BankStatusReply? pendingMixDecision;
    private static readonly Dictionary<long, DateTime> hostMixPreviewCreated = new();
    private static readonly HashSet<(long Player, Guid Id)> rejectedMixRequests = new();
    private static readonly Dictionary<long, GeneBankTransferRecord> hostMixPreviews = new();

    private static void DecideRemoteBankMix(bool accept)
    {
        if (pendingRemoteMix == null || pendingRemoteMix.Id != pendingBankTransfer ||
            !Context.IsWorldReady || Context.IsMainPlayer) return;
        pendingMixDecision = new BankStatusReply { RequestId = pendingBankTransfer, Available = accept };
        SendTransferMessage(pendingMixDecision, BankMixDecision, Game1.MasterPlayer.UniqueMultiplayerID);
        pendingRemoteMix = null;
        bankTransferStarted = DateTime.UtcNow;
    }

    private const string BankHandoff = "GeneBank/1/Handoff";
    private const string BankHandoffAck = "GeneBank/1/HandoffAck";
    private const string BankTransferReply = "GeneBank/1/TransferReply";
    private static Guid pendingBankTransfer;
    private static bool? pendingBankTransferApplied;
    private static bool? bankTransferResult;
    private static BankDepositQuery? pendingDepositRequest;
    private static BankWithdrawQuery? pendingWithdrawRequest;
    private static DateTime bankTransferSent;
    private static DateTime bankTransferStarted;
    private static readonly Dictionary<Guid, DateTime> hostTransferStarted = new();
    private static bool bankTransferTimedOut;
    private static readonly HashSet<(long Player, Guid Id)> hostStoppedHandoffs = new();

    // 超时只停止重试，不释放客户端事务身份或允许再次存取。
    private static void CheckBankTransferTimeouts()
    {
        if (!Context.IsWorldReady) return;
        if (!Context.IsMainPlayer)
        {
            if (pendingBankTransfer != Guid.Empty &&
                DateTime.UtcNow - bankTransferStarted >= TimeSpan.FromSeconds(60))
                bankTransferTimedOut = true;
            return;
        }
        foreach (var pair in hostMixPreviewCreated.ToArray())
        {
            if (DateTime.UtcNow - pair.Value < TimeSpan.FromSeconds(60)) continue;
            if (hostMixPreviews.Remove(pair.Key, out var expired))
                rejectedMixRequests.Add((pair.Key, expired.Id));
            hostMixPreviewCreated.Remove(pair.Key);
        }
        if (!Game1.getFarm().modData.TryGetValue(BankJournalKey, out var raw) ||
            !GeneBankTransferJournal.TryDecode(raw, out var records)) return;
        foreach (var record in records)
        {
            if (record.Phase == GeneBankTransferPhase.Prepared)
                TryAdvanceBankTransfer(record.Id, record.PlayerId, record.Phase, GeneBankTransferPhase.Cancelled);
            else if (record.Phase == GeneBankTransferPhase.HandoffStarted ||
                record.Phase == GeneBankTransferPhase.HandoffConfirmed)
            {
                bool expired = !hostTransferStarted.TryGetValue(record.Id, out var started) ||
                    DateTime.UtcNow - started >= TimeSpan.FromSeconds(60);
                bool disconnected = !Game1.getOnlineFarmers().Any(f => f.UniqueMultiplayerID == record.PlayerId);
                if (expired || disconnected)
                {
                    TryAdvanceBankTransfer(record.Id, record.PlayerId, record.Phase, GeneBankTransferPhase.RecoveryRequired);
                    hostTransferStarted.Remove(record.Id);
                }
            }
            else hostTransferStarted.Remove(record.Id);
        }
    }

    private static bool SendRemoteBankDeposit(IEnumerable<(int Slot, int Quantity)> requested)
    {
        if (!Context.IsWorldReady || Context.IsMainPlayer || pendingBankTransfer != Guid.Empty ||
            pendingBankFlags != null) return false;
        var slots = new List<BankDepositSlot>();
        foreach (var part in requested)
        {
            if (part.Slot < 0 || part.Slot >= Game1.player.Items.Count ||
                Game1.player.Items[part.Slot] is not Item item || part.Quantity <= 0 ||
                part.Quantity > item.Stack || !TryBankSnapshot(item, out var raw)) return false;
            slots.Add(new BankDepositSlot { Slot = part.Slot, Quantity = part.Quantity,
                ExpectedStack = item.Stack, Snapshot = raw });
        }
        if (slots.Count == 0 || slots.Count > 36 || slots.Select(s => s.Slot).Distinct().Count() != slots.Count) return false;
        pendingBankTransfer = Guid.NewGuid();
        bankTransferStarted = DateTime.UtcNow;
        bankTransferTimedOut = false;
        pendingDepositRequest = new BankDepositQuery { RequestId = pendingBankTransfer, Slots = slots.ToArray() };
        pendingWithdrawRequest = null;
        pendingBankTransferApplied = null;
        bankTransferResult = null;
        RetryRemoteBankTransfer();
        return true;
    }

    private static bool SendRemoteBankWithdrawal(IEnumerable<Guid> scope, long quantity)
    {
        if (!Context.IsWorldReady || Context.IsMainPlayer || pendingBankTransfer != Guid.Empty ||
            pendingBankFlags != null || quantity <= 0) return false;
        var ids = scope.Distinct().ToArray();
        if (ids.Length == 0 || ids.Any(id => id == Guid.Empty)) return false;
        pendingBankTransfer = Guid.NewGuid();
        bankTransferStarted = DateTime.UtcNow;
        bankTransferTimedOut = false;
        pendingWithdrawRequest = new BankWithdrawQuery { RequestId = pendingBankTransfer, Scope = ids, Quantity = quantity };
        pendingDepositRequest = null;
        pendingBankTransferApplied = null;
        bankTransferResult = null;
        RetryRemoteBankTransfer();
        return true;
    }

    // 重试始终使用原事务身份；交接执行后仅重发回执。
    private static void RetryRemoteBankTransfer()
    {
        if (!Context.IsWorldReady || Context.IsMainPlayer || pendingBankTransfer == Guid.Empty) return;
        bankTransferSent = DateTime.UtcNow;
        long host = Game1.MasterPlayer.UniqueMultiplayerID;
        if (pendingBankTransferApplied.HasValue)
            SendTransferMessage(new BankStatusReply { RequestId = pendingBankTransfer,
                Available = pendingBankTransferApplied.Value }, BankHandoffAck, host);
        else if (pendingMixDecision != null)
            SendTransferMessage(pendingMixDecision, BankMixDecision, host);
        else if (pendingDepositRequest != null)
            SendTransferMessage(pendingDepositRequest, BankDepositRequest, host);
        else if (pendingWithdrawRequest != null)
            SendTransferMessage(pendingWithdrawRequest, BankWithdrawRequest, host);
    }

    private static void SendTransferMessage<T>(T message, string type, long player)
    {
        bankNetworkMod.Helper.Multiplayer.SendMessage(message, type,
            new[] { bankNetworkMod.ModManifest.UniqueID }, new[] { player });
    }

    private static void BeginHostBankHandoff(GeneBankTransferRecord record)
    {
        if (!TryPrepareBankTransfer(record) ||
            !TryAdvanceBankTransfer(record.Id, record.PlayerId, GeneBankTransferPhase.Prepared,
                GeneBankTransferPhase.HandoffStarted))
        {
            SendTransferMessage(new BankStatusReply { RequestId = record.Id, Available = false },
                BankTransferReply, record.PlayerId);
            return;
        }
        hostTransferStarted[record.Id] = DateTime.UtcNow;
        SendTransferMessage(record with { Phase = GeneBankTransferPhase.HandoffStarted },
            BankHandoff, record.PlayerId);
    }

    private static Guid pendingBankStatus;
    private static ModEntry bankNetworkMod = null!;
    private static BankFlagsQuery? pendingBankFlags;
    private static DateTime bankFlagsSent;
    private static DateTime bankFlagsStarted;
    private static bool? bankFlagsResult;

    private static void SendBankFlags(GeneBankEntry entry, bool favorite, bool locked)
    {
        if (Context.IsMainPlayer || !Context.IsWorldReady || pendingBankTransfer != Guid.Empty) return;
        if (pendingBankFlags != null)
        {
            if (DateTime.UtcNow - bankFlagsSent < TimeSpan.FromSeconds(5)) return;
        }
        else
        {
            bankFlagsStarted = DateTime.UtcNow;
            pendingBankFlags = new BankFlagsQuery
            {
                RequestId = Guid.NewGuid(), EntryId = entry.Id,
                ExpectedFavorite = entry.Favorite, ExpectedLocked = entry.Locked,
                Favorite = favorite, Locked = locked
            };
        }
        bankFlagsResult = null;
        bankFlagsSent = DateTime.UtcNow;
        bankNetworkMod.Helper.Multiplayer.SendMessage(pendingBankFlags, BankFlagsRequest,
            new[] { bankNetworkMod.ModManifest.UniqueID }, new[] { Game1.MasterPlayer.UniqueMultiplayerID });
    }
    // 不驱逐已执行请求：达到上限后拒绝新请求，避免旧请求再次执行。
    private const int BankFlagRequestLimit = 4096;
    private static readonly Dictionary<(long Player, Guid Request), bool> bankFlagResults = new();

    private static bool ExecuteRemoteBankFlags(long player, BankFlagsQuery request)
    {
        var key = (player, request.RequestId);
        if (bankFlagResults.TryGetValue(key, out bool previous)) return previous;
        if (bankFlagResults.Count >= BankFlagRequestLimit) return false;
        // 先登记失败结果；即使执行异常也不允许相同请求再次写入。
        bankFlagResults.Add(key, false);
        bool applied = ApplyRemoteBankFlags(request);
        bankFlagResults[key] = applied;
        return applied;
    }

    private sealed class BankDepositSlot
    {
        public int Slot { get; set; }
        public int Quantity { get; set; }
        public int ExpectedStack { get; set; }
        public string Snapshot { get; set; } = "";
    }

    private sealed class BankDepositQuery
    {
        public Guid RequestId { get; set; }
        public BankDepositSlot[] Slots { get; set; } = Array.Empty<BankDepositSlot>();
    }

    // 仅验证主机可见的真实背包；客户端快照不能直接成为库存记录。
    private static bool TryValidateRemoteDeposit(long sender, BankDepositQuery request,
        out Farmer? player, out (int Slot, int Quantity)[] plan)
    {
        player = null;
        plan = Array.Empty<(int, int)>();
        if (!Context.IsWorldReady || !Context.IsMainPlayer || !BankRemoteAccessAllowed() ||
            !TryLoadBank(out _) || request.RequestId == Guid.Empty || request.Slots == null ||
            request.Slots.Length == 0 || request.Slots.Length > 36) return false;
        var farmer = Game1.getOnlineFarmers().FirstOrDefault(f => f.UniqueMultiplayerID == sender);
        if (farmer == null || sender == Game1.player.UniqueMultiplayerID) return false;
        var seen = new HashSet<int>();
        var validated = new List<(int Slot, int Quantity)>();
        foreach (var slot in request.Slots)
        {
            if (slot == null || slot.Slot < 0 || slot.Slot >= farmer.Items.Count ||
                !seen.Add(slot.Slot) || slot.Quantity <= 0 ||
                farmer.Items[slot.Slot] is not Item item || item.Stack != slot.ExpectedStack ||
                slot.Quantity > item.Stack || !TryBankSnapshot(item, out var raw) ||
                !string.Equals(raw, slot.Snapshot, StringComparison.Ordinal)) return false;
            var restored = RestoreBankItem(raw);
            if (restored == null || !BankNativeStateMatches(item, restored)) return false;
            validated.Add((slot.Slot, slot.Quantity));
        }
        player = farmer;
        plan = validated.ToArray();
        return true;
    }

    // 生成完整存入计划，不修改真实背包、库存或日志。
    private static bool TryPlanRemoteDeposit(long sender, BankDepositQuery request,
        out GeneBankTransferRecord? record)
    {
        record = null;
        if (!TryValidateRemoteDeposit(sender, request, out var player, out var plan) ||
            player == null || !TryLoadBank(out var bank) || bank == null) return false;
        string before = bank.Encode();
        var evidence = new List<GeneBankSlotEvidence>();
        foreach (var part in plan)
        {
            var expected = request.Slots.Single(s => s.Slot == part.Slot);
            if (player.Items[part.Slot] is not Item item ||
                item.Stack != expected.ExpectedStack || !TryBankSnapshot(item, out var raw) ||
                raw != expected.Snapshot || part.Quantity > item.Stack) return false;
            var restored = RestoreBankItem(raw);
            if (restored == null || !BankNativeStateMatches(item, restored)) return false;
            int remaining = item.Stack - part.Quantity;
            evidence.Add(new GeneBankSlotEvidence(part.Slot, raw, item.Stack,
                remaining == 0 ? null : raw, remaining));
            bank.Deposit(raw, part.Quantity);
        }
        record = new GeneBankTransferRecord(request.RequestId, sender, GeneBankTransferDirection.Deposit,
            GeneBankTransferPhase.Prepared, before, bank.Encode(), evidence.ToArray());
        return true;
    }

    private sealed class BankWithdrawQuery
    {
        public Guid RequestId { get; set; }
        public Guid[] Scope { get; set; } = Array.Empty<Guid>();
        public long Quantity { get; set; }
    }

    // 仅规划无损取出；混合取出需要另行确认，不能由客户端直接授权。
    private static bool TryValidateRemoteWithdrawal(long sender, BankWithdrawQuery request,
        out Farmer? player, out IReadOnlyList<(Guid Id, long Quantity)> plan)
    {
        player = null;
        plan = Array.Empty<(Guid, long)>();
        if (!Context.IsWorldReady || !Context.IsMainPlayer || !BankRemoteAccessAllowed() ||
            request.RequestId == Guid.Empty || request.Quantity <= 0 ||
            request.Scope == null || request.Scope.Length == 0 ||
            request.Scope.Any(id => id == Guid.Empty) ||
            request.Scope.Distinct().Count() != request.Scope.Length ||
            !TryLoadBank(out var bank) || bank == null) return false;
        var farmer = Game1.getOnlineFarmers().FirstOrDefault(f => f.UniqueMultiplayerID == sender);
        if (farmer == null || sender == Game1.player.UniqueMultiplayerID) return false;
        var entries = bank.Entries.ToDictionary(e => e.Id);
        if (request.Scope.Any(id => !entries.ContainsKey(id) || entries[id].Locked)) return false;
        var proposed = bank.Plan(request.Scope, request.Quantity);
        if (proposed.Count == 0 || proposed.Sum(part => part.Quantity) != request.Quantity ||
            proposed.Any(part => RestoreBankItem(entries[part.Id].Snapshot) == null)) return false;
        player = farmer;
        plan = proposed;
        return true;
    }

    // 远程取出必须整批无损放入；容量不足时不生成事务。
    private static bool TryPlanRemoteWithdrawal(long sender, BankWithdrawQuery request,
        out GeneBankTransferRecord? record, bool mixed = false)
    {
        record = null;
        if (!TryValidateRemoteWithdrawal(sender, request, out var player, out _) ||
            player == null || !TryLoadBank(out var bank) || bank == null) return false;
        string before = bank.Encode();
        (int Slot, Item? Item, int Count)[] changes;
        long delivered = mixed
            ? PlanBankMixedWithdrawal(player, bank, request.Scope, request.Quantity, out changes)
            : PlanBankSafeWithdrawal(player, bank, request.Scope, request.Quantity, out changes);
        if (delivered != request.Quantity) return false;
        var evidence = new List<GeneBankSlotEvidence>();
        foreach (var change in changes)
        {
            var original = player.Items[change.Slot];
            string? originalRaw = null;
            if (original != null)
            {
                if (!TryBankSnapshot(original, out var raw)) return false;
                originalRaw = raw;
            }
            if (change.Item == null || !TryBankSnapshot(change.Item, out var afterRaw) ||
                change.Count <= (original?.Stack ?? 0)) return false;
            evidence.Add(new GeneBankSlotEvidence(change.Slot, originalRaw, original?.Stack ?? 0,
                afterRaw, change.Count));
        }
        record = new GeneBankTransferRecord(request.RequestId, sender, GeneBankTransferDirection.Withdraw,
            GeneBankTransferPhase.Prepared, before, bank.Encode(), evidence.ToArray());
        return evidence.Count > 0;
    }

    private sealed class BankFlagsQuery
    {
        public Guid RequestId { get; set; }
        public Guid EntryId { get; set; }
        public bool ExpectedFavorite { get; set; }
        public bool ExpectedLocked { get; set; }
        public bool Favorite { get; set; }
        public bool Locked { get; set; }
    }

    private static bool BankRemoteAccessAllowed()
    {
        if (settings.GeneBankAccess == "Free") return true;
        if (settings.GeneBankAccess != "PlacedTerminal") return false;
        bool found = false;
        Utility.ForEachLocation(location =>
        {
            found = location.objects.Values.Any(obj => obj.bigCraftable.Value && obj.ItemId == BankTerminalId);
            return !found;
        });
        return found;
    }

    private static bool ApplyRemoteBankFlags(BankFlagsQuery request)
    {
        if (request.RequestId == Guid.Empty || request.EntryId == Guid.Empty ||
            !BankRemoteAccessAllowed() || !TryLoadBank(out var bank) || bank == null) return false;
        var entry = bank.Entries.FirstOrDefault(e => e.Id == request.EntryId);
        if (entry == null || entry.Favorite != request.ExpectedFavorite ||
            entry.Locked != request.ExpectedLocked) return false;
        if (!bank.SetFlags(request.EntryId, request.Favorite, request.Locked)) return false;
        return CommitBankInventory(Game1.player, bank.Encode(), Array.Empty<(int Slot, Item? Item, int Count)>());
    }
    private static bool? remoteBankAvailable;

    private sealed class BankStatusQuery
    {
        public Guid RequestId { get; set; }
    }

    private sealed class BankStatusReply
    {
        public Guid RequestId { get; set; }
        public bool Available { get; set; }
    }

    private static void RegisterBankNetwork(ModEntry mod)
    {
        bankNetworkMod = mod;
        mod.Helper.ConsoleCommands.Add("sg_bank_resolve", "Resolve matching evidence: <transaction-id> <commit|cancel> confirm (host only).", (_, args) =>
        {
            if (!Context.IsWorldReady || !Context.IsMainPlayer || bankTransactionFaulted ||
                args.Length != 3 || !Guid.TryParse(args[0], out var id) ||
                (args[1] != "commit" && args[1] != "cancel") || args[2] != "confirm") return;
            var data = Game1.getFarm().modData;
            if (!data.TryGetValue(BankJournalKey, out var raw) ||
                !GeneBankTransferJournal.TryDecode(raw, out var records) ||
                !TryReadBank(out var bank) || bank == null) return;
            var record = records.SingleOrDefault(r => r.Id == id);
            if (record == null) return;
            // 取消必须证明客户端已停止交接；主机超时本身不能证明这一点。
            if (args[1] == "cancel" && !hostStoppedHandoffs.Contains((record.PlayerId, record.Id)))
            {
                log.Log("Gene Bank recovery cancellation requires a client quiescence proof; preserve the save.", LogLevel.Warn);
                return;
            }
            var player = Game1.getOnlineFarmers().FirstOrDefault(f => f.UniqueMultiplayerID == record.PlayerId);
            if (player == null || !GeneBankTransferJournal.TryResolve(raw, id, record.PlayerId,
                args[1] == "commit", bank.Encode(), BankTransferSlotsMatch(player, record, false),
                BankTransferSlotsMatch(player, record, true), out var updated))
            {
                log.Log("Gene Bank recovery refused: evidence does not match requested outcome.", LogLevel.Warn);
                return;
            }
            data[BankJournalKey] = updated;
            bankJournalWarningLogged = false;
            SendTransferMessage(new BankStatusReply { RequestId = id, Available = args[1] == "commit" },
                BankTransferReply, record.PlayerId);
            log.Log("Gene Bank recovery resolved: " + id, LogLevel.Info);
        });
        mod.Helper.ConsoleCommands.Add("sg_bank_recovery", "Inspect unresolved Gene Bank transactions (host only).", (_, _) =>
        {
            if (!Context.IsWorldReady || !Context.IsMainPlayer) return;
            if (!Game1.getFarm().modData.TryGetValue(BankJournalKey, out var raw))
            {
                log.Log("No Gene Bank journal.", LogLevel.Info);
                return;
            }
            if (!GeneBankTransferJournal.TryDecode(raw, out var records))
            {
                log.Log("Invalid Gene Bank journal; preserve original save.", LogLevel.Error);
                return;
            }
            log.Log($"Gene Bank journal: {records.Length} records, {raw.Length} characters.", LogLevel.Info);
            if (records.All(r => r.Phase == GeneBankTransferPhase.Committed ||
                r.Phase == GeneBankTransferPhase.Cancelled))
                log.Log("No unresolved Gene Bank transfers.", LogLevel.Info);
            foreach (var record in records.Where(r => r.Phase != GeneBankTransferPhase.Committed &&
                r.Phase != GeneBankTransferPhase.Cancelled))
                log.Log($"{record.Id} / {record.PlayerId} / {record.Direction} / {record.Phase}: {DescribeBankRecovery(record)}", LogLevel.Info);
        });
        mod.Helper.Events.GameLoop.ReturnedToTitle += (_, _) =>
        {
            hostTransferStarted.Clear();
            hostStoppedHandoffs.Clear();
            hostMixPreviews.Clear();
            hostMixPreviewCreated.Clear();
            rejectedMixRequests.Clear();
            pendingMixDecision = null;
            pendingRemoteMix = null;
            bankTransferTimedOut = false;
            pendingDepositRequest = null;
            pendingWithdrawRequest = null;
            pendingBankTransfer = Guid.Empty;
            pendingBankTransferApplied = null;
            bankTransferResult = null;
            pendingBankStatus = Guid.Empty;
            remoteBankAvailable = null;
            bankFlagResults.Clear();
            bankJournalWarningLogged = false;
            pendingBankFlags = null;
            bankFlagsResult = null;
        };
        mod.Helper.Events.GameLoop.UpdateTicked += (_, e) =>
        {
            if (!e.IsMultipleOf(60)) return;
            CheckBankTransferTimeouts();
            if (Context.IsWorldReady && !Context.IsMainPlayer && pendingBankFlags != null &&
                DateTime.UtcNow - bankFlagsStarted >= TimeSpan.FromSeconds(60))
            {
                // 结果未知，不将超时误报为主机拒绝；后续操作重新校验库存状态。
                pendingBankFlags = null;
                bankFlagsResult = null;
            }
            if (Context.IsWorldReady && !Context.IsMainPlayer && pendingBankFlags != null &&
                DateTime.UtcNow - bankFlagsSent >= TimeSpan.FromSeconds(5))
            {
                bankFlagsSent = DateTime.UtcNow;
                SendTransferMessage(pendingBankFlags, BankFlagsRequest, Game1.MasterPlayer.UniqueMultiplayerID);
            }
            if (Context.IsWorldReady && !Context.IsMainPlayer && !bankTransferTimedOut && pendingRemoteMix == null &&
                pendingBankTransfer != Guid.Empty && DateTime.UtcNow - bankTransferSent >= TimeSpan.FromSeconds(5))
                RetryRemoteBankTransfer();
        };
        mod.Helper.Events.Multiplayer.ModMessageReceived += (_, e) =>
        {
            if (!Context.IsWorldReady || e.FromModID != mod.ModManifest.UniqueID) return;
            try
            {
                if (Context.IsMainPlayer && (e.Type == BankDepositRequest || e.Type == BankWithdrawRequest))
                {
                    if (e.FromPlayerID == Game1.player.UniqueMultiplayerID ||
                        !Game1.getOnlineFarmers().Any(f => f.UniqueMultiplayerID == e.FromPlayerID)) return;
                    GeneBankTransferRecord? record;
                    Guid id;
                    bool planned;
                    if (e.Type == BankDepositRequest)
                    {
                        var request = e.ReadAs<BankDepositQuery>();
                        if (request == null) return;
                        id = request.RequestId;
                        planned = TryPlanRemoteDeposit(e.FromPlayerID, request, out record);
                    }
                    else
                    {
                        var request = e.ReadAs<BankWithdrawQuery>();
                        if (request == null) return;
                        id = request.RequestId;
                        if (rejectedMixRequests.Contains((e.FromPlayerID, id)))
                        {
                            SendTransferMessage(new BankStatusReply { RequestId = id, Available = false }, BankTransferReply, e.FromPlayerID);
                            return;
                        }
                        if (hostMixPreviews.TryGetValue(e.FromPlayerID, out var outstanding) && outstanding.Id == id)
                        {
                            SendTransferMessage(outstanding, BankMixPreview, e.FromPlayerID);
                            return;
                        }
                        planned = TryPlanRemoteWithdrawal(e.FromPlayerID, request, out record);
                        if (!planned && FindHostBankTransfer(id, e.FromPlayerID) == null &&
                            TryPlanRemoteWithdrawal(e.FromPlayerID, request, out var preview, true) && preview != null)
                        {
                            if (!hostMixPreviews.TryGetValue(e.FromPlayerID, out var existing) || existing.Id != id)
                            {
                                hostMixPreviews[e.FromPlayerID] = preview;
                                hostMixPreviewCreated[e.FromPlayerID] = DateTime.UtcNow;
                            }
                            SendTransferMessage(hostMixPreviews[e.FromPlayerID], BankMixPreview, e.FromPlayerID);
                            return;
                        }
                    }
                    var previous = FindHostBankTransfer(id, e.FromPlayerID);
                    if (previous != null)
                    {
                        if (previous.Phase == GeneBankTransferPhase.Committed ||
                            previous.Phase == GeneBankTransferPhase.Cancelled)
                            SendTransferMessage(new BankStatusReply { RequestId = id,
                                Available = previous.Phase == GeneBankTransferPhase.Committed }, BankTransferReply, e.FromPlayerID);
                        else if (previous.Phase == GeneBankTransferPhase.HandoffStarted)
                            SendTransferMessage(previous, BankHandoff, e.FromPlayerID);
                        return;
                    }
                    if (planned && record != null) BeginHostBankHandoff(record);
                    else SendTransferMessage(new BankStatusReply { RequestId = id, Available = false },
                        BankTransferReply, e.FromPlayerID);
                }
                else if (Context.IsMainPlayer && e.Type == BankMixDecision)
                {
                    var decision = e.ReadAs<BankStatusReply>();
                    if (decision == null) return;
                    var previous = FindHostBankTransfer(decision.RequestId, e.FromPlayerID);
                    if (previous?.Phase == GeneBankTransferPhase.HandoffStarted)
                    {
                        SendTransferMessage(previous, BankHandoff, e.FromPlayerID);
                        return;
                    }
                    if (previous?.Phase == GeneBankTransferPhase.Committed || rejectedMixRequests.Contains((e.FromPlayerID, decision.RequestId)))
                    {
                        SendTransferMessage(new BankStatusReply { RequestId = decision.RequestId,
                            Available = previous?.Phase == GeneBankTransferPhase.Committed }, BankTransferReply, e.FromPlayerID);
                        return;
                    }
                    if (!hostMixPreviews.TryGetValue(e.FromPlayerID, out var preview) || preview.Id != decision.RequestId) return;
                    hostMixPreviews.Remove(e.FromPlayerID);
                    hostMixPreviewCreated.Remove(e.FromPlayerID);
                    var player = Game1.getOnlineFarmers().FirstOrDefault(f => f.UniqueMultiplayerID == e.FromPlayerID);
                    if (decision.Available && player != null && BankRemoteAccessAllowed() &&
                        BankTransferSlotsMatch(player, preview, false) &&
                        TryLoadBank(out var bank) && bank != null && bank.Encode() == preview.BankBefore)
                        BeginHostBankHandoff(preview);
                    else
                    {
                        rejectedMixRequests.Add((e.FromPlayerID, preview.Id));
                        SendTransferMessage(new BankStatusReply { RequestId = preview.Id, Available = false }, BankTransferReply, e.FromPlayerID);
                    }
                }
                else if (!Context.IsMainPlayer && e.Type == BankMixPreview &&
                    e.FromPlayerID == Game1.MasterPlayer.UniqueMultiplayerID)
                {
                    var preview = e.ReadAs<GeneBankTransferRecord>();
                    if (preview != null && pendingWithdrawRequest != null && preview.Id == pendingBankTransfer &&
                        preview.PlayerId == Game1.player.UniqueMultiplayerID && pendingBankTransferApplied == null && pendingMixDecision == null)
                        pendingRemoteMix = preview;
                }
                else if (!Context.IsMainPlayer && e.Type == BankHandoff &&
                    e.FromPlayerID == Game1.MasterPlayer.UniqueMultiplayerID)
                {
                    var record = e.ReadAs<GeneBankTransferRecord>();
                    if (record == null || pendingBankTransfer == Guid.Empty ||
                        record.Id != pendingBankTransfer || record.PlayerId != Game1.player.UniqueMultiplayerID) return;
                    if (pendingBankTransferApplied == null)
                    {
                        // 先记录失败，异常时也不重复执行。
                        pendingBankTransferApplied = false;
                        if (!bankTransferTimedOut && pendingRemoteMix == null &&
                            (pendingMixDecision == null || pendingMixDecision.Available))
                            pendingBankTransferApplied = TryApplyOwnedBankHandoff(record);
                    }
                    SendTransferMessage(new BankStatusReply { RequestId = record.Id,
                        Available = pendingBankTransferApplied == true }, BankHandoffAck, e.FromPlayerID);
                }
                else if (Context.IsMainPlayer && e.Type == BankHandoffAck)
                {
                    var reply = e.ReadAs<BankStatusReply>();
                    if (reply == null) return;
                    var record = FindHostBankTransfer(reply.RequestId, e.FromPlayerID);
                    if (record == null) return;
                    if (reply.Available && TryConfirmHostBankHandoff(record.Id, e.FromPlayerID))
                        SendTransferMessage(new BankStatusReply { RequestId = record.Id, Available = true },
                            BankTransferReply, e.FromPlayerID);
                    else if (!reply.Available && (record.Phase == GeneBankTransferPhase.HandoffStarted ||
                        record.Phase == GeneBankTransferPhase.RecoveryRequired))
                    {
                        // 客户端已锁定失败结果，重复交接只会返回相同回执。
                        hostStoppedHandoffs.Add((e.FromPlayerID, record.Id));
                        if (record.Phase == GeneBankTransferPhase.HandoffStarted)
                            TryAdvanceBankTransfer(record.Id, e.FromPlayerID, record.Phase, GeneBankTransferPhase.RecoveryRequired);
                    }
                }
                else if (!Context.IsMainPlayer && e.Type == BankTransferReply &&
                    e.FromPlayerID == Game1.MasterPlayer.UniqueMultiplayerID)
                {
                    var reply = e.ReadAs<BankStatusReply>();
                    if (reply == null || pendingBankTransfer == Guid.Empty || reply.RequestId != pendingBankTransfer) return;
                    pendingRemoteMix = null;
                    pendingMixDecision = null;
                    bankTransferResult = reply.Available;
                    bankTransferTimedOut = false;
                    pendingDepositRequest = null;
                    pendingWithdrawRequest = null;
                    pendingBankTransfer = Guid.Empty;
                    pendingBankTransferApplied = null;
                }
                else if (Context.IsMainPlayer && e.Type == BankFlagsRequest)
                {
                    if (!Game1.getOnlineFarmers().Any(f => f.UniqueMultiplayerID == e.FromPlayerID) ||
                        e.FromPlayerID == Game1.player.UniqueMultiplayerID) return;
                    var request = e.ReadAs<BankFlagsQuery>();
                    if (request == null || request.RequestId == Guid.Empty) return;
                    bool applied = ExecuteRemoteBankFlags(e.FromPlayerID, request);
                    mod.Helper.Multiplayer.SendMessage(new BankStatusReply
                    {
                        RequestId = request.RequestId,
                        Available = applied
                    }, BankFlagsResponse, new[] { mod.ModManifest.UniqueID }, new[] { e.FromPlayerID });
                }
                else if (Context.IsMainPlayer && e.Type == BankStatusRequest)
                {
                    if (!Game1.getOnlineFarmers().Any(f => f.UniqueMultiplayerID == e.FromPlayerID) ||
                        e.FromPlayerID == Game1.player.UniqueMultiplayerID) return;
                    var request = e.ReadAs<BankStatusQuery>();
                    if (request == null || request.RequestId == Guid.Empty) return;
                    mod.Helper.Multiplayer.SendMessage(new BankStatusReply
                    {
                        RequestId = request.RequestId,
                        Available = BankRemoteAccessAllowed() && TryLoadBank(out GeneBank? _)
                    }, BankStatusResponse, new[] { mod.ModManifest.UniqueID }, new[] { e.FromPlayerID });
                }
                else if (!Context.IsMainPlayer && e.Type == BankFlagsResponse &&
                    e.FromPlayerID == Game1.MasterPlayer.UniqueMultiplayerID)
                {
                    var reply = e.ReadAs<BankStatusReply>();
                    if (reply == null || pendingBankFlags == null || reply.RequestId != pendingBankFlags.RequestId) return;
                    bankFlagsResult = reply.Available;
                    pendingBankFlags = null;
                }
                else if (!Context.IsMainPlayer && e.Type == BankStatusResponse &&
                    e.FromPlayerID == Game1.MasterPlayer.UniqueMultiplayerID)
                {
                    var reply = e.ReadAs<BankStatusReply>();
                    if (reply == null || pendingBankStatus == Guid.Empty || reply.RequestId != pendingBankStatus) return;
                    remoteBankAvailable = reply.Available;
                    pendingBankStatus = Guid.Empty;
                }
            }
            catch (Exception error)
            {
                log.Log("Gene Bank status message rejected: " + error.Message, LogLevel.Warn);
            }
        };
        mod.Helper.Events.GameLoop.SaveLoaded += (_, _) =>
        {
            if (Context.IsMainPlayer) return;
            pendingBankStatus = Guid.NewGuid();
            remoteBankAvailable = null;
            mod.Helper.Multiplayer.SendMessage(new BankStatusQuery { RequestId = pendingBankStatus },
                BankStatusRequest, new[] { mod.ModManifest.UniqueID }, new[] { Game1.MasterPlayer.UniqueMultiplayerID });
        };
    }
}
