using StardewGenetics.Core;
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
                objects.Add(SeedlingId, Material(SeedlingId, L.T("ui.experimental-seedling"), L.T("ui.self-or-cross-at-a-breeding"), 831));
                var gamete = Material(GameteId, L.T("ui.gamete"), L.T("ui.pair-or-rename-at-a-genetics"), 0);
                gamete.Texture = GameteTexture;
                objects.Add(GameteId, gamete);
                var carrier = Material(CarrierId, L.T("ui.gene-carrier"), L.T("ui.used-in-genetic-engineering-cannot-be"), 0);
                carrier.Texture = CarrierTexture;
                objects.Add(CarrierId, carrier);
                objects.Add(AbnormalId, Material(AbnormalId, L.T("ui.abnormal-seed"), L.T("ui.cannot-be-planted-or-bred"), 770));
            });
        };
        mod.Helper.ConsoleCommands.Add("sg_carrier", L.T("ui.debug-receive-one-gene-carrier"), (_, _) =>
        {
            if (Context.IsPlayerFree && settings.EnableGeneEngineering)
                Game1.player.addItemByMenuIfNecessary(ItemRegistry.Create("(O)" + CarrierId));
        });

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
        if (!debug && !settings.ShowGenotype) return "";
        if (!ReadGamete(item, out var g))
            return L.T("ui.missing-damaged-or-incompatible-gamete-data");
        if (!debug && !settings.Visible(GeneticInfo.GameteComposition,ViewLevel)) return display.Describe(g,ViewLevel);
        string genes = debug ? string.Join(" ",g.Genes.Select(p => string.Join("/",p.Value.Select(a => a.Id)))) : display.Describe(g,ViewLevel);
        string source = ItemRegistry.GetData("(O)" + g.SourceId)?.DisplayName ?? g.SourceId;
        if (!debug && (!settings.Visible(GeneticInfo.Ploidy,ViewLevel) || !settings.Visible(GeneticInfo.CompatibilityDetails,ViewLevel))) return $"{source} · {genes}";
        string state = g.IsEmpty ? L.T("ui.empty") : !g.IsBalanced ? L.T("ui.unbalanced") : genetics.ValidateGamete(g) ? L.T("ui.normal") : L.T("ui.abnormal");
        return L.T(debug ? "ui.x" : "ui.gamete-heading", source, g.Ploidy, (g.IsSourceUnrestricted ? L.T("ui.universal") : L.T("ui.standard")), state, genes);
    }

    private static bool ReadHarvest(Item item, out GenomeData parent)
    {
        parent = null!;
        return item is StardewValley.Object && item.ItemId != AbnormalId && (!IsSeed(item) || item.modData.ContainsKey(HarvestKey))
            && item.modData.TryGetValue(GenomeKey, out var text) && binding.TryDecode(text, out parent)
            && genetics.CanSeedGerminate(parent) && Crop.TryGetData(parent.SourceId, out var crop)
            && (item.ItemId == crop.HarvestItemId || item.QualifiedItemId == crop.HarvestItemId);
    }

    private static GeneticsConfig guideConfig = null!;

    private static void OpenBreeding(StardewValley.Object station)
    {
        if (Context.IsWorldReady && Game1.activeClickableMenu == null)
            Game1.activeClickableMenu = new BenchMenu(station);
    }

    private static bool CanRename(Item item) => item.ItemId != AbnormalId &&
        (ReadGamete(item, out _) || IsSeed(item) && item.modData.TryGetValue(GenomeKey, out var data)
            && binding.CanPlant(item.ItemId, data));

    private static string Rename(Item item, string text)
    {
        if (!CanRename(item))
            return L.T("ui.only-gametes-and-viable-seeds-can");
        if (!BreedingSlots.TryLabel(text, out string name))
            return L.T("ui.use-at-most-16-characters-without");
        item.modData.TryGetValue(LabelKey, out string current);
        if ((current ?? "") == name) return L.T("ui.name-unchanged");
        string source = FamilyOf(item);
        if (name.Length == 0)
            item.modData.Remove(LabelKey);
        else
            item.modData[LabelKey] = name;
        Link(item, "改名", source);
        return L.T("ui.stack-renamed-to", item.DisplayName);
    }

    private static Item? GameteItem(GameteData gamete)
    {
        var item = ItemRegistry.Create("(O)" + GameteId, allowNull: true);
        if (item != null)
            item.modData[GameteKey] = gametes.Encode(gamete);
        return item;
    }

    private static int[] Backpack()
    {
        var items = Game1.player.Items;
        return BreedingSlots.Snapshot(Game1.player.MaxItems, items.Count, i => items[i]?.Stack);
    }

    // 在副本上完成所有合堆（包括家系合并），不向真实背包提交部分产物。
    private static string? Deliver(Dictionary<int,int> costs, IReadOnlyList<Item> products, List<int> quantities,
        Action link, out int[] targets)
    {
        targets = Array.Empty<int>();
        var items = Game1.player.Items;
        var stacks = Backpack();
        if (costs.Any(p => p.Key >= stacks.Length || stacks[p.Key] < p.Value))
            return L.T("ui.materials-changed-select-again");
        int Capacity(int group, int slot)
        {
            if (slot < 0) return Math.Max(1, products[group].maximumStackSize());
            var stack = items[slot];
            return stack.canStackWith(products[group]) ? stack.maximumStackSize() - (stacks[slot] - costs.GetValueOrDefault(slot)) : 0;
        }
        if (!BreedingSlots.TryPlace(stacks, costs, quantities, Capacity, out var plan, mergeRemainders: true))
            return L.T("ui.not-enough-room-free-slots-or");
        var staged = new Dictionary<int,Item>();
        foreach (var (group, slot, count, merge) in plan)
        {
            var piece = products[group].getOne();
            piece.Stack = count;
            if (piece.Stack != count) return L.T("ui.output-failed-nothing-consumed");
            if (merge)
            {
                var copy = items[slot].getOne();
                int left = stacks[slot] - costs.GetValueOrDefault(slot);
                copy.Stack = left;
                if (copy.addToStack(piece) != 0 || copy.Stack != left + count)
                    return L.T("ui.output-failed-nothing-consumed");
                piece = copy;
            }
            staged.Add(slot, piece);
        }
        // 数量校验通过后才创建家系节点。按最终归档来源更新试合堆结果。
        link();
        foreach (var (group,slot,count,merge) in plan)
        {
            var item = staged[slot];
            SetLine(item,Line(merge ? items[slot] : products[group]));
            if (merge) MergeOrigin(item,products[group],item.Stack-count);
        }
        targets = staged.Keys.ToArray();
        int last = targets.DefaultIfEmpty(-1).Max();
        while (items.Count <= last) items.Add(null);
        foreach (var (slot, count) in costs)
            if (stacks[slot] == count) items[slot] = null;
            else items[slot].Stack -= count;
        foreach (var (slot, item) in staged) items[slot] = item;
        return null;
    }

    private static string Breed(string? stationId, int slot, Item first, int? second, Item? other, Page mode, int times,
        ResearchProgress research, Action<string> record, Action<string?, string> discover)
    {
        bool separate = mode == Page.Separate;
        bool nursery = mode == Page.Nursery;
        bool traditional = mode is Page.Self or Page.Cross;
        if (stationId != (traditional || nursery ? StationId : LabId)) return L.T("ui.use-the-correct-workbench");
        int cost = mode == Page.Self ? settings.SelfUnits : 1;
        int level = settings.Required(separate ? "Split" : mode.ToString());
        if (!research.Unlocked(separate ? "Split" : mode.ToString(),settings)) return L.T("ui.requires-research-level", level);
        if ((mode is Page.Cross or Page.Combine) != (other != null) || (other != null) != second.HasValue)
            return L.T("ui.select-materials-again");
        if (separate && !research.CanSplit(settings)) return L.T("ui.parent-separation-requires-the-breeder-profession");
        var items = Game1.player.Items;
        if (times < 1 || slot < 0 || slot >= items.Count || !ReferenceEquals(items[slot], first) ||
            second is int index && (index < 0 || index >= items.Count || !ReferenceEquals(items[index], other)) ||
            times > first.Stack / cost || times > BreedingSlots.BatchCount(first.Stack, other?.Stack, slot == second))
            return L.T("ui.materials-changed-select-again");

        long fee = nursery ? settings.NurseryTotal(times) : 0;
        bool twice = !separate && other == null && research.Specialty == "双份取样";
        var findings = new Dictionary<string, string>();
        var groups = new Dictionary<(string Id, string Data), int>();
        int abnormal = 0;
        var reasons = new HashSet<string>();
        void Add(string id, string data) => groups[(id, data)] = groups.GetValueOrDefault((id, data)) + 1;
        int empty = 0, failed = 0;
        bool segregated = false;
        if (nursery)
        {
            if (!ReadHarvest(first, out var plant) || genetics.IsAsexual(plant.SourceId)) return L.T("ui.nursery-produce-only");
            if (fee > Game1.player.Money) return L.T("ui.nursery-short", fee, Game1.player.Money);
            groups[(SeedlingId, binding.Encode(plant))] = times;
        }
        else if (traditional)
        {
            if (slot == second || !ReadSeedling(first, out var p) || !ReadSeedling(other ?? first, out var q)
                || !genetics.CanBreed(p, q) || !Crop.TryGetData(p.SourceId, out _))
                return L.T("ui.incompatible-parents-nothing-consumed");
            for (int i = 0; i < times; i++)
            {
                var result = genetics.TryBreed(p, q, out var seed);
                if (result == BreedingResult.NoGamete) { empty++; continue; }
                if (seed == null) { failed++; continue; }
                if (mode == Page.Self && result == BreedingResult.Viable && seed.Ploidy == p.Ploidy &&
                    p.Genes.Any(pair => seed.Genes.TryGetValue(pair.Key, out var gene) &&
                        !gene.Alleles.Select(v => v.Id).OrderBy(v => v).SequenceEqual(pair.Value.Alleles.Select(v => v.Id).OrderBy(v => v))))
                    segregated = true;
                if (result == BreedingResult.Nonviable)
                {
                    abnormal++;
                    if (settings.CanDiagnose(research.Level)) reasons.Add(display.SeedFailure(seed));
                }
                Add(result == BreedingResult.Viable ? seed.SourceId : AbnormalId, binding.Encode(seed));
            }
        }
        else if (other == null && ReadHarvest(first, out var parent) && !genetics.IsAsexual(parent.SourceId))
        {
            for (int i = 0; i < times; i++)
            {
                if (separate)
                {
                    foreach (var g in genetics.ExtractGametesSegregation(parent))
                        Add(GameteId, gametes.Encode(g));
                    continue;
                }
                for (int n = 0; n < (twice ? 2 : 1); n++)
                {
                    var sample = genetics.ExtractGamete(parent);
                    if (research.Level >= settings.Required("Ploidy") && GeneticDiscovery.Extraction(parent.Ploidy, sample.Ploidy) is string id)
                        findings.TryAdd(id, L.T("ui.parent-x-gamete-x", first.DisplayName, parent.Ploidy, sample.Ploidy));
                    Add(GameteId, gametes.Encode(sample));
                }
            }
        }
        else if (other != null && ReadGamete(first, out var a) && ReadGamete(other, out var b))
        {
            if (!research.CanPair(a, b, settings)) return settings.Visible(GeneticInfo.CompatibilityDetails,research.Level)
                ? L.T("ui.cross-source-pairing-requires-research-level",settings.Required("Universal")) : L.T("ui.info-incompatible");
            string? discovery = GeneticDiscovery.Combination(genetics, a, b);
            for (int i = 0; i < times; i++)
            {
                if (!genetics.TryCombineGametes(a, b, out var child) || !Crop.TryGetData(child.SourceId, out _))
                    return L.T("ui.incompatible-gametes-or-unknown-source-nothing");
                bool viable = genetics.CanSeedGerminate(child);
                if (!viable)
                {
                    abnormal++;
                    if (settings.CanDiagnose(research.Level)) reasons.Add(display.SeedFailure(child));
                }
                if (research.Level >= settings.Required("Ploidy") && discovery != null && i == 0)
                    findings.Add(discovery, L.T("ui.gametes-x-and-x-x", a.Ploidy, b.Ploidy, child.Ploidy, (viable ? L.T("ui.viable") : L.T("ui.abnormal-seed"))));
                Add(viable ? child.SourceId : AbnormalId, binding.Encode(child));
            }
        }
        else return L.T("ui.invalid-materials-nothing-consumed");

        // 每组只创建一个原型。确认全部放得下后才写家系、扣料和记录科研成果。
        var products = new List<Item>();
        var quantities = new List<int>();
        foreach (var ((id, data), count) in groups)
        {
            var item = ItemRegistry.Create("(O)" + id, allowNull: true);
            if (item == null) return L.T("ui.could-not-create-output-nothing-consumed");
            item.modData[id == GameteId ? GameteKey : GenomeKey] = data;
            if (id != GameteId) item.modData[OriginKey] = "fixed";
            if (nursery)
            {
                if (Protected(first)) item.modData[ProtectionKey] = "1";
                SetLine(item, Line(first));
            }
            products.Add(item);
            quantities.Add(count);
        }
        var costs = new Dictionary<int,int> { [slot] = times * cost };
        if (second is int j) costs[j] = costs.GetValueOrDefault(j) + times;
        string method = traditional ? mode == Page.Self ? "自交" : "杂交" : other != null ? "组合" : separate ? "完整分离" : "独立提取";
        if (!nursery)
        {
            string left = StackLine(first) ?? FamilyStack.Unknown;
            string[] planned = other == null && !traditional ? new[]{left} : new[]{left,StackLine(other ?? first) ?? FamilyStack.Unknown};
            foreach (var product in products) PreviewLine(product,method,planned);
        }
        string? error = Deliver(costs, products, quantities, () =>
        {
            string[] parents = other == null && !traditional ? new[] { FamilyOf(first) } : new[] { FamilyOf(first), FamilyOf(other ?? first) };
            foreach (var product in products)
                if (nursery) SetLine(product, parents[0]);
                else Link(product, method, parents);
        }, out var targets);
        if (error != null) return error;
        if (nursery) Game1.player.Money -= (int)fee;
        if (nursery) return L.T("ui.nursery-raised", times, fee);
        foreach (var (id, evidence) in findings) discover(id, evidence);
        if (traditional)
        {
            int success = times - empty - failed - abnormal;
            research.Offspring += success + abnormal;
            research.Nonviable += abnormal;
            if (success > 0) record(mode.ToString());
            if (segregated && research.Level >= settings.Required("Statistics")) record("Segregation");
            if (success + abnormal > 0) SaveResearch(research);
            return L.T("ui.viable-no-gamete-failed-fertilization-nonviable", L.Label(method), times, success, empty, failed, abnormal) + string.Join(" / ", reasons);
        }
        if (other == null && research.Level >= settings.Required("Ploidy") && products.Any(item =>
            ReadGamete(item, out var sample) && !genetics.ValidateGamete(sample))) record("Abnormal");
        if (other == null) record(separate ? "Split" : "Extract");
        else if (abnormal < times) record("Combine");
        string where = times == 1 ? L.T("ui.slot", string.Join("、", targets.Select(p => p + 1))) : "";
        if (other != null)
            return where + L.T("ui.paired-times-viable-abnormal", times, times - abnormal, abnormal) +
                (abnormal == 0 ? "" : string.Join(" / ", reasons));
        int unusual = products.Select((item, i) => ReadGamete(item, out var g) && !genetics.ValidateGamete(g)
            ? quantities[i] : 0).Sum();
        return where + L.T("ui.yielded-gametes", (twice ? L.T("ui.double-sampling") : L.Label(method)), times, quantities.Sum()) +
            (unusual > 0 && settings.CanDiagnose(research.Level) ? L.T("ui.abnormal-gametes-try-complementary-pairing", unusual) : "");
    }
}
