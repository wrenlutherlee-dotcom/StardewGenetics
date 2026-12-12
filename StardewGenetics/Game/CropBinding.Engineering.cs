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
        private static readonly string[] Instructions =
        {
            "选择源配子和承载物。仅保留点选的副本，其余丢弃。",
            "保留源配子，消耗一个承载物，复制全部副本。",
            "消耗源配子和承载物，删除点选的副本。可全部删除。",
            "先选目标，再选万能供体。消耗双方，保留目标来源。",
            "消耗非空配子和两个承载物，随机分成两枚万能配子。",
            "选择源配子、承载物及一个可突变副本，按方向权重诱导一次。",
            "将一枚普通配子转成万能配子，保留原来源和全部副本。"
        };
        private EngineeringAction action;
        private readonly HashSet<GeneCopy> selectedCopies = new();
        private readonly List<(GeneCopy Copy, string Label, bool Enabled)> copies = new();
        private int copyStart;
        private int InputCount => EngineeringPlan.Inputs(action);
        private bool NeedsCopies => action is EngineeringAction.Cut or EngineeringAction.Delete or EngineeringAction.Induce;
        private bool EngineeringReady => chosen.Count == InputCount && (!NeedsCopies || selectedCopies.Count > 0);
        private int RowWidth => W - 254;
        private int VisibleCopies => Math.Max(1, (RowWidth - 80) / 66);
        private Rectangle ActionTab(int i) => new(X + 30 + i * (W - 60) / Actions.Length, Y + 111, (W - 60) / Actions.Length - 3, 32);
        private Rectangle MaterialSlot(int i) => new(X + 32 + i * RowWidth / InputCount, Y + 147, RowWidth / InputCount - 3, 46);
        private Rectangle CopySlot(int i) => new(X + 72 + i * (RowWidth - 80) / VisibleCopies, Y + 197, (RowWidth - 80) / VisibleCopies - 3, 41);
        private Rectangle Back => new(X + 32, Y + 197, 36, 41);
        private Rectangle Forward => new(X + RowWidth - 6, Y + 197, 36, 41);

        private bool IsMaterial(int index, Item item)
        {
            if (index > 0 && action != EngineeringAction.Insert)
                return item.ItemId == CarrierId || ReadGamete(item, out var empty) && empty.IsSourceUnrestricted && empty.IsEmpty;
            if (!ReadGamete(item, out var g)) return false;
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

        private bool CanSelectMaterial(int slot, Item item) =>
            chosen.Count < InputCount && item.Stack > chosen.Count(c => c.Slot == slot) && IsMaterial(chosen.Count, item);

        private void LoadCopies(Item item)
        {
            if (!ReadGamete(item, out var g)) return;
            if (action == EngineeringAction.Insert && g.IsEmpty)
                message = "空目标无法为不均衡产物提供正倍性，请选均衡万能供体。";
            if (!NeedsCopies) return;
            foreach (var (id, alleles) in g.Genes)
            for (int i = 0; i < alleles.Count; i++)
            {
                string allele = alleles[i].Id;
                string label = settings.ShowGenotype ? allele : id;
                copies.Add((new(id, i), $"{label} · {i + 1}",
                    action != EngineeringAction.Induce || genetics.CanInduce(id, allele)));
            }
        }

        private bool HandleEngineeringClick(int x, int y)
        {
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
            for (int i = 0; i < Actions.Length; i++)
                Box(b, ActionTab(i), Actions[i], i == (int)action);
            for (int i = 0; i < InputCount; i++)
            {
                string prompt = i == 0 ? "源配子" : action == EngineeringAction.Insert ? "万能供体" : "承载物 " + i;
                var item = chosen.ElementAtOrDefault(i)?.Item;
                Box(b, MaterialSlot(i), item == null ? prompt : item.ItemId == GameteId ? DescribeGamete(item) : item.DisplayName, item != null);
            }
            if (copies.Count == 0)
            {
                Text(b, NeedsCopies ? "选择源配子后，点击要操作的副本" : "产物为万能配子 · 保留原始来源",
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
            var items = Game1.player.Items;
            if (!settings.EnableGeneEngineering || !ReadGamete(chosen[0].Item, out var source)
                || chosen.Where((c, i) => !IsMaterial(i, c.Item)).Any())
                return "工程材料无效，未扣料。";
            if (!EngineeringPlan.TryPlan(action, chosen.Select(c => c.Slot).ToArray(),
                items.Select(i => i?.Stack ?? 0).ToArray(), out var plan))
                return "材料或背包空间不足，未扣料。";
            GameteData? donor = null;
            if (action == EngineeringAction.Insert && !ReadGamete(chosen[1].Item, out donor))
                return "请选择万能供体。";
            if (!new GeneEditingService(genetics).TryEngineer(action, source, selectedCopies, donor, out var products))
                return "副本选择无效，未扣料。";
            var outputs = products.Select(GameteItem).ToArray();
            if (outputs.Length != plan.Outputs.Length || outputs.Any(i => i == null))
                return "无法生成产物，未扣料。";
            if (action == EngineeringAction.Purify && chosen[0].Label is string label)
                outputs[0]!.modData[LabelKey] = label;
            foreach (var (slot, cost) in plan.Costs)
            {
                if (items[slot].Stack == cost) items[slot] = null;
                else items[slot].Stack -= cost;
            }
            for (int i = 0; i < outputs.Length; i++)
                items[plan.Outputs[i]] = outputs[i];
            return Actions[(int)action] + "成功，万能配子位于第 " + string.Join("、", plan.Outputs.Select(i => i + 1)) + " 格。";
        }
    }
}
