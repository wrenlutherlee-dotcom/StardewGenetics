using Microsoft.Xna.Framework;
using StardewGenetics.Core.Data;
using StardewGenetics.Persistence;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Objects;
using StardewValley.TerrainFeatures;

namespace StardewGenetics.Game;

internal static partial class CropBinding
{
    private const string SeedlingId = "StardewGenetics.Core_Seedling";
    private const string SeedlingKey = "StardewGenetics.Core/Experimental";
    private const string UprootIdentityKey = "StardewGenetics.Core/UprootIdentity";

    private static void IdentifyForUproot(Crop crop)
    {
        if (!crop.modData.ContainsKey(UprootIdentityKey))
            crop.modData[UprootIdentityKey] = Guid.NewGuid().ToString("D");
    }

    private static HoeDirt? SeedlingSoil(GameLocation map, Vector2 tile) =>
        map.objects.TryGetValue(tile, out var obj)
            ? (obj as IndoorPot)?.hoeDirt.Value
            : map.terrainFeatures.TryGetValue(tile, out var feature) ? feature as HoeDirt : null;

    private static bool CanUproot(Crop crop, out GenomeData mother, out string error)
    {
        mother = null!;
        error = L.T("ui.choose-a-healthy-immature-crop-before");
        if (crop.dead.Value || IsRipe(crop) || crop.modData.ContainsKey(PollinationKey) ||
            !TryGetMother(crop, out mother) || genetics.IsAsexual(mother.SourceId)) return false;
        int age = ModConfig.GrowthDays(crop.phaseDays, crop.currentPhase.Value,
            crop.dayOfCurrentPhase.Value, crop.fullyGrown.Value);
        if (settings.CanUproot(age)) return true;
        error = L.T("ui.grown-days-uprooting-requires-at-least", Math.Max(1, settings.UprootDays));
        return false;
    }

    private static Item CreateUprootedSeedling(Crop crop, GenomeData mother)
    {
        var seedling = ItemRegistry.Create("(O)" + SeedlingId);
        seedling.modData[GenomeKey] = binding.Encode(mother);
        seedling.modData[OriginKey] = "fixed";
        SetLine(seedling, CropFamily(crop));
        if (crop.modData.ContainsKey(ProtectionKey)) seedling.modData[ProtectionKey] = "1";
        return seedling;
    }

    private static int EmptySeedlingSlot(Farmer player)
    {
        for (int i = 0; i < BankInventorySize(player); i++)
            if (player.Items[i] == null) return i;
        return -1;
    }

    // 主机在同一游戏线程保存待交付快照、移除原株。之后背包由客机按日志交接。
    private static bool HoldUprootedSeedling(Farmer player, BankUprootQuery request, GeneBank bank)
    {
        var map = player.currentLocation;
        var tile = new Vector2(request.X, request.Y);
        if (map == null || map.NameOrUniqueName != request.Location ||
            !Utility.tileWithinRadiusOfPlayer(request.X, request.Y, 1, player) ||
            LoadResearch(player)?.Unlocked("Nursery", settings) != true ||
            SeedlingSoil(map, tile) is not { crop: { } crop } dirt ||
            !crop.modData.TryGetValue(UprootIdentityKey, out var identity) ||
            !Guid.TryParse(identity, out var plantId) || plantId != request.Plant ||
            !CanUproot(crop, out var mother, out _)) return false;

        var seedling = CreateUprootedSeedling(crop, mother);
        if (!TryBankSnapshot(seedling, out var snapshot) ||
            !bank.TryHoldSeedling(request.RequestId, player.UniqueMultiplayerID, snapshot)) return false;
        var data = Game1.getFarm().modData;
        bool existed = data.TryGetValue(BankKey, out var previous);
        try
        {
            data[BankKey] = bank.Encode();
            dirt.destroyCrop(false);
            if (dirt.crop == null) return true;
            throw new InvalidOperationException("The original crop was not removed.");
        }
        catch (Exception error)
        {
            // 恢复前态，避免原株与待交付记录同时存在。
            try
            {
                if (dirt.crop == null) dirt.crop = crop;
                if (existed) data[BankKey] = previous!;
                else data.Remove(BankKey);
            }
            catch (Exception rollback)
            {
                bankTransactionFaulted = true;
                log.Log("Remote uproot rollback failed; preserve the save: " + rollback, LogLevel.Error);
            }
            log.Log("Remote uproot failed: " + error, LogLevel.Error);
            return false;
        }
    }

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
            var dirt = SeedlingSoil(map, tile);
            if (dirt == null || !planting && dirt.crop == null) return;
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

            if (dirt.crop is not { } crop) return;
            if (!CanUproot(crop, out var mother, out var message))
            {
                Game1.showRedMessage(message);
                return;
            }
            if (!Context.IsMainPlayer)
            {
                if (EmptySeedlingSlot(who) < 0)
                {
                    Game1.showRedMessage(L.T("ui.remote-uproot-empty-slot"));
                    return;
                }
                if (!crop.modData.TryGetValue(UprootIdentityKey, out var identity) ||
                    !Guid.TryParse(identity, out var plantId))
                {
                    Game1.showRedMessage(L.T("ui.remote-uproot-wait-for-crop"));
                    return;
                }
                if (!SendRemoteUproot(map, tile, plantId))
                    Game1.showRedMessage(L.T("ui.remote-uproot-busy"));
                return;
            }

            var seedling = CreateUprootedSeedling(crop, mother);
            var error = Deliver(new(),new[] {seedling},new() {1},()=>{},out var targets);
            if (error != null) { Game1.showRedMessage(error); return; }
            dirt.destroyCrop(false);
        };
    }
}
