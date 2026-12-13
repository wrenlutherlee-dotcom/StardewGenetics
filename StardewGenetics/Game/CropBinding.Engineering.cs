using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewGenetics.Core;
using StardewGenetics.Core.Data;
using StardewValley;

namespace StardewGenetics.Game;

internal static partial class CropBinding
{
    private sealed partial class BenchMenu
    {
        private static readonly string[] Actions = { "剪切", "复制", "删除", "新增", "完全分离", "人工诱导", "纯化" };
        private readonly string[] Instructions =
        {
            L.T("ui.select-a-gamete-and-carrier-keep"),
            L.T("ui.use-one-carrier-to-copy-all"),
            L.T("ui.use-a-gamete-and-carrier-to"),
            L.T("ui.choose-a-target-and-universal-donor"),
            L.T("ui.use-a-nonempty-gamete-and-two"),
            L.T("ui.select-a-gamete-carrier-and-mutable"),
            L.T("ui.convert-a-standard-gamete-to-universal")
        };
        private EngineeringAction action;
        private bool basicMode;
        private bool GeneMode => progress.CanEditGenes(settings) && (!basicMode || action == EngineeringAction.Induce);
        private Rectangle TierButton => new(X + 30 + 7 * (W - 60) / 8, Y + 111, (W - 60) / 8 - 3, 32);
        private readonly HashSet<GeneCopy> selectedCopies = new();
        private readonly List<(GeneCopy Copy, string Label, bool Enabled)> copies = new();
        private int copyStart;
        private bool FreeCarrier => settings.Rules.FreeCopyAndInduction && action is (EngineeringAction.Copy or EngineeringAction.Induce)
            || action == EngineeringAction.Copy && progress.Specialty == "高效复制"
            || action == EngineeringAction.Induce && progress.Specialty == "高效诱导";
        private int InputCount => FreeCarrier ? 1 : EngineeringPlan.Inputs(action);
        private bool NeedsCopies => action is EngineeringAction.Cut or EngineeringAction.Delete or EngineeringAction.Induce;
        private bool EngineeringReady => chosen.Count == InputCount && (!NeedsCopies || selectedCopies.Count > 0);
        private int RowWidth => W - 254;
        private int VisibleCopies => Math.Max(1, (RowWidth - 80) / 114);
        private Rectangle ActionTab(int i) => new(X + 30 + i * (W - 60) / 8, Y + 111, (W - 60) / 8 - 3, 32);
        private Rectangle MaterialSlot(int i) => new(X + 32 + i * RowWidth / InputCount, Y + 147, RowWidth / InputCount - 3, 46);
        private Rectangle CopySlot(int i) => new(X + 72 + i * (RowWidth - 80) / VisibleCopies,  Y + 197, (RowWidth - 80) / VisibleCopies - 3, 41);
        private Rectangle Back => new(X + 32, Y + 197, 36, 41);
        private Rectangle Forward => new(X + RowWidth - 6, Y + 197, 36, 41);

        private bool IsMaterial(int index, Item item)
        {
            if (index > 0 && action != EngineeringAction.Insert)
                return item.ItemId == CarrierId || ReadGamete(item, out var empty) && !genetics.IsAsexual(empty.SourceId) && empty.IsSourceUnrestricted && empty.IsEmpty;
            if (!ReadGamete(item, out var g) || genetics.IsAsexual(g.SourceId)) return false;
            if (index > 0)
                return g.IsSourceUnrestricted && ReadGamete(chosen[0].Item, out var target)
                    && (!target.IsEmpty || g.IsEmpty || g.IsBalanced);
            return action switch
            {
                EngineeringAction.Purify => !g.IsSourceUnrestricted,
                EngineeringAction.Separate or EngineeringAction.Cut or EngineeringAction.Delete => !g.IsEmpty,
                EngineeringAction.Induce => g.Genes.Any(p => p.Value.Any(a => genetics.CanInduce(p.Key, a.Id))),
                _ => true
            };
        }

        private bool CanSelectMaterial(int slot, Item item)
        {
            if (chosen.Count >= InputCount) return false;
            if (!settings.Visible(GeneticInfo.CompatibilityDetails,progress.Level))
            {
                bool carrier = chosen.Count > 0 && action != EngineeringAction.Insert;
                if (!(carrier && item.ItemId == CarrierId) && !ReadGamete(item,out _)) return false;
            }
            else if (!IsMaterial(chosen.Count,item)) return false;
            int Units(int i) => i == 0 || action == EngineeringAction.Insert ? 1 : settings.Rules.CarrierUnits;
            return item.Stack >= Units(chosen.Count) + chosen.Select((c,i) => c.Slot == slot ? Units(i) : 0).Sum();
        }

        private void LoadCopies(Item item)
        {
            if (!ReadGamete(item, out var g)) return;
            bool reveal = settings.Visible(GeneticInfo.GameteComposition,progress.Level) &&
                settings.Visible(GeneticInfo.Chromosomes,progress.Level) && settings.Visible(GeneticInfo.Ploidy,progress.Level);
            if (action == EngineeringAction.Insert && g.IsEmpty && reveal)
                message = L.T("ui.an-empty-target-needs-a-balanced");
            if (!NeedsCopies) return;
            if (!reveal)
            {
                // 盲选只提供一个未标明身份的目标，避免按钮数量、坐标和诱导高亮泄露组成。
                foreach (var (key,list) in g.Genes)
                for (int j = 0; j < list.Count; j++)
                {
                    if (action == EngineeringAction.Induce && !genetics.CanInduce(key,list[j].Id)) continue;
                    string target = GeneMode ? key : genetics.Address(g.SourceId,key).Chromosome.ToString();
                    copies.Add((new(target,j),L.T("ui.info-unknown"),true));
                    return;
                }
                return;
            }
            if (!GeneMode)
            {
                foreach (int n in Enumerable.Range(1,genetics.ChromosomeCount(g.SourceId)).Union(g.Chromosomes.Keys))
                for (int j = 0; j < genetics.Copies(g.SourceId, g.Ploidy, g.Chromosomes, n); j++)
                    copies.Add((new(n.ToString(), j), $"Chr{n} · {j + 1}", true));
                return;
            }
            foreach (var (id, alleles) in g.Genes)
            for (int i = 0; i < alleles.Count; i++)
            {
                string allele = alleles[i].Id;
                string label = allele;
                var pos = genetics.Address(g.SourceId,id);
                copies.Add((new(id, i), $"{pos.Chromosome}:{pos.Position} {label}·{i + 1}",
                    action != EngineeringAction.Induce || genetics.CanInduce(id, allele)));
            }
        }

        private bool HandleEngineeringClick(int x, int y)
        {
            if (TierButton.Contains(x,y) && progress.CanEditGenes(settings) && action != EngineeringAction.Induce)
            {
                basicMode = !basicMode;
                Change(page);
                return true;
            }
            for (int i = 0; i < Actions.Length; i++)
                if (ActionTab(i).Contains(x, y))
                {
                    action = (EngineeringAction)i;
                    Change(page);
                    return true;
                }
            for (int i = 0; i < chosen.Count; i++)
                if (MaterialSlot(i).Contains(x, y))
                {
                    if (i == 0) Change(page);
                    else { chosen.RemoveAt(i); eligibility.Clear(); }
                    return true;
                }
            if (copies.Count == 0) return false;
            if (Back.Contains(x, y)) { copyStart = Math.Max(0, copyStart - VisibleCopies); return true; }
            if (Forward.Contains(x, y))
            {
                if (copyStart + VisibleCopies < copies.Count) copyStart += VisibleCopies;
                return true;
            }
            for (int i = 0; i < VisibleCopies && i + copyStart < copies.Count; i++)
            {
                var entry = copies[i + copyStart];
                if (!CopySlot(i).Contains(x, y) || !entry.Enabled) continue;
                if (!selectedCopies.Remove(entry.Copy))
                {
                    if (action == EngineeringAction.Induce) selectedCopies.Clear();
                    selectedCopies.Add(entry.Copy);
                }
                return true;
            }
            return false;
        }

        private void DrawEngineering(SpriteBatch b)
        {
            Box(b, TierButton, GeneMode ? L.T("ui.tier-gene") : L.T("ui.tier-chr"), GeneMode,
                progress.CanEditGenes(settings) && action != EngineeringAction.Induce);
            for (int i = 0; i < Actions.Length; i++)
                Box(b, ActionTab(i), L.Label(Actions[i]), i == (int)action, CanEdit((EngineeringAction)i));
            for (int i = 0; i < InputCount; i++)
            {
                string prompt = i == 0 ? L.T("ui.source-gamete") : action == EngineeringAction.Insert ? L.T("ui.universal-donor") : L.T("ui.carrier") + i;
                var item = chosen.ElementAtOrDefault(i)?.Item;
                Box(b, MaterialSlot(i), item == null ? prompt : item.ItemId == GameteId ? DescribeGamete(item) : item.DisplayName, item != null);
            }
            if (copies.Count == 0)
            {
                Text(b, NeedsCopies ? L.T("ui.select-a-source-then-click-copies") : L.T("ui.universal-output-original-source-retained"),
                    new Rectangle(X + 32, Y + 197, RowWidth, 41), Green);
                return;
            }
            Box(b, Back, "<", enabled: copyStart > 0);
            Box(b, Forward, ">", enabled: copyStart + VisibleCopies < copies.Count);
            for (int i = 0; i < VisibleCopies && i + copyStart < copies.Count; i++)
            {
                var entry = copies[i + copyStart];
                Box(b, CopySlot(i), entry.Label, selectedCopies.Contains(entry.Copy), entry.Enabled);
            }
        }

        private string Engineer()
        {
            if (!CanEdit(action) || station?.ItemId != LabId || !ReadGamete(chosen[0].Item, out var source)
                || chosen.Where((c, i) => !IsMaterial(i, c.Item)).Any())
                return L.T("ui.invalid-engineering-materials-nothing-consumed");
            if (!EngineeringPlan.TryCosts(action, chosen.Select(c => c.Slot).ToArray(),
                Backpack(), out var costs, FreeCarrier,settings.Rules.CarrierUnits))
                return L.T("ui.materials-changed-select-again");
            GameteData? donor = null;
            if (action == EngineeringAction.Insert && !ReadGamete(chosen[1].Item, out donor))
                return L.T("ui.select-a-universal-donor");
            var editor = new GeneEditingService(genetics);
            GameteData[] products;
            bool ok = GeneMode
                ? editor.TryEngineer(action, source, selectedCopies, donor, out products)
                : editor.TryEngineerChromosomes(action, source, selectedCopies.Select(c =>
                    new ChromosomeCopy(int.TryParse(c.Locus, out int n) ? n : 0,c.Index)).ToArray(), donor, out products);
            if (!ok)
                return L.T("ui.invalid-copy-selection-nothing-consumed");
            var outputs = products.Select(GameteItem).ToArray();
            if (outputs.Length != (action == EngineeringAction.Separate ? 2 : 1) || outputs.Any(i => i == null))
                return L.T("ui.output-failed-nothing-consumed");
            if (action == EngineeringAction.Purify && chosen[0].Label is string label)
                outputs[0]!.modData[LabelKey] = label;
            var groups = outputs.Cast<Item>().ToList();
            var planned = chosen.Take(action == EngineeringAction.Insert ? 2 : 1)
                .Select(c=>StackLine(c.Item) ?? Persistence.FamilyStack.Unknown).ToArray();
            foreach (var output in groups) PreviewLine(output,Actions[(int)action],planned);
            var quantities = groups.Select(_ => 1).ToList();
            if (groups.Count == 2 && groups[0].canStackWith(groups[1]))
            {
                groups.RemoveAt(1);
                quantities = new() { 2 };
            }
            var error = Deliver(costs, groups, quantities, () =>
            {
                string[] parents = action == EngineeringAction.Insert
                    ? new[] { FamilyOf(chosen[0].Item), FamilyOf(chosen[1].Item) }
                    : new[] { FamilyOf(chosen[0].Item) };
                foreach (var output in groups) Link(output, Actions[(int)action], parents);
            }, out var targets);
            if (error != null) return error;
            Record(action.ToString());
            return L.Label(Actions[(int)action]) + L.T("ui.succeeded-universal-gametes-in-slots") + string.Join("、", targets.Select(i => i + 1)) + L.T("ui.result");
        }
    }
}
