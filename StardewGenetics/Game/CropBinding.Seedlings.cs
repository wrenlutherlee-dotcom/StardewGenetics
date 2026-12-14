using StardewGenetics.Core.Data;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Objects;
using StardewValley.TerrainFeatures;

namespace StardewGenetics.Game;

internal static partial class CropBinding
{
    private const string SeedlingId = "StardewGenetics.Core_Seedling";
    private const string SeedlingKey = "StardewGenetics.Core/Experimental";

    private static bool ReadSeedling(Item item, out GenomeData genome)
    {
        genome = null!;
        return item.ItemId == SeedlingId && item.modData.TryGetValue(GenomeKey, out string raw)
            && binding.TryDecodeViable(raw, out genome) && Crop.TryGetData(genome.SourceId, out _);
    }

    private static SButton uprootKey;

    private static void RegisterSeedlings(ModEntry mod)
    {
        mod.Helper.Events.Input.ButtonPressed += (_, e) =>
        {
            if (!Context.IsPlayerFree || mod.Helper.Input.IsSuppressed(e.Button)) return;
            var who = Game1.player;
            var item = who.CurrentItem;
            bool planting = item?.ItemId == SeedlingId && e.Button.IsActionButton();
            if (!planting)
            {
                if (uprootKey == SButton.None || e.Button != uprootKey) return;
                if (!Enum.TryParse<SButton>(settings.UprootModifier, true, out var modifier) ||
                    !Enum.IsDefined(modifier)) return;
                if (modifier != SButton.None && !mod.Helper.Input.IsDown(modifier)) return;
            }
            var map = who.currentLocation;
            // 鼠标只处理实际指向的地块，避免远处点击误拔脚边的植株。
            var tile = Game1.options.gamepadControls ? e.Cursor.GrabTile : e.Cursor.Tile;
            if (!Utility.tileWithinRadiusOfPlayer((int)tile.X, (int)tile.Y, 1, who)) return;
            var dirt = map.objects.TryGetValue(tile, out var obj) && obj is IndoorPot pot ? pot.hoeDirt.Value :
                map.terrainFeatures.TryGetValue(tile, out var feature) ? feature as HoeDirt : null;
            if (dirt == null || obj != null && obj is not IndoorPot || !planting && dirt.crop == null) return;
            mod.Helper.Input.Suppress(e.Button);
            int level = settings.Required("Nursery");
            if (LoadResearch(who) is not { } progress || !progress.Unlocked("Nursery",settings))
            { Game1.showRedMessage(L.T("ui.nursery-requires-research-level", level)); return; }
            if (planting && item != null)
            {
                if (dirt.crop != null || !ReadSeedling(item, out var genome) ||
                    !dirt.canPlantThisSeedHere(genome.SourceId, false) ||
                    !PlantPatch.Plant(dirt, genome.SourceId, who, false, item))
                { Game1.showRedMessage(L.T("ui.check-the-seedling-season-and-tilled")); return; }
                who.reduceActiveItemByOne();
                return;
            }

            // 由主机移除原株，避免两个客户端同时取得同一植株。
            if (!Context.IsMainPlayer) { Game1.showRedMessage(L.T("ui.only-the-host-can-uproot-crops")); return; }
            if (dirt.crop is not { } crop || crop.dead.Value || IsRipe(crop) ||
                crop.modData.ContainsKey(PollinationKey) || !TryGetMother(crop, out var mother) || genetics.IsAsexual(mother.SourceId))
            { Game1.showRedMessage(L.T("ui.choose-a-healthy-immature-crop-before")); return; }
            int age = ModConfig.GrowthDays(crop.phaseDays, crop.currentPhase.Value,
                crop.dayOfCurrentPhase.Value, crop.fullyGrown.Value);
            int minimum = Math.Max(1, settings.UprootDays);
            if (!settings.CanUproot(age))
            { Game1.showRedMessage(L.T("ui.grown-days-uprooting-requires-at-least", age, minimum)); return; }
            var seedling = ItemRegistry.Create("(O)" + SeedlingId);
            seedling.modData[GenomeKey] = binding.Encode(mother);
            seedling.modData[OriginKey] = "fixed";
            SetLine(seedling, CropFamily(crop));
            if (crop.modData.ContainsKey(ProtectionKey)) seedling.modData[ProtectionKey] = "1";
            var error = Deliver(new(),new[] {seedling},new() {1},()=>{},out var targets);
            if (error != null) { Game1.showRedMessage(error); return; }
            dirt.destroyCrop(false);
        };
    }
}
