using StardewGenetics.Core.Data;
using StardewGenetics.Persistence;
using StardewModdingAPI;
using StardewValley;
using StardewValley.GameData.Objects;

namespace StardewGenetics.Game;

internal static partial class CropBinding
{
    private const string CarrierId = "StardewGenetics.Core_Carrier";
    private const string GameteId = "StardewGenetics.Core_Gamete";
    private const string AbnormalId = "StardewGenetics.Core_AbnormalSeed";
    private const string GameteKey = "StardewGenetics.Core/Gamete";
    private static GameteBinding gametes = null!;

    private static void RegisterBreeding(ModEntry mod)
    {
        mod.Helper.Events.Content.AssetRequested += (_, e) =>
        {
            if (!e.NameWithoutLocale.IsEquivalentTo("Data/Objects"))
                return;
            e.Edit(asset =>
            {
                var objects = asset.AsDictionary<string, ObjectData>().Data;
                var gamete = Material(GameteId, "配子", "在育种工作台组合或改名。同源或一方万能时，可按副本互补组合。", 0);
                gamete.Texture = GameteTexture;
                objects.Add(GameteId, gamete);
                var carrier = Material(CarrierId, "基因承载物", "基因工程专用耗材，不能直接组合成种子。", 0);
                carrier.Texture = CarrierTexture;
                objects.Add(CarrierId, carrier);
                objects.Add(AbnormalId, Material(AbnormalId, "异常种子", "无法种植或用于育种。", 770));
            });
        };
        mod.Helper.ConsoleCommands.Add("sg_carrier", "测试用：领取一件基因承载物。", (_, _) =>
        {
            if (Context.IsPlayerFree && settings.EnableGeneEngineering)
                Game1.player.addItemByMenuIfNecessary(ItemRegistry.Create("(O)" + CarrierId));
        });
        mod.Helper.ConsoleCommands.Add("sg_breed", "打开育种工作台。", (_, _) => OpenBreeding(false));
        mod.Helper.ConsoleCommands.Add("sg_guide", "打开工作台图鉴。", (_, _) => OpenBreeding(true));
        mod.Helper.Events.Input.ButtonPressed += (_, e) =>
        {
            if (e.Button is SButton.F8 or SButton.F9 && !mod.Helper.Input.IsSuppressed(e.Button))
                OpenBreeding(e.Button == SButton.F9);
        };
    }

    private static ObjectData Material(string id, string name, string description, int sprite) => new()
    {
        Name = id, DisplayName = name, Description = description, SpriteIndex = sprite,
        Type = "Basic", Category = 0, Price = 0, Edibility = -300, CanBeGivenAsGift = false
    };

    private static bool ReadGamete(Item item, out GameteData gamete)
    {
        gamete = null!;
        return item.ItemId == GameteId && item.modData.TryGetValue(GameteKey, out var raw)
            && gametes.TryDecode(raw, out gamete);
    }

    private static string DescribeGamete(Item item, bool debug = false)
    {
        if (!ReadGamete(item, out var g))
            return "配子数据缺失、损坏或结构不兼容。";
        string genes = settings.ShowGenotype || debug
            ? string.Join(" ", g.Genes.Select(p => string.Join("/", p.Value.Select(a => a.Id)))) : "";
        string source = ItemRegistry.GetData("(O)" + g.SourceId)?.DisplayName ?? g.SourceId;
        string state = g.IsEmpty ? "空" : !g.IsBalanced ? "不均衡" : genetics.ValidateGamete(g) ? "正常" : "异常";
        return $"{source} · {g.Ploidy} 倍 · {(g.IsSourceUnrestricted ? "万能" : "普通")} · {state} {genes}";
    }

    private static bool ReadHarvest(Item item, out GenomeData parent)
    {
        parent = null!;
        return item is StardewValley.Object && item.ItemId != AbnormalId && (!IsSeed(item) || item.modData.ContainsKey(HarvestKey))
            && item.modData.TryGetValue(GenomeKey, out var text) && binding.TryDecode(text, out parent)
            && genetics.CanSeedGerminate(parent) && Crop.TryGetData(parent.SourceId, out var crop)
            && (item.ItemId == crop.HarvestItemId || item.QualifiedItemId == crop.HarvestItemId);
    }

    private static GeneticDisplay.Chapter[] guidePages = Array.Empty<GeneticDisplay.Chapter>();

    private static void OpenBreeding(bool guide, StardewValley.Object? station = null)
    {
        if (Context.IsWorldReady && Game1.activeClickableMenu == null && (station != null || Context.IsPlayerFree))
            Game1.activeClickableMenu = new BenchMenu(guide, station);
    }

    private static bool CanRename(Item item) => item.ItemId != AbnormalId &&
        (ReadGamete(item, out _) || IsSeed(item) && item.modData.TryGetValue(GenomeKey, out var data)
            && binding.CanPlant(item.ItemId, data));

    private static string Rename(Item item, string text)
    {
        if (!CanRename(item))
            return "仅配子与可种植的普通种子可以改名。";
        if (!BreedingSlots.TryLabel(text, out string name))
            return "名称限 16 字，请移除换行和特殊标记。";
        if (name.Length == 0)
            item.modData.Remove(LabelKey);
        else
            item.modData[LabelKey] = name;
        return $"已更新整堆名称：{item.DisplayName}";
    }

    private static Item? GameteItem(GameteData gamete)
    {
        var item = ItemRegistry.Create("(O)" + GameteId, allowNull: true);
        if (item != null)
            item.modData[GameteKey] = gametes.Encode(gamete);
        return item;
    }

    private static string Breed(int slot, Item first, int? second, Item? other, bool separate)
    {
        var items = Game1.player.Items;
        var stacks = items.Select(i => i?.Stack ?? 0).ToArray();
        int extra = -1;
        BreedingSlots plan = default;
        bool space = separate
            ? settings.EnableGeneEngineering && BreedingSlots.TrySeparate(stacks, slot, out plan, out extra)
            : BreedingSlots.TryPlan(stacks, slot, second, out plan);
        if (!space || !ReferenceEquals(items[slot], first) || second is int index && !ReferenceEquals(items[index], other))
            return "背包已变化或空间不足，未消耗材料。";

        Item? output;
        Item? partner = null;
        if (other == null && ReadHarvest(first, out var parent))
        {
            if (separate)
            {
                var pair = genetics.ExtractGametesSegregation(parent);
                output = GameteItem(pair[0]);
                partner = GameteItem(pair[1]);
            }
            else
                output = GameteItem(genetics.ExtractGamete(parent));
        }
        else if (other != null && ReadGamete(first, out var a) && ReadGamete(other, out var b)
            && genetics.TryCombineGametes(a, b, out var child) && Crop.TryGetData(child.SourceId, out _))
        {
            string id = genetics.CanSeedGerminate(child) ? child.SourceId : AbnormalId;
            output = ItemRegistry.Create("(O)" + id, allowNull: true);
            if (output != null)
            {
                output.modData[GenomeKey] = binding.Encode(child);
                output.modData[OriginKey] = "fixed";
            }
        }
        else
            return "遗传材料无效或不兼容，未消耗材料。";
        if (output == null || separate && partner == null)
            return "无法创建产物，未消耗材料。";

        // 产物全部编码完成后才提交。直接覆盖耗尽的材料格，避免出现零数量物品。
        if (slot != plan.Output)
            first.Stack -= plan.FirstCost;
        if (second is int j && plan.SecondCost > 0 && j != plan.Output)
        {
            if (other!.Stack == plan.SecondCost)
                items[j] = null;
            else
                other.Stack -= plan.SecondCost;
        }
        items[plan.Output] = output;
        if (partner != null)
        {
            items[extra] = partner;
            return $"完整分离成功，两枚配子位于第 {plan.Output + 1}、{extra + 1} 格。";
        }
        string info = output.ItemId == AbnormalId ? "，无法种植" :
            ReadGamete(output, out var g) && !genetics.ValidateGamete(g) ? "（自然倍性异常，可尝试互补）" : "";
        return $"第 {plan.Output + 1} 格获得{output.DisplayName}{info}。";
    }
}
