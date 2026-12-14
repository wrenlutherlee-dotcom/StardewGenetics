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
    private static Guid pendingBankStatus;
    private static ModEntry bankNetworkMod = null!;
    private static BankFlagsQuery? pendingBankFlags;
    private static DateTime bankFlagsSent;
    private static bool? bankFlagsResult;

    private static void SendBankFlags(GeneBankEntry entry, bool favorite, bool locked)
    {
        if (Context.IsMainPlayer || !Context.IsWorldReady) return;
        if (pendingBankFlags != null)
        {
            if (DateTime.UtcNow - bankFlagsSent < TimeSpan.FromSeconds(5)) return;
        }
        else
        {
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
        out GeneBankTransferRecord? record)
    {
        record = null;
        if (!TryValidateRemoteWithdrawal(sender, request, out var player, out _) ||
            player == null || !TryLoadBank(out var bank) || bank == null) return false;
        string before = bank.Encode();
        if (PlanBankSafeWithdrawal(player, bank, request.Scope, request.Quantity, out var changes) != request.Quantity)
            return false;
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
        mod.Helper.Events.GameLoop.ReturnedToTitle += (_, _) =>
        {
            pendingBankStatus = Guid.Empty;
            remoteBankAvailable = null;
            bankFlagResults.Clear();
            bankJournalWarningLogged = false;
            pendingBankFlags = null;
            bankFlagsResult = null;
        };
        mod.Helper.Events.Multiplayer.ModMessageReceived += (_, e) =>
        {
            if (!Context.IsWorldReady || e.FromModID != mod.ModManifest.UniqueID) return;
            try
            {
                if (Context.IsMainPlayer && e.Type == BankFlagsRequest)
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
                        Available = BankRemoteAccessAllowed() && TryLoadBank(out _)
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
