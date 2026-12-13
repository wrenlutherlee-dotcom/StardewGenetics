using System.Text.Json;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewGenetics.Core.Data;
using StardewGenetics.Persistence;
using StardewValley;
using StardewModdingAPI;

namespace StardewGenetics.Game;

internal static partial class CropBinding
{
    private static IReadOnlyList<BreedingOrder> orderCatalog = BreedingOrder.All;

    private static void LoadOrders(ModEntry mod)
    {
        string path = Path.Combine(mod.Helper.DirectoryPath, BreedingOrder.FileName);
        try
        {
            if (!File.Exists(path))
            {
                using var file = new StreamWriter(new FileStream(path, FileMode.CreateNew, FileAccess.Write));
                file.Write(BreedingOrder.Template);
            }
            var parsed = BreedingOrder.Parse(File.ReadAllText(path),
                error => mod.Monitor.Log($"{BreedingOrder.FileName} {error}", LogLevel.Warn));
            orderCatalog = parsed;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            mod.Monitor.Log(L.T("ui.could-not-load-orders-keeping-previous", e.Message), LogLevel.Warn);
        }
    }

    private sealed partial class BenchMenu
    {
        private const string JournalKey = "StardewGenetics.Core/Journal1";
        private int albumIndex;
        private int orderIndex;
        private static OrderDate Today => new(Game1.Date.Season.ToString(), Game1.Date.Year, Game1.Date.DayOfMonth);
        private OrderDate orderDate;
        private BreedingOrder[] orders = Array.Empty<BreedingOrder>();
        private BreedingOrder? Order => orders.ElementAtOrDefault(orderIndex);
        private string OrderHint()
        {
            if (Order is not { } order) return L.T("ui.no-orders-this-season");
            string season = orderDate.Season.ToLowerInvariant() switch
            {
                "spring" => L.T("ui.spring"), "summer" => L.T("ui.summer"), "fall" => L.T("ui.fall"), _ => L.T("ui.winter")
            };
            string repeat = order.Repeat switch { "Week" => L.T("ui.weekly"), "Season" => L.T("ui.seasonal"), _ => L.T("ui.once") };
            return L.T("ui.click-to-switch-deliver-one-crop", season, orderIndex + 1, orders.Length, repeat);
        }
        private BreedingJournal? album;
        private string description = "";

        private static string? JournalData =>
            Game1.player.modData.TryGetValue(JournalKey, out var raw) ? raw : null;

        internal static bool ReadVariety(Item item, out GenomeData genome)
        {
            if (ReadHarvest(item, out genome)) return true;
            if (genetics.IsAsexualProduct(item.ItemId))
                return item.modData.TryGetValue(GenomeKey, out var sample) &&
                    binding.TryDecodeViable(sample, out genome) && genome.SourceId == item.ItemId;
            return IsSeed(item) && !item.modData.ContainsKey(HarvestKey)
                && item.modData.TryGetValue(GenomeKey, out var raw)
                && binding.CanPlant(item.ItemId, raw) && binding.TryDecode(raw, out genome);
        }

        private static bool ValidCrop(BreedingOrder order)
        {
            if (!Crop.TryGetData(order.Source, out var crop))
            {
                log.LogOnce(L.T("ui.skipped-order-unknown-seed", order.Id, order.Source), LogLevel.Warn);
                return false;
            }
            if (crop.RegrowDays <= 0 && order.Requirements.ContainsKey("RegrowthRate"))
            {
                log.LogOnce(L.T("ui.skipped-order-crop-cannot-regrow", order.Id, order.Source), LogLevel.Warn);
                return false;
            }
            return true;
        }

        private void OpenJournal()
        {
            album = BreedingJournal.Read(JournalData);
            if (page == Page.Album) TurnAlbum(0);
            if (page == Page.Orders && orderDate != Today)
            {
                orderDate = Today;
                orders = orderCatalog.Where(o => o.Available(orderDate) && ValidCrop(o))
                    .OrderBy(o => album?.Completed.Contains(o.CompletionKey(orderDate)) == true)
                    .ThenBy(o => o.Seasons.Length == 0).ToArray();
                orderIndex = 0;
            }
        }

        private void TurnAlbum(int delta)
        {
            if (album == null || album.Entries.Count == 0) return;
            albumIndex = Math.Clamp(albumIndex + delta, 0, album.Entries.Count - 1);
            var entry = album.Entries[albumIndex];
            description = binding.TryDecode(entry.Genome, out var genome)
                ? display.Describe(genome, Crop.TryGetData(genome.SourceId, out var crop) && crop.RegrowDays > 0, progress.Level)
                : L.T("ui.cannot-read-this-variety-record-preserved");
        }

        private string RegisterItems(IEnumerable<Item> items, bool batch)
        {
            var journal = BreedingJournal.Read(JournalData);
            if (journal == null) return L.T("ui.cannot-read-journal-data-preserved");
            int before = journal.Entries.Count, eligible = 0, xp = progress.Experience;
            string date = Game1.Date.ToString();
            foreach (var item in items)
            {
                if (!ReadVariety(item, out var genome)) continue;
                eligible++;
                if (validResearch) progress.Observe(genetics, genome, settings);
                albumIndex = journal.Register(binding, genome, item.DisplayName, date, FamilyOf(item));
            }
            if (eligible == 0) return L.T("ui.no-eligible-seeds-or-produce");
            int added = journal.Entries.Count - before;
            if (added > 0) Game1.player.modData[JournalKey] = JsonSerializer.Serialize(journal);
            if (validResearch)
            {
                progress.Steps.Add("Register");
                SaveResearch(progress);
                if (progress.Experience > xp)
                    Game1.addHUDMessage(new HUDMessage(L.T("ui.research-xp", progress.Experience - xp)));
            }
            if (batch) return L.T("ui.registered-lines-skipped-duplicate-stacks-nothing", added, eligible - added);
            return added == 0 ? L.T("ui.already-on-collection-page", albumIndex + 1)
                : L.T("ui.registered-on-page-nothing-consumed", albumIndex + 1);
        }

        private string SaveJournal(Choice choice)
        {
            if (page == Page.Register) return RegisterItems(new[] { choice.Item }, false);
            var journal = BreedingJournal.Read(JournalData);
            if (journal == null) return L.T("ui.cannot-read-journal-data-preserved");
            var player = Game1.player;
            if (Order is not { } order || orderDate != Today || !order.Available(orderDate) || !ValidCrop(order))
                return L.T("ui.order-unavailable-choose-again");
            if (journal.Completed.Contains(order.CompletionKey(orderDate))) return L.T("ui.already-completed-choose-another-order");
            if (!ReadHarvest(choice.Item, out var harvest) || !journal.TryComplete(order, genetics, harvest, orderDate))
                return L.T("ui.crop-or-traits-do-not-match");
            if (player.Money > int.MaxValue - order.Gold) return L.T("ui.gold-limit-reached");
            string updated = JsonSerializer.Serialize(journal);
            if (choice.Item.Stack == 1) player.Items[choice.Slot] = null;
            else choice.Item.Stack--;
            player.modData[JournalKey] = updated;
            player.Money += order.Gold;
            return L.T("ui.delivered-for-g", order.Gold);
        }

        private void DrawAlbum(SpriteBatch b)
        {
            if (album == null || album.Entries.Count == 0)
            {
                Text(b, album == null ? L.T("ui.damaged-journal-data-preserved") : L.T("ui.no-lines-yet-register-seeds-or"),
                    new Rectangle(X + 30, Y + 130, W - 60, H - 180), Ink);
                return;
            }
            var entry = album.Entries[albumIndex];
            Text(b, entry.Name + "  ·  " + entry.Date, new Rectangle(X + 30, Y + 115, W - 60, 46), Green, 1.2f);
            Text(b, description, new Rectangle(X + 30, Y + 164, W - 60, H - 250), Ink);
            Box(b, Prev, L.T("ui.previous"), enabled: albumIndex > 0);
            Box(b, Next, L.T("ui.next"), enabled: albumIndex + 1 < album.Entries.Count);
            string family = Locked(Page.Family) ? L.T("ui.pedigree-requires-level", Unlock(Page.Family)) : entry.Family == null ? L.T("ui.no-archived-pedigree") : L.T("ui.view-pedigree");
            Box(b, AlbumLink, $"{albumIndex + 1}/{album.Entries.Count} · {family}", enabled: !Locked(Page.Family) && entry.Family != null);
        }
    }
}
