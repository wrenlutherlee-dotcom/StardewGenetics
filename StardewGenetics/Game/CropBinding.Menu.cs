using StardewGenetics.Core;
using StardewGenetics.Persistence;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StardewValley;
using StardewValley.Menus;
using SObject = StardewValley.Object;

namespace StardewGenetics.Game;

internal static partial class CropBinding
{
    private enum Page { Extract, Combine, Rename, Guide, Register, Album, Orders, Separate, Engineer, Nursery, Self, Cross, Research, Basic, Advanced, Study, Discoveries, Family }

    // 选择时材料留在玩家背包，提交前检查格子、数量和遗传数据。
    private sealed record Choice(int Slot, Item Item, int Count, string? Data, string? Label, bool Harvested, string? Family)
    {
        internal static Choice Capture(int slot, Item item)
        {
            item.modData.TryGetValue(item.ItemId == GameteId ? GameteKey : GenomeKey, out string data);
            item.modData.TryGetValue(LabelKey, out string label);
            return new Choice(slot, item, item.Stack, data, label, item.modData.ContainsKey(HarvestKey), Line(item));
        }

        internal bool Current()
        {
            var items = Game1.player.Items;
            if (Slot >= items.Count || !ReferenceEquals(items[Slot], Item) || Item.Stack != Count)
                return false;
            Item.modData.TryGetValue(Item.ItemId == GameteId ? GameteKey : GenomeKey, out string data);
            Item.modData.TryGetValue(LabelKey, out string label);
            return Family == Line(Item) && Data == data && Label == label && Harvested == Item.modData.ContainsKey(HarvestKey);
        }
    }

    private sealed partial class BenchMenu : IClickableMenu
    {
        private static readonly string[] Tabs = { "独立提取", "配子组合", "改名", "育种图鉴", "登记", "收藏", "委托", "完整分离", "基因工程", "育苗", "自交", "杂交", "成长", "育种实验", "工程实验", "科研委托", "特殊发现", "家系" };
        private static readonly Color Ink = new(78, 45, 31);
        private static readonly Color Green = new(44, 95, 71);
        private static readonly Color Cream = new(255, 238, 194);
        private static readonly Color Gold = new(247, 193, 107);
        private readonly SObject? station;
        private readonly TextBox input = new(null, null, Game1.smallFont, Game1.textColor) { textLimit = 16 };
        private readonly List<Choice> chosen = new();
        private Page page;
        private int chapter;
        private readonly Dictionary<int, (Choice Snapshot, Choice? First, bool Enabled)> eligibility = new();
        private readonly int[] loci;
        private int Columns => Math.Min(loci.Length > 10 ? 6 : loci.Length > 8 ? 5 : 4, Math.Max(1, loci.Length));
        private int GuideOffset => loci.Length > 4 ? 39 : 0;
        private Rectangle LocusTab(int i) => new(X + 36 + i % Columns * (W - 72) / Columns,
            Y + 118 + i / Columns * 40, (W - 72) / Columns - 5, 37);
        private Rectangle NameField => new(input.X, input.Y, input.Width, input.Height);
        private int firstRow;
        private string message = "";
        private int X => xPositionOnScreen;
        private int Y => yPositionOnScreen;
        private int W => width;
        private int H => height;
        private int Cell => Math.Min(82, Math.Min((W - 64) / 12, (H - 316) / 3));
        private int BagY => Y + H - 3 * Cell - 42;
        private int MaxRow => Math.Max(0, (Game1.player.Items.Count + 11) / 12 - 3);
        private int TabCount => pages.Length;
        private Rectangle Tab(int i) => new(X + 26 + i * (W - 52) / TabCount, Y + 64, (W - 52) / TabCount - 5, 43);
        private Rectangle Close => new(X + W - 65, Y + 15, 42, 38);
        private bool Pair => page is Page.Cross or Page.Combine;
        private bool HasBatch => page is Page.Nursery or Page.Self or Page.Cross or Page.Extract or Page.Combine or Page.Separate or Page.Register;
        private int batchLimit = int.MaxValue;
        private int MaxBatch => !Ready ? 0 : page == Page.Self ? chosen[0].Count / settings.SelfUnits : BreedingSlots.BatchCount(chosen[0].Count,
            chosen.ElementAtOrDefault(1)?.Count, chosen.Count == 2 && chosen[0].Slot == chosen[1].Slot);
        private int BatchSize => Math.Min(batchLimit, MaxBatch);
        private Rectangle Submit => new(X + W - 210, Y + (page == Page.Engineer ? 148 : 138), 175, HasBatch ? 31 : 52);
        private Rectangle Batch => new(X + W - 210, Y + 172, 175, 32);
        private Rectangle Clear => new(X + W - 210, Y + (HasBatch ? 207 : 201), 175, HasBatch ? 32 : 38);
        private Rectangle Pick(int n) => new(X + 32 + n * (W - 266) / 2, Y + 137, (W - 266) / 2 - 8, 98);
        private Rectangle Bag(int n) => new(X + (W - Cell * 12) / 2 + n % 12 * Cell, BagY + n / 12 * Cell, Cell - 3, Cell - 3);
        private Rectangle Prev => new(X + 36, Y + H - 78, 142, 44);
        private Rectangle Next => new(X + W - 178, Y + H - 78, 142, 44);

        internal BenchMenu(SObject? station) : base(0, 0, 800, 576)
        {
            this.station = station;
            guidePages = station == null ? DiscoveredGuide() : Array.Empty<GeneticDisplay.Chapter>();
            loci = guidePages.Select((p, index) => (p.Title, index)).DistinctBy(p => p.Title).Select(p => p.index).ToArray();
            var loaded = LoadResearch(Game1.player);
            validResearch = loaded != null;
            progress = loaded ?? new();
            pages = station == null ? new[] { Page.Research, Page.Basic, Page.Advanced, Page.Study, Page.Discoveries, Page.Guide, Page.Album, Page.Family }
                : station.ItemId == LabId ? new[] { Page.Extract, Page.Combine, Page.Separate, Page.Rename, Page.Engineer, Page.Advanced, Page.Family }
                : new[] { Page.Nursery, Page.Self, Page.Cross, Page.Rename, Page.Register, Page.Album, Page.Orders, Page.Basic, Page.Family };
            action = EngineeringAction.Copy;
            Layout();
            Change(pages[0]);
        }

        private void Layout()
        {
            width = Math.Clamp(Game1.uiViewport.Width - 32, 620, 1120);
            height = Math.Clamp(Game1.uiViewport.Height - 30, 448, 720);
            xPositionOnScreen = (Game1.uiViewport.Width - W) / 2;
            yPositionOnScreen = (Game1.uiViewport.Height - H) / 2;
            input.X = Pick(1).X;
            input.Y = Pick(1).Y + 24;
            input.Width = Pick(1).Width;
            input.Height = 48;
        }

        public override void gameWindowSizeChanged(Rectangle oldBounds, Rectangle newBounds)
        {
            Layout();
            if (page == Page.Family) TurnFamily(0);
        }

        private bool Available() => station == null || Game1.currentLocation.objects.TryGetValue(station.TileLocation, out var live)
            && ReferenceEquals(station, live);

        public override void update(GameTime time)
        {
            base.update(time);
            if (!Available())
                exitThisMenu();
            else if (page == Page.Orders && orderDate != Today) Change(page);
            else if (chosen.Any(c => !c.Current()))
            {
                Change(page);
                message = L.T("ui.materials-changed-select-again");
            }
        }

        private int Unlock(Page target) => target switch
        {
            Page.Separate => settings.Required("Split"),
            Page.Guide => settings.Required("Genotype"),
            Page.Discoveries => settings.Required("Ploidy"),
            Page.Nursery or Page.Self or Page.Cross or Page.Family or Page.Extract or Page.Combine => settings.Required(target.ToString()),
            _ => 0
        };
        private bool Locked(Page target) => progress.Level < Unlock(target) ||
            target == Page.Separate && !CanSplit || target == Page.Guide && !settings.ShowGenotype;

        private void Change(Page target)
        {
            page = target;
            batchLimit = int.MaxValue;
            if (page is Page.Album or Page.Orders) OpenJournal();
            eligibility.Clear();
            chosen.Clear();
            selectedCopies.Clear();
            copies.Clear();
            copyStart = 0;
            input.Selected = false;
            input.Text = "";
            message = progress.Level < Unlock(page) ? L.T("ui.requires-research-level", Unlock(page)) : page switch
            {
                Page.Nursery when uprootKey == StardewModdingAPI.SButton.None => L.T("ui.uproot-disabled"),
                Page.Nursery => L.T("ui.nursery-instructions", Math.Max(1, settings.UprootDays), uprootKey),
                Page.Self => L.T("ui.uses-seedlings-from-one-stack-per", settings.SelfUnits),
                Page.Cross => L.T("ui.uses-one-seedling-from-each-of"),
                Page.Register => L.T("ui.identify-genes-and-earn-xp-without"),
                Page.Orders => OrderHint(),
                Page.Engineer when !CanEdit(action) && progress.Level < settings.Required(action.ToString()) => L.T("ui.requires-research-level-and-a-profession", settings.Required(action.ToString())),
                Page.Engineer when !CanEdit(action) => progress.Path == "" ? L.T("ui.complete-the-breeding-tutorial-and-choose") : L.T("ui.training-used-repeating-requires-engineer-or"),
                Page.Engineer when FreeCarrier => action == EngineeringAction.Copy ? L.T("ui.choose-a-source-for-a-carrier") : L.T("ui.choose-a-gamete-and-mutable-copy"),
                Page.Engineer => L.T(GeneMode ? "ui.advanced-edit" : "ui.basic-edit") + " · " + Instructions[(int)action] + (!settings.EnableGeneEngineering && !progress.Permanent(action) ? L.T("ui.one-practice-use") : ""),
                Page.Separate when !CanSplit => L.T("ui.parent-separation-requires-breeder-and-level", settings.Required("Split")),
                Page.Extract when progress.Specialty == "双份取样" => L.T("ui.use-one-crop-for-two-independent"),
                Page.Extract => L.T("ui.extract-one-gamete-from-mature-produce"),
                Page.Combine => L.T("ui.choose-two-gametes-you-can-use"),
                Page.Rename when station?.ItemId == StationId => L.T("ui.rename-a-seed-stack-leave-blank"),
                Page.Rename => L.T("ui.rename-a-gamete-or-seed-stack"),
                Page.Separate => L.T("ui.use-one-crop-for-two-complementary"),
                _ => ""
            };
        }

        private bool Eligible(int slot, Item item)
        {
            if (item.Stack < 1 || Locked(page) || page == Page.Engineer && !CanEdit(action)) return false;
            if (page == Page.Engineer) return CanSelectMaterial(slot, item);
            if (page == Page.Orders && Order == null) return false;
            if (page == Page.Register) return ReadVariety(item, out _);
            if (page == Page.Rename) return (item.ItemId != GameteId || station?.ItemId == LabId && progress.Level >= settings.Required("Extract")) && CanRename(item);
            if (page == Page.Nursery) return ReadHarvest(item, out var stock) && !genetics.IsAsexual(stock.SourceId);
            if (page == Page.Self) return item.Stack >= settings.SelfUnits && ReadSeedling(item, out var self) && !genetics.IsAsexual(self.SourceId);
            if (page == Page.Cross && chosen.Count == 0) return ReadSeedling(item, out var donorPlant) && !genetics.IsAsexual(donorPlant.SourceId);
            if (page == Page.Cross && chosen.Count > 0)
                return slot != chosen[0].Slot && ReadSeedling(chosen[0].Item, out var p) && ReadSeedling(item, out var q) && genetics.CanBreed(p, q);
            if (page != Page.Combine) return ReadHarvest(item, out var parent) && (page == Page.Orders || !genetics.IsAsexual(parent.SourceId));
            if (!ReadGamete(item, out var candidate) || genetics.IsAsexual(candidate.SourceId)) return false;
            if (chosen.Count == 0) return !candidate.IsEmpty || candidate.IsSourceUnrestricted;
            var first = chosen[0];
            return (first.Slot != slot || item.Stack >= 2)
                && ReadGamete(first.Item, out var a) && progress.CanPair(a, candidate, settings) && genetics.CanCombineGametes(a, candidate);
        }

        // 绘制时复用解码结果，点击与提交仍按当前背包重新校验。
        private bool Enabled(int slot, Item item)
        {
            var first = chosen.FirstOrDefault();
            if (!eligibility.TryGetValue(slot, out var cached) || cached.First != first || !cached.Snapshot.Current())
                eligibility[slot] = cached = (Choice.Capture(slot, item), first, Eligible(slot, item));
            return cached.Enabled;
        }

        private void SelectItem(int slot, Item item)
        {
            if (!Eligible(slot, item)) return;
            if (page == Page.Engineer)
            {
                if (chosen.Count == 0) LoadCopies(item);
                eligibility.Clear();
            }
            else if (page == Page.Orders)
            {
                chosen.Clear();
                if (album == null) { message = L.T("ui.cannot-read-journal-data-preserved"); return; }
                if (Order is not { } order) return;
                if (album.Completed.Contains(order.CompletionKey(orderDate))) { message = L.T("ui.already-completed-choose-another-order"); return; }
                if (!ReadHarvest(item, out var harvest) || !order.Accepts(genetics, harvest))
                {
                    message = L.T("ui.choose-another-crop-with-the-required");
                    return;
                }
                message = L.T("ui.eligible-deliver-one-for-g", order.Gold);
            }
            else if (page == Page.Rename)
            {
                chosen.Clear();
                item.modData.TryGetValue(LabelKey, out string old);
                input.Text = old ?? "";
                input.Selected = true;
                message = L.T("ui.up-to-16-characters-leave-blank");
            }
            else if (page == Page.Cross)
            {
                if (chosen.Count == 2) chosen.RemoveAt(1);
                message = chosen.Count == 0 ? L.T("ui.select-a-matching-parent-from-a") : L.T("ui.parents-ready-for-a-random-cross");
            }
            else if (page == Page.Combine)
            {
                if (chosen.Count == 2)
                    chosen.RemoveAt(1);
                if (chosen.Count == 1)
                {
                    ReadGamete(chosen[0].Item, out var a);
                    ReadGamete(item, out var candidate);
                    genetics.TryGetCombinedPloidy(a, candidate, out int ploidy);
                    string risk = ploidy == 1 ? L.T("ui.haploid-seeds-are-nonviable") :
                        L.T("ui.random-failure-plus-ploidy-and-locus", genetics.CombinationRisk(a, candidate));
                    foreach (var preview in genetics.PreviewChromosomes(a,candidate))
                        if (preview.Missing > 0 || preview.Extra > 0)
                            risk += " · " + preview.Source + " " + L.T("ui.chromosome-failure", preview.Missing, preview.Extra);
                    message = L.T("ui.offspring-x", ploidy, risk);
                    if (progress.Level < settings.Required("Ploidy")) message = L.T("ui.pairing-possible-unlock-ploidy-testing-to");
                    else if (progress.Path == "育种" && settings.ShowGenotype && progress.Level >= settings.Required("Genotype"))
                    {
                        var genes = a.Genes.Concat(candidate.Genes).GroupBy(p => p.Key)
                            .Select(g => string.Join("/", g.SelectMany(p => p.Value).Select(v => v.Id).OrderBy(v => v)));
                        message = L.T("ui.expected-x", ploidy, string.Join(" ", genes), risk);
                    }
                }
                else
                    message = L.T("ui.choose-a-second-gamete");
            }
            else
                Change(page);
            batchLimit = int.MaxValue;
            chosen.Add(Choice.Capture(slot, item));
            if (Ready && page is Page.Self or Page.Cross && settings.ShowGenotype &&
                progress.Level >= settings.Required("Genotype") && progress.Level >= settings.Required("Statistics") &&
                ReadSeedling(chosen[0].Item, out var p) && ReadSeedling(item, out var q) &&
                GeneticDisplay.Forecast(p, q) is string forecast) message = forecast;
        }

        private bool Ready => page == Page.Engineer ? CanEdit(action) && EngineeringReady : chosen.Count == (Pair ? 2 : 1);

        private void RefreshMaterials()
        {
            var previous = chosen.ToArray();
            chosen.Clear();
            eligibility.Clear();
            var items = Game1.player.Items;
            foreach (var c in previous)
            {
                int reserved = chosen.Count(p => p.Slot == c.Slot);
                if (c.Slot >= items.Count || !BreedingSlots.CanReuse(c.Item, items[c.Slot], c.Item.Stack,
                        reserved, page == Page.Self ? settings.SelfUnits : 1) || !Eligible(c.Slot, c.Item))
                {
                    // 工程供体和承载物不能在源配子耗尽时变成新的编辑目标。
                    if (page == Page.Engineer) break;
                    continue;
                }
                chosen.Add(Choice.Capture(c.Slot, c.Item));
            }
            if (chosen.Count == 0) Change(page);
        }

        private void Commit(bool batch = false)
        {
            if (!validResearch) { message = L.T("ui.damaged-research-record-action-blocked"); return; }
            if (batch && page == Page.Register && Available())
            {
                string summary = RegisterItems(Game1.player.Items.OfType<Item>(), true);
                Change(page);
                message = summary;
                return;
            }
            if (Locked(page) || !Ready || !Available() || chosen.Any(c => !c.Current()))
            {
                Change(page);
                message = L.T("ui.materials-changed-or-insufficient-select-again");
                return;
            }
            var a = chosen[0];
            var b = chosen.ElementAtOrDefault(1);
            string result = page == Page.Engineer ? Engineer()
                : page is Page.Register or Page.Orders ? SaveJournal(a)
                : page == Page.Rename ? Rename(a.Item, input.Text)
                : Breed(station?.ItemId, a.Slot, a.Item, b?.Slot, b?.Item, page, batch ? BatchSize : 1,
                    progress, Record, Discover);
            if (page == Page.Rename && input.Text.Trim().Length > 0 && BreedingSlots.TryLabel(input.Text, out _) && CanRename(a.Item))
                Record("Rename");
            if (page == Page.Engineer || HasBatch && page != Page.Register)
                RefreshMaterials();
            else if (page != Page.Rename || BreedingSlots.TryLabel(input.Text, out _))
                Change(page);
            message = result;
            log.Log(result, StardewModdingAPI.LogLevel.Info);
        }

        public override void receiveLeftClick(int x, int y, bool playSound = true)
        {
            if (Close.Contains(x, y)) { exitThisMenu(); return; }
            for (int i = 0; i < TabCount; i++)
                if (Tab(i).Contains(x, y))
                {
                    if (Locked(pages[i]) && pages[i] is Page.Guide or Page.Family or Page.Discoveries)
                        Game1.addHUDMessage(new HUDMessage(pages[i] == Page.Guide && !settings.ShowGenotype ?
                            L.T("ui.genotypes-hidden-in-settings") : L.T("ui.requires-research-level", Unlock(pages[i]))));
                    else if (pages[i] == Page.Family) OpenFamily();
                    else Change(pages[i]);
                    return;
                }
            if (page == Page.Family) { FamilyClick(x, y); return; }
            if (page >= Page.Research) { ResearchClick(x, y); return; }
            if (page == Page.Guide)
            {
                for (int i = 0; i < loci.Length; i++)
                    if (LocusTab(i).Contains(x, y)) { chapter = loci[i]; return; }
                if (Prev.Contains(x, y)) Turn(-1);
                if (Next.Contains(x, y)) Turn(1);
                return;
            }
            if (page == Page.Album)
            {
                if (!Locked(Page.Family) && AlbumLink.Contains(x, y) && album?.Entries.ElementAtOrDefault(albumIndex)?.Family is string id)
                    OpenFamily(id);
                if (Prev.Contains(x, y)) TurnAlbum(-1);
                if (Next.Contains(x, y)) TurnAlbum(1);
                return;
            }
            if (page == Page.Orders && Pick(1).Contains(x, y))
            {
                if (orders.Length == 0) return;
                orderIndex = (orderIndex + 1) % orders.Length;
                Change(page);
                return;
            }
            if (page == Page.Engineer && HandleEngineeringClick(x, y)) return;
            if (HasBatch && Batch.Contains(x, y))
            {
                if (Ready || page == Page.Register) Commit(true);
                return;
            }
            if (Clear.Contains(x, y)) { Change(page); return; }
            if (Submit.Contains(x, y)) { if (Ready) Commit(); return; }
            for (int i = 0; page != Page.Engineer && i < chosen.Count; i++)
            {
                if (!Pick(i).Contains(x, y)) continue;
                if (!Pair) Change(page);
                else { chosen.RemoveAt(i); message = page == Page.Cross ? L.T("ui.select-another-parent-slot") : L.T("ui.select-a-gamete"); }
                return;
            }
            var items = Game1.player.Items;
            for (int n = 0; n < 36; n++)
            {
                int slot = n + firstRow * 12;
                if (Bag(n).Contains(x, y) && slot < items.Count && items[slot] is Item item)
                {
                    SelectItem(slot, item);
                    return;
                }
            }
            if (page == Page.Rename)
                input.Selected = chosen.Count > 0 && NameField.Contains(x, y);
        }

        private void Turn(int step) => chapter = Math.Clamp(chapter + step, 0, Math.Max(0, guidePages.Length - 1));
        public override void receiveScrollWheelAction(int direction)
        {
            if (HasBatch && page != Page.Register && Ready && Batch.Contains(Game1.getMouseX(), Game1.getMouseY()))
            {
                int step = Game1.oldKBState.IsKeyDown(Keys.LeftShift) || Game1.oldKBState.IsKeyDown(Keys.RightShift) ? 10 : 1;
                batchLimit = Math.Max(1, BatchSize + Math.Sign(direction) * step);
                if (batchLimit >= MaxBatch) batchLimit = int.MaxValue;
                return;
            }
            if (page == Page.Guide) Turn(-Math.Sign(direction));
            else if (page == Page.Album) TurnAlbum(-Math.Sign(direction));
            else if (page == Page.Family) TurnFamily(-Math.Sign(direction));
            else firstRow = Math.Clamp(firstRow - Math.Sign(direction), 0, MaxRow);
        }

        public override void receiveKeyPress(Keys key)
        {
            if (page == Page.Family)
            {
                if (key == Keys.Escape) FamilyBack();
                else if (key is Keys.Left or Keys.Right) TurnFamily(key == Keys.Left ? -1 : 1);
                return;
            }
            if (key == Keys.Escape) { exitThisMenu(); return; }
            if (input.Selected)
            {
                if (key == Keys.Enter) Commit();
                return;
            }
            if (page == Page.Guide && key is Keys.Left or Keys.Right) Turn(key == Keys.Left ? -1 : 1);
            else if (page == Page.Album && key is Keys.Left or Keys.Right) TurnAlbum(key == Keys.Left ? -1 : 1);
            else base.receiveKeyPress(key);
        }

        public override void receiveRightClick(int x, int y, bool playSound = true)
        {
            if (page == Page.Family) { FamilyBack(); return; }
            if (page < Page.Research && page is not (Page.Guide or Page.Album))
            {
                for (int i = 0; i < 36; i++)
                {
                    if (!Bag(i).Contains(x, y)) continue;
                    int slot = firstRow * 12 + i;
                    var items = Game1.player.Items;
                    if (slot >= items.Count || items[slot] is not Item item) return;
                    if (Locked(Page.Family)) { message = L.T("ui.protection-requires-research-level", Unlock(Page.Family)); return; }
                    if (Protected(item))
                    {
                        item.modData.Remove(ProtectionKey);
                        message = L.T("ui.unprotected-merging-lines-permanently-mixes-origins");
                        return;
                    }
                    if (item.ItemId == GameteId ? !ReadGamete(item, out _)
                        : !item.modData.TryGetValue(GenomeKey, out var data) || !binding.TryDecode(data, out _))
                        return;
                    string id = FamilyOf(item);
                    if (id is FamilyStack.Mixed or FamilyStack.Unknown)
                    {
                        message = L.T("ui.unknown-lineage-cannot-protect");
                        return;
                    }
                    item.modData[ProtectionKey] = "1";
                    Change(page);
                    message = L.T("ui.stack-protected-only-merges-with-the");
                    return;
                }
            }
            if (chosen.Count > 0) Change(page);
            else exitThisMenu();
        }

        protected override void cleanupBeforeExit()
        {
            input.Selected = false;
            base.cleanupBeforeExit();
        }

        private static void Text(SpriteBatch b, string text, Rectangle area, Color color, float limit = 1f)
        {
            var font = Game1.smallFont;
            var size = font.MeasureString(text);
            if (size.X == 0) return;
            float scale = Math.Min(limit, Math.Min((area.Width - 8) / size.X, (area.Height - 4) / size.Y));
            b.DrawString(font, text, area.Center.ToVector2(), color, 0f, size / 2, scale, SpriteEffects.None, 1f);
        }

        private static void Box(SpriteBatch b, Rectangle rect, string label, bool active = false, bool enabled = true)
        {
            bool hover = enabled && rect.Contains(Game1.getMouseX(), Game1.getMouseY());
            b.Draw(Game1.staminaRect, rect, Ink);
            rect.Inflate(-3, -3);
            b.Draw(Game1.staminaRect, rect, !enabled ? Color.Tan : active ? Green : hover ? Gold : Cream);
            Text(b, label, rect, active && enabled ? Color.White : Ink);
        }

        private void DrawGuide(SpriteBatch b)
        {
            if (guidePages.Length == 0)
            {
                Text(b, L.T("ui.register-diploid-seeds-or-produce-at"), new Rectangle(X, Y + 150, W, 64), Ink);
                return;
            }
            var entry = guidePages[chapter];
            if (entry.Rows.Length == 0)
            {
                Text(b, entry.Title, new Rectangle(X, Y + 150, W, 64), Ink);
                return;
            }
            for (int i = 0; i < loci.Length; i++)
            {
                var title = guidePages[loci[i]].Title;
                Box(b, LocusTab(i), title, title == entry.Title);
            }
            Text(b, entry.Legend, new Rectangle(X + 40, Y + 158 + GuideOffset, W - 80, 39), Green, 1.15f);
            int row = (H - 293 - GuideOffset) / 4;
            for (int i = 0; i <= entry.Rows.Length; i++)
            {
                var (copies, effect) = i == 0 ? (L.T("ui.diploid-genotype"), L.T("ui.traits")) : entry.Rows[i - 1];
                var r = new Rectangle(X + 38, Y + 201 + GuideOffset + i * row, W - 76, row - 3);
                b.Draw(Game1.staminaRect, r, i == 0 ? Green : i % 2 == 1 ? Cream : new Color(255, 247, 218));
                var badge = new Rectangle(r.X, r.Y, r.Width / 3, r.Height);
                if (i > 0)
                    b.Draw(Game1.staminaRect, badge, Gold);
                Text(b, copies, badge, i == 0 ? Color.White : Ink, 1.25f);
                Text(b, effect, new Rectangle(badge.Right, r.Y, r.Width - badge.Width, r.Height), i == 0 ? Color.White : Green, 1.1f);
            }
            Box(b, Prev, L.T("ui.previous"), enabled: chapter > 0);
            Box(b, Next, L.T("ui.next"), enabled: chapter + 1 < guidePages.Length);
            Text(b, $"{chapter + 1} / {guidePages.Length}", new Rectangle(X + 182, Prev.Y, W - 364, Prev.Height), Ink);
        }

        public override void draw(SpriteBatch b)
        {
            b.Draw(Game1.staminaRect, Game1.graphics.GraphicsDevice.Viewport.Bounds, Color.Black * 0.45f);
            drawTextureBox(b, X, Y, W, H, Color.White);
            Text(b, L.T("ui.research-lv", Title, progress.Level), new Rectangle(X + 80, Y + 13, W - 160, 42), Ink, 1.2f);
            Box(b, Close, "×");
            for (int i = 0; i < TabCount; i++)
                Box(b, Tab(i), L.Label(Tabs[(int)pages[i]]),
                    page == pages[i], !Locked(pages[i]));
            if (page == Page.Guide) DrawGuide(b);
            else if (page == Page.Album) DrawAlbum(b);
            else if (page == Page.Family) DrawFamily(b);
            else if (page >= Page.Research) DrawResearch(b);
            else DrawOperation(b);
            drawMouse(b);
        }

        private void DrawOperation(SpriteBatch b)
        {
            if (page == Page.Engineer) DrawEngineering(b);
            for (int i = 0; page != Page.Engineer && i < 2; i++)
            {
                if (i == 1 && page == Page.Rename)
                {
                    var field = NameField;
                    b.Draw(Game1.staminaRect, field, input.Selected ? Green : Ink);
                    field.Inflate(-2, -2);
                    b.Draw(Game1.staminaRect, field, chosen.Count > 0 ? Color.FloralWhite : Cream);
                    string caret = input.Selected && Game1.currentGameTime.TotalGameTime.Milliseconds < 500 ? "|" : "";
                    Text(b, chosen.Count == 0 ? L.T("ui.select-materials-first") : input.Text + caret, field, Ink);
                    break;
                }
                if (i == 1 && page == Page.Orders)
                {
                    if (Order is not { } order) { Box(b, Pick(i), L.T("ui.no-seasonal-orders"), enabled: false); break; }
                    string state = album?.Completed.Contains(order.CompletionKey(orderDate)) == true ? L.T("ui.done") : L.T("ui.g", order.Gold);
                    Box(b, Pick(i), L.T("ui.n-switch", order.Goal(), state, orderIndex + 1, orders.Length));
                    break;
                }
                string prompt = page == Page.Nursery ? L.T("ui.mature-produce") : page == Page.Self ? L.T("ui.experimental-seedling") : page == Page.Cross ? L.T("ui.parent-p", i+1) : page == Page.Register ? L.T("ui.seed-or-produce") : page == Page.Combine ? L.T("ui.gamete-2", i + 1) : page == Page.Rename ? L.T("ui.select-item") : L.T("ui.mature-produce");
                if (i == 1 && !Pair)
                {
                    int perItem = page == Page.Separate || progress.Specialty == "双份取样" ? 2 : 1;
                    string detail = page == Page.Nursery ? L.T("ui.nursery-cost", settings.NurseryTotal(1), Math.Max(0L, settings.SeedlingDays) + (progress.Path == "育种" ? 1 : 0)) : page == Page.Self ? L.T("ui.uses-per-try-nindependent-draws", settings.SelfUnits) : page == Page.Register ? L.T("ui.scan-inventory-nnothing-consumed") :
                        page == Page.Separate && !CanSplit ? L.T("ui.breeder-level", settings.Required("Split")) :
                        page == Page.Separate ? L.T("ui.2-complementary-gametes-per-crop") : L.T("ui.gametes-per-crop", perItem);
                    if (Ready && page == Page.Nursery)
                        detail += L.T("ui.nursery-batch", BatchSize, settings.NurseryTotal(BatchSize));
                    if (Ready && page is Page.Separate or Page.Extract)
                        detail += L.T("ui.nuse-for-gametes", BatchSize, BatchSize * perItem);
                    Text(b, detail, Pick(i), Green);
                    break;
                }
                var selected = chosen.ElementAtOrDefault(i)?.Item;
                Box(b, Pick(i), selected == null ? prompt : selected.DisplayName + $" ×{selected.Stack}" +
                    (selected.ItemId == GameteId ? "\n" + DescribeGamete(selected) : ""), selected != null);
            }
            Box(b, Submit, page switch { Page.Nursery => L.T("ui.raise-seedling"), Page.Self => L.T("ui.self"), Page.Cross => L.T("ui.cross"), Page.Combine => L.T("ui.make-seed"), Page.Rename => L.T("ui.save-name"),
                Page.Register => L.T("ui.register-line"), Page.Orders => L.T("ui.deliver-one"),
                Page.Engineer => L.T("ui.run") + L.Label(Actions[(int)action]), Page.Separate => L.T("ui.separate"), _ => L.T("ui.extract-gamete") }, true, Ready);
            if (HasBatch)
            {
                string verb = page switch { Page.Nursery => L.T("ui.nursery"), Page.Self => L.T("ui.self"), Page.Cross => L.T("ui.cross"), Page.Extract => L.T("ui.extract-2"), Page.Separate => L.T("ui.separate-2"), _ => L.T("ui.pair") };
                string label = page == Page.Register ? L.T("ui.register-inventory") :
                    (batchLimit == int.MaxValue ? L.T("ui.all") : L.T("ui.batch")) + verb + (Ready ? $" ×{BatchSize}" : "");
                Box(b, Batch, label, enabled: page == Page.Register || Ready);
            }
            Box(b, Clear, L.T("ui.clear"));
            string hint = page == Page.Engineer && selectedCopies.Count > 0
                ? L.T("ui.selected-copies", message, selectedCopies.Count) : message;
            Text(b, hint, new Rectangle(X + 24, Y + 242, W - 48, BagY - Y - 246), Green);
            var items = Game1.player.Items;
            Item? hover = null;
            for (int i = 0; i < 36; i++)
            {
                int slot = firstRow * 12 + i;
                var rect = Bag(i);
                int selected = chosen.Count(c => c.Slot == slot);
                b.Draw(Game1.staminaRect, rect, slot >= items.Count ? Color.SaddleBrown * .35f : selected > 0 ? Green : Cream);
                if (slot >= items.Count || items[slot] is not Item item) continue;
                bool enabled = Enabled(slot, item);
                item.drawInMenu(b, rect.Center.ToVector2() - new Vector2(32), Math.Min(1f, rect.Width / 64f));
                if (!enabled)
                    b.Draw(Game1.staminaRect, rect, Color.DimGray * .65f);
                if (selected > 0)
                    Text(b, selected.ToString(), new Rectangle(rect.X, rect.Y, 22, 24), Color.White);
                if (!Locked(Page.Family) && Protected(item)) Text(b, L.T("ui.p"), new Rectangle(rect.Right - 23, rect.Y, 22, 24), Green);
                if ((enabled || HasIdentity(item) || item.ItemId == GameteId) && rect.Contains(Game1.getMouseX(), Game1.getMouseY())) hover = item;
            }
            Text(b, (MaxRow > 0 ? L.T("ui.inventory-scroll-for-rows") : L.T("ui.inventory")) + L.T("ui.right-click-for-protection") +
                (HasBatch && page != Page.Register ? L.T("ui.scroll-on-batch-to-set-quantity") : ""),
                new Rectangle(X, Y + H - 40, W, 26), Ink);
            if (hover != null)
                drawToolTip(b, hover.getDescription(), hover.DisplayName, hover);
        }
    }
}
