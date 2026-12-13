using Microsoft.Xna.Framework;
using StardewGenetics.Core;
using StardewGenetics.Persistence;
using StardewValley;
using StardewValley.Characters;
using StardewModdingAPI;
using StardewValley.Objects;
using StardewValley.TerrainFeatures;

namespace StardewGenetics.Game;

internal static partial class CropBinding
{
    private const string PollinationKey = "StardewGenetics.Core/Pollination";

    private static Crop? Plant(GameLocation map, Vector2 tile) =>
        map.terrainFeatures.TryGetValue(tile, out var feature) && feature is HoeDirt dirt ? dirt.crop :
        map.objects.TryGetValue(tile, out var obj) && obj is IndoorPot pot ? pot.hoeDirt.Value?.crop : null;

    private static IEnumerable<Vector2> Around(Vector2 tile, int radius)
    {
        int r = Math.Clamp(radius, 0, 16);
        for (int i = -r; i <= r; i++)
            for (int j = -r; j <= r; j++)
                if (i*i + j*j <= r*r) yield return tile + new Vector2(i, j);
    }

    private static PollinationRule? Window(Crop? plant)
    {
        if (plant == null || plant.dead.Value || plant.phaseDays.Count == 0 || !TryGetSeedId(plant, out string source) || genetics.IsAsexual(source)) return null;
        var rule = settings.NaturalRule(source);
        return rule?.InWindow(plant.fullyGrown.Value, plant.phaseDays.Count - 1 - plant.currentPhase.Value,
            plant.dayOfCurrentPhase.Value) == true ? rule : null;
    }

    private static void Fertilize(Crop plant, Crop? pollen, string method)
    {
        plant.modData.TryGetValue(PollinationKey, out string existing);
        plant.modData[PollinationKey] = Pollination.Resolve(existing, () =>
        {
            if (pollen == null || Window(plant)?.Accepts(Window(pollen), ReferenceEquals(plant, pollen)) != true ||
                !TryGetMother(plant, out var a) || !TryGetMother(pollen, out var b))
                return new(1, method, "", "", null, null);
            return Pollination.Capture(genetics, binding, method, a, CropFamily(plant), b, CropFamily(pollen));
        });
    }

    private static void Natural(GameLocation map, Vector2 tile, Crop plant)
    {
        if (plant.modData.ContainsKey(PollinationKey) || !IsRipe(plant) || Window(plant) is not { } rule ||
            !TryGetMother(plant, out var a)) return;
        Crop? pollen = null;
        if (Game1.random.NextDouble() < rule.Rate(map.IsGreenhouse, map.IsOutdoors && map.IsRainingHere(), map.GetSeason().ToString()))
        {
            int donors = 0;
            foreach (var (x, y) in rule.Candidates())
            {
                if (x == 0 && y == 0) continue;
                if (Plant(map, tile + new Vector2(x, y)) is { } donor && rule.Accepts(Window(donor), ReferenceEquals(plant, donor)) &&
                    TryGetMother(donor, out var b) && genetics.CanBreed(a, b) && Game1.random.Next(++donors) == 0)
                    pollen = donor;
            }
            bool hive = donors > 0 && Around(tile, rule.HiveRadius).Any(t =>
                map.objects.TryGetValue(t, out var o) && o.QualifiedItemId == "(BC)10");
            if (rule.Self && Game1.random.NextDouble() >= rule.CrossProbability(donors, hive)) pollen = plant;
        }
        Fertilize(plant, pollen, plant == pollen ? "自然自交" : "自然异交");
    }

    private static void RegisterPollination(ModEntry mod)
    {
        RegisterSeedlings(mod);
        mod.Helper.Events.GameLoop.DayStarted += (_, _) =>
        {
            if (!Context.IsMainPlayer || (LoadResearch(Game1.player)?.Level ?? 0) < settings.Required("Natural")) return;
            Utility.ForEachLocation(map =>
            {
                foreach (var pair in map.terrainFeatures.Pairs)
                    if (pair.Value is HoeDirt { crop: { } plant }) Natural(map, pair.Key, plant);
                foreach (var pair in map.objects.Pairs)
                    if (pair.Value is IndoorPot pot && pot.hoeDirt.Value?.crop is { } crop) Natural(map, pair.Key, crop);
                return true;
            });
        };
    }

    private static void DeliverSeed(Crop crop, int x, int y, JunimoHarvester? junimo)
    {
        // 催熟后立即收获的作物没有经历成熟日的 DayStarted。
        if (Context.IsMainPlayer && !crop.modData.ContainsKey(PollinationKey) && crop.currentLocation is { } map &&
            ViewLevel >= settings.Required("Natural")) Natural(map, new Vector2(x, y), crop);
        if (!crop.modData.TryGetValue(PollinationKey, out string raw) || Pollination.Read(raw) is not { } state) return;
        crop.modData.Remove(PollinationKey);
        if (state.Result is not (BreedingResult.Viable or BreedingResult.Nonviable) ||
            state.Seed == null || !binding.TryDecode(state.Seed, out var genome)) return;
        bool viable = state.Result == BreedingResult.Viable;
        var seed = ItemRegistry.Create("(O)" + (viable ? genome.SourceId : AbnormalId));
        seed.modData[GenomeKey] = state.Seed;
        seed.modData[OriginKey] = "fixed";
        Link(seed, state.Method, state.First, state.Second);
        if (junimo == null && LoadResearch(Game1.player) is { } progress)
        {
            progress.Offspring++;
            if (viable) progress.Steps.Add(state.Method);
            else progress.Nonviable++;
            SaveResearch(progress);
        }
        if (junimo != null) junimo.tryToAddItemToHut(seed);
        else Game1.createItemDebris(seed, new Vector2(x * 64 + 32, y * 64 + 32), -1, crop.currentLocation);
    }
}
