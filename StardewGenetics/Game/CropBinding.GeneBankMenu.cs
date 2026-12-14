using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using StardewModdingAPI;
using StardewValley.Menus;
using StardewGenetics.Persistence;

namespace StardewGenetics.Game;

internal static partial class CropBinding
{
    private sealed class GeneBankMenu : IClickableMenu
    {
        private int offset;
        private int groupOffset;
        private Rectangle CheckRow(int i) => new(Row(i).Right - 44, Row(i).Y, 44, Row(i).Height);
        private int detailOffset;
        private int DetailHeight => Math.Clamp(height / 4, 72, 180);
        private Rectangle DetailArea => new(xPositionOnScreen + 24, yPositionOnScreen + height - 164 - DetailHeight, width - 48, DetailHeight);
        private int category;
        private Rectangle CategoryTab(int i) => new(xPositionOnScreen + 24 + i * ((width - 48) / 5), yPositionOnScreen + 58, (width - 48) / 5 - 4, 36);
        private int CategoryOf(Item item) => item.ItemId == SeedlingId ? 1 : item.ItemId == GameteId ? 4 : item.ItemId == AbnormalId || IsSeed(item) ? 2 : 3;
        private string CategoryLabel(int i) => L.T("bank.category-" + i);
        private string? selectedGroup;
        private (string Key, GeneBankEntry[] Entries)[] groups = Array.Empty<(string, GeneBankEntry[])>();
        private GeneBankEntry[] VisibleEntries => groups.FirstOrDefault(g => g.Key == selectedGroup).Entries ?? Array.Empty<GeneBankEntry>();
        private string? BankSource(Item item)
        {
            if (item.ItemId == GameteId)
                return ReadGamete(item, out var gamete) ? gamete.SourceId : null;
            return item.modData.TryGetValue(GenomeKey, out var raw) && binding.TryDecode(raw, out var genome)
                ? genome.SourceId : null;
        }
        private string GroupKey(GeneBankEntry e) => rowItems.TryGetValue(e.Id, out var item)
            ? BankSource(item) is string source && !string.IsNullOrWhiteSpace(source)
                ? "crop:" + source : "item:" + item.QualifiedItemId
            : "entry:" + e.Id;
        private string GroupName(GeneBankEntry e) => rowItems.TryGetValue(e.Id, out var item) && BankSource(item) is string source
            ? CropName(source) : rowNames[e.Id];
        private Rectangle GroupRow(int i) => new(xPositionOnScreen + 24, Row(i).Y, (width - 64) / 2, 44);
        private string? lastBankRaw;
        private bool ReadOnly => !Context.IsMainPlayer;
        private bool depositMode;
        private readonly Dictionary<int, (Item Item, int Count)> depositSelection = new();
        private int? activeDepositSlot;
        private int[] DepositSlots => Enumerable.Range(0, Game1.player.Items.Count)
            .Where(i => Game1.player.Items[i] is Item item && TryBankSnapshot(item, out _)).ToArray();
        private Rectangle DepositMode => new(xPositionOnScreen + 24, yPositionOnScreen + height - 160, 180, 36);
        private string message = "";
        private IReadOnlyList<GeneBankEntry> rows = Array.Empty<GeneBankEntry>();
        private readonly Dictionary<Guid, string> rowNames = new();
        private readonly Dictionary<Guid, Item> rowItems = new();
        private readonly TextBox search = new(null, null, Game1.smallFont, Game1.textColor) { textLimit = 64 };
        private string lastSearch = "";
        private bool favoritesOnly;
        private bool quantityOrder;
        private readonly HashSet<Guid> batchSelection = new();
        private Guid[]? pendingScope;
        private Rectangle FooterCell(int index, int columns, int bottom, int h)
        {
            int cell = Math.Max(1, (width - 48) / columns);
            return new Rectangle(xPositionOnScreen + 24 + index * cell, yPositionOnScreen + height - bottom, Math.Max(1, cell - 4), h);
        }
        private Rectangle BatchWithdraw => FooterCell(2, 4, 65, 44);
        private Rectangle FilterFavorites => new(xPositionOnScreen + width - 220, yPositionOnScreen + 18, 90, 36);
        private Rectangle SortQuantity => new(xPositionOnScreen + width - 124, yPositionOnScreen + 18, 100, 36);
        private Guid? selected;
        private long quantity = 1;
        private Guid? pendingMix;
        private long pendingQuantity;
        private Rectangle ConfirmMix => FooterCell(0, 4, 65, 44);
        private Rectangle CancelMix => FooterCell(1, 4, 65, 44);
        private Rectangle All => FooterCell(5, 6, 112, 36);
        private Rectangle Less => FooterCell(0, 6, 112, 36);
        private Rectangle More => FooterCell(2, 6, 112, 36);
        private Rectangle Favorite => FooterCell(3, 6, 112, 36);
        private Rectangle Lock => FooterCell(4, 6, 112, 36);
        private Rectangle DepositAll => FooterCell(0, 4, 65, 44);
        private Rectangle Withdraw => FooterCell(1, 4, 65, 44);
        private Rectangle Row(int i) => new(xPositionOnScreen + (depositMode ? 24 : width / 2 + 8), yPositionOnScreen + 154 + i * 48, depositMode ? width - 48 : (width - 64) / 2, 44);
        private int VisibleRows => Math.Max(1, (height - 324 - (depositMode ? 0 : DetailHeight)) / 48);

        internal GeneBankMenu() : base(0, 0, 700, 520, true)
        {
            Layout();
            Refresh();
        }

        private void Layout()
        {
            width = Math.Min(1000, Game1.uiViewport.Width - 32);
            height = Math.Min(800, Game1.uiViewport.Height - 32);
            xPositionOnScreen = (Game1.uiViewport.Width - width) / 2;
            yPositionOnScreen = (Game1.uiViewport.Height - height) / 2;
            search.X = xPositionOnScreen + 24;
            search.Y = yPositionOnScreen + 106;
            search.Width = Math.Max(80, width - 48);
            search.Height = 36;
            initializeUpperRightCloseButton();
        }

        private void Refresh()
        {
            lastBankRaw = Game1.getFarm().modData.TryGetValue(BankKey, out var raw) ? raw : null;
            rows = TryReadBank(out var bank) && bank != null ? bank.Entries : Array.Empty<GeneBankEntry>();
            if (favoritesOnly) rows = rows.Where(e => e.Favorite).ToArray();
            rowNames.Clear();
            rowItems.Clear();
            Game1.player.modData.TryGetValue(JournalKey, out var journalRaw);
            var journal = BreedingJournal.Read(journalRaw);
            foreach (var entry in rows)
            {
                var item = RestoreBankItem(entry.Snapshot);
                if (item != null) rowItems[entry.Id] = item;
                rowNames[entry.Id] = item?.DisplayName ?? L.T("bank.unavailable");
                if (item != null && item.ItemId != GameteId && (settings.ShowGenotype || settings.ShowPhenotype) &&
                    settings.Visible(GeneticInfo.Pedigree, ViewLevel) &&
                    Line(item) is string family && family is not ("" or FamilyStack.Mixed or FamilyStack.Unknown) &&
                    item.modData.TryGetValue(GenomeKey, out var genomeRaw) && binding.TryDecode(genomeRaw, out _) &&
                    journal.Entries.FirstOrDefault(e => e.Family == family && binding.CanStack(e.Genome, genomeRaw)) is { } registered)
                    rowNames[entry.Id] += " · " + registered.Name;
            }
            if (category != 0) rows = rows.Where(e => rowItems.TryGetValue(e.Id, out var item) && CategoryOf(item) == category).ToArray();
            if (!string.IsNullOrWhiteSpace(search.Text))
                rows = rows.Where(e => rowNames[e.Id].Contains(search.Text.Trim(), StringComparison.CurrentCultureIgnoreCase) || GroupName(e).Contains(search.Text.Trim(), StringComparison.CurrentCultureIgnoreCase)).ToArray();
            rows = (quantityOrder ? rows.OrderByDescending(e => e.Quantity) :
                rows.OrderBy(e => rowNames[e.Id], StringComparer.CurrentCultureIgnoreCase)).ToArray();
            groups = rows.GroupBy(GroupKey).Select(g => (g.Key, g.ToArray())).ToArray();
            if (!groups.Any(g => g.Key == selectedGroup)) selectedGroup = groups.FirstOrDefault().Key;
            groupOffset = Math.Clamp(groupOffset, 0, Math.Max(0, groups.Length - VisibleRows));
            offset = Math.Clamp(offset, 0, Math.Max(0, (depositMode ? DepositSlots.Length : VisibleEntries.Length) - VisibleRows));
            if (VisibleEntries.FirstOrDefault(e => e.Id == selected) is { } current)
                quantity = Math.Clamp(quantity, 1, current.Quantity);
            else { selected = null; quantity = 1; }
            batchSelection.IntersectWith(rows.Where(e => !e.Locked).Select(e => e.Id));
        }

        public override void gameWindowSizeChanged(Rectangle oldBounds, Rectangle newBounds)
        {
            Layout();
            Refresh();
        }

        public override void update(GameTime time)
        {
            base.update(time);
            if (Context.IsWorldReady)
            {
                string? raw = Game1.getFarm().modData.TryGetValue(BankKey, out var value) ? value : null;
                if (!string.Equals(raw, lastBankRaw, StringComparison.Ordinal)) Refresh();
            }
            if (lastSearch != search.Text)
            {
                lastSearch = search.Text;
                offset = 0;
                Refresh();
            }
        }

        public override void receiveScrollWheelAction(int direction)
        {
            if (!depositMode && DetailArea.Contains(Game1.getMouseX(), Game1.getMouseY()))
            {
                if (selected is Guid id && rowItems.TryGetValue(id, out var item))
                    detailOffset = Math.Clamp(detailOffset - Math.Sign(direction), 0, Math.Max(0, EntryDetails(item).Split('\n').Length - Math.Max(1, (DetailHeight - 30) / 24)));
                return;
            }
            if (!depositMode && Game1.getMouseX() < xPositionOnScreen + width / 2)
                groupOffset = Math.Clamp(groupOffset - Math.Sign(direction), 0, Math.Max(0, groups.Length - VisibleRows));
            else offset = Math.Clamp(offset - Math.Sign(direction), 0, Math.Max(0, (depositMode ? DepositSlots.Length : VisibleEntries.Length) - VisibleRows));
        }

        public override void receiveLeftClick(int x, int y, bool playSound = true)
        {
            base.receiveLeftClick(x, y, playSound);
            if (Game1.activeClickableMenu != this) return;
            if (ReadOnly && pendingRemoteMix != null)
            {
                if (ConfirmMix.Contains(x, y)) DecideRemoteBankMix(true);
                else if (CancelMix.Contains(x, y)) DecideRemoteBankMix(false);
                return;
            }
            if (ReadOnly && (pendingBankTransfer != Guid.Empty || pendingBankFlags != null)) return;
            if (pendingMix is Guid pending)
            {
                if (ConfirmMix.Contains(x, y))
                {
                    long moved = WithdrawBankMixed(Game1.player, pendingScope ?? new[] { pending }, pendingQuantity, true);
                    message = moved.ToString();
                    pendingMix = null;
                    pendingScope = null;
                    pendingQuantity = 0;
                    Refresh();
                }
                else if (CancelMix.Contains(x, y))
                {
                    pendingMix = null;
                    pendingScope = null;
                    pendingQuantity = 0;
                    message = "";
                    Refresh();
                }
                return;
            }
            if (DepositMode.Contains(x, y))
            {
                depositMode = !depositMode;
                depositSelection.Clear();
                activeDepositSlot = null;
                offset = 0;
                search.Selected = false;
                Refresh();
                return;
            }
            if (depositMode)
            {
                if (activeDepositSlot is int active && depositSelection.TryGetValue(active, out var chosenDeposit) &&
                    (Less.Contains(x, y) || More.Contains(x, y) || All.Contains(x, y)))
                {
                    int limit = Math.Max(1, chosenDeposit.Item.Stack);
                    int count = All.Contains(x, y) ? limit : (int)Math.Clamp(
                        (long)chosenDeposit.Count + (Less.Contains(x, y) ? -1 : 1), 1, limit);
                    depositSelection[active] = (chosenDeposit.Item, count);
                    return;
                }
                if (DepositAll.Contains(x, y))
                {
                    var requested = depositSelection
                        .Where(p => p.Key < Game1.player.Items.Count && ReferenceEquals(Game1.player.Items[p.Key], p.Value.Item))
                        .Select(p => (p.Key, p.Value.Count)).ToArray();
                    if (ReadOnly)
                    {
                        if (!SendRemoteBankDeposit(requested)) return;
                        depositMode = false;
                    }
                    else message = DepositBankSlots(Game1.player, requested).ToString();
                    depositSelection.Clear();
                    activeDepositSlot = null;
                    offset = 0;
                    Refresh();
                    return;
                }
                var slots = DepositSlots;
                for (int i = 0; i < VisibleRows && offset + i < slots.Length; i++)
                    if (Row(i).Contains(x, y))
                    {
                        int slot = slots[offset + i];
                        if (activeDepositSlot == slot && depositSelection.Remove(slot))
                            activeDepositSlot = null;
                        else if (Game1.player.Items[slot] is Item item)
                        {
                            if (!depositSelection.TryGetValue(slot, out var previous) || !ReferenceEquals(previous.Item, item))
                                depositSelection[slot] = (item, item.Stack);
                            activeDepositSlot = slot;
                        }
                        return;
                    }
                return;
            }
            for (int i = 0; i < 5; i++)
                if (CategoryTab(i).Contains(x, y)) { category = i; offset = groupOffset = 0; selected = null; search.Selected = false; Refresh(); return; }
            if (new Rectangle(search.X, search.Y, search.Width, 36).Contains(x, y))
            {
                search.Selected = true;
                return;
            }
            search.Selected = false;
            if (FilterFavorites.Contains(x, y)) { favoritesOnly = !favoritesOnly; offset = 0; Refresh(); return; }
            if (SortQuantity.Contains(x, y)) { quantityOrder = !quantityOrder; offset = 0; Refresh(); return; }
            if (All.Contains(x, y) && rows.FirstOrDefault(e => e.Id == selected) is { } chosen)
            { quantity = chosen.Quantity; return; }
            if (Less.Contains(x, y)) { quantity = Math.Max(1, quantity - 1); return; }
            if (More.Contains(x, y)) { long limit = rows.FirstOrDefault(e => e.Id == selected)?.Quantity ?? 1; if (quantity < limit) quantity++; return; }
            if (selected is Guid flagId && (Favorite.Contains(x, y) || Lock.Contains(x, y)))
            {
                if (ReadOnly)
                {
                    var remote = rows.FirstOrDefault(e => e.Id == flagId);
                    if (remote != null) SendBankFlags(remote,
                        Favorite.Contains(x, y) ? !remote.Favorite : remote.Favorite,
                        Lock.Contains(x, y) ? !remote.Locked : remote.Locked);
                    return;
                }
                if (TryLoadBank(out var bank) && bank != null && bank.Entries.FirstOrDefault(e => e.Id == flagId) is { } entry)
                {
                    bank.SetFlags(flagId, Favorite.Contains(x, y) ? !entry.Favorite : entry.Favorite,
                        Lock.Contains(x, y) ? !entry.Locked : entry.Locked);
                    CommitBankInventory(Game1.player, bank.Encode(), Array.Empty<(int Slot, Item? Item, int Count)>());
                    Refresh();
                }
                return;
            }
            if (DepositAll.Contains(x, y))
            {
                if (ReadOnly) SendRemoteBankDeposit(DepositSlots.Select(slot => (slot, Game1.player.Items[slot].Stack)));
                else message = DepositAllBankMaterials(Game1.player).ToString();
                Refresh();
                return;
            }
            if (BatchWithdraw.Contains(x, y) && batchSelection.Count > 0)
            {
                var scope = rows.Where(e => batchSelection.Contains(e.Id) && !e.Locked).Select(e => e.Id).ToArray();
                long requested = (long)Math.Min(long.MaxValue, rows.Where(e => scope.Contains(e.Id)).Sum(e => (decimal)e.Quantity));
                if (requested <= 0) return;
                if (ReadOnly) { SendRemoteBankWithdrawal(scope, requested); return; }
                long safe = WithdrawBankSafe(Game1.player, scope, requested);
                message = safe.ToString();
                long remainder = requested - safe;
                if (remainder > 0)
                {
                    long possible = WithdrawBankMixed(Game1.player, scope, remainder, false);
                    if (possible > 0)
                    {
                        pendingMix = scope[0];
                        pendingScope = scope;
                        pendingQuantity = possible;
                    }
                }
                Refresh();
                return;
            }
            if (Withdraw.Contains(x, y) && selected is Guid id && VisibleEntries.Any(e => e.Id == id && !e.Locked))
            {
                if (ReadOnly) { SendRemoteBankWithdrawal(new[] { id }, quantity); return; }
                long safe = WithdrawBankSafe(Game1.player, new[] { id }, quantity);
                message = safe.ToString();
                long remainder = quantity - safe;
                if (remainder > 0)
                {
                    long possible = WithdrawBankMixed(Game1.player, new[] { id }, remainder, false);
                    if (possible > 0)
                    {
                        pendingMix = id;
                        pendingScope = new[] { id };
                        pendingQuantity = possible;
                    }
                }
                Refresh();
                return;
            }
            for (int i = 0; i < VisibleRows && groupOffset + i < groups.Length; i++)
                if (GroupRow(i).Contains(x, y)) { selectedGroup = groups[groupOffset + i].Key; selected = null; quantity = 1; offset = 0; return; }
            for (int i = 0; i < VisibleRows && offset + i < VisibleEntries.Length; i++)
                if (Row(i).Contains(x, y))
                {
                    var entry = VisibleEntries[offset + i];
                    selected = entry.Id; quantity = 1; detailOffset = 0;
                    if (CheckRow(i).Contains(x, y) && !entry.Locked)
                        if (!batchSelection.Add(entry.Id)) batchSelection.Remove(entry.Id);
                    return;
                }
        }

        public override void receiveRightClick(int x, int y, bool playSound = true)
        {
            if (pendingMix != null || depositMode || (ReadOnly && (pendingBankTransfer != Guid.Empty || pendingBankFlags != null || pendingRemoteMix != null))) return;
            for (int i = 0; i < VisibleRows && offset + i < VisibleEntries.Length; i++)
                if (Row(i).Contains(x, y))
                {
                    var entry = VisibleEntries[offset + i];
                    if (entry.Locked) return;
                    var id = entry.Id;
                    if (!batchSelection.Add(id)) batchSelection.Remove(id);
                    return;
                }
        }

        public override void draw(SpriteBatch b)
        {
            IClickableMenu.drawTextureBox(b, xPositionOnScreen, yPositionOnScreen, width, height, Color.White);
            DrawFitted(b, new Rectangle(xPositionOnScreen + 24, yPositionOnScreen + 12, Math.Max(1, width - 300), 40), L.T("bank.title"));
            if (depositMode)
            {
                var slots = DepositSlots;
                for (int i = 0; i < VisibleRows && offset + i < slots.Length; i++)
                {
                    int slot = slots[offset + i];
                    var item = Game1.player.Items[slot];
                    var rect = Row(i);
                    b.Draw(Game1.staminaRect, rect, depositSelection.ContainsKey(slot) ? Color.Wheat : Color.Bisque);
                    item.drawInMenu(b, new Vector2(rect.X + 4, rect.Y - 10), 0.65f);
                    string countLabel = depositSelection.TryGetValue(slot, out var picked) && ReferenceEquals(picked.Item, item)
                        ? picked.Count + "/" + item.Stack : item.Stack.ToString();
                    DrawFitted(b, new Rectangle(rect.X + 56, rect.Y, Math.Max(1, rect.Width - 60), rect.Height), item.DisplayName + " × " + countLabel);
                }
                if (activeDepositSlot is int active && depositSelection.TryGetValue(active, out var chosenDeposit))
                {
                    DrawButton(b, Less, "-");
                    DrawButton(b, More, "+");
                    DrawButton(b, All, L.T("bank.all"));
                    DrawFitted(b, FooterCell(1, 6, 112, 36), chosenDeposit.Count.ToString());
                }
                DrawButton(b, DepositMode, L.T("bank.title"));
                DrawButton(b, DepositAll, L.T("bank.deposit-selected") + " (" + depositSelection.Count + ")");
                DrawFitted(b, FooterCell(1, 2, 65, 44), message);
                base.draw(b);
                drawMouse(b);
                return;
            }
            for (int i = 0; i < VisibleRows && groupOffset + i < groups.Length; i++)
            {
                var group = groups[groupOffset + i];
                var rect = GroupRow(i);
                var first = group.Entries[0];
                b.Draw(Game1.staminaRect, rect, group.Key == selectedGroup ? Color.Wheat : Color.Bisque);
                if (rowItems.TryGetValue(first.Id, out var groupIcon)) groupIcon.drawInMenu(b, new Vector2(rect.X + 4, rect.Y - 10), 0.65f);
                DrawFitted(b, new Rectangle(rect.X + 52, rect.Y, Math.Max(1, rect.Width - 52), rect.Height), GroupName(first) + " × " + group.Entries.Sum(e => (decimal)e.Quantity) + " (" + group.Entries.Length + ")");
            }
            for (int i = 0; i < VisibleRows && offset + i < VisibleEntries.Length; i++)
            {
                var entry = VisibleEntries[offset + i];
                var rect = Row(i);
                b.Draw(Game1.staminaRect, rect, selected == entry.Id ? Color.Wheat : Color.Bisque);
                if (rowItems.TryGetValue(entry.Id, out var icon))
                    icon.drawInMenu(b, new Vector2(rect.X + 4, rect.Y - 10), 0.65f);
                DrawFitted(b, new Rectangle(rect.X + 56, rect.Y, Math.Max(1, rect.Width - 104), rect.Height), rowNames[entry.Id] + " × " + entry.Quantity + (entry.Favorite ? " *" : ""));
                DrawButton(b, CheckRow(i), entry.Locked ? "—" : batchSelection.Contains(entry.Id) ? "[X]" : "[ ]");
            }
            for (int i = 0; i < 5; i++) DrawButton(b, CategoryTab(i), (category == i ? "[" : "") + CategoryLabel(i) + (category == i ? "]" : ""));
            if (selected is Guid detailId && rowItems.TryGetValue(detailId, out var detailItem))
            {
                string detail = EntryDetails(detailItem);
                var area = DetailArea;
                b.Draw(Game1.staminaRect, area, Color.Bisque);
                DrawFitted(b, new Rectangle(area.X, area.Y, area.Width, 28), rowNames[detailId] + " · " + L.T("bank.detail-scroll"));
                var lines = detail.Split('\n');
                int count = Math.Max(1, (area.Height - 30) / 24);
                detailOffset = Math.Clamp(detailOffset, 0, Math.Max(0, lines.Length - count));
                for (int i = 0; i < count && i + detailOffset < lines.Length; i++)
                    DrawFitted(b, new Rectangle(area.X, area.Y + 28 + i * 24, area.Width, 24), lines[i + detailOffset]);
            }
            var searchRect = new Rectangle(search.X, search.Y, search.Width, 36);
            b.Draw(Game1.staminaRect, searchRect, Color.Wheat);
            DrawFitted(b, searchRect, string.IsNullOrEmpty(search.Text) && !search.Selected ? L.T("bank.search") : search.Text + (search.Selected ? "|" : ""));
            DrawButton(b, FilterFavorites, favoritesOnly ? L.T("bank.favorite") + " ✓" : L.T("bank.favorite"));
            DrawButton(b, SortQuantity, L.T(quantityOrder ? "bank.sort-quantity" : "bank.sort-name"));
            if (ReadOnly)
            {
                message = pendingBankTransfer != Guid.Empty
                    ? L.T(bankTransferTimedOut ? "bank.remote-rejected" : "bank.remote-wait")
                    : bankTransferResult is bool transferred ? L.T(transferred ? "bank.remote-ok" : "bank.remote-rejected")
                    : pendingBankFlags != null ? L.T("bank.remote-wait")
                    : bankFlagsResult is bool applied ? L.T(applied ? "bank.remote-ok" : "bank.remote-rejected") : "";
            }
            DrawButton(b, All, L.T("bank.all"));
            DrawButton(b, Less, "-");
            DrawButton(b, More, "+");
            var activeEntry = VisibleEntries.FirstOrDefault(e => e.Id == selected);
            DrawButton(b, Favorite, L.T("bank.favorite") + (activeEntry?.Favorite == true ? " ✓" : ""));
            DrawButton(b, Lock, L.T("bank.lock") + (activeEntry?.Locked == true ? " ✓" : ""));
            DrawFitted(b, FooterCell(1, 6, 112, 36), quantity.ToString());
            if (ReadOnly && pendingRemoteMix != null)
            {
                DrawButton(b, ConfirmMix, L.T("bank.confirm-mix"));
                DrawButton(b, CancelMix, L.T("bank.cancel-mix"));
                long mixedQuantity = pendingRemoteMix.Slots.Sum(s => (long)s.AfterCount - s.BeforeCount);
                b.DrawString(Game1.smallFont, L.T("bank.mix-warning", mixedQuantity),
                    new Vector2(xPositionOnScreen + 24, Less.Y - 24), Game1.textColor);
            }
            else if (pendingMix != null)
            {
                DrawButton(b, ConfirmMix, L.T("bank.confirm-mix"));
                DrawButton(b, CancelMix, L.T("bank.cancel-mix"));
                b.DrawString(Game1.smallFont, L.T("bank.mix-warning", pendingQuantity),
                    new Vector2(xPositionOnScreen + 24, Less.Y - 24), Game1.textColor);
            }
            else
            {
                DrawButton(b, DepositMode, L.T("bank.deposit-select"));
                DrawButton(b, DepositAll, L.T("bank.deposit-all"));
                DrawButton(b, Withdraw, L.T("bank.withdraw"));
                DrawButton(b, BatchWithdraw, L.T("bank.batch-withdraw") + " (" + batchSelection.Count + ")");
            }
            DrawFitted(b, FooterCell(3, 4, 65, 44), message);
            base.draw(b);
            for (int i = 0; selected == null && i < VisibleRows && offset + i < VisibleEntries.Length; i++)
                if (Row(i).Contains(Game1.getMouseX(), Game1.getMouseY()) &&
                    rowItems.TryGetValue(VisibleEntries[offset + i].Id, out var hovered))
                {
                    string detail = EntryDetails(hovered);
                    if (!string.IsNullOrWhiteSpace(detail))
                        IClickableMenu.drawHoverText(b, detail, Game1.smallFont);
                    break;
                }
            drawMouse(b);
        }

        private string EntryDetails(Item item)
        {
            if (item.ItemId == GameteId)
                return ViewLevel >= settings.Required("Extract") ? DescribeGamete(item) : L.T("ui.info-unknown");
            if (!item.modData.TryGetValue(GenomeKey, out var raw) || !binding.TryDecode(raw, out var genome))
                return L.T("ui.info-unknown");
            string info = display.Describe(genome, Crop.TryGetData(genome.SourceId, out var crop) && crop.RegrowDays > 0, ViewLevel);
            if (settings.Visible(GeneticInfo.Pedigree, ViewLevel) && Line(item) is string id)
            {
                Game1.getFarm().modData.TryGetValue(NodePrefix + id, out var record);
                info += "\n" + (settings.Visible(GeneticInfo.MutationDetails, ViewLevel)
                    ? FamilyNode.Describe(id, record) : L.T("ui.info-family", id[..Math.Min(6, id.Length)]));
            }
            return info;
        }

        private static void DrawButton(SpriteBatch b, Rectangle rect, string label)
        {
            b.Draw(Game1.staminaRect, rect, Color.Tan);
            b.Draw(Game1.staminaRect, new Rectangle(rect.X + 1, rect.Y + 1, Math.Max(1, rect.Width - 2), Math.Max(1, rect.Height - 2)), Color.Wheat);
            DrawFitted(b, rect, label);
        }

        private static void DrawFitted(SpriteBatch b, Rectangle rect, string label)
        {
            Vector2 size = Game1.smallFont.MeasureString(label);
            float scale = Math.Min(1f, Math.Max(1f, rect.Width - 12f) / Math.Max(1f, size.X));
            b.DrawString(Game1.smallFont, label, new Vector2(rect.Center.X - size.X * scale / 2, rect.Center.Y - size.Y * scale / 2), Game1.textColor, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }
    }
}
