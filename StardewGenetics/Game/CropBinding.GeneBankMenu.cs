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
        private Guid? selected;
        private Rectangle DepositAll => new(xPositionOnScreen + 24, yPositionOnScreen + height - 65, 180, 44);
        private Rectangle Withdraw => new(xPositionOnScreen + 214, yPositionOnScreen + height - 65, 180, 44);
        private Rectangle Row(int i) => new(xPositionOnScreen + 24, yPositionOnScreen + 65 + i * 48, width - 48, 44);
        private int VisibleRows => Math.Max(1, (height - 150) / 48);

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
        }

        private void Refresh()
        {
            rows = TryLoadBank(out var bank) && bank != null ? bank.Entries : Array.Empty<GeneBankEntry>();
            offset = Math.Clamp(offset, 0, Math.Max(0, rows.Count - VisibleRows));
            if (!rows.Any(e => e.Id == selected)) selected = null;
        }

        public override void gameWindowSizeChanged(Rectangle oldBounds, Rectangle newBounds)
        {
            Layout();
            Refresh();
        }

        public override void receiveScrollWheelAction(int direction)
        {
            offset = Math.Clamp(offset - Math.Sign(direction), 0, Math.Max(0, rows.Count - VisibleRows));
        }

        public override void receiveLeftClick(int x, int y, bool playSound = true)
        {
            base.receiveLeftClick(x, y, playSound);
            if (Game1.activeClickableMenu != this) return;
            if (DepositAll.Contains(x, y))
            {
                message = DepositAllBankMaterials(Game1.player).ToString();
                Refresh();
                return;
            }
            if (Withdraw.Contains(x, y) && selected is Guid id)
            {
                message = WithdrawBankSafe(Game1.player, new[] { id }, 1).ToString();
                Refresh();
                return;
            }
            for (int i = 0; i < VisibleRows && offset + i < rows.Count; i++)
                if (Row(i).Contains(x, y)) { selected = rows[offset + i].Id; return; }
        }

        public override void draw(SpriteBatch b)
        {
            IClickableMenu.drawTextureBox(b, xPositionOnScreen, yPositionOnScreen, width, height, Color.White);
            b.DrawString(Game1.dialogueFont, L.T("bank.title"), new Vector2(xPositionOnScreen + 24, yPositionOnScreen + 16), Game1.textColor);
            for (int i = 0; i < VisibleRows && offset + i < rows.Count; i++)
            {
                var entry = rows[offset + i];
                var rect = Row(i);
                var item = RestoreBankItem(entry.Snapshot);
                IClickableMenu.drawTextureBox(b, rect.X, rect.Y, rect.Width, rect.Height,
                    selected == entry.Id ? Color.Wheat : Color.White);
                b.DrawString(Game1.smallFont, (item?.DisplayName ?? L.T("bank.unavailable")) + " × " + entry.Quantity,
                    new Vector2(rect.X + 12, rect.Y + 10), Game1.textColor);
            }
            DrawButton(b, DepositAll, L.T("bank.deposit-all"));
            DrawButton(b, Withdraw, L.T("bank.withdraw-one"));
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
