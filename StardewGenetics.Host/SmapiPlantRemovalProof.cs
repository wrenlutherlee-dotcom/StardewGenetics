using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.TerrainFeatures;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>一次已确认原因的主机植株移除证明，绑定到精确地图、土壤、Crop 与遗传身份。</summary>
internal sealed class SmapiPlantRemovalProof
{
    internal Farmer Player {get;}
    internal GameLocation Location {get;}
    internal Vector2 Tile {get;}
    internal HoeDirt Dirt {get;}
    internal Crop Crop {get;}
    internal string SaveId {get;}
    internal string MaterialId {get;}
    internal string SpeciesId {get;}
    internal string SeedObjectId {get;}
    internal string Binding {get;}
    internal string EventId {get;}
    internal PlantRemovalReason Reason {get;}
    internal bool ShowAnimation {get;}
    internal bool IsPot {get;}
    /// <summary>乌鸦等背景生命周期路径不要求玩家与目标地点处于当前加载地点。</summary>
    internal bool IsBackground {get;}

    internal SmapiPlantRemovalProof(Farmer player,GameLocation location,Vector2 tile,
        HoeDirt dirt,Crop crop,string saveId,string materialId,string speciesId,
        string seedObjectId,string binding,string eventId,PlantRemovalReason reason,
        bool showAnimation,bool background=false)
    {
        Player=player;Location=location;Tile=tile;Dirt=dirt;Crop=crop;
        SaveId=saveId;MaterialId=materialId;SpeciesId=speciesId;
        SeedObjectId=seedObjectId;Binding=binding;EventId=eventId;
        Reason=reason;ShowAnimation=showAnimation;
        IsPot=HostPlantSite.IsPotDirt(location,tile,dirt);
        IsBackground=background;
    }

    /// <summary>实体写入前再次验证同一主机玩家、地图、土壤、作物和绑定字符串。</summary>
    internal bool IsCurrent()
    {
        if(!Context.IsMainPlayer||!ReferenceEquals(Game1.player,Player)||
            !HostPlantSite.IsLoaded(Location)||
            (!IsBackground&&
                (!ReferenceEquals(Game1.currentLocation,Location)||
                 !ReferenceEquals(Player.currentLocation,Location)))||
            string.IsNullOrWhiteSpace(SaveId)||string.IsNullOrWhiteSpace(MaterialId)||
            !HostPlantSite.Matches(Location,Tile,Dirt,IsPot)||!ReferenceEquals(Dirt.crop,Crop)||
            Crop.netSeedIndex.Value!=SeedObjectId||
            (Reason==PlantRemovalReason.Death&&!Crop.dead.Value)||
            !Crop.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw)||
            raw!=Binding)return false;
        return true;
    }
}
