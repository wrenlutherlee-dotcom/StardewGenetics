using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewGenetics.Persistence;

namespace StardewGenetics.Game;

internal static partial class CropBinding
{
    private const string BankStatusRequest = "GeneBank/1/StatusRequest";
    private const string BankStatusResponse = "GeneBank/1/StatusResponse";
    private const string BankFlagsRequest = "GeneBank/2/FlagsRequest";
    private const string BankFlagsResponse = "GeneBank/2/FlagsResponse";
    private const string BankDepositRequest = "GeneBank/3/DepositRequest";
    private const string BankWithdrawRequest = "GeneBank/4/WithdrawRequest";
    private const string BankUprootRequest = "GeneBank/1/UprootRequest";
    private const string BankHandoff = "GeneBank/1/Handoff";
    private const string BankHandoffAck = "GeneBank/1/HandoffAck";
    private const string BankRecoveryProbe = "GeneBank/1/RecoveryProbe";
    private const string BankRecoveryStopped = "GeneBank/1/RecoveryStopped";
    private const string BankTransferStatus = "GeneBank/1/TransferStatus";
    private const string BankTransferReply = "GeneBank/1/TransferReply";
    private static Guid pendingBankTransfer;
    private static bool? pendingBankTransferApplied;
    private static bool? bankTransferResult;
    private static BankDepositQuery? pendingDepositRequest;
    private static BankWithdrawQuery? pendingWithdrawRequest;
    private static BankUprootQuery? pendingUprootRequest;
    private static GeneBankTransferRecord? appliedBankWithdrawal;
    private static DateTime bankTransferSent;
    private static DateTime bankTransferStarted;
    private static readonly Dictionary<Guid, DateTime> hostTransferStarted = new();
    private static bool bankTransferTimedOut;
    private static readonly Dictionary<(long Player, Guid Id), bool> hostStoppedHandoffs = new();
    private static readonly Dictionary<(long Player, Guid Id), bool> hostRejectedTransfers = new();
    private const int BankRejectedTransferLimit = 4096;

    private static void RejectHostBankTransfer(long player, Guid id, bool offerMix = false)
    {
        if (hostRejectedTransfers.Count < BankRejectedTransferLimit)
            hostRejectedTransfers.TryAdd((player, id), offerMix);
        SendTransferMessage(new BankStatusReply { RequestId = id, Available = false, OfferMix = offerMix }, BankTransferReply, player);
    }

    // 超时只停止重试，不释放客户端事务身份或允许再次存取。
    private static void CheckBankTransferTimeouts(bool probe)
    {
        if (!Context.IsWorldReady) return;
        if (!Context.IsMainPlayer)
        {
            if (pendingBankTransfer != Guid.Empty && !bankTransferTimedOut &&
                DateTime.UtcNow - bankTransferStarted >= TimeSpan.FromSeconds(60))
            {
                bankTransferTimedOut = true;
                if (pendingUprootRequest != null) Game1.showRedMessage(L.T("ui.remote-uproot-timeout"));
            }
            return;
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
            else if (record.Phase == GeneBankTransferPhase.RecoveryRequired && probe &&
                Game1.getOnlineFarmers().Any(f => f.UniqueMultiplayerID == record.PlayerId))
            {
                if (!TryRecoverBankHandoff(record))
                    SendTransferMessage(new BankRecoveryQuery { Id = record.Id, Slots = record.Slots, ReceiptRequired = record.ReceiptRequired },
                        BankRecoveryProbe, record.PlayerId);
            }
            else hostTransferStarted.Remove(record.Id);
        }
    }

    private static bool SendRemoteBankDeposit(IEnumerable<(int Slot, int Quantity)> requested, bool favorite)
    {
        if (!Context.IsWorldReady || Context.IsMainPlayer || pendingBankTransfer != Guid.Empty ||
            pendingBankFlags != null) return false;
        var slots = new List<BankDepositSlot>();
        foreach (var part in requested)
        {
            if (part.Slot < 0 || part.Slot >= BankInventorySize(Game1.player) ||
                Game1.player.Items[part.Slot] is not Item item || part.Quantity <= 0 ||
                part.Quantity > item.Stack || !TryBankSnapshot(item, out var raw)) return false;
            slots.Add(new BankDepositSlot { Slot = part.Slot, Quantity = part.Quantity,
                ExpectedStack = item.Stack, Snapshot = raw });
        }
        if (slots.Count == 0 || slots.Count > 36 || slots.Select(s => s.Slot).Distinct().Count() != slots.Count) return false;
        pendingBankTransfer = Guid.NewGuid();
        bankTransferStarted = DateTime.UtcNow;
        bankTransferTimedOut = false;
        pendingDepositRequest = new BankDepositQuery { RequestId = pendingBankTransfer, Slots = slots.ToArray(), Favorite = favorite };
        pendingWithdrawRequest = null;
        pendingBankTransferApplied = null;
        bankTransferResult = null;
        bankFlagsResult = null;
        RetryRemoteBankTransfer();
        return true;
    }

    private static bool SendRemoteBankWithdrawal(IEnumerable<Guid> scope, long quantity, bool favoritesOnly, bool mix = false)
    {
        if (!Context.IsWorldReady || Context.IsMainPlayer || pendingBankTransfer != Guid.Empty ||
            pendingBankFlags != null || quantity <= 0) return false;
        var ids = scope.Distinct().ToArray();
        if (ids.Length == 0 || ids.Any(id => id == Guid.Empty)) return false;
        pendingBankTransfer = Guid.NewGuid();
        bankTransferStarted = DateTime.UtcNow;
        bankTransferTimedOut = false;
        pendingWithdrawRequest = new BankWithdrawQuery { RequestId = pendingBankTransfer, Scope = ids, Quantity = quantity, FavoritesOnly = favoritesOnly, Mix = mix };
        pendingDepositRequest = null;
        pendingBankTransferApplied = null;
        bankTransferResult = null;
        bankFlagsResult = null;
        RetryRemoteBankTransfer();
        return true;
    }

    private sealed class BankUprootQuery
    {
        public Guid RequestId { get; set; }
        public Guid Plant { get; set; }
        public Guid Claim { get; set; }
        public string Location { get; set; } = "";
        public int X { get; set; }
        public int Y { get; set; }
    }

    private static bool SendRemoteUproot(GameLocation map, Vector2 tile, Guid plant) =>
        StartRemoteUproot(new BankUprootQuery
        {
            Plant = plant, Location = map.NameOrUniqueName, X = (int)tile.X, Y = (int)tile.Y
        });

    private static bool StartRemoteUproot(BankUprootQuery request)
    {
        if (Context.IsMainPlayer || !Context.IsPlayerFree || pendingBankTransfer != Guid.Empty ||
            pendingBankFlags != null) return false;
        pendingBankTransfer = request.RequestId = Guid.NewGuid();
        pendingUprootRequest = request;
        pendingBankTransferApplied = null;
        bankTransferStarted = DateTime.UtcNow;
        bankTransferTimedOut = false;
        RetryRemoteBankTransfer();
        return true;
    }

    private static void ClaimHeldSeedling()
    {
        if (Context.IsMainPlayer || !Context.IsPlayerFree || pendingBankTransfer != Guid.Empty ||
            pendingBankFlags != null || EmptySeedlingSlot(Game1.player) < 0 ||
            !TryReadBank(out var bank) || bank == null ||
            bank.Entries.FirstOrDefault(e => e.Recipient == Game1.player.UniqueMultiplayerID) is not { } held)
            return;
        if (Game1.getFarm().modData.TryGetValue(BankJournalKey, out var journal) &&
            (!GeneBankTransferJournal.TryDecode(journal, out var records) ||
                records.Any(r => r.Phase is not (GeneBankTransferPhase.Committed or GeneBankTransferPhase.Cancelled))))
            return;
        StartRemoteUproot(new BankUprootQuery { Claim = held.Id });
    }

    private static bool TryPlanRemoteUproot(long sender, BankUprootQuery request, out GeneBankTransferRecord? record)
    {
        record = null;
        if (Game1.getOnlineFarmers().FirstOrDefault(f => f.UniqueMultiplayerID == sender) is not { } player)
            return false;
        int slot = EmptySeedlingSlot(player);
        if (slot < 0 || !TryLoadBank(out var bank) || bank == null) return false;

        Guid entryId = request.Claim == Guid.Empty ? request.RequestId : request.Claim;
        var held = bank.Entries.SingleOrDefault(e => e.Recipient == sender);
        if (request.Claim != Guid.Empty || held != null)
        {
            if (held == null || held.Id != entryId) return false;
        }
        else
        {
            if (request.Plant == Guid.Empty || !HoldUprootedSeedling(player, request, bank)) return false;
            held = bank.Entries.Single(e => e.Id == entryId);
        }

        string before = bank.Encode();
        if (!bank.Debit(held.Id, 1)) return false;
        record = new GeneBankTransferRecord(request.RequestId, sender, GeneBankTransferDirection.WithdrawSeedling,
            GeneBankTransferPhase.Prepared, before, bank.Encode(),
            new[] { new GeneBankSlotEvidence(slot, null, 0, held.Snapshot, 1) }) { ReceiptRequired = true };
        return true;
    }

    // 重试始终使用原事务身份；交接执行后仅重发回执。
    private static void RetryRemoteBankTransfer()
    {
        if (!Context.IsWorldReady || Context.IsMainPlayer || pendingBankTransfer == Guid.Empty) return;
        bankTransferSent = DateTime.UtcNow;
        long host = Game1.MasterPlayer.UniqueMultiplayerID;
        if (bankTransferTimedOut)
            SendTransferMessage(new BankStatusQuery { RequestId = pendingBankTransfer }, BankTransferStatus, host);
        else if (pendingBankTransferApplied.HasValue)
            SendTransferMessage(new BankStatusReply { RequestId = pendingBankTransfer,
                Available = pendingBankTransferApplied.Value }, BankHandoffAck, host);
        else if (pendingDepositRequest != null)
            SendTransferMessage(pendingDepositRequest, BankDepositRequest, host);
        else if (pendingWithdrawRequest != null)
            SendTransferMessage(pendingWithdrawRequest, BankWithdrawRequest, host);
        else if (pendingUprootRequest != null)
            SendTransferMessage(pendingUprootRequest, BankUprootRequest, host);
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
            RejectHostBankTransfer(record.PlayerId, record.Id);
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

    private static void SendBankFlags(GeneBankEntry entry, bool favorite)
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
                ExpectedFavorite = entry.Favorite, Favorite = favorite
            };
        }
        bankFlagsResult = null;
        bankTransferResult = null;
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
        bool applied = ApplyRemoteBankFlags(player, request);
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
        public bool Favorite { get; set; }
    }

    // 仅验证主机可见的真实背包；客户端快照不能直接成为库存记录。
    private static bool TryValidateRemoteDeposit(long sender, BankDepositQuery request,
        out Farmer? player, out (int Slot, int Quantity)[] plan)
    {
        player = null;
        plan = Array.Empty<(int, int)>();
        if (!Context.IsWorldReady || !Context.IsMainPlayer || request.RequestId == Guid.Empty || request.Slots == null ||
            request.Slots.Length == 0 || request.Slots.Length > 36) return false;
        var farmer = Game1.getOnlineFarmers().FirstOrDefault(f => f.UniqueMultiplayerID == sender);
        if (farmer == null || sender == Game1.player.UniqueMultiplayerID || !BankRemoteAccessAllowed(farmer)) return false;
        var seen = new HashSet<int>();
        var validated = new List<(int Slot, int Quantity)>();
        foreach (var slot in request.Slots)
        {
            if (slot == null || slot.Slot < 0 || slot.Slot >= BankInventorySize(farmer) ||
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
            bank.Deposit(raw, part.Quantity, request.Favorite);
        }
        var direction = request.Favorite ? GeneBankTransferDirection.DepositFavorite : GeneBankTransferDirection.Deposit;
        record = new GeneBankTransferRecord(request.RequestId, sender, direction,
            GeneBankTransferPhase.Prepared, before, bank.Encode(), evidence.ToArray()) { ReceiptRequired = true };
        return true;
    }

    private sealed class BankWithdrawQuery
    {
        public Guid RequestId { get; set; }
        public Guid[] Scope { get; set; } = Array.Empty<Guid>();
        public long Quantity { get; set; }
        public bool FavoritesOnly { get; set; }
        public bool Mix { get; set; }
    }

    // 主机以实时库存及背包规划，只有客户端已确认才可混合。
    private static bool TryPlanRemoteWithdrawal(long sender, BankWithdrawQuery request,
        out GeneBankTransferRecord? record, out bool offerMix)
    {
        record = null;
        offerMix = false;
        if (!Context.IsWorldReady || !Context.IsMainPlayer ||
            request.RequestId == Guid.Empty || request.Quantity <= 0 || request.Scope == null)
            return false;

        var player = Game1.getOnlineFarmers().FirstOrDefault(f => f.UniqueMultiplayerID == sender);
        if (player == null || sender == Game1.player.UniqueMultiplayerID || !BankRemoteAccessAllowed(player) ||
            !TryLoadBank(out var bank) || bank == null || !BankScopeMatches(bank, request.Scope, request.FavoritesOnly))
            return false;
        string before = bank.Encode();
        long delivered = PlanBankWithdrawal(player, bank, request.Scope, request.Quantity, request.Mix, out var changes);
        if (delivered <= 0)
        {
            offerMix = !request.Mix && PlanBankWithdrawal(player, bank, request.Scope, request.Quantity, true, out _) > 0;
            return false;
        }
        if (BankEvidence(player, changes) is not { Length: > 0 } evidence) return false;
        record = new GeneBankTransferRecord(request.RequestId, sender, BankWithdrawalDirection(request.Mix),
            GeneBankTransferPhase.Prepared, before, bank.Encode(), evidence) { ReceiptRequired = true };
        return true;
    }

    private sealed class BankFlagsQuery
    {
        public Guid RequestId { get; set; }
        public Guid EntryId { get; set; }
        public bool ExpectedFavorite { get; set; }
        public bool Favorite { get; set; }
    }

    private static bool BankRemoteAccessAllowed(Farmer? player = null)
    {
        if (settings.GeneBankAccess == "Free") return true;
        if (settings.GeneBankAccess == "PhysicalOnly")
        {
            if (player?.currentLocation == null) return false;
            var tile = player.Tile;
            return player.currentLocation.objects.Pairs.Any(p => p.Value.bigCraftable.Value &&
                p.Value.ItemId == BankTerminalId &&
                Math.Abs(p.Key.X - tile.X) <= 2 && Math.Abs(p.Key.Y - tile.Y) <= 2);
        }
        if (settings.GeneBankAccess != "PlacedTerminal") return false;
        bool found = false;
        Utility.ForEachLocation(location =>
        {
            found = location.objects.Values.Any(obj => obj.bigCraftable.Value && obj.ItemId == BankTerminalId);
            return !found;
        });
        return found;
    }

    private static bool ApplyRemoteBankFlags(long sender, BankFlagsQuery request) =>
        request.RequestId != Guid.Empty &&
        Game1.getOnlineFarmers().FirstOrDefault(f => f.UniqueMultiplayerID == sender) is { } player &&
        TrySetBankFavorite(player, request.EntryId, request.ExpectedFavorite, request.Favorite);

    private static bool? remoteBankAvailable;

    private sealed class BankStatusQuery
    {
        public Guid RequestId { get; set; }
    }

    private sealed class BankStatusReply
    {
        public Guid RequestId { get; set; }
        public bool Available { get; set; }
        public bool OfferMix { get; set; }
    }

    private sealed class BankRecoveryQuery
    {
        public Guid Id { get; set; }
        public GeneBankSlotEvidence[] Slots { get; set; } = Array.Empty<GeneBankSlotEvidence>();
        public bool ReceiptRequired { get; set; }
    }

    private sealed class BankStoppedReply
    {
        public Guid RequestId { get; set; }
        public bool InCurrentSession { get; set; }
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
            var record = data.TryGetValue(BankJournalKey, out var raw) &&
                GeneBankTransferJournal.TryDecode(raw, out var records) ? records.SingleOrDefault(r => r.Id == id) : null;
            if (record == null || !TryRecoverBankHandoff(record, args[1] == "commit"))
                log.Log("Gene Bank recovery refused: evidence does not match requested outcome.", LogLevel.Warn);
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
            hostRejectedTransfers.Clear();
            appliedBankWithdrawal = null;
            bankTransferTimedOut = false;
            pendingDepositRequest = null;
            pendingWithdrawRequest = null;
            pendingUprootRequest = null;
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
            CheckBankTransferTimeouts(e.IsMultipleOf(300));
            if (e.IsMultipleOf(300) && Context.IsWorldReady) ClaimHeldSeedling();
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
            if (Context.IsWorldReady && !Context.IsMainPlayer &&
                pendingBankTransfer != Guid.Empty && DateTime.UtcNow - bankTransferSent >= TimeSpan.FromSeconds(5))
                RetryRemoteBankTransfer();
        };
        mod.Helper.Events.Multiplayer.ModMessageReceived += (_, e) =>
        {
            if (!Context.IsWorldReady || e.FromModID != mod.ModManifest.UniqueID) return;
            try
            {
                if (Context.IsMainPlayer && (e.Type == BankDepositRequest || e.Type == BankWithdrawRequest ||
                    e.Type == BankUprootRequest))
                {
                    if (e.FromPlayerID == Game1.player.UniqueMultiplayerID ||
                        !Game1.getOnlineFarmers().Any(f => f.UniqueMultiplayerID == e.FromPlayerID)) return;
                    var deposit = e.Type == BankDepositRequest ? e.ReadAs<BankDepositQuery>() : null;
                    var withdraw = e.Type == BankWithdrawRequest ? e.ReadAs<BankWithdrawQuery>() : null;
                    var uproot = e.Type == BankUprootRequest ? e.ReadAs<BankUprootQuery>() : null;
                    Guid id = deposit?.RequestId ?? withdraw?.RequestId ?? uproot?.RequestId ?? Guid.Empty;
                    if (id == Guid.Empty) return;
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
                    if (hostRejectedTransfers.TryGetValue((e.FromPlayerID, id), out bool offerMix) ||
                        hostRejectedTransfers.Count >= BankRejectedTransferLimit)
                    {
                        RejectHostBankTransfer(e.FromPlayerID, id, offerMix);
                        return;
                    }
                    GeneBankTransferRecord? record = null;
                    bool planned = deposit != null ? TryPlanRemoteDeposit(e.FromPlayerID, deposit, out record)
                        : withdraw != null ? TryPlanRemoteWithdrawal(e.FromPlayerID, withdraw, out record, out offerMix)
                        : uproot != null && TryPlanRemoteUproot(e.FromPlayerID, uproot, out record);
                    if (planned && record != null) BeginHostBankHandoff(record);
                    else RejectHostBankTransfer(e.FromPlayerID, id, offerMix);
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
                        var expected = pendingDepositRequest is { } deposit
                            ? deposit.Favorite ? GeneBankTransferDirection.DepositFavorite : GeneBankTransferDirection.Deposit
                            : pendingUprootRequest != null ? GeneBankTransferDirection.WithdrawSeedling
                            : BankWithdrawalDirection(pendingWithdrawRequest?.Mix == true);
                        bool canReceive = pendingUprootRequest != null ? Context.IsPlayerFree
                            : Game1.activeClickableMenu is GeneBankMenu;
                        if (!bankTransferTimedOut && canReceive && record.Direction == expected)
                        {
                            pendingBankTransferApplied = TryApplyOwnedBankHandoff(record);
                            if (pendingBankTransferApplied == true && pendingWithdrawRequest != null)
                                appliedBankWithdrawal = record;
                        }
                    }
                    SendTransferMessage(new BankStatusReply { RequestId = record.Id,
                        Available = pendingBankTransferApplied == true }, BankHandoffAck, e.FromPlayerID);
                }
                else if (Context.IsMainPlayer && e.Type == BankTransferStatus)
                {
                    var query = e.ReadAs<BankStatusQuery>();
                    if (query == null || query.RequestId == Guid.Empty ||
                        !Game1.getOnlineFarmers().Any(f => f.UniqueMultiplayerID == e.FromPlayerID)) return;
                    var previous = FindHostBankTransfer(query.RequestId, e.FromPlayerID);
                    if (previous is { Phase: GeneBankTransferPhase.Committed or GeneBankTransferPhase.Cancelled })
                        SendTransferMessage(new BankStatusReply { RequestId = query.RequestId,
                            Available = previous.Phase == GeneBankTransferPhase.Committed }, BankTransferReply, e.FromPlayerID);
                    else if (previous == null && BankJournalAllowsWrites())
                    {
                        // 登记超时拒绝，抵达较晚的原请求也不能再开启交接。
                        RejectHostBankTransfer(e.FromPlayerID, query.RequestId);
                    }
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
                    else if (!reply.Available && record.Phase == GeneBankTransferPhase.HandoffStarted)
                        TryAdvanceBankTransfer(record.Id, e.FromPlayerID, record.Phase, GeneBankTransferPhase.RecoveryRequired);
                }
                else if (!Context.IsMainPlayer && e.Type == BankRecoveryProbe &&
                    e.FromPlayerID == Game1.MasterPlayer.UniqueMultiplayerID)
                {
                    var probe = e.ReadAs<BankRecoveryQuery>();
                    if (probe == null || probe.Id == Guid.Empty || probe.Slots is not { Length: > 0 } ||
                        HasBankAppliedReceipt(Game1.player, probe.Id) ||
                        HasBankApplyingReceipt(Game1.player, probe.Id)) return;
                    bool currentSession = probe.Id == pendingBankTransfer;
                    if (currentSession)
                    {
                        if (pendingBankTransferApplied == true) return;
                        // 先停止本机交接，晚到的旧交接只能返回失败。
                        pendingBankTransferApplied = false;
                    }
                    if (currentSession && probe.ReceiptRequired || BankSlotsMatch(Game1.player, probe.Slots, false))
                        SendTransferMessage(new BankStoppedReply { RequestId = probe.Id, InCurrentSession = currentSession },
                            BankRecoveryStopped, e.FromPlayerID);
                }
                else if (Context.IsMainPlayer && e.Type == BankRecoveryStopped)
                {
                    var reply = e.ReadAs<BankStoppedReply>();
                    if (reply == null || FindHostBankTransfer(reply.RequestId, e.FromPlayerID) is not
                        { Phase: GeneBankTransferPhase.RecoveryRequired } record) return;
                    hostStoppedHandoffs[(record.PlayerId, record.Id)] = reply.InCurrentSession;
                    TryRecoverBankHandoff(record);
                }
                else if (!Context.IsMainPlayer && e.Type == BankTransferReply &&
                    e.FromPlayerID == Game1.MasterPlayer.UniqueMultiplayerID)
                {
                    var reply = e.ReadAs<BankStatusReply>();
                    if (reply == null || pendingBankTransfer == Guid.Empty || reply.RequestId != pendingBankTransfer) return;
                    var request = pendingWithdrawRequest;
                    var uproot = pendingUprootRequest;
                    var applied = appliedBankWithdrawal;
                    appliedBankWithdrawal = null;
                    bankTransferResult = reply.Available;
                    bankTransferTimedOut = false;
                    pendingDepositRequest = null;
                    pendingWithdrawRequest = null;
                    pendingUprootRequest = null;
                    pendingBankTransfer = Guid.Empty;
                    pendingBankTransferApplied = null;
                    if (uproot != null)
                    {
                        if (reply.Available) Game1.addHUDMessage(new HUDMessage(L.T("ui.remote-uproot-received")));
                        else if (uproot.Claim == Guid.Empty) Game1.showRedMessage(L.T("ui.remote-uproot-rejected"));
                    }
                    if (request is { Mix: false } && Game1.activeClickableMenu is GeneBankMenu menu)
                    {
                        if (reply.Available && applied != null && GeneBank.TryDecode(applied.BankAfter, out var bank) && bank != null)
                        {
                            long moved = applied.Slots.Sum(s => (long)s.AfterCount - s.BeforeCount);
                            menu.OfferWithdrawalMix(bank, request.Scope, request.Quantity - moved, request.FavoritesOnly);
                        }
                        else if (reply.OfferMix && TryReadBank(out var current) && current != null)
                            menu.OfferWithdrawalMix(current, request.Scope, request.Quantity, request.FavoritesOnly);
                    }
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
                        Available = BankRemoteAccessAllowed(Game1.getOnlineFarmers().FirstOrDefault(f => f.UniqueMultiplayerID == e.FromPlayerID)) && TryLoadBank(out GeneBank? _)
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
