using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StardewGenetics.Persistence;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Menus;

namespace StardewGenetics.Game;

internal static partial class CropBinding
{
    private sealed class GeneBankMenu : IClickableMenu
    {
        private const int SlotSize = 64;
        private const int SlotPitchY = 68;
        private static readonly int?[] Qualities = { null, 0, 1, 2, 4 };
        private readonly TextBox search = new(null, null, Game1.smallFont, Game1.textColor) { textLimit = 64 };
        private readonly Dictionary<Guid, Item> items = new();
        private readonly Dictionary<string, string> cropNames = new(StringComparer.Ordinal);
        private readonly Dictionary<Guid, string> registeredNames = new();
        private readonly Dictionary<Guid, string> summaries = new();
        private readonly HashSet<Guid> chromosomeDetails = new();
        private InventoryMenu inventory = null!;
        private Item[] inventoryPage = Array.Empty<Item>();
        private string[] crops = Array.Empty<string>();
        private ILookup<string, GeneBankGroup> groups = Array.Empty<GeneBankGroup>().ToLookup(g => g.Key.Crop);
        private GeneBankGroup[] visible = Array.Empty<GeneBankGroup>();
        private string? selectedCrop;
        private GeneBankGroupKey? recordsOf;
        private int cropOffset, rowOffset, inventoryOffset, columns, inventoryRows;
        private int quality, resource;
        private bool favoritesOnly;
        private (Guid[] Scope, long Quantity, bool FavoritesOnly)? pendingMix;
        private Rectangle MixPanel => new(Left, Top + (height - 5 * Control) / 2, BodyWidth, 5 * Control);
        private Rectangle MixButton(bool confirm) => new(Left + (confirm ? 4 : BodyWidth / 2 + 2),
            MixPanel.Bottom - Control - 4, Math.Max(1, BodyWidth / 2 - 6), Control);
        private string? lastBankRaw;
        private string lastSearch = "", status = "";
        private int lastLevel = -1;
        private bool lastDetailed, lastGenotype, lastPhenotype;

        private bool Compact => height < 390;
        private int Pad => Compact ? 6 : 22;
        private int Control => Compact ? 20 : 34;
        private int TitleHeight => Compact ? 22 : 40;
        private int RowHeight => Compact ? 24 : 42;
        private int Left => xPositionOnScreen + Pad;
        private int Right => xPositionOnScreen + width - Pad;
        private int BodyWidth => Math.Max(2, Right - Left);
        private int Divider => Left + BodyWidth / 3;
        private int Top => yPositionOnScreen + Pad;
        private int FilterTop => Top + TitleHeight + Control;
        private int BodyTop => FilterTop + Control + 3;
        private int StatusY => yPositionOnScreen + height - Pad - Control;
        private int InventoryY => StatusY - inventoryRows * SlotPitchY;
        private int InventoryControlsY => InventoryY - Control - 2;
        private Rectangle DepositAll => new(Left, InventoryControlsY, Math.Max(1, BodyWidth / 2), Control);
        private Rectangle PageBack => new(Right - 102, InventoryControlsY, 28, Control);
        private Rectangle PageNext => new(Right - 28, InventoryControlsY, 28, Control);
        private Rectangle Category => new(Right - BodyWidth / 3, Top + TitleHeight, BodyWidth / 3, Control - 2);
        private Rectangle SearchBox => new(Left, Top + TitleHeight, Math.Max(1, BodyWidth / 3 - 3), Control - 2);
        private Rectangle Tab(int index)
        {
            int tabWidth = Math.Max(1, BodyWidth / 6);
            return new(SearchBox.Right + 3 + tabWidth * index, SearchBox.Y, tabWidth - 2, SearchBox.Height);
        }
        private Rectangle QualityTab(int index)
        {
            int start = Left + BodyWidth * index / Qualities.Length;
            return new(start, FilterTop, Left + BodyWidth * (index + 1) / Qualities.Length - start - 2, Control - 2);
        }
        private Rectangle CropRow(int index) => new(Left + 2, BodyTop + index * RowHeight, Divider - Left - 5, RowHeight - 2);
        private Rectangle StockRow(int index) => new(Divider + 4, BodyTop + index * RowHeight, Right - Divider - 6, RowHeight - 2);
        private int VisibleRows => Math.Max(0, (InventoryControlsY - BodyTop - 3) / RowHeight);
        private int InventoryCount => BankInventorySize(Game1.player);
        private int PageCapacity => inventoryPage.Length;
        private int LastInventoryPage => Math.Max(0, (InventoryCount - 1) / PageCapacity);
        private bool Remote => !Context.IsMainPlayer;
        private bool Busy => Remote && (pendingBankTransfer != Guid.Empty || pendingBankFlags != null);
        private GeneBankGroup? RecordGroup => recordsOf == null ? null : visible.FirstOrDefault(g => g.Key == recordsOf);
        private int StockCount => RecordGroup?.Entries.Count ?? visible.Length;

        internal GeneBankMenu() : base(0, 0, 700, 520, true)
        {
            Layout();
            Refresh();
        }

        private void Layout()
        {
            width = Math.Max(1, Math.Min(1020, Game1.uiViewport.Width - 16));
            height = Math.Max(1, Math.Min(760, Game1.uiViewport.Height - 16));
            xPositionOnScreen = (Game1.uiViewport.Width - width) / 2;
            yPositionOnScreen = (Game1.uiViewport.Height - height) / 2;
            columns = Math.Clamp(BodyWidth / SlotSize, 1, 12);
            int inventorySpace = StatusY - BodyTop - Control - RowHeight - 5;
            inventoryRows = Math.Clamp(inventorySpace / SlotPitchY, 1, 3);
            inventoryPage = new Item[columns * inventoryRows];
            inventoryOffset = Math.Clamp(inventoryOffset, 0, LastInventoryPage);
            // 原版绘制和命中判定共用同一页映射，所有写入交由库存事务。
            inventory = new InventoryMenu(Left + (BodyWidth - columns * SlotSize) / 2, InventoryY + 4,
                false, inventoryPage, BankMaterial, PageCapacity, inventoryRows);
            SyncInventoryPage();
            search.X = SearchBox.X;
            search.Y = SearchBox.Y;
            search.Width = SearchBox.Width;
            search.Height = SearchBox.Height;
            initializeUpperRightCloseButton();
            upperRightCloseButton.bounds = new Rectangle(Right - 34, yPositionOnScreen + 2, 38, 38);
            upperRightCloseButton.scale = upperRightCloseButton.baseScale = 3f;
        }

        private void SyncInventoryPage()
        {
            int first = inventoryOffset * PageCapacity;
            for (int i = 0; i < PageCapacity; i++)
                inventoryPage[i] = first + i < InventoryCount ? Game1.player.Items[first + i] : null!;
        }

        private string? EntrySource(Item item)
        {
            if (ReadGamete(item, out var gamete)) return gamete.SourceId;
            return item.modData.TryGetValue(GenomeKey, out var raw) && binding.TryDecode(raw, out var genome)
                ? genome.SourceId : null;
        }

        private static int CategoryOf(Item item) => item.ItemId == SeedlingId ? 1 : item.ItemId == GameteId ? 4 :
            item.ItemId == AbnormalId || IsSeed(item) ? 2 : 3;

        private GeneBankDisplay DescribeEntry(GeneBankEntry entry, Item? item, string query, out bool genotypeMatch)
        {
            genotypeMatch = false;
            if (item == null)
            {
                string unavailable = "unavailable:" + entry.Id;
                cropNames[unavailable] = L.T("bank.unavailable");
                int? storedQuality = GeneBankSnapshot.TryDecode(entry.Snapshot, out var snapshot) ? snapshot?.Quality : null;
                return new(unavailable, "", "", 0, false, "", "", storedQuality);
            }

            int level = ViewLevel;
            string? source = EntrySource(item);
            string cropKey = string.IsNullOrWhiteSpace(source) ? "item:" + item.QualifiedItemId : "crop:" + source;
            cropNames[cropKey] = string.IsNullOrWhiteSpace(source) ? item.DisplayName : CropName(source);
            string genotype = "";
            int ploidy = -1;
            bool abnormal = item.ItemId == AbnormalId;
            bool showPloidy = settings.Visible(GeneticInfo.Ploidy, level);
            bool showChromosomes = showPloidy && settings.Visible(GeneticInfo.Chromosomes, level);
            if (ReadGamete(item, out var gamete))
            {
                bool showComposition = settings.Visible(GeneticInfo.GameteComposition, level) && level >= settings.Required("Extract");
                if (showComposition)
                    genotype = DescribeGenotype(entry.Id, gamete.SourceId, gamete.Genes, gamete.Chromosomes, showChromosomes, query, out genotypeMatch);
                if (showPloidy && settings.ShowGenotype && level >= settings.Required("Extract")) ploidy = gamete.Ploidy;
                if (showComposition && showPloidy && settings.Visible(GeneticInfo.CompatibilityDetails, level))
                    abnormal = !gamete.IsEmpty && (!gamete.IsBalanced || !genetics.ValidateGamete(gamete));
            }
            else if (item.modData.TryGetValue(GenomeKey, out var raw) && binding.TryDecode(raw, out var genome))
            {
                if (settings.Visible(GeneticInfo.Genotype, level))
                    genotype = DescribeGenotype(entry.Id, genome.SourceId, genome.Genes.ToDictionary(p => p.Key, p => p.Value.Alleles),
                        genome.Chromosomes, showChromosomes, query, out genotypeMatch);
                if (showPloidy && settings.ShowGenotype) ploidy = genome.Ploidy;
                if (settings.CanDiagnose(level)) abnormal |= genome.IsAbnormalSeed;
            }

            // 按已获授权的可见字段分组，隐藏信息不会通过额外行或家系标签泄露。
            string family = "";
            int? generation = null;
            if (CanSeeFamily && Line(item) is { } line)
            {
                family = line;
                if (settings.Visible(GeneticInfo.MutationDetails, level) && line is not (FamilyStack.Unknown or FamilyStack.Mixed))
                {
                    Game1.getFarm().modData.TryGetValue(NodePrefix + line, out var familyRaw);
                    generation = FamilyNode.Read(line, familyRaw)?.Generation;
                }
            }
            return new(cropKey, item.QualifiedItemId, genotype, ploidy, abnormal, family, "", item.Quality, generation);
        }

        private string DescribeGenotype(Guid id, string source, Dictionary<string, List<Core.Data.AlleleDefinition>> genes,
            Dictionary<int, int> chromosomes, bool showChromosomes, string query, out bool genotypeMatch)
        {
            string summary = GeneticDisplay.BankGenotype(genes.Select(p => (p.Key, p.Value)));
            summaries[id] = summary;
            genotypeMatch = GeneBankView.MatchesGenotype(query, summary, genes.Values);
            if (showChromosomes) chromosomeDetails.Add(id);
            return GeneBankView.GenotypeIdentity(genes, showChromosomes ? genetics.LayoutFor(source) : null, chromosomes);
        }

        private bool CanSeeFamily => (settings.ShowGenotype || settings.ShowPhenotype) &&
            settings.Visible(GeneticInfo.Pedigree, ViewLevel);

        private void Refresh()
        {
            lastBankRaw = ReadBankRaw();
            lastLevel = ViewLevel;
            lastDetailed = settings.GeneBankDetailedClassification;
            lastGenotype = settings.ShowGenotype;
            lastPhenotype = settings.ShowPhenotype;
            items.Clear();
            cropNames.Clear();
            registeredNames.Clear();
            summaries.Clear();
            chromosomeDetails.Clear();

            var entries = TryReadBank(out var bank) && bank != null ? bank.Entries.Where(entry => !entry.Recipient.HasValue).ToArray() : Array.Empty<GeneBankEntry>();
            Game1.player.modData.TryGetValue(JournalKey, out var journalRaw);
            var journal = BreedingJournal.Read(journalRaw);
            var descriptions = new Dictionary<Guid, GeneBankDisplay>();
            var matching = new List<GeneBankEntry>();
            string query = search.Text.Trim();
            foreach (var entry in entries)
            {
                var item = RestoreBankItem(entry.Snapshot);
                if (item != null) items[entry.Id] = item;
                var description = DescribeEntry(entry, item, query, out bool genotypeMatch);
                descriptions[entry.Id] = description;
                if (CanSeeFamily && item != null && item.ItemId != GameteId &&
                    description.Family is not ("" or FamilyStack.Mixed or FamilyStack.Unknown) &&
                    item.modData.TryGetValue(GenomeKey, out var raw) &&
                    journal?.Entries.FirstOrDefault(e => e.Family == description.Family && binding.CanStack(e.Genome, raw)) is { } registered)
                    registeredNames[entry.Id] = registered.Name;
                if (resource != 0 && (item == null || CategoryOf(item) != resource)) continue;
                if (query.Length != 0 && !genotypeMatch &&
                    (GeneBankView.IsAlleleQuery(query) ||
                        !cropNames[description.Crop].Contains(query, StringComparison.CurrentCultureIgnoreCase) &&
                        !(item?.DisplayName.Contains(query, StringComparison.CurrentCultureIgnoreCase) ?? false) &&
                        !(registeredNames.GetValueOrDefault(entry.Id)?.Contains(query, StringComparison.CurrentCultureIgnoreCase) ?? false)))
                    continue;
                matching.Add(entry);
            }
            var result = GeneBankView.Build(matching, e => descriptions[e.Id], lastDetailed && CanSeeFamily, false,
                favoritesOnly: favoritesOnly, quality: Qualities[quality], generation: lastDetailed && CanSeeFamily);
            groups = result.ToLookup(g => g.Key.Crop);
            crops = groups.Select(g => g.Key).OrderBy(k => cropNames[k], StringComparer.CurrentCultureIgnoreCase).ToArray();
            if (selectedCrop == null || !groups.Contains(selectedCrop))
            {
                selectedCrop = crops.FirstOrDefault();
                recordsOf = null;
                rowOffset = 0;
            }
            SelectCropRows();
            cropOffset = Math.Clamp(cropOffset, 0, Math.Max(0, crops.Length - VisibleRows));
        }

        private void SelectCropRows()
        {
            visible = selectedCrop == null ? Array.Empty<GeneBankGroup>() : groups[selectedCrop]
                .OrderBy(g => g.Key.Resource, StringComparer.Ordinal)
                .ThenBy(g => g.Key.Ploidy).ThenBy(g => g.Key.Genotype, StringComparer.Ordinal)
                .ThenBy(g => g.Key.Family, StringComparer.Ordinal).ThenBy(g => g.Key.Generation).ToArray();
            if (RecordGroup == null) recordsOf = null;
            rowOffset = Math.Clamp(rowOffset, 0, Math.Max(0, StockCount - VisibleRows));
        }

        private static string? ReadBankRaw() =>
            Game1.getFarm().modData.TryGetValue(BankKey, out var raw) ? raw : null;

        public override void gameWindowSizeChanged(Rectangle oldBounds, Rectangle newBounds)
        {
            Layout();
            Refresh();
        }

        public override void update(GameTime time)
        {
            base.update(time);
            if (!Context.IsWorldReady) return;
            if (lastSearch != search.Text)
            {
                lastSearch = search.Text;
                ResetFilters();
            }
            else if (lastBankRaw != ReadBankRaw() || lastLevel != ViewLevel || lastDetailed != settings.GeneBankDetailedClassification ||
                lastGenotype != settings.ShowGenotype || lastPhenotype != settings.ShowPhenotype) Refresh();
            inventoryOffset = Math.Clamp(inventoryOffset, 0, LastInventoryPage);
            SyncInventoryPage();
        }

        private void ResetFilters()
        {
            rowOffset = cropOffset = 0;
            recordsOf = null;
            Refresh();
        }

        private void ScrollInventory(int direction)
        {
            inventoryOffset = Math.Clamp(inventoryOffset + direction, 0, LastInventoryPage);
            SyncInventoryPage();
        }

        public override void receiveScrollWheelAction(int direction)
        {
            int step = -Math.Sign(direction);
            int y = Game1.getMouseY();
            if (y >= InventoryControlsY && y < StatusY) ScrollInventory(step);
            else if (y >= BodyTop && y < InventoryControlsY)
            {
                if (Game1.getMouseX() < Divider)
                    cropOffset = Math.Clamp(cropOffset + step, 0, Math.Max(0, crops.Length - VisibleRows));
                else rowOffset = Math.Clamp(rowOffset + step, 0, Math.Max(0, StockCount - VisibleRows));
            }
        }

        public override bool readyToClose() => !Remote || pendingBankTransfer == Guid.Empty || bankTransferTimedOut;

        protected override void cleanupBeforeExit()
        {
            search.Selected = false;
            base.cleanupBeforeExit();
        }

        public override void receiveKeyPress(Keys key)
        {
            if (pendingMix != null)
            {
                if (key == Keys.Escape) pendingMix = null;
                return;
            }
            if (key == Keys.Escape)
            {
                if (search.Selected) { search.Selected = false; return; }
                if (recordsOf != null) { recordsOf = null; rowOffset = 0; return; }
            }
            if (key == Keys.F && !search.Selected && !Busy)
            {
                int row = RowAt(Game1.getMouseX(), Game1.getMouseY());
                if (row < 0) return;
                if (RecordGroup is { } records) ToggleFavorite(records.Entries[row]);
                else if (visible[row].Entries.Count == 1) ToggleFavorite(visible[row].Entries[0]);
                else { recordsOf = visible[row].Key; rowOffset = 0; }
                return;
            }
            base.receiveKeyPress(key);
        }

        private void ToggleFavorite(GeneBankEntry entry)
        {
            if (Remote) SendBankFlags(entry, !entry.Favorite);
            else
            {
                status = L.T(TrySetBankFavorite(Game1.player, entry.Id, entry.Favorite, !entry.Favorite)
                    ? "bank.favorite-updated" : "bank.operation-failed");
                Refresh();
            }
        }

        public override void receiveLeftClick(int x, int y, bool playSound = true)
        {
            if (pendingMix != null)
            {
                if (MixButton(true).Contains(x, y)) ConfirmWithdrawalMix();
                else if (MixButton(false).Contains(x, y)) pendingMix = null;
                return;
            }
            base.receiveLeftClick(x, y, playSound);
            if (Game1.activeClickableMenu != this || upperRightCloseButton.bounds.Contains(x, y)) return;
            search.Selected = SearchBox.Contains(x, y);
            if (search.Selected) return;
            if (Tab(0).Contains(x, y) || Tab(1).Contains(x, y))
            {
                favoritesOnly = Tab(1).Contains(x, y);
                ResetFilters();
                return;
            }
            if (Category.Contains(x, y))
            {
                resource = (resource + 1) % 5;
                ResetFilters();
                return;
            }
            for (int i = 0; i < Qualities.Length; i++)
                if (QualityTab(i).Contains(x, y))
                {
                    quality = i;
                    ResetFilters();
                    return;
                }
            if (PageBack.Contains(x, y)) { ScrollInventory(-1); return; }
            if (PageNext.Contains(x, y)) { ScrollInventory(1); return; }
            for (int i = 0; i < VisibleRows && cropOffset + i < crops.Length; i++)
                if (CropRow(i).Contains(x, y))
                {
                    selectedCrop = crops[cropOffset + i];
                    recordsOf = null;
                    rowOffset = 0;
                    SelectCropRows();
                    return;
                }
            if (Busy) return;
            if (DepositAll.Contains(x, y))
            {
                Deposit(Enumerable.Range(0, InventoryCount).Where(i => Game1.player.Items[i] is Item item && CanDepositBankItem(item))
                    .Select(i => (i, Game1.player.Items[i].Stack)).ToArray());
                return;
            }
            TransferAt(x, y, single: false);
        }

        public override void receiveRightClick(int x, int y, bool playSound = true)
        {
            if (!Busy && pendingMix == null) TransferAt(x, y, single: !ShiftDown);
        }

        private static bool ShiftDown => Game1.oldKBState.IsKeyDown(Keys.LeftShift) || Game1.oldKBState.IsKeyDown(Keys.RightShift);

        private int RowAt(int x, int y)
        {
            for (int i = 0; i < VisibleRows && rowOffset + i < StockCount; i++)
                if (StockRow(i).Contains(x, y)) return rowOffset + i;
            return -1;
        }

        private void TransferAt(int x, int y, bool single)
        {
            int index = inventory.getInventoryPositionOfClick(x, y);
            if (index >= 0)
            {
                int slot = inventoryOffset * PageCapacity + index;
                if (slot < InventoryCount && Game1.player.Items[slot] is Item item && CanDepositBankItem(item))
                    Deposit(new[] { (slot, single ? 1 : item.Stack) });
                return;
            }
            int row = RowAt(x, y);
            if (row < 0) return;
            IReadOnlyList<GeneBankEntry> entries = RecordGroup is { } records
                ? new[] { records.Entries[row] } : visible[row].Entries;
            var eligible = entries.Where(e => items.ContainsKey(e.Id)).OrderBy(GeneBank.QualityOf).ToArray();
            if (eligible.Length == 0) return;
            var scope = eligible.Select(e => e.Id).ToArray();
            long quantity = single ? 1 : ShiftDown ? long.MaxValue :
                Math.Max(1, items[eligible[0].Id].maximumStackSize());
            if (Remote) SendRemoteBankWithdrawal(scope, quantity, favoritesOnly);
            else
            {
                long moved = WithdrawBank(Game1.player, scope, quantity, favoritesOnly, mix: false);
                status = moved > 0 ? L.T("bank.moved", moved) : L.T("bank.withdraw-blocked");
                Refresh();
                if (moved < quantity && CanCommitBankPlayer(Game1.player) &&
                    TryReadBank(out var bank) && bank != null)
                    OfferWithdrawalMix(bank, scope, quantity - moved, favoritesOnly);
            }
        }

        internal void OfferWithdrawalMix(GeneBank bank, IEnumerable<Guid> scope, long remainder, bool favorite)
        {
            if (remainder <= 0 || Enumerable.Range(0, InventoryCount).Any(i => Game1.player.Items[i] == null))
                return;
            var remaining = RemainingBankScope(bank, scope, favorite);
            if (remaining.Length == 0 || PlanBankWithdrawal(Game1.player, bank, remaining, remainder, true, out _) == 0)
                return;
            search.Selected = false;
            pendingMix = (remaining, remainder, favorite);
        }

        private void ConfirmWithdrawalMix()
        {
            if (pendingMix is not { } request) return;
            pendingMix = null;
            if (Remote) SendRemoteBankWithdrawal(request.Scope, request.Quantity, request.FavoritesOnly, mix: true);
            else
            {
                long moved = WithdrawBank(Game1.player, request.Scope, request.Quantity, request.FavoritesOnly, mix: true);
                status = moved > 0 ? L.T("bank.moved", moved) : L.T("bank.withdraw-blocked");
                Refresh();
            }
        }

        private void Deposit((int Slot, int Quantity)[] requested)
        {
            if (requested.Length == 0) { status = L.T("bank.no-material"); return; }
            if (Remote) SendRemoteBankDeposit(requested, favoritesOnly);
            else
            {
                long moved = DepositBankSlots(Game1.player, requested, favoritesOnly);
                status = moved > 0 ? L.T("bank.moved", moved) : L.T("bank.operation-failed");
                Refresh();
            }
        }

        public override void draw(SpriteBatch b)
        {
            drawTextureBox(b, xPositionOnScreen, yPositionOnScreen, width, height, Color.White);
            DrawText(b, new Rectangle(Left, Top, Right - Left - 44, TitleHeight), L.T("bank.title"));
            DrawControl(b, SearchBox, search.Text.Length == 0 && !search.Selected ? L.T("bank.search") : search.Text + (search.Selected ? "|" : ""), search.Selected);
            DrawControl(b, Tab(0), L.T("bank.view-all"), !favoritesOnly);
            DrawControl(b, Tab(1), L.T("bank.favorite"), favoritesOnly);
            DrawControl(b, Category, L.T("bank.category-" + resource), resource != 0);
            for (int i = 0; i < Qualities.Length; i++) DrawControl(b, QualityTab(i), QualityLabel(Qualities[i]), i == quality);

            if (InventoryControlsY > BodyTop)
            {
                b.Draw(Game1.staminaRect, new Rectangle(Left, BodyTop, BodyWidth, InventoryControlsY - BodyTop - 1), new Color(163, 101, 58));
                b.Draw(Game1.staminaRect, new Rectangle(Left + 1, BodyTop + 1, Divider - Left - 1, InventoryControlsY - BodyTop - 3), new Color(240, 198, 141));
                b.Draw(Game1.staminaRect, new Rectangle(Divider + 1, BodyTop + 1, Right - Divider - 2, InventoryControlsY - BodyTop - 3), new Color(252, 219, 170));
            }
            for (int i = 0; i < VisibleRows && cropOffset + i < crops.Length; i++)
            {
                string crop = crops[cropOffset + i];
                DrawControl(b, CropRow(i), cropNames[crop], crop == selectedCrop, centered: false);
            }
            var records = RecordGroup;
            for (int i = 0; i < VisibleRows && rowOffset + i < StockCount; i++)
            {
                var rect = StockRow(i);
                var group = records ?? visible[rowOffset + i];
                var entry = records == null ? null : records.Entries[rowOffset + i];
                DrawStock(b, rect, group, entry);
            }
            if (StockCount == 0 && VisibleRows > 0)
                DrawText(b, StockRow(0), L.T("bank.empty"));

            DrawControl(b, DepositAll, L.T("bank.deposit-all"), false);
            if (LastInventoryPage > 0)
            {
                DrawControl(b, PageBack, "‹", false);
                DrawText(b, new Rectangle(PageBack.Right, PageBack.Y, PageNext.Left - PageBack.Right, Control),
                    $"{inventoryOffset + 1}/{LastInventoryPage + 1}", centered: true);
                DrawControl(b, PageNext, "›", false);
            }
            SyncInventoryPage();
            inventory.draw(b);
            string currentStatus = Remote && pendingBankTransfer != Guid.Empty
                ? L.T(bankTransferTimedOut ? "bank.remote-timeout" : "bank.remote-wait")
                : Remote && pendingBankFlags != null ? L.T("bank.remote-wait")
                : Remote && (bankTransferResult ?? bankFlagsResult) is bool ok
                    ? L.T(ok ? "bank.remote-ok" : "bank.remote-rejected") : status;
            DrawText(b, new Rectangle(Left, StatusY, BodyWidth, Control),
                currentStatus.Length > 0 ? currentStatus : L.T(records == null ? "bank.transfer-help" : "bank.record-help"));
            base.draw(b);
            if (pendingMix == null) DrawHover(b);
            else
            {
                b.Draw(Game1.staminaRect, new Rectangle(xPositionOnScreen, yPositionOnScreen, width, height), Color.Black * .45f);
                var panel = MixPanel;
                drawTextureBox(b, panel.X, panel.Y, panel.Width, panel.Height, Color.White);
                string[] warnings = { "bank.mix-full", "bank.mix-loss", "bank.mix-irreversible" };
                for (int i = 0; i < warnings.Length; i++)
                    DrawText(b, new Rectangle(panel.X + 6, panel.Y + (i + 1) * Control,
                        Math.Max(1, panel.Width - 12), Control), L.T(warnings[i]), centered: true);
                DrawControl(b, MixButton(true), L.T("bank.confirm-mix"), false);
                DrawControl(b, MixButton(false), L.T("bank.cancel-mix"), false);
            }
            drawMouse(b);
        }

        private void DrawStock(SpriteBatch b, Rectangle rect, GeneBankGroup group, GeneBankEntry? entry)
        {
            var first = entry ?? group.Entries[0];
            bool hovered = rect.Contains(Game1.getMouseX(), Game1.getMouseY());
            b.Draw(Game1.staminaRect, rect, hovered ? new Color(255, 235, 180) : new Color(250, 211, 156));
            int iconWidth = Compact ? 25 : 35;
            if (items.TryGetValue(first.Id, out var item))
                item.drawInMenu(b, new Vector2(rect.X - 15, rect.Center.Y - 32), Compact ? 0.42f : 0.55f);
            string count = "× " + (entry?.Quantity is long quantity ? (decimal)quantity : group.Quantity);
            int countWidth = Math.Min(rect.Width / 2, (int)Game1.smallFont.MeasureString(count).X + 10);
            string label = entry == null ? GroupLabel(group) :
                QualityLabel(GeneBank.QualityOf(entry)) + " · " + L.T("bank.record", rowOffset + (rect.Y - BodyTop) / RowHeight + 1);
            if (entry?.Favorite == true || entry == null && group.Entries.Any(e => e.Favorite)) label = "★ " + label;
            DrawText(b, new Rectangle(rect.X + iconWidth, rect.Y, Math.Max(1, rect.Width - iconWidth - countWidth), rect.Height), label);
            DrawText(b, new Rectangle(rect.Right - countWidth, rect.Y, countWidth, rect.Height), count, centered: true);
        }

        private string GroupLabel(GeneBankGroup group)
        {
            var first = group.Entries[0];
            if (!items.TryGetValue(first.Id, out var item)) return L.T("bank.unavailable");
            int category = CategoryOf(item);
            string summary = summaries.GetValueOrDefault(first.Id) ?? "";
            string text = L.T("bank.category-" + category) + " · " +
                (summary.Length > 0 ? summary : L.T("ui.info-unknown"));
            if (group.Key.Ploidy >= 0) text += " · " + L.T("ui.info-ploidy", group.Key.Ploidy);
            if (group.Key.Abnormal) text += " · " + L.T("ui.abnormal");
            if (group.Key.Family.Length > 0)
            {
                string family = group.Key.Family;
                string familyName = family is FamilyStack.Mixed or FamilyStack.Unknown
                    ? L.T(family == FamilyStack.Mixed ? "ui.mixed-origins-generation-unknown" : "ui.unknown-origin-generation-unknown")
                    : L.T("ui.info-family", family[..Math.Min(6, family.Length)]);
                text += " · " + (registeredNames.GetValueOrDefault(first.Id) ?? familyName);
                if (group.Key.Generation is int generation) text += $" · F{generation}";
            }
            return text;
        }

        private static string QualityLabel(int? value) => L.T(value switch
        {
            null => "bank.quality-all", 0 => "bank.quality-regular", 1 => "bank.quality-silver",
            2 => "bank.quality-gold", 4 => "bank.quality-iridium", _ => "bank.quality-other"
        });

        private void DrawHover(SpriteBatch b)
        {
            int x = Game1.getMouseX(), y = Game1.getMouseY();
            string? text = null;
            int row = RowAt(x, y);
            if (row >= 0)
            {
                var records = RecordGroup;
                var group = records ?? visible[row];
                var entry = records?.Entries[row];
                var counts = entry != null
                    ? QualityLabel(GeneBank.QualityOf(entry)) + " × " + entry.Quantity
                    : string.Join(" · ", group.QualityCounts.OrderBy(p => p.Key).Select(p => QualityLabel(p.Key) + " × " + p.Value));
                string details = "";
                var first = group.Entries[0];
                var focus = entry ?? (group.Entries.Count == 1 || chromosomeDetails.Contains(first.Id) ? first : null);
                if (focus != null && items.TryGetValue(focus.Id, out var item)) details = EntryDetails(item);
                text = string.Join("\n", new[] { GroupLabel(group), counts, details,
                    L.T(entry == null && group.Entries.Count > 1 ? "bank.records-help" : "bank.favorite-help") }
                    .Where(line => !string.IsNullOrWhiteSpace(line)));
            }
            else
            {
                int index = inventory.getInventoryPositionOfClick(x, y);
                if (index >= 0 && index < inventoryPage.Length && inventoryPage[index] is Item item)
                {
                    string details = EntryDetails(item);
                    text = string.IsNullOrWhiteSpace(details) ? item.DisplayName : item.DisplayName + "\n" + details;
                }
                for (int i = 0; i < VisibleRows && cropOffset + i < crops.Length; i++)
                    if (CropRow(i).Contains(x, y)) text = cropNames[crops[cropOffset + i]];
            }
            if (!string.IsNullOrEmpty(text))
                drawHoverText(b, Game1.parseText(text, Game1.smallFont, Math.Clamp(width - 80, 140, 520)), Game1.smallFont);
        }

        private string EntryDetails(Item item)
        {
            if (item.ItemId == GameteId)
                return ViewLevel >= settings.Required("Extract") ? DescribeGamete(item) : "";
            if (!item.modData.TryGetValue(GenomeKey, out var raw) || !binding.TryDecode(raw, out var genome))
                return "";
            string info = display.Describe(genome, Crop.TryGetData(genome.SourceId, out var crop) && crop.RegrowDays > 0, ViewLevel);
            if (CanSeeFamily && Line(item) is string id)
            {
                Game1.getFarm().modData.TryGetValue(NodePrefix + id, out var record);
                info += "\n" + (settings.Visible(GeneticInfo.MutationDetails, ViewLevel)
                    ? FamilyNode.Describe(id, record) : L.T("ui.info-family", id[..Math.Min(6, id.Length)]));
            }
            return info;
        }

        private static void DrawControl(SpriteBatch b, Rectangle rect, string text, bool selected, bool centered = true)
        {
            b.Draw(Game1.staminaRect, rect, selected ? new Color(128, 65, 28) : new Color(181, 116, 61));
            b.Draw(Game1.staminaRect, new Rectangle(rect.X + 1, rect.Y + 1, Math.Max(1, rect.Width - 2),
                Math.Max(1, rect.Height - 2)), selected ? new Color(255, 225, 152) : new Color(247, 202, 137));
            DrawText(b, rect, text, centered);
        }

        private static void DrawText(SpriteBatch b, Rectangle rect, string text, bool centered = false)
        {
            const int inset = 5;
            float scale = Math.Min(1f, (rect.Height - 2f) / Game1.smallFont.LineSpacing);
            float limit = Math.Max(0, rect.Width - inset * 2);
            if (limit <= 0 || scale <= 0) return;
            if (Game1.smallFont.MeasureString(text).X * scale > limit)
            {
                int lo = 0, hi = text.Length;
                while (lo < hi)
                {
                    int mid = (lo + hi + 1) / 2;
                    if (Game1.smallFont.MeasureString(text[..mid] + "…").X * scale <= limit) lo = mid;
                    else hi = mid - 1;
                }
                text = text[..lo] + "…";
            }
            Vector2 size = Game1.smallFont.MeasureString(text) * scale;
            b.DrawString(Game1.smallFont, text, new Vector2(centered ? rect.Center.X - size.X / 2 : rect.X + inset,
                rect.Center.Y - size.Y / 2), Game1.textColor, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }
    }
}
