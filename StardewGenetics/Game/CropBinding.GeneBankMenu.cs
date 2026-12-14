using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using StardewValley.Menus;
using StardewGenetics.Persistence;

namespace StardewGenetics.Game;

internal static partial class CropBinding
{
    private sealed class GeneBankMenu : IClickableMenu
    {
        private int offset;
        private string message = "";
        private IReadOnlyList<GeneBankEntry> rows = Array.Empty<GeneBankEntry>();
        private readonly Dictionary<Guid, string> rowNames = new();
        private readonly TextBox search = new(null, null, Game1.smallFont, Game1.textColor) { textLimit = 64 };
        private string lastSearch = "";
        private bool favoritesOnly;
        private bool quantityOrder;
        private Rectangle FilterFavorites => new(xPositionOnScreen + width - 220, yPositionOnScreen + 18, 90, 36);
        private Rectangle SortQuantity => new(xPositionOnScreen + width - 124, yPositionOnScreen + 18, 100, 36);
        private Guid? selected;
        private long quantity = 1;
        private Guid? pendingMix;
        private long pendingQuantity;
        private Rectangle ConfirmMix => new(xPositionOnScreen + 24, yPositionOnScreen + height - 65, 180, 44);
        private Rectangle CancelMix => new(xPositionOnScreen + 214, yPositionOnScreen + height - 65, 180, 44);
        private Rectangle All => new(xPositionOnScreen + 550, yPositionOnScreen + height - 112, 90, 36);
        private Rectangle Less => new(xPositionOnScreen + 24, yPositionOnScreen + height - 112, 44, 36);
        private Rectangle More => new(xPositionOnScreen + 170, yPositionOnScreen + height - 112, 44, 36);
        private Rectangle Favorite => new(xPositionOnScreen + 230, yPositionOnScreen + height - 112, 150, 36);
        private Rectangle Lock => new(xPositionOnScreen + 390, yPositionOnScreen + height - 112, 150, 36);
        private Rectangle DepositAll => new(xPositionOnScreen + 24, yPositionOnScreen + height - 65, 180, 44);
        private Rectangle Withdraw => new(xPositionOnScreen + 214, yPositionOnScreen + height - 65, 180, 44);
        private Rectangle Row(int i) => new(xPositionOnScreen + 24, yPositionOnScreen + 112 + i * 48, width - 48, 44);
        private int VisibleRows => Math.Max(1, (height - 242) / 48);

        internal GeneBankMenu() : base(0, 0, 700, 520, true)
        {
            Layout();
            Refresh();
        }

        private void Layout()
        {
            width = Math.Min(760, Game1.uiViewport.Width - 32);
            height = Math.Min(620, Game1.uiViewport.Height - 32);
            xPositionOnScreen = (Game1.uiViewport.Width - width) / 2;
            yPositionOnScreen = (Game1.uiViewport.Height - height) / 2;
            search.X = xPositionOnScreen + 24;
            search.Y = yPositionOnScreen + 66;
            search.Width = Math.Max(80, width - 48);
        }

        private void Refresh()
        {
            rows = TryLoadBank(out var bank) && bank != null ? bank.Entries : Array.Empty<GeneBankEntry>();
            if (favoritesOnly) rows = rows.Where(e => e.Favorite).ToArray();
            rowNames.Clear();
            foreach (var entry in rows)
                rowNames[entry.Id] = RestoreBankItem(entry.Snapshot)?.DisplayName ?? L.T("bank.unavailable");
            if (!string.IsNullOrWhiteSpace(search.Text))
                rows = rows.Where(e => rowNames[e.Id].Contains(search.Text.Trim(), StringComparison.CurrentCultureIgnoreCase)).ToArray();
            rows = (quantityOrder ? rows.OrderByDescending(e => e.Quantity) :
                rows.OrderBy(e => rowNames[e.Id], StringComparer.CurrentCultureIgnoreCase)).ToArray();
            offset = Math.Clamp(offset, 0, Math.Max(0, rows.Count - VisibleRows));
            if (!rows.Any(e => e.Id == selected)) selected = null;
        }

        public override void gameWindowSizeChanged(Rectangle oldBounds, Rectangle newBounds)
        {
            Layout();
            Refresh();
        }

        public override void update(GameTime time)
        {
            base.update(time);
            if (lastSearch != search.Text)
            {
                lastSearch = search.Text;
                offset = 0;
                Refresh();
            }
        }

        public override void receiveScrollWheelAction(int direction)
        {
            offset = Math.Clamp(offset - Math.Sign(direction), 0, Math.Max(0, rows.Count - VisibleRows));
        }

        public override void receiveLeftClick(int x, int y, bool playSound = true)
        {
            base.receiveLeftClick(x, y, playSound);
            if (Game1.activeClickableMenu != this) return;
            if (pendingMix is Guid pending)
            {
                if (ConfirmMix.Contains(x, y))
                {
                    long moved = WithdrawBankMixed(Game1.player, new[] { pending }, pendingQuantity, true);
                    message = moved.ToString();
                    pendingMix = null;
                    Refresh();
                }
                else if (CancelMix.Contains(x, y))
                {
                    pendingMix = null;
                    message = "";
                    Refresh();
                }
                return;
            }
            search.Update();
            if (search.Selected) return;
            if (FilterFavorites.Contains(x, y)) { favoritesOnly = !favoritesOnly; offset = 0; Refresh(); return; }
            if (SortQuantity.Contains(x, y)) { quantityOrder = !quantityOrder; offset = 0; Refresh(); return; }
            if (All.Contains(x, y) && rows.FirstOrDefault(e => e.Id == selected) is { } chosen)
            { quantity = chosen.Quantity; return; }
            if (Less.Contains(x, y)) { quantity = Math.Max(1, quantity - 1); return; }
            if (More.Contains(x, y)) { long limit = rows.FirstOrDefault(e => e.Id == selected)?.Quantity ?? 1; if (quantity < limit) quantity++; return; }
            if (selected is Guid flagId && (Favorite.Contains(x, y) || Lock.Contains(x, y)))
            {
                if (TryLoadBank(out var bank) && bank != null && bank.Entries.FirstOrDefault(e => e.Id == flagId) is { } entry)
                {
                    bank.SetFlags(flagId, Favorite.Contains(x, y) ? !entry.Favorite : entry.Favorite,
                        Lock.Contains(x, y) ? !entry.Locked : entry.Locked);
                    Game1.getFarm().modData[BankKey] = bank.Encode();
                    Refresh();
                }
                return;
            }
            if (DepositAll.Contains(x, y))
            {
                message = DepositAllBankMaterials(Game1.player).ToString();
                Refresh();
                return;
            }
            if (Withdraw.Contains(x, y) && selected is Guid id)
            {
                long safe = WithdrawBankSafe(Game1.player, new[] { id }, quantity);
                message = safe.ToString();
                long remainder = quantity - safe;
                if (remainder > 0)
                {
                    long possible = WithdrawBankMixed(Game1.player, new[] { id }, remainder, false);
                    if (possible > 0)
                    {
                        pendingMix = id;
                        pendingQuantity = possible;
                    }
                }
                Refresh();
                return;
            }
            for (int i = 0; i < VisibleRows && offset + i < rows.Count; i++)
                if (Row(i).Contains(x, y)) { selected = rows[offset + i].Id; quantity = 1; return; }
        }

        public override void draw(SpriteBatch b)
        {
            IClickableMenu.drawTextureBox(b, xPositionOnScreen, yPositionOnScreen, width, height, Color.White);
            b.DrawString(Game1.dialogueFont, L.T("bank.title"), new Vector2(xPositionOnScreen + 24, yPositionOnScreen + 16), Game1.textColor);
            for (int i = 0; i < VisibleRows && offset + i < rows.Count; i++)
            {
                var entry = rows[offset + i];
                var rect = Row(i);
                IClickableMenu.drawTextureBox(b, rect.X, rect.Y, rect.Width, rect.Height,
                    selected == entry.Id ? Color.Wheat : Color.White);
                b.DrawString(Game1.smallFont, rowNames[entry.Id] + " × " + entry.Quantity + (entry.Favorite ? " *" : "") + (entry.Locked ? " [L]" : ""),
                    new Vector2(rect.X + 12, rect.Y + 10), Game1.textColor);
            }
            search.Draw(b);
            DrawButton(b, FilterFavorites, favoritesOnly ? "★" : "☆");
            DrawButton(b, SortQuantity, quantityOrder ? "123 ↓" : "A–Z");
            DrawButton(b, All, L.T("bank.all"));
            DrawButton(b, Less, "-");
            DrawButton(b, More, "+");
            DrawButton(b, Favorite, L.T("bank.favorite"));
            DrawButton(b, Lock, L.T("bank.lock"));
            b.DrawString(Game1.smallFont, quantity.ToString(), new Vector2(xPositionOnScreen + 78, Less.Y + 8), Game1.textColor);
            if (pendingMix != null)
            {
                DrawButton(b, ConfirmMix, L.T("bank.confirm-mix"));
                DrawButton(b, CancelMix, L.T("bank.cancel-mix"));
                b.DrawString(Game1.smallFont, L.T("bank.mix-warning", pendingQuantity),
                    new Vector2(xPositionOnScreen + 24, Less.Y - 24), Game1.textColor);
            }
            else
            {
                DrawButton(b, DepositAll, L.T("bank.deposit-all"));
                DrawButton(b, Withdraw, L.T("bank.withdraw"));
            }
            b.DrawString(Game1.smallFont, message, new Vector2(xPositionOnScreen + 410, yPositionOnScreen + height - 52), Game1.textColor);
            base.draw(b);
            drawMouse(b);
        }

        private static void DrawButton(SpriteBatch b, Rectangle rect, string label)
        {
            IClickableMenu.drawTextureBox(b, rect.X, rect.Y, rect.Width, rect.Height, Color.White);
            b.DrawString(Game1.smallFont, label, new Vector2(rect.X + 8, rect.Y + 10), Game1.textColor);
        }
    }
}
