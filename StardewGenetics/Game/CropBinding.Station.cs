using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.GameData.BigCraftables;
using StardewValley.Objects;
using StardewValley.TerrainFeatures;
using SObject = StardewValley.Object;

namespace StardewGenetics.Game;

internal static partial class CropBinding
{
    private const string BankTerminalId = "StardewGenetics.Core_GeneBank";
    private const string LabId = "StardewGenetics.Core_GeneLab";
    private const string StationId = "StardewGenetics.Core_BreedingBench";
    private static string Recipe => "388 25 771 10/Home/" + StationId + " 1/true/default/" + L.T("ui.breeding-bench");
    private static string CarrierRecipe => "338 1 766 5 92 2/Home/" + CarrierId + " 1/false/null/" + L.T("ui.gene-carrier");
    private const string StationTexture = "Mods/StardewGenetics.Core/Bench";
    private const string CarrierTexture = "Mods/StardewGenetics.Core/Carrier";
    private const string GameteTexture = "Mods/StardewGenetics.Core/Gamete";
    private const string ReceivedKey = "StardewGenetics.Core/ReceivedBench";
    private const string LabelKey = "StardewGenetics.Core/Label";
    private const string HarvestKey = "StardewGenetics.Core/HarvestedSeed";

    private static void StationAssets(object? sender, AssetRequestedEventArgs e)
    {
        if (e.NameWithoutLocale.IsEquivalentTo(StationTexture + "Bank"))
            e.LoadFrom(CreateBankTerminalTexture, AssetLoadPriority.Exclusive);
        else if (e.NameWithoutLocale.IsEquivalentTo(StationTexture + "Lab"))
            e.LoadFrom(() => CreateStationTexture(true), AssetLoadPriority.Exclusive);
        else if (e.NameWithoutLocale.IsEquivalentTo(StationTexture))
            e.LoadFrom(() => CreateStationTexture(false), AssetLoadPriority.Exclusive);
        else if (e.NameWithoutLocale.IsEquivalentTo(GameteTexture))
            e.LoadFrom(CreateGameteTexture, AssetLoadPriority.Exclusive);
        else if (e.NameWithoutLocale.IsEquivalentTo(CarrierTexture))
            e.LoadFrom(CreateCarrierTexture, AssetLoadPriority.Exclusive);
        else if (e.NameWithoutLocale.IsEquivalentTo("Data/BigCraftables"))
            e.Edit(asset =>
            {
                var data = asset.AsDictionary<string, BigCraftableData>().Data;
                data[BankTerminalId] = new()
                {
                    Name = BankTerminalId, DisplayName = L.T("bank.title"), Description = L.T("bank.terminal-description"),
                    Texture = StationTexture + "Bank", SpriteIndex = 0, CanBePlacedIndoors = true, CanBePlacedOutdoors = true
                };
                data[LabId] = new()
                {
                    Name = LabId, DisplayName = L.T("ui.genetics-bench"), Description = L.T("ui.right-click-to-handle-gametes-edits"),
                    Texture = StationTexture + "Lab", SpriteIndex = 0, CanBePlacedIndoors = true, CanBePlacedOutdoors = true
                };
                data[StationId] = new()
                {
                    Name = StationId, DisplayName = L.T("ui.breeding-bench"), Description = L.T("ui.right-click-to-raise-seedlings-breed"),
                    Texture = StationTexture, SpriteIndex = 0, CanBePlacedIndoors = true, CanBePlacedOutdoors = true
                };
            });
        else if (e.NameWithoutLocale.IsEquivalentTo("Data/CraftingRecipes"))
            e.Edit(asset =>
            {
                var recipes = asset.AsDictionary<string, string>().Data;
                recipes[BankTerminalId] = "388 40 335 2 338 1/Home/" + BankTerminalId + " 1/true/null/" + L.T("bank.title");
                recipes[StationId] = Recipe;
                recipes[LabId] = "388 30 335 2 338 1/Home/" + LabId + " 1/true/null/" + L.T("ui.genetics-bench");
                recipes[CarrierId] = CarrierRecipe;
            });
    }

    // 带软木塞的培养瓶，瓶内为金色细胞。
    private static Texture2D CreateGameteTexture() => PixelTexture(new[]
    {
        ".....kkkkkk.....", ".....khhhck.....", "....kwwwwwak....", "....kkkkkkkk....",
        ".....kw..ak.....", "....kw....ak....", "...kw......ak...", "..kwwaaaaaaaak..",
        "..kwaaattttttk..", "..kwaahhhhtttk..",
        "..kaahwwhhcttk..", "..kaahhhhctttk..",
        "...kttccctttk...", "....kaattttk....", ".....kkkkkk.....", "................"
    }, 16);

    // 银色封口、紫晶外壳和透明培养腔，轮廓与配子瓶分开。
    private static Texture2D CreateCarrierTexture() => PixelTexture(new[]
    {
        ".....kkkkkk.....", "....kswwsspk....", "...kppvvvvppk...", "...kshhhhhhsk...",
        "...kkwppppkkk...", "...kvsw...svk...", "...kvw.....pk...", "...kvw..a..pk...",
        "...kv..awa.pk...", "...kv...a..pk...", "...kvs....spk...", "...kkppppppkk...",
        "...kshhhhhhsk...", "...kppvvvvppk...", "....kssssspk....", ".....kkkkkk....."
    }, 16);

    private static Texture2D CreateBankTerminalTexture() => PixelTexture(new[]
    {
        "..kkkkkkkkkkkk..", "..kssssssssssk..", "..ksttttttttsk..", "..kstggggggtsk..",
        "..kstgGGGGgtsk..", "..ksttttttttsk..", "..kssssssssssk..", "..kkkkkkkkkkkk..",
        ".kssssssssssssk.", ".kswwsssswwsskk.", ".kkkkkkkkkkkkkk.", ".kssssssssssssk.",
        ".ksgggskggggssk.", ".ksgggskggggssk.", ".kkkkkkkkkkkkkk.", ".kssssssssssssk.",
        ".ksgggskggggssk.", ".ksgggskggggssk.", ".kkkkkkkkkkkkkk.", ".kssssssssssssk.",
        ".kssssssssssssk.", ".kkkkkkkkkkkkkk.", "..kk........kk..", "..kk........kk.."
    }, 32);

    private static Texture2D CreateStationTexture(bool lab)
    {
        string[] rows =
        {
            "..........gggg..", "..gggg...gGGGg..", "..gGGGg.gGGgg...", "...ggGGgggg.....",
            ".....gggg..ggg..", "........g.gGGg..", "........gggg....", "........g.......",
            "...kk....g..kk..", "...wk...kkk.wk..", "..kwwk.kccc.kwk.", "..kwak.kccck.kak",
            ".kkaaakkkkkkaakk", "kchkkkhhhhhkkkhk", "khcccccccccccchk", "kccccchhhhccccck",
            "kkkkkkkkkkkkkkkk", "khccccckccccccck", "khcwwcckccwwccck", "kcccccckccccccck",
            "kkkkkkkkkkkkkkkk", ".khk........khk.", ".kck........kck.", ".kck........kck.",
            ".kkkkkkkkkkkkkk.", ".khhhhhhhhhhhck.", ".kkkkkkkkkkkkkk.", ".kck........kck.", ".kkk........kkk."
        };
        if (lab)
        {
            string[] top = { "....kk....kk....", "....pp....pp....", "....ww....ww....",
                "...kwak..kwak...", "..kwvvvk.kaak...", "..kvvvvk.kaak...", "...kkkk..kkkk..." };
            top.CopyTo(rows, 0);
            for (int i = top.Length; i < rows.Length; i++)
                rows[i] = rows[i].Replace('c', 's').Replace('h', 'v');
        }
        return PixelTexture(rows, 32);
    }

    private static Texture2D PixelTexture(string[] rows, int height)
    {
        var pixels = new Color[16 * height];
        for (int y = 0; y < rows.Length; y++)
        for (int x = 0; x < 16; x++)
            pixels[(height - rows.Length + y) * 16 + x] = rows[y][x] switch
            {
                'p' => new Color(86, 53, 132), 'v' => new Color(173, 112, 222),
                's' => new Color(192, 213, 234),
                'k' => new Color(75, 42, 34), 'c' => new Color(169, 92, 51),
                'h' => new Color(246, 174, 85), 'w' => new Color(255, 244, 184),
                'a' => new Color(76, 195, 193), 'g' => new Color(45, 109, 65),
                'G' => new Color(149, 211, 72), 't' => new Color(36, 122, 146), _ => Color.Transparent
            };
        var texture = new Texture2D(Game1.graphics.GraphicsDevice, 16, height);
        texture.SetData(pixels);
        return texture;
    }

    // 旧版无条件发放配方。暂存制作次数，重新解锁时恢复，不动已有物品。
    private static void SyncEngineeringRecipes(ResearchProgress? research)
    {
        if (research == null) return;
        var player = Game1.player;
        bool unlocked = research.EngineeringRecipesUnlocked;
        foreach (string id in new[] { LabId, CarrierId })
        {
            string key = "StardewGenetics.Core/Crafted/" + id;
            bool known = player.craftingRecipes.TryGetValue(id, out int count);
            if (!unlocked && known)
            {
                if (count > 0) player.modData[key] = count.ToString();
                player.craftingRecipes.Remove(id);
            }
            else if (unlocked && !known)
            {
                int previous = player.modData.TryGetValue(key, out string raw) && int.TryParse(raw, out int saved)
                    ? Math.Max(0, saved) : 0;
                player.craftingRecipes.Add(id, previous);
                player.modData.Remove(key);
            }
        }
    }

    private static void EnterSave()
    {
        var player = Game1.player;
        if (!player.craftingRecipes.ContainsKey(BankTerminalId))
            player.craftingRecipes.Add(BankTerminalId, 0);
        if (!player.craftingRecipes.ContainsKey(StationId))
            player.craftingRecipes.Add(StationId, 0);
        GiveStation();
        if (!Context.IsMainPlayer)
        {
            foreach (var item in player.Items) BindItem(item, fromSave: true);
            return;
        }
        // 仅补齐缺失数据，旧母株不重算周期或提前抽取成熟结果。
        Utility.ForEachItem(item =>
        {
            BindItem(item, fromSave: true);
            if (item is IndoorPot pot)
                BindExisting(pot.hoeDirt.Value?.crop);
            return true;
        });
        Utility.ForEachLocation(location =>
        {
            foreach (var dirt in location.terrainFeatures.Values.OfType<HoeDirt>())
                BindExisting(dirt.crop);
            return true;
        });
    }

    private static void BindExisting(Crop? crop)
    {
        if (crop == null || !TryGetSeedId(crop, out var id)) return;
        if (!crop.modData.TryGetValue(GenomeKey, out var data))
            crop.modData[GenomeKey] = binding.Initial(id);
        else if (crop.modData.ContainsKey(FamilyKey) || !binding.TryDecode(data, out _)) return;
        CropFamily(crop);
    }

    private static void GiveStation()
    {
        var player = Game1.player;
        if (player.modData.ContainsKey(ReceivedKey))
            return;
        for (int i = 0; i < player.Items.Count; i++)
        {
            if (player.Items[i] != null)
                continue;
            var station = ItemRegistry.Create("(BC)" + StationId, allowNull: true);
            if (station == null)
                return;
            player.Items[i] = station;
            player.modData[ReceivedKey] = "1";
            log.Log(L.T("ui.breeding-bench-placed-in-slot-place", i + 1), LogLevel.Info);
            return;
        }
        log.LogOnce(L.T("ui.inventory-full-free-a-slot-for"), LogLevel.Info);
    }

    [HarmonyPatch(typeof(SObject), nameof(SObject.checkForAction), typeof(Farmer), typeof(bool))]
    private static class StationPatch
    {
        private static bool Prefix(SObject __instance, Farmer __0, bool __1, ref bool __result)
        {
            if (!__instance.bigCraftable.Value || __instance.ItemId is not (StationId or LabId or BankTerminalId))
                return true;
            __result = true;
            if (!__1 && __0.IsLocalPlayer && Game1.activeClickableMenu == null)
            {
                if (__instance.ItemId == BankTerminalId)
                {
                    if (Context.IsMainPlayer) Game1.activeClickableMenu = new GeneBankMenu();
                    else Game1.showRedMessage(L.T("bank.host-only"));
                }
                else OpenBreeding(__instance);
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(SObject), nameof(SObject.DisplayName), MethodType.Getter)]
    private static class LabelPatch
    {
        private static void Postfix(SObject __instance, ref string __result)
        {
            if (__instance.ItemId == SeedlingId && ReadSeedling(__instance, out var plant))
                __result += $"（{ItemRegistry.GetData("(O)" + plant.SourceId)?.DisplayName ?? plant.SourceId}）";
            if (__instance.ItemId != AbnormalId && __instance.modData.TryGetValue(LabelKey, out string label))
                __result = $"{label}（{__result}）";
        }
    }
}
