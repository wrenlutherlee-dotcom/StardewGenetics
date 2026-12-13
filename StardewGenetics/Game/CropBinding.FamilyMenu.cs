using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewGenetics.Persistence;
using StardewValley;

namespace StardewGenetics.Game;

internal static partial class CropBinding
{
    private sealed partial class BenchMenu
    {
        private FamilyTree tree = new();
        private readonly Stack<(string? Id, int Offset, bool Up)> trail = new();
        private readonly Dictionary<string, (string Title, string Genes)> captions = new();
        private string[] allLines = Array.Empty<string>();
        private string? focus;
        private IReadOnlyList<string>? ancestors;
        private Rectangle Direction => new(X + W - 155, Y + 232, 120, 28);
        private int familyOffset;
        private bool fromAlbum;
        private Rectangle AlbumLink => new(X + 188, Prev.Y, W - 376, Prev.Height);
        private Rectangle SourceCard(int i) => new(X + 36 + i * (W - 68) / 2, Y + 114, (W - 76) / 2, 57);
        private Rectangle FamilyRow(int i) => new(X + 36, Y + 262 + i * RowHeight, W - 72, RowHeight - 3);
        private int RowCount => Math.Clamp((H - 346) / 46, 2, 7);
        private int RowHeight => (H - 346) / RowCount;
        private IReadOnlyList<string> Branches => focus == null ? allLines : ancestors ?? tree.Children(focus);

        private void OpenFamily(string? start = null)
        {
            fromAlbum = page == Page.Album;
            Change(Page.Family);
            tree = ReadTree();
            captions.Clear();
            trail.Clear();
            focus = start;
            ancestors = null;
            familyOffset = 0;
            // 背包中的家系排在前面，未登记或已经耗尽的材料仍可从农场档案查看。
            allLines = Game1.player.Items.OfType<Item>().Select(Line).OfType<string>()
                .Concat(tree.Keys.Reverse()).Distinct().ToArray();
        }

        private (string Title, string Genes) Caption(string id)
        {
            if (captions.TryGetValue(id, out var caption)) return caption;
            if (id is FamilyStack.Mixed or FamilyStack.Unknown)
                return (id == FamilyStack.Mixed ? L.T("ui.mixed-origins") : L.T("ui.unknown-origin"), L.T("ui.unknown-generation-and-parents"));
            var node = tree.Find(id);
            if (node == null) return (L.T("ui.missing-record"), L.T("ui.earlier-parents-unavailable"));
            string source = "", info = L.T("ui.cannot-read-sample-under-current-rules");
            if (node.Gamete && gametes.TryDecode(node.Data, out var g))
            {
                source = g.SourceId;
                info = display.Describe(g, progress.Level);
            }
            else if (!node.Gamete && binding.TryDecode(node.Data, out var genome))
            {
                source = genome.SourceId;
                info = display.Describe(genome, Crop.TryGetData(source, out var crop) && crop.RegrowDays > 0, progress.Level);
            }
            string name = source == "" ? L.T("ui.archived-sample") : ItemRegistry.GetData("(O)" + source)?.DisplayName ?? source;
            if (node.Label.Length > 0) name = $"{node.Label}（{name}）";
            string gen = node.Generation is int n ? $"F{n}" : L.T("ui.unknown-generation");
            string title = settings.Visible(GeneticInfo.MutationDetails,progress.Level)
                ? $"{gen} · {name} · {node.SourceName} · {id[..6]}" : $"{gen} · {name} · {id[..6]}";
            return captions[id] = (title, info.Split('\n')[0]);
        }

        private void Visit(string id)
        {
            trail.Push((focus, familyOffset, ancestors != null));
            ancestors = null;
            focus = id;
            familyOffset = 0;
        }

        private void FamilyBack()
        {
            if (trail.TryPop(out var last))
            {
                (focus, familyOffset) = (last.Id, last.Offset);
                ancestors = last.Up && focus != null ? tree.Ancestors(focus) : null;
                TurnFamily(0);
            }
            else if (fromAlbum) Change(Page.Album);
            else if (focus != null) { focus = null; familyOffset = 0; }
            else exitThisMenu();
        }

        private void TurnFamily(int delta)
        {
            int last = Math.Max(0, (Branches.Count - 1) / RowCount);
            familyOffset = Math.Clamp(familyOffset / RowCount + delta, 0, last) * RowCount;
        }

        private void FamilyClick(int x, int y)
        {
            if (Prev.Contains(x, y)) { TurnFamily(-1); return; }
            if (Next.Contains(x, y)) { TurnFamily(1); return; }
            if (AlbumLink.Contains(x, y)) { FamilyBack(); return; }
            if (focus != null && Direction.Contains(x, y))
            {
                ancestors = ancestors == null ? tree.Ancestors(focus) : null;
                familyOffset = 0;
                return;
            }
            if (focus != null && tree.Find(focus) is { } node)
                for (int i = 0; i < node.Parents.Length; i++)
                    if (SourceCard(i).Contains(x, y)) { Visit(node.Parents[i]); return; }
            var rows = Branches;
            for (int i = 0; i < RowCount && i + familyOffset < rows.Count; i++)
                if (FamilyRow(i).Contains(x, y)) { Visit(rows[i + familyOffset]); return; }
        }

        private void DrawFamily(SpriteBatch b)
        {
            var current = focus == null ? null : tree.Find(focus);
            if (focus == null)
            {
                Text(b, L.T("ui.farm-pedigree-inventory-lines-first-nchoose"),
                    new Rectangle(X + 36, Y + 117, W - 72, 109), Ink);
            }
            else
            {
                if (current == null || current.Parents.Length == 0)
                    Text(b, current == null ? L.T("ui.parents-unknown") : L.T("ui.earliest-record-no-known-parents"),
                        new Rectangle(X + 34, Y + 114, W - 68, 57), Green);
                else
                    for (int i = 0; i < current.Parents.Length; i++)
                    {
                        string role = current.Operation == "新增" ? (i == 0 ? L.T("ui.target") : L.T("ui.donor"))
                            : current.Parents.Length == 1 ? L.T("ui.source") : L.T("ui.gamete-2", i + 1);
                        Box(b, SourceCard(i), role + "\n" + Caption(current.Parents[i]).Title);
                    }
                var (title, genes) = Caption(focus);
                Box(b, new Rectangle(X + 36, Y + 175, W - 72, 56), $"{title}    {current?.Date}\n{genes}", true);
            }
            var rows = Branches;
            int last = Math.Max(1, (rows.Count + RowCount - 1) / RowCount);
            string header = focus == null ? L.T("ui.all-records") : ancestors != null ? L.T("ui.ancestors-nearest-first") : L.T("ui.direct-descendants-and-edits");
            if (focus != null) Box(b, Direction, ancestors == null ? L.T("ui.ancestors") : L.T("ui.descendants"));
            Text(b, L.T("ui.entries", header, rows.Count, familyOffset / RowCount + 1, last),
                new Rectangle(X + 36, Y + 232, W - 205, 29), Green);
            for (int i = 0; i < RowCount && i + familyOffset < rows.Count; i++)
            {
                var id = rows[i + familyOffset];
                Box(b, FamilyRow(i), Caption(id).Title + "    " + tree.Find(id)?.Date);
            }
            Box(b, Prev, L.T("ui.previous"), enabled: familyOffset > 0);
            Box(b, Next, L.T("ui.next"), enabled: familyOffset + RowCount < rows.Count);
            Box(b, AlbumLink, trail.Count > 0 ? L.T("ui.back") : fromAlbum ? L.T("ui.collection") : L.T("ui.close"));
        }
    }
}
