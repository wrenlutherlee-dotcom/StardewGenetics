using StardewGenetics.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StardewValley;
using StardewValley.Menus;
using SObject = StardewValley.Object;

namespace StardewGenetics.Game;

internal static partial class CropBinding
{
    private enum Page { Extract, Combine, Rename, Guide, Separate, Engineer }

    // 选择时材料留在玩家背包，提交前检查格子、数量和遗传数据。
    private sealed record Choice(int Slot, Item Item, int Count, string? Data, string? Label, bool Harvested)
    {
        internal static Choice Capture(int slot, Item item)
        {
            item.modData.TryGetValue(item.ItemId == GameteId ? GameteKey : GenomeKey, out string data);
            item.modData.TryGetValue(LabelKey, out string label);
            return new Choice(slot, item, item.Stack, data, label, item.modData.ContainsKey(HarvestKey));
        }

        internal bool Current()
        {
            var items = Game1.player.Items;
            if (Slot >= items.Count || !ReferenceEquals(items[Slot], Item) || Item.Stack != Count)
                return false;
            Item.modData.TryGetValue(Item.ItemId == GameteId ? GameteKey : GenomeKey, out string data);
            Item.modData.TryGetValue(LabelKey, out string label);
            return Data == data && Label == label && Harvested == Item.modData.ContainsKey(HarvestKey);
        }
    }

    private sealed partial class BenchMenu : IClickableMenu
    {
        private static readonly string[] Tabs = { "独立提取", "配子组合", "改名", "育种图鉴", "完整分离", "基因工程" };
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
        private readonly int[] loci = guidePages.Select((page, index) => (page.Title, index))
            .DistinctBy(p => p.Title).Select(p => p.index).ToArray();
        private int Columns => Math.Min(4, Math.Max(1, loci.Length));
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
        private int TabCount => settings.EnableGeneEngineering ? 6 : 4;
        private Rectangle Tab(int i) => new(X + 26 + i * (W - 52) / TabCount, Y + 64, (W - 52) / TabCount - 5, 43);
        private Rectangle Close => new(X + W - 65, Y + 15, 42, 38);
        private Rectangle Submit => new(X + W - 210, Y + (page == Page.Engineer ? 148 : 138), 175, 52);
        private Rectangle Clear => new(X + W - 210, Y + 201, 175, 38);
        private Rectangle Pick(int n) => new(X + 32 + n * (W - 266) / 2, Y + 137, (W - 266) / 2 - 8, 98);
        private Rectangle Bag(int n) => new(X + (W - Cell * 12) / 2 + n % 12 * Cell, BagY + n / 12 * Cell, Cell - 3, Cell - 3);
        private Rectangle Prev => new(X + 36, Y + H - 78, 142, 44);
        private Rectangle Next => new(X + W - 178, Y + H - 78, 142, 44);

        internal BenchMenu(bool guide, SObject? station) : base(0, 0, 800, 576)
        {
            this.station = station;
            Layout();
            Change(guide ? Page.Guide : Game1.player.CurrentItem?.ItemId == GameteId ? Page.Combine : Page.Extract);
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

        public override void gameWindowSizeChanged(Rectangle oldBounds, Rectangle newBounds) => Layout();

        private bool Available() => station == null || Game1.currentLocation.objects.TryGetValue(station.TileLocation, out var live)
            && ReferenceEquals(station, live);

        public override void update(GameTime time)
        {
            base.update(time);
            if (!Available())
                exitThisMenu();
            else if (chosen.Any(c => !c.Current()))
            {
                Change(page);
                message = "材料已变化，请重新选择。";
            }
        }

        private void Change(Page target)
        {
            page = target;
            eligibility.Clear();
            chosen.Clear();
            selectedCopies.Clear();
            copies.Clear();
            copyStart = 0;
            input.Selected = false;
            input.Text = "";
            message = page switch
            {
                Page.Engineer => Instructions[(int)action],
                Page.Extract => "选择一件成熟收获物，获得一枚配子。可能出现异常配子。",
                Page.Combine => "选择两枚配子。同堆可选两次，组合后可能得到异常种子。",
                Page.Rename => "选择配子或正常种子。整堆改名，留空恢复原名。",
                Page.Separate => "完整分离消耗一件收获物，固定获得两枚互补配子。",
                _ => ""
            };
        }

        private bool Eligible(int slot, Item item)
        {
            if (item.Stack < 1) return false;
            if (page == Page.Engineer) return CanSelectMaterial(slot, item);
            if (page == Page.Rename) return CanRename(item);
            if (page != Page.Combine) return ReadHarvest(item, out _);
            if (!ReadGamete(item, out var candidate)) return false;
            if (chosen.Count == 0) return !candidate.IsEmpty || candidate.IsSourceUnrestricted;
            var first = chosen[0];
            return (first.Slot != slot || item.Stack >= 2)
                && ReadGamete(first.Item, out var a) && genetics.CanCombineGametes(a, candidate);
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
            else if (page == Page.Rename)
            {
                chosen.Clear();
                item.modData.TryGetValue(LabelKey, out string old);
                input.Text = old ?? "";
                input.Selected = true;
                message = "最多 16 字。点击保存名称，留空可恢复原名。";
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
                    message = $"子代 {ploidy} 倍体。消耗两枚，可能产生不可种植的异常种子。";
                }
                else
                    message = "请选择第二枚配子。";
            }
            else
                Change(page);
            chosen.Add(Choice.Capture(slot, item));
        }

        private bool Ready => page == Page.Engineer ? EngineeringReady : chosen.Count == (page == Page.Combine ? 2 : 1);
        private void Commit()
        {
            if (!Ready || !Available() || chosen.Any(c => !c.Current()))
            {
                Change(page);
                message = "材料不足或已经变化，请重新选择。";
                return;
            }
            var a = chosen[0];
            var b = chosen.ElementAtOrDefault(1);
            string result = page == Page.Engineer ? Engineer()
                : page == Page.Rename ? Rename(a.Item, input.Text)
                : Breed(a.Slot, a.Item, b?.Slot, b?.Item, page == Page.Separate);
            if (page != Page.Rename || BreedingSlots.TryLabel(input.Text, out _))
                Change(page);
            message = result;
            log.Log(result, StardewModdingAPI.LogLevel.Info);
        }

        public override void receiveLeftClick(int x, int y, bool playSound = true)
        {
            if (Close.Contains(x, y)) { exitThisMenu(); return; }
            for (int i = 0; i < TabCount; i++)
                if (Tab(i).Contains(x, y)) { Change((Page)i); return; }
            if (page == Page.Guide)
            {
                for (int i = 0; i < loci.Length; i++)
                    if (LocusTab(i).Contains(x, y)) { chapter = loci[i]; return; }
                if (Prev.Contains(x, y)) Turn(-1);
                if (Next.Contains(x, y)) Turn(1);
                return;
            }
            if (page == Page.Engineer && HandleEngineeringClick(x, y)) return;
            if (Clear.Contains(x, y)) { Change(page); return; }
            if (Submit.Contains(x, y)) { if (Ready) Commit(); return; }
            for (int i = 0; page != Page.Engineer && i < chosen.Count; i++)
            {
                if (!Pick(i).Contains(x, y)) continue;
                if (page != Page.Combine) Change(page);
                else { chosen.RemoveAt(i); message = "请选择配子。"; }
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
            if (page == Page.Guide) Turn(-Math.Sign(direction));
            else firstRow = Math.Clamp(firstRow - Math.Sign(direction), 0, MaxRow);
        }

        public override void receiveKeyPress(Keys key)
        {
            if (key == Keys.Escape) { exitThisMenu(); return; }
            if (input.Selected)
            {
                if (key == Keys.Enter) Commit();
                return;
            }
            if (page == Page.Guide && key is Keys.Left or Keys.Right) Turn(key == Keys.Left ? -1 : 1);
            else base.receiveKeyPress(key);
        }

        public override void receiveRightClick(int x, int y, bool playSound = true)
        {
            if (page != Page.Guide && Enumerable.Range(0, 36).Any(i => Bag(i).Contains(x, y))) return;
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
                Text(b, "当前配置没有已收录的性状。", new Rectangle(X, Y + 150, W, 64), Ink);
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
                var (copies, effect) = i == 0 ? ("二倍体基因型", "性状表现") : entry.Rows[i - 1];
                var r = new Rectangle(X + 38, Y + 201 + GuideOffset + i * row, W - 76, row - 3);
                b.Draw(Game1.staminaRect, r, i == 0 ? Green : i % 2 == 1 ? Cream : new Color(255, 247, 218));
                var badge = new Rectangle(r.X, r.Y, r.Width / 3, r.Height);
                if (i > 0)
                    b.Draw(Game1.staminaRect, badge, Gold);
                Text(b, copies, badge, i == 0 ? Color.White : Ink, 1.25f);
                Text(b, effect, new Rectangle(badge.Right, r.Y, r.Width - badge.Width, r.Height), i == 0 ? Color.White : Green, 1.1f);
            }
            Box(b, Prev, "上一页", enabled: chapter > 0);
            Box(b, Next, "下一页", enabled: chapter + 1 < guidePages.Length);
            Text(b, $"{chapter + 1} / {guidePages.Length}", new Rectangle(X + 182, Prev.Y, W - 364, Prev.Height), Ink);
        }

        public override void draw(SpriteBatch b)
        {
            b.Draw(Game1.staminaRect, Game1.graphics.GraphicsDevice.Viewport.Bounds, Color.Black * 0.45f);
            drawTextureBox(b, X, Y, W, H, Color.White);
            Text(b, "育种工作台", new Rectangle(X + 80, Y + 13, W - 160, 42), Ink, 1.2f);
            Box(b, Close, "×");
            for (int i = 0; i < TabCount; i++)
                Box(b, Tab(i), Tabs[i], (int)page == i);
            if (page == Page.Guide) DrawGuide(b);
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
                    Text(b, chosen.Count == 0 ? "请先选择材料" : input.Text + caret, field, Ink);
                    break;
                }
                string prompt = page == Page.Combine ? $"配子 {i + 1}" : page == Page.Rename ? "选择材料" : "成熟收获物";
                if (i == 1 && page != Page.Combine)
                {
                    Text(b, page == Page.Separate ? "产出 2 枚互补配子" : "产出 1 枚配子", Pick(i), Green);
                    break;
                }
                var selected = chosen.ElementAtOrDefault(i)?.Item;
                Box(b, Pick(i), selected == null ? prompt : selected.DisplayName +
                    (selected.ItemId == GameteId ? "\n" + DescribeGamete(selected) : ""), selected != null);
            }
            Box(b, Submit, page switch { Page.Combine => "组合种子", Page.Rename => "保存名称",
                Page.Engineer => "执行" + Actions[(int)action], Page.Separate => "完整分离", _ => "提取配子" }, true, Ready);
            Box(b, Clear, "清空选择");
            string hint = page == Page.Engineer && selectedCopies.Count > 0
                ? $"{message} 已选 {selectedCopies.Count} 个副本。" : message;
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
                if (enabled && rect.Contains(Game1.getMouseX(), Game1.getMouseY())) hover = item;
            }
            Text(b, MaxRow > 0 ? "背包 · 滚轮翻行" : "背包", new Rectangle(X, Y + H - 40, W, 26), Ink);
            if (hover != null)
                drawToolTip(b, hover.getDescription(), hover.DisplayName, hover);
        }
    }
}
