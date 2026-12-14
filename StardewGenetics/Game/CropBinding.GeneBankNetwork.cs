using StardewModdingAPI;
using StardewValley;

namespace StardewGenetics.Game;

internal static partial class CropBinding
{
    private const string BankStatusRequest = "GeneBank/1/StatusRequest";
    private const string BankStatusResponse = "GeneBank/1/StatusResponse";
    private static Guid pendingBankStatus;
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
        mod.Helper.Events.GameLoop.ReturnedToTitle += (_, _) =>
        {
            pendingBankStatus = Guid.Empty;
            remoteBankAvailable = null;
        };
        mod.Helper.Events.Multiplayer.ModMessageReceived += (_, e) =>
        {
            if (!Context.IsWorldReady || e.FromModID != mod.ModManifest.UniqueID) return;
            try
            {
                if (Context.IsMainPlayer && e.Type == BankStatusRequest)
                {
                    if (!Game1.getOnlineFarmers().Any(f => f.UniqueMultiplayerID == e.FromPlayerID) ||
                        e.FromPlayerID == Game1.player.UniqueMultiplayerID) return;
                    var request = e.ReadAs<BankStatusQuery>();
                    if (request == null || request.RequestId == Guid.Empty) return;
                    mod.Helper.Multiplayer.SendMessage(new BankStatusReply
                    {
                        RequestId = request.RequestId,
                        Available = TryLoadBank(out _)
                    }, BankStatusResponse, new[] { mod.ModManifest.UniqueID }, new[] { e.FromPlayerID });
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
