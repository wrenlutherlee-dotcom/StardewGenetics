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
    private const string StationId = "StardewGenetics.Core_BreedingBench";
    private const string Recipe = "388 25 771 10/Home/" + StationId + " 1/true/default/育种工作台";
    private const string CarrierRecipe = "338 1 766 5 92 2/Home/" + CarrierId + " 1/false/default/基因承载物";
    private const string StationTexture = "Mods/StardewGenetics.Core/Bench";
    private const string CarrierTexture = "Mods/StardewGenetics.Core/Carrier";
    private const string GameteTexture = "Mods/StardewGenetics.Core/Gamete";
    private const string ReceivedKey = "StardewGenetics.Core/ReceivedBench";
    private const string LabelKey = "StardewGenetics.Core/Label";
    private const string HarvestKey = "StardewGenetics.Core/HarvestedSeed";

    private static void StationAssets(object? sender, AssetRequestedEventArgs e)
    {
        if (e.NameWithoutLocale.IsEquivalentTo(StationTexture))
            e.LoadFrom(CreateStationTexture, AssetLoadPriority.Exclusive);
        else if (e.NameWithoutLocale.IsEquivalentTo(GameteTexture))
            e.LoadFrom(CreateGameteTexture, AssetLoadPriority.Exclusive);
        else if (e.NameWithoutLocale.IsEquivalentTo(CarrierTexture))
            e.LoadFrom(CreateCarrierTexture, AssetLoadPriority.Exclusive);
        else if (e.NameWithoutLocale.IsEquivalentTo("Data/BigCraftables"))
            e.Edit(asset => asset.AsDictionary<string, BigCraftableData>().Data[StationId] = new()
            {
                Name = StationId, DisplayName = "育种工作台", Description = "放置后右键使用。提取配子、组合种子、命名或查阅遗传图鉴。",
                Texture = StationTexture, SpriteIndex = 0, CanBePlacedIndoors = true, CanBePlacedOutdoors = true
            });
        else if (e.NameWithoutLocale.IsEquivalentTo("Data/CraftingRecipes"))
            e.Edit(asset =>
            {
                var recipes = asset.AsDictionary<string, string>().Data;
                recipes[StationId] = Recipe;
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

    private static Texture2D CreateStationTexture()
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

    private static void EnterSave()
    {
        var player = Game1.player;
        if (!player.craftingRecipes.ContainsKey(StationId))
            player.craftingRecipes.Add(StationId, 0);
        if (!player.craftingRecipes.ContainsKey(CarrierId))
            player.craftingRecipes.Add(CarrierId, 0);
        GiveStation();
        if (!Context.IsMainPlayer)
        {
            BindSeeds(player.Items);
            return;
        }
        // 仅补齐缺失数据，旧母株不重算周期或提前抽取成熟结果。
        Utility.ForEachItem(item =>
        {
            BindSeed(item);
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
        if (crop != null && TryGetSeedId(crop, out var id) && !crop.modData.ContainsKey(GenomeKey))
            crop.modData[GenomeKey] = binding.Initial(id);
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
            log.Log($"育种工作台已放入背包第 {i + 1} 格。放置后右键打开。", LogLevel.Info);
            return;
        }
        log.LogOnce("背包已满，腾出空格后会补发育种工作台。", LogLevel.Info);
    }

    [HarmonyPatch(typeof(SObject), nameof(SObject.checkForAction), typeof(Farmer), typeof(bool))]
    private static class StationPatch
    {
        private static bool Prefix(SObject __instance, Farmer __0, bool __1, ref bool __result)
        {
            if (!__instance.bigCraftable.Value || __instance.ItemId != StationId)
                return true;
            __result = true;
            if (!__1 && __0.IsLocalPlayer && Game1.activeClickableMenu == null)
                OpenBreeding(false, __instance);
            return false;
        }
    }

    [HarmonyPatch(typeof(SObject), nameof(SObject.DisplayName), MethodType.Getter)]
    private static class LabelPatch
    {
        private static void Postfix(SObject __instance, ref string __result)
        {
            if (__instance.ItemId != AbnormalId && __instance.modData.TryGetValue(LabelKey, out string label))
                __result = $"{label}（{__result}）";
        }
    }
}
